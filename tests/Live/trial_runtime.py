"""Pin an isolated trial to cached binaries, leaving its mod and profile private."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import stat
import tempfile


def check_path(path):
    for part in (path, *path.parents):
        try:
            info = part.lstat()
        except FileNotFoundError:
            continue
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError(f"Redirected path: {part}")


def digest(path, known):
    info = path.stat()
    if not stat.S_ISREG(info.st_mode):
        raise ValueError(f"Not a regular file: {path}")
    key = (info.st_dev, info.st_ino, info.st_size, info.st_mtime_ns)
    if not info.st_ino or key not in known:
        h = hashlib.sha256()
        with path.open("rb") as stream:
            for block in iter(lambda: stream.read(1024 * 1024), b""):
                h.update(block)
        known[key] = h.hexdigest().upper()
    return known[key]


def cached_file(cache, source, expected, known):
    """Only link from private cache files. Never link a game installation."""
    blob = cache / expected
    check_path(blob)
    if not blob.exists():
        if source is None:
            raise FileNotFoundError(f"Missing runtime blob: {expected}")
        check_path(source)
        if digest(source, known) != expected:
            raise ValueError(f"Cannot restore this build from {source}")
        with tempfile.NamedTemporaryFile(dir=cache, delete=False) as temp:
            pending = Path(temp.name)
        try:
            shutil.copyfile(source, pending)
            if digest(pending, known) != expected:
                raise ValueError(f"Source changed during copy: {source}")
            try:
                os.link(pending, blob)
            except FileExistsError:
                pass
        finally:
            pending.unlink(missing_ok=True)
    check_path(blob)
    if digest(blob, known) != expected:
        raise ValueError(f"Corrupt runtime blob: {blob}")
    return blob


def runtime_files(game):
    # Explicitly exclude game/mods, all profiles, config files and sync markers.
    for folder in (game, game / "data_sts2_windows_x86_64"):
        check_path(folder)
        for path in sorted(folder.iterdir()):
            if path.suffix.lower() in {".dll", ".exe", ".xml", ".pck"}:
                check_path(path)
                yield path


def pin(trial, cache, known):
    """Index a complete, inactive trial. Do not change the original files."""
    game = trial / "game"
    check_path(game)
    manifest = trial / "runtime.sha256.json"
    if not (game / "mods/BBT_STR/mod_manifest.json").is_file() or manifest.exists():
        raise ValueError(f"Expected an unpinned trial: {trial}")
    files = {p.relative_to(game).as_posix(): digest(p, known) for p in runtime_files(game)}
    validate(files)
    for name, sha in files.items():
        cached_file(cache, game / name, sha, known)
    with manifest.open("x", encoding="utf-8") as stream:
        json.dump(files, stream, indent=2, sort_keys=True)
        stream.write("\n")
    return len(files)


def validate(files):
    required = {"SlayTheSpire2.exe", "SlayTheSpire2.pck", "data_sts2_windows_x86_64/sts2.dll"}
    if not isinstance(files, dict) or not required.issubset(files):
        raise ValueError("Missing required game files")
    for name, sha in files.items():
        if not re.fullmatch(r"(?:data_sts2_windows_x86_64/)?[\w.-]+\.(?:dll|exe|xml|pck)", name, re.I):
            raise ValueError(f"Invalid runtime path: {name}")
        if not re.fullmatch("[A-F0-9]{64}", sha):
            raise ValueError(f"Invalid digest for {name}")


def prepare(trial, cache, source, known, action):
    game = trial / "game"
    manifest = trial / "runtime.sha256.json"
    check_path(manifest)
    check_path(game)
    files = json.loads(manifest.read_text(encoding="utf-8"))
    validate(files)
    if not (game / "mods/BBT_STR/mod_manifest.json").is_file():
        raise ValueError(f"Missing trial mod: {game}")
    plan = []
    for name, sha in files.items():
        path = game / name
        check_path(path)
        blob = cache / sha
        check_path(blob)
        if action == "detach":
            if path.exists() and blob.is_file() and path.samefile(blob):
                plan.append((path, blob))
            continue
        fallback = source / name if source else None
        blob = cached_file(cache, fallback, sha, known)
        if path.exists():
            if path.samefile(blob):
                continue  # Recover from an interrupted session.
            if action != "adopt" or digest(path, known) != sha:
                raise ValueError(f"Unexpected private file: {path}")
        plan.append((path, blob))

    busy = 0
    for path, blob in plan:
        if action == "detach":
            if path.samefile(blob):
                try:
                    path.unlink()
                except PermissionError as error:
                    # Another instance can still have this Windows image mapped.
                    # Never change permissions or truncate a shared file.
                    if getattr(error, "winerror", None) not in (5, 32):
                        raise
                    busy += 1
        elif action == "adopt" and path.exists():
            # Switch a matching old copy atomically. Never overwrite shared bytes.
            with tempfile.TemporaryDirectory(dir=trial) as stage:
                link = Path(stage) / "link"
                os.link(blob, link)
                os.replace(link, path)
        else:
            os.link(blob, path)
    if action == "detach":
        marker = trial / ".runtime.pending"
        check_path(marker)
        if busy:
            if not marker.exists():
                marker.touch(exist_ok=False)
            print(f"{trial.name}: {busy} links still in use, retry when idle")
        elif marker.is_file():
            marker.unlink()
    return len(plan) - busy


def link_assets(source, destination, cache, folders):
    """Build a fresh sandbox view of selected static asset directories."""
    known = {}
    count = 0
    for folder in folders:
        if not re.fullmatch(r"[\w-]+", folder) or folder.lower() in {"mods", "saves"}:
            raise ValueError(f"Invalid asset directory: {folder}")
        base = source / folder
        check_path(base)
        if destination.is_relative_to(base) or cache.is_relative_to(base):
            raise ValueError(f"Do not stage files inside {folder}")
        if not base.is_dir() or (destination / folder).exists():
            raise ValueError(f"Expected a source directory and a fresh destination for {folder}")
        for current, dirs, names in os.walk(base, onerror=raise_error):
            for name in dirs:
                check_path(Path(current) / name)
            out = destination / Path(current).relative_to(source)
            check_path(out)
            out.mkdir()
            for name in names:
                path = Path(current) / name
                check_path(path)
                blob = cached_file(cache, path, digest(path, known), known)
                os.link(blob, out / name)
                count += 1
    return count


def raise_error(error):
    raise error


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["pin", "adopt", "attach", "detach", "assets"])
    parser.add_argument("--cache", type=Path, required=True)
    parser.add_argument("--source", type=Path)
    parser.add_argument("--folders", nargs="+")
    parser.add_argument("targets", nargs="+", type=Path)
    args = parser.parse_args()
    cache = args.cache.absolute()
    check_path(cache)
    cache.mkdir(parents=True, exist_ok=True)
    known = {}
    for trial in args.targets:
        trial = trial.absolute()
        check_path(trial)
        if cache in trial.parents or trial in cache.parents or trial == cache:
            parser.error("Use separate cache and trial directories")
        if args.action == "assets":
            if not args.source or not args.folders:
                parser.error("Specify --source and --folders for assets")
            count = link_assets(args.source.absolute(), trial, cache, args.folders)
        elif args.action == "pin":
            count = pin(trial, cache, known)
        else:
            count = prepare(trial, cache, args.source, known, args.action)
        print(f"{trial.name}: {args.action} {count} files")

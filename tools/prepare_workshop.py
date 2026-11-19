"""Stage the same checked BBT_STR build in each workshop content directory."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import sys
import tempfile


MANIFEST = Path("mod_manifest.json")
ASSEMBLY = Path("BBT_STR.dll")
PACK = Path("BBT_STR.pck")


def digest(path):
    with path.open("rb") as file:
        return hashlib.file_digest(file, "sha256").hexdigest()


def content(directory):
    return {path.relative_to(directory): digest(path)
            for path in directory.rglob("*") if path.is_file()}


def source_files(source, pack, expected_pack_hash):
    manifest = json.loads((source / MANIFEST).read_text(encoding="utf-8-sig"))
    if manifest.get("id") != "BBT_STR" or manifest.get("pck_name") != "BBT_STR":
        raise ValueError(f"{source / MANIFEST} is not the BBT_STR manifest")
    if not manifest.get("has_dll") or not manifest.get("has_pck"):
        raise ValueError("the BBT_STR release must include both the DLL and PCK")
    if not re.fullmatch(r"[0-9a-f]{64}", expected_pack_hash) or digest(pack) != expected_pack_hash:
        raise ValueError(f"PCK hash does not match the verified build: {pack}")

    with pack.open("rb") as file:
        if file.read(4) != b"GDPC":
            raise ValueError(f"{pack} is not a Godot PCK")

    files = {MANIFEST: source / MANIFEST, ASSEMBLY: source / ASSEMBLY, PACK: pack}
    audio = source / "audios"
    audio_files = {path.relative_to(source): path for path in audio.rglob("*") if path.is_file()}
    if not audio_files:
        raise ValueError(f"loose audio is missing from {audio}")
    files.update(audio_files)
    return files


def verify(directory, expected):
    actual = content(directory)
    differences = sorted(path.as_posix() for path in actual.keys() | expected.keys()
                         if actual.get(path) != expected.get(path))
    if differences:
        raise ValueError(f"content differs in {directory}: {', '.join(differences)}")


def prepare(files, expected, destination):
    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".bbt-str-stage-", dir=destination.parent) as temporary:
        staging = Path(temporary) / "content"
        for relative, source in files.items():
            target = staging / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source, target)
        verify(staging, expected)

        previous = None
        if destination.exists():
            previous = Path(tempfile.mkdtemp(prefix=f"{destination.name}.backup-", dir=destination.parent))
            destination.rename(previous / "content")
        try:
            staging.rename(destination)
        except OSError:
            if previous is not None:
                (previous / "content").rename(destination)
                previous.rmdir()
            raise

        if previous is not None:
            print(f"Previous content: {previous / 'content'}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("operation", choices=("prepare", "verify"))
    parser.add_argument("--source", required=True, type=Path, help="mod directory containing the build DLL, manifest and audio")
    parser.add_argument("--pck", required=True, type=Path, help="PCK from the verified game build")
    parser.add_argument("--pck-sha256", required=True, help="SHA-256 recorded for the verified PCK")
    parser.add_argument("--destination", required=True, type=Path, action="append", help="workshop content directory, repeat for each copy")
    args = parser.parse_args()

    try:
        source = args.source.resolve(strict=True)
        pack = args.pck.resolve(strict=True)
        destinations = list(dict.fromkeys(path.resolve() for path in args.destination))
        for index, destination in enumerate(destinations):
            if (source.is_relative_to(destination) or destination.is_relative_to(source)
                    or pack.is_relative_to(destination)):
                raise ValueError(f"destination overlaps build input: {destination}")
            if args.operation == "prepare" and destination.exists() and not destination.is_dir():
                raise ValueError(f"destination is not a directory: {destination}")
            if any(destination.is_relative_to(other) or other.is_relative_to(destination)
                   for other in destinations[:index]):
                raise ValueError(f"workshop content directories overlap: {destination}")

        files = source_files(source, pack, args.pck_sha256.lower())
        expected = {relative: digest(path) for relative, path in files.items()}
        for destination in destinations:
            if args.operation == "prepare":
                prepare(files, expected, destination)
            verify(destination, expected)
            print(f"Verified {len(expected)} files in {destination}")
    except (OSError, ValueError) as error:
        print(error, file=sys.stderr)
        return 1

    return 0


if __name__ == "__main__":
    sys.exit(main())

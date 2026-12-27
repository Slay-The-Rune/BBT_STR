"""Record BBT_STR danmaku in a disposable copy of Slay the Spire 2 (Windows)."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time

sys.dont_write_bytecode = True
from film import KIN, KIN_TITLES, check, encode, mux, timeline, verify

HERE = Path(__file__).resolve().parent
PROFILE = Path("SlayTheSpire2/default/1")
DATA = "data_sts2_windows_x86_64"
EXE = "SlayTheSpire2.exe"
PCK = "SlayTheSpire2.pck"


def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def dump(path, content):
    path.write_text(json.dumps(content, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def bird_version(game, seed):
    mod = game/"mods"/"BBT_STR"
    return dict(schema=1, seed=seed, game=sha(game/DATA/"sts2.dll"),
                dll=sha(mod/"BBT_STR.dll"), pck=sha(mod/"BBT_STR.pck"))


def bird_route(rooms):
    check(isinstance(rooms, list) and 1 <= len(rooms) <= 5, "Invalid Byrdonis room count")
    for name,r in zip("ABCDE", rooms):
        check(isinstance(r,dict) and r.get("Room") == name and isinstance(r.get("Steps"),list)
              and r["Steps"] and isinstance(r.get("Hits"),list) and type(r.get("HalfSpeed")) is bool
              and all(type(r.get(key)) is int for key in ("Health","MaxHealth")),
              f"Invalid or missing Byrdonis room {name}")
        check(all(isinstance(step,list) and len(step) == 3 and all(type(n) is int for n in step)
                  and 0 <= step[0] <= 127 for step in r["Steps"])
              and all(type(hit) is int and 0 <= hit <= len(r["Steps"]) for hit in r["Hits"]),
              f"Invalid input or contact in room {name}")
    return rooms


def options():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--check", action="store_true", help="Inspect dependencies without launching the game")
    p.add_argument("--encounter", help="Encounter ID accepted by fight, e.g. THE_KIN_BOSS")
    p.add_argument("--turns", type=int, help="Player turns to play. Default 12 for Kin, otherwise 1")
    p.add_argument("--seed", type=int, default=20261121)
    p.add_argument("--auto", choices=("kin", "none"), help="Defaults to kin only for THE_KIN_BOSS")
    p.add_argument("--inputs", type=Path, help="JSON turn/frame/keys events or a Byrdonis studio route.json")
    p.add_argument("--dm", help="Optional per-turn preview IDs, separated by commas. 0 keeps natural moves")
    p.add_argument("--difficulty", type=int, default=1, help="Only for --dm")
    p.add_argument("--skip-empty", default="", help="Expected non-danmaku player turns, comma separated")
    p.add_argument("--titles", type=Path, help="UTF-8, one chapter name per player turn")
    p.add_argument("--no-hit", action="store_true", help="Require zero resolved danmaku hits, HP loss and missed Kin guards")
    p.add_argument("--perfect", type=int, metavar="N", help="Require N Kin contacts, all perfect, no HP loss")
    p.add_argument("--silent", action="store_true", help="Omit effects mix and sound MP4")
    p.add_argument("--driver", choices=("gl", "d3d12", "vulkan"), default="gl")
    p.add_argument("--game", type=Path, help="Slay the Spire 2 install with BBT_STR")
    p.add_argument("--ffmpeg", type=Path)
    p.add_argument("--out", type=Path, help="A new folder. Never merges or overwrites previous takes")
    p.add_argument("--work-root", type=Path, help="Parent for a unique temporary game and recording")
    p.add_argument("--keep-work", action="store_true", help="Keep raw frames and isolated game for debugging")
    p.add_argument("--timeout", type=int, help="Game-only timeout in seconds")
    a = p.parse_args()
    if not a.check and (not a.out or not a.encounter):
        p.error("pass --encounter and --out, or --check")
    a.encounter = (a.encounter or KIN).upper()
    check(re.fullmatch("[A-Z0-9_]+", a.encounter), "Invalid encounter ID")
    a.route = None
    inputs = read(a.inputs) if a.inputs else []
    check(isinstance(inputs, list), "Inputs must be an array")
    if inputs and isinstance(inputs[0],dict) and "Steps" in inputs[0]:
        check(a.encounter == "BYRDONIS_ELITE" and not a.dm and not a.skip_empty
              and a.auto != "kin" and a.perfect is None, "A recorded route requires natural Byrdonis turns")
        a.version = read(a.inputs.with_name("version.json"))
        a.route = bird_route(inputs)
        if a.turns is None:
            a.turns = len(a.route)
        check(a.turns == len(a.route), "Use the same number of turns as the recorded route")
        inputs = []
        if a.timeout is None:
            a.timeout = 150 + 90*a.turns + sum(len(t["Steps"]) for t in a.route)//10
    if a.turns is None:
        a.turns = 12 if a.encounter == KIN else 1
    check(a.turns > 0 and a.difficulty >= 0 and 0 <= a.seed < 2**64, "Invalid count, difficulty or seed")
    check(a.timeout is None or a.timeout > 0, "Timeout must be positive")
    if a.auto is None:
        a.auto = "kin" if a.encounter == KIN else "none"
    if a.perfect is not None:
        check(a.perfect > 0, "--perfect needs a positive contact count")
        a.no_hit = True
    a.dm = [int(v) for v in a.dm.split(",")] if a.dm else []
    check(all(v >= 0 for v in a.dm) and len(a.dm) <= a.turns, "Invalid --dm list")
    a.skip_empty = sorted({int(x) for x in a.skip_empty.split(",") if x})
    check(all(1 <= v <= a.turns for v in a.skip_empty) and len(a.skip_empty) < a.turns,
          "Invalid --skip-empty")
    check(not any(v and i in a.skip_empty for i,v in enumerate(a.dm,1)), "Cannot preview on empty turn")
    if a.titles:
        a.titles = a.titles.read_text(encoding="utf-8-sig").splitlines()
        check(len(a.titles) == a.turns and all(s.strip() for s in a.titles), "Supply one title per turn")
    else:
        a.titles = KIN_TITLES[:a.turns] if a.encounter == KIN and a.turns <= 12 and not any(a.dm) else ()
    a.inputs = inputs
    last = (0, -1)
    for r in a.inputs:
        check(isinstance(r, dict) and set(r)=={"turn", "frame", "keys"}, f"Invalid event: {r}")
        t,f,k = r["turn"],r["frame"],r["keys"]
        check(type(t) is int and 1 <= t <= a.turns and type(f) is int and f >= 0
              and (t,f)>last and t not in a.skip_empty, "Events must be unique, in order and in range")
        check(isinstance(k,list) and all(i in ("Left","Right","Up","Down","Z","X","Shift") for i in k)
              and len(k)==len(set(k)), f"Invalid keys: {k}")
        last = t,f
    return a


def tools(a):
    check(os.name == "nt" and sys.version_info >= (3,11) and sys.maxsize > 2**32,
          "Use 64-bit Python 3.11+ on Windows")
    home = Path(os.getenv("CODEX_HOME") or Path.home()/".codex")
    default = Path("D:/SteamLibrary/steamapps/common/Slay the Spire 2")
    game = Path(a.game or os.getenv("STS2_GAME") or default).resolve()
    for file in [EXE, PCK, DATA+"/sts2.dll", DATA+"/GodotSharp.dll", DATA+"/0Harmony.dll",
                 "mods/BBT_STR/mod_manifest.json", "mods/BBT_STR/BBT_STR.dll", "mods/BBT_STR/BBT_STR.pck"]:
        check((game/file).is_file(), f"Missing {game/file}. Check --game and the deployed mod")
    manifest = read(game/"mods/BBT_STR/mod_manifest.json")
    ritsu = None
    dependencies = manifest.get("dependencies") or []
    if any((dep.get("id") if isinstance(dep, dict) else dep) == "STS2-RitsuLib" for dep in dependencies):
        matches = []
        for path in (game/"mods").glob("*/mod_manifest.json"):
            try:
                if read(path).get("id") == "STS2-RitsuLib":
                    matches.append(path.parent)
            except (OSError, ValueError, AttributeError):
                continue
        check(len(matches)==1, f"This BBT_STR build requires one installed RitsuLib, found {matches}")
        ritsu = matches[0]
    check(shutil.which("dotnet"), "Install .NET SDK 9 or later")
    sdks = subprocess.check_output(["dotnet", "--list-sdks"], text=True, errors="replace")
    check(any(int(n)>=9 for n in re.findall(r"^(\d+)\.", sdks, re.M)), "Missing .NET SDK 9+")
    ff = a.ffmpeg or os.getenv("STS2_FFMPEG") or shutil.which("ffmpeg")
    if not ff:
        local = home/"tools"/"sts2-danmaku-capture"/"ffmpeg.exe"
        if local.is_file():
            ff = local
        elif importlib.util.find_spec("imageio_ffmpeg"):
            import imageio_ffmpeg
            ff = imageio_ffmpeg.get_ffmpeg_exe()
    check(ff and Path(ff).is_file(), "Provide --ffmpeg or install imageio-ffmpeg")
    ff = Path(ff).resolve()
    codecs = subprocess.check_output([ff, "-hide_banner", "-encoders"], errors="replace", text=True)
    check(all(c in codecs for c in ("libx264 ", "libx264rgb", "mjpeg", "aac ")), "Missing FFmpeg encoders")
    if not a.silent:
        check(importlib.util.find_spec("numpy"), "Install numpy or specify --silent")
    scratch = (a.work_root or (Path("D:/modding/tmp") if Path("D:/modding/tmp").is_dir()
                               else Path(tempfile.gettempdir()))).resolve()
    for path in (scratch, a.out.resolve() if a.out else scratch):
        check(not path.is_relative_to(game), "Choose working and output folders outside the game install")
    parent = next(p for p in (scratch,*scratch.parents) if p.exists())
    free = shutil.disk_usage(parent).free
    need = (game/EXE).stat().st_size+(game/PCK).stat().st_size+1_000_000_000+180_000_000*a.turns
    check(free >= need, f"Allow ~{need/1e9:.1f} GB on --work-root. Free {free/1e9:.1f} GB")
    print(f"Game {game}\nMod {manifest['version']}"
          f" / {sha(game/'mods/BBT_STR/BBT_STR.dll')}\nDependency {ritsu.name if ritsu else 'none'}\n"
          f"FFmpeg {ff}\nWork {scratch} ({free/1e9:.1f} GB free)", flush=True)
    return game, ritsu, ff, scratch


def stage(game, ritsu, work):
    clone = work/"game"
    clone.mkdir()
    for name in (EXE, PCK, "release_info.json"):
        if (game/name).is_file():
            shutil.copy2(game/name, clone/name)
    for file in game.glob("*.dll"):
        shutil.copy2(file, clone/file.name)
    for name in (DATA, "controller_config"):
        if (game/name).is_dir():
            shutil.copytree(game/name, clone/name)
    shutil.copytree(game/"mods/BBT_STR", clone/"mods/BBT_STR")
    if ritsu:
        shutil.copytree(ritsu, clone/"mods"/ritsu.name)
    src = work/"probe"
    shutil.copytree(HERE/"probe", src)
    for item in src.glob("*.cs.txt"):
        item.rename(item.with_suffix(""))
    output = clone/"mods/BBT_LiveCombatProbe"
    subprocess.run(["dotnet", "build", "probe.csproj", "-c", "Release", "-o", output,
                    "-p:GameData="+str(clone/DATA), "--nologo", "-v:q"], cwd=src, check=True)
    check((output/"mod_manifest.json").is_file() and (output/"BBT_LiveCombatProbe.dll").is_file(),
          "Isolated recorder build incomplete")
    return clone


def record(a, work, game, ff, *, studio=None, bindings=None):
    interactive = studio and studio["BIRD"] != "render"
    profile = work/"app"/PROFILE
    profile.mkdir(parents=True)
    (work/"local").mkdir()
    dump(profile/"settings.save", dict(schema_version=8, seen_ea_disclaimer=True, skip_intro_logo=True,
        mod_settings={"mods_enabled": True}, volume_master=0.0, volume_bgm=0.0, volume_ambience=0.0,
        fullscreen=False, fps_limit=60, limit_fps_in_background=False))
    if bindings is not None:
        controls = profile/"mod_data"/"BBT_STR"/"danmaku_settings.json"
        controls.parent.mkdir(parents=True, exist_ok=True)
        dump(controls, bindings)
    dump(work/"inputs.json", a.inputs)
    env = {k:v for k,v in os.environ.items() if not k.upper().startswith("QA_")}
    env.update(APPDATA=str(work/"app"), LOCALAPPDATA=str(work/"local"),
               QA_OUT=str(work), QA_FF=str(ff), QA_FIGHT=a.encounter, QA_LIMIT=str(a.turns),
               QA_SEED=str(a.seed), QA_AUTO=a.auto, QA_DMS=",".join(map(str,a.dm)),
               QA_HARD=str(a.difficulty), QA_INPUTS=str(work/"inputs.json") if a.inputs else "")
    if studio:
        env.update({"QA_"+k:str(v) for k,v in studio.items()})
    log = work/"game.log"
    driver = ["--rendering-method", "gl_compatibility"] if a.driver=="gl" else ["--rendering-driver", a.driver]
    cmd = [game/EXE, "--force-steam=off", "--audio-driver", "Dummy", *driver,
           "--fixed-fps", "60", "--max-fps", "60", "--resolution", "1920x1080", "--log-file", log]
    startup = None
    if interactive:
        cmd[cmd.index("1920x1080")] = "1280x720"
        cmd += ["--windowed", "--disable-vsync"]
    else:
        startup = subprocess.STARTUPINFO()
        startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
        startup.wShowWindow = subprocess.SW_HIDE
    until = time.monotonic() + (a.timeout or 150+90*a.turns)
    with subprocess.Popen(cmd, cwd=game, env=env, startupinfo=startup) as proc:
        try:
            last = 0
            while proc.poll() is None:
                if time.monotonic() > until and not interactive:
                    raise TimeoutError("Isolated game timed out. Check loading and the encounter ID")
                if log.exists():
                    lines = log.read_text("utf-8-sig", errors="replace")
                    players = re.findall(r"^QA player turn (\d+) hp (\d+)", lines, re.M)
                    if players and len(players)>last:
                        last = len(players)
                        print(f"Turn {players[-1][0]}/{a.turns} HP {players[-1][1]}", flush=True)
                    failure = re.search(r"^(?:QA FAIL|FILM ERROR).*", lines, re.M)
                    if failure:
                        raise RuntimeError(failure[0])
                    if interactive and "STUDIO begin" in lines:
                        # The player may spend as long as needed on an attempt.
                        proc.wait()
                        break
                time.sleep(.25 if interactive else 1)
        finally:
            if proc.poll() is None:
                proc.kill()
                proc.wait()
    lines = log.read_text("utf-8-sig", errors="replace") if log.exists() else ""
    if studio and (failure := re.search(r"^QA FAIL.*", lines, re.M)):
        raise RuntimeError(failure[0])
    check(proc.returncode == 0, f"Isolated game exited {proc.returncode}")
    return lines


def export(a, work, game, ff, log, *, route=None):
    unused = re.findall(r"^QA unused .*$", log, re.M)
    check(not unused, "Unused commands: " + ", ".join(unused[:8]))
    applied = [tuple(map(int,v)) for v in re.findall(r"^QA applied (\d+) (\d+) (\d+)", log, re.M)]
    expected = [(i,n,a.difficulty) for i,n in enumerate(a.dm,1) if n]
    check(applied == expected, f"Requested DM overrides {expected}, actual {applied}")
    report = timeline(log, a.turns, a.skip_empty, a.titles)
    report["dm_applied"] = applied
    if a.no_hit:
        check(not report["hp_loss_turns"] and not report["hit_events"]
              and report["kin_contacts"] == report["kin_blocks"],
              f"HP loss on {report['hp_loss_turns']}, hits {report['hit_events'][:8]}, "
              f"missed guards {report['kin_contacts']-report['kin_blocks']}")
    if a.perfect:
        check(report["kin_contacts"] == report["kin_perfect"] == a.perfect,
              f"Expected {a.perfect} perfect guards. Got {report['kin_perfect']}/{report['kin_contacts']}")
    identity = game/"mods/BBT_STR"
    report.update(encounter=a.encounter, seed=a.seed, driver=a.driver, controls=a.auto, inputs=a.inputs,
                  dm=a.dm, difficulty=a.difficulty if any(a.dm) else None,
                  mod_version=read(identity/"mod_manifest.json")["version"], dll_sha256=sha(identity/"BBT_STR.dll"),
                  pck_sha256=sha(identity/"BBT_STR.pck"), game_version=read(game/"release_info.json").get("version")
                  if (game/"release_info.json").exists() else None, fixed_fps=60)
    name = f"{a.encounter.lower().replace('_','-')}-1080p60"
    dest = work/"deliver"
    dest.mkdir()
    if route is not None:
        rooms = re.findall(r"^STUDIO verified ([A-E]) ", log, re.M)
        check(rooms == [r["Room"] for r in route], "Missing verified room exits")
        report.update(controls="byrdonis-replay", rooms=[
            dict(room=r["Room"], steps=len(r["Steps"]), hits=r["Hits"], half_speed=r["HalfSpeed"])
            for r in route])
        dump(dest/"route.json", route)
        dump(dest/"version.json", bird_version(game, a.seed))
    video = dest/(name+"-silent.mp4")
    sound = None
    audio_error = False
    if not a.silent:
        # A separate process releases the game's native DLLs before the temporary copy is removed.
        result = subprocess.run([sys.executable, "-B", HERE/"sfx.py", work, game, ff,
                                 str(report["frames"])])
        if result.returncode:
            audio_error = True
            report["sfx"] = {"error": "Effects render failed. See console. Silent video only."}
        else:
            report["sfx"] = read(work/"sfx.json")
            sound = dest/(name+".mp4")
        print("SFX", report["sfx"], flush=True)
    print(f"Encoding {report['frames']} frames. {len(report['chapters'])} chapters.", flush=True)
    encode(ff, work, video, report)
    if sound:
        mux(ff, work, video, sound, report["frames"])
    print("Checking frame times, chapter keyframes, audio and full decode.", flush=True)
    verify(ff, video, sound, report)
    dump(dest/"report.json", report)
    a.out.mkdir(parents=True, exist_ok=False)
    for path in dest.iterdir():
        target = a.out/path.name
        shutil.copyfile(path, target)
        check(sha(path) == sha(target), f"Output copy mismatch: {path.name}")
        print(target.resolve(), flush=True)
    print(f"Verified {report['seconds']} s, HP {report['hp'][0]} -> {report['hp'][-1]}", flush=True)
    print(f"Resolved danmaku hits: {len(report['hit_events'])}", flush=True)
    if report["kin_contacts"]:
        print(f"Kin perfect {report['kin_perfect']}/{report['kin_contacts']}", flush=True)
    if audio_error:
        raise RuntimeError("Only the silent video passed. Combat effects were not exported.")


def main():
    a = options()
    source, ritsu, ff, scratch = tools(a)
    if a.check:
        return
    check(not a.out.exists(), "Choose a new --out folder. Existing takes are preserved.")
    check(not scratch.is_relative_to(a.out.resolve()), "--work-root cannot be inside --out")
    scratch.mkdir(parents=True, exist_ok=True)
    scratch = scratch.resolve()
    work = Path(tempfile.mkdtemp(prefix="danmaku-", dir=scratch)).resolve()
    print("Staging", work, flush=True)
    try:
        game = stage(source, ritsu, work)
        check(sha(game/"mods/BBT_STR/BBT_STR.dll") == sha(source/"mods/BBT_STR/BBT_STR.dll"),
              "Installed DLL changed during staging")
        studio = None
        if a.route:
            check(bird_version(game, a.seed) == a.version, "Byrdonis game, seed or mod version mismatch")
            dump(work/"route.json", a.route)
            studio = dict(BIRD="render", ROUTE=work/"route.json")
        log = record(a, work, game, ff, studio=studio)
        export(a, work, game, ff, log, route=a.route)
    except Exception:
        for file in ("game.log", "encoder.log"):
            if (work/file).exists():
                lines = (work/file).read_text("utf-8-sig", errors="replace").splitlines()
                if file == "game.log":
                    lines = [l for l in lines if l.startswith(("QA ", "FILM END", "FILM ERROR"))]
                if lines:
                    print("\n".join(lines[-8:]), file=sys.stderr)
        raise
    finally:
        if a.keep_work:
            print("Retained isolated workspace", work)
        elif work.parent == scratch and work.name.startswith("danmaku-") and work.resolve() == work:
            shutil.rmtree(work)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.CalledProcessError) as error:
        sys.exit(f"Capture failed: {error}")

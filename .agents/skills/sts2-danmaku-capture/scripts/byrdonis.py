"""One-key solo practice, route capture and verified rendering for Byrdonis."""
import argparse
from datetime import datetime
import os
from pathlib import Path
import subprocess
import sys
import tempfile

sys.dont_write_bytecode = True
from capture import bird_route, bird_version, check, dump, export, read, record, stage, tools

ACTIONS = ("MoveLeft", "MoveRight", "MoveUp", "MoveDown", "Jump", "Dash", "Grab")


def controls(path=None):
    if not path:
        root = Path(os.environ["APPDATA"])/"SlayTheSpire2"
        for accounts in ("steam/*", "default/1"):
            paths = [file for pattern in ("bbt_str-*/data", "BBT_STR/standalone", "BBT_STR")
                     for file in root.glob(f"{accounts}/mod_data/{pattern}/danmaku_settings.json")]
            if paths:
                path = max(paths, key=lambda p:p.stat().st_mtime_ns)
                break
    bindings = dict(TouchControls=0, DebugHit=[], TpUp=[], TpDown=[], TpBoost=[])
    if path:
        data = {k.lower():v for k,v in read(path).items()}
        for name in ACTIONS:
            if name.lower() in data:
                keys = data[name.lower()]
                check(isinstance(keys,list) and all(isinstance(s,str) for s in keys), f"Invalid {name}")
                bindings[name] = keys
        print("读取蓝魂键位    " + "    ".join(f"{label} {' / '.join(bindings.get(key, ['默认']))}"
              for key,label in (("Jump","跳跃"),("Dash","冲刺"),("Grab","抓墙"))), flush=True)
    else:
        print("未找到本机弹幕键位，将使用模组默认值。", flush=True)
    return bindings


def options():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--game", type=Path)
    p.add_argument("--out", type=Path, default=Path.home()/"Videos"/"Byrdonis")
    p.add_argument("--work-root", type=Path)
    p.add_argument("--ffmpeg", type=Path)
    p.add_argument("--driver", choices=("gl","vulkan","d3d12"), default="gl")
    p.add_argument("--controls", type=Path, help="Read only the seven blue SOUL bindings")
    p.add_argument("--render", action="store_true", help="Render the current saved route without opening the studio")
    p.add_argument("--reveal", action="store_true", help="Open the verified output folder in Explorer")
    p.add_argument("--silent", action="store_true")
    p.add_argument("--check", action="store_true")
    a = p.parse_args()
    a.out = a.out.resolve()
    a.turns, a.encounter, a.seed = 5, "BYRDONIS_ELITE", 20261121
    a.auto, a.dm, a.difficulty, a.inputs = "none", [], 0, []
    a.timeout, a.no_hit, a.perfect, a.skip_empty = None, False, None, []
    return a


def session(a, root, work, game, ff, project, bindings):
    saved = project/"route.json"
    count = len(bird_route(read(saved))) if saved.exists() else 0
    request = dict(action="render" if a.render else "menu", room=min(5,count+1), slow=False, draft=False)
    while True:
        action = request["action"]
        check(action in ("menu","record","watch","render"), "Invalid studio command")
        route = project/"draft.json" if request["draft"] else saved
        studio = dict(BIRD=action, PROJECT=project, ROUTE=route, DRAFT=int(request["draft"]),
                      ROOM=request["room"], SLOW=int(request["slow"]))
        render = action == "render"
        if render:
            check(saved.is_file(), "请先录一间房并按 F7 保存。")
            takes = bird_route(read(saved))
            a.turns = len(takes)
            a.timeout = 150 + 90*a.turns + sum(len(t["Steps"]) for t in takes)//10
            a.titles = [f"多尼斯异鸟 · {room} 房" for room in "ABCDE"[:a.turns]]
            a.out = root/"影片"/datetime.now().strftime("%Y%m%d-%H%M%S-%f")
            print("正在回放并核对操作，请勿关闭此窗口。", flush=True)
        else:
            print("F5 开始    F6 重试    F7 保存    F8 回放    F9 出片    Tab 半速", flush=True)
        # A cold restart reuses the compiled game but always gets a fresh profile.
        with tempfile.TemporaryDirectory(dir=work, prefix="run-") as directory:
            attempt = Path(directory)
            log = record(a, attempt, game, ff, studio=studio, bindings=bindings)
            if render:
                export(a, attempt, game, ff, log, route=takes)
                print(f"影片已保存到 {a.out}", flush=True)
                if a.reveal:
                    os.startfile(a.out)
                return
            command = attempt/"request.json"
            if not command.exists():
                return
            request = read(command)


def main():
    a = options()
    source, ritsu, ff, scratch = tools(a)
    bindings = controls(a.controls)
    if a.check:
        return
    root = a.out
    version = bird_version(source, a.seed)
    project = root/"路线"/"-".join(version[k][:12] for k in ("game","dll","pck"))
    if a.render:
        check((project/"route.json").is_file(), "当前版本没有已保存的路线，请先录一间房并按 F7。")
    project.mkdir(parents=True, exist_ok=True)
    if (project/"version.json").exists():
        check(read(project/"version.json") == version, "Game version changed")
    else:
        dump(project/"version.json", version)
    print(f"当前路线 {project}", flush=True)
    scratch.mkdir(parents=True, exist_ok=True)
    import msvcrt
    with (project/"studio.lock").open("a+b") as lock:
        lock.seek(0)
        try:
            msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        except OSError:
            raise RuntimeError("这个版本的录制窗口已经打开。") from None
        with tempfile.TemporaryDirectory(prefix="byrdonis-", dir=scratch) as directory:
            work = Path(directory)
            game = stage(source, ritsu, work)
            check(bird_version(game, a.seed) == version, "Game changed during staging")
            session(a, root, work, game, ff, project, bindings)


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.CalledProcessError) as error:
        sys.exit(f"录制失败   {error}")

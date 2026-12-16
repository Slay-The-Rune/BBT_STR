"""Build a cut list from the actual drawn frames, then verify both MP4s."""
import hashlib
import re
import subprocess

FPS = 60
KIN = "THE_KIN_BOSS"
KIN_TITLES = ("没拍上", "留下盾", "借我躲躲", "你也能发令", "三个抢拍", "抬走了",
              "手影戏", "接住它", "风里有东西", "这回接好了", "换我护你", "最后一个词")


def check(condition, problem):
    if not condition:
        raise ValueError(problem)


def timeline(log, turns, skip=(), titles=()):
    """Counter = index of the next frame sent into the pipe. Edges are half-open."""
    shots, strikes, hp, lost, played = [], [], [], [], []
    changes, contacts = [], []
    count = 0
    previous = end = final_hp = None
    for line in log.splitlines():
        w = line.split()
        if line.startswith(("QA FAIL", "FILM ERROR")):
            raise ValueError(line)
        if line.startswith("FILM END "):
            check(w[3] == "rc=0", line)
            end = int(w[2])
        elif line.startswith("FILM "):
            index, turn, engine = map(int, w[1:4])
            check(index == count, f"Missing or duplicated frame at {count}: {line}")
            if not shots or shots[-1]["turn"] != turn:
                check(not shots or shots[-1]["turn"] < turn, "Turns out of sequence")
                check(1 <= turn <= turns, f"Unexpected turn {turn}")
                title = titles[turn-1] if titles else f"第 {turn} 回合"
                shots.append(dict(turn=turn, start=count, end=count, title=title, segments=1))
            elif engine != previous + 1:
                # A move can close the frame and later start a new danmaku in the same turn.
                check(engine > previous and closed, f"Drawing discontinuity at {line}")
                shots[-1]["segments"] += 1
            previous, closed = engine, w[5:7] == ["0", "0"]
            count += 1
            shots[-1]["end"] = count
        elif line.startswith("QA player turn "):
            played.append(int(w[3]))
            hp.append(int(w[5]))
        elif line.startswith("QA hp "):
            changes.append(dict(turn=int(w[2]), frame=int(w[3]), hp=int(w[4]), previous=int(w[5])))
            if int(w[4]) < int(w[5]):
                lost.append(int(w[2]))
        elif line.startswith("QA contact "):
            contacts.append(dict(turn=int(w[2]), frame=int(w[3])))
        elif line.startswith("QA strike "):
            strikes.append((int(w[2]), w[5] == "block", w[7] == "True"))
        elif line.startswith("QA PASS "):
            final_hp = int(w[2])
    check(played == list(range(1, turns+1)), f"Combat incomplete. Played {played}")
    check(count and end == count and final_hp is not None, "Capture did not finish cleanly")
    check({s["turn"] for s in shots} == set(played)-set(skip),
          f"Expected turns {sorted(set(played)-set(skip))}, captured {[s['turn'] for s in shots]}. "
          "Only mark confirmed non-danmaku turns with --skip-empty.")
    hp.append(final_hp)
    for i, (before, after) in enumerate(zip(hp, hp[1:]), 1):
        if after < before:
            lost.append(i)
    return dict(frames=count, seconds=round(count/FPS, 4), chapters=shots, hp=hp,
                hp_loss_turns=sorted(set(lost)), hp_changes=changes, hit_events=contacts,
                kin_contacts=len(strikes),
                kin_blocks=sum(b for _, b, _ in strikes),
                kin_perfect=sum(b and p for _, b, p in strikes))


def ff(exe, *args, verbose=False):
    run = subprocess.run([exe, "-hide_banner", "-nostdin", "-y", "-v",
                          "info" if verbose else "error", *args],
                         stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    msg = run.stderr.decode("utf-8", "replace")
    if run.returncode:
        raise RuntimeError(f"FFmpeg failed ({run.returncode})\n{msg[-2400:]}")
    return run.stdout, msg


def meta(value):
    return re.sub(r"([\\=;#])", r"\\\1", value.replace("\n", " ").replace("\r", " "))


def encode(exe, work, target, report):
    chapters = report["chapters"]
    text = [";FFMETADATA1", "title=" + meta(report["encounter"] + " · Slay the Rune")]
    for clip in chapters:
        text.extend(["[CHAPTER]", f"TIMEBASE=1/{FPS}", f"START={clip['start']}",
                     f"END={clip['end']}", f"title={clip['turn']:02} · " + meta(clip["title"])])
    tags = work/"chapters.meta"
    tags.write_text("\n".join(text)+"\n", encoding="utf-8")
    keys = "expr:" + "+".join(f"eq(n,{clip['start']})" for clip in chapters)
    # Rebase integer frame indices. Matroska timecodes are rounded to milliseconds.
    filt = (f"settb=expr=1/{FPS},setpts=N,scale=in_range=pc:out_range=tv:"
            "out_color_matrix=bt709:flags=lanczos+accurate_rnd+full_chroma_int+full_chroma_inp,"
            "format=yuv420p,setsar=1")
    ff(exe, "-xerror", "-i", work/"rig.mkv", "-f", "ffmetadata", "-i", tags,
       "-map", "0:v:0", "-map_metadata", "1", "-map_chapters", "1", "-an",
       "-vf", filt, "-r", str(FPS), "-fps_mode", "cfr", "-c:v", "libx264",
       "-preset", "slow", "-crf", "13", "-profile:v", "high", "-level:v", "4.2",
       "-pix_fmt", "yuv420p", "-colorspace", "bt709", "-color_primaries", "bt709",
       "-color_trc", "bt709", "-color_range", "tv",
       "-bsf:v", "h264_metadata=colour_primaries=1:transfer_characteristics=1:matrix_coefficients=1:video_full_range_flag=0",
       "-x264-params", "aq-mode=3:aq-strength=0.85:ref=4:keyint=180:min-keyint=1:open-gop=0",
       "-force_key_frames", keys, "-maxrate", "44M", "-bufsize", "50M",
       "-video_track_timescale", "60000", "-progress", work/"encode.log",
       "-movflags", "+faststart", target)
    stats = dict(row.split("=", 1) for row in (work/"encode.log").read_text().splitlines() if "=" in row)
    check(stats.get("progress") == "end" and int(stats["frame"]) == report["frames"]
          and stats["drop_frames"] == stats["dup_frames"] == "0", f"Frame count mismatch: {stats}")


def mux(exe, work, video, output, frames):
    source = work/"mix.f32"
    check(source.stat().st_size == frames*800*2*4, "SFX length differs from video")
    effects = ("afade=t=in:d=0.005,afade=t=out:d=0.06:st=" + str(max(0, frames/FPS-0.06))
               + ",volume=1dB,alimiter=limit=0.80:attack=5:release=110:level=0:latency=1")
    ff(exe, "-i", video, "-f", "f32le", "-ar", "48000", "-ac", "2", "-i", source,
       "-map", "0:v:0", "-map", "1:a:0", "-map_metadata", "0", "-map_chapters", "0",
       "-c:v", "copy", "-af", effects, "-ar", "48000", "-ac", "2", "-c:a", "aac",
       "-b:a", "320k", "-metadata:s:a:0", "handler_name=Battle SFX", "-movflags", "+faststart", output)


def packets(exe, path, report, sound):
    raw, text = ff(exe, "-i", path, "-map", "0:v:0", "-c:v", "copy", "-f", "framecrc", "-", verbose=True)
    info = text.split("Stream mapping:")[0]
    check(all(tag in info for tag in ("1920x1080", "60 fps", "bt709", "yuv420p", "Video: h264")),
          f"Unexpected video stream\n{info[-900:]}")
    check(("Audio:" in info) == sound and (not sound or "48000 Hz, stereo" in info),
          "Unexpected audio format")
    expected = [c["start"] for c in report["chapters"]]
    actual = [float(x) for x in re.findall(r"Chapter #\d+:\d+: start ([\d.]+),", info)]
    check(len(actual) == len(expected) and all(abs(t - f/FPS) < .001 for t, f in zip(actual, expected)),
          "Chapter timestamps differ from recorded turns")
    lines = raw.decode().splitlines()
    num, den = map(int, next(l.split(":")[-1] for l in lines if l.startswith("#tb")).split("/"))
    rows = [l.split(",") for l in lines if l and not l.startswith("#")]
    pts = sorted(int(w[2]) for w in rows)
    check(len(rows) == report["frames"] and all(x*num*FPS == i*den for i,x in enumerate(pts))
          and all(int(w[3])*num*FPS == den for w in rows), "Frame times are not continuous 60 FPS")
    keyframes = {round(int(w[2])*num*FPS/den) for w in rows if len(w) == 6 or "F=0x1" in w[6]}
    check(set(expected) <= keyframes, "Chapter start is not a keyframe")
    return [w[5].strip() for w in rows]


def verify(exe, video, sound, report):
    checksums = packets(exe, video, report, False)
    if sound:
        check(checksums == packets(exe, sound, report, True), "Picture changed during audio mux")
        _, analysis = ff(exe, "-i", sound, "-vn", "-af", "ebur128=peak=true", "-f", "null", "-", verbose=True)
        summary = analysis.split("Integrated loudness:")[-1]
        loudness = re.search(r"I:\s+([-\d.]+) LUFS", summary)
        peak = re.search(r"Peak:\s+([-\d.]+) dBFS", summary)
        check(loudness and peak and float(loudness[1]) > -69 and float(peak[1]) < 0,
              "Silent or clipped SFX. Check event coverage and gain.")
        report["sfx"].update(lufs=float(loudness[1]), true_peak_db=float(peak[1]))
    # Full decode and a review sheet from final pixels. One row per chapter.
    frames = [f for c in report["chapters"] for f in (c["start"], (c["start"]+c["end"])//2, c["end"]-1)]
    check(len(set(frames)) == len(frames), "Danmaku too short to review")
    select = "+".join(f"eq(n,{f})" for f in frames)
    ff(exe, "-xerror", "-i", sound or video, "-map", "0:v:0", "-map", "0:a?", "-f", "null", "-",
       "-map", "0:v:0", "-vf", f"select='{select}',scale=480:270,tile=3x{len(frames)//3}",
       "-frames:v", "1", "-q:v", "2", video.parent/"review.jpg")
    report["verified"] = dict(size="1920x1080", fps=FPS, dropped=0, duplicated=0,
                              chapter_keyframes=len(report["chapters"]), decoded=True)
    report["files"] = {}
    for path in (video, sound):
        if path:
            with path.open("rb") as stream:
                digest = hashlib.file_digest(stream, "sha256").hexdigest()
            report["files"][path.name] = dict(bytes=path.stat().st_size, sha256=digest)

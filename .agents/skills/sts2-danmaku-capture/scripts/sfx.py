"""Replay recorded combat one-shots offline, using only the supplied game install."""
from collections import Counter, defaultdict
import ctypes as ct
import hashlib
from pathlib import Path
import re
import struct
import subprocess
import tempfile

import numpy as np


RATE = 48_000
SAMPLES = RATE // 60

# Keep these lists independent of the log. Never discover new sounds by globbing.
_CLIPS = frozenset("""
    alert.wav bell.wav cue_hit.wav graze.wav heavier_impact.wav hurt.wav
    Hit,Metal,Arrow,Chainmail_5.mp3 kin_leftblock.wav kin_rightblock.wav kin_highfive.wav
    snd_bell_bounce_short.wav snd_bell_bounce_short.ogg snd_great_shine.ogg snd_swing.wav snd_wing.wav
    ball_collide.wav ball_pocket.wav pool_break.wav impact.wav shot_and_soul.wav
    paper_rise.wav scratch.wav fall.wav stardrop.wav boost.wav arise.wav
    knight_cut.wav knight_rotating_line.wav snd_wideslash_low.wav snd_wideslash_low.ogg
    snd_knight_boxbreak.wav snd_knight_boxbreak.ogg snd_icespell.ogg snd_petrify.wav snd_splash.wav
    slash_firework.wav burst.wav rumble.wav soulbreak.wav soulapart.wav
    snd_noise.wav snd_spearrise.wav snd_closet_impact.ogg snd_impact.wav
    snd_bell.wav snd_bomb.wav snd_heartshot_dr_b.wav snd_chargeshot_fire.wav
    blue_jump.wav blue_jump_wall_left.wav blue_jump_wall_right.wav spring.wav
    blue_dash_pink_left.wav blue_dash_pink_right.wav blue_dash_red_left.wav
    blue_dash_red_right.wav platform_disintegrate.wav egg_touch.wav
    egg_get_1000.wav egg_laugh.wav egg_flyaway.wav secret_revealed.wav thing_booped.wav
    egg_wingflap_01.wav egg_wingflap_02.wav egg_wingflap_03.wav
    ceremonial_beast_star_spawn_164.wav ceremonial_beast_star_fly_165_rtl.wav
""".split())
_ATTACK = re.compile(r"event:/sfx/enemy/enemy_attacks/([a-z0-9_]+)/\1_[a-z0-9_]+")
_BANKS = ("Master.bank", "Master.strings.bank", "sfx.bank", "temp_sfx.bank")


def _events(log, frames, skipped):
    native, clips = defaultdict(list), defaultdict(list)
    with log.open(encoding="utf-8-sig", errors="replace") as lines:
        # Many off-stage events share the next frame's index while the counter is parked.
        drawn = {int(w[1]): (int(w[2]), int(w[3])) for row in lines
                 if row.startswith("FILM ") and (w := row.split())[1].isdigit()}
    with log.open(encoding="utf-8-sig", errors="replace") as lines:
        for row in lines:
            if not row.startswith(("FX\t", "VFX\t")):
                continue
            fields = row.rstrip("\r\n").split("\t")
            mod = fields[0] == "FX"
            try:
                if len(fields) != (7 if mod else 6):
                    raise ValueError
                frame = int(fields[2])  # Film index, without the gaps between turns.
                stamp = int(fields[1]), int(fields[3])
                pitch = float(fields[4]) if mod else 1.0
                gain = float(fields[-2])
                if not (0.1 <= pitch <= 8 and 0 < gain <= 16):
                    raise ValueError
            except ValueError:
                skipped["malformed or muted SFX"] += 1
                continue
            name = fields[-1]
            if not 0 <= frame < frames or drawn.get(frame) != stamp:
                skipped["outside film"] += 1
            elif mod and name in _CLIPS:
                clips[name, round(pitch * RATE)].append((frame, gain))
            elif not mod and _ATTACK.fullmatch(name) and len(name) <= 240:
                native[frame].append((name, gain))
            else:
                skipped["not on combat SFX allowlist"] += 1
    return native, clips


def _banks(pck):
    """Read only the desktop SFX banks from an unencrypted Godot v3 PCK."""
    names = {b"banks/desktop/" + n.encode(): n for n in _BANKS}
    index = {}
    with pck.open("rb") as f:
        def unpack(fmt):
            data = f.read(struct.calcsize(fmt))
            if len(data) != struct.calcsize(fmt):
                raise ValueError("Truncated game pack")
            return struct.unpack(fmt, data)

        magic, version, flags, start, directory = unpack("<4sI12xIQQ")
        if magic != b"GDPC" or version != 3 or flags & 1:
            raise ValueError("Unsupported game pack format for native SFX")
        f.seek(directory)
        count, = unpack("<I")
        for _ in range(count):
            length, = unpack("<I")
            if length > 65536:
                raise ValueError("Invalid game pack entry")
            name = names.get(f.read(length).rstrip(b"\0"))
            offset, size, digest, flags = unpack("<QQ16sI")
            if name:
                if flags or size > 512 * 1024**2:
                    raise ValueError("Unsupported SFX bank format")
                index[name] = start + offset, size, digest
        for name in _BANKS:
            if name not in index:
                if name == "temp_sfx.bank":
                    continue
                raise ValueError(f"Missing {name}")
            offset, size, digest = index[name]
            f.seek(offset)
            data = f.read(size)
            if len(data) != size or hashlib.md5(data, usedforsecurity=False).digest() != digest:
                raise ValueError(f"Invalid {name} checksum")
            yield data


def _version(dll):
    """FMOD stores the API version as packed decimal, e.g. 2.03.11 => 0x20311."""
    api = ct.WinDLL("version")
    length = api.GetFileVersionInfoSizeW(str(dll), None)
    info = ct.create_string_buffer(length)
    fixed, size = ct.POINTER(ct.c_uint32)(), ct.c_uint()
    if (not length or not api.GetFileVersionInfoW(str(dll), 0, length, info)
            or not api.VerQueryValueW(info, "\\", ct.byref(fixed), ct.byref(size))
            or size.value < 16 or fixed[0] != 0xFEEF04BD):
        raise ValueError("Cannot determine FMOD API version")
    parts = (fixed[2] >> 16, fixed[2] & 65535, fixed[3] >> 16, fixed[3] & 65535)
    major, minor, patch = parts[1:] if parts[0] == 0 else parts[:3]
    return int(f"{major}{minor:02}{patch:02}", 16)


def _native(game, wav, events, frames, skipped):
    """FMOD WAVWRITER_NRT advances once per update, independently of wall time."""
    ptr, ref = ct.c_void_p, ct.byref
    dll = game / "fmodstudio.dll"
    core = ct.WinDLL(str(game / "fmod.dll"))
    studio = ct.WinDLL(str(dll))

    def call(name, *args):
        rc = getattr(studio if name.startswith("Studio_") else core, "FMOD_" + name)(*args)
        if rc:
            raise RuntimeError(f"FMOD {name} failed ({rc})")

    system, mixer, group = ptr(), ptr(), ptr()
    call("Studio_System_Create", ref(system), _version(dll))

    def clock():
        t = ct.c_uint64()
        call("ChannelGroup_GetDSPClock", group, ref(t), None)
        return t.value

    try:
        call("Studio_System_GetCoreSystem", system, ref(mixer))
        call("System_SetOutput", mixer, 5)  # WAVWRITER_NRT
        call("System_SetSoftwareFormat", mixer, RATE, 3, 0)  # stereo
        call("System_SetDSPBufferSize", mixer, SAMPLES, 4)
        # Synchronous Studio update and Core MIX_FROM_UPDATE.
        call("Studio_System_Initialize", system, 256, 4, 2, str(wav).encode())
        block, buffers = ct.c_uint(), ct.c_int()
        call("System_GetDSPBufferSize", mixer, ref(block), ref(buffers))
        if block.value != SAMPLES:
            raise RuntimeError("FMOD DSP block does not match a 60 FPS frame")
        for bank in _banks(game / "SlayTheSpire2.pck"):
            handle = ptr()
            call("Studio_System_LoadBankMemory", system, bank, len(bank), 0, 0, ref(handle))
        descriptions = {}
        for path in dict.fromkeys(name for cues in events.values() for name, _ in cues):
            desc, once = ptr(), ct.c_int()
            result = studio.FMOD_Studio_System_GetEvent(system, path.encode(), ref(desc))
            if result:
                continue
            call("Studio_EventDescription_IsOneshot", desc, ref(once))
            if once.value:
                call("Studio_EventDescription_LoadSampleData", desc)
                descriptions[path] = desc
        call("Studio_System_FlushSampleLoading", system)
        call("System_GetMasterChannelGroup", mixer, ref(group))
        start = clock()  # Preloading writes a variable number of silent blocks.
        count = 0
        for frame in range(frames):
            for path, gain in events.get(frame, ()):
                if path not in descriptions:
                    skipped["missing or non-one-shot native SFX"] += 1
                    continue
                inst = ptr()
                call("Studio_EventDescription_CreateInstance", descriptions[path], ref(inst))
                try:
                    call("Studio_EventInstance_SetVolume", inst, ct.c_float(gain))
                    call("Studio_EventInstance_Start", inst)
                    count += 1
                finally:
                    call("Studio_EventInstance_Release", inst)
            call("Studio_System_Update", system)
        if clock() - start != frames * SAMPLES:
            raise RuntimeError("FMOD mixer clock diverged from the video")
        return start, count
    finally:
        call("Studio_System_Release", system)


def _decode(ffmpeg, path, rate):
    resample = f"aresample={RATE}:filter_size=64:phase_shift=12:cutoff=0.97"
    result = subprocess.run([
        str(ffmpeg), "-nostdin", "-v", "error", "-protocol_whitelist", "file,pipe",
        # Some shipped .ogg effects contain RIFF/WAVE data.
        "-format_whitelist", "wav,ogg,mp3", "-i", str(path), "-map", "0:a:0", "-vn",
        "-af", f"{resample},asetrate={rate},{resample}", "-ac", "2", "-f", "f32le", "pipe:1",
    ], capture_output=True)
    if result.returncode or not result.stdout or len(result.stdout) % 8:
        raise ValueError(f"Cannot decode {path.name}")
    return np.frombuffer(result.stdout, dtype="<f4").reshape(-1, 2)


def render(work: Path, game: Path, ffmpeg: Path, frames: int) -> dict:
    """Write exactly 800 interleaved stereo float32 samples per video frame."""
    if frames <= 0:
        raise ValueError("The film is empty")
    work, game = work.resolve(), game.resolve()
    skipped = Counter()
    native, clips = _events(work / "game.log", frames, skipped)
    n = frames * SAMPLES
    native_count = mod_count = 0
    with tempfile.TemporaryDirectory(dir=work) as tmp:
        mix = np.zeros((n, 2), dtype="<f4")
        if native:
            wav = Path(tmp) / "native.wav"
            start, native_count = _native(game, wav, native, frames, skipped)
            if native_count:
                pcm = _decode(ffmpeg, wav, RATE)
                if len(pcm) < start + n:
                    raise ValueError("Incomplete native SFX render")
                mix[:] = pcm[start:start + n]
                del pcm
        sounds = game / "mods/BBT_STR/audios/sounds"
        for (asset, rate), cues in clips.items():
            path = sounds / asset
            if not path.is_file() or not path.resolve().is_relative_to(game):
                skipped[f"missing local clip {asset}"] += len(cues)
                continue
            data = _decode(ffmpeg, path, rate)
            for frame, gain in cues:
                pos = frame * SAMPLES
                part = data[:n - pos]
                mix[pos:pos + len(part)] += part * gain
                mod_count += 1
        if not native_count and not mod_count:
            raise ValueError("No supported combat sound effects in this capture")
        if not np.isfinite(mix).all():
            raise ValueError("Invalid PCM in combat SFX")
        ready = Path(tmp) / "mix.f32"
        mix.tofile(ready)
        ready.replace(work / "mix.f32")
    return {"native": native_count, "mod": mod_count,
            "skipped": [f"{reason} ({count})" for reason, count in skipped.items()]}


if __name__ == "__main__":
    import json
    import sys
    work, game, ffmpeg = map(Path, sys.argv[1:4])
    summary = render(work, game, ffmpeg, int(sys.argv[4]))
    (work/"sfx.json").write_text(json.dumps(summary), encoding="utf-8")

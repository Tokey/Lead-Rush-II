"""Turn Unity gameplay captures into GIFs without guessing their playback speed.

Inputs: <run>/gif_<clip>/f_000.jpg plus report.txt, or frame_*.png plus
        gameplay_combat_timing_ms.txt from LR2ReadmeMediaRunner
Outputs: Docs/Media/gifs/<clip>.gif and Docs/Media/gameplay_combat.gif
Usage : python Tools/make_gameplay_gifs.py [run folder]
"""
from pathlib import Path
import math
import re
import sys

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "Docs" / "Media" / "gifs"
WIDTH = 640
DEFAULT_FRAME_MS = 85


def encode(files, out: Path, durations, still=None) -> None:
    if len(files) < 4:
        print("skip", out.name, len(files), "frames")
        return
    if len(files) != len(durations):
        raise ValueError(f"{out.name}: {len(files)} frames but {len(durations)} frame durations")
    frames = []
    for f in files:
        im = Image.open(f).convert("RGB")
        h = round(im.height * WIDTH / im.width)
        frames.append(im.resize((WIDTH, h), Image.LANCZOS))
    pal = frames[len(frames) // 2].quantize(colors=160, method=Image.Quantize.MEDIANCUT)
    q = [fr.quantize(palette=pal, dither=Image.Dither.FLOYDSTEINBERG) for fr in frames]
    out.parent.mkdir(parents=True, exist_ok=True)
    q[0].save(out, save_all=True, append_images=q[1:], duration=durations, loop=0, optimize=True)
    if still:
        Image.open(files[len(files) // 2]).convert("RGB").save(still)
    print(f"{out.relative_to(ROOT)}: {len(q)} frames, {sum(durations) / 1000:.2f}s, {out.stat().st_size // 1024} KB")


def build(clip_dir: Path, frame_ms: int) -> None:
    files = sorted(clip_dir.glob("f_*.jpg"))
    name = clip_dir.name.replace("gif_", "")
    OUT.mkdir(parents=True, exist_ok=True)
    durations = [frame_ms] * len(files)
    encode(files, OUT / f"{name}.gif", durations, OUT / f"{name}_still.png")
    if name == "gunfight":
        encode(files, ROOT / "Docs" / "Media" / "gameplay_combat.gif", durations)


def build_combat_sequence(run: Path) -> None:
    files = sorted(run.glob("frame_*.jpg"))
    if not files:
        files = sorted(run.glob("frame_*.png"))
    timing_path = run / "gameplay_combat_timing_ms.txt"
    if not files and not timing_path.exists():
        return
    if not timing_path.exists():
        raise FileNotFoundError(f"Missing measured frame timings: {timing_path}")
    raw_durations = [
        float(line.strip())
        for line in timing_path.read_text(encoding="utf-8").splitlines()
        if line.strip()
    ]
    if len(files) != len(raw_durations):
        raise ValueError(f"{run}: {len(files)} frames but {len(raw_durations)} frame durations")
    median_ms = sorted(raw_durations)[len(raw_durations) // 2]
    if median_ms > 150:
        print(
            f"skip gameplay_combat.gif: measured median frame interval {median_ms:.1f}ms "
            f"({1000 / median_ms:.1f} fps) is too slow for the main clip"
        )
        return
    durations = [max(10, math.ceil(ms / 10) * 10) for ms in raw_durations]
    output = ROOT / "Docs" / "Media" / "gameplay_combat.gif"
    encode(files, output, durations)


def main() -> None:
    run = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "Logs" / "LR2_AimTest_C15"
    report = run / "report.txt"
    if report.exists():
        clips = {
            name: max(10, math.ceil(float(seconds) * 100 / int(frames)) * 10)
            for name, frames, seconds in re.findall(
                r"GIF \[([^\]]+)\] (\d+) frames in ([0-9.]+) s",
                report.read_text(encoding="utf-8"),
            )
            if int(frames) >= 4
        }
        clip_dirs = ((run / f"gif_{name}", frame_ms) for name, frame_ms in clips.items())
    else:
        clip_dirs = ((d, DEFAULT_FRAME_MS) for d in sorted(run.glob("gif_*")))
    for clip_dir, frame_ms in clip_dirs:
        if clip_dir.is_dir():
            build(clip_dir, frame_ms)
    build_combat_sequence(run)


if __name__ == "__main__":
    main()

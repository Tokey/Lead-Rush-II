#!/usr/bin/env python3
"""
3-repeat A/B performance benchmark & telemetry parser for B236.

Usage:
  py -3 Tools/b236_perf_bench.py --parse-only Logs/LR2_HLI3_Tel_v3i76
  py -3 Tools/b236_perf_bench.py --compare <before_dir> <after_dir>
  py -3 Tools/b236_perf_bench.py --run --out Logs/b236_base --scene LR2_Saltworks --repeats 3
"""
from __future__ import annotations

import argparse
import json
import math
import pathlib
import subprocess
from collections import defaultdict

DEFAULT_EXE = pathlib.Path(r"H:\Unity Projects\GitHub Repos\LeadRush 2\_Local\LR2_HLI_Bench\Lead Rush II.exe")


def parse_timing_txt(path: pathlib.Path) -> dict:
    out = {}
    for line in path.read_text(encoding="utf-8", errors="ignore").splitlines():
        if "=" not in line:
            continue
        k, v = line.split("=", 1)
        out[k.strip()] = v.strip()
    return out


def collect_runs(root: pathlib.Path) -> dict[str, list[dict]]:
    by_scene: dict[str, list[dict]] = defaultdict(list)
    timing_by_dir: dict[pathlib.Path, dict[str, dict]] = defaultdict(dict)
    for txt in sorted(root.rglob("*_frame_timing.txt")):
        t = parse_timing_txt(txt)
        sc = t.get("scene", "")
        if sc:
            timing_by_dir[txt.parent][sc] = t

    metas = sorted(root.rglob("Meta_*.json"))
    if metas:
        for mp in metas:
            m = json.loads(mp.read_text(encoding="utf-8"))
            sc = m.get("scene", "Unknown")
            fd = m.get("frameDelivery", {})
            row = {
                "scene": sc,
                "avgFrameMs": float(fd.get("avgFrameMs", 0.0)),
                "p95FrameMs": float(fd.get("p95FrameMs", 0.0)),
                "p99FrameMs": float(fd.get("p99FrameMs", 0.0)),
                "slowFrames33ms": int(fd.get("slowFrames33ms", 0)),
                "measuredSampleHz": float(m.get("measuredSampleHz", 0.0)),
                "avgCpuMs": float(fd.get("avgCpuMs", 0.0)),
                "avgGpuMs": float(fd.get("avgGpuMs", 0.0)),
                "p99GpuMs": float(fd.get("p99GpuMs", 0.0)),
                "upscaler": "-",
                "renderScalePercent": 100.0,
                "quality": "-",
            }
            # Match timing file in same dir or parent
            t = timing_by_dir.get(mp.parent, {}).get(sc) or timing_by_dir.get(mp.parent.parent, {}).get(sc)
            if t:
                row["avgCpuMs"] = float(t.get("avgCpuMs", 0.0))
                row["avgGpuMs"] = float(t.get("avgGpuMs", 0.0))
                row["p99GpuMs"] = float(t.get("p99GpuMs", 0.0))
                row["upscaler"] = t.get("upscaler", "-")
                row["renderScalePercent"] = float(t.get("renderScalePercent", 100.0))
                row["quality"] = t.get("quality", "-")
            by_scene[sc].append(row)
    else:
        for d, scenes in sorted(timing_by_dir.items()):
            for sc, t in sorted(scenes.items()):
                by_scene[sc].append({
                    "scene": sc,
                    "avgFrameMs": float(t.get("avgFrameMs", 0.0)),
                    "p95FrameMs": 0.0,
                    "p99FrameMs": float(t.get("p99FrameMs", 0.0)),
                    "slowFrames33ms": 0,
                    "measuredSampleHz": 1000.0 / max(0.01, float(t.get("avgFrameMs", 16.67))),
                    "avgCpuMs": float(t.get("avgCpuMs", 0.0)),
                    "avgGpuMs": float(t.get("avgGpuMs", 0.0)),
                    "p99GpuMs": float(t.get("p99GpuMs", 0.0)),
                    "upscaler": t.get("upscaler", "-"),
                    "renderScalePercent": float(t.get("renderScalePercent", 100.0)),
                    "quality": t.get("quality", "-"),
                })
    return by_scene


def mean_sd(vals: list[float]) -> tuple[float, float]:
    n = len(vals)
    if n == 0:
        return 0.0, 0.0
    mu = sum(vals) / n
    if n < 2:
        return mu, 0.0
    var = sum((v - mu) ** 2 for v in vals) / (n - 1)
    return mu, math.sqrt(var)


def summarize(by_scene: dict[str, list[dict]]) -> dict[str, dict]:
    out = {}
    print("| Scene | N | Avg ms (SD) | p95 ms | p99 ms | Hz (SD) | CPU ms | GPU ms | Quality / Upscaler |")
    print("|---|---:|---:|---:|---:|---:|---:|---:|---|")
    for sc in sorted(by_scene):
        rows = by_scene[sc]
        avg_m, avg_sd = mean_sd([r["avgFrameMs"] for r in rows])
        p95_m, _ = mean_sd([r["p95FrameMs"] for r in rows])
        p99_m, _ = mean_sd([r["p99FrameMs"] for r in rows])
        hz_m, hz_sd = mean_sd([r["measuredSampleHz"] for r in rows])
        cpu_m, _ = mean_sd([r["avgCpuMs"] for r in rows])
        gpu_m, _ = mean_sd([r["avgGpuMs"] for r in rows])
        q = rows[-1]["quality"]
        up = rows[-1]["upscaler"]
        warn = " [HZ_OUT_OF_RANGE]" if (hz_m > 0 and (hz_m < 82.0 or hz_m > 155.0)) else ""
        print(f"| {sc} | {len(rows)} | {avg_m:.3f} ({avg_sd:.3f}) | {p95_m:.3f} | {p99_m:.3f} | {hz_m:.1f} ({hz_sd:.1f}){warn} | {cpu_m:.2f} | {gpu_m:.2f} | {q} / {up} |")
        out[sc] = {"n": len(rows), "avg": avg_m, "sd": avg_sd, "p99": p99_m, "hz": hz_m, "cpu": cpu_m, "gpu": gpu_m}
    return out


def compare_dirs(before_dir: pathlib.Path, after_dir: pathlib.Path) -> int:
    print(f"=== BEFORE: {before_dir} ===")
    b = summarize(collect_runs(before_dir))
    print(f"\n=== AFTER: {after_dir} ===")
    a = summarize(collect_runs(after_dir))
    print("\n=== DELTA (AFTER - BEFORE) ===")
    print("| Scene | Delta ms | Delta % | Exceeds 1 SD | Bench Hz Status |")
    print("|---|---:|---:|---|---|")
    for sc in sorted(set(b) & set(a)):
        d_ms = a[sc]["avg"] - b[sc]["avg"]
        pct = 100.0 * d_ms / max(1e-6, b[sc]["avg"])
        sd = max(b[sc]["sd"], a[sc]["sd"])
        sig = "YES" if (sd == 0.0 or abs(d_ms) > sd) else "NO (inside noise)"
        hz = a[sc]["hz"]
        hz_ok = "OK (82..155)" if 82.0 <= hz <= 155.0 else f"OUT ({hz:.1f} Hz)"
        print(f"| {sc} | {d_ms:+.3f} | {pct:+.1f}% | {sig} | {hz_ok} |")
    return 0


def run_bench(args: argparse.Namespace) -> int:
    exe = pathlib.Path(args.exe)
    if not exe.exists():
        raise FileNotFoundError(f"Executable not found: {exe}")
    out_root = pathlib.Path(args.out)
    out_root.mkdir(parents=True, exist_ok=True)
    for i in range(1, args.repeats + 1):
        rdir = out_root / f"run_{i:02d}"
        rdir.mkdir(parents=True, exist_ok=True)
        cmd = [
            str(exe),
            "-lr2AimBench",
            "-lr2BenchScene", args.scene,
            "-lr2BenchSeconds", str(args.seconds),
            "-lr2Quality", args.quality,
            "-lr2OutDir", str(rdir.resolve()),
            "-lr2P3Dir", str(rdir.resolve()),
            "-lr2Mute",
            "-lr2QuitOnDone",
        ]
        if args.legacy_lighting:
            cmd.append("-lr2LegacyLighting")
        cmd += args.extra.split()
        print(f"[Run {i}/{args.repeats}] {' '.join(cmd)}")
        rc = subprocess.run(cmd, check=False).returncode
        if rc != 0:
            print(f"[Run {i}] exited with {rc}")
            return rc
    summarize(collect_runs(out_root))
    return 0


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--parse-only", type=pathlib.Path, default=None)
    ap.add_argument("--compare", nargs=2, type=pathlib.Path, default=None)
    ap.add_argument("--run", action="store_true")
    ap.add_argument("--exe", type=pathlib.Path, default=DEFAULT_EXE)
    ap.add_argument("--out", type=pathlib.Path, default=pathlib.Path("Logs/b236_bench"))
    ap.add_argument("--scene", default="LR2_Saltworks")
    ap.add_argument("--seconds", type=int, default=45)
    ap.add_argument("--quality", default="Balanced")
    ap.add_argument("--repeats", type=int, default=3)
    ap.add_argument("--legacy-lighting", action="store_true")
    ap.add_argument("--extra", default="", help='more arguments for the game, for example --extra="-lr2Look -lr2WeaponFxV2": a scripted run leaves the new look and effects out otherwise')
    args = ap.parse_args()

    if args.parse_only is not None:
        summarize(collect_runs(args.parse_only))
        return 0
    if args.compare is not None:
        return compare_dirs(args.compare[0], args.compare[1])
    if args.run:
        return run_bench(args)
    ap.print_help()
    return 1


if __name__ == "__main__":
    raise SystemExit(main())

#!/usr/bin/env python3
"""Quantitative weapon audio audit for B240 (read-only over Assets/LR2/Audio and WA_*.asset)."""
from __future__ import annotations

import hashlib
import json
import math
import pathlib
import re
import wave
from collections import defaultdict

import numpy as np

ROOT = pathlib.Path(__file__).resolve().parent.parent
AUDIO_WEAPONS = ROOT / "Assets/LR2/Audio/Weapons"
AUDIO_COMMON = ROOT / "Assets/LR2/Audio/Common"
WA_DIR = ROOT / "Assets/LR2/Data/Weapons"
OUT_JSON = ROOT / "Logs/b240_audio_audit.json"

THRESH_40DB = 10.0 ** (-40.0 / 20.0)  # 0.01


def read_wav_float(path: pathlib.Path) -> tuple[np.ndarray, int]:
    """Return (samples float64 in [-1, 1] shaped (N, C), sample_rate)."""
    with wave.open(str(path), "rb") as wf:
        ch = wf.getnchannels()
        sw = wf.getsampwidth()
        sr = wf.getframerate()
        n = wf.getnframes()
        raw = wf.readframes(n)
    if sw == 1:
        x = (np.frombuffer(raw, dtype=np.uint8).astype(np.float64) - 128.0) / 128.0
    elif sw == 2:
        x = np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
    elif sw == 3:
        b = np.frombuffer(raw, dtype=np.uint8).reshape(-1, 3)
        v = (b[:, 0].astype(np.int32) | (b[:, 1].astype(np.int32) << 8) | (b[:, 2].astype(np.int32) << 16))
        v = np.where(v >= 0x800000, v - 0x1000000, v)
        x = v.astype(np.float64) / 8388608.0
    elif sw == 4:
        x = np.frombuffer(raw, dtype=np.int32).astype(np.float64) / 2147483648.0
    else:
        raise ValueError(f"Unsupported sample width {sw} in {path}")
    return x.reshape(-1, ch), sr


def analyze_clip(path: pathlib.Path) -> dict:
    x, sr = read_wav_float(path)
    n, ch = x.shape
    mono = np.mean(x, axis=1) if ch > 1 else x[:, 0]
    abs_m = np.abs(mono)
    peak = float(np.max(np.abs(x))) if n > 0 else 0.0
    peak_dbfs = 20.0 * math.log10(max(1e-9, peak))
    clipped = int(np.sum(np.abs(x) >= 0.999))

    above = np.flatnonzero(abs_m >= THRESH_40DB)
    lead_idx = int(above[0]) if len(above) > 0 else n
    tail_idx = int(above[-1]) if len(above) > 0 else 0
    lead_ms = 1000.0 * lead_idx / sr
    tail_sec = (tail_idx + 1) / sr
    trans_idx = int(np.argmax(abs_m)) if n > 0 else 0
    trans_ms = 1000.0 * trans_idx / sr

    full_rms = float(np.sqrt(np.mean(mono * mono))) if n > 0 else 0.0
    full_rms_db = 20.0 * math.log10(max(1e-9, full_rms))
    if tail_idx >= lead_idx and len(above) > 0:
        seg = mono[lead_idx : tail_idx + 1]
        act_rms = float(np.sqrt(np.mean(seg * seg)))
    else:
        seg = mono
        act_rms = full_rms
    act_rms_db = 20.0 * math.log10(max(1e-9, act_rms))

    sub60_ratio = 0.0
    centroid_hz = 0.0
    if len(seg) >= 64:
        win = np.hanning(len(seg))
        spec = np.abs(np.fft.rfft(seg * win)) ** 2
        freqs = np.fft.rfftfreq(len(seg), d=1.0 / sr)
        band_all = (freqs >= 20.0) & (freqs <= 20000.0)
        band_sub = (freqs >= 20.0) & (freqs <= 60.0)
        tot_p = float(np.sum(spec[band_all]))
        if tot_p > 1e-12:
            sub60_ratio = float(np.sum(spec[band_sub])) / tot_p
            centroid_hz = float(np.sum(freqs[band_all] * spec[band_all]) / tot_p)

    md5 = hashlib.md5(path.read_bytes()).hexdigest()
    return {
        "file": path.name,
        "relPath": path.relative_to(ROOT).as_posix(),
        "channels": ch,
        "sampleRate": sr,
        "durationMs": round(1000.0 * n / sr, 2),
        "leadMs": round(lead_ms, 2),
        "transientMs": round(trans_ms, 2),
        "tailAudibleSec": round(tail_sec, 3),
        "fullRmsDbfs": round(full_rms_db, 2),
        "activeRmsDbfs": round(act_rms_db, 2),
        "peakDbfs": round(peak_dbfs, 2),
        "clippedSamples": clipped,
        "sub60Ratio": round(sub60_ratio, 4),
        "centroidHz": round(centroid_hz, 1),
        "md5": md5,
    }


def load_guid_map() -> dict[str, str]:
    guids = {}
    for meta in list(AUDIO_WEAPONS.rglob("*.wav.meta")) + list(AUDIO_COMMON.rglob("*.wav.meta")):
        m = re.search(r"^guid:\s*([0-9a-fA-F]{32})", meta.read_text(encoding="utf-8", errors="ignore"), re.M)
        if m:
            guids[m.group(1).lower()] = meta.with_suffix("").relative_to(ROOT).as_posix()
    return guids


def parse_wa_references(guid_map: dict[str, str]) -> tuple[dict[str, set[str]], set[str]]:
    by_wa: dict[str, set[str]] = {}
    all_ref: set[str] = set()
    for wa in sorted(WA_DIR.glob("WA_*.asset")):
        refs = set()
        for m in re.finditer(r"guid:\s*([0-9a-fA-F]{32})", wa.read_text(encoding="utf-8", errors="ignore")):
            g = m.group(1).lower()
            if g in guid_map:
                refs.add(guid_map[g])
                all_ref.add(guid_map[g])
        by_wa[wa.stem] = refs
    return by_wa, all_ref


def main() -> int:
    guid_map = load_guid_map()
    by_wa, all_ref = parse_wa_references(guid_map)

    groups: dict[str, list[dict]] = defaultdict(list)
    for wav in sorted(AUDIO_WEAPONS.rglob("*.wav")):
        rel = wav.relative_to(AUDIO_WEAPONS)
        if len(rel.parts) >= 3:
            key = f"{rel.parts[0]}/{rel.parts[1]}"
        else:
            key = rel.parts[0]
        info = analyze_clip(wav)
        info["referencedByWA"] = info["relPath"] in all_ref
        groups[key].append(info)

    for sub in ("adsIn", "adsOut"):
        d = AUDIO_COMMON / sub
        if d.exists():
            for wav in sorted(d.glob("*.wav")):
                info = analyze_clip(wav)
                info["referencedByWA"] = False
                groups[f"Common/{sub}"].append(info)

    summary = {}
    print("| Set | Clips | Unique MD5 | Active RMS | Max Peak | Max Lead ms | Mean Tail s | Clipped | Status |")
    print("|---|---:|---:|---:|---:|---:|---:|---:|---|")
    for k in sorted(groups):
        items = groups[k]
        uniq = len({c["md5"] for c in items})
        mean_rms = sum(c["activeRmsDbfs"] for c in items) / len(items)
        max_peak = max(c["peakDbfs"] for c in items)
        max_lead = max(c["leadMs"] for c in items)
        mean_tail = sum(c["tailAudibleSec"] for c in items) / len(items)
        tot_clip = sum(c["clippedSamples"] for c in items)
        flags = []
        if max_lead > 12.0:
            flags.append(f"LEAD({max_lead:.1f}ms)")
        if tot_clip > 0:
            flags.append(f"CLIP({tot_clip})")
        if max_peak > -0.9:
            flags.append(f"PEAK({max_peak:.1f})")
        if any(s in k for s in ("/firePlayer", "/fireNpc")) and "Suppressed" not in k and uniq < 4:
            flags.append(f"LOW_VAR({uniq})")
        status = "PASS" if not flags else "FAIL: " + ",".join(flags)
        summary[k] = {
            "clips": len(items),
            "uniqueMd5": uniq,
            "meanActiveRmsDbfs": round(mean_rms, 2),
            "maxPeakDbfs": round(max_peak, 2),
            "maxLeadMs": round(max_lead, 2),
            "meanTailAudibleSec": round(mean_tail, 3),
            "clippedSamples": tot_clip,
            "meanSub60Ratio": round(sum(c["sub60Ratio"] for c in items) / len(items), 4),
            "meanCentroidHz": round(sum(c["centroidHz"] for c in items) / len(items), 1),
            "referencedCount": sum(1 for c in items if c["referencedByWA"]),
            "status": status,
        }
        print(f"| {k} | {len(items)} | {uniq} | {mean_rms:.1f} dBFS | {max_peak:.2f} | {max_lead:.1f} | {mean_tail:.3f} | {tot_clip} | {status} |")

    orphans = [c["relPath"] for items in groups.values() for c in items if "Weapons/" in c["relPath"] and not c["referencedByWA"]]
    print(f"\nOrphaned weapon clips (not in any WA_*.asset): {len(orphans)}")
    for o in orphans[:12]:
        print(f"  - {o}")

    OUT_JSON.parent.mkdir(parents=True, exist_ok=True)
    OUT_JSON.write_text(json.dumps({"summary": summary, "groups": groups, "orphans": orphans, "waCounts": {k: len(v) for k, v in by_wa.items()}}, indent=2), encoding="utf-8")
    print(f"Wrote {OUT_JSON.relative_to(ROOT).as_posix()}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

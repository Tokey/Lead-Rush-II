#!/usr/bin/env python3
"""
Deterministic DSP repair & variant pipeline for B240 weapon audio.

Default mode is --dry-run (reads Assets/LR2/Audio, prints planned repairs, modifies nothing).
Pass --apply to back up originals to Logs/b240_audio_backup/ (first run only) and write
repaired private WAVs plus optional --export-stats <json_path>.
"""
from __future__ import annotations

import argparse
import json
import math
import pathlib
import shutil
import wave

import numpy as np
from scipy import signal

ROOT = pathlib.Path(__file__).resolve().parent.parent
AUDIO_ROOT = ROOT / "Assets/LR2/Audio"
BACKUP_ROOT = ROOT / "Logs/b240_audio_backup"
SEED = 20261215


def read_wav(path: pathlib.Path) -> tuple[np.ndarray, int]:
    with wave.open(str(path), "rb") as wf:
        ch, sw, sr, n = wf.getnchannels(), wf.getsampwidth(), wf.getframerate(), wf.getnframes()
        raw = wf.readframes(n)
    if sw == 2:
        x = np.frombuffer(raw, dtype=np.int16).astype(np.float64) / 32768.0
    elif sw == 3:
        b = np.frombuffer(raw, dtype=np.uint8).reshape(-1, 3)
        v = b[:, 0].astype(np.int32) | (b[:, 1].astype(np.int32) << 8) | (b[:, 2].astype(np.int32) << 16)
        v = np.where(v >= 0x800000, v - 0x1000000, v)
        x = v.astype(np.float64) / 8388608.0
    elif sw == 4:
        x = np.frombuffer(raw, dtype=np.int32).astype(np.float64) / 2147483648.0
    else:
        raise ValueError(f"Unsupported width {sw} in {path}")
    return x.reshape(-1, ch), sr


def write_wav_16(path: pathlib.Path, x: np.ndarray, sr: int) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    y = np.clip(x, -1.0, 1.0)
    pcm = np.round(y * 32767.0).astype(np.int16)
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(x.shape[1])
        wf.setsampwidth(2)
        wf.setframerate(sr)
        wf.writeframes(pcm.tobytes())


def active_metrics(x: np.ndarray, sr: int) -> tuple[float, float, float, float, float]:
    """Return (lead_ms, transient_ms, tail_sec, active_rms_db, peak_db)."""
    mono = np.mean(x, axis=1) if x.shape[1] > 1 else x[:, 0]
    abs_m = np.abs(mono)
    n = len(mono)
    above = np.flatnonzero(abs_m >= 0.01)
    i0 = int(above[0]) if len(above) > 0 else 0
    i1 = int(above[-1]) if len(above) > 0 else max(0, n - 1)
    lead_ms = 1000.0 * i0 / sr
    trans_ms = 1000.0 * (int(np.argmax(abs_m)) if n > 0 else 0) / sr
    tail_sec = (i1 + 1) / sr
    seg = mono[i0 : i1 + 1] if i1 >= i0 and len(above) > 0 else mono
    rms = float(np.sqrt(np.mean(seg * seg))) if len(seg) > 0 else 0.0
    peak = float(np.max(np.abs(x))) if n > 0 else 0.0
    return lead_ms, trans_ms, tail_sec, 20.0 * math.log10(max(1e-9, rms)), 20.0 * math.log10(max(1e-9, peak))


def trim_leading_silence(x: np.ndarray, sr: int, max_lead_ms: float = 6.0, preroll_ms: float = 2.0) -> np.ndarray:
    mono = np.mean(x, axis=1) if x.shape[1] > 1 else x[:, 0]
    above = np.flatnonzero(np.abs(mono) >= 0.01)
    if len(above) == 0:
        return x
    i0 = int(above[0])
    if (1000.0 * i0 / sr) <= max_lead_ms:
        return x
    pre = int(round(preroll_ms * sr / 1000.0))
    start = max(0, i0 - pre)
    y = x[start:].copy()
    fade = min(len(y), max(1, int(round(0.002 * sr))))
    w = 0.5 * (1.0 - np.cos(np.pi * np.arange(fade) / fade))
    y[:fade] *= w[:, None]
    return y


def trim_core_tail(x: np.ndarray, sr: int, max_dur_s: float = 0.65, min_dur_s: float = 0.45) -> np.ndarray:
    if len(x) / sr <= max_dur_s:
        return x
    mono = np.mean(x, axis=1) if x.shape[1] > 1 else x[:, 0]
    thresh45 = 10.0 ** (-45.0 / 20.0)
    above = np.flatnonzero(np.abs(mono) >= thresh45)
    keep_s = max(min_dur_s, ((int(above[-1]) + 1) / sr + 0.05) if len(above) > 0 else min_dur_s)
    keep_n = min(len(x), max(int(round(min_dur_s * sr)), int(round(keep_s * sr))))
    y = x[:keep_n].copy()
    fade = min(len(y), int(round(0.035 * sr)))
    if fade > 1:
        w = 0.5 * (1.0 + np.cos(np.pi * np.arange(fade) / fade))
        y[-fade:] *= w[:, None]
    return y


def soft_limit(x: np.ndarray, ceil_db: float = -1.0, knee_db: float = -2.5) -> np.ndarray:
    ceil = 10.0 ** (ceil_db / 20.0)
    knee = 10.0 ** (knee_db / 20.0)
    ax = np.abs(x)
    over = ax > knee
    if not np.any(over):
        return x
    head = max(1e-6, ceil - knee)
    y = x.copy()
    compressed = knee + head * np.tanh((ax[over] - knee) / head)
    y[over] = np.sign(x[over]) * np.minimum(ceil, compressed)
    return np.clip(y, -ceil, ceil)


def normalize_active_rms(x: np.ndarray, sr: int, target_db: float, ceil_db: float = -1.0) -> np.ndarray:
    _, _, _, act_db, _ = active_metrics(x, sr)
    gain = 10.0 ** ((target_db - act_db) / 20.0)
    return soft_limit(x * gain, ceil_db=ceil_db)


def butter_lp(x: np.ndarray, sr: int, cutoff_hz: float, order: int = 2) -> np.ndarray:
    nyq = 0.5 * sr
    if cutoff_hz >= nyq * 0.92:
        return x
    sos = signal.butter(order, cutoff_hz / nyq, btype="low", output="sos")
    return signal.sosfilt(sos, x, axis=0)


def butter_hp(x: np.ndarray, sr: int, cutoff_hz: float, order: int = 2) -> np.ndarray:
    sos = signal.butter(order, cutoff_hz / (0.5 * sr), btype="high", output="sos")
    return signal.sosfiltfilt(sos, x, axis=0)


def eq_variant(x: np.ndarray, sr: int, idx: int, rng: np.random.Generator) -> np.ndarray:
    """Create a subtle, distinct acoustic variation using shelf/peaking tilt + micro early reflection."""
    y = x.copy()
    # Deterministic spectral tilt via low/high band blend
    sos_lo = signal.butter(1, 900.0 / (0.5 * sr), btype="low", output="sos")
    sos_hi = signal.butter(1, 2800.0 / (0.5 * sr), btype="high", output="sos")
    lo_db = float(rng.uniform(-1.6, 1.6))
    hi_db = float(rng.uniform(-1.8, 1.8))
    lo = signal.sosfilt(sos_lo, x, axis=0) * (10.0 ** (lo_db / 20.0) - 1.0)
    hi = signal.sosfilt(sos_hi, x, axis=0) * (10.0 ** (hi_db / 20.0) - 1.0)
    y = y + 0.6 * lo + 0.6 * hi
    # Micro early-reflection tap (2..6 ms at -19 dB)
    tap_ms = 2.0 + (idx % 6) * 0.7 + float(rng.uniform(0.0, 0.5))
    d = max(1, int(round(tap_ms * sr / 1000.0)))
    if d < len(y):
        y[d:] += x[:-d] * (10.0 ** (-19.0 / 20.0))
    return y


def synth_pistol_unsup(sr: int, rng: np.random.Generator) -> np.ndarray:
    n = int(round(0.46 * sr))
    t = np.arange(n, dtype=np.float64) / sr
    # 2 ms pre-roll, sharp .45 ACP impulse + slide thump + crisp air crack
    pre = int(round(0.002 * sr))
    w = np.zeros(n, dtype=np.float64)
    tt = t[pre:] - t[pre]
    crack = rng.normal(0.0, 1.0, len(tt)) * np.exp(-tt / 0.012)
    body = rng.normal(0.0, 1.0, len(tt)) * np.exp(-tt / 0.045)
    body = butter_lp(body[:, None], sr, 2400.0)[:, 0]
    thump = np.sin(2.0 * np.pi * (145.0 * np.exp(-tt * 14.0) + 58.0) * tt) * np.exp(-tt / 0.032)
    tail = rng.normal(0.0, 1.0, len(tt)) * np.exp(-tt / 0.14)
    tail = butter_lp(tail[:, None], sr, 1800.0)[:, 0] * 0.22
    sig = 0.85 * crack + 0.65 * body + 0.70 * thump + tail
    w[pre:] = sig
    # Make stereo with subtle width on tail
    l = w
    r = np.roll(w, int(round(0.00025 * sr)))
    return np.stack([l, r], axis=1)


def pistol_from_recordings(rifle: np.ndarray, sr: int, slide: np.ndarray, slide_sr: int, idx: int) -> np.ndarray:
    """Unsuppressed .45 shot out of two recordings: the crack of a rifle's first shot, played faster and cut short (a pistol
    burns far less powder, so the blast is higher and over sooner), and the slide and body of the suppressed pistol."""
    rate = 1.20 + 0.02 * ((idx * 5) % 6 - 2.5)
    up, down = 1000, int(round(1000 * rate))
    x = signal.resample_poly(trim_leading_silence(rifle, sr), up, down, axis=0)
    x = butter_hp(x, sr, 95.0)
    if slide_sr != sr:
        slide = signal.resample_poly(slide, sr, slide_sr, axis=0)
    slide = trim_leading_silence(slide, sr)
    n = int(0.46 * sr)
    def fit(y: np.ndarray) -> np.ndarray:
        if y.shape[1] == 1:
            y = np.repeat(y, 2, axis=1)
        z = np.zeros((n, 2))
        z[:min(n, len(y))] = y[:n, :2]
        return z
    x, slide = fit(x), fit(slide)
    t = np.arange(n) / sr
    x *= np.where(t < 0.012, 1.0, np.exp(-(t - 0.012) / 0.075))[:, None]
    x /= max(1e-9, np.abs(x).max())
    slide /= max(1e-9, np.abs(slide).max())
    y = x + 0.42 * slide
    fade = int(0.03 * sr)
    y[-fade:] *= np.linspace(1.0, 0.0, fade)[:, None]
    return y


def synth_pistol_mech(sr: int, ads: bool, rng: np.random.Generator) -> np.ndarray:
    n = int(round(0.14 * sr))
    t = np.arange(n, dtype=np.float64) / sr
    noise = rng.normal(0.0, 1.0, n)
    f0 = 3200.0 if ads else 2600.0
    click1 = np.sin(2.0 * np.pi * f0 * t) * np.exp(-t / 0.007)
    click2 = np.sin(2.0 * np.pi * (f0 * 1.42) * np.maximum(0.0, t - 0.018)) * np.exp(-np.maximum(0.0, t - 0.018) / 0.009) * (t >= 0.018)
    s = 0.5 * click1 + 0.35 * click2 + 0.25 * butter_hp(noise[:, None], sr, 1500.0)[:, 0] * np.exp(-t / 0.014)
    return np.stack([s, s], axis=1)


def synth_pistol_dryfire(sr: int, rng: np.random.Generator) -> np.ndarray:
    n = int(round(0.09 * sr))
    t = np.arange(n, dtype=np.float64) / sr
    s = np.sin(2.0 * np.pi * 2900.0 * t) * np.exp(-t / 0.004) + 0.4 * rng.normal(0.0, 1.0, n) * np.exp(-t / 0.005)
    return s[:, None]


def synth_pistol_casing(sr: int, rng: np.random.Generator) -> np.ndarray:
    n = int(round(0.28 * sr))
    t = np.arange(n, dtype=np.float64) / sr
    s = np.zeros(n, dtype=np.float64)
    for bounce, delay in enumerate((0.002, 0.065, 0.135)):
        idx = int(round(delay * sr))
        if idx >= n:
            continue
        tb = t[idx:] - delay
        amp = 0.65 * (0.52 ** bounce)
        f1 = float(rng.uniform(4400.0, 5600.0))
        f2 = f1 * 1.37
        ping = (np.sin(2.0 * np.pi * f1 * tb) + 0.6 * np.sin(2.0 * np.pi * f2 * tb)) * np.exp(-tb / 0.018)
        s[idx:] += amp * ping
    return s[:, None]


def synth_pistol_tail(sr: int, interior: bool, rng: np.random.Generator) -> np.ndarray:
    dur = 0.55 if interior else 0.48
    n = int(round(dur * sr))
    t = np.arange(n, dtype=np.float64) / sr
    tau = 0.16 if interior else 0.13
    lp = 2600.0 if interior else 1700.0
    env = np.exp(-t / tau) * (1.0 - np.exp(-t / 0.005))
    l = butter_lp((rng.normal(0.0, 1.0, n) * env)[:, None], sr, lp)[:, 0]
    r = butter_lp((rng.normal(0.0, 1.0, n) * env)[:, None], sr, lp)[:, 0]
    return np.stack([l, r], axis=1)


def ensure_backup() -> None:
    if BACKUP_ROOT.exists():
        return
    BACKUP_ROOT.mkdir(parents=True, exist_ok=True)
    shutil.copytree(AUDIO_ROOT / "Weapons", BACKUP_ROOT / "Weapons")
    for sub in ("adsIn", "adsOut"):
        src = AUDIO_ROOT / "Common" / sub
        if src.exists():
            shutil.copytree(src, BACKUP_ROOT / "Common" / sub)


def src_root(apply_mode: bool) -> pathlib.Path:
    if apply_mode and BACKUP_ROOT.exists():
        return BACKUP_ROOT
    return AUDIO_ROOT


def run(apply_mode: bool, export_stats: pathlib.Path | None) -> int:
    rng = np.random.default_rng(SEED)
    if apply_mode:
        ensure_backup()
    sroot = src_root(apply_mode)
    actions: list[str] = []
    stats_out: dict[str, dict] = {}

    def record(path: pathlib.Path, x: np.ndarray, sr: int, desc: str) -> None:
        lead_ms, trans_ms, tail_s, act_db, peak_db = active_metrics(x, sr)
        stats_out[path.stem] = {
            "relPath": path.relative_to(ROOT).as_posix(),
            "leadMs": round(lead_ms, 2),
            "transientMs": round(trans_ms, 2),
            "tailAudibleSeconds": round(tail_s, 3),
            "activeRmsDbfs": round(act_db, 2),
            "peakDbfs": round(peak_db, 2),
        }
        actions.append(f"{desc}: {path.relative_to(ROOT).as_posix()} -> rms={act_db:.1f} dBFS, peak={peak_db:.2f}, lead={lead_ms:.1f} ms, tail={tail_s:.3f} s")
        if apply_mode:
            write_wav_16(path, x, sr)

    # 1. AK12
    ak_src = sroot / "Weapons/AK12"
    for sub in sorted(ak_src.iterdir()):
        if not sub.is_dir():
            continue
        for wav in sorted(sub.glob("*.wav")):
            x, sr = read_wav(wav)
            if sub.name in ("firePlayer", "fireFirstShot", "fireNpcClose", "fireNpcMed", "fireNpcFar", "fireNpcDistant", "firePlayerSuppressed", "fireNpcSuppressed"):
                x = trim_leading_silence(x, sr)
                x = trim_core_tail(x, sr)
            elif sub.name in ("fireModeSwitch",):
                x = trim_leading_silence(x, sr, max_lead_ms=10.0, preroll_ms=3.0)
            target_map = {
                "firePlayer": -15.5, "fireFirstShot": -15.5,
                "fireNpcClose": -18.0, "fireNpcMed": -21.0, "fireNpcFar": -24.0, "fireNpcDistant": -27.0,
                "firePlayerSuppressed": -18.5, "fireNpcSuppressed": -20.5,
            }
            if sub.name == "firePlayerSuppressed":
                x = 0.7 * butter_lp(x, sr, 6000.0) + 0.3 * x
            if sub.name in target_map:
                x = normalize_active_rms(x, sr, target_map[sub.name])
            else:
                x = soft_limit(x, ceil_db=-1.0)
            record(AUDIO_ROOT / "Weapons/AK12" / sub.name / wav.name, x, sr, "AK12")

    # 2. M4 (MK18)
    m4_src = sroot / "Weapons/M4"
    m4_single_path = m4_src / "firePlayer/m4_single.wav"
    if m4_single_path.exists():
        m4_base, m4_sr = read_wav(m4_single_path)
        m4_base = trim_core_tail(trim_leading_silence(m4_base, m4_sr), m4_sr)
        for set_name, lp_hz, target_db, prefix in [
            ("firePlayer", 22000.0, -15.5, "m4_plr"),
            ("fireFirstShot", 22000.0, -15.5, "m4_first"),
            ("fireNpcClose", 12000.0, -18.0, "m4_close"),
            ("fireNpcMed", 7500.0, -21.0, "m4_med"),
            ("fireNpcFar", 4200.0, -24.0, "m4_far"),
            ("fireNpcDistant", 2200.0, -27.0, "m4_dist"),
        ]:
            for i in range(6):
                v = eq_variant(m4_base, m4_sr, i, rng)
                if lp_hz < 20000.0:
                    v = butter_lp(v, m4_sr, lp_hz)
                v = normalize_active_rms(v, m4_sr, target_db)
                if set_name != "firePlayer" or i > 0:
                    name = f"{prefix}_{i+1:02d}.wav"
                else:
                    name = "m4_single.wav"
                record(AUDIO_ROOT / "Weapons/M4" / set_name / name, v, m4_sr, "M4-var")
    for sub in sorted(m4_src.iterdir()):
        if not sub.is_dir() or sub.name in ("firePlayer", "fireFirstShot", "fireNpcClose", "fireNpcMed", "fireNpcFar", "fireNpcDistant"):
            continue
        for wav in sorted(sub.glob("*.wav")):
            x, sr = read_wav(wav)
            if sub.name == "fireModeSwitch":
                x = trim_leading_silence(x, sr)
            if sub.name == "firePlayerSuppressed":
                x = normalize_active_rms(x, sr, -18.5)
            elif sub.name == "fireNpcSuppressed":
                x = normalize_active_rms(x, sr, -20.5)
            else:
                x = soft_limit(x, ceil_db=-1.0)
            record(AUDIO_ROOT / "Weapons/M4" / sub.name / wav.name, x, sr, "M4")

    # 3. FAL
    fal_src = sroot / "Weapons/FAL"
    fal_close_clips = sorted((fal_src / "fireNpcClose").glob("*.wav"))
    for sub in sorted(fal_src.iterdir()):
        if not sub.is_dir():
            continue
        for wav in sorted(sub.glob("*.wav")):
            x, sr = read_wav(wav)
            if sub.name in ("firePlayer", "fireNpcClose", "firePlayerSuppressed", "fireNpcSuppressed"):
                x = trim_core_tail(trim_leading_silence(butter_hp(x, sr, 45.0), sr), sr)
            if sub.name == "firePlayer":
                x = normalize_active_rms(x, sr, -15.5)
                record(AUDIO_ROOT / "Weapons/FAL/fireFirstShot" / wav.name.replace("plr", "first"), x, sr, "FAL-first")
            elif sub.name == "fireNpcClose":
                x = normalize_active_rms(x, sr, -18.0)
                for band, lp_hz, tdb in [("fireNpcMed", 7500.0, -21.0), ("fireNpcFar", 4200.0, -24.0), ("fireNpcDistant", 2200.0, -27.0)]:
                    bx = normalize_active_rms(butter_lp(x, sr, lp_hz), sr, tdb)
                    record(AUDIO_ROOT / "Weapons/FAL" / band / wav.name, bx, sr, f"FAL-{band}")
            elif sub.name == "firePlayerSuppressed":
                x = normalize_active_rms(x, sr, -18.5)
            elif sub.name == "fireNpcSuppressed":
                x = normalize_active_rms(x, sr, -20.5)
            else:
                x = soft_limit(x, ceil_db=-1.0)
            record(AUDIO_ROOT / "Weapons/FAL" / sub.name / wav.name, x, sr, "FAL")

    # 4. Pistol (MK23)
    p_src = sroot / "Weapons/Pistol"
    sup_clips = sorted((p_src / "fireNpcSuppressed").glob("weap_mike1911_sup_npc_*.wav"))
    for wav in sup_clips:
        x, sr = read_wav(wav)
        x = trim_core_tail(trim_leading_silence(x, sr), sr)
        record(AUDIO_ROOT / "Weapons/Pistol/fireNpcSuppressed" / wav.name, normalize_active_rms(x, sr, -20.5), sr, "Pistol-supNpc")
        record(AUDIO_ROOT / "Weapons/Pistol/firePlayerSuppressed" / wav.name.replace("_npc_", "_plr_"), normalize_active_rms(x, sr, -18.5), sr, "Pistol-supPlr")
    if apply_mode:
        old_sup = AUDIO_ROOT / "Weapons/Pistol/firePlayerSuppressed/pistol_suppressed.wav"
        if old_sup.exists():
            old_sup.unlink()
    sr_p = 48000
    rifle_clips = sorted((sroot / "Weapons/AK12/fireFirstShot").glob("*.wav"))
    for i in range(6):
        if rifle_clips and sup_clips:
            rx, rsr = read_wav(rifle_clips[i % len(rifle_clips)])
            if rsr != sr_p:
                rx = signal.resample_poly(rx, sr_p, rsr, axis=0)
            sx, ssr = read_wav(sup_clips[i % len(sup_clips)])
            u = pistol_from_recordings(rx, sr_p, sx, ssr, i)
        else:
            u = synth_pistol_unsup(sr_p, rng)
        record(AUDIO_ROOT / "Weapons/Pistol/firePlayer" / f"pistol_unsup_{i+1:02d}.wav", normalize_active_rms(u, sr_p, -16.0), sr_p, "Pistol-unsup")
        record(AUDIO_ROOT / "Weapons/Pistol/fireFirstShot" / f"pistol_first_{i+1:02d}.wav", normalize_active_rms(u, sr_p, -16.0), sr_p, "Pistol-first")
        for band, lp_hz, tdb in [("fireNpcClose", 12000.0, -18.5), ("fireNpcMed", 7500.0, -21.5), ("fireNpcFar", 4200.0, -24.5), ("fireNpcDistant", 2200.0, -27.5)]:
            bu = normalize_active_rms(butter_lp(u, sr_p, lp_hz), sr_p, tdb)
            record(AUDIO_ROOT / "Weapons/Pistol" / band / f"pistol_{band}_{i+1:02d}.wav", bu, sr_p, f"Pistol-{band}")
        record(AUDIO_ROOT / "Weapons/Pistol/fireMech" / f"pistol_mech_{i+1:02d}.wav", normalize_active_rms(synth_pistol_mech(sr_p, False, rng), sr_p, -19.0), sr_p, "Pistol-mech")
        record(AUDIO_ROOT / "Weapons/Pistol/fireMechAds" / f"pistol_mech_ads_{i+1:02d}.wav", normalize_active_rms(synth_pistol_mech(sr_p, True, rng), sr_p, -19.0), sr_p, "Pistol-mechAds")
        record(AUDIO_ROOT / "Weapons/Pistol/dryFire" / f"pistol_dry_{i+1:02d}.wav", normalize_active_rms(synth_pistol_dryfire(sr_p, rng), sr_p, -20.0), sr_p, "Pistol-dry")
        record(AUDIO_ROOT / "Weapons/Pistol/shellCasings" / f"pistol_casing_{i+1:02d}.wav", normalize_active_rms(synth_pistol_casing(sr_p, rng), sr_p, -26.0), sr_p, "Pistol-casing")
    for i in range(4):
        record(AUDIO_ROOT / "Weapons/Pistol/fireTail" / f"pistol_tail_{i+1:02d}.wav", normalize_active_rms(synth_pistol_tail(sr_p, False, rng), sr_p, -24.0), sr_p, "Pistol-tail")
        record(AUDIO_ROOT / "Weapons/Pistol/fireTailInterior" / f"pistol_tail_int_{i+1:02d}.wav", normalize_active_rms(synth_pistol_tail(sr_p, True, rng), sr_p, -22.0), sr_p, "Pistol-tailInt")
    for sub in ("boltCharge", "magIn", "magOut", "fireModeSwitch", "fireTailSuppressed", "fireTailInteriorSuppressed"):
        d = p_src / sub
        if not d.exists():
            continue
        for wav in sorted(d.glob("*.wav")):
            x, sr = read_wav(wav)
            if sub == "fireModeSwitch":
                x = trim_leading_silence(x, sr)
            record(AUDIO_ROOT / "Weapons/Pistol" / sub / wav.name, soft_limit(x, ceil_db=-1.0), sr, "Pistol")

    # 4b. SVD (B235): its own recorded shot, with the recording's echo as the tail. Everything else stays with the FAL's set.
    svd = ROOT / "Assets/Audio/SVD [SINGLE SHOT] Sound Effect.wav"
    if svd.exists():
        x, sr = read_wav(svd)
        x = butter_hp(x[int(0.045 * sr):], sr, 40.0)   # the first 45 ms are the click of the trigger, the shot comes after it
        x[:int(0.002 * sr)] *= np.linspace(0.0, 1.0, int(0.002 * sr))[:, None]
        core = trim_core_tail(x, sr)
        for set_name, lp_hz, target_db, prefix in [
            ("firePlayer", 22000.0, -15.0, "svd_plr"), ("fireFirstShot", 22000.0, -15.0, "svd_first"), ("fireNpcClose", 12000.0, -17.5, "svd_close"),
            ("fireNpcMed", 7500.0, -20.5, "svd_med"), ("fireNpcFar", 4200.0, -23.5, "svd_far"), ("fireNpcDistant", 2200.0, -26.5, "svd_dist"),
        ]:
            for i in range(6):
                v = eq_variant(core, sr, i, rng)
                if lp_hz < 20000.0:
                    v = butter_lp(v, sr, lp_hz)
                record(AUDIO_ROOT / "Weapons/SVD" / set_name / f"{prefix}_{i+1:02d}.wav", normalize_active_rms(v, sr, target_db), sr, "SVD-var")
        tail = x[int(0.10 * sr):int(2.6 * sr)].copy()
        tail[:int(0.03 * sr)] *= np.linspace(0.0, 1.0, int(0.03 * sr))[:, None]
        tail[-int(0.5 * sr):] *= np.linspace(1.0, 0.0, int(0.5 * sr))[:, None]
        for i in range(3):
            record(AUDIO_ROOT / "Weapons/SVD/fireTail" / f"svd_tail_{i+1:02d}.wav", normalize_active_rms(eq_variant(tail, sr, i, rng), sr, -24.0), sr, "SVD-tail")

    # 5. Common ADS in/out
    for sub in ("adsIn", "adsOut"):
        d = sroot / "Common" / sub
        if not d.exists():
            continue
        for wav in sorted(d.glob("*.wav")):
            x, sr = read_wav(wav)
            x = normalize_active_rms(trim_leading_silence(x, sr, max_lead_ms=3.0, preroll_ms=2.0), sr, -27.0, ceil_db=-3.0)
            record(AUDIO_ROOT / "Common" / sub / wav.name, x, sr, "Common")

    # 6. The takes the new clips replace. Left in their folders, every seventh shot would still be the old one.
    for rel in [f"Weapons/Pistol/{d}/pistol_suppressed.wav" for d in ("firePlayer", "fireFirstShot", "fireNpcClose", "fireNpcMed", "fireNpcFar", "fireNpcDistant")] \
             + [f"Weapons/M4/{d}/m4_single.wav" for d in ("fireFirstShot", "fireNpcClose", "fireNpcMed", "fireNpcFar", "fireNpcDistant")]:
        old = AUDIO_ROOT / rel
        if not old.exists():
            continue
        if not (BACKUP_ROOT / rel).exists():
            print(f"  kept {rel}: it is not in the backup")
            continue
        print(f"  {'removed' if apply_mode else 'would remove'} {rel} (the backup keeps it)")
        if apply_mode:
            old.unlink()
            meta = old.with_name(old.name + ".meta")
            if meta.exists():
                meta.unlink()

    mode = "APPLIED" if apply_mode else "DRY-RUN"
    print(f"[{mode}] Processed {len(actions)} clips; peak ceiling -1.0 dBFS enforced on all weapon clips.")
    for line in actions[:15]:
        print(" ", line)
    print(f"  ... ({max(0, len(actions) - 15)} more)")

    if export_stats is not None:
        export_stats.parent.mkdir(parents=True, exist_ok=True)
        export_stats.write_text(json.dumps(stats_out, indent=2, sort_keys=True), encoding="utf-8")
        print(f"Exported derived stats ({len(stats_out)} entries) to {export_stats}")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--apply", action="store_true", help="Back up originals and write repaired WAVs")
    ap.add_argument("--dry-run", action="store_true", help="Analyze and print plan without writing WAVs (default)")
    ap.add_argument("--export-stats", type=pathlib.Path, default=None, help="Write derived per-clip stats JSON")
    args = ap.parse_args()
    return run(apply_mode=bool(args.apply), export_stats=args.export_stats)


if __name__ == "__main__":
    raise SystemExit(main())

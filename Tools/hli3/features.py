"""HLI v3 features: every behaviour metric, per actor and per ~2-minute segment.

A segment is one actor's slice of one match: each match is split into round(T/120 s) equal parts (106-150 s each in
the human sessions, exactly one 120 s part per bench map), so human and bot samples have the same size.

Domains (feature-name prefix):
  A look-around and panning (no enemy in view)     H fire discipline: taps, bursts, sprays
  B movement and sprint                            I engagements, line of sight, exposure
  C positioning and map use                        J close / mid / far combat
  D flicks (re-segmented on the common grid)       K tactics: reloads, grenades, deaths, flanks
  E tracking and micro-aim (enemy in view)         L outcomes (K/D, accuracy, headshots)
  F reaction and decision timing                   M sequence and rhythm (transitions, burstiness)
  G recoil control                                 X hi-res flick shape from the in-game Flicks file (>=100 Hz only)
Every value is computed the same way for humans and bots, from the common 40 Hz grid or from the event files.
"""

from __future__ import annotations

import math

import numpy as np
import pandas as pd

from . import data as D
from . import presses as PR

SEG_LEN = 120.0
HZ = D.GRID_HZ
DT = 1.0 / HZ
NAN = float("nan")

# Domains whose values depend on the gun handling (recoil, spread, damage). Only the newest-gunplay human session
# (2aiA) is used as their reference (user 12-10: the older logs had different gunplay).
GUNPLAY_DOMAINS = {"E", "G", "H", "J", "L"}

DOMAIN_NAMES = {
    "A": "Look-around and panning", "B": "Movement and sprint", "C": "Positioning and map use",
    "D": "Flick kinematics", "E": "Tracking and micro-aim", "F": "Reaction and decision timing",
    "G": "Recoil control", "H": "Fire discipline (tap, burst, spray)", "I": "Engagements and line of sight",
    "J": "Close, mid and far combat", "K": "Tactics (reloads, grenades, deaths)", "L": "Outcomes",
    "M": "Sequence and rhythm", "X": "Hi-res flick shape (>=100 Hz)",
}

RANGE_BINS = [("cqb", 0.0, 8.0), ("close", 8.0, 15.0), ("mid", 15.0, 30.0), ("far", 30.0, 1e9)]


# ---------------------------------------------------------------------------------------------------- helpers

def q(x, p):
    x = np.asarray(x, dtype=float)
    x = x[np.isfinite(x)]
    return float(np.percentile(x, p)) if x.size else NAN


def frac(mask_num, mask_den=None):
    a = np.asarray(mask_num, dtype=bool)
    if mask_den is not None:
        d = np.asarray(mask_den, dtype=bool)
        n = d.sum()
        return float((a & d).sum() / n) if n else NAN
    return float(a.mean()) if a.size else NAN


def mean(x):
    x = np.asarray(x, dtype=float)
    x = x[np.isfinite(x)]
    return float(x.mean()) if x.size else NAN


def rsd(x):
    """Robust SD (IQR / 1.349)."""
    x = np.asarray(x, dtype=float)
    x = x[np.isfinite(x)]
    if x.size < 4:
        return NAN
    return float((np.percentile(x, 75) - np.percentile(x, 25)) / 1.349)


def cv(x):
    x = np.asarray(x, dtype=float)
    x = x[np.isfinite(x)]
    if x.size < 3 or x.mean() <= 0:
        return NAN
    return float(x.std() / x.mean())


def wrap180(x):
    return (np.asarray(x, dtype=float) + 180.0) % 360.0 - 180.0


def runs(mask, min_len=1, merge_gap=0):
    """[start, end) index pairs of True runs; runs closer than merge_gap frames are joined."""
    m = np.asarray(mask, dtype=np.int8)
    if m.size == 0:
        return []
    d = np.diff(np.concatenate([[0], m, [0]]))
    s = np.flatnonzero(d == 1)
    e = np.flatnonzero(d == -1)
    if merge_gap > 0 and len(s) > 1:
        ks, ke = [s[0]], [e[0]]
        for a, b in zip(s[1:], e[1:]):
            if a - ke[-1] <= merge_gap:
                ke[-1] = b
            else:
                ks.append(a)
                ke.append(b)
        s, e = np.array(ks), np.array(ke)
    keep = (e - s) >= min_len
    return list(zip(s[keep].tolist(), e[keep].tolist()))


def per_min(count, seconds):
    return float(count * 60.0 / seconds) if seconds > 1.0 else NAN


def burstiness(times):
    t = np.sort(np.asarray(times, dtype=float))
    if t.size < 5:
        return NAN
    iv = np.diff(t)
    m, s = iv.mean(), iv.std()
    return float((s - m) / (s + m)) if (s + m) > 0 else NAN


def linfit(x, y, min_n=8):
    x = np.asarray(x, dtype=float)
    y = np.asarray(y, dtype=float)
    ok = np.isfinite(x) & np.isfinite(y)
    if ok.sum() < min_n or np.ptp(x[ok]) <= 0:
        return NAN, NAN
    b, a = np.polyfit(x[ok], y[ok], 1)
    return float(b), float(a)


def band_ratio(sig, lo=(0.5, 4.0), hi=(4.0, 12.0)):
    """Power in `hi` over power in `lo` (Welch-free periodogram with a Hann window)."""
    x = np.asarray(sig, dtype=float)
    if x.size < 64:
        return NAN
    x = (x - x.mean()) * np.hanning(x.size)
    p = np.abs(np.fft.rfft(x)) ** 2
    f = np.fft.rfftfreq(x.size, DT)
    pl = p[(f >= lo[0]) & (f < lo[1])].sum()
    ph = p[(f >= hi[0]) & (f < hi[1])].sum()
    return float(ph / pl) if pl > 0 else NAN


def spectral_slope(sig, f_lo=0.5, f_hi=15.0):
    x = np.asarray(sig, dtype=float)
    if x.size < 64:
        return NAN
    x = (x - x.mean()) * np.hanning(x.size)
    p = np.abs(np.fft.rfft(x)) ** 2
    f = np.fft.rfftfreq(x.size, DT)
    sel = (f >= f_lo) & (f <= f_hi) & (p > 0)
    if sel.sum() < 8:
        return NAN
    b, _ = np.polyfit(np.log10(f[sel]), np.log10(p[sel]), 1)
    return float(b)


# ---------------------------------------------------------------------------------------------------- flicks on the grid

def grid_flicks(a: pd.DataFrame, valid: np.ndarray, thr=30.0, min_amp=5.0):
    """Flicks re-detected on the common grid: |w| > thr deg/s for >= 2 frames, amplitude >= min_amp deg."""
    w = a["w"].to_numpy()
    yaw = a["yaw_u"].to_numpy()
    pit = a["pitch"].to_numpy()
    vis = a["has_visible_enemy"].to_numpy() == 1
    tin = a["target_in_fov"].to_numpy() == 1
    err = a["err_total_deg"].to_numpy()
    erry = a["err_yaw_deg"].to_numpy()
    dist = a["nearest_enemy_dist"].to_numpy()
    out = []
    for s, e in runs(valid & (w > thr), min_len=2, merge_gap=1):
        s0 = max(s - 1, 0)
        amp = math.hypot(yaw[e - 1] - yaw[s0], pit[e - 1] - pit[s0])
        if amp < min_amp:
            continue
        seg = w[s:e]
        k = int(np.argmax(seg))
        path = float(seg.sum() * DT)
        combat = bool(vis[e - 1] and tin[e - 1])
        over = NAN
        if combat and np.isfinite(erry[s0]) and abs(erry[s0]) > 1.0:
            # overshoot: the yaw error changes sign during or just after the flick (crosshair passes the chest)
            seg_e = erry[s0:min(e + 4, len(erry))]
            sgn0 = np.sign(erry[s0])
            crossed = seg_e * sgn0 < 0
            over = float(np.max(np.abs(seg_e[crossed]))) if crossed.any() else 0.0
        # corrective sub-movements: local speed peaks (> 8 deg/s) in the 0.3 s after the flick
        tail = w[e:min(e + int(0.3 * HZ), len(w))]
        subs = int(np.sum((tail[1:-1] > tail[:-2]) & (tail[1:-1] >= tail[2:]) & (tail[1:-1] > 8.0))) if tail.size > 2 else 0
        out.append((s, e, (e - s) * DT, amp, float(seg.max()), (k + 0.5) / (e - s), amp / max(path, 1e-6),
                    combat, float(err[e - 1]) if combat else NAN, over,
                    float(dist[e - 1]) if combat else NAN, subs))
    cols = ["s", "e", "dur", "amp", "pv", "ttp", "straight", "combat", "ferr", "over", "dist", "subs"]
    return pd.DataFrame(out, columns=cols)


# ---------------------------------------------------------------------------------------------------- trigger presses

def press_fire_features(pr: pd.DataFrame | None) -> dict:
    """f2: taps (< 0.25 s) against sprays, holds and click gaps, from a press table (presses.py)."""
    if pr is None or len(pr) < 6:
        return {k: NAN for k in ("H_tap_share", "H_tap_hold50", "H_spray_hold50", "H_tap_gap50", "H_spray_gap50")}
    hold = pr["hold"].to_numpy(float)
    tap = hold < PR.TAP_S
    ng = pr["next_gap"].to_numpy(float)
    okg = (ng > 0) & (ng < 1.5)
    return {"H_tap_share": (tap.sum() + 0.5) / (len(tap) + 1.0),   # f3: smoothed share (empirical logit)
            "H_tap_hold50": q(hold[tap], 50) if tap.sum() >= 3 else NAN,
            "H_spray_hold50": q(hold[~tap], 50) if (~tap).sum() >= 3 else NAN,
            "H_tap_gap50": q(ng[tap & okg], 50) if (tap & okg).sum() >= 3 else NAN,
            "H_spray_gap50": q(ng[~tap & okg], 50) if (~tap & okg).sum() >= 3 else NAN}


def press_tap_share(pr: pd.DataFrame | None, lo: float, hi: float) -> float:
    """Tap share of the presses whose first shot was at [lo, hi) metres."""
    if pr is None or not len(pr):
        return NAN
    pdist = pr["dist"].to_numpy(float)
    m_ = (pdist >= lo) & (pdist < hi)
    # f3: smoothed share (k + 0.5) / (n + 1): with 4-10 presses a raw 0 or 1 is mostly chance, and on the
    # logit scale a raw 0 sat at the 0.01 clip, so any tap at all read as a large miss
    ktap = float(np.sum(pr["hold"].to_numpy(float)[m_] < PR.TAP_S))
    return (ktap + 0.5) / (m_.sum() + 1.0) if m_.sum() >= 4 else NAN


# ---------------------------------------------------------------------------------------------------- one segment

def segment_features(a: pd.DataFrame, ev: pd.DataFrame, ev_in: pd.DataFrame, ev_all: pd.DataFrame,
                     fl: pd.DataFrame, rc: pd.DataFrame, aid: int, t0: float, t1: float, hires: bool,
                     pr: pd.DataFrame | None = None, pr_frames: pd.DataFrame | None = None) -> dict:
    f = {}
    V = a["valid"].to_numpy()
    secs_valid = V.sum() * DT
    mins = max(secs_valid / 60.0, 1e-6)
    w = a["w"].to_numpy()
    wy = a["w_yaw"].to_numpy()
    wp = a["w_pitch"].to_numpy()
    spd = a["speed"].to_numpy()
    vis = a["has_visible_enemy"].to_numpy() == 1
    fire = a["is_firing"].to_numpy() == 1
    spr = a["is_sprinting"].to_numpy() == 1
    ads = a["is_aiming"].to_numpy() == 1
    crouch = a["is_crouching"].to_numpy() == 1
    tin = a["target_in_fov"].to_numpy() == 1
    err = a["err_total_deg"].to_numpy()
    t = a["t"].to_numpy()
    roam = V & ~vis & ~fire
    combat = V & vis
    track = combat & tin & (err < 45)
    roam_secs = roam.sum() * DT
    combat_secs = combat.sum() * DT

    def at_time(times, col):
        """Grid value of `col` at each event time (nearest bin)."""
        idx = np.clip(np.searchsorted(t, np.asarray(times, dtype=float)) - 1, 0, len(t) - 1)
        return a[col].to_numpy()[idx], idx

    # ------------------------------------------------------------------ A look-around and panning
    wr = w[roam]
    f["A_w50"], f["A_w75"], f["A_w90"], f["A_w99"] = q(wr, 50), q(wr, 75), q(wr, 90), q(wr, 99)
    f["A_still"] = frac(wr < 5.0)
    f["A_fast"] = frac(wr > 180.0)
    sy, sp = np.abs(wy[roam]).sum(), np.abs(wp[roam]).sum()
    f["A_yaw_share"] = float(sy / (sy + sp)) if (sy + sp) > 0 else NAN
    pit = a["pitch"].to_numpy()
    f["A_pitch50"], f["A_pitch_iqr"] = q(pit[roam], 50), q(pit[roam], 75) - q(pit[roam], 25)
    yaw = a["yaw_u"].to_numpy()
    pans = []
    for s, e in runs(roam & (w > 60.0), min_len=2, merge_gap=1):
        s0 = max(s - 1, 0)
        amp = math.hypot(yaw[e - 1] - yaw[s0], pit[e - 1] - pit[s0])
        if amp >= 15.0:
            pans.append((amp, float(w[s:e].max()), (e - s) * DT, t[s]))
    pans = np.array(pans) if pans else np.zeros((0, 4))
    f["A_pan_rate"] = per_min(len(pans), roam_secs)
    f["A_pan_amp50"], f["A_pan_amp90"] = q(pans[:, 0], 50), q(pans[:, 0], 90)
    f["A_pan_pv50"], f["A_pan_pv90"] = q(pans[:, 1], 50), q(pans[:, 1], 90)
    f["A_pan_dur50"] = q(pans[:, 2], 50)
    f["A_bigturn_rate"] = per_min(int((pans[:, 0] >= 90.0).sum()) if len(pans) else 0, roam_secs)
    # yaw scanning reversals: direction changes between > 20 deg/s sweeps
    sw = np.sign(wy) * (np.abs(wy) > 20.0)
    sw_r = sw[roam & (sw != 0)]
    f["A_rev_rate"] = per_min(int(np.sum(sw_r[1:] != sw_r[:-1])) if sw_r.size > 1 else 0, roam_secs)
    still_runs = runs(roam & (w < 5.0), min_len=2)
    dw = np.array([(e - s) * DT for s, e in still_runs])
    f["A_dwell50"], f["A_dwell90"] = q(dw, 50), q(dw, 90)
    f["A_sprint_w50"], f["A_sprint_w90"] = q(w[V & spr], 50), q(w[V & spr], 90)
    f["A_sprint_still"] = frac(w[V & spr] < 5.0)
    vx, vz = a["vel_x"].to_numpy(), a["vel_z"].to_numpy()
    heading = np.degrees(np.arctan2(vx, vz))
    mv = roam & (spd > 1.5)
    f["A_look_move50"] = q(np.abs(wrap180(heading[mv] - yaw[mv])), 50)
    f["A_look_move_gt45"] = frac(np.abs(wrap180(heading[mv] - yaw[mv])) > 45.0)
    # yaw coverage: sectors (30 deg) visited per 10 s of roaming
    cov = []
    ridx = np.flatnonzero(roam)
    for k in range(0, ridx.size - int(10 * HZ), int(10 * HZ)):
        sl = ridx[k:k + int(10 * HZ)]
        cov.append(len(np.unique((np.mod(yaw[sl], 360.0) // 30).astype(int))) / 12.0)
    f["A_yaw_cover10"] = mean(cov)
    long_roam = [wy[s:e] for s, e in runs(roam, min_len=int(4 * HZ))]
    f["A_psd_slope"] = mean([spectral_slope(x) for x in long_roam])
    f["A_hi_band"] = mean([band_ratio(x) for x in long_roam])

    # ------------------------------------------------------------------ B movement and sprint
    sv = spd[V]
    f["B_spd25"], f["B_spd50"], f["B_spd75"], f["B_spd90"] = q(sv, 25), q(sv, 50), q(sv, 75), q(sv, 90)
    f["B_spd_mean"] = mean(sv)
    f["B_still"] = frac(sv < 0.3)
    f["B_walk"] = frac((spd >= 0.3) & (spd < 3.0) & ~spr, V)
    f["B_sprint"] = frac(spr, V)
    f["B_sprint_roam"] = frac(spr, roam)
    sruns = runs(V & spr, min_len=2, merge_gap=2)
    sd_ = np.array([(e - s) * DT for s, e in sruns])
    f["B_sprint_rate"] = per_min(len(sruns), secs_valid)
    f["B_sprint_dur50"], f["B_sprint_dur90"] = q(sd_, 50), q(sd_, 90)
    gaps = np.array([(sruns[i + 1][0] - sruns[i][1]) * DT for i in range(len(sruns) - 1)])
    f["B_sprint_gap50"] = q(gaps[gaps < 30], 50) if gaps.size else NAN
    f["B_crouch"] = frac(crouch, V)
    f["B_crouch_tog"] = per_min(len(runs(V & crouch)), secs_valid)
    f["B_prone"] = frac(a["is_proning"].to_numpy() == 1, V)
    f["B_air"] = frac(a["is_grounded"].to_numpy() == 0, V)
    nm = lambda et: int((ev["event_type"] == et).sum())
    f["B_jump_rate"] = per_min(nm("JUMP"), secs_valid)
    f["B_slide_rate"] = per_min(nm("SLIDE_IN"), secs_valid)
    mx = a["move_x"].to_numpy()
    my = a["move_y"].to_numpy()
    ss = np.sign(mx) * (np.abs(mx) > 0.35)

    def rev_count(mask):
        x = ss[mask & (ss != 0)]
        return int(np.sum(x[1:] != x[:-1])) if x.size > 1 else 0
    f["B_strafe_rev"] = per_min(rev_count(V), secs_valid)
    f["B_strafe_rev_combat"] = per_min(rev_count(combat), combat_secs)
    ci = np.flatnonzero(combat & (ss != 0))
    if ci.size > 3:
        xs = ss[ci]
        flips = ci[1:][xs[1:] != xs[:-1]]
        f["B_strafe_iri_cv"] = cv(np.diff(flips) * DT) if flips.size > 3 else NAN
    else:
        f["B_strafe_iri_cv"] = NAN
    dsp = np.abs(np.diff(spd)) * HZ
    f["B_acc90"] = q(dsp[V[1:] & V[:-1]], 90)
    stops = []
    for s, e in runs(V & (spd > 4.0), min_len=2):
        k = e
        while k < len(spd) and V[k] and spd[k] > 0.5 and (k - e) < HZ:
            k += 1
        if k < len(spd) and spd[k] <= 0.5:
            stops.append((k - e) * DT)
    f["B_stop50"] = q(stops, 50)
    moving = V & (spd > 0.5)
    f["B_strafe_share"] = frac((np.abs(mx) > 0.35) & (np.abs(my) < 0.35), moving)
    f["B_fwd_share"] = frac(my > 0.35, moving)
    f["B_back_share"] = frac(my < -0.35, moving)
    kx = np.sign(np.round(a["raw_wasd_x"].to_numpy()))
    ky = np.sign(np.round(a["raw_wasd_y"].to_numpy()))
    for name, (cx, cy) in {"none": (0, 0), "W": (0, 1), "S": (0, -1), "A": (-1, 0), "D": (1, 0),
                           "WA": (-1, 1), "WD": (1, 1), "SA": (-1, -1), "SD": (1, -1)}.items():
        f[f"B_key_{name}"] = frac((kx == cx) & (ky == cy), V)
    px, pz = a["pos_x"].to_numpy(), a["pos_z"].to_numpy()
    step = np.hypot(np.diff(px), np.diff(pz))
    okst = V[1:] & V[:-1] & (step < 1.0)
    f["B_dist_pm"] = float(step[okst].sum() / mins)
    strs = []
    W3 = int(3 * HZ)
    for s, e in runs(V & (spd > 1.0), min_len=W3):
        for k in range(s, e - W3, W3):
            pl = step[k:k + W3 - 1].sum()
            if pl > 1.0:
                strs.append(math.hypot(px[k + W3 - 1] - px[k], pz[k + W3 - 1] - pz[k]) / pl)
    f["B_path_str3"] = q(strs, 50)
    f["B_ads_move"] = frac(spd > 0.5, V & ads)
    f["B_ads"] = frac(ads, V)

    # ------------------------------------------------------------------ C positioning and map use
    cd = a["near_cover_dist"].to_numpy()
    f["C_cover_near"] = frac(cd < 2.5, V)
    f["C_cover50"] = q(cd[V], 50)
    wl, wrr = a["wall_clear_left"].to_numpy(), a["wall_clear_right"].to_numpy()
    wmin = np.minimum(wl, wrr)
    f["C_wall50"] = q(wmin[V], 50)
    f["C_wall_near"] = frac(wmin < 1.0, V)
    ray = a["crosshair_ray_dist"].to_numpy()
    f["C_ray50"], f["C_ray90"] = q(ray[roam], 50), q(ray[roam], 90)
    f["C_ray_short"] = frac(ray[roam] < 3.0)
    py_ = a["pos_y"].to_numpy()
    f["C_height50"], f["C_height90"] = q(py_[V], 50), q(py_[V], 90)
    f["C_high_share"] = frac(py_ > 1.5, V)
    # per life: radius of gyration, spawn-to-contact, life length
    alive = a["alive"].to_numpy() == 1
    lives = runs(alive, min_len=int(2 * HZ))
    rg, s2c, ll = [], [], []
    for s, e in lives:
        xx, zz = px[s:e], pz[s:e]
        rg.append(float(np.sqrt(np.mean((xx - xx.mean()) ** 2 + (zz - zz.mean()) ** 2))))
        vv = np.flatnonzero(vis[s:e])
        if vv.size:
            s2c.append(vv[0] * DT)
        ll.append((e - s) * DT)
    f["C_rgyr50"] = q(rg, 50)
    f["C_spawn_contact50"] = q(s2c, 50)
    f["C_life50"] = q(ll, 50)
    cells = (np.floor(px[V] / 4.0).astype(int) * 1000 + np.floor(pz[V] / 4.0).astype(int))
    if cells.size:
        _, cnt = np.unique(cells, return_counts=True)
        p = cnt / cnt.sum()
        f["C_cell_entropy"] = float(-(p * np.log(p)).sum())
        f["C_cells_pm"] = float(len(cnt) / mins)
    else:
        f["C_cell_entropy"] = f["C_cells_pm"] = NAN
    lag = int(10 * HZ)
    if len(px) > lag:
        disp = np.hypot(px[lag:] - px[:-lag], pz[lag:] - pz[:-lag])
        okc = V[lag:] & V[:-lag] & alive[lag:] & alive[:-lag]
        f["C_camp"] = frac(disp < 3.0, okc)
    else:
        f["C_camp"] = NAN

    # ------------------------------------------------------------------ D flicks on the grid
    fl_g = grid_flicks(a, V)
    cf = fl_g[fl_g["combat"]] if len(fl_g) else fl_g
    f["D_rate_combat"] = per_min(len(cf), combat_secs)
    f["D_rate_all"] = per_min(len(fl_g), secs_valid)
    for nm_, col in (("dur", "dur"), ("amp", "amp"), ("pv", "pv")):
        f[f"D_{nm_}50"] = q(fl_g[col], 50) if len(fl_g) else NAN
        f[f"D_{nm_}90"] = q(fl_g[col], 90) if len(fl_g) else NAN
    if len(fl_g) >= 8:
        f["D_ms_slope"], f["D_ms_icpt"] = linfit(np.log10(fl_g["amp"]), np.log10(fl_g["pv"]))
        f["D_dur_slope"], _ = linfit(np.log2(fl_g["amp"] / 2.0 + 1.0), fl_g["dur"])
    else:
        f["D_ms_slope"] = f["D_ms_icpt"] = f["D_dur_slope"] = NAN
    if len(cf) >= 6:
        W_deg = np.degrees(2 * np.arctan(0.25 / np.clip(cf["dist"].to_numpy(), 1.0, None)))
        f["D_fitts_b"], f["D_fitts_a"] = linfit(np.log2(cf["amp"].to_numpy() / W_deg + 1.0), cf["dur"].to_numpy(), min_n=6)
    else:
        f["D_fitts_b"] = f["D_fitts_a"] = NAN
    f["D_ttp_mean"] = mean(fl_g["ttp"]) if len(fl_g) else NAN
    f["D_ttp_sd"] = float(np.std(fl_g["ttp"])) if len(fl_g) > 3 else NAN
    f["D_str50"] = q(fl_g["straight"], 50) if len(fl_g) else NAN
    ov = cf["over"].to_numpy() if len(cf) else np.array([])
    ov = ov[np.isfinite(ov)]
    f["D_over_rate"] = frac(ov > 0.5) if ov.size else NAN
    f["D_over50"] = q(ov[ov > 0.5], 50) if (ov > 0.5).sum() else NAN
    f["D_ferr50"] = q(cf["ferr"], 50) if len(cf) else NAN
    f["D_subs_mean"] = mean(fl_g["subs"]) if len(fl_g) else NAN

    # ------------------------------------------------------------------ E tracking and micro-aim
    ey, ep = a["err_yaw_deg"].to_numpy(), a["err_pitch_deg"].to_numpy()
    f["E_err25"], f["E_err50"], f["E_err75"], f["E_err90"] = (q(err[track], 25), q(err[track], 50),
                                                              q(err[track], 75), q(err[track], 90))
    f["E_bias_yaw"], f["E_bias_pitch"] = q(ey[track], 50), q(ep[track], 50)
    f["E_sd_yaw"], f["E_sd_pitch"] = rsd(ey[track]), rsd(ep[track])
    f["E_still"] = frac(w[track] < 3.0)
    f["E_w50"], f["E_w90"] = q(w[track], 50), q(w[track], 90)
    f["E_on2"], f["E_on5"] = frac(err[track] < 2.0), frac(err[track] < 5.0)
    dist = a["nearest_enemy_dist"].to_numpy()
    lat = a["enemy_vel_lat"].to_numpy()
    tgt_w = np.degrees(lat / np.clip(dist, 1.0, None))
    gains, lags = [], []
    for s, e in runs(track, min_len=int(1.5 * HZ)):
        x, y = tgt_w[s:e], wy[s:e]
        if np.std(x) < 2.0:
            continue
        best = (-2.0, 0)
        for L in range(0, int(0.5 * HZ) + 1):
            if e - s - L < 10:
                break
            c = np.corrcoef(x[:len(x) - L], y[L:])[0, 1]
            if np.isfinite(c) and c > best[0]:
                best = (c, L)
        if best[0] > 0.2:
            L = best[1]
            b, _ = linfit(x[:len(x) - L], y[L:], min_n=10)
            gains.append(b)
            lags.append(L * DT)
    f["E_track_gain"], f["E_track_lag"] = q(gains, 50), q(lags, 50)
    dw_ = np.abs(np.diff(wy)) * HZ
    f["E_jerk90"] = q(dw_[track[1:] & track[:-1]], 90)
    tr_runs = [wy[s:e] for s, e in runs(track, min_len=int(2 * HZ))]
    f["E_tremor"] = mean([band_ratio(x) for x in tr_runs])
    ok = track & (dist > 1.0) & (err > 0.05)
    f["E_err_dist_slope"], _ = linfit(np.log10(dist[ok]), np.log10(err[ok]), min_n=30)
    acq = ev[ev["event_type"] == "TARGET_ACQUIRED"]
    f["E_acq_err50"], f["E_acq_err90"] = q(acq["err_deg"], 50), q(acq["err_deg"], 90)
    if len(acq):
        epa, _ = at_time(acq["match_time"], "err_pitch_deg")
        f["E_acq_pitch50"] = q(np.abs(epa), 50)
    else:
        f["E_acq_pitch50"] = NAN

    # ------------------------------------------------------------------ F reaction and decision timing
    fs = ev[ev["event_type"] == "FIRST_SHOT_ON_TARGET"]
    rt = fs["err_deg"].to_numpy(dtype=float)
    rt = rt[(rt >= 0) & (rt < 3.0)]
    f["F_rt25"], f["F_rt50"], f["F_rt75"] = q(rt, 25), q(rt, 50), q(rt, 75)
    f["F_rt_sub140"] = frac(rt < 0.14) if rt.size else NAN
    f["F_rt_tail"] = (q(rt, 90) / q(rt, 50)) if rt.size >= 5 and q(rt, 50) > 0 else NAN
    adsin = ev.loc[ev["event_type"] == "ADS_IN", "match_time"].to_numpy()
    leads = []
    for ta in acq["match_time"].to_numpy():
        k = np.searchsorted(adsin, ta)
        if k < adsin.size and adsin[k] - ta < 1.5:
            leads.append(adsin[k] - ta)
    f["F_ads_lead50"] = q(leads, 50)
    f["F_ads_lead_share"] = float(len(leads) / len(acq)) if len(acq) else NAN
    if len(fs):
        ads_at, _ = at_time(fs["match_time"], "is_aiming")
        f["F_ads_at_first_shot"] = float(np.mean(ads_at == 1))
    else:
        f["F_ads_at_first_shot"] = NAN
    # turn toward an attacker who hit from > 45 deg off the view
    dmg = ev_in
    turns, turned = [], 0
    nback = 0
    for _, r in dmg.iterrows():
        rel = float(r["err_deg"])
        if abs(rel) < 45.0:
            continue
        nback += 1
        k0 = np.searchsorted(t, r["match_time"])
        if k0 >= len(t):
            continue
        bearing = yaw[min(k0, len(yaw) - 1)] + rel
        kend = min(len(t), k0 + int(2.0 * HZ))
        dd = np.abs(wrap180(yaw[k0:kend] - bearing))
        hit = np.flatnonzero(dd < 25.0)
        if hit.size and alive[k0 + hit[0]]:
            turned += 1
            turns.append(hit[0] * DT)
    f["F_hit_turn50"] = q(turns, 50)
    f["F_hit_turn_share"] = float(turned / nback) if nback else NAN
    shots = ev[ev["event_type"] == "SHOT"].sort_values("match_time")
    st = shots["match_time"].to_numpy()
    kills = ev[ev["event_type"] == "KILL"]
    sw_ = []
    for _, r in kills.iterrows():
        k = np.searchsorted(st, r["match_time"] + 1e-3)
        if k < st.size and st[k] - r["match_time"] < 3.0 and int(shots.iloc[k]["target_id"]) != int(r["target_id"]):
            sw_.append(st[k] - r["match_time"])
    f["F_switch50"] = q(sw_, 50)
    rs = ev[ev["event_type"] == "RELOAD_START"]
    rd = []
    for tr in rs["match_time"].to_numpy():
        k = np.searchsorted(st, tr) - 1
        if k >= 0 and tr - st[k] < 5.0:
            rd.append(tr - st[k])
    f["F_reload_delay50"] = q(rd, 50)
    los_on = [s for s, e in runs(V & vis, min_len=1)]
    ls_ = []
    for s in los_on:
        k = np.searchsorted(st, t[s])
        if k < st.size and st[k] - t[s] < 2.0:
            ls_.append(st[k] - t[s])
    f["F_los_shot50"] = q(ls_, 50)

    # ------------------------------------------------------------------ G recoil control
    if len(rc):
        r2 = rc[rc["shot_idx"] >= 2]
        kick = -r2["recoil_kick_pitch"].to_numpy(dtype=float)
        pull = r2["raw_pulldown_pitch"].to_numpy(dtype=float)
        ok_ = np.isfinite(kick) & np.isfinite(pull)    # an empty field means unknown (schema 7)
        kick, pull = kick[ok_], pull[ok_]
        f["G_gain"] = float(pull.sum() / kick.sum()) if kick.sum() > 0.5 else NAN
        bg = []
        for _, b in r2.groupby("burst_id"):
            if len(b) >= 3:
                kk = -b["recoil_kick_pitch"].sum()
                if kk > 0.3:
                    bg.append(b["raw_pulldown_pitch"].sum() / kk)
        f["G_gain_sd"] = rsd(bg) if len(bg) >= 4 else NAN
        byi = rc.groupby("shot_idx")["net_pitch_drift"].mean()
        byi = byi[(byi.index >= 2) & (byi.index <= 12)]
        f["G_drift_slope"], _ = linfit(byi.index.to_numpy(), byi.to_numpy(), min_n=4)
        e23 = rc.loc[rc["shot_idx"].between(2, 3), "raw_pulldown_pitch"].mean()
        e610 = rc.loc[rc["shot_idx"].between(6, 10), "raw_pulldown_pitch"].mean()
        f["G_comp_onset"] = float(e23 / e610) if np.isfinite(e610) and abs(e610) > 0.05 else NAN
        f["G_weave_sd"] = rsd(rc["yaw_weave"])
        hit_ = rc["hit_target"].to_numpy(dtype=float)
        si = rc["shot_idx"].to_numpy()
        for lab, lo, hi in (("1", 1, 1), ("2_4", 2, 4), ("5_9", 5, 9), ("10p", 10, 999)):
            m_ = (si >= lo) & (si <= hi) & np.isfinite(hit_)
            f[f"G_hit_{lab}"] = float(hit_[m_].mean()) if m_.sum() >= 5 else NAN
        f["G_err_growth"], _ = linfit(si, np.hypot(rc["err_yaw_deg"], rc["err_pitch_deg"]), min_n=20)
    else:
        for k in ("G_gain", "G_gain_sd", "G_drift_slope", "G_comp_onset", "G_weave_sd", "G_hit_1", "G_hit_2_4",
                  "G_hit_5_9", "G_hit_10p", "G_err_growth"):
            f[k] = NAN

    # ------------------------------------------------------------------ H fire discipline
    nshots = len(shots)
    f["H_shots_pm"] = per_min(nshots, secs_valid)
    f["H_fire_duty"] = frac(fire, V)
    blen, bfirst, isicv, bgaps = [], [], [], []
    if nshots:
        brk = np.flatnonzero(np.diff(st) > 0.25) + 1
        starts = np.concatenate([[0], brk])
        ends = np.concatenate([brk, [nshots]])
        sd_dist = shots["dist_m"].to_numpy(dtype=float)
        for s, e in zip(starts, ends):
            blen.append(e - s)
            bfirst.append(s)
            if e - s >= 3:
                isicv.append(cv(np.diff(st[s:e])))
        gb = st[starts[1:]] - st[ends[:-1] - 1]
        bgaps = gb[gb < 3.0]
        blen = np.array(blen)
        for lab, lo, hi in (("1", 1, 1), ("2_3", 2, 3), ("4_7", 4, 7), ("8_15", 8, 15), ("16p", 16, 9999)):
            f[f"H_b{lab}"] = float(np.mean((blen >= lo) & (blen <= hi)))
        f["H_blen_mean"], f["H_blen50"], f["H_blen_cv"] = float(blen.mean()), float(np.median(blen)), cv(blen)
        fd = sd_dist[np.array(bfirst)]
        f["H_blen_far"] = mean(blen[fd > 25.0]) if (fd > 25.0).sum() >= 2 else NAN
        f["H_blen_close"] = mean(blen[fd < 10.0]) if (fd < 10.0).sum() >= 2 else NAN
        f["H_offtarget"] = float(np.mean(shots["err_deg"].to_numpy(dtype=float) > 20.0))
        spd_at, _ = at_time(st, "speed")
        f["H_move_fire"] = float(np.mean(spd_at > 1.0))
        f["H_first_spd50"] = q(spd_at[np.array(bfirst)], 50)
        ads_at, _ = at_time(st, "is_aiming")
        f["H_ads_shots"] = float(np.mean(ads_at == 1))
        close = sd_dist < 8.0
        f["H_hip_close"] = float(np.mean(ads_at[close] == 0)) if close.sum() >= 5 else NAN
        cr_at, _ = at_time(st, "is_crouching")
        f["H_crouch_fire"] = float(np.mean(cr_at == 1))
    else:
        for k in ("H_b1", "H_b2_3", "H_b4_7", "H_b8_15", "H_b16p", "H_blen_mean", "H_blen50", "H_blen_cv", "H_blen_far",
                  "H_blen_close", "H_offtarget", "H_move_fire", "H_first_spd50", "H_ads_shots", "H_hip_close",
                  "H_crouch_fire"):
            f[k] = NAN
    f["H_isi_cv"] = mean(isicv)
    # presses come from the Fire key when the match has Keys rows, else from the trigger state in the ticks; the
    # ticks' own value is kept as frame_* (not a feature) so the two can be compared
    if pr_frames is None:
        pr_frames = pr
    f.update(press_fire_features(pr))
    f.update({f"frame_{k}": v for k, v in press_fire_features(pr_frames).items()})
    f["H_gap50"] = q(bgaps, 50) if len(bgaps) else NAN

    # ------------------------------------------------------------------ I engagements and line of sight
    eps = runs(V & vis, min_len=2, merge_gap=int(1.0 * HZ))
    deaths = ev[ev["event_type"] == "DEATH"]["match_time"].to_numpy()
    kill_t = kills["match_time"].to_numpy()
    in_shots = ev_all[(ev_all["event_type"] == "SHOT") & (ev_all["target_id"] == aid)]["match_time"].to_numpy()
    hits = ev[ev["event_type"] == "HIT"]
    hit_t = hits["match_time"].to_numpy()
    durs, kshare, dshare, first, win_first, dmg_ep, approach = [], 0, 0, [], [], [], []
    hp = a["hp"].to_numpy()
    retreat_low, low_eps = 0, 0
    for s, e in eps:
        ts_, te_ = t[s], t[min(e, len(t) - 1)]
        durs.append((e - s) * DT)
        k_in = ((kill_t >= ts_) & (kill_t <= te_ + 0.3)).any()
        d_in = ((deaths >= ts_) & (deaths <= te_ + 0.6)).any()
        kshare += int(k_in)
        dshare += int(d_in)
        my_first = st[(st >= ts_) & (st <= te_)]
        their_first = in_shots[(in_shots >= ts_ - 0.2) & (in_shots <= te_)]
        if my_first.size or their_first.size:
            me_first = my_first.size > 0 and (their_first.size == 0 or my_first[0] <= their_first[0])
            first.append(me_first)
            if me_first:
                win_first.append(k_in)
        dmg_ep.append(float(hits.loc[(hit_t >= ts_) & (hit_t <= te_), "damage"].sum()))
        dd = dist[s:e]
        if e - s > 4:
            approach.append(float(np.median(np.diff(dd)) * HZ))
        if (hp[s:e] < 50).any():
            low_eps += 1
            if not k_in and not d_in:
                retreat_low += 1
    n_ep = len(eps)
    f["I_rate"] = per_min(n_ep, secs_valid)
    f["I_dur50"], f["I_dur90"] = q(durs, 50), q(durs, 90)
    f["I_kill_share"] = kshare / n_ep if n_ep else NAN
    f["I_death_share"] = dshare / n_ep if n_ep else NAN
    f["I_first_share"] = mean(first) if first else NAN
    f["I_win_first"] = mean(win_first) if win_first else NAN
    f["I_dmg_ep"] = q(dmg_ep, 50)
    f["I_approach50"] = q(approach, 50)
    f["I_retreat_low"] = retreat_low / low_eps if low_eps else NAN
    f["I_expo"] = frac(a["has_los_360"].to_numpy() == 1, V)
    raw_vis = runs(V & vis, min_len=1)
    f["I_peek_rate"] = per_min(len(raw_vis), secs_valid)
    f["I_peek50"] = q([(e - s) * DT for s, e in raw_vis], 50)
    f["I_multi"] = frac(a["visible_enemy_count"].to_numpy() >= 2, combat)
    ttk = []
    for _, r in kills.iterrows():
        hv = hits[(hits["target_id"] == r["target_id"]) & (hit_t <= r["match_time"]) & (hit_t >= r["match_time"] - 5.0)]
        if len(hv):
            ttk.append(r["match_time"] - hv["match_time"].min())
    f["I_ttk50"] = q(ttk, 50)
    ttd = []
    din_t = ev_in["match_time"].to_numpy()
    for td in deaths:
        h_ = din_t[(din_t <= td) & (din_t >= td - 5.0)]
        if h_.size:
            ttd.append(td - h_.min())
    f["I_ttd50"] = q(ttd, 50)

    # ------------------------------------------------------------------ J close, mid and far combat
    if nshots:
        sdist = shots["dist_m"].to_numpy(dtype=float)
        ads_at, _ = at_time(st, "is_aiming")
        spd_at, _ = at_time(st, "speed")
        hit_dist = hits["dist_m"].to_numpy(dtype=float)
        for lab, lo, hi in RANGE_BINS:
            m_ = (sdist >= lo) & (sdist < hi)
            f[f"J_share_{lab}"] = float(m_.mean())
            ok_ = m_.sum() >= 8
            f[f"J_ads_{lab}"] = float(np.mean(ads_at[m_] == 1)) if ok_ else NAN
            f[f"J_spd_{lab}"] = q(spd_at[m_], 50) if ok_ else NAN
            nh = int(((hit_dist >= lo) & (hit_dist < hi)).sum())
            f[f"J_acc_{lab}"] = float(min(1.0, nh / m_.sum())) if ok_ else NAN
        f["J_shot_dist50"], f["J_shot_dist90"] = q(sdist, 50), q(sdist, 90)
    else:
        for lab, _, _ in RANGE_BINS:
            for k in ("share", "ads", "spd", "acc"):
                f[f"J_{k}_{lab}"] = NAN
        f["J_shot_dist50"] = f["J_shot_dist90"] = NAN
    f["J_eng_dist50"] = q([dist[s] for s, e in eps], 50)
    # f2: tap share and crosshair height vs chest (first shot of a burst, degrees, + = above) by range
    r1 = rc[rc["shot_idx"] == 1] if len(rc) and "dist_m" in rc.columns else None
    for lab, lo, hi in RANGE_BINS:
        f[f"J_tap_{lab}"] = press_tap_share(pr, lo, hi)
        f[f"frame_J_tap_{lab}"] = press_tap_share(pr_frames, lo, hi)
        if r1 is not None and len(r1):
            d1 = r1["dist_m"].to_numpy(float)
            m1 = (d1 >= lo) & (d1 < hi)
            ev1 = pd.to_numeric(r1["err_pitch_deg"], errors="coerce").to_numpy(float)
            f[f"J_aimv_{lab}"] = q(ev1[m1], 50) if m1.sum() >= 4 else NAN
        else:
            f[f"J_aimv_{lab}"] = NAN

    # ------------------------------------------------------------------ K tactics
    re_ = ev[ev["event_type"] == "RELOAD_END"].sort_values("match_time")
    ratios, left = [], []
    for _, r in rs.iterrows():
        try:
            l_ = float(r["extra"])
        except (TypeError, ValueError):
            continue
        left.append(l_)
        nxt = re_[re_["match_time"] > r["match_time"]]
        if len(nxt):
            try:
                cap = float(nxt.iloc[0]["extra"])
                if cap > 0:
                    ratios.append(l_ / cap)
            except (TypeError, ValueError):
                pass
    f["K_reload_left50"] = q(left, 50)
    f["K_reload_ratio50"] = q(ratios, 50)
    f["K_reload_tac"] = frac(np.array(ratios) >= 0.3) if ratios else NAN
    if len(rs):
        vis_at, _ = at_time(rs["match_time"], "has_visible_enemy")
        f["K_reload_combat"] = float(np.mean(vis_at == 1))
    else:
        f["K_reload_combat"] = NAN
    f["K_reload_rate"] = per_min(len(rs), secs_valid)
    f["K_reload_cancel"] = float(nm("RELOAD_CANCEL") / len(rs)) if len(rs) else NAN
    gr = ev[ev["event_type"] == "GRENADE_THROW"]
    f["K_nade_rate"] = per_min(len(gr), secs_valid)
    if len(gr):
        vis_at, idx_ = at_time(gr["match_time"], "has_visible_enemy")
        f["K_nade_blind"] = float(np.mean(vis_at == 0))
        f["K_nade_dist50"] = q(dist[idx_][dist[idx_] > 0], 50)
    else:
        f["K_nade_blind"] = f["K_nade_dist50"] = NAN
    nade_hits = hits[hits["weapon"].astype(str).str.contains("renade|Frag", case=False, regex=True)]
    # 12-11: builds from 12.11.26.5 tag blast damage (weapon FragGrenade, extra "blast"); the human logs before that carry
    # the thrower's gun name, so blast rows are left out here until human logs with the tag exist (keeps both sides at 0)
    if "extra" in nade_hits:
        nade_hits = nade_hits[~nade_hits["extra"].astype(str).str.contains("blast", regex=False)]
    f["K_nade_dmg_per"] = float(nade_hits["damage"].sum() / len(gr)) if len(gr) else NAN
    f["K_switch_rate"] = per_min(nm("WEAPON_SWITCH"), secs_valid)
    f["K_lean_duty"] = frac(np.abs(a["lean"].to_numpy()) > 0.3, V)
    back, nd = 0, 0
    for td in deaths:
        h_ = ev_in[(din_t <= td) & (din_t >= td - 1.0)]
        if len(h_):
            nd += 1
            back += int(abs(float(h_.iloc[-1]["err_deg"])) > 90.0)
    f["K_death_back"] = back / nd if nd else NAN
    if deaths.size:
        for col, key in (("is_reloading", "K_death_reload"), ("is_sprinting", "K_death_sprint"),
                         ("is_aiming", "K_death_ads")):
            v_, _ = at_time(deaths - 0.05, col)
            f[key] = float(np.mean(v_ == 1))
    else:
        f["K_death_reload"] = f["K_death_sprint"] = f["K_death_ads"] = NAN
    lifek = []
    kt_sorted = np.sort(kill_t)
    for s, e in lives:
        lifek.append(int(((kt_sorted >= t[s]) & (kt_sorted <= t[min(e, len(t) - 1)])).sum()))
    f["K_kills_per_life"] = mean(lifek)

    # ------------------------------------------------------------------ L outcomes
    nk, ndth = len(kills), deaths.size
    f["L_kd"] = nk / max(ndth, 1)
    f["L_kpm"], f["L_dpm"] = per_min(nk, secs_valid), per_min(ndth, secs_valid)
    f["L_acc"] = float(len(hits) / nshots) if nshots else NAN
    f["L_hs"] = float((hits["zone"].astype(str) == "Head").mean()) if len(hits) else NAN
    f["L_dmg_pm"] = float(hits["damage"].sum() / mins)
    f["L_taken_pm"] = float(ev_in["damage"].sum() / mins) if len(ev_in) else 0.0

    # ------------------------------------------------------------------ M sequence and rhythm
    # 0.25 s symbols: 0 dead, 1 fire, 2 ads-still, 3 ads-move, 4 sprint, 5 move, 6 still, 7 reload
    step_n = int(0.25 * HZ)
    sym = np.full(len(t), 6, np.int8)
    sym[spd > 0.5] = 5
    sym[spr] = 4
    sym[ads & (spd <= 0.5)] = 2
    sym[ads & (spd > 0.5)] = 3
    sym[a["is_reloading"].to_numpy() == 1] = 7
    sym[fire] = 1
    sym[~alive] = 0
    s4 = sym[::step_n]
    v4 = V[::step_n]
    pairs = [(x, y) for x, y, ok1, ok2 in zip(s4[:-1], s4[1:], v4[:-1], v4[1:]) if ok1 and ok2]
    if len(pairs) > 20:
        M = np.zeros((8, 8))
        for x, y in pairs:
            M[x, y] += 1
        rows = M.sum(1, keepdims=True)
        P = np.divide(M, rows, out=np.zeros_like(M), where=rows > 0)
        pi = rows[:, 0] / rows.sum()
        with np.errstate(divide="ignore", invalid="ignore"):
            H = -np.nansum(pi[:, None] * np.where(P > 0, P * np.log2(P), 0.0))
        f["M_trans_ent"] = float(H)
        f["M_stay"] = float(np.trace(M) / M.sum())
        for (x, y), key in (((4, 1), "M_sprint_fire"), ((1, 7), "M_fire_reload"), ((6, 5), "M_still_move"),
                            ((4, 2), "M_sprint_ads")):
            f[key] = float(P[x, y])
    else:
        for key in ("M_trans_ent", "M_stay", "M_sprint_fire", "M_fire_reload", "M_still_move", "M_sprint_ads"):
            f[key] = NAN
    f["M_burst_shots"] = burstiness(st)
    f["M_burst_pans"] = burstiness(pans[:, 3]) if len(pans) else NAN
    f["M_burst_ads"] = burstiness(adsin)
    ac = []
    for s, e in runs(roam, min_len=int(6 * HZ)):
        x = w[s:e] - w[s:e].mean()
        if x.std() < 1e-6:
            continue
        c_ = np.correlate(x, x, "full")[x.size - 1:]
        c_ = c_ / c_[0]
        ac.append(float(c_[int(0.25 * HZ):int(3 * HZ)].max()))
    f["M_ac_peak"] = mean(ac)

    # ------------------------------------------------------------------ X hi-res flick shape (in-game Flicks file)
    if hires and len(fl):
        f["X_dur50"], f["X_pv50"] = q(fl["duration_s"], 50), q(fl["peak_ang_vel"], 50)
        f["X_ttp_mean"], f["X_str50"] = mean(fl["time_to_peak_frac"]), q(fl["straightness_ratio"], 50)
        f["X_over50"], f["X_ferr50"] = q(fl["overshoot_deg"], 50), q(fl["final_err_deg"], 50)
    else:
        for k in ("X_dur50", "X_pv50", "X_ttp_mean", "X_str50", "X_over50", "X_ferr50"):
            f[k] = NAN
    return f


# ---------------------------------------------------------------------------------------------------- per match

def match_segments(duration: float) -> list[tuple[float, float]]:
    n = max(1, int(round(duration / SEG_LEN)))
    edges = np.linspace(0.0, duration, n + 1)
    return list(zip(edges[:-1], edges[1:]))


def extract_match(m: D.Match) -> list[dict]:
    raw = D.load_raw(m)
    grid = D.load_grid(m)
    at = D.actor_table(raw).set_index("actor_id")
    ev = raw["events"]
    ev = ev[ev["event_type"] != "event_type"].copy()
    for c in ("match_time", "dist_m", "err_deg", "damage"):
        ev[c] = pd.to_numeric(ev[c], errors="coerce")
    for c in ("actor_id", "target_id"):
        ev[c] = pd.to_numeric(ev[c], errors="coerce").fillna(-1).astype(int)
    fl = raw["flicks"]
    rc = raw["recoil"]
    tk = raw["ticks"]
    hz = float(m.meta.get("measuredSampleHz") or 0)
    hires = hz >= 100.0
    dur = float(m.meta.get("durationSeconds") or grid["t"].max())
    out = []
    for aid, a in grid.groupby("actor_id", sort=True):
        if aid not in at.index:
            continue
        info = at.loc[aid]
        ev_a = ev[ev["actor_id"] == aid]
        # schema 7 also logs damage a soldier did to himself (or with no attacker); older logs never had those rows
        ev_in_a = ev[(ev["event_type"] == "DAMAGE_TAKEN") & (ev["actor_id"] == aid)
                     & (ev["target_id"] > 0) & (ev["target_id"] != aid)]
        fl_a = fl[fl["actor_id"] == aid] if len(fl) else fl
        rc_a = rc[rc["actor_id"] == aid] if len(rc) else rc
        tk_a = tk[tk["participant_id"] == aid].sort_values("match_time")
        shots_a = ev_a[ev_a["event_type"] == "SHOT"].sort_values("match_time")
        pr_a = PR.press_table(tk_a, shots_a, D.actor_keys(raw, int(aid)))
        src = pr_a.attrs.get("source", "frames")
        prf_a = PR.press_table_frames(tk_a, shots_a) if src == "keys" else pr_a
        for si, (t0, t1) in enumerate(match_segments(dur)):
            sl = a[(a["t"] >= t0) & (a["t"] < t1)].reset_index(drop=True)
            if sl["valid"].sum() < 20 * HZ:      # fewer than 20 s alive: too little to judge
                continue
            in_t = lambda df, col="match_time": df[(df[col] >= t0) & (df[col] < t1)]
            feats = segment_features(sl, in_t(ev_a), in_t(ev_in_a), in_t(ev), in_t(fl_a, "start_t") if len(fl_a) else fl_a,
                                     rc_a[(rc_a["burst_id"].isin(rc_a["burst_id"]))] if len(rc_a) == 0 else
                                     _recoil_slice(rc_a, ev_a, t0, t1), int(aid), t0, t1, hires,
                                     pr=pr_a[(pr_a["t0"] >= t0) & (pr_a["t0"] < t1)],
                                     pr_frames=prf_a[(prf_a["t0"] >= t0) & (prf_a["t0"] < t1)])
            row = {"source": m.source, "kind": m.kind, "match": m.key, "match_idx": m.idx, "scene": m.scene,
                   "condition": m.condition, "rating": m.rating, "actor_id": int(aid), "name": str(info["display_name"]),
                   "group": str(info["group"]), "difficulty": int(info["difficulty"]), "seg": si, "t0": t0, "t1": t1,
                   "alive_s": float(sl["valid"].sum() * DT), "hz": hz,
                   "schema": m.schema, "fov_gate": m.gate, "press_src": src}
            row.update(feats)
            out.append(row)
    return out


def _recoil_slice(rc_a: pd.DataFrame, ev_a: pd.DataFrame, t0: float, t1: float) -> pd.DataFrame:
    """Slice an actor's recoil rows to [t0, t1). Schema v6 writes match_time directly; older logs map by SHOT order."""
    if not len(rc_a):
        return rc_a.iloc[0:0]
    if "match_time" in rc_a.columns:
        mt = pd.to_numeric(rc_a["match_time"], errors="coerce").to_numpy(dtype=float)
        if np.isfinite(mt).any():
            keep = (mt >= t0) & (mt < t1)
            out = rc_a[keep].copy()
            if "dist_m" in out.columns:
                out["dist_m"] = pd.to_numeric(out["dist_m"], errors="coerce")
            return out
    sh = ev_a[ev_a["event_type"] == "SHOT"].sort_values("match_time")
    shots = sh["match_time"].to_numpy()
    if not len(shots):
        return rc_a.iloc[0:0]
    r = rc_a.reset_index(drop=True)
    n = min(len(r), len(shots))
    times = np.full(len(r), np.nan)
    times[:n] = shots[:n]                      # one recoil row per shot, in firing order
    dists = np.full(len(r), np.nan)
    dists[:n] = sh["dist_m"].to_numpy(dtype=float)[:n]
    keep = (times >= t0) & (times < t1)
    out = r[keep].copy()
    out["dist_m"] = dists[keep]                # f2: the shot's range, for J_aimv_*
    return out


# f4: inputs are repaired by the loader (dead rows, schema 6 meanings, hit_target), presses come from the Fire key when
# recorded, and self damage is left out. Bump when a feature definition changes: cached per-match tables are rebuilt.
FEATURE_VERSION = "f4"


def load_features(m: D.Match, force: bool = False) -> pd.DataFrame:
    p = D._cache_dir(m) / f"features_{FEATURE_VERSION}.parquet"
    if p.exists() and not force:
        return pd.read_parquet(p)
    df = pd.DataFrame(extract_match(m))
    p.parent.mkdir(parents=True, exist_ok=True)
    df.to_parquet(p, index=False)
    return df


def extract(matches: list[D.Match], verbose=True, force=False) -> pd.DataFrame:
    parts = []
    for m in matches:
        try:
            df = load_features(m, force)
            if len(df):
                df["rating"] = m.rating      # ratings can be corrected after the cache was built (12-10: 2aiA queue 5)
            parts.append(df)
        except Exception as ex:  # keep going; report the match
            print(f"  ! {m.key}: {type(ex).__name__}: {ex}", flush=True)
            continue
        if verbose:
            print(f"  {m.key} {m.scene} -> {len(parts[-1])} segments", flush=True)
    return pd.concat(parts, ignore_index=True) if parts else pd.DataFrame()


FEATURE_PREFIXES = tuple(DOMAIN_NAMES)


def feature_columns(df: pd.DataFrame) -> list[str]:
    return [c for c in df.columns if len(c) > 2 and c[1] == "_" and c[0] in DOMAIN_NAMES]

"""HLI v3 data layer: find matches, cache CSVs as parquet, resample every actor onto one common time grid.

Why a common grid: the player build records about 140-165 samples/s (one row per frame), the editor bench about 42/s.
Per-tick kinematics (angular speed, still-hand share, jitter, flick shape) would then differ by frame rate alone.
Every actor is therefore resampled to GRID_HZ by averaging inside each bin (a box low-pass, so the 150 Hz human data
is not aliased) and holding the last value for states (sprint, ADS, ...). Look/recoil deltas are integrated, so the
grid keeps the exact total rotation.
"""

from __future__ import annotations

import json
import re
from dataclasses import dataclass, field
from pathlib import Path

import numpy as np
import pandas as pd

ROOT = Path(__file__).resolve().parents[2]
BUILD_LOGS = Path(r"H:/Unity Projects/Builds/Lead Rush 2/Data/Logs/Experiments")
CACHE = ROOT / "Logs" / "HLI3_cache"
GRID_HZ = 40.0

# Human sessions, newest gunplay first. weight = how much each session counts in the reference (user 12-10: the
# 2aiA gunplay "works much better", so it leads; 3hjH had the old gunplay; Rq4f is one extra LLM match).
# sessions played with the new gunplay (12-07 onward): the gunplay domains use only these
NEW_GUNPLAY = ("2aiA", "nda4")
HUMAN_SESSIONS = {
    "nda4": {"dir": BUILD_LOGS / "6_Tokey_nda4", "weight": 1.0, "gunplay": "v12.10"},   # user 12-11: new data set
    "2aiA": {"dir": BUILD_LOGS / "5_Tokey_2aiA", "weight": 1.0, "gunplay": "v12.07"},
    "3hjH": {"dir": BUILD_LOGS / "4_Tokey_3hjH", "weight": 0.5, "gunplay": "v12.06-old"},
    "Rq4f": {"dir": BUILD_LOGS / "4_Tokey_Rq4f", "weight": 0.5, "gunplay": "v12.06-old"},
    # user 12-18 04:50: "after these gunplay fixes, i'll play more rounds with the new gun, you should modify hli again for that
    # too." Quick-play rounds are recorded under Skirmish (one adhoc folder per sitting); this set takes those played on build
    # hud25 or later (12-18 05:29 on: FAL/AK-74N recoil fix, recoil a little lower on every gun). Not yet in HUMAN_SOURCES.
    "sk18": {"dirs": lambda: _skirmish_since("20261218_0529"), "weight": 1.0, "gunplay": "v12.18"},
}

STATE_COLS = [
    "alive", "is_sprinting", "is_crouching", "is_proning", "is_aiming", "is_firing", "is_reloading", "has_visible_enemy",
    "has_los_360", "visible_enemy_count", "target_id", "target_in_fov", "is_grounded", "is_sliding", "is_flicking",
    "kills", "deaths", "ammo_mag", "weapon_code", "optic_code",
    # Schema v6
    "is_point_aiming", "mag_cap", "is_suppressed", "fire_mode", "reload_kind", "grenades_left", "ui_overlay_mask",
]
MEAN_COLS = [
    "pos_x", "pos_y", "pos_z", "vel_x", "vel_y", "vel_z", "speed", "pitch", "move_x", "move_y", "raw_wasd_x", "raw_wasd_y",
    "aim_blend", "lean", "hp", "armor", "nearest_enemy_dist", "err_yaw_deg", "err_pitch_deg", "err_total_deg",
    "enemy_vel_lat", "near_cover_dist", "incoming_hit_rel_yaw", "incoming_hit_age_s", "crosshair_ray_dist",
    "wall_clear_left", "wall_clear_right",
    # Schema v6
    "body_view_pitch", "body_view_yaw", "sight_off_yaw_deg", "sight_off_pitch_deg", "ads_eased", "spread_deg", "fov_deg",
]
SUM_COLS = [
    "raw_look_dx", "raw_look_dy", "recoil_dx", "recoil_dy",
    # Schema v6
    "recoil_pat_dx", "recoil_pat_dy", "view_kick_dx", "view_kick_dy", "flinch_dx", "flinch_dy",
]


@dataclass
class Match:
    source: str            # "2aiA", "3hjH", "Rq4f", "iter29", ...
    kind: str              # "human_session" or "bench"
    idx: int               # match index inside the source
    path: Path
    meta: dict = field(default_factory=dict)
    rating: float | None = None   # blind Turing rating of this match (human sessions)
    condition: str = ""

    @property
    def key(self) -> str:
        return f"{self.source}_m{self.idx:02d}"

    @property
    def scene(self) -> str:
        return self.meta.get("scene", "?")


def _read_csv(p: Path, **kw) -> pd.DataFrame:
    try:
        return pd.read_csv(p, encoding="utf-8-sig", engine="pyarrow", **kw)
    except Exception:
        return pd.read_csv(p, encoding="utf-8-sig", low_memory=False, **kw)


def _skirmish_since(stamp: str) -> list[Path]:
    """Skirmish sittings (adhoc_YYYYMMDD_HHMMSS_...) that started at or after stamp (YYYYMMDD_HHMM)."""
    root = BUILD_LOGS.parent / "Skirmish"
    out = []
    for d in sorted(root.glob("adhoc_*")):
        m = re.match(r"adhoc_(\d{8}_\d{4})", d.name)
        if m and m.group(1) >= stamp:
            out.append(d)
    return out


def discover_human(name: str) -> list[Match]:
    info = HUMAN_SESSIONS[name]
    if "dirs" in info:
        # several sittings: their matches are numbered in order of play
        out, idx = [], 0
        for d in info["dirs"]():
            for md in sorted(d.glob("match_*")):
                if not list(md.glob("Meta_*.json")):
                    continue
                idx += 1
                meta = json.loads(sorted(md.glob("Meta_*.json"))[0].read_text(encoding="utf-8-sig"))
                out.append(Match(name, "human_session", idx, md, meta, None, d.name))
        return out
    d = info["dir"]
    ratings = {}
    rp = sorted(d.glob("Ratings_*.csv"))
    if rp:
        r = pd.read_csv(rp[0], encoding="utf-8-sig")
        for _, row in r.iterrows():
            ratings[int(row["queue_idx"])] = float(row["rating_0_100"])
    out = []
    for md in sorted(d.glob("match_*")):
        m = re.match(r"match_(\d+)_(.+)", md.name)
        if not m or not list(md.glob("Meta_*.json")):
            continue
        idx = int(m.group(1))
        meta = json.loads(sorted(md.glob("Meta_*.json"))[0].read_text(encoding="utf-8-sig"))
        out.append(Match(name, "human_session", idx, md, meta, ratings.get(idx), m.group(2)))
    return out


def discover_bench(tel_root: Path, source: str | None = None) -> list[Match]:
    tel_root = Path(tel_root)
    src = source or tel_root.name.replace("LR2_OldVsNew_Tel_", "")
    out = []
    metas = sorted(tel_root.rglob("Meta_*.json"))
    for i, mp in enumerate(metas, 1):
        meta = json.loads(mp.read_text(encoding="utf-8-sig"))
        out.append(Match(src, "bench", i, mp.parent, meta, None, meta.get("conditionTag", "")))
    return out


def discover_all_benches() -> list[Match]:
    out = []
    for d in sorted((ROOT / "Logs").glob("LR2_OldVsNew_Tel_*")):
        out.extend(discover_bench(d))
    return out


# ---------------------------------------------------------------------------------------------------- raw cache

def _cache_dir(m: Match) -> Path:
    return CACHE / m.source / f"m{m.idx:02d}"


def _codes(series: pd.Series) -> tuple[np.ndarray, list[str]]:
    cat = series.fillna("").astype(str).astype("category")
    return cat.cat.codes.to_numpy(np.int16), list(cat.cat.categories)


def load_raw(m: Match, force: bool = False) -> dict:
    """Ticks/events/flicks/recoil/summary for one match, cached as parquet."""
    cd = _cache_dir(m)
    files = {k: cd / f"{k}.parquet" for k in ("ticks", "events", "flicks", "recoil", "summary")}
    if not force and all(f.exists() for f in files.values()) and (cd / "codes.json").exists():
        out = {k: pd.read_parquet(f) for k, f in files.items()}
        out["codes"] = json.loads((cd / "codes.json").read_text(encoding="utf-8"))
        return out
    cd.mkdir(parents=True, exist_ok=True)
    g = lambda pat: sorted(m.path.glob(pat))[0]
    t = _read_csv(g("Ticks_*.csv"))
    drop = [c for c in ("session_id", "run_id", "match_index", "condition_tag", "display_name", "team", "llm_mode",
                        "is_human", "archetype", "difficulty") if c in t.columns]
    t = t.drop(columns=drop)
    codes = {}
    for c in ("weapon", "optic", "bot_goal", "bot_order", "bot_planned_action"):
        if c in t.columns:
            t[c + "_code"], codes[c] = _codes(t[c])
            t = t.drop(columns=[c])
    for c in t.columns:
        if t[c].dtype == np.float64:
            t[c] = t[c].astype(np.float32)
        elif t[c].dtype == np.int64:
            t[c] = t[c].astype(np.int32)
    t = t.sort_values(["participant_id", "match_time"], kind="stable").reset_index(drop=True)
    ev = _read_csv(g("Events_*.csv"))
    fl = _read_csv(g("Flicks_*.csv"))
    rc = _read_csv(g("Recoil_*.csv"))
    su = _read_csv(g("Summary_*.csv"))
    for df in (ev, fl, rc, su):
        for c in ("session_id", "run_id", "condition_tag"):
            if c in df.columns:
                df[c] = df[c].astype(str)
    for df in (ev, fl, rc):
        for c in df.columns:
            if df[c].dtype == object:
                df[c] = df[c].fillna("").astype(str)
    t.to_parquet(files["ticks"], index=False)
    ev.to_parquet(files["events"], index=False)
    fl.to_parquet(files["flicks"], index=False)
    rc.to_parquet(files["recoil"], index=False)
    su.to_parquet(files["summary"], index=False)
    (cd / "codes.json").write_text(json.dumps(codes), encoding="utf-8")
    return {"ticks": t, "events": ev, "flicks": fl, "recoil": rc, "summary": su, "codes": codes}


def actor_table(raw: dict) -> pd.DataFrame:
    su = raw["summary"].copy()
    su["group"] = np.where(su["is_human"].astype(int) == 1, "Human", su["archetype"].astype(str))
    return su[["participant_id", "display_name", "is_human", "archetype", "difficulty", "group", "kills", "deaths",
               "shots", "hits", "headshots", "damage_dealt", "damage_taken"]].rename(columns={"participant_id": "actor_id"})


# ---------------------------------------------------------------------------------------------------- resampling

def _bin_mean(tb: np.ndarray, v: np.ndarray, n: int) -> np.ndarray:
    s = np.bincount(tb, weights=v, minlength=n)
    c = np.bincount(tb, minlength=n)
    with np.errstate(invalid="ignore", divide="ignore"):
        out = s / c
    return out, c


def _fill(x: np.ndarray) -> np.ndarray:
    """Linear fill of NaN gaps (bins without a sample)."""
    ok = np.isfinite(x)
    if ok.all() or not ok.any():
        return np.nan_to_num(x)
    idx = np.arange(len(x))
    return np.interp(idx, idx[ok], x[ok])


def resample_actor(a: pd.DataFrame, hz: float = GRID_HZ) -> pd.DataFrame:
    """One actor's ticks -> uniform grid. a must be sorted by match_time."""
    t = a["match_time"].to_numpy(np.float64)
    t0 = np.floor(t[0] * hz) / hz
    tb = np.floor((t - t0) * hz + 1e-9).astype(np.int64)
    n = int(tb[-1]) + 1
    out = {"t": t0 + (np.arange(n) + 0.5) / hz}
    occupied = None
    for c in MEAN_COLS:
        if c not in a.columns:
            continue
        v = a[c].to_numpy(np.float64)
        mean, cnt = _bin_mean(tb, np.nan_to_num(v), n)
        out[c] = _fill(mean)
        occupied = cnt if occupied is None else occupied
    # yaw: unwrap first, average, keep unwrapped
    yaw = np.degrees(np.unwrap(np.radians(a["yaw"].to_numpy(np.float64))))
    out["yaw_u"] = _fill(_bin_mean(tb, yaw, n)[0])
    # integrated deltas: exact total rotation per bin
    for c in SUM_COLS:
        if c in a.columns:
            out[c] = np.bincount(tb, weights=np.nan_to_num(a[c].to_numpy(np.float64)), minlength=n)
    # states: last value in the bin, forward-filled over empty bins
    last_idx = np.full(n, -1, np.int64)
    last_idx[tb] = np.arange(len(tb))          # later rows overwrite earlier: last sample of each bin
    filled = np.maximum.accumulate(np.where(last_idx >= 0, last_idx, 0))
    for c in STATE_COLS:
        if c in a.columns:
            out[c] = a[c].to_numpy()[filled]
    out["n_raw"] = np.bincount(tb, minlength=n).astype(np.int16)
    g = pd.DataFrame(out)
    # angular velocity from the averaged view direction (deg/s); masked at respawn teleports below
    g["w_yaw"] = np.gradient(g["yaw_u"].to_numpy(), 1.0 / hz)
    g["w_pitch"] = np.gradient(g["pitch"].to_numpy(), 1.0 / hz)
    g["w"] = np.hypot(g["w_yaw"], g["w_pitch"])
    alive = g["alive"].to_numpy().astype(bool)
    # valid = alive, not within 0.5 s after a respawn or 0.1 s before death (view snaps)
    valid = alive.copy()
    edges = np.flatnonzero(np.diff(alive.astype(np.int8)) != 0) + 1
    k_after, k_before = int(0.5 * hz), int(0.1 * hz)
    for e in edges:
        valid[max(0, e - k_before): e + k_after] = False
    g["valid"] = valid
    return g


def load_grid(m: Match, hz: float = GRID_HZ, force: bool = False) -> pd.DataFrame:
    cd = _cache_dir(m)
    gp = cd / f"grid{int(hz)}.parquet"
    if gp.exists() and not force:
        return pd.read_parquet(gp)
    raw = load_raw(m)
    parts = []
    for aid, a in raw["ticks"].groupby("participant_id", sort=True):
        if len(a) < 20:
            continue
        g = resample_actor(a, hz)
        g.insert(0, "actor_id", int(aid))
        parts.append(g)
    grid = pd.concat(parts, ignore_index=True)
    for c in grid.columns:
        if grid[c].dtype == np.float64:
            grid[c] = grid[c].astype(np.float32)
    grid.to_parquet(gp, index=False)
    return grid


if __name__ == "__main__":
    import sys
    import time
    srcs = sys.argv[1:] or list(HUMAN_SESSIONS)
    for s in srcs:
        ms = discover_human(s) if s in HUMAN_SESSIONS else discover_bench(ROOT / "Logs" / f"LR2_OldVsNew_Tel_{s}")
        for m in ms:
            t0 = time.time()
            raw = load_raw(m)
            g = load_grid(m)
            print(f"{m.key} {m.scene:15s} ticks={len(raw['ticks']):7d} grid={len(g):6d} "
                  f"hz={m.meta.get('measuredSampleHz')} rating={m.rating} {time.time()-t0:.1f}s", flush=True)

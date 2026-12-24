"""HLI v3 data layer: find matches, cache CSVs as parquet, resample every actor onto one common time grid.

Why a common grid: the player build records about 140-165 samples/s (one row per frame), the editor bench about 42/s.
Per-tick kinematics (angular speed, still-hand share, jitter, flick shape) would then differ by frame rate alone.
Every actor is therefore resampled to GRID_HZ by averaging inside each bin (a box low-pass, so the 150 Hz human data
is not aliased) and holding the last value for states (sprint, ADS, ...). Look/recoil deltas are integrated, so the
grid keeps the exact total rotation.

Every match is read through telemetry_schema.load_match, so schema 5, 6 and 7 columns all mean the same thing here.
"""

from __future__ import annotations

import datetime as dt
import json
import re
import sys
from dataclasses import dataclass, field
from functools import lru_cache
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))   # Tools, for the shared schema module
import telemetry_schema as TS  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
BUILD_LOGS = Path(r"H:/Unity Projects/Builds/Lead Rush 2/Data/Logs/Experiments")
CACHE = ROOT / "Logs" / "HLI3_cache"
GRID_HZ = 40.0

# Human sessions, newest gunplay first. weight = how much each session counts in the reference (user 12-10: the
# 2aiA gunplay "works much better", so it leads; 3hjH had the old gunplay; Rq4f is one extra LLM match).
# sessions played with the new gunplay (12-07 onward): the gunplay domains use only these
NEW_GUNPLAY = ("2aiA", "nda4", "new1221")
# new recordings are picked up by themselves from this day on (schema 7: finished matches with a person playing)
NEW_HUMAN_SINCE = "20261221"
NEW_HUMAN_MIN_ALIVE_S = 120.0
HUMAN_SESSIONS = {
    "nda4": {"dir": BUILD_LOGS / "6_Tokey_nda4", "weight": 1.0, "gunplay": "v12.10"},   # user 12-11: new data set
    "2aiA": {"dir": BUILD_LOGS / "5_Tokey_2aiA", "weight": 1.0, "gunplay": "v12.07"},
    "3hjH": {"dir": BUILD_LOGS / "4_Tokey_3hjH", "weight": 0.5, "gunplay": "v12.06-old"},
    "Rq4f": {"dir": BUILD_LOGS / "4_Tokey_Rq4f", "weight": 0.5, "gunplay": "v12.06-old"},
    # user 12-18 04:50: "after these gunplay fixes, i'll play more rounds with the new gun, you should modify hli again for that
    # too." Quick-play rounds are recorded under Skirmish (one adhoc folder per sitting); this set takes those played on build
    # hud25 or later (12-18 05:29 on: FAL/AK-74N recoil fix, recoil a little lower on every gun). Not yet in HUMAN_SOURCES.
    # It ends before 12-21 so that no sitting is in two sets.
    "sk18": {"dirs": lambda: _skirmish_since("20261218_0529", until=NEW_HUMAN_SINCE), "weight": 1.0, "gunplay": "v12.18"},
    # every usable schema 7 recording from 12-21 on, found by itself (see new_human_matches)
    "new1221": {"matches": lambda: new_human_matches(), "weight": 1.0, "gunplay": "v12.21"},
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
    meta_file: Path | None = None     # which Meta of the folder: its files are read by the same tag
    schema: int = 0
    gate: str = "settings_fov"        # "live_fov" (schema 6): visibility is not comparable, never in a human reference
    _tag: str = ""

    @property
    def key(self) -> str:
        return f"{self.source}_m{self.idx:02d}"

    @property
    def scene(self) -> str:
        return self.meta.get("scene", "?")

    @property
    def tag(self) -> str:
        """Fingerprint of the data and the loader, part of the cache folder name."""
        if not self._tag:
            self._tag = TS.cache_tag(self.path, self.meta_file)
        return self._tag


_SAID: set[str] = set()


def _say(msg: str) -> None:
    """Every match that is left out is named, but only once per run."""
    if msg not in _SAID:
        _SAID.add(msg)
        print(msg, flush=True)


def make_match(source: str, kind: str, idx: int, meta_file: Path, rating: float | None = None, condition: str = "") -> Match:
    meta = TS.read_meta(meta_file)
    version = TS.schema_of(meta)
    return Match(source, kind, idx, meta_file.parent, meta, rating, condition, meta_file, version, TS.gate_of(version))


def _skirmish_since(stamp: str, until: str = "99999999") -> list[Path]:
    """Skirmish sittings (adhoc_YYYYMMDD_HHMMSS_...) that started at or after stamp (YYYYMMDD_HHMM), before until."""
    root = BUILD_LOGS.parent / "Skirmish"
    out = []
    for d in sorted(root.glob("adhoc_*")):
        m = re.match(r"adhoc_(\d{8}_\d{4})", d.name)
        if m and stamp <= m.group(1) < until:
            out.append(d)
    return out


def _reference_match(name: str, idx: int, md: Path, rating: float | None, condition: str) -> Match | None:
    """A match of a named human set, or None (said why) when it must not be in a reference."""
    meta_file = TS.find_meta(md)
    m = make_match(name, "human_session", idx, meta_file, rating, condition)
    why = TS.unfinished_reason(md, m.meta)
    if why is None and m.gate == "live_fov":
        why = "schema 6: visibility used the live camera field of view"
    if why:
        _say(f"  {name}: left out {md}: {why}")
        return None
    return m


def discover_human(name: str) -> list[Match]:
    info = HUMAN_SESSIONS[name]
    if "matches" in info:
        return info["matches"]()
    if "dirs" in info:
        # several sittings: their matches are numbered in order of play
        out, idx = [], 0
        for d in info["dirs"]():
            for md in sorted(d.glob("match_*")):
                if not list(md.glob("Meta_*.json")):
                    _say(f"  {name}: left out {md}: no Meta_*.json (the save did not finish)")
                    continue
                idx += 1
                m = _reference_match(name, idx, md, None, d.name)
                if m is not None:
                    out.append(m)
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
        mm = re.match(r"match_(\d+)_(.+)", md.name)
        if not mm:
            continue
        if not list(md.glob("Meta_*.json")):
            _say(f"  {name}: left out {md}: no Meta_*.json (the save did not finish)")
            continue
        idx = int(mm.group(1))
        m = _reference_match(name, idx, md, ratings.get(idx), mm.group(2))
        if m is not None:
            out.append(m)
    return out


# ---------------------------------------------------------------------------------------------------- new recordings

# command line flags that mean a script drove the run (LR2RunFlags.AutomationFlags): not a person playing
_SCRIPTED_FLAGS = ("-batchmode", "-lr2aimbench", "-lr2menumedia", "-lr2killcammedia", "-lr2fxmedia", "-lr2fxshots",
                   "-lr2capturemedia", "-lr2capturepreviews", "-lr2lightshots", "-lr2gifrun", "-lr2qabot", "-lr2robot",
                   "-lr2posecheck", "-lr2replaycheck", "-lr2verify", "-lr2demoprobe", "-lr2deathtest", "-lr2gripcheck",
                   "-lr2aimtest", "-lr2adswallcheck", "-lr2adswalkcheck", "-lr2extrascheck", "-lr2flipguard",
                   "-lr2autoexit", "-lr2duration", "-lr2aimlabcheck", "-lr2presentdrive", "-lr2hudshots",
                   "-lr2quickmatch", "-lr2netauto", "-lr2netbot", "-lr2server", "-lr2menuprobe", "-lr2exprun")


def _scripted(meta: dict) -> str | None:
    run = meta.get("run") if isinstance(meta.get("run"), dict) else {}
    for value in (run.get("automationReason"), run.get("automation"), meta.get("automationReason")):
        if isinstance(value, str) and value:
            return value
    cl = meta.get("commandLine")
    words = (" ".join(map(str, cl)) if isinstance(cl, list) else str(cl or "")).lower().replace('"', " ").split()
    return next((f for f in _SCRIPTED_FLAGS if f in words), None)


def _played_on(sitting: Path, meta_file: Path, meta: dict) -> str:
    """YYYYMMDD, local time: from the sitting's folder name, else the match start, else when the file was written."""
    m = re.match(r"adhoc_(\d{8})_\d{4}", sitting.name)
    if m:
        return m.group(1)
    started = str(meta.get("startedUtc") or "")
    try:
        t = dt.datetime.fromisoformat(started.replace("Z", "+00:00"))
        if t.tzinfo is None:
            t = t.replace(tzinfo=dt.timezone.utc)
        return t.astimezone().strftime("%Y%m%d")
    except ValueError:
        return dt.datetime.fromtimestamp(meta_file.stat().st_mtime).strftime("%Y%m%d")


def _judge_new(md: Path, sitting: Path) -> tuple[str | None, Path | None, str]:
    """(why left out, or None when taken; the Meta file; what to say when taken). "old" = before the first day."""
    if not list(md.glob("Meta_*.json")):
        day = dt.datetime.fromtimestamp(md.stat().st_mtime).strftime("%Y%m%d")
        return ("old" if day < NEW_HUMAN_SINCE else "no Meta_*.json (the save did not finish)"), None, ""
    meta_file = TS.find_meta(md)
    meta = TS.read_meta(meta_file)
    if _played_on(sitting, meta_file, meta) < NEW_HUMAN_SINCE:
        return "old", meta_file, ""
    why = TS.unfinished_reason(md, meta)
    if why:
        return why, meta_file, ""
    version = meta.get("schemaVersion")
    if version != TS.CURRENT_SCHEMA:
        extra = " (live field of view gate)" if version == 6 else ""
        return f"schema {version}, needs {TS.CURRENT_SCHEMA}{extra}", meta_file, ""
    if meta.get("completed") is not True:
        return "Meta does not say completed=true", meta_file, ""
    if list(md.glob("*.part")):
        return "a file of the match was not finished (.part)", meta_file, ""
    script = _scripted(meta)
    if script:
        return f"scripted run ({script})", meta_file, ""
    su = TS.read_table(TS.file_of(meta_file, meta, "Summary"))
    humans = su[su["is_human"].astype(int) == 1]
    if not len(humans):
        return "no human actor", meta_file, ""
    t = TS.read_table(TS.file_of(meta_file, meta, "Ticks"), usecols=["participant_id", "match_time", "alive"])
    best, shots = 0.0, 0
    for _, h in humans.iterrows():
        a = t[t["participant_id"] == int(h["participant_id"])].sort_values("match_time", kind="stable")
        step = np.clip(np.diff(a["match_time"].to_numpy(np.float64), prepend=np.nan), 0.0, 0.5)
        alive_s = float(np.nansum(step[a["alive"].to_numpy() == 1]))
        if alive_s >= best:
            best, shots = alive_s, int(h["shots"])
    if best < NEW_HUMAN_MIN_ALIVE_S:
        return f"the human was alive {best:.0f} s, needs {NEW_HUMAN_MIN_ALIVE_S:.0f}", meta_file, ""
    if shots == 0:
        return "the human never fired (an idle player slot)", meta_file, ""
    return None, meta_file, f"{best:.0f} s alive, {shots} shots, {meta.get('scene', '?')}"


@lru_cache(maxsize=None)
def _scan_new() -> tuple:
    logs = BUILD_LOGS.parent
    taken, left, old, empty = [], [], 0, []
    for root in (logs / "Skirmish", logs / "Experiments"):
        if not root.is_dir():
            left.append((root, "folder not found"))
            continue
        for sitting in sorted(p for p in root.iterdir() if p.is_dir()):
            matches = sorted(p for p in sitting.glob("match_*") if p.is_dir())
            if not matches:
                empty.append(sitting)
            for md in matches:
                try:
                    why, meta_file, note = _judge_new(md, sitting)
                except Exception as ex:          # a broken match is reported, never dropped without a word
                    why, meta_file, note = f"cannot be read: {type(ex).__name__}: {ex}", None, ""
                if why == "old":
                    old += 1
                elif why:
                    left.append((md, why))
                else:
                    taken.append((md, meta_file, note))
    print(f"new human recordings from {NEW_HUMAN_SINCE} under {logs}: {len(taken)} taken, {len(left)} left out "
          f"({old} older matches not considered)", flush=True)
    for md, _, note in taken:
        print(f"  taken     {md.parent.name}/{md.name}: {note}", flush=True)
    for md, why in left:
        print(f"  left out  {md.parent.name}/{md.name}: {why}", flush=True)
    for sitting in empty:
        m = re.match(r"adhoc_(\d{8})_", sitting.name)
        if m and m.group(1) >= NEW_HUMAN_SINCE:
            print(f"  left out  {sitting.name}: no match folders", flush=True)
    return tuple((md, meta_file) for md, meta_file, _ in taken)


def new_human_matches() -> list[Match]:
    return [make_match("new1221", "human_session", i, meta_file, None, md.parent.name)
            for i, (md, meta_file) in enumerate(_scan_new(), 1)]


# ---------------------------------------------------------------------------------------------------- benches

def discover_bench(tel_root: Path, source: str | None = None) -> list[Match]:
    tel_root = Path(tel_root)
    src = source or tel_root.name.replace("LR2_OldVsNew_Tel_", "")
    out = []
    metas = sorted(tel_root.rglob("Meta_*.json"))
    for i, mp in enumerate(metas, 1):
        meta = TS.read_meta(mp)
        why = TS.unfinished_reason(mp.parent, meta)
        if why:
            _say(f"  {src}: left out {mp.parent}: {why}")
            continue
        if sum(1 for o in metas if o.parent == mp.parent) > 1:
            _say(f"  {src}: {mp.parent} holds more than one Meta file; each is scored as its own match")
        out.append(make_match(src, "bench", i, mp, None, meta.get("conditionTag", "")))
    return out


def discover_all_benches() -> list[Match]:
    out = []
    for d in sorted((ROOT / "Logs").glob("LR2_OldVsNew_Tel_*")):
        out.extend(discover_bench(d))
    return out


# ---------------------------------------------------------------------------------------------------- raw cache

def _cache_dir(m: Match) -> Path:
    return CACHE / m.source / f"m{m.idx:02d}_{m.tag}"


def _codes(series: pd.Series) -> tuple[np.ndarray, list[str]]:
    cat = series.fillna("").astype(str).astype("category")
    return cat.cat.codes.to_numpy(np.int16), list(cat.cat.categories)


_RAW = ("ticks", "events", "flicks", "recoil", "summary", "keys")
_TIMES = ("match_time", "real_time_s")     # kept at full precision: joins and press times use them


def aim_line_errors(ticks: pd.DataFrame, recoil: pd.DataFrame) -> int:
    """The aim error against the line the next round leaves along, for everybody. From schema 6 on the person's round follows
    the drawn sight, which moves against the view; the files measure err_* from the view, so his error would hold the sway of
    the gun and a bot's would not. Changes both tables.

    Schema 5 is NOT covered: his rounds already left along the sight then (a shot and its hit differ by a median of 0.44 deg
    with sights up, 0.000 for every bot; a floor, only rounds that hit can be compared), but the sight offset was not logged.
    So in schema 5 the player's aim error is from the view and cannot be converted; the bots have no offset, for them view
    and aim line are one. Every number fitted to the schema 5 reference (E_err*) holds that difference."""
    n = 0
    if {"sight_off_yaw_deg", "sight_off_pitch_deg", "err_yaw_deg", "target_id"} <= set(ticks.columns):
        oy = ticks["sight_off_yaw_deg"].fillna(0.0).to_numpy(np.float64)
        op = ticks["sight_off_pitch_deg"].fillna(0.0).to_numpy(np.float64)
        idx = np.flatnonzero((ticks["target_id"].to_numpy() != 0) & ((oy != 0) | (op != 0)))
        if len(idx):
            yaw, pitch = ticks["yaw"].to_numpy(np.float64)[idx], ticks["pitch"].to_numpy(np.float64)[idx]
            ey, ep = ticks["err_yaw_deg"].to_numpy(np.float64)[idx], ticks["err_pitch_deg"].to_numpy(np.float64)[idx]
            new = {"err_yaw_deg": TS._wrap180(ey + oy[idx]), "err_pitch_deg": ep - op[idx],
                   "err_total_deg": TS._angle_between(yaw + oy[idx], pitch + op[idx], yaw - ey, pitch + ep)}
            for c, v in new.items():
                x = ticks[c].to_numpy(np.float64).copy()
                x[idx] = v
                ticks[c] = x
            n = len(idx)
    for c in ("yaw", "pitch"):      # Recoil has the same error against the round's own line in columns of its own
        a, e = f"aim_err_{c}_deg", f"err_{c}_deg"
        if a in recoil.columns and e in recoil.columns:
            v = pd.to_numeric(recoil[a], errors="coerce")
            recoil[e] = np.where(v.notna(), v, pd.to_numeric(recoil[e], errors="coerce"))
    return n


def load_raw(m: Match, force: bool = False) -> dict:
    """Ticks/events/flicks/recoil/summary/keys for one match (schema 7 meaning), cached as parquet.
    keys is empty when the match has no Keys file (bots only, or schema 6 and older)."""
    cd = _cache_dir(m)
    files = {k: cd / f"{k}.parquet" for k in _RAW}
    if not force and all(f.exists() for f in files.values()) and (cd / "codes.json").exists():
        out = {k: pd.read_parquet(f) for k, f in files.items()}
        out["codes"] = json.loads((cd / "codes.json").read_text(encoding="utf-8"))
        return out
    data = TS.load_match(m.path, meta_file=m.meta_file, include_unfinished=True)   # discovery already chose
    keys = TS.load_keys(m.path, data["meta_file"])
    if keys is None:
        keys = pd.DataFrame(columns=TS.KEYS_HEADERS)
    cd.mkdir(parents=True, exist_ok=True)
    if data["schema"] >= 6:
        aim_line_errors(data["ticks"], data["recoil"])
    t = data["ticks"]
    drop = [c for c in ("session_id", "run_id", "match_index", "condition_tag", "display_name", "team", "llm_mode",
                        "is_human", "archetype", "difficulty") if c in t.columns]
    t = t.drop(columns=drop).copy()
    codes = {}
    for c in ("weapon", "optic", "bot_goal", "bot_order", "bot_planned_action", "crosshair_zone"):
        if c in t.columns:
            t[c + "_code"], codes[c] = _codes(t[c])
            t = t.drop(columns=[c])
    for c in t.columns:
        if c in _TIMES or c.endswith("_mask"):
            continue
        if t[c].dtype == np.float64:
            t[c] = t[c].astype(np.float32)
        elif t[c].dtype == np.int64:
            t[c] = t[c].astype(np.int32)
    t = t.sort_values(["participant_id", "match_time"], kind="stable").reset_index(drop=True)
    ev, fl, rc, su = data["events"], data["flicks"], data["recoil"], data["summary"]
    for df in (ev, fl, rc, su, keys):
        for c in ("session_id", "run_id", "condition_tag"):
            if c in df.columns:
                df[c] = df[c].astype(str)
    for df in (ev, fl, rc, keys):
        for c in df.columns:
            if pd.api.types.is_string_dtype(df[c].dtype) or df[c].dtype == object:
                df[c] = df[c].fillna("").astype(str)
    out = {"ticks": t, "events": ev, "flicks": fl, "recoil": rc, "summary": su, "keys": keys}
    for k in _RAW:
        out[k].to_parquet(files[k], index=False)
    ticks_file = TS.file_of(data["meta_file"], data["meta"], "Ticks")
    st = ticks_file.stat()
    (cd / "info.json").write_text(json.dumps({"folder": str(m.path), "ticks": ticks_file.name, "size": st.st_size,
                                              "mtime_ns": st.st_mtime_ns, "schema": data["schema"],
                                              "loader": TS.LOADER_VERSION, "gate": data["gate"],
                                              "notes": data["notes"]}, indent=1), encoding="utf-8")
    (cd / "codes.json").write_text(json.dumps(codes), encoding="utf-8")   # last: it marks the cache as complete
    out["codes"] = codes
    return out


def local_human(raw: dict) -> int | None:
    """The participant played on the recording PC (mouse data is written for that one only)."""
    t = raw["ticks"]
    if "look_deg_per_count" in t.columns:
        ids = t.loc[t["look_deg_per_count"].notna(), "participant_id"].unique()
        if len(ids) == 1:
            return int(ids[0])
    su = raw["summary"]
    ids = su.loc[su["is_human"].astype(int) == 1, "participant_id"]
    return int(ids.iloc[0]) if len(ids) == 1 else None


def actor_keys(raw: dict, aid: int) -> pd.DataFrame | None:
    """The Keys rows of this actor: only the local human has any."""
    k = raw.get("keys")
    if k is None or not len(k) or local_human(raw) != aid:
        return None
    return k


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

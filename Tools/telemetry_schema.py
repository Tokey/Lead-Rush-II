"""Lead Rush II telemetry: the one place with the CSV headers of every schema and the repairs that give every match the
schema 7 meaning of its columns (the contract is SCHEMA_V7.md of the recorder).

Schema 6 (Alpha 1.6, 12-21) changed what some schema 5 columns mean without renaming them, so a tool must not use a
match before it went through load_match() (or load_rows(), the same thing as text rows).

Meaning after loading, whatever the schema:
  err_*            chest against the view (not the sight line)
  recoil_dx/dy     recoil pattern + view kick + flinch
  Recoil rows      recoil_kick_pitch, raw_pulldown_pitch, net_pitch_drift, yaw_weave are sums since the previous shot
                   of the burst; bursts break at 0.36 s; hit_target is that shot's own hit
  dead soldiers    no input and no perception in their rows
  Summary          hits and headshots count gun hits only
Not repairable: schema 6 chose who is visible with the live camera field of view (gate "live_fov"), so those matches
are marked and must stay out of human reference sets. Its flick detector also ran on the look input instead of the
view speed; the two agree closely and Flicks is left as written.

Network matches (since 12-22) are written by every PC into Data/Logs/Multiplayer/<session>/match_<NN>_<who>. Such a
folder is one PC's half: most cells of the soldiers played elsewhere are empty, and a client's rows are what it showed.
Its metadata is called NetMeta_*.json, so whoever looks for Meta_*.json never meets one, and find_meta, load_match and
unfinished_reason name it instead of handing it out. Tools/join_network_match.py lays two halves side by side.
"""

from __future__ import annotations

import hashlib
import json
from pathlib import Path
from typing import Dict, List, Optional

import numpy as np
import pandas as pd

LOADER_VERSION = "l1"   # bump when a repair changes: caches made by the old repair are then not used again
CURRENT_SCHEMA = 7
SUPPORTED = (2, 3, 4, 5, 6, 7)
BURST_GAP_S = 0.36
LOS_RANGE_M = 85.0
KINDS = ("ticks", "events", "flicks", "recoil", "summary")
MULTIPLAYER = "Multiplayer"                      # logCategory of a network match, and the name of its log folder


class UnfinishedMatch(Exception):
    """A match that was quit early: analysis skips it unless asked."""


class NetworkMatch(UnfinishedMatch):
    """One PC's log of a network match: analysis skips it as well unless asked."""


# ---------------------------------------------------------------------------------------------------- headers

TICK_BASE = (
    "session_id,run_id,match_index,condition_tag,match_time,participant_id,display_name,is_human,"
    "archetype,difficulty,team,alive,pos_x,pos_y,pos_z,vel_x,vel_y,vel_z,speed,yaw,pitch,"
    "raw_look_dx,raw_look_dy,recoil_dx,recoil_dy,ang_vel_yaw,ang_vel_pitch,move_x,move_y,"
    "is_sprinting,is_crouching,is_proning,is_aiming,aim_blend,lean,is_firing,is_reloading,weapon,"
    "ammo_mag,hp,armor,has_visible_enemy,nearest_enemy_dist,err_yaw_deg,err_pitch_deg,err_total_deg,"
    "enemy_vel_lat,near_cover_dist,bot_goal,bot_order,is_flicking,has_los_360,visible_enemy_count,"
    "target_id,target_in_fov,is_grounded,is_sliding,raw_wasd_x,raw_wasd_y,incoming_hit_rel_yaw,"
    "incoming_hit_age_s"
).split(",")
TICK_V4_APPEND = "optic,virtual_keymask,bot_planned_action,llm_mode,llm_last_rtt_s,kills,deaths".split(",")
TICK_V5_APPEND = "crosshair_ray_dist,wall_clear_left,wall_clear_right".split(",")
TICK_V6_APPEND = (
    "recoil_pat_dx,recoil_pat_dy,view_kick_dx,view_kick_dy,flinch_dx,flinch_dy,body_view_pitch,body_view_yaw,"
    "sight_off_yaw_deg,sight_off_pitch_deg,ads_eased,is_point_aiming,spread_deg,fov_deg,mag_cap,is_suppressed,"
    "fire_mode,reload_kind,grenades_left,ui_overlay_mask"
).split(",")
TICK_V7_APPEND = (
    "frame,real_time_s,frame_dt_ms,eye_x,eye_y,eye_z,input_mask,gun_mask,move_state,ammo_reserve,reload_progress,"
    "mouse_dx_counts,mouse_dy_counts,look_deg_per_count,chest_los_mask,head_los_mask,on_screen_mask,aim_target_id,"
    "aim_err_yaw_deg,aim_err_pitch_deg,aim_head_err_deg,aim_target_dist,crosshair_target_id,crosshair_zone,"
    "scope_fov_deg,bot_threat_id,bot_detection,bot_known_enemies,bot_tier_cont"
).split(",")
EVENT_BASE = (
    "session_id,run_id,match_index,condition_tag,match_time,event_type,actor_id,target_id,"
    "pos_x,pos_y,pos_z,yaw,pitch,dist_m,err_deg,damage,zone,weapon,extra"
).split(",")
EVENT_V7_APPEND = ["frame", "real_time_s"]
FLICK_BASE = (
    "session_id,run_id,match_index,condition_tag,actor_id,is_human,archetype,difficulty,start_t,end_t,"
    "duration_s,start_ang_deg,peak_ang_vel,time_to_peak_frac,path_len_deg,straightness_ratio,"
    "overshoot_deg,final_err_deg,reaction_latency_s,is_combat"
).split(",")
FLICK_V7_APPEND = ["detector"]
RECOIL_BASE = (
    "session_id,run_id,match_index,condition_tag,actor_id,is_human,archetype,difficulty,burst_id,"
    "shot_idx,weapon,is_ads,dt_since_burst_start,recoil_kick_pitch,raw_pulldown_pitch,"
    "net_pitch_drift,yaw_weave,err_yaw_deg,err_pitch_deg,hit_target"
).split(",")
RECOIL_V6_APPEND = (
    "match_time,dist_m,dt_since_prev_shot,is_suppressed,fire_mode,optic,recoil_pat_pitch,view_kick_pitch,"
    "flinch_pitch,sight_off_pitch_deg"
).split(",")
RECOIL_V7_APPEND = (
    "post_window_s,post_closed_by,post_kick_pitch,post_kick_yaw,post_pulldown_pitch,post_look_yaw,post_yaw_weave,"
    "target_id,target_visible,hit_target_id,hit_zone,hit_damage,hit_kill,hit_through_cover,spread_deg,"
    "sight_off_yaw_deg,aim_err_yaw_deg,aim_err_pitch_deg,aim_yaw,aim_pitch,round_yaw,round_pitch,pellets,spray_idx,"
    "pattern_pitch_deg,pattern_yaw_deg,punch,feel_strength,feel_lean,feel_settle,is_point_aiming,ammo_after"
).split(",")
TARGET_HEADERS = (
    "session_id,run_id,match_index,condition_tag,match_time,target_id,target_type,alive,"
    "pos_x,pos_y,pos_z,vel_x,vel_y,vel_z,speed,hp,max_hp,radius_m,age_s"
).split(",")
SUMMARY_BASE = (
    "session_id,run_id,match_index,condition_tag,participant_id,display_name,is_human,archetype,"
    "difficulty,team,kills,deaths,assists,score,kd,shots,hits,acc_pct,headshots,hs_pct,avg_flick_s,"
    "avg_react_s,strafe_flips,crouch_duty,ads_duty,sprint_duty"
).split(",")
SUMMARY_V4_APPEND = "damage_dealt,damage_taken,reloads,llm_orders_received,log_category".split(",")
INPUT_HEADERS = (
    "session_id,run_id,match_index,condition_tag,match_time,real_time_s,frame,frame_dt_ms,time_scale,alive,"
    "mouse_dx_counts,mouse_dy_counts,scroll,stick_yaw_deg,stick_pitch_deg,look_yaw_deg,look_pitch_deg,"
    "look_deg_per_count,input_mask,gun_mask,ui_overlay_mask,yaw,pitch,cam_yaw,cam_pitch,cam_roll,fov_deg,shown_fps,"
    "render_latency_ms"
).split(",")
KEYS_HEADERS = "session_id,run_id,match_index,condition_tag,real_time_s,match_time,frame,action,control,down".split(",")
MOUSE_HEADERS = "real_time_s,frame,dx_counts,dy_counts,buttons".split(",")
NET_SHOT_HEADERS = (
    "session_id,run_id,match_index,condition_tag,match_time,server_time_s,frame,shooter_id,shooter,kind,shot_seq,lag_ms,"
    "incoming_delay_ms,view_time_s,asked_ms,rewind_ms,rule,view_extrapolated,bodies_posed,victim_id,zone,damage,killed,"
    "claimed_victim,agrees,answer_ms,settings_hash,count"
).split(",")
NET_FRAME_HEADERS = (
    "session_id,run_id,match_index,condition_tag,match_time,real_time_s,frame,player_id,server_time_s,view_time_s,"
    "view_extrapolated,command_seq,rtt_ms,interp_delay_ms,jitter_ms,server_delay_ms,delay_in_ms,delay_out_ms,queued_ms,"
    "starved,interacting,error_cm,corrections,snaps,loss_pct"
).split(",")
# all that a row of Ticks holds for a soldier that is played on another PC; every other cell of it is empty
REMOTE_TICK_COLUMNS = (
    "session_id,run_id,match_index,condition_tag,match_time,participant_id,display_name,is_human,archetype,difficulty,team,"
    "alive,pos_x,pos_y,pos_z,vel_x,vel_y,vel_z,speed,yaw,pitch,move_x,move_y,is_sprinting,is_crouching,is_proning,is_aiming,"
    "is_reloading,weapon,hp,armor,is_grounded,is_sliding,raw_wasd_x,raw_wasd_y,kills,deaths,frame,real_time_s,frame_dt_ms,"
    "move_state"
).split(",")


def headers(kind: str, version: int) -> Optional[List[str]]:
    """Exact header of a file of one match, or None when that schema has no such file. kind = the file name prefix."""
    if kind == "Ticks":
        if version == 2:
            return TICK_BASE[:51]
        out = list(TICK_BASE)
        for first, more in ((4, TICK_V4_APPEND), (5, TICK_V5_APPEND), (6, TICK_V6_APPEND), (7, TICK_V7_APPEND)):
            if version >= first:
                out += more
        return out
    if kind == "Events":
        return EVENT_BASE + (EVENT_V7_APPEND if version >= 7 else [])
    if kind == "Flicks":
        return FLICK_BASE + (FLICK_V7_APPEND if version >= 7 else [])
    if kind == "Recoil":
        return RECOIL_BASE + (RECOIL_V6_APPEND if version >= 6 else []) + (RECOIL_V7_APPEND if version >= 7 else [])
    if kind == "Summary":
        return SUMMARY_BASE + (SUMMARY_V4_APPEND if version >= 4 else [])
    if kind == "Targets":
        return list(TARGET_HEADERS)
    if version >= 7:
        return {"Input": INPUT_HEADERS, "Keys": KEYS_HEADERS, "Mouse": MOUSE_HEADERS, "NetShots": NET_SHOT_HEADERS,
                "NetFrames": NET_FRAME_HEADERS}.get(kind)
    return None


# ---------------------------------------------------------------------------------------------------- match folders

def read_meta(path) -> dict:
    meta = json.loads(Path(path).read_text(encoding="utf-8-sig"))
    if not isinstance(meta, dict):
        raise ValueError(f"{path}: metadata must be a JSON object")
    return meta


def find_meta(match_dir, include_network: bool = False) -> Path:
    """The Meta file of a match folder; a re-run into the same folder leaves several, the newest is the one to read.
    One PC's log of a network match has NetMeta_*.json in its place, which is handed out only when asked for."""
    def newest(pattern):
        return sorted(Path(match_dir).glob(pattern), key=lambda p: (p.stat().st_mtime_ns, p.name))[-1:]
    found = newest("Meta_*.json")
    if not found:
        found = newest("NetMeta_*.json")
        if found and not include_network:
            raise NetworkMatch(f"{match_dir}: one PC's log of a network match")
    if not found:
        raise FileNotFoundError(f"{match_dir}: no Meta_*.json")
    return found[0]


def schema_of(meta: dict) -> int:
    version = meta.get("schemaVersion")
    if type(version) is not int or version not in SUPPORTED:
        raise ValueError(f"unsupported schemaVersion {version!r}; expected one of {SUPPORTED}")
    return version


def gate_of(version: int) -> str:
    return "live_fov" if version == 6 else "settings_fov"


def network_reason(meta: dict) -> Optional[str]:
    rules = meta.get("rules")
    role = rules.get("netRole") if isinstance(rules, dict) else None
    if meta.get("logCategory") == MULTIPLAYER or isinstance(meta.get("net"), dict) or role not in (None, "Off"):
        return "one PC's log of a network match"
    return None


def unfinished_reason(match_dir, meta: dict) -> Optional[str]:
    """Why no analysis takes this match, or None: it was quit early, or it is a network match."""
    return network_reason(meta) or left_early(match_dir, meta)


def left_early(match_dir, meta: dict) -> Optional[str]:
    d = Path(match_dir).resolve()
    if d.name.endswith("_unfinished") or d.parent.name.endswith("_unfinished"):
        return "folder name ends in _unfinished"
    if meta.get("completed") is False:
        return f"Meta says completed=false (endReason {meta.get('endReason')!r})"
    return None


def tag_of(meta_file) -> str:
    """The end of every file name of the match: what follows Meta_ or NetMeta_."""
    return Path(meta_file).stem.split("Meta_", 1)[1]


def file_of(meta_file, meta: dict, kind: str) -> Path:
    """The file of this kind that belongs to this Meta (same tag), never just the first one in the folder."""
    meta_file = Path(meta_file)
    tag = tag_of(meta_file)
    if kind == "Ticks" and meta.get("ticksFile"):
        return meta_file.parent / str(meta["ticksFile"])
    if kind == "Pose":
        return meta_file.parent / str(meta.get("poseFile") or f"Pose_{tag}.lr2p")
    return meta_file.parent / f"{kind}_{tag}.csv"


def named_by_meta(meta: dict, path: Path, kind: str) -> bool:
    files = meta.get("files")
    return isinstance(files, dict) and any(k in (path.name, kind) for k in files)


_NA = ["", "NaN", "nan", "-NaN"]                 # only an empty field (or a C# NaN) is "not known"; "None" is a word
_TEXT_COLS = ("session_id", "run_id", "condition_tag", "display_name")   # a run id such as 3e55 is not a number


def read_table(path, usecols: Optional[List[str]] = None) -> pd.DataFrame:
    with open(path, "r", encoding="utf-8-sig") as stream:
        head = stream.readline().rstrip("\r\n").split(",")
    text = {c: str for c in _TEXT_COLS if c in head and (usecols is None or c in usecols)}
    kw = dict(encoding="utf-8-sig", keep_default_na=False, na_values=_NA, usecols=usecols, dtype=text)
    try:
        return pd.read_csv(path, engine="pyarrow", **kw)
    except Exception:
        return pd.read_csv(path, low_memory=False, **kw)


def cache_tag(match_dir, meta_file=None) -> str:
    """Changes whenever the data or the way it is read changes, so old and new data never share a cache folder."""
    meta_file = Path(meta_file) if meta_file else find_meta(match_dir)
    meta = read_meta(meta_file)
    ticks = file_of(meta_file, meta, "Ticks")
    st = ticks.stat()
    key = "|".join([str(meta_file.parent.resolve()), ticks.name, str(st.st_size), str(st.st_mtime_ns),
                    str(schema_of(meta)), LOADER_VERSION])
    return hashlib.sha1(key.encode("utf-8")).hexdigest()[:12]


# ---------------------------------------------------------------------------------------------------- loading

def load_match(match_dir, meta_file=None, include_unfinished: bool = False, kinds=KINDS, include_network: bool = False) -> dict:
    """One match with the schema 7 meaning. Returns the tables named in kinds (and any a repair needed) plus
    meta, meta_file, schema, gate and notes (what was repaired or could not be)."""
    meta_file = Path(meta_file) if meta_file else find_meta(match_dir, include_network)
    meta = read_meta(meta_file)
    version = schema_of(meta)
    why = network_reason(meta)
    if why and not include_network:
        raise NetworkMatch(f"{meta_file.parent}: {why}")
    why = left_early(meta_file.parent, meta)
    if why and not include_unfinished:
        raise UnfinishedMatch(f"{meta_file.parent}: {why}")
    need = set(kinds)
    if version < 7 and need & {"events", "recoil", "summary"}:
        need |= {"ticks", "events"}                            # the repairs of those read the ticks and the events
    tables: Dict[str, pd.DataFrame] = {}
    for key in KINDS:
        if key not in need:
            continue
        path = file_of(meta_file, meta, key.capitalize())
        if not path.is_file():
            raise FileNotFoundError(f"{path}: missing {key.capitalize()} file of the match")
        tables[key] = read_table(path)
    notes: List[str] = []
    if version <= 6 and "ticks" in tables:
        _repair(tables, version, notes)
    gate = gate_of(version)
    if gate == "live_fov":
        notes.append("schema 6: visibility used the live camera field of view; not for a human reference set")
    for df in tables.values():
        df.attrs.update(schema=version, gate=gate)
    return {**tables, "meta": meta, "meta_file": meta_file, "schema": version, "gate": gate, "notes": notes}


def load_optional(match_dir, kind: str, meta_file=None) -> Optional[pd.DataFrame]:
    """Input, Keys or Mouse of a match with a local human, NetShots or NetFrames of a network match (give its meta_file).
    None when the match has none; an error when Meta names the file and it is not there."""
    meta_file = Path(meta_file) if meta_file else find_meta(match_dir)
    meta = read_meta(meta_file)
    path = file_of(meta_file, meta, kind)
    if path.is_file():
        return read_table(path)
    if named_by_meta(meta, path, kind):
        raise FileNotFoundError(f"{path}: Meta names it but it is missing")
    return None


def load_input(match_dir, meta_file=None) -> Optional[pd.DataFrame]:
    return load_optional(match_dir, "Input", meta_file)


def load_keys(match_dir, meta_file=None) -> Optional[pd.DataFrame]:
    return load_optional(match_dir, "Keys", meta_file)


def load_mouse(match_dir, meta_file=None) -> Optional[pd.DataFrame]:
    return load_optional(match_dir, "Mouse", meta_file)


def to_rows(df: pd.DataFrame) -> List[dict]:
    """A table as csv.DictReader would give it: text values, "" where not known, whole numbers without ".0"."""
    names, columns = list(df.columns), []
    for name in names:
        s = df[name]
        if pd.api.types.is_float_dtype(s.dtype):
            a = s.to_numpy(np.float64)
            out = np.full(len(a), "", dtype=object)
            ok = np.isfinite(a)
            whole = ok & (np.abs(a) < 1e15)
            whole[whole] = a[whole] == np.rint(a[whole])
            out[whole] = a[whole].astype(np.int64).astype(str)
            rest = ok & ~whole
            out[rest] = [repr(float(x)) for x in a[rest]]
        elif pd.api.types.is_integer_dtype(s.dtype) or pd.api.types.is_bool_dtype(s.dtype):
            out = s.to_numpy(np.int64).astype(str).astype(object)
        else:
            out = s.astype(object).where(s.notna(), "").astype(str).to_numpy(object)
        columns.append(out.tolist())
    return [dict(zip(names, row)) for row in zip(*columns)]


def load_rows(match_dir, meta_file=None, include_unfinished: bool = False) -> dict:
    """load_match for the tools that read rows of text."""
    m = load_match(match_dir, meta_file=meta_file, include_unfinished=include_unfinished)
    return {k: (to_rows(v) if isinstance(v, pd.DataFrame) else v) for k, v in m.items()}


# ---------------------------------------------------------------------------------------------------- repairs

def _text(s: pd.Series) -> pd.Series:
    return s.astype(object).where(s.notna(), "").astype(str)


def time_key(values) -> np.ndarray:
    """match_time of schema 6 and older has 3 decimals: whole milliseconds join rows of the same frame."""
    a = np.asarray(pd.to_numeric(pd.Series(values), errors="coerce"), dtype=np.float64)
    return np.where(np.isfinite(a), np.rint(np.nan_to_num(a) * 1000.0), -1).astype(np.int64)


def gun_hit_mask(events: pd.DataFrame) -> np.ndarray:
    """HIT rows a bullet made. Schema 7 names the damage type; older rows are a gun hit unless tagged blast or knife."""
    extra, weapon = _text(events["extra"]), _text(events["weapon"])
    typed = extra.str.contains("type=", regex=False).to_numpy(bool)
    bullet = extra.str.contains(r"(?:^|;)type=Bullet(?:;|$)").to_numpy(bool)
    plain = (~extra.str.contains("blast", regex=False) & ~weapon.str.lower().str.contains("knife", regex=False)).to_numpy(bool)
    return (events["event_type"] == "HIT").to_numpy(bool) & np.where(typed, bullet, plain)


def gun_hit_row(row: dict) -> bool:
    """gun_hit_mask for one row of text."""
    if row.get("event_type") != "HIT":
        return False
    words = str(row.get("extra", "")).split(";")
    if any(w.startswith("type=") for w in words):
        return "type=Bullet" in words
    return "blast" not in str(row.get("extra", "")) and "knife" not in str(row.get("weapon", "")).lower()


def _wrap180(x):
    return (np.asarray(x, dtype=np.float64) + 180.0) % 360.0 - 180.0


def _angle_between(yaw1, pitch1, yaw2, pitch2) -> np.ndarray:
    """Degrees between two view directions (pitch grows downward, as in the game)."""
    y1, p1, y2, p2 = (np.radians(np.asarray(v, dtype=np.float64)) for v in (yaw1, pitch1, yaw2, pitch2))
    dot = np.cos(p1) * np.cos(p2) * np.cos(y1 - y2) + np.sin(p1) * np.sin(p2)
    return np.degrees(np.arccos(np.clip(dot, -1.0, 1.0)))


# Input and perception columns that carry nothing once the soldier is dead
_STALE_INPUT = ("raw_look_dx", "raw_look_dy", "recoil_dx", "recoil_dy", "recoil_pat_dx", "recoil_pat_dy", "view_kick_dx",
                "view_kick_dy", "flinch_dx", "flinch_dy", "is_firing", "move_x", "move_y", "raw_wasd_x", "raw_wasd_y", "lean")
_DEAD_PERCEPTION = {"has_visible_enemy": 0, "has_los_360": 0, "visible_enemy_count": 0, "target_id": 0,
                    "target_in_fov": 0, "is_flicking": 0, "err_yaw_deg": 0, "err_pitch_deg": 0, "err_total_deg": 0,
                    "enemy_vel_lat": 0, "nearest_enemy_dist": -1, "near_cover_dist": -1}


def _repair(tables: dict, version: int, notes: List[str]) -> None:
    ticks = tables["ticks"]
    off_at: Dict[tuple, float] = {}
    err_at: Dict[tuple, float] = {}
    if version == 6:
        # recoil_dx/dy lost the flinch share; add it back before anything sums these columns
        for total, part in (("recoil_dx", "flinch_dx"), ("recoil_dy", "flinch_dy")):
            ticks[total] = ticks[total] + ticks[part].fillna(0.0)
        off_at, err_at = _v6_view_errors(ticks, notes)
        _v6_los_range(ticks, notes)

    dead = (ticks["alive"] == 0).to_numpy()
    if dead.any():
        for col in _STALE_INPUT:
            if col in ticks:
                ticks.loc[dead, col] = 0
        for col, value in _DEAD_PERCEPTION.items():
            if col in ticks:
                ticks.loc[dead, col] = value
        notes.append(f"cleared input and perception on {int(dead.sum())} rows of dead soldiers")

    flicks = tables.get("flicks")
    if version == 6 and flicks is not None and len(flicks):
        # its detector ran on the raw look speed, which stayed frozen after a death and opened flicks on a corpse
        keep = _alive_at(ticks, flicks["actor_id"].to_numpy(), flicks["start_t"].to_numpy(np.float64))
        if not keep.all():
            notes.append(f"dropped {int((~keep).sum())} flicks that started while their soldier was dead")
            tables["flicks"] = flicks[keep].reset_index(drop=True)

    events = tables.get("events")
    if events is None:
        return
    hit_rows = gun_hit_mask(events)
    hits = set(zip(events.loc[hit_rows, "actor_id"].astype(int), time_key(events.loc[hit_rows, "match_time"])))

    if "recoil" in tables:
        if version <= 5:
            _v5_recoil(tables["recoil"], events, hits, notes)
        else:
            _v6_recoil(tables["recoil"], ticks, events, hits, off_at, notes)
    if "summary" in tables:
        _bullet_summary(tables["summary"], events[hit_rows])
    if version == 6:
        _v6_event_errors(events, tables.get("recoil"), err_at)
    else:
        # last, because it removes event rows: a dead soldier was still logged as finding targets
        keep = _alive_target_events(ticks, events)
        if not keep.all():
            notes.append(f"dropped {int((~keep).sum())} TARGET_ACQUIRED events of dead soldiers")
            tables["events"] = events[keep].reset_index(drop=True)


def _alive_at(ticks: pd.DataFrame, actor: np.ndarray, when: np.ndarray) -> np.ndarray:
    """Was each actor alive at each time? Unknown actors count as alive."""
    lives = {}
    for aid, a in ticks.groupby("participant_id", sort=False):
        t = a["match_time"].to_numpy(np.float64)
        order = np.argsort(t, kind="stable")
        lives[int(aid)] = (t[order], a["alive"].to_numpy()[order])
    out = np.ones(len(when), bool)
    for i in range(len(when)):
        t, alive = lives.get(int(actor[i]), (None, None))
        if t is None:
            continue
        k = int(np.searchsorted(t, when[i] + 5e-4, side="right")) - 1    # the sample of that frame, or the last before it
        out[i] = not (k >= 0 and alive[k] == 0)
    return out


def _alive_target_events(ticks: pd.DataFrame, events: pd.DataFrame) -> np.ndarray:
    keep = np.ones(len(events), bool)
    acq = np.flatnonzero((events["event_type"] == "TARGET_ACQUIRED").to_numpy())
    if acq.size:
        keep[acq] = _alive_at(ticks, events["actor_id"].to_numpy()[acq], events["match_time"].to_numpy(np.float64)[acq])
    return keep


def _v6_view_errors(ticks: pd.DataFrame, notes: List[str]):
    """Schema 6 measured the aim error against the sight line. The recorder wrote errYaw = aim - target, errPitch =
    target - aim and sight_off = aim - view, so against the view: yaw minus the offset, pitch plus it."""
    off_yaw = ticks["sight_off_yaw_deg"].fillna(0.0).to_numpy(np.float64)
    off_pitch = ticks["sight_off_pitch_deg"].fillna(0.0).to_numpy(np.float64)
    aid = ticks["participant_id"].to_numpy(np.int64)
    key = time_key(ticks["match_time"])
    off_at = {(int(aid[i]), int(key[i])): float(off_yaw[i]) for i in np.flatnonzero(off_yaw != 0)}
    moved = ((ticks["alive"] == 1) & (ticks["target_id"] != 0)).to_numpy() & ((off_yaw != 0) | (off_pitch != 0))
    err_at: Dict[tuple, float] = {}
    if moved.any():
        idx = np.flatnonzero(moved)
        err_yaw = _wrap180(ticks["err_yaw_deg"].to_numpy(np.float64)[idx] - off_yaw[idx])
        err_pitch = ticks["err_pitch_deg"].to_numpy(np.float64)[idx] + off_pitch[idx]
        yaw, pitch = ticks["yaw"].to_numpy(np.float64)[idx], ticks["pitch"].to_numpy(np.float64)[idx]
        total = _angle_between(yaw, pitch, yaw - err_yaw, pitch + err_pitch)
        labels = ticks.index[idx]
        for column in ("err_yaw_deg", "err_pitch_deg", "err_total_deg"):
            ticks[column] = ticks[column].astype(np.float64)    # a column of whole numbers reads as integers
        ticks.loc[labels, "err_yaw_deg"] = err_yaw
        ticks.loc[labels, "err_pitch_deg"] = err_pitch
        ticks.loc[labels, "err_total_deg"] = total
        err_at = {(int(aid[i]), int(key[i])): float(v) for i, v in zip(idx, total)}
        notes.append(f"moved the aim error of {len(idx)} rows from the sight line to the view")
    return off_at, err_at


def _v6_los_range(ticks: pd.DataFrame, notes: List[str]) -> None:
    """Schema 6 looked 260 m far. Only what follows from the one logged distance can be taken back to 85 m."""
    far = (ticks["nearest_enemy_dist"] >= LOS_RANGE_M).to_numpy()
    if not far.any():
        return
    in_view = far & (ticks["target_in_fov"] == 1).to_numpy()        # the nearest one in view is far: none is within 85 m
    behind = far & (ticks["target_in_fov"] == 0).to_numpy() & (ticks["has_los_360"] == 1).to_numpy()
    ticks.loc[in_view, ["has_visible_enemy", "target_in_fov", "visible_enemy_count"]] = 0
    ticks.loc[behind, "has_los_360"] = 0
    if in_view.any() or behind.any():
        notes.append(f"limited visibility to {LOS_RANGE_M:.0f} m on {int(in_view.sum() + behind.sum())} rows")


def _bullet_summary(summary: pd.DataFrame, gun_hits: pd.DataFrame) -> None:
    hits = gun_hits["actor_id"].astype(int).value_counts()
    heads = gun_hits.loc[gun_hits["zone"].astype(str) == "Head", "actor_id"].astype(int).value_counts()
    pid = summary["participant_id"].astype(int)
    n = pid.map(hits).fillna(0).astype(int)
    h = pid.map(heads).fillna(0).astype(int)
    summary["hits"], summary["headshots"] = n, h
    if "acc_pct" in summary:
        summary["acc_pct"] = (100.0 * n / summary["shots"].where(summary["shots"] > 0)).round(2).fillna(0.0)
    if "hs_pct" in summary:
        summary["hs_pct"] = (100.0 * h / n.where(n > 0)).round(2).fillna(0.0)


def _set_hit_target(recoil: pd.DataFrame, hit: np.ndarray) -> None:
    recoil["hit_target"] = hit.astype(np.int64) if np.isfinite(hit).all() else hit


def _v5_recoil(recoil: pd.DataFrame, events: pd.DataFrame, hits: set, notes: List[str]) -> None:
    """Old Recoil rows have no time: the k-th row of a soldier is the k-th SHOT of that soldier. hit_target was written
    on the shot before (the hit arrives before the shot is announced), so it is taken from the events."""
    shots = events[events["event_type"] == "SHOT"]
    n = len(recoil)
    when, dist, prev, hit = (np.full(n, np.nan) for _ in range(4))
    for aid, rows in recoil.groupby("actor_id", sort=False).indices.items():
        s = shots[shots["actor_id"] == aid]
        k = min(len(rows), len(s))
        if len(rows) != len(s):
            notes.append(f"actor {aid}: {len(rows)} Recoil rows for {len(s)} SHOT events; the unmatched rows have no hit_target")
        st = s["match_time"].to_numpy(np.float64)[:k]
        at = rows[:k]
        when[at] = st
        dist[at] = s["dist_m"].to_numpy(np.float64)[:k]
        prev[at] = np.r_[-1.0, np.diff(st)] if k else []
        hit[at] = [(int(aid), int(key)) in hits for key in time_key(st)]
    recoil["match_time"], recoil["dist_m"], recoil["dt_since_prev_shot"] = when, dist, prev
    _set_hit_target(recoil, hit)


def _v6_recoil(recoil: pd.DataFrame, ticks: pd.DataFrame, events: pd.DataFrame, hits: set, off_at: dict,
               notes: List[str]) -> None:
    """Schema 6 rows hold the window after the shot; rebuild the sums since the previous shot from the ticks."""
    if not len(recoil):
        return
    # keep what schema 6 measured, under the schema 7 names for the window after the shot
    recoil["post_kick_pitch"] = recoil["recoil_kick_pitch"]
    recoil["post_pulldown_pitch"] = recoil["raw_pulldown_pitch"]
    recoil["post_yaw_weave"] = recoil["yaw_weave"]
    aid = recoil["actor_id"].to_numpy(np.int64)
    when = recoil["match_time"].to_numpy(np.float64)
    key = time_key(when)

    err_yaw = recoil["err_yaw_deg"].to_numpy(np.float64).copy()
    err_pitch = recoil["err_pitch_deg"].to_numpy(np.float64).copy()
    off_pitch = recoil["sight_off_pitch_deg"].fillna(0.0).to_numpy(np.float64)
    had = (np.nan_to_num(err_yaw) != 0) | (np.nan_to_num(err_pitch) != 0)     # 0, 0 means there was no live target
    off_yaw = np.array([off_at.get((int(a), int(k)), 0.0) for a, k in zip(aid, key)])
    turned, tipped = had & (off_yaw != 0), had & (off_pitch != 0)              # untouched values stay exact
    recoil["err_yaw_deg"] = np.where(turned, _wrap180(err_yaw - off_yaw), err_yaw)
    recoil["err_pitch_deg"] = np.where(tipped, err_pitch + off_pitch, err_pitch)
    _set_hit_target(recoil, np.array([(int(a), int(k)) in hits for a, k in zip(aid, key)], dtype=np.float64))

    n = len(recoil)
    burst, index = np.zeros(n, np.int64), np.zeros(n, np.int64)
    since, kick, pull, weave = (np.zeros(n) for _ in range(4))
    by_actor = {int(a): g for a, g in ticks.groupby("participant_id", sort=False)}
    for a, rows in recoil.groupby("actor_id", sort=False).indices.items():
        rows = rows[np.argsort(when[rows], kind="stable")]
        t = when[rows]
        new = np.r_[True, np.diff(t) > BURST_GAP_S]
        first = np.maximum.accumulate(np.where(new, np.arange(len(t)), 0))
        burst[rows] = np.cumsum(new)
        index[rows] = np.arange(len(t)) - first + 1
        since[rows] = t - t[first]
        g = by_actor.get(int(a))
        if g is None:
            notes.append(f"actor {a}: no ticks, recoil sums left at 0")
            continue
        order = np.argsort(g["match_time"].to_numpy(np.float64), kind="stable")
        tt = g["match_time"].to_numpy(np.float64)[order]
        # schema 5: a row covers the frames from the previous shot's own frame up to the frame before this shot
        edge = np.searchsorted(tt, t - 5e-4, side="left")
        prev_edge = np.r_[edge[0], edge[:-1]]
        for out, values in ((kick, g["recoil_dy"]), (pull, g["raw_look_dy"]), (weave, g["raw_look_dx"].abs())):
            total = np.r_[0.0, np.cumsum(np.nan_to_num(values.to_numpy(np.float64)[order]))]
            out[rows] = np.where(new, 0.0, total[edge] - total[prev_edge])
    recoil["burst_id"], recoil["shot_idx"], recoil["dt_since_burst_start"] = burst, index, since
    recoil["recoil_kick_pitch"], recoil["raw_pulldown_pitch"] = kick, pull
    recoil["net_pitch_drift"], recoil["yaw_weave"] = kick + pull, weave
    notes.append("rebuilt Recoil sums since the previous shot, burst numbers (0.36 s) and hit_target")


def _v6_event_errors(events: pd.DataFrame, recoil: Optional[pd.DataFrame], err_at: dict) -> None:
    """SHOT and TARGET_ACQUIRED carry the aim error too; put them on the view like the ticks and the Recoil rows."""
    actor = events["actor_id"].to_numpy(np.int64)
    key = time_key(events["match_time"])
    err = events["err_deg"].to_numpy(np.float64).copy()
    for i in np.flatnonzero((events["event_type"] == "TARGET_ACQUIRED").to_numpy()):
        err[i] = err_at.get((int(actor[i]), int(key[i])), err[i])
    if recoil is not None and len(recoil):
        by_shot = {(int(a), int(k)): float(np.hypot(y, p)) for a, k, y, p in zip(
            recoil["actor_id"], time_key(recoil["match_time"]), recoil["err_yaw_deg"], recoil["err_pitch_deg"])}
        for i in np.flatnonzero((events["event_type"] == "SHOT").to_numpy()):
            if err[i] != 0:
                err[i] = by_shot.get((int(actor[i]), int(key[i])), err[i])
    events["err_deg"] = err

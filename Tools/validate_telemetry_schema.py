#!/usr/bin/env python3
"""Validate Lead Rush II session telemetry CSV/JSON schemas."""

import argparse
import csv
import json
import sys
from pathlib import Path
from typing import Dict, List, Optional, Sequence, Tuple


LOG_CATEGORIES = ("Skirmish", "Experiments", "AIvsAI")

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
TICK_V4_APPEND = [
    "optic",
    "virtual_keymask",
    "bot_planned_action",
    "llm_mode",
    "llm_last_rtt_s",
    "kills",
    "deaths",
]
TICK_V5_APPEND = [
    "crosshair_ray_dist",
    "wall_clear_left",
    "wall_clear_right",
]
TICK_V6_APPEND = [
    "recoil_pat_dx",
    "recoil_pat_dy",
    "view_kick_dx",
    "view_kick_dy",
    "flinch_dx",
    "flinch_dy",
    "body_view_pitch",
    "body_view_yaw",
    "sight_off_yaw_deg",
    "sight_off_pitch_deg",
    "ads_eased",
    "is_point_aiming",
    "spread_deg",
    "fov_deg",
    "mag_cap",
    "is_suppressed",
    "fire_mode",
    "reload_kind",
    "grenades_left",
    "ui_overlay_mask",
]
EVENT_HEADERS = (
    "session_id,run_id,match_index,condition_tag,match_time,event_type,actor_id,target_id,"
    "pos_x,pos_y,pos_z,yaw,pitch,dist_m,err_deg,damage,zone,weapon,extra"
).split(",")
FLICK_HEADERS = (
    "session_id,run_id,match_index,condition_tag,actor_id,is_human,archetype,difficulty,start_t,end_t,"
    "duration_s,start_ang_deg,peak_ang_vel,time_to_peak_frac,path_len_deg,straightness_ratio,"
    "overshoot_deg,final_err_deg,reaction_latency_s,is_combat"
).split(",")
RECOIL_HEADERS = (
    "session_id,run_id,match_index,condition_tag,actor_id,is_human,archetype,difficulty,burst_id,"
    "shot_idx,weapon,is_ads,dt_since_burst_start,recoil_kick_pitch,raw_pulldown_pitch,"
    "net_pitch_drift,yaw_weave,err_yaw_deg,err_pitch_deg,hit_target"
).split(",")
RECOIL_V6_APPEND = [
    "match_time",
    "dist_m",
    "dt_since_prev_shot",
    "is_suppressed",
    "fire_mode",
    "optic",
    "recoil_pat_pitch",
    "view_kick_pitch",
    "flinch_pitch",
    "sight_off_pitch_deg",
]
TARGET_HEADERS = (
    "session_id,run_id,match_index,condition_tag,match_time,target_id,target_type,alive,"
    "pos_x,pos_y,pos_z,vel_x,vel_y,vel_z,speed,hp,max_hp,radius_m,age_s"
).split(",")
SUMMARY_BASE = (
    "session_id,run_id,match_index,condition_tag,participant_id,display_name,is_human,archetype,"
    "difficulty,team,kills,deaths,assists,score,kd,shots,hits,acc_pct,headshots,hs_pct,avg_flick_s,"
    "avg_react_s,strafe_flips,crouch_duty,ads_duty,sprint_duty"
).split(",")
SUMMARY_V4_APPEND = [
    "damage_dealt",
    "damage_taken",
    "reloads",
    "llm_orders_received",
    "log_category",
]
SESSION_LOG_HEADERS = (
    "session_id,run_id,match_index,condition_tag,label,map,mode,blind_mode,duration_s,alpha_score,"
    "bravo_score,human_kills,human_deaths,human_acc_pct,human_hs_pct,frame_count,avg_frame_ms,"
    "p95_frame_ms,p99_frame_ms,slow_frames_33ms,written_iso"
).split(",")
RATINGS_HEADERS = (
    "session_id,run_id,queue_idx,match_idx,label,condition,rating_0_100,note"
).split(",")


def report_csv(path: Path, expected_headers: Sequence[str], errors: List[str]) -> int:
    """Check a CSV header and every row width; return the number of data rows."""
    row_count = 0
    try:
        with path.open("r", encoding="utf-8-sig", newline="") as stream:
            reader = csv.reader(stream)
            try:
                header = next(reader)
            except StopIteration:
                errors.append("{}: empty CSV".format(path))
                return 0
            if header != list(expected_headers):
                errors.append(
                    "{}: header mismatch (expected {} columns, found {})".format(
                        path, len(expected_headers), len(header)
                    )
                )
            for row in reader:
                row_count += 1
                if len(row) != len(header):
                    errors.append(
                        "{}:{}: expected {} fields, found {}".format(
                            path, reader.line_num, len(header), len(row)
                        )
                    )
    except (OSError, UnicodeError, csv.Error) as exc:
        errors.append("{}: {}".format(path, exc))
    return row_count


def one_file(directory: Path, pattern: str, errors: List[str], required: bool = True) -> Optional[Path]:
    matches = sorted(directory.glob(pattern))
    if not matches:
        if required:
            errors.append("{}: missing {}".format(directory, pattern))
        return None
    if len(matches) != 1:
        errors.append("{}: expected one {}, found {}".format(directory, pattern, len(matches)))
        return None
    return matches[0]


def load_meta(path: Path, errors: List[str]) -> Optional[dict]:
    try:
        with path.open("r", encoding="utf-8-sig") as stream:
            meta = json.load(stream)
    except (OSError, UnicodeError, json.JSONDecodeError) as exc:
        errors.append("{}: invalid JSON ({})".format(path, exc))
        return None
    if not isinstance(meta, dict):
        errors.append("{}: metadata must be a JSON object".format(path))
        return None
    return meta


def validate_jsonl(path: Path, errors: List[str]) -> int:
    row_count = 0
    try:
        with path.open("r", encoding="utf-8-sig") as stream:
            for line_number, line in enumerate(stream, 1):
                if not line.strip():
                    continue
                row_count += 1
                try:
                    value = json.loads(line)
                except json.JSONDecodeError as exc:
                    errors.append("{}:{}: invalid JSON ({})".format(path, line_number, exc))
                    continue
                if not isinstance(value, dict):
                    errors.append("{}:{}: JSONL record must be an object".format(path, line_number))
    except (OSError, UnicodeError) as exc:
        errors.append("{}: {}".format(path, exc))
    return row_count


def validate_pose_header(path: Path, errors: List[str]) -> None:
    try:
        data = path.read_bytes()
        if len(data) < 10:
            errors.append("{}: truncated LR2P file".format(path))
            return
        magic = int.from_bytes(data[0:4], "little")
        if magic != 0x5032524C:
            errors.append("{}: bad LR2P magic 0x{:08X}".format(path, magic))
            return
        hlen = int.from_bytes(data[6:10], "little", signed=True)
        if hlen <= 0 or 10 + hlen > len(data):
            errors.append("{}: invalid LR2P header length {}".format(path, hlen))
            return
        header = json.loads(data[10:10 + hlen].decode("utf-8"))
        if not isinstance(header, dict):
            errors.append("{}: LR2P header must be a JSON object".format(path))
    except (OSError, UnicodeError, ValueError, json.JSONDecodeError) as exc:
        errors.append("{}: {}".format(path, exc))


def validate_match(match_dir: Path, errors: List[str], expected_category: Optional[str], check_poses: bool = False) -> Optional[int]:
    meta_path = one_file(match_dir, "Meta_*.json", errors)
    if meta_path is None:
        return None
    meta = load_meta(meta_path, errors)
    if meta is None:
        return None

    version = meta.get("schemaVersion")
    if type(version) is not int or version not in (2, 3, 4, 5, 6):
        errors.append("{}: unsupported schemaVersion {!r}; expected 2, 3, 4, 5, or 6".format(meta_path, version))
        return None

    if version == 2:
        tick_headers = TICK_BASE[:51]
    elif version == 3:
        tick_headers = TICK_BASE
    elif version == 4:
        tick_headers = TICK_BASE + TICK_V4_APPEND
    elif version == 5:
        tick_headers = TICK_BASE + TICK_V4_APPEND + TICK_V5_APPEND
    else:
        tick_headers = TICK_BASE + TICK_V4_APPEND + TICK_V5_APPEND + TICK_V6_APPEND
    recoil_headers = RECOIL_HEADERS + (RECOIL_V6_APPEND if version >= 6 else [])
    summary_headers = SUMMARY_BASE + (SUMMARY_V4_APPEND if version >= 4 else [])
    if version >= 4:
        category = meta.get("logCategory")
        if category not in LOG_CATEGORIES:
            errors.append("{}: schema {} logCategory must be one of {}".format(meta_path, version, LOG_CATEGORIES))
        elif expected_category is not None and category != expected_category:
            errors.append(
                "{}: logCategory {!r} does not match folder {!r}".format(
                    meta_path, category, expected_category
                )
            )
        if not isinstance(meta.get("debugHudSettings"), dict):
            errors.append("{}: schema {} debugHudSettings must be an object".format(meta_path, version))
    if version >= 6:
        for req_str in ("buildVersion", "unityVersion"):
            if not isinstance(meta.get(req_str), str) or not meta.get(req_str):
                errors.append("{}: schema {} {} must be a non-empty string".format(meta_path, version, req_str))
        for req_obj in ("graphics", "gunplayFlags"):
            if not isinstance(meta.get(req_obj), dict):
                errors.append("{}: schema {} {} must be an object".format(meta_path, version, req_obj))

    expected_tables: Dict[str, Sequence[str]] = {
        "Ticks": tick_headers,
        "Events": EVENT_HEADERS,
        "Flicks": FLICK_HEADERS,
        "Recoil": recoil_headers,
        "Summary": summary_headers,
    }
    row_counts: Dict[str, int] = {}
    for prefix, headers in expected_tables.items():
        table_path = one_file(match_dir, "{}_*.csv".format(prefix), errors)
        if table_path is not None:
            row_counts[prefix] = report_csv(table_path, headers, errors)
    targets_path = one_file(match_dir, "Targets_*.csv", errors, required=False)
    if targets_path is not None:
        row_counts["Targets"] = report_csv(targets_path, TARGET_HEADERS, errors)
    for calls_path in sorted(match_dir.glob("LlmCalls_*.jsonl")):
        validate_jsonl(calls_path, errors)
    if check_poses:
        for pose_path in sorted(match_dir.glob("Pose_*.lr2p")):
            validate_pose_header(pose_path, errors)

    counts = meta.get("counts")
    if not isinstance(counts, dict):
        errors.append("{}: counts must be an object".format(meta_path))
    else:
        count_keys = {
            "Ticks": "ticks",
            "Events": "events",
            "Flicks": "flicks",
            "Recoil": "recoilShots",
        }
        if "Targets" in row_counts:
            count_keys["Targets"] = "targetTicks"
        for prefix, key in count_keys.items():
            if prefix in row_counts and counts.get(key) != row_counts[prefix]:
                errors.append(
                    "{}: counts.{} is {}, CSV has {} rows".format(
                        meta_path, key, counts.get(key), row_counts[prefix]
                    )
                )
    return version


def validate_session_files(session_dir: Path, errors: List[str]) -> None:
    info_path = one_file(session_dir, "SessionInfo_*.csv", errors)
    if info_path is not None:
        rows = report_csv(info_path, ("key", "value"), errors)
        if rows == 0:
            errors.append("{}: SessionInfo has no key/value rows".format(info_path))

    log_path = one_file(session_dir, "SessionLog_*.csv", errors)
    if log_path is not None:
        report_csv(log_path, SESSION_LOG_HEADERS, errors)

    for ratings_path in sorted(session_dir.glob("Ratings_*.csv")):
        report_csv(ratings_path, RATINGS_HEADERS, errors)
    for calls_path in sorted(session_dir.glob("LlmCalls_*.jsonl")):
        validate_jsonl(calls_path, errors)


def validate_session_state(path: Path, errors: List[str]) -> None:
    if not path.exists():
        return
    row_count = report_csv(path, ("nextSessionId", "lastUpdatedIso"), errors)
    if row_count != 1:
        errors.append("{}: expected exactly one state row, found {}".format(path, row_count))


def validate_path(path: Path, errors: List[str], check_poses: bool = False) -> Tuple[int, List[int]]:
    if not path.is_dir():
        errors.append("{}: not a directory".format(path))
        return 0, []

    meta_files = sorted(path.rglob("Meta_*.json"))
    match_dirs = sorted({item.parent for item in meta_files})
    if not match_dirs:
        errors.append("{}: no match folders containing Meta_*.json".format(path))
        return 0, []

    category = path.name if path.name in LOG_CATEGORIES else None
    versions = []
    session_dirs = set()
    for match_dir in match_dirs:
        version = validate_match(match_dir, errors, category, check_poses=check_poses)
        if version is not None:
            versions.append(version)
        session_dirs.add(match_dir.parent)
    for session_dir in sorted(session_dirs):
        validate_session_files(session_dir, errors)

    if path.name == "Logs":
        validate_session_state(path.parent / "SessionState.csv", errors)
    return len(match_dirs), versions


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(
        description="Validate one or more session folders or the three Data/Logs category folders."
    )
    parser.add_argument("paths", nargs="*", type=Path, help="session, category, or logs-root directory")
    parser.add_argument(
        "--all",
        action="store_true",
        help="validate Data/Logs/Skirmish, Data/Logs/Experiments, and Data/Logs/AIvsAI",
    )
    parser.add_argument(
        "--logs-root",
        type=Path,
        default=Path("Data/Logs"),
        help="root used by --all (default: Data/Logs)",
    )
    parser.add_argument(
        "--check-poses",
        action="store_true",
        help="validate LR2P magic/header of Pose_*.lr2p files in validated match folders",
    )
    args = parser.parse_args(argv)
    if args.all and args.paths:
        parser.error("provide either --all or positional paths, not both")
    if not args.all and not args.paths:
        parser.error("provide a session path or use --all")

    errors: List[str] = []
    match_count = 0
    versions_seen = set()
    if args.all:
        validate_session_state(args.logs_root.parent / "SessionState.csv", errors)
        for category in LOG_CATEGORIES:
            category_path = args.logs_root / category
            if not category_path.is_dir():
                errors.append("{}: required log category directory is missing".format(category_path))
                continue
            count, versions = validate_path(category_path, errors, check_poses=args.check_poses)
            match_count += count
            versions_seen.update(versions)
    else:
        for path in args.paths:
            count, versions = validate_path(path, errors, check_poses=args.check_poses)
            match_count += count
            versions_seen.update(versions)

    for error in errors:
        print("ERROR: {}".format(error), file=sys.stderr)
    if errors:
        print("FAILED: {} issue(s); {} match folder(s) inspected".format(len(errors), match_count))
        return 1
    print(
        "PASS: {} match folder(s) validated; schema version(s): {}".format(
            match_count, ", ".join(str(item) for item in sorted(versions_seen)) or "not detected"
        )
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())

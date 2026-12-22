#!/usr/bin/env python3
"""Validate Lead Rush II session telemetry CSV/JSON schemas.

Every match gets exact header, row width and row count checks. A schema 7 match is also checked against itself: files
against Meta.files, kills and deaths against the Summary, hits against shots, Input, Keys and Mouse against each other
and against the Ticks, pose times against Tick times. A file that Meta names and that is missing is an error, as is a
match folder with data and no Meta; nothing is passed over. One line per match is printed, exit code 1 on any error.
"""

import argparse
import csv
import json
import sys
from pathlib import Path
from typing import Dict, List, Optional, Sequence, Tuple

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.path.insert(0, str(Path(__file__).resolve().parent / "lr2p"))
import lr2p_read  # noqa: E402
import telemetry_schema as TS  # noqa: E402


LOG_CATEGORIES = ("Skirmish", "Experiments", "AIvsAI")

SESSION_LOG_HEADERS = (
    "session_id,run_id,match_index,condition_tag,label,map,mode,blind_mode,duration_s,alpha_score,"
    "bravo_score,human_kills,human_deaths,human_acc_pct,human_hs_pct,frame_count,avg_frame_ms,"
    "p95_frame_ms,p99_frame_ms,slow_frames_33ms,written_iso"
).split(",")
RATINGS_HEADERS = (
    "session_id,run_id,queue_idx,match_idx,label,condition,rating_0_100,note"
).split(",")

# schema 7: what a dead soldier's row must hold. Hands and eyes stop, so inputs and perception are 0, distances -1.
DEAD_ZERO = (
    "raw_look_dx", "raw_look_dy", "recoil_dx", "recoil_dy", "recoil_pat_dx", "recoil_pat_dy", "view_kick_dx",
    "view_kick_dy", "flinch_dx", "flinch_dy", "is_firing", "move_x", "move_y", "raw_wasd_x", "raw_wasd_y", "lean",
    "input_mask", "has_visible_enemy", "has_los_360", "visible_enemy_count", "target_id", "target_in_fov",
    "err_yaw_deg", "err_pitch_deg", "err_total_deg", "enemy_vel_lat",
)
DEAD_MINUS_ONE = ("nearest_enemy_dist", "near_cover_dist")
DRONE_ID = 1001                 # participant ids at and above this are drones
CAPTURE_REASON = "TOWER CAPTURED"   # a flag capture adds 3 kills that have no KILL row
CAPTURE_KILLS = 3
POSE_TIME_TOL_S = 2e-4          # pose times are float32 copies of the tick's match_time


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


def report_plain_csv(path: Path, expected_headers: Sequence[str], errors: List[str]) -> int:
    """Schema 7 writes no quotes, so a file is checked line by line: header, no quote anywhere, every row the header's
    width, and a line end after the last row (a cut file has none). Returns the number of data rows."""
    try:
        data = path.read_bytes()
        data.decode("utf-8")
    except (OSError, UnicodeError) as exc:
        errors.append("{}: {}".format(path, exc))
        return 0
    if not data:
        errors.append("{}: empty CSV".format(path))
        return 0
    if b'"' in data:
        errors.append("{}: {} quote characters; schema 7 writes no quoted fields".format(path, data.count(b'"')))
    lines = data.split(b"\n")
    if lines[-1] == b"":
        lines.pop()
    else:
        errors.append("{}: the last line has no line end (the file is cut short)".format(path))
    header = lines[0].rstrip(b"\r").decode("utf-8-sig").split(",")
    if header != list(expected_headers):
        errors.append("{}: header mismatch (expected {} columns, found {})".format(path, len(expected_headers), len(header)))
    width = len(header) - 1
    bad = [i for i, line in enumerate(lines[1:], 2) if line.count(b",") != width]
    if bad:
        errors.append("{}: {} rows with the wrong number of fields, the first at line {}".format(path, len(bad), bad[0]))
    return len(lines) - 1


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


# ---------------------------------------------------------------------------------------------------- schema 7

def _columns(path: Path, names: Sequence[str], errors: List[str]):
    """The named columns of a table as a DataFrame, or None when the file does not have them all."""
    try:
        with path.open("r", encoding="utf-8-sig") as stream:
            head = stream.readline().rstrip("\r\n").split(",")
        missing = [n for n in names if n not in head]
        if missing:
            errors.append("{}: cannot be checked, columns missing: {}".format(path, ", ".join(missing[:6])))
            return None
        return TS.read_table(path, usecols=list(names))
    except Exception as exc:          # a file too broken to parse is an error of the match, not of the run
        errors.append("{}: cannot be read ({})".format(path, exc))
        return None


def _went_back(values) -> int:
    return int((np.diff(np.asarray(values, dtype=np.float64)) < 0).sum())


def check_ticks(path: Path, errors: List[str]) -> Optional[object]:
    """Time and frame never go back for a soldier, one row per soldier and frame, dead rows hold nothing."""
    t = _columns(path, ("participant_id", "match_time", "frame", "alive") + DEAD_ZERO + DEAD_MINUS_ONE, errors)
    if t is None:
        return None
    t["participant_id"] = t["participant_id"].astype(np.int64)
    for aid, a in t.groupby("participant_id", sort=True):
        for column in ("match_time", "frame"):
            back = _went_back(a[column])
            if back:
                errors.append("{}: {} goes back {} times for participant {}".format(path, column, back, aid))
    twice = int(t.duplicated(["participant_id", "frame"]).sum())
    if twice:
        errors.append("{}: {} rows repeat a participant and frame".format(path, twice))
    dead = t[t["alive"] == 0]
    for columns, value in ((DEAD_ZERO, 0), (DEAD_MINUS_ONE, -1)):
        for column in columns:
            bad = int((~(dead[column] == value)).sum())
            if bad:
                errors.append("{}: {} rows of dead soldiers have {} other than {}".format(path, bad, column, value))
    return t


def check_events(path: Path, meta: dict, summary, recoil, errors: List[str]) -> dict:
    """Kills and deaths against the Summary, hits against shots, the Recoil hit flags against the SHOT rows."""
    ev = _columns(path, ("match_time", "frame", "event_type", "actor_id", "target_id", "weapon", "extra"), errors)
    out = {}
    if ev is None:
        return out
    for column in ("match_time", "frame"):
        back = _went_back(ev[column])
        if back:
            errors.append("{}: {} goes back {} times".format(path, column, back))
    ev["actor_id"] = ev["actor_id"].fillna(0).astype(np.int64)
    ev["target_id"] = ev["target_id"].fillna(0).astype(np.int64)
    kind = ev["event_type"].astype(str)
    shots = ev[kind == "SHOT"]
    hits = ev[TS.gun_hit_mask(ev)]
    shot_at = set(zip(shots["actor_id"], shots["frame"]))
    orphan = sum(1 for key in zip(hits["actor_id"], hits["frame"]) if key not in shot_at)
    if orphan:
        errors.append("{}: {} gun HIT rows have no SHOT of the same actor and frame".format(path, orphan))
    shots_hit = shots[shots["extra"].fillna("").astype(str).str.contains(";hit=", regex=False)]
    out.update(shots=len(shots), gun_hits=len(hits), shots_hit=len(shots_hit))

    if recoil is not None:
        actor = recoil["actor_id"].astype(np.int64)
        flagged = recoil["hit_target"] == 1
        if int(flagged.sum()) != len(shots_hit):
            errors.append("{}: {} Recoil rows have hit_target, {} SHOT rows have hit".format(path, int(flagged.sum()), len(shots_hit)))
        for aid in sorted(set(actor) | set(shots["actor_id"])):
            rows, fired = int((actor == aid).sum()), int((shots["actor_id"] == aid).sum())
            if rows != fired:
                errors.append("{}: actor {} has {} SHOT rows and {} Recoil rows".format(path, aid, fired, rows))
            mine, theirs = int((flagged & (actor == aid)).sum()), int((shots_hit["actor_id"] == aid).sum())
            if mine != theirs:
                errors.append("{}: actor {} has {} Recoil hit_target and {} SHOT rows with hit".format(path, aid, mine, theirs))

    if summary is None:
        return out
    kills = ev[(kind == "KILL") & (ev["actor_id"] != ev["target_id"])]
    if "aimLab" not in meta:            # drones count as kills on the aim range only
        kills = kills[kills["target_id"] < DRONE_ID]
    deaths = ev[kind == "DEATH"]
    captures = ev[(kind == "SCORE") & (ev["weapon"].astype(str) == CAPTURE_REASON)]
    ended = ev[(kind == "MATCH_STATE") & (ev["weapon"].astype(str) == "Ended")]
    last_frame = ended["frame"].iloc[0] if len(ended) else None
    totals = [0, 0, 0, 0]
    for row in summary.itertuples():
        aid = int(row.participant_id)
        want_kills = int((kills["actor_id"] == aid).sum()) + CAPTURE_KILLS * int((captures["actor_id"] == aid).sum())
        # of several kills in the frame that ended the match, those after the first are logged but no longer counted
        spare = max(0, int(((kills["actor_id"] == aid) & (kills["frame"] == last_frame)).sum()) - 1) if last_frame is not None else 0
        want_deaths = int((deaths["actor_id"] == aid).sum())
        if not want_kills - spare <= int(row.kills) <= want_kills:
            errors.append("{}: participant {} has {} kills in the Summary, the events give {}".format(path, aid, int(row.kills), want_kills))
        if int(row.deaths) != want_deaths:
            errors.append("{}: participant {} has {} deaths in the Summary and {} DEATH rows".format(path, aid, int(row.deaths), want_deaths))
        fired, landed = int((shots["actor_id"] == aid).sum()), int((hits["actor_id"] == aid).sum())
        if int(row.shots) != fired:
            errors.append("{}: participant {} has {} shots in the Summary and {} SHOT rows".format(path, aid, int(row.shots), fired))
        if int(row.hits) != landed:
            errors.append("{}: participant {} has {} hits in the Summary and {} gun HIT rows".format(path, aid, int(row.hits), landed))
        totals = [totals[0] + int(row.kills), totals[1] + want_kills, totals[2] + int(row.deaths), totals[3] + want_deaths]
    out.update(kills=totals[0], kill_rows=totals[1], deaths=totals[2], death_rows=totals[3])
    return out


def check_input(path: Path, ticks, errors: List[str]):
    """One row per rendered frame, with no frame left out, and every Ticks frame among them."""
    inp = _columns(path, ("match_time", "frame", "mouse_dx_counts", "mouse_dy_counts"), errors)
    if inp is None:
        return None, {}
    frames = inp["frame"].to_numpy(np.int64)
    if not len(frames):
        errors.append("{}: no rows".format(path))
        return None, {}
    if _went_back(inp["match_time"]):
        errors.append("{}: match_time goes back".format(path))
    step = np.diff(frames)
    if (step != 1).any():
        errors.append("{}: frames are not one after the other in {} places ({} frames missing)".format(
            path, int((step != 1).sum()), int(np.clip(step - 1, 0, None).sum())))
    missing = 0
    if ticks is not None:
        missing = len(np.setdiff1d(ticks["frame"].to_numpy(np.int64), frames))
        if missing:
            errors.append("{}: {} Ticks frames have no Input row".format(path, missing))
    return inp, {"input": len(frames), "frames_missing": missing}


def check_keys(path: Path, errors: List[str]) -> dict:
    """Per action the edges alternate, press first. The recorder keeps one state per action, so two keys bound to one
    action make one press. Scroll steps have no release."""
    k = _columns(path, ("action", "control", "down"), errors)
    if k is None:
        return {}
    edges = k[k["control"].fillna("").astype(str) != "scroll"]
    for action, rows in edges.groupby(edges["action"].astype(str), sort=True):
        down = rows["down"].to_numpy(np.int64)
        wrong = int(down[0] != 1) + int((down[1:] == down[:-1]).sum())
        if wrong:
            errors.append("{}: the edges of {} do not alternate ({} times)".format(path, action, wrong))
    return {"keys": len(k)}


def check_mouse(path: Path, inp, errors: List[str]) -> dict:
    """The mouse reports add up to what the frames read, within 1 % of the distance the mouse travelled."""
    m = _columns(path, ("frame", "dx_counts", "dy_counts"), errors)
    if m is None or inp is None:
        return {}
    frames = inp["frame"].to_numpy(np.int64)
    inside = m[(m["frame"] >= frames[0]) & (m["frame"] <= frames[-1])]   # reports before and after the Input rows
    worst = 0.0
    for raw, read in (("dx_counts", "mouse_dx_counts"), ("dy_counts", "mouse_dy_counts")):
        reported, framed = float(inside[raw].sum()), float(inp[read].fillna(0).sum())
        travel = float(inside[raw].abs().sum())
        gap = abs(reported - framed)
        worst = max(worst, gap / max(travel, 1.0))
        if gap > max(0.01 * travel, 5.0):     # 5 counts: a hand that hardly moved
            errors.append("{}: {} sums to {:.0f} in Mouse and {:.0f} in Input (travel {:.0f})".format(path, raw, reported, framed, travel))
    return {"mouse": len(m), "mouse_gap_pct": 100.0 * worst}


def check_pose(path: Path, meta: dict, ticks, errors: List[str]) -> dict:
    """Every pose was taken on a frame the Ticks have for that soldier."""
    try:
        header, times, complete = lr2p_read.sample_times(str(path))
    except Exception as exc:
        errors.append("{}: {}".format(path, exc))
        return {}
    if not complete:
        errors.append("{}: no end record (the file is cut short)".format(path))
    if header.get("ticksFile") and header["ticksFile"] != meta.get("ticksFile", header["ticksFile"]):
        errors.append("{}: made for {}, Meta names {}".format(path, header["ticksFile"], meta.get("ticksFile")))
    total = sum(len(v) for v in times.values())
    matched = 0
    hz = float(meta.get("sampleHz") or 0)
    if ticks is not None:
        for aid, pose_t in sorted(times.items()):
            tick_t = np.sort(ticks.loc[ticks["participant_id"] == int(aid), "match_time"].to_numpy(np.float64))
            if not len(tick_t):
                errors.append("{}: participant {} has poses and no Ticks".format(path, aid))
                continue
            pose_t = pose_t.astype(np.float64)
            i = np.clip(np.searchsorted(tick_t, pose_t), 1, max(len(tick_t) - 1, 1))
            i = np.minimum(i, len(tick_t) - 1)
            gap = np.minimum(np.abs(tick_t[i] - pose_t), np.abs(tick_t[np.maximum(i - 1, 0)] - pose_t))
            # with ticks at a fixed rate a pose can fall between two of them
            tol = 1.0 / hz if hz > 0 else POSE_TIME_TOL_S + np.spacing(pose_t.astype(np.float32)).astype(np.float64)
            matched += int((gap <= tol).sum())
        if total and matched < 0.995 * total:
            errors.append("{}: only {} of {} pose times are Tick times".format(path, matched, total))
    if not total:
        errors.append("{}: no poses".format(path))
    return {"pose": total, "pose_matched_pct": 100.0 * matched / total if total else 0.0}


def validate_v7(match_dir: Path, meta_path: Path, meta: dict, errors: List[str]) -> dict:
    """The checks of a schema 7 match. Returns the numbers for its line."""
    numbers: dict = {}
    completed = meta.get("completed")
    marked = match_dir.name.endswith("_unfinished") or match_dir.parent.name.endswith("_unfinished")
    if type(completed) is not bool:
        errors.append("{}: completed must be true or false".format(meta_path))
    elif completed and marked:
        errors.append("{}: completed=true in a folder marked _unfinished".format(meta_path))
    elif not completed and not marked:
        errors.append("{}: completed=false but the folder is not marked _unfinished".format(meta_path))
    numbers["completed"] = completed
    if not isinstance(meta.get("endReason"), str) or not meta.get("endReason"):
        errors.append("{}: endReason must be a non-empty string".format(meta_path))
    build = meta.get("build")
    if not isinstance(build, dict) or not build:
        errors.append("{}: no build stamp".format(meta_path))
    else:
        if not build.get("stamped") and not build.get("isEditor"):
            errors.append("{}: the build carries no stamp (stamped=false), so its code is unknown".format(meta_path))
        numbers["build"] = "editor" if build.get("isEditor") else "{}{}".format(
            str(build.get("commit") or "?")[:8], "+changes" if build.get("dirty") else "")
    if meta.get("saveErrors"):
        errors.append("{}: the game reported save errors: {}".format(meta_path, meta["saveErrors"]))
    for part in sorted(match_dir.glob("*.part")):
        errors.append("{}: left over, the file was never finished".format(part))

    files = meta.get("files")
    if not isinstance(files, dict) or not files:
        errors.append("{}: files must be an object of row counts".format(meta_path))
        files = {}
    tag = meta_path.stem[len("Meta_"):]
    paths: Dict[str, Path] = {}
    wanted = ["Ticks", "Events", "Flicks", "Recoil", "Summary"]
    for kind in wanted + [k for k in files if k not in wanted]:
        if kind == "Pose":
            continue                      # binary: checked below
        if kind == "LlmCalls":
            path = match_dir / "LlmCalls_{}.jsonl".format(tag)
            if not path.is_file():
                errors.append("{}: missing, Meta names it".format(path))
            elif validate_jsonl(path, errors) < files[kind]:      # the game adds late answers to this file
                errors.append("{}: fewer lines than Meta.files says ({})".format(path, files[kind]))
            continue
        path = TS.file_of(meta_path, meta, kind)
        header = TS.headers(kind, 7)
        if header is None:
            errors.append("{}: files names an unknown table {!r}".format(meta_path, kind))
            continue
        if kind not in files:
            errors.append("{}: files does not count {}".format(meta_path, kind))
        if not path.is_file():
            errors.append("{}: missing {}".format(path, "file, Meta names it" if kind in files else "file of the match"))
            continue
        paths[kind] = path
        rows = report_plain_csv(path, header, errors)
        numbers["rows_" + kind] = rows
        if kind in files and files[kind] != rows:
            errors.append("{}: {} rows, Meta.files says {}".format(path, rows, files[kind]))
    for kind in ("Targets", "Input", "Keys", "Mouse"):   # a file beside the match that Meta does not count
        stray = TS.file_of(meta_path, meta, kind)
        if kind not in files and stray.is_file():
            errors.append("{}: present but Meta.files does not count it".format(stray))

    counts = meta.get("counts")
    if not isinstance(counts, dict):
        errors.append("{}: counts must be an object".format(meta_path))
    else:
        for kind, key in (("Ticks", "ticks"), ("Events", "events"), ("Flicks", "flicks"), ("Recoil", "recoilShots"),
                          ("Targets", "targetTicks")):
            if "rows_" + kind in numbers and counts.get(key) != numbers["rows_" + kind]:
                errors.append("{}: counts.{} is {}, the CSV has {} rows".format(meta_path, key, counts.get(key), numbers["rows_" + kind]))

    ticks = check_ticks(paths["Ticks"], errors) if "Ticks" in paths else None
    summary = _columns(paths["Summary"], ("participant_id", "is_human", "kills", "deaths", "shots", "hits"), errors) \
        if "Summary" in paths else None
    recoil = _columns(paths["Recoil"], ("actor_id", "hit_target"), errors) if "Recoil" in paths else None
    if "Events" in paths:
        numbers.update(check_events(paths["Events"], meta, summary, recoil, errors))

    # a person at this PC leaves mouse counts in the Ticks, and then the three files of the hand must be there
    hand = False
    if "Ticks" in paths:
        counts_column = _columns(paths["Ticks"], ("mouse_dx_counts",), errors)
        hand = counts_column is not None and bool(counts_column["mouse_dx_counts"].notna().any())
    if hand:
        for kind in ("Input", "Keys", "Mouse"):
            if kind not in files:
                errors.append("{}: a person played, but the match has no {} file".format(meta_path, kind))
    inp = None
    if "Input" in paths:
        inp, extra = check_input(paths["Input"], ticks, errors)
        numbers.update(extra)
    if "Keys" in paths:
        numbers.update(check_keys(paths["Keys"], errors))
    if "Mouse" in paths:
        numbers.update(check_mouse(paths["Mouse"], inp, errors))

    if meta.get("poseFile"):
        pose = match_dir / str(meta["poseFile"])
        if not pose.is_file():
            errors.append("{}: missing, Meta names it".format(pose))
        else:
            numbers.update(check_pose(pose, meta, ticks, errors))
            if files.get("Pose") != numbers.get("pose"):
                errors.append("{}: {} poses, Meta.files says {}".format(pose, numbers.get("pose"), files.get("Pose")))
    elif "Pose" in files:
        errors.append("{}: files counts poses but poseFile is empty".format(meta_path))
    return numbers


def match_line(match_dir: Path, version, numbers: dict, errors: int) -> str:
    """One match, one line with its numbers."""
    parts = ["FAIL({})".format(errors) if errors else "ok  ", "schema {}".format(version), str(match_dir)]
    for label, key in (("ticks", "rows_Ticks"), ("events", "rows_Events"), ("flicks", "rows_Flicks"), ("recoil", "rows_Recoil")):
        if key in numbers:
            parts.append("{} {}".format(label, numbers[key]))
    if "shots" in numbers:
        parts.append("shots {} gun-hits {} shots-hit {}".format(numbers["shots"], numbers["gun_hits"], numbers["shots_hit"]))
    if "kills" in numbers:
        parts.append("kills {}/{} deaths {}/{} (Summary/events)".format(
            numbers["kills"], numbers["kill_rows"], numbers["deaths"], numbers["death_rows"]))
    if "input" in numbers:
        parts.append("input {} (tick frames missing {})".format(numbers["input"], numbers["frames_missing"]))
    if "keys" in numbers:
        parts.append("keys {}".format(numbers["keys"]))
    if "mouse" in numbers:
        parts.append("mouse {} (gap {:.2f} %)".format(numbers["mouse"], numbers["mouse_gap_pct"]))
    if "pose" in numbers:
        parts.append("poses {} (on ticks {:.1f} %)".format(numbers["pose"], numbers["pose_matched_pct"]))
    if "build" in numbers:
        parts.append("build {}".format(numbers["build"]))
    if numbers.get("completed") is False:
        parts.append("UNFINISHED")
    return " | ".join(parts)


# ---------------------------------------------------------------------------------------------------- one match

def validate_match(match_dir: Path, errors: List[str], expected_category: Optional[str], check_poses: bool = False) -> Optional[int]:
    before = len(errors)
    meta_path = one_file(match_dir, "Meta_*.json", errors)
    if meta_path is None:
        print(match_line(match_dir, "?", {}, len(errors) - before))
        return None
    meta = load_meta(meta_path, errors)
    if meta is None:
        print(match_line(match_dir, "?", {}, len(errors) - before))
        return None

    version = meta.get("schemaVersion")
    if type(version) is not int or version not in TS.SUPPORTED:
        errors.append("{}: unsupported schemaVersion {!r}; expected one of {}".format(
            meta_path, version, ", ".join(str(v) for v in TS.SUPPORTED)))
        print(match_line(match_dir, version, {}, len(errors) - before))
        return None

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

    if version >= 7:
        numbers = validate_v7(match_dir, meta_path, meta, errors)
    else:
        numbers = validate_old(match_dir, meta_path, meta, version, errors, check_poses)
    print(match_line(match_dir, version, numbers, len(errors) - before))
    return version


def validate_old(match_dir: Path, meta_path: Path, meta: dict, version: int, errors: List[str], check_poses: bool) -> dict:
    """Schemas 2 to 6: headers, row widths and row counts."""
    row_counts: Dict[str, int] = {}
    for prefix in ("Ticks", "Events", "Flicks", "Recoil", "Summary"):
        table_path = one_file(match_dir, "{}_*.csv".format(prefix), errors)
        if table_path is not None:
            row_counts[prefix] = report_csv(table_path, TS.headers(prefix, version), errors)
    targets_path = one_file(match_dir, "Targets_*.csv", errors, required=False)
    if targets_path is not None:
        row_counts["Targets"] = report_csv(targets_path, TS.headers("Targets", version), errors)
    for calls_path in sorted(match_dir.glob("LlmCalls_*.jsonl")):
        validate_jsonl(calls_path, errors)
    if meta.get("poseFile") and not (match_dir / str(meta["poseFile"])).is_file():
        errors.append("{}: missing, Meta names it".format(match_dir / str(meta["poseFile"])))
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
    return {"rows_" + k: v for k, v in row_counts.items()}


def validate_session_files(session_dir: Path, errors: List[str], required: bool = True) -> None:
    info_path = one_file(session_dir, "SessionInfo_*.csv", errors, required=required)
    if info_path is not None:
        rows = report_csv(info_path, ("key", "value"), errors)
        if rows == 0:
            errors.append("{}: SessionInfo has no key/value rows".format(info_path))

    log_path = one_file(session_dir, "SessionLog_*.csv", errors, required=required)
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

    # a folder with data and no Meta (a save that died half way) is a match too, and an error
    match_dirs = sorted({item.parent for pattern in ("Meta_*.json", "Ticks_*.csv", "Ticks_*.csv.part") for item in path.rglob(pattern)})
    if not match_dirs:
        errors.append("{}: no match folders containing Meta_*.json".format(path))
        return 0, []

    category = path.name if path.name in LOG_CATEGORIES else None
    versions = []
    session_dirs: Dict[Path, bool] = {}     # session folder -> whether a finished match needs its session files
    for match_dir in match_dirs:
        version = validate_match(match_dir, errors, category, check_poses=check_poses)
        if version is not None:
            versions.append(version)
        # a match that was quit early writes no session log row; on the command line it sits one level deeper
        unfinished = match_dir.name.endswith("_unfinished")
        session = match_dir.parent.parent if match_dir.name == "match_unfinished" else match_dir.parent
        session_dirs[session] = session_dirs.get(session, False) or not unfinished
    for session_dir, required in sorted(session_dirs.items()):
        validate_session_files(session_dir, errors, required=required)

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
        help="validate LR2P magic/header of Pose_*.lr2p files of schema 6 and older (schema 7 poses are always checked)",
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

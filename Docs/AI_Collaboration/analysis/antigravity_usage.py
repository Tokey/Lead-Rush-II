#!/usr/bin/env python3
"""
Exact Antigravity local transcript usage scanner for Lead Rush II.

Scans Antigravity session transcripts (`transcript.jsonl`) in `%USERPROFILE%/.gemini/antigravity/brain/*`
that belong to the Lead Rush II workspace (`leadrush` / `lead-rush` / `lead rush ii`), attributes
Plan/Execute executor sub-calls (`gemini-4-hydrogen-xhigh`, `gemini-flash-worker-agy`) back to the
active planner model, outputs:
  - Docs/AI_Collaboration/data/antigravity_usage.csv
and updates Antigravity/Gemini rows in:
  - Docs/AI_Collaboration/data/token_estimates.csv (source_type=exact_session_log)

Usage:
  python Docs/AI_Collaboration/analysis/antigravity_usage.py [--no-update-estimates]
"""
import argparse
import bisect
import csv
import datetime as dt
import json
import os
import pathlib
from collections import defaultdict


HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parent
DATA = ROOT / "data"

EXECUTOR_MODELS = {"gemini-4-hydrogen-xhigh", "gemini-flash-worker-agy"}


def parse_ts(value):
    if not value:
        return None
    s = str(value).strip()
    if s.endswith("Z"):
        s = s[:-1] + "+00:00"
    try:
        return dt.datetime.fromisoformat(s)
    except ValueError:
        return None


def find_brain_dir():
    env_override = os.environ.get("AGY_BRAIN_DIR")
    if env_override:
        p = pathlib.Path(env_override)
        if p.is_dir():
            return p
    return pathlib.Path.home() / ".gemini" / "antigravity" / "brain"


def is_lr2_session(tpath: pathlib.Path) -> bool:
    txt = tpath.read_text(encoding="utf-8", errors="ignore").lower()
    return ("leadrush 2" in txt) or ("lead-rush-ii" in txt) or ("leadrush" in txt and "agent_coordination.md" in txt)


def normalize_token_model(raw_model: str) -> str:
    m = (raw_model or "").strip().lower()
    if m in ("gemini-4-neon-xhigh", "gemini-4-neon-high"):
        return "gemini-4-neon-xhigh"
    if m == "gemini-pro-orchestrator-neon":
        return "orchestrator-neon"
    if m == "gemini-4-carbon-high":
        return "gemini-4-carbon-high"
    if m in ("gemini-4-hydrogen-xhigh", "gemini-4-hydrogen-medium"):
        return "gemini-4-hydrogen"
    if m == "gemini-4-hydrogen-high":
        return "gemini-4-hydrogen-high"
    if m in ("gemini-pro-orchestrator-g1-pro", "gemini-flash-worker-agy"):
        return "argon"
    return raw_model


def collect_planner_timeline(session_events):
    timeline = []
    for ts, model in session_events:
        if ts is not None and model and model not in EXECUTOR_MODELS and "hydrogen" not in model:
            timeline.append((ts.timestamp(), model))
    timeline.sort(key=lambda x: x[0])
    return timeline


def scan_transcripts():
    brain = find_brain_dir()
    if not brain.is_dir():
        return []
    cutoff_hydrogen_exec = dt.datetime(2026, 11, 18, 3, 52, tzinfo=dt.timezone.utc)

    lr2_sessions = []
    global_planner_events = []
    for tpath in sorted(brain.glob("*/.system_generated/logs/transcript.jsonl")):
        if not is_lr2_session(tpath):
            continue
        conv_id = tpath.parent.parent.parent.name
        events = []
        with tpath.open("r", encoding="utf-8", errors="ignore") as f:
            for line in f:
                line = line.strip()
                if not line:
                    continue
                try:
                    ev = json.loads(line)
                except json.JSONDecodeError:
                    continue
                model = (ev.get("model") or ev.get("modelName") or "").strip()
                in_fresh = int(ev.get("input_tokens") or 0)
                in_cache = int(ev.get("cache_read_tokens") or 0)
                out_t = int(ev.get("output_tokens") or 0)
                if not model and in_fresh == 0 and in_cache == 0 and out_t == 0:
                    continue
                ts = parse_ts(ev.get("created_at") or ev.get("timestamp"))
                events.append((ts, model, in_fresh, in_cache, out_t))
                if ts is not None and model and model not in EXECUTOR_MODELS and "hydrogen" not in model:
                    global_planner_events.append((ts.timestamp(), model))
        lr2_sessions.append((conv_id, events))

    global_planner_events.sort(key=lambda x: x[0])
    global_ts = [x[0] for x in global_planner_events]

    records = []
    for conv_id, events in lr2_sessions:
        by_attr = defaultdict(lambda: {"calls": 0, "fresh": 0, "cache": 0, "out": 0, "first": None, "last": None})
        last_planner_model = None
        last_planner_ts = None
        last_seen_model = None

        for ts, model, in_fresh, in_cache, out_t in events:
            raw_model = model.strip()
            attributed = raw_model or "unknown"
            if not raw_model:
                # SYSTEM CHECKPOINT summaries inherit the active planner/session model right before compaction.
                if last_planner_model:
                    attributed = last_planner_model
                elif last_seen_model:
                    attributed = last_seen_model
            else:
                last_seen_model = raw_model
                if (
                    ts is not None
                    and attributed in EXECUTOR_MODELS
                    and ts >= cutoff_hydrogen_exec
                ):
                    if (
                        last_planner_model
                        and "hydrogen" not in last_planner_model
                        and last_planner_ts is not None
                        and abs((ts - last_planner_ts).total_seconds()) <= 1800
                    ):
                        attributed = last_planner_model
                    elif global_ts:
                        idx = bisect.bisect_right(global_ts, ts.timestamp()) - 1
                        if idx >= 0 and (ts.timestamp() - global_ts[idx]) <= 1800:
                            attributed = global_planner_events[idx][1]
                elif raw_model not in EXECUTOR_MODELS:
                    last_planner_model = raw_model
                    last_planner_ts = ts

            b = by_attr[attributed]
            b["calls"] += 1
            b["fresh"] += in_fresh
            b["cache"] += in_cache
            b["out"] += out_t
            if ts is not None:
                if b["first"] is None or ts < b["first"]:
                    b["first"] = ts
                if b["last"] is None or ts > b["last"]:
                    b["last"] = ts

        for mdl, vals in by_attr.items():
            total_in = vals["fresh"] + vals["cache"]
            records.append(
                dict(
                    conversation_id=conv_id,
                    model=mdl,
                    calls=vals["calls"],
                    fresh_input_tokens=vals["fresh"],
                    cache_read_tokens=vals["cache"],
                    input_tokens=total_in,
                    output_tokens=vals["out"],
                    total_tokens=total_in + vals["out"],
                    first_utc=vals["first"].strftime("%Y-%m-%d %H:%M") if vals["first"] else "",
                    last_utc=vals["last"].strftime("%Y-%m-%d %H:%M") if vals["last"] else "",
                )
            )
    return records


def write_usage_csv(records):
    out_path = DATA / "antigravity_usage.csv"
    fields = [
        "conversation_id",
        "model",
        "normalized_model",
        "calls",
        "fresh_input_tokens",
        "cache_read_tokens",
        "input_tokens",
        "output_tokens",
        "total_tokens",
        "first_utc",
        "last_utc",
    ]
    with out_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=fields)
        w.writeheader()
        for r in sorted(records, key=lambda x: (x["first_utc"], x["conversation_id"], -x["total_tokens"])):
            row = dict(r)
            row["normalized_model"] = normalize_token_model(r["model"])
            w.writerow(row)
    return out_path


def update_token_estimates(records):
    by_norm = defaultdict(lambda: {"calls": 0, "fresh": 0, "cache": 0, "in": 0, "out": 0, "sessions": set()})
    for r in records:
        norm = normalize_token_model(r["model"])
        by_norm[norm]["calls"] += r["calls"]
        by_norm[norm]["fresh"] += r["fresh_input_tokens"]
        by_norm[norm]["cache"] += r["cache_read_tokens"]
        by_norm[norm]["in"] += r["input_tokens"]
        by_norm[norm]["out"] += r["output_tokens"]
        by_norm[norm]["sessions"].add(r["conversation_id"])

    tasks_by_model = defaultdict(int)
    tasks_path = DATA / "tasks.csv"
    if tasks_path.exists():
        with tasks_path.open("r", encoding="utf-8-sig", newline="") as f:
            for row in csv.DictReader(f):
                if row.get("agent", "").strip() == "Gemini" and row.get("outcome", "").strip() not in ("open", "in-progress"):
                    mdl = row.get("model", "").strip()
                    if mdl == "gemini-4-neon-high":
                        mdl = "gemini-4-neon-xhigh"
                    tasks_by_model[mdl] += 1

    tok_path = DATA / "token_estimates.csv"
    existing = []
    if tok_path.exists():
        with tok_path.open("r", encoding="utf-8-sig", newline="") as f:
            existing = list(csv.DictReader(f))

    phase_map = {
        "gemini-4-neon-xhigh": "Gemini Neon (HyperMotion + Nov 23-30 Bot/HUD/Docs)",
        "gemini-4-hydrogen": "Gemini World, Bots, UI & Media (Nov 17-18)",
        "gemini-4-hydrogen-high": "Gemini World, Bots, UI & Media (Nov 18 Fallback + Nov 23)",
        "orchestrator-neon": "Nov 22 Lead, Rig Mirror & 11.22 Build",
        "gemini-4-carbon-high": "Gemini Carbon (Nov 24-25 + Dec 02 Spectate/Deck/Audit)",
        "argon": "Gemini World, Bots, UI & Media (Nov 16-17 Argon Night Shift)",
        "argon/hydrogen": "Gemini World, Bots, UI & Media (Nov 17 Transition)",
        "claude-opus-5-5-high": "Gemini Antigravity Bridge Runs (Nov 17-18)",
        "claude-opus-5-5-medium": "Gemini Antigravity Bridge Runs (Nov 17-18, medium)",
    }

    updated = []
    seen_models = set()
    for row in existing:
        ag = row["agent"].strip()
        mdl = row["model"].strip()
        if mdl == "gemini-4-neon-high":
            mdl = "gemini-4-neon-xhigh"
        if ag == "Gemini":
            if mdl in seen_models:
                continue
            if mdl in by_norm:
                vals = by_norm[mdl]
                units = max(1, tasks_by_model.get(mdl, int(row.get("work_units") or 1)))
                if mdl == "claude-opus-5-5-high":
                    units = 2  # 1 adopted + 1 reviewed suggestion in suggestions.csv
                seen_models.add(mdl)
                updated.append(dict(
                    agent="Gemini",
                    model=mdl,
                    source_type="exact_session_log",
                    phase=phase_map.get(mdl, row["phase"]),
                    work_units=str(units),
                    input_tokens=str(vals["in"]),
                    output_tokens=str(vals["out"]),
                    total_tokens=str(vals["in"] + vals["out"]),
                    basis=(
                        f"Exact Antigravity transcript API logs ({len(vals['sessions'])} session(s), "
                        f"{vals['calls']:,} calls: {vals['fresh']/1e6:.1f}M fresh + {vals['cache']/1e6:.1f}M cache-read in, "
                        f"{vals['out']/1e6:.2f}M out across {units} work unit(s))"
                    ),
                ))
            elif mdl == "argon/hydrogen":
                seen_models.add(mdl)
                updated.append(row)
        else:
            updated.append(row)

    for mdl, vals in sorted(by_norm.items()):
        if mdl in seen_models or mdl == "unknown":
            continue
        units = tasks_by_model.get(mdl, 0)
        if mdl == "claude-opus-5-5-high" and units == 0:
            units = 2
        units = max(1, units)
        seen_models.add(mdl)
        updated.append(dict(
            agent="Gemini",
            model=mdl,
            source_type="exact_session_log",
            phase=phase_map.get(mdl, f"Antigravity {mdl}"),
            work_units=str(units),
            input_tokens=str(vals["in"]),
            output_tokens=str(vals["out"]),
            total_tokens=str(vals["in"] + vals["out"]),
            basis=(
                f"Exact Antigravity transcript API logs ({len(vals['sessions'])} session(s), "
                f"{vals['calls']:,} calls: {vals['fresh']/1e6:.1f}M fresh + {vals['cache']/1e6:.1f}M cache-read in, "
                f"{vals['out']/1e6:.2f}M out across {units} work unit(s))"
            ),
        ))

    with tok_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(
            f,
            fieldnames=["agent", "model", "source_type", "phase", "work_units", "input_tokens", "output_tokens", "total_tokens", "basis"],
        )
        w.writeheader()
        for r in updated:
            w.writerow(r)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--no-update-estimates", action="store_true")
    args = ap.parse_args()
    records = scan_transcripts()
    if not records:
        print("No matching LeadRush 2 Antigravity transcripts found.")
        return 1
    out_csv = write_usage_csv(records)
    print(f"Wrote {out_csv} ({len(records)} session-model rows)")
    by_norm = defaultdict(lambda: [0, 0, 0, 0])
    for r in records:
        n = normalize_token_model(r["model"])
        by_norm[n][0] += r["calls"]
        by_norm[n][1] += r["fresh_input_tokens"]
        by_norm[n][2] += r["cache_read_tokens"]
        by_norm[n][3] += r["output_tokens"]
    grand = sum(v[1] + v[2] + v[3] for v in by_norm.values()) or 1
    for mdl, (calls, fresh, cache, otok) in sorted(by_norm.items(), key=lambda kv: -(kv[1][1] + kv[1][2] + kv[1][3])):
        tot = fresh + cache + otok
        print(f"  {mdl:26s} calls={calls:5d} fresh={fresh/1e6:6.1f}M cache={cache/1e6:6.1f}M out={otok/1e6:5.2f}M tot={tot/1e6:6.1f}M ({100*tot/grand:5.1f}%)")
    if not args.no_update_estimates:
        update_token_estimates(records)
        print(f"Updated {DATA / 'token_estimates.csv'} with exact_session_log rows.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

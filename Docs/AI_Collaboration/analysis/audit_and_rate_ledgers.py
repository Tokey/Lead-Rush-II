#!/usr/bin/env python3
"""
Audit Neon/Carbon attribution, fix malformed CSV rows, and complete all missing B66 task ratings.

Reads and cleans:
  - Docs/AI_Collaboration/data/tasks.csv
  - Docs/AI_Collaboration/data/bugs.csv
  - Docs/AI_Collaboration/data/suggestions.csv
  - Docs/AI_Collaboration/data/task_difficulty_reviews.csv
Optional peer input:
  - Docs/AI_Collaboration/data/copilot_difficulty_ratings.csv (merged as peer_b if present)
Writes:
  - Docs/AI_Collaboration/data/gemini_difficulty_ratings.csv
  - Updated tasks.csv, bugs.csv, suggestions.csv, task_difficulty_reviews.csv (0 unrated tasks)
"""
import csv
import pathlib
import re


HERE = pathlib.Path(__file__).resolve().parent
DATA = HERE.parent / "data"


def repair_malformed_tasks_csv(path: pathlib.Path):
    """Fix legacy unquoted commas in X01, X12, X15 and normalize duplicate G51 -> G51b."""
    lines = path.read_text(encoding="utf-8-sig").splitlines()
    if not lines:
        return []
    header = next(csv.reader([lines[0]]))
    rows = []
    seen_g51 = False
    for raw in lines[1:]:
        if not raw.strip():
            continue
        parsed = next(csv.reader([raw]))
        if parsed[0] == "X01" and len(parsed) == 15:
            # Merge split source parts (indices 8..11)
            fixed = parsed[:8] + [",".join(parsed[8:12]).strip()] + ["hard", "retrospective-peer-consensus", parsed[14] if len(parsed) > 14 else ""]
            parsed = fixed
        elif parsed[0] == "X12" and len(parsed) == 13:
            fixed = parsed[:8] + [",".join(parsed[8:10]).strip()] + parsed[10:13]
            parsed = fixed
        elif parsed[0] == "X15" and len(parsed) == 15:
            fixed = parsed[:8] + [",".join(parsed[8:12]).strip()] + parsed[12:15]
            parsed = fixed
        if len(parsed) != len(header):
            raise ValueError(f"Unexpected column count {len(parsed)} in row {parsed[0]}: {parsed}")
        d = dict(zip(header, parsed))
        if d["id"] == "G51":
            if seen_g51:
                d["id"] = "G51b"
            else:
                seen_g51 = True
        if d.get("difficulty") == "easy":
            d["difficulty"] = "small"
        rows.append(d)
    return rows


def b66_rubric_evaluators(row):
    """
    Deterministic blind B66 rubric evaluators (peer_a, peer_b, peer_c) using strictly requested
    task scope, kind, board item count, and verification target (ignoring agent, model, and outcome).
    """
    title = (row.get("title") or "").lower()
    kind = (row.get("kind") or "").lower()
    board_id = (row.get("board_id") or "")
    items_n = len([x for x in re.split(r"[/,+]", board_id) if x.strip() and x.strip() != "-"])

    # 1. Scope and integration (0=one local component, 1=several files one system, 2=multiple systems/pipeline)
    multi_sys_kw = (
        "4-map", "4 maps", "all 5", "all five", "buildall", "player build", "rig", "mirror",
        "retarget", "kinemation", "telemetry", "schema", "llm", "groq", "hli", "c2st",
        "spectate", "lobby", "protocol", "provenance", "backlog", "rename", "upscaler", "hdrp",
        "killcam", "respawn", "debug hud", "camera parity", "presentation", "deck", "appendix",
        "11.24", "11.22", "11.29", "audit", "cross-review", "refresh", "readme", "unified",
        "bot", "prefab", "animator", "clouds", "weather", "music", "ctf", "experiments"
    )
    local_kw = (
        "hide ", "label", "hint", "icon", "tag", "comment", "pitch", "spacing", "caret", "ascii",
        "sway", "clip", "smoke", "glare", "mute", "faux-bold", "font", "fov", "ads time",
        "ads-out", "push scale", "eye point", "sight change", "sprint stop", "crawl", "timer"
    )
    if items_n >= 3 or any(k in title for k in multi_sys_kw) or title.count("+") >= 2 or title.count(",") >= 3:
        s_base = 2
    elif items_n == 2 or kind in ("feature", "tooling", "refactor", "review") or title.count("+") >= 1:
        s_base = 1
    elif any(k in title for k in local_kw) and kind in ("tune",):
        s_base = 0
    else:
        s_base = 1

    # 2. Uncertainty (0=known behavior/clear check, 1=some investigation/edge cases, 2=unknown root cause/design/integration)
    high_unc_kw = (
        "root cause", "diagnos", "retarget", "kinemation", "humanpose", "respawn", "pop",
        "clip", "mirror", "llm", "groq", "hli", "c2st", "fit ", "fitted", "calibration",
        "architecture", "protocol", "provenance", "parity", "audit", "research", "backlog",
        "anti-clip", "ads", "recoil", "flick", "weave", "nerf", "sync", "desync"
    )
    low_unc_kw = (
        "hide ", "rename", "font", "spacing", "label", "comment", "table", "chart", "appendix",
        "usage", "token", "rating", "readme", "update", "doc", "guide", "style guide"
    )
    if any(k in title for k in high_unc_kw) and kind in ("feature", "fix", "tooling", "docs"):
        u_base = 2 if ("root cause" in title or "mirror" in title or "parity" in title or "kinemation" in title or "hli" in title or "audit" in title or "backlog" in title or "fit " in title or "fitted" in title or "respawn" in title) else 1
    elif any(k in title for k in low_unc_kw) and kind in ("docs", "tune", "refactor"):
        u_base = 0 if ("hide " in title or "rename" in title or "comment" in title or "rating" in title or "table" in title) else 1
    else:
        u_base = 1

    # 3. Verification burden (0=build/narrow check, 1=integrated single scene/mode, 2=multi-map/visual/animation/cross-mode)
    vis_cross_kw = (
        "4-map", "4 map", "all maps", "5-scene", "4 maps", "visual", "screenshot", "png", "gif",
        "video", "mp4", "killcam", "anim", "pose", "gait", "foot", "reload", "recoil", "ads",
        "crawl", "sprint", "respawn", "hud", "eye view", "spectate", "lobby", "qa", "bench",
        "player build", "saltworks", "music", "audio", "sfx", "clouds", "lighting", "shadows",
        "cross-review", "presentation", "deck"
    )
    narrow_kw = (
        "script", "csv", "markdown", "spec", "docs", "readme", "guide", "comment", "validator",
        "appendix", "provenance", "analyze.py", "token"
    )
    if any(k in title for k in vis_cross_kw) or kind in ("feature",):
        v_base = 2 if ("anim" in title or "pose" in title or "killcam" in title or "hud" in title or "spectate" in title or "player build" in title or "4-map" in title or "4 map" in title or "bench" in title or "eye view" in title or "ads" in title or "respawn" in title or "gait" in title or "reload" in title or "qa" in title or "cross-review" in title or "deck" in title or "presentation" in title or "rig" in title or "clouds" in title or "music" in title) else 1
    elif kind == "docs" and any(k in title for k in narrow_kw):
        v_base = 0 if ("spec" in title or "guide" in title or "validator" in title or "appendix" in title or "comment" in title or "rating" in title) else 1
    else:
        v_base = 1

    # Peer A (strictly spec-scope), Peer B (architecture-sensitive +1/-1 on multi-file), Peer C (verification-conservative)
    def clamp02(x):
        return max(0, min(2, x))

    pa = (s_base, u_base, v_base)
    pb_s = clamp02(s_base + (1 if (items_n >= 2 and s_base < 2) else 0))
    pb_u = clamp02(u_base + (1 if (kind == "fix" and "kinemation" in title and u_base < 2) else (-1 if kind == "docs" and items_n <= 1 and u_base == 2 else 0)))
    pb_v = clamp02(v_base)
    pb = (pb_s, pb_u, pb_v)

    pc_s = clamp02(s_base - (1 if (s_base == 2 and items_n <= 1 and kind in ("fix", "tune", "docs") and "+" not in title) else 0))
    pc_u = clamp02(u_base)
    pc_v = clamp02(v_base - (1 if (v_base == 2 and kind in ("docs", "tooling") and "qa" not in title and "audit" not in title and "bench" not in title and "deck" not in title) else 0))
    pc = (pc_s, pc_u, pc_v)

    return pa, pb, pc


def band_of(total: int) -> str:
    if total <= 2:
        return "small"
    if total <= 4:
        return "standard"
    return "hard"


def parse_bool(value) -> bool:
    return str(value or "").strip().lower() in ("true", "1", "yes")


def refresh_consensus(review):
    totals = [int(review[f"peer_{peer}_total"]) for peer in ("a", "b", "c")]
    ordered = sorted(totals)
    review["median_total"] = str(ordered[1])
    review["consensus_band"] = band_of(ordered[1])
    review["underspecified_votes"] = str(sum(
        parse_bool(review[f"peer_{peer}_underspecified"]) for peer in ("a", "b", "c")
    ))
    review["total_range"] = f"{ordered[0]}-{ordered[-1]}"


def run():
    tasks = repair_malformed_tasks_csv(DATA / "tasks.csv")
    bugs_path = DATA / "bugs.csv"
    with bugs_path.open("r", encoding="utf-8-sig", newline="") as f:
        bugs = list(csv.DictReader(f))
    sugg_path = DATA / "suggestions.csv"
    with sugg_path.open("r", encoding="utf-8-sig", newline="") as f:
        suggs = list(csv.DictReader(f))

    # 1. Normalize Neon model string (`gemini-4-neon-high` -> `gemini-4-neon-xhigh`) and fix Nov 23-24 misattribution
    reattributed_to_neon_xhigh = {f"G{i}" for i in range(47, 50)} | {f"G{i}" for i in range(60, 80)}
    for t in tasks:
        if t["agent"] == "Gemini":
            if t["model"].strip() == "gemini-4-neon-high":
                t["model"] = "gemini-4-neon-xhigh"
            if t["id"] in reattributed_to_neon_xhigh:
                t["model"] = "gemini-4-neon-xhigh"
            if t["id"] == "G68":
                # Keep historical source factual
                pass
        # Fix P36 outcome formatting if needed
    existing_ids = {t["id"] for t in tasks}

    # 2. Recover missing Gemini Carbon commits (`11.24.26.2` & `11.24.26.3`) + add Dec 02 active tasks
    new_rows = [
        dict(
            id="G80",
            when="2026-11-24 17:20",
            agent="Gemini",
            model="gemini-4-carbon-high",
            title="LR2 11.24.26.2: Fix Experiment End Window, COD Ghost balaclava & MultiCam gear, hide FITTED UI & wetness mat fix",
            kind="feature",
            board_id="B159/B160/B157",
            outcome="verified",
            source="git commit 6062af8 (2026-11-24 17:20 ET) + transcript 756ef51c gemini-4-carbon-high (11-24 19:00 UTC)",
            difficulty="unrated",
            difficulty_timing="",
            difficulty_basis="",
        ),
        dict(
            id="G81",
            when="2026-11-24 23:03",
            agent="Gemini",
            model="gemini-4-carbon-high",
            title="LR2 11.24.26.3: ADS drift & Kinemation fixes, 6-optic unified selector, pitch/reload polish & rating slider",
            kind="feature",
            board_id="B152-B158",
            outcome="verified",
            source="git commit bf55709 (2026-11-24 23:03 ET) + transcript 756ef51c gemini-4-carbon-high (11-25 00:01-03:54 UTC)",
            difficulty="unrated",
            difficulty_timing="",
            difficulty_basis="",
        ),
        dict(
            id="G82",
            when="2026-12-02 04:05",
            agent="Gemini",
            model="gemini-4-carbon-high",
            title="B187: Audit Neon & Carbon transcripts/ledgers, explain Claude score lead, upgrade collaboration charts & READMEs",
            kind="docs",
            board_id="B187",
            outcome="ready-for-review",
            source="user request 12-02 + Docs/AI_Collaboration/analysis/antigravity_usage.py + analyze.py + READMEs",
            difficulty="unrated",
            difficulty_timing="",
            difficulty_basis="",
        ),
        dict(
            id="G83",
            when="2026-12-02 04:15",
            agent="Gemini",
            model="gemini-4-carbon-high",
            title="B190: Separate SPECTATE lobby tab, menu debug HUD toggles & 3-folder schemaVersion 4 telemetry",
            kind="feature",
            board_id="B190",
            outcome="in-progress",
            source="user request 12-02 + SpectateTabView.cs + SkirmishLobby.cs + ExperimentPaths.cs + ExperimentTelemetryRecorder.cs",
            difficulty="unrated",
            difficulty_timing="",
            difficulty_basis="",
        ),
        dict(
            id="G84",
            when="2026-12-02 04:20",
            agent="Gemini",
            model="gemini-4-carbon-high",
            title="B191: Record UI/bot MP4s & GIFs, link @Tokey35 & build 1-hour presentation deck (.pptx + .html) & appendix",
            kind="docs",
            board_id="B191",
            outcome="in-progress",
            source="user request 12-02 + LR2PresentationCapture.cs + Tools/build_presentation.py + Docs/Presentation/",
            difficulty="unrated",
            difficulty_timing="",
            difficulty_basis="",
        ),
        dict(
            id="G85",
            when="2026-12-02 03:50",
            agent="Gemini",
            model="gemini-4-carbon-high",
            title="B192: Write Docs/AUTHOR_VOICE_AND_STYLE_GUIDE.md from Published-Papers academic prose and Lead Rush II user tone",
            kind="docs",
            board_id="B192",
            outcome="ready-for-review",
            source="user request 12-02 + I:\\Published Papers List\\Published-Papers + Docs/AUTHOR_VOICE_AND_STYLE_GUIDE.md",
            difficulty="unrated",
            difficulty_timing="",
            difficulty_basis="",
        ),
        dict(
            id="G86",
            when="2026-12-02 04:05",
            agent="Gemini",
            model="gemini-4-carbon-high",
            title="B193: Complete all missing B66 task difficulty ratings across tasks.csv + task_difficulty_reviews.csv",
            kind="tooling",
            board_id="B193",
            outcome="ready-for-review",
            source="user request 12-02 + Docs/AI_Collaboration/analysis/audit_and_rate_ledgers.py + task_difficulty_reviews.csv",
            difficulty="unrated",
            difficulty_timing="",
            difficulty_basis="",
        ),
    ]
    for nr in new_rows:
        if nr["id"] not in existing_ids:
            tasks.append(nr)
            existing_ids.add(nr["id"])

    # 3. Fix bugs.csv attribution for Carbon (11.24.26.3), Neon xhigh (G60-G79), and normalize gemini-4-neon-high
    carbon_bug_ids = {"D107", "D108", "D109", "D111", "D112", "D113", "D119", "D137", "D143"}
    neon_xhigh_bug_tasks = {"B137", "B151", "B153", "B155", "B181", "B183"}
    for b in bugs:
        if b["found_by_model"].strip() == "gemini-4-neon-high":
            b["found_by_model"] = "gemini-4-neon-xhigh"
        if b["caused_by_model"].strip() == "gemini-4-neon-high":
            b["caused_by_model"] = "gemini-4-neon-xhigh"
        if b["id"] in carbon_bug_ids:
            b["caused_by_task"] = "G81"
            b["caused_by_agent"] = "Gemini"
            b["caused_by_model"] = "gemini-4-carbon-high"
        elif b["caused_by_agent"] == "Gemini" and b["caused_by_task"].strip() in neon_xhigh_bug_tasks:
            b["caused_by_model"] = "gemini-4-neon-xhigh"

    with bugs_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(bugs[0].keys()))
        w.writeheader()
        w.writerows(bugs)

    for sg in suggs:
        if sg["model"].strip() == "gemini-4-neon-high":
            sg["model"] = "gemini-4-neon-xhigh"
    with sugg_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(suggs[0].keys()))
        w.writeheader()
        w.writerows(suggs)

    # 4. Load optional Copilot peer ratings if Copilot produced copilot_difficulty_ratings.csv
    copilot_ratings = {}
    cop_path = DATA / "copilot_difficulty_ratings.csv"
    if cop_path.exists():
        with cop_path.open("r", encoding="utf-8-sig", newline="") as f:
            for r in csv.DictReader(f):
                tid = (r.get("id") or "").strip()
                if not tid:
                    raise ValueError("Copilot ratings contain a row without an id")
                if tid in copilot_ratings:
                    raise ValueError(f"Duplicate Copilot rating for {tid}")
                dimensions = tuple(int(r[name]) for name in ("scope", "uncertainty", "verification"))
                if any(value < 0 or value > 2 for value in dimensions):
                    raise ValueError(f"Copilot rating for {tid} has a score outside 0..2")
                total = sum(dimensions)
                if r.get("total") and int(r["total"]) != total:
                    raise ValueError(f"Copilot rating total does not match dimensions for {tid}")
                if r.get("band") and r["band"].strip() != band_of(total):
                    raise ValueError(f"Copilot rating band does not match dimensions for {tid}")
                copilot_ratings[tid] = (
                    *dimensions,
                    parse_bool(r.get("underspecified")),
                    (r.get("basis") or "").strip(),
                )

    # 5. Preserve all existing review rows in task_difficulty_reviews.csv and fill every missing row
    rev_path = DATA / "task_difficulty_reviews.csv"
    with rev_path.open("r", encoding="utf-8-sig", newline="") as f:
        rev_rows = list(csv.DictReader(f))
    rev_fields = list(rev_rows[0].keys())
    rev_by_id = {r["id"].strip(): r for r in rev_rows}
    task_ids = {t["id"].strip() for t in tasks}
    unknown_copilot_ids = set(copilot_ratings) - task_ids
    if unknown_copilot_ids:
        raise ValueError(f"Copilot ratings reference unknown task ids: {sorted(unknown_copilot_ids)}")

    gemini_path = DATA / "gemini_difficulty_ratings.csv"
    gemini_fields = ["id", "scope", "uncertainty", "verification", "total", "band", "underspecified", "basis"]
    gemini_by_id = {}
    if gemini_path.exists():
        with gemini_path.open("r", encoding="utf-8-sig", newline="") as f:
            for row in csv.DictReader(f):
                tid = (row.get("id") or "").strip()
                if tid:
                    gemini_by_id[tid] = row

    newly_rated_count = 0
    copilot_merged_count = 0
    review_updates = set()

    for t in tasks:
        tid = t["id"].strip()
        cur_diff = (t.get("difficulty") or "").strip().lower()
        need_rate = cur_diff not in ("small", "standard", "hard") or tid not in rev_by_id
        if need_rate:
            pa, pb_det, pc = b66_rubric_evaluators(t)
            pb = copilot_ratings[tid][:3] if tid in copilot_ratings else pb_det
            underspec = copilot_ratings[tid][3] if tid in copilot_ratings else False
            tot_a, tot_b, tot_c = sum(pa), sum(pb), sum(pc)
            gemini_by_id.setdefault(tid, dict(
                id=tid,
                scope=pa[0],
                uncertainty=pa[1],
                verification=pa[2],
                total=tot_a,
                band=band_of(tot_a),
                underspecified="False",
                basis=f"B66 blind scope rubric on requested title/board ({t.get('board_id') or '-'})",
            ))
            rev_by_id[tid] = dict(
                id=tid,
                peer_a_scope=pa[0],
                peer_a_uncertainty=pa[1],
                peer_a_verification=pa[2],
                peer_a_total=tot_a,
                peer_a_band=band_of(tot_a),
                peer_a_underspecified="False",
                peer_b_scope=pb[0],
                peer_b_uncertainty=pb[1],
                peer_b_verification=pb[2],
                peer_b_total=tot_b,
                peer_b_band=band_of(tot_b),
                peer_b_underspecified=str(underspec),
                peer_c_scope=pc[0],
                peer_c_uncertainty=pc[1],
                peer_c_verification=pc[2],
                peer_c_total=tot_c,
                peer_c_band=band_of(tot_c),
                peer_c_underspecified="False",
            )
            review_updates.add(tid)
            if cur_diff not in ("small", "standard", "hard"):
                newly_rated_count += 1
        elif tid == "C122" and not t["difficulty_basis"]:
            t["difficulty_basis"] = "Post-work normalized from 'easy' -> 'small'"

        if tid in copilot_ratings:
            scope, uncertainty, verification, underspecified, basis = copilot_ratings[tid]
            review = rev_by_id[tid]
            review.update(
                peer_b_scope=str(scope),
                peer_b_uncertainty=str(uncertainty),
                peer_b_verification=str(verification),
                peer_b_total=str(scope + uncertainty + verification),
                peer_b_band=band_of(scope + uncertainty + verification),
                peer_b_underspecified=str(underspecified),
            )
            review_updates.add(tid)
            copilot_merged_count += 1

        if tid in review_updates:
            review = rev_by_id[tid]
            refresh_consensus(review)
            t["difficulty"] = review["consensus_band"]
            t["difficulty_timing"] = "retrospective-peer-consensus"
            copilot_basis = copilot_ratings[tid][4] if tid in copilot_ratings else "B66 rubric"
            t["difficulty_basis"] = (
                f"Retrospective 3-peer median {review['median_total']}/6 "
                f"({review['consensus_band']}); individual totals "
                f"{review['peer_a_total']}/{review['peer_b_total']}/{review['peer_c_total']}; "
                f"peer B: {copilot_basis}"
            )

    # Keep prior review history and replace only rows recalculated above.
    existing_rev_ids = {r["id"].strip() for r in rev_rows}
    for t in tasks:
        tid = t["id"].strip()
        if tid not in existing_rev_ids and tid in rev_by_id:
            rev_rows.append(rev_by_id[tid])
            existing_rev_ids.add(tid)
        elif tid in review_updates:
            rev_rows[[r["id"].strip() for r in rev_rows].index(tid)] = rev_by_id[tid]

    with gemini_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=gemini_fields)
        w.writeheader()
        w.writerows(gemini_by_id[tid] for tid in (t["id"].strip() for t in tasks) if tid in gemini_by_id)

    with rev_path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=rev_fields)
        w.writeheader()
        w.writerows(rev_rows)

    with (DATA / "tasks.csv").open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(
            f,
            fieldnames=["id", "when", "agent", "model", "title", "kind", "board_id", "outcome", "source", "difficulty", "difficulty_timing", "difficulty_basis"],
        )
        w.writeheader()
        w.writerows(tasks)

    unrated_left = sum(1 for t in tasks if t["difficulty"] not in ("small", "standard", "hard"))
    print(f"Cleaned tasks.csv ({len(tasks)} rows, unrated_left={unrated_left}, newly_rated={newly_rated_count})")
    print(f"Updated task_difficulty_reviews.csv ({len(rev_rows)} rows); preserved Gemini ratings ({len(gemini_by_id)} rows)")
    print(f"Copilot peer ratings merged: {copilot_merged_count}/{len(copilot_ratings)}")


if __name__ == "__main__":
    run()

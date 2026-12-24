"""Acceptance checks for one recorded human match before it may enter the HLI v3 human reference.

usage:  py -3 accept_match.py <match folder> [--plan | --plan1224] [--old] [--json] [--stats]
          <match folder>  the folder that holds Meta_*.json, Ticks_*.csv, Summary_*.csv, Events_*.csv (...)
          --plan   also check the 12-22 recording plan: free for all, 300 s, one of the four maps;
                   notes the gun, and the opponents when they are not 2 TOKEY FIT + 1 HumanLike + 1 Dumb
          --plan1224  (or --plan=1224, --plan 1224) instead of --plan: the 12-24 recording plan: free for all, 360 s, score limit 100, one of the four
                   maps; warns when the gun is not the MK18 for 90 % of the time, the muzzle was not bare, the plain world switch
                   (rules.plainWorld) is off or missing, the big event, the dust simulation or ray tracing was on, and when the
                   opponents are not 2 RESEARCH (HumanLike) + 2 TOKEY FIT (HumanFitted) on VETERAN
          --old    take a schema 5 folder (the old Experiments data); the schema 7 only checks are skipped
          --json   print the result as one JSON object
          --stats  print only the play numbers (used to build ranges_old.json from the old sessions)
exit code: 0 = ACCEPT, 1 = REVIEW (warnings only: a person decides, by cause, never by score), 2 = REJECT.

Reads only. Needs pandas and numpy, nothing from the repo. One core, a few seconds per match.
FAIL = the match is not a valid sample of the task (broken, scripted, wrong settings, not finished, idle).
WARN = the match is valid play but differs from the reference conditions; it must be looked at and the cause written down.
The checks never use an HLI score: taking only matches that score well on the old reference would make the reference
describe the old reference, not the player.
"""
import sys, json, math, glob, os
from pathlib import Path
import numpy as np
import pandas as pd

HERE = Path(__file__).parent
PLAN_MAPS = ("LR2_Deadsector", "LR2_Foundry", "LR2_Saltworks", "LR2_TestRange")
PLAN_SECONDS = 300.0
PLANS = {"1222": {"seconds": PLAN_SECONDS}, "1224": {"seconds": 360.0, "score_limit": 100, "difficulty": 3}}
REF_GATE_DEG = 53.34          # half width of the "enemy in view" gate in all old human matches and benches (aspect 2.39, FOV 90)
REF_SENS = {"mouseSensitivity": 1, "adsSensitivityMult": 0.75, "fov": 90, "invertY": False}
SCRIPT_FLAGS = ("-batchmode", "-lr2inputprobe", "-lr2aimbench", "-lr2menumedia", "-lr2killcammedia", "-lr2fxmedia", "-lr2fxshots",
                "-lr2capturemedia", "-lr2capturepreviews", "-lr2lightshots", "-lr2gifrun", "-lr2qabot", "-lr2robot",
                "-lr2posecheck", "-lr2replaycheck", "-lr2verify", "-lr2demoprobe", "-lr2deathtest", "-lr2gripcheck",
                "-lr2aimtest", "-lr2adswallcheck", "-lr2adswalkcheck", "-lr2extrascheck", "-lr2flipguard",
                "-lr2autoexit", "-lr2duration", "-lr2aimlabcheck", "-lr2presentdrive", "-lr2hudshots",
                "-lr2quickmatch", "-lr2netauto", "-lr2netbot", "-lr2server", "-lr2menuprobe", "-lr2exprun")   # Tools/hli3/data.py _SCRIPTED_FLAGS + the input probe
MENU_BITS = 1 | 2 | 16 | 32 | 64 | 128 | 256 | 512      # order wheel, full map, scoreboard, pause, chat, attachments, cursor free, no focus
NA = ["", "NaN", "nan", "-NaN"]


def read(path, usecols=None):
    with open(path, "r", encoding="utf-8-sig") as fh:
        head = fh.readline().rstrip("\r\n").split(",")
    use = [c for c in usecols if c in head] if usecols else None
    kw = dict(encoding="utf-8-sig", keep_default_na=False, na_values=NA, usecols=use,
              dtype={c: str for c in ("session_id", "run_id", "condition_tag", "display_name") if use is None or c in use})
    try:
        return pd.read_csv(path, engine="pyarrow", **kw)
    except Exception:
        return pd.read_csv(path, low_memory=False, **kw)


def longest_run(mask, t):
    """Longest time span (s) over which mask stays true."""
    if not mask.any():
        return 0.0
    m = np.concatenate([[0], mask.astype(np.int8), [0]])
    d = np.diff(m)
    a, b = np.flatnonzero(d == 1), np.flatnonzero(d == -1) - 1
    return float(np.max(t[b] - t[a]))


def play_stats(meta, ticks, summary):
    """Plain numbers of the human's play from columns that exist in schema 5 and 7 alike."""
    hs = summary[summary["is_human"].astype(int) == 1]
    pid = int(hs["participant_id"].iloc[0])
    a = ticks[ticks["participant_id"] == pid].sort_values("match_time", kind="stable").reset_index(drop=True)
    t = a["match_time"].to_numpy(float)
    dt = np.clip(np.diff(t, prepend=t[0]), 0.0, 0.5)
    alive = a["alive"].to_numpy() == 1
    alive_s = float(dt[alive].sum())
    w = dt * alive
    def share(col):
        return float((w * (a[col].to_numpy() == 1)).sum() / max(alive_s, 1e-9)) if col in a else float("nan")
    # turn speed in 50 ms bins (does not depend on the frame rate)
    yaw, pitch = a["yaw"].to_numpy(float), a["pitch"].to_numpy(float)
    dy = (np.diff(yaw, prepend=yaw[0]) + 180.0) % 360.0 - 180.0
    dp = np.diff(pitch, prepend=pitch[0])
    step = np.hypot(dy, dp) * alive * (np.concatenate([[False], alive[:-1]]))
    b = np.floor(t / 0.05).astype(np.int64)
    turn = np.bincount(b - b.min(), weights=step) / 0.05
    al = np.bincount(b - b.min(), weights=w) / 0.05
    turn = turn[al > 0.9]
    look0 = (a["raw_look_dx"].to_numpy(float) == 0) & (a["raw_look_dy"].to_numpy(float) == 0)
    idle = alive & look0 & (a["speed"].to_numpy(float) < 0.05) & (a["is_firing"].to_numpy() == 0)
    wshare = (pd.Series(w).groupby(a["weapon"].fillna("").astype(str).to_numpy()).sum() / max(alive_s, 1e-9)).sort_values(ascending=False)
    oshare = (pd.Series(w).groupby(a["optic"].fillna("").astype(str).to_numpy()).sum() / max(alive_s, 1e-9)).sort_values(ascending=False)
    h = hs.iloc[0]
    mins = max(alive_s, 1e-9) / 60.0
    return {
        "human_id": pid, "rows": int(len(a)), "alive_s": round(alive_s, 1), "hz": round(len(a) / max(t[-1] - t[0], 1e-9), 1),
        "gap_max_s": round(float(np.max(np.diff(t))) if len(t) > 1 else 0.0, 3),
        "back_steps": int((np.diff(t) < 0).sum()),
        "idle_longest_s": round(longest_run(idle, t), 1),
        "turn_p50": round(float(np.percentile(turn, 50)), 1), "turn_p99": round(float(np.percentile(turn, 99)), 1),
        "ads_share": round(share("is_aiming"), 3), "sprint_share": round(share("is_sprinting"), 3),
        "fire_share": round(share("is_firing"), 3), "crouch_share": round(share("is_crouching"), 3),
        "still_share": round(float((w * (a["speed"].to_numpy(float) < 0.1)).sum() / max(alive_s, 1e-9)), 3),
        "shots_pm": round(float(h["shots"]) / mins, 1), "kills_pm": round(float(h["kills"]) / mins, 2),
        "deaths_pm": round(float(h["deaths"]) / mins, 2),
        "acc": round(float(h["hits"]) / max(float(h["shots"]), 1.0), 3),
        "shots": int(h["shots"]), "kills": int(h["kills"]), "deaths": int(h["deaths"]),
        "weapon_main": str(wshare.index[0]), "weapon_main_share": round(float(wshare.iloc[0]), 3),
        "optic_main": str(oshare.index[0]), "optic_main_share": round(float(oshare.iloc[0]), 3),
    }


RANGE_KEYS = ("turn_p50", "turn_p99", "ads_share", "sprint_share", "fire_share", "still_share", "shots_pm", "acc")


def gate_half_width(fov, aspect):
    """The recorder's 'enemy in view' half width: FOV setting is horizontal at 16:9; clamp 35..75 deg."""
    v = math.atan(math.tan(math.radians(fov / 2.0)) * 9.0 / 16.0)
    return float(np.clip(math.degrees(math.atan(math.tan(v) * aspect)), 35.0, 75.0))


def check_plan_1224(meta, st, ticks, F, W, OK):
    """The parts of the 12-24 plan that the 12-22 plan does not have: score limit, gun, muzzle, plain world, opponents."""
    P = PLANS["1224"]
    rules = meta.get("rules") or {}
    if rules.get("scoreLimit") != P["score_limit"]:
        W(f"score limit {rules.get('scoreLimit')}, plan says {P['score_limit']}")
    gun = f"{st['weapon_main']} for {100 * st['weapon_main_share']:.0f} % of the alive time, {st['optic_main']} for {100 * st['optic_main_share']:.0f} %"
    mk18 = "mk18" in st["weapon_main"].lower() and st["weapon_main_share"] >= 0.9
    st["gunplay_reference"] = bool(mk18)
    if not mk18:
        W(f"the gun is not the MK18 for 90 % of the time: {gun}")
    else:
        OK(f"one gun: {gun}")
    if "holo" not in st["optic_main"].lower() or st["optic_main_share"] < 0.9:
        W(f"the sight is not the holographic one for 90 % of the time: {gun}")
    # muzzle: what the queue asked for, what the soldier started with, and what was on the MK18 while it was in the hands
    asked = (rules.get("experimentMatch") or {}).get("playerMuzzle")
    human = next((x for x in meta.get("actors") or [] if x.get("isHuman")), {})
    share = 0.0
    if "is_suppressed" in ticks:
        a = ticks[ticks["participant_id"] == st["human_id"]].sort_values("match_time", kind="stable")
        t = a["match_time"].to_numpy(float)
        dt = np.clip(np.diff(t, prepend=t[:1]), 0.0, 0.5)              # weighted by time, as the other shares are
        held = (a["alive"].to_numpy() == 1) & a["weapon"].fillna("").astype(str).str.lower().str.contains("mk18").to_numpy()
        on = pd.to_numeric(a["is_suppressed"], errors="coerce").to_numpy(float)
        if held.any() and np.isnan(on[held]).all():
            W("is_suppressed cannot be read: the muzzle during the match cannot be checked")
        if dt[held].sum() > 0:
            share = float(dt[held & (on == 1)].sum() / dt[held].sum())
    if asked not in (None, 0) or human.get("suppressed") or share > 0.02:
        W(f"the muzzle was not bare (queue playerMuzzle {asked}, suppressed at the start {human.get('suppressed')}, "
          f"suppressed for {100 * share:.0f} % of the MK18 time)")
    else:
        OK("bare muzzle")
    plain = rules.get("plainWorld")
    if plain is None:
        W("rules.plainWorld is missing: the plain world switch of the queue cannot be checked")
    elif plain is not True:
        W(f"the plain world switch was off (rules.plainWorld {plain})")
    else:
        OK("plain world")
    switches = (meta.get("gunplayFlags") or {}).get("switches") or {}
    for k, name in (("LR2Levolution.Enabled", "the big event"), ("LR2DustSim.Enabled", "the dust simulation")):
        if switches.get(k):
            W(f"{name} was on (gunplayFlags.switches {k})")
    if (meta.get("graphics") or {}).get("rayTracing"):
        W("ray tracing was on (graphics.rayTracing)")
    bots = [x for x in meta.get("actors") or [] if not x.get("isHuman")]
    kinds = sorted(f"{x.get('archetype')}/{x.get('subtype')}" for x in bots)
    st["opponents"] = sorted(str(x.get("subtype") or x.get("archetype")) for x in bots)
    tiers = sorted({str(x.get("tier")) for x in bots})
    want = sorted(["HumanLike/Research"] * 2 + ["HumanFitted/TokeyFit"] * 2)
    if kinds != want:
        W(f"opponents {kinds}: the plan has 2 RESEARCH (HumanLike) + 2 TOKEY FIT (HumanFitted); note it beside the match")
    else:
        OK("opponents 2 RESEARCH + 2 TOKEY FIT")
    if tiers != [str(P["difficulty"])] or any(x.get("adaptive") for x in bots):
        W(f"opponent difficulty {tiers}{' adaptive' if any(x.get('adaptive') for x in bots) else ''}, plan says VETERAN ({P['difficulty']})")


def check(folder, plan=False, old=False):
    """plan: False = no plan check, True or "1222" = the 12-22 plan, "1224" = the 12-24 plan."""
    plan = "1224" if plan == "1224" else ("1222" if plan else False)
    seconds = PLANS[plan]["seconds"] if plan else PLAN_SECONDS
    folder = Path(folder)
    out = {"folder": str(folder), "fail": [], "warn": [], "ok": [], "info": {}}
    F, W, OK = out["fail"].append, out["warn"].append, out["ok"].append
    metas = sorted(folder.glob("Meta_*.json"))
    if len(metas) != 1:
        F(f"{len(metas)} Meta files in the folder (need exactly 1)")
        return out, None
    mf = metas[0]
    tag = mf.stem[len("Meta_"):]
    try:
        meta = json.load(open(mf, encoding="utf-8-sig"))
    except Exception as ex:
        F(f"Meta cannot be read: {ex}")
        return out, None
    ver = meta.get("schemaVersion")
    out["info"].update(schema=ver, scene=meta.get("scene"), mode=meta.get("mode"), build=meta.get("buildVersion"),
                       started=meta.get("startedUtc"), duration=meta.get("durationSeconds"))
    # ---- 1 the files
    if ver != 7 and not (old and ver == 5):
        F(f"schema {ver}: the reference takes schema 7 (use --old for the schema 5 sessions)")
    else:
        OK(f"schema {ver}")
    if folder.name.endswith("_unfinished") or folder.parent.name.endswith("_unfinished"):
        F("folder name ends in _unfinished")
    if list(folder.glob("*.part")):
        F("a .part file is left: a file of the match was not finished")
    kinds = ["Ticks", "Events", "Flicks", "Recoil", "Summary"] + ([] if ver != 7 else ["Input", "Keys", "Mouse"])
    paths = {k: folder / (meta.get("ticksFile") if k == "Ticks" and meta.get("ticksFile") else f"{k}_{tag}.csv") for k in kinds}
    for k, p in paths.items():
        if not p.exists() or p.stat().st_size == 0:
            F(f"{k} file missing or empty ({p.name})")
    if out["fail"]:
        return out, None
    if ver == 7:
        if meta.get("completed") is not True:
            F(f"Meta.completed is {meta.get('completed')!r} (endReason {meta.get('endReason')!r})")
        if meta.get("saveErrors"):
            F(f"saveErrors: {meta['saveErrors']}")
        run = meta.get("run") or {}
        cl = " ".join(map(str, meta.get("commandLine") or [])).lower().replace('"', " ").split()
        flags = [w for w in cl if w.startswith("-lr2") or w == "-batchmode"]
        if run.get("automationReason") or any(f in cl for f in SCRIPT_FLAGS):
            F(f"scripted run (automationReason {run.get('automationReason')!r}, flags {flags})")
        elif run.get("plainLaunch") is False or flags:
            W(f"not a plain launch (flags {flags}): -lr2 flags can switch looks and effects off")
        else:
            OK("plain launch, no automation")
        b = meta.get("build") or {}
        if b.get("dirty") or b.get("stampMatchesRunningCode") is False:
            W(f"build not clean (dirty {b.get('dirty')}, stamp matches code {b.get('stampMatchesRunningCode')}): the code that ran is not one commit")
        out["info"].update(commit=str(b.get("commit"))[:10], botProfileSha=str((meta.get("botProfile") or {}).get("sha256"))[:12])
        files = meta.get("files") or {}
        for k in ("Ticks", "Events", "Input", "Keys", "Mouse"):
            if k in files and k in paths:
                with open(paths[k], "rb") as fh:
                    n = sum(buf.count(b"\n") for buf in iter(lambda: fh.read(1 << 22), b"")) - 1
                if abs(n - int(files[k])) > 1:
                    F(f"{k}: {n} rows in the file, Meta.files says {files[k]}")
    # ---- 2 the tables
    summary = read(paths["Summary"])
    humans = summary[summary["is_human"].astype(int) == 1]
    if len(humans) != 1:
        F(f"{len(humans)} human actors in Summary (need exactly 1)")
        return out, None
    cols = ["match_time", "participant_id", "alive", "yaw", "pitch", "raw_look_dx", "raw_look_dy", "speed", "is_sprinting", "is_crouching",
            "is_aiming", "is_firing", "weapon", "optic", "ui_overlay_mask", "frame_dt_ms", "fov_deg", "is_suppressed"]
    ticks = read(paths["Ticks"], cols)
    st = play_stats(meta, ticks, summary)
    out["stats"] = st
    dur = float(meta.get("durationSeconds") or 0)
    # ---- 3 a whole match, played
    if meta.get("mode") != "FreeForAll":
        (F if plan else W)(f"mode {meta.get('mode')} (the reference is free for all)")
    if dur < 170:
        F(f"match lasted {dur:.0f} s: under 170 s gives one short segment")
    if st["alive_s"] < 120:
        F(f"human alive {st['alive_s']:.0f} s (needs 120)")
    elif st["alive_s"] < 0.5 * dur:
        W(f"human alive only {st['alive_s']:.0f} s of {dur:.0f}")
    else:
        OK(f"alive {st['alive_s']:.0f} s of {dur:.0f}")
    if st["shots"] < 50:
        F(f"only {st['shots']} shots: not a played match")
    if st["kills"] + st["deaths"] < 3:
        F(f"{st['kills']} kills and {st['deaths']} deaths: no fight took place")
    if st["sprint_share"] == 0:
        W("never sprinted (the idle-like 12-18 team match looked like this)")
    if st["idle_longest_s"] > 15:
        F(f"hands off for {st['idle_longest_s']:.0f} s in one stretch while alive (no look, no move, no shot)")
    elif st["idle_longest_s"] > 6:
        W(f"hands off for {st['idle_longest_s']:.0f} s in one stretch while alive")
    # ---- 4 the log itself
    if st["back_steps"]:
        F(f"match_time runs backwards {st['back_steps']} times")
    if st["gap_max_s"] > 1.0:
        F(f"a hole of {st['gap_max_s']:.2f} s in the human's rows")
    elif st["gap_max_s"] > 0.4:
        W(f"a hitch of {st['gap_max_s']:.2f} s")
    fd = meta.get("frameDelivery") or {}
    hz = float(meta.get("measuredSampleHz") or st["hz"])
    if hz < 60:
        F(f"{hz:.0f} Hz: below 60 the flick and press measures are not comparable")
    elif hz < 90:
        W(f"{hz:.0f} Hz (the reference sessions ran at 93-165 Hz; the 12-18 Skirmish matches at 53-92)")
    else:
        OK(f"{hz:.0f} Hz")
    if fd.get("p99FrameMs") and float(fd["p99FrameMs"]) > 25:
        W(f"p99 frame time {fd['p99FrameMs']} ms")
    slow = float(fd.get("slowFrames33ms") or 0) / max(float(fd.get("frameCount") or 1), 1)
    if slow > 0.005:
        W(f"{100 * slow:.2f} % of frames slower than 33 ms")
    # ---- 5 same hand, same settings
    ins = meta.get("inputSettings") or {}
    bad = {k: ins.get(k) for k, v in REF_SENS.items() if ins.get(k) != v}
    if bad:
        F(f"input settings differ from every reference match (sensitivity 1, ADS 0.75, FOV 90): {bad}")
    else:
        OK("sensitivity 1 / ADS 0.75 / FOV 90")
    if ver == 7:
        inp = meta.get("input") or {}
        for k in ("toggleAim", "toggleSprint", "autoSprint"):
            if inp.get(k):
                W(f"{k} is on (was off in the reference): hold and press measures change")
        if meta.get("settingsChanged"):
            ch = [str(c.get("name", c)) if isinstance(c, dict) else str(c) for c in meta["settingsChanged"]]
            (F if any(("sens" in c.lower() or "fieldofview" in c.lower()) for c in ch) else W)(f"settings changed during the match: {ch[:6]}")
        if float(meta.get("pausedSeconds") or 0) > 0 or int(meta.get("pauseCount") or 0) > 0:
            W(f"paused {meta.get('pauseCount')} times, {meta.get('pausedSeconds')} s")
        ev = read(paths["Events"], ["event_type", "actor_id", "match_time"])
        nfl = int((ev["event_type"] == "FOCUS_LOST").sum())
        if nfl:
            W(f"window lost focus {nfl} times")
        if "ui_overlay_mask" in ticks:
            a = ticks[(ticks["participant_id"] == st["human_id"]) & (ticks["alive"] == 1)]
            menu = float(((a["ui_overlay_mask"].fillna(0).astype(np.int64) & MENU_BITS) != 0).mean())
            st["menu_share"] = round(menu, 4)
            if menu > 0.03:
                W(f"{100 * menu:.1f} % of alive frames with a menu, map, scoreboard or free cursor")
        disp = meta.get("display") or {}
        if disp.get("aspect"):
            g = gate_half_width(float(ins.get("fov") or 90), float(disp["aspect"]))
            st["gate_half_width_deg"] = round(g, 2)
            if abs(g - REF_GATE_DEG) > 1.0:
                W(f"window aspect {float(disp['aspect']):.2f} gives an 'enemy in view' gate of {g:.1f} deg, the reference had {REF_GATE_DEG}: "
                  "visible/roam/combat measures shift; record in the same window shape or recompute the gate offline")
            else:
                OK(f"view gate {g:.1f} deg")
        gfx = meta.get("graphics") or {}
        if int(gfx.get("frameGen") or 1) > 1 or gfx.get("frameWarp"):
            W(f"frame generation {gfx.get('frameGen')} / warp {gfx.get('frameWarp')}: shown and simulated frames differ")
        mrate = float((meta.get("files") or {}).get("Mouse", 0)) / max(float(meta.get("realSeconds") or dur), 1e-9)
        st["mouse_reports_per_s"] = round(mrate, 0)
        if mrate < 50:
            W(f"only {mrate:.0f} mouse reports per second: the hand hardly moved or the Mouse file is thin")
    # ---- 6 the recording plan
    if plan:
        if meta.get("scene") not in PLAN_MAPS:
            F(f"map {meta.get('scene')} is not one of the four")
        lim = (meta.get("rules") or {}).get("timeLimitSeconds")
        if lim is None:
            W(f"Meta has no time limit (rules.timeLimitSeconds), plan says {seconds:.0f} s")
        elif abs(float(lim) - seconds) > 1:
            F(f"time limit {lim} s, plan says {seconds:.0f}")
        if dur < seconds - 15:
            W(f"ended after {dur:.0f} s (endReason {meta.get('endReason')!r}): a score-limit end cuts the last segment short")
    if plan == "1224":
        check_plan_1224(meta, st, ticks, F, W, OK)
    if plan == "1222":
        # the player uses several guns (their words, 12-22 15:15): valid play, but only MK18 parts can join the gunplay reference
        gun = f"{st['weapon_main']} for {100 * st['weapon_main_share']:.0f} % of the alive time, {st['optic_main']} for {100 * st['optic_main_share']:.0f} %"
        mk18 = "mk18" in st["weapon_main"].lower() and st["weapon_main_share"] >= 0.9
        st["gunplay_reference"] = bool(mk18)
        if st["weapon_main_share"] < 0.85:
            W(f"several guns in one match: {gun}; split by gun before any gunplay measure")
        else:
            OK(f"one gun: {gun}" + ("" if mk18 else "; not for the MK18 gunplay reference"))
        bots = summary[summary["is_human"].astype(int) == 0]
        if ver == 7 and meta.get("actors"):
            kinds_ = sorted(str(x.get("subtype") or x.get("archetype")) for x in meta["actors"] if not x.get("isHuman"))
        else:
            kinds_ = sorted(bots["archetype"].astype(str))
        fit = sum(k in ("TokeyFit", "HumanFitted") for k in kinds_)
        hl = sum(k == "HumanLike" for k in kinds_)
        du = sum(k.startswith("Dumb") for k in kinds_)
        st["opponents"] = kinds_
        if (fit, hl, du, len(kinds_)) != (2, 1, 1, 4):
            W(f"opponents {kinds_}: the plan had 2 TOKEY FIT + 1 HumanLike (RESEARCH) + 1 Dumb; note it beside the match")
        else:
            OK("opponents 2 TOKEY FIT + 1 HumanLike + 1 Dumb")
    # ---- 7 is it the same kind of play? (old ranges; warn only)
    rp = HERE / "ranges_old.json"
    if rp.exists():
        R = json.load(open(rp))
        outside = []
        for k in RANGE_KEYS:
            lo, hi = R[k]["min"], R[k]["max"]
            pad = 0.5 * (hi - lo)
            if not (lo - pad <= st[k] <= hi + pad):
                outside.append(f"{k} {st[k]} (old matches {lo}..{hi})")
        if outside:
            W("play numbers far outside the 36 old matches: " + "; ".join(outside))
        else:
            OK("play numbers inside the widened range of the 36 old matches")
    return out, st


def main():
    argv = sys.argv[1:]
    for i in range(len(argv) - 1, 0, -1):          # "--plan 1224" is the 12-24 plan, not the 12-22 plan and a folder "1224"
        if argv[i - 1] == "--plan" and argv[i] in PLANS:
            argv[i - 1:i + 1] = ["--plan=" + argv[i]]
    args = [a for a in argv if not a.startswith("--")]
    opts = {a for a in argv if a.startswith("--")}
    known = {"--plan", "--plan1222", "--plan=1222", "--plan1224", "--plan=1224"}
    if not args or any(o.startswith("--plan") and o not in known for o in opts):
        print(__doc__)
        sys.exit(2)
    plan = "1224" if opts & {"--plan1224", "--plan=1224"} else bool(opts & {"--plan", "--plan1222", "--plan=1222"})
    out, st = check(args[0], plan=plan, old="--old" in opts)
    verdict = "REJECT" if out["fail"] else ("REVIEW" if out["warn"] else "ACCEPT")
    out["verdict"] = verdict
    if "--stats" in opts:
        print(json.dumps({"folder": out["folder"], **out["info"], **(st or {})}, default=str))
    elif "--json" in opts:
        print(json.dumps(out, default=str))
    else:
        print(f"{verdict}  {out['folder']}")
        print("  " + ", ".join(f"{k}={v}" for k, v in out["info"].items()))
        if st:
            print("  " + ", ".join(f"{k}={v}" for k, v in st.items()))
        for x in out["fail"]:
            print("  FAIL  " + x)
        for x in out["warn"]:
            print("  WARN  " + x)
        for x in out["ok"]:
            print("  ok    " + x)
    sys.exit(2 if out["fail"] else (1 if out["warn"] else 0))


if __name__ == "__main__":
    main()

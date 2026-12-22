"""Gunplay and movement by range: where the crosshair sits on the body, how long the trigger is held (taps vs sprays),
the gap between clicks, ADS, and which movement keys are held relative to the view. Player session vs bench bots.

    cd Tools && py -3 -m hli3.by_range --bench v3i03 v3i04            # writes Docs/Research/HLI_v3/BY_RANGE.md

Definitions
- press: the Fire key going down and up when the match has Keys rows (schema 7 human), else one continuous run of the
  trigger state (ticks `is_firing`, ~150 Hz, OR-ed between samples); either way it fired a round.
  A tap is a press held < 0.25 s. Range = dist_m of the press's first SHOT. Gap = release -> next press (same life).
- aim height: Recoil row err_pitch_deg (+ = crosshair above the chest) at shot_idx 1, as metres at the shot's range.
- hit height: HIT pos_y minus the victim's feet at the nearest tick (standing victims only).
- look-vs-run: |velocity heading - view yaw| while moving > 1.5 m/s with no enemy in view; keys = raw WASD.
"""
from __future__ import annotations

import argparse
import math
import sys
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from hli3 import data as D  # noqa: E402
from hli3 import presses as PR  # noqa: E402

BANDS = [(0, 8, "0-8 m"), (8, 15, "8-15 m"), (15, 25, "15-25 m"), (25, 40, "25-40 m"), (40, 999, "40+ m")]
TAP_S = 0.25
OUT = D.ROOT / "Docs" / "Research" / "HLI_v3" / "BY_RANGE.md"


def _w180(x):
    return (x + 180.0) % 360.0 - 180.0


def collect(ms: list[D.Match], groups: set[str]) -> dict[str, pd.DataFrame]:
    P, A, H, M = [], [], [], []
    for m in ms:
        raw = D.load_raw(m)
        at = D.actor_table(raw).set_index("actor_id")
        grp = lambda aid: str(at.loc[aid]["group"]) if aid in at.index else "?"
        t, ev, rc = raw["ticks"], raw["events"].copy(), raw["recoil"].copy()
        for c in ("match_time", "dist_m", "pos_y"):
            ev[c] = pd.to_numeric(ev[c], errors="coerce")
        for c in ("actor_id", "target_id"):
            ev[c] = pd.to_numeric(ev[c], errors="coerce").fillna(-1).astype(int)
        sh = ev[ev.event_type == "SHOT"]
        ticks = {aid: a.sort_values("match_time") for aid, a in t.groupby("participant_id")}
        for aid, a in ticks.items():
            g = grp(aid)
            if g not in groups:
                continue
            tt = a.match_time.to_numpy(float)
            alive = a.alive.to_numpy() == 1
            spd_t = a.speed.to_numpy(float)
            cr_t = (a.is_crouching.to_numpy() == 1) | (a.is_proning.to_numpy() == 1)
            sa = sh[sh.actor_id == aid].sort_values("match_time")
            # one press table per match and soldier (presses.py): the Fire key when recorded, else the ticks
            for r in PR.press_table(a, sa, D.actor_keys(raw, int(aid))).itertuples():
                i = min(int(np.searchsorted(tt, r.t0 - 1e-4)), len(tt) - 1)
                P.append((m.source, g, aid, r.t0, r.hold, r.shots, r.dist, r.ads, r.gap, r.next_gap, spd_t[i], bool(cr_t[i])))
            # look vs run, keys
            mv = alive & (a.has_visible_enemy.to_numpy() == 0) & (a.speed.to_numpy(float) > 1.5)
            if mv.any():
                lm = np.abs(_w180(np.degrees(np.arctan2(a.vel_x.to_numpy(float), a.vel_z.to_numpy(float))) - a.yaw.to_numpy(float)))
                kx, ky = np.rint(a.raw_wasd_x.to_numpy(float)).astype(int), np.rint(a.raw_wasd_y.to_numpy(float)).astype(int)
                spr = a.is_sprinting.to_numpy() == 1
                for i in np.flatnonzero(mv):
                    M.append((g, bool(spr[i]), lm[i], ky[i], kx[i]))
        # hits: height above the victim's feet (standing victims)
        for r in ev[ev.event_type == "HIT"].itertuples():
            v = ticks.get(r.target_id)
            g = grp(r.actor_id)
            if v is None or g not in groups or not np.isfinite(r.dist_m):
                continue
            i = int(np.clip(np.searchsorted(v.match_time.to_numpy(), r.match_time), 0, len(v) - 1))
            if int(v.is_crouching.iloc[i]) == 1 or int(v.is_proning.iloc[i]) == 1:
                continue
            H.append((g, r.dist_m, r.pos_y - float(v.pos_y.iloc[i]), str(r.zone)))
        # crosshair height vs chest at the first shot of each burst (Recoil rows carry the shot's range)
        for c in ("actor_id", "shot_idx"):
            rc[c] = pd.to_numeric(rc[c], errors="coerce").fillna(-1).astype(int)
        for c in ("err_pitch_deg", "dist_m"):
            rc[c] = pd.to_numeric(rc[c], errors="coerce")
        for aid, ra in rc.groupby("actor_id"):
            g = grp(aid)
            if g not in groups:
                continue
            dd, ee, fi = ra.dist_m.to_numpy(float), ra.err_pitch_deg.to_numpy(float), ra.shot_idx.to_numpy() == 1
            ok = np.isfinite(dd) & np.isfinite(ee) & (dd > 0.5) & (np.abs(ee) < 20)
            for k in np.flatnonzero(ok):
                A.append((g, dd[k], dd[k] * math.tan(math.radians(ee[k])), bool(fi[k])))
    # next_gap = release -> next press of the same player, taken per match: a session's matches all start at 0 s
    Pf = pd.DataFrame(P, columns=["src", "group", "aid", "t0", "hold", "shots", "dist", "ads", "gap", "next_gap",
                                  "spd", "crouch"])
    return {
        "press": Pf,
        "aim": pd.DataFrame(A, columns=["group", "dist", "v", "first"]),
        "hit": pd.DataFrame(H, columns=["group", "dist", "h", "zone"]),
        "move": pd.DataFrame(M, columns=["group", "sprint", "lm", "ky", "kx"]),
    }


def _band(df, lo, hi):
    return df[(df.dist >= lo) & (df.dist < hi)]


def tables(name: str, C: dict[str, pd.DataFrame], group: str) -> list[str]:
    out = [f"### {name}", ""]
    P = C["press"][C["press"].group == group]
    Aa = C["aim"][C["aim"].group == group]
    Hh = C["hit"][C["hit"].group == group]
    out += ["| Range | Presses | Taps (< 0.25 s) | Median hold | Tap hold | Spray hold | Rounds / press | Sprays 8+ | "
            "Gap after a tap | ADS | Moving at press | Crouched | Crosshair vs chest, 1st shot | Hit height | Leg hits |",
            "|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|"]
    for lo, hi, bn in BANDS:
        b, a, h = _band(P, lo, hi), _band(Aa, lo, hi), _band(Hh, lo, hi)
        if len(b) < 8 and len(h) < 8:
            continue
        tap = b.hold < TAP_S
        gt = b.next_gap[tap]
        gt = gt[(gt > 0) & (gt < 1.5)]
        a1 = a[a["first"]]
        out.append(
            f"| {bn} | {len(b)} | {tap.mean():.0%} | {b.hold.median():.2f} s | "
            f"{b.hold[tap].median() * 1000:.0f} ms | {b.hold[~tap].median():.2f} s | {b.shots.mean():.1f} | "
            f"{(b.shots >= 8).mean():.0%} | {gt.median() * 1000 if len(gt) else float('nan'):.0f} ms | {b.ads.mean():.0%} | "
            f"{(b.spd > 1.0).mean():.0%} | {b.crouch.mean():.0%} | "
            f"{a1.v.median():+.2f} m | {h.h.median():.2f} m | {(h.zone == 'Leg').mean():.0%} |")
    Mv = C["move"][C["move"].group == group]
    if len(Mv):
        out += ["", "| Moving, no enemy in view | Share | Look vs run (median) | W | W+A/W+D | A or D | S / S+A/D |", "|---|---|---|---|---|---|---|"]
        for lab, S in (("sprinting", Mv[Mv.sprint]), ("walking", Mv[~Mv.sprint])):
            if not len(S):
                continue
            w = ((S.ky == 1) & (S.kx == 0)).mean()
            dg = ((S.ky == 1) & (S.kx != 0)).mean()
            sd = ((S.ky == 0) & (S.kx != 0)).mean()
            bk = (S.ky == -1).mean()
            out.append(f"| {lab} | {len(S) / len(Mv):.0%} | {np.median(S.lm):.0f}° | {w:.0%} | {dg:.0%} | {sd:.0%} | {bk:.0%} |")
    return out + [""]


def main(argv=None):
    ap = argparse.ArgumentParser()
    ap.add_argument("--human", default="2aiA")
    ap.add_argument("--bench", nargs="*", default=[])
    ap.add_argument("--group", default="HumanFitted")
    ap.add_argument("--out", default=str(OUT))
    a = ap.parse_args(argv)
    lines = ["# Gunplay and movement by range", "",
             "Generated by `Tools/hli3/by_range.py` (definitions in its header). Player session "
             f"`{a.human}` vs the TOKEY FIT bots (`{a.group}`) of each bench. See HLI_V3_METHOD.md, \"Gunplay and movement by range\".", ""]
    C = collect(D.discover_human(a.human), {"Human"})
    lines += tables(f"Player ({a.human})", C, "Human")
    for tag in a.bench:
        C = collect(D.discover_bench(D.ROOT / "Logs" / f"LR2_HLI3_Tel_{tag}", tag), {a.group})
        lines += tables(f"Bench {tag}: {a.group}", C, a.group)
    Path(a.out).write_text("\n".join(lines), encoding="utf-8", newline="\n")
    print("\n".join(lines))


if __name__ == "__main__":
    main()

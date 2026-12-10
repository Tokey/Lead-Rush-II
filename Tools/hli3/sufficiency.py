"""How much play does a playstyle profile need? (user 12-10: "it needs to get enough data too")

Learning curve on the player's own matches: build the reference (and its calibration) from k random matches, score the
held-out matches, repeat. Reports, per k and per minutes of play, the held-out PSI (this-player score, kappa = 0) and
HLI v3 segment score (kappa = 1). A profile has "enough data" when held-out PSI stops rising and its spread is small.

    py -3 -m hli3.sufficiency [--draws 6]        (run from Tools/)
Writes Docs/Research/HLI_v3/sufficiency.json.
"""

from __future__ import annotations

import argparse
import glob
import json
import pickle

import numpy as np

from . import data as D
from . import score as S


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--draws", type=int, default=6)
    a = ap.parse_args()
    cal = pickle.load(open(sorted(glob.glob(str(D.ROOT / "Logs" / "HLI3_cache" / "calibration_*_f1.pkl")))[-1], "rb"))
    H, cols = cal["H"], cal["fc"]
    matches = np.array(sorted(H["match"].unique()))
    mins_per_match = H.groupby("match")["alive_s"].sum() / 60.0
    rng = np.random.default_rng(12)
    out = []
    for k in (2, 3, 4, 6, 8, 10, 12, 16, 20, 24):
        if k >= len(matches):
            continue
        psi, hli, mins = [], [], []
        for _ in range(a.draws):
            tr_m = rng.choice(matches, size=k, replace=False)
            tr, te = H[H["match"].isin(tr_m)], H[~H["match"].isin(tr_m)]
            mins.append(float(mins_per_match[tr_m].sum()))
            for kap, sink in ((0.0, psi), (1.0, hli)):
                c = S.calibrate(tr, cols, kap) if k >= 3 else S.Calibration(kap, S.conformal_scale(tr, cols, kap) * 0 + 1.0, {})
                ref = S.fit_calibrated(tr, cols, c)
                sc = S.score_segments(ref, te, c.q90 or None)
                sink.append(float(sc["HLI_seg"].mean()))
        row = {"k_matches": k, "alive_minutes_mean": round(float(np.mean(mins)), 1),
               "psi_heldout_mean": round(float(np.mean(psi)), 2), "psi_heldout_sd": round(float(np.std(psi)), 2),
               "hli_heldout_mean": round(float(np.mean(hli)), 2), "hli_heldout_sd": round(float(np.std(hli)), 2)}
        out.append(row)
        print(row, flush=True)
    res = {"calibration": cal["key"], "draws": a.draws, "curve": out,
           "note": "held-out segment scores (no classifier term); reference and calibration built from k random matches"}
    p = D.ROOT / "Docs" / "Research" / "HLI_v3" / "sufficiency.json"
    p.write_text(json.dumps(res, indent=1), encoding="utf-8")
    print(f"wrote {p}")


if __name__ == "__main__":
    main()

"""Which biomech measures trip the gate (|z| > 3) in which bench segments. Usage: python Tools/hli3/gate_trips.py <tag> [<tag> ...]"""
import sys, collections
import numpy as np
sys.path.insert(0, str(__import__("pathlib").Path(__file__).resolve().parents[1]))
import hli3_eval as E
from hli3 import data as D, features as F, score as S
cal = E.get_calibration(verbose=False)
ref = cal["ref1"]
bio = [f for f in ref.spec.index[ref.spec["category"] == "biomech"]]
tot = collections.Counter()
for tag in sys.argv[1:]:
    ms = D.discover_bench(D.ROOT / "Logs" / f"LR2_HLI3_Tel_{tag}", tag)
    df = F.extract(ms, verbose=False)
    G = df[df["group"] == "HumanFitted"]
    sc = S.score_segments(ref, G, cal["cal1"].q90)
    for (idx, r), (_, g) in zip(sc.iterrows(), G.iterrows()):
        over = [(f, r["z_" + f]) for f in bio if "z_" + f in r and np.isfinite(r["z_" + f]) and abs(r["z_" + f]) > 3]
        if over or r["HLI_seg"] < 90:
            who = " ".join(f"{f}:{z:+.1f}({g[f]:.3g})" for f, z in sorted(over, key=lambda x: -abs(x[1])))
            print(f"{tag} {str(g.get('scene', ''))[-12:]:12s} seg {r['HLI_seg']:5.1f} gate {r['gate']:.2f} | {who}")
        for f, z in over: tot[f] += 1
print("gate trips per measure:", dict(tot.most_common()))

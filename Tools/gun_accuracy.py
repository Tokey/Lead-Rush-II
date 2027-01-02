"""Time to kill per gun with the player's own accuracy (user 12-22: "Take my accuracy into ttk calculation too so they feel different, but my perf
stays relatively similar with all guns").

    py -3 -X utf8 Tools/gun_accuracy.py ["<folder of experiment logs>"]

Read from the player's match logs: hits per round, time between two rounds, hit zones and hit distances for each gun. Read from the weapon assets:
damage steps, magazine, fire rate. Then 40 000 fights per gun are drawn: every round hits with the player's chance for that gun, in a zone and at a
distance drawn from the player's hits, until 100 health and 50 armour are gone; an empty magazine costs the reload. The accuracy of a gun is taken
relative to the MK18 over all days, where the newest day counts twice. The held out matches of the sitting of 12-22 are not read.
"""
import collections, csv, datetime as dt, glob, os, re, sys
from pathlib import Path
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
LOGS = sys.argv[1] if len(sys.argv) > 1 else r"H:/Unity Projects/Builds/Lead Rush 2/Data/Logs/Experiments"
HELD = {("7_Tokey_EWTx", 3), ("7_Tokey_EWTx", 5), ("7_Tokey_EWTx", 8), ("7_Tokey_EWTx", 9)}
GUNS = {"MK18": "Mk18", "AK-12": "AK12", "AK-74N": "AK74N", "FAL": "FAL", "SVD": "SVD"}
NAME = {**{g: g for g in GUNS}, **{f"LR2_{a}(Clone)": g for g, a in GUNS.items()}}
ZONE = {"Head": 1.5, "Neck": 1.2, "UpperTorso": 1.1, "LowerTorso": 1.0, "Arm": .9, "Leg": .9}
FULL, FIGHTS, RELOAD, MIN_SHOTS = 150.0, 40000, 2.7, 150


def asset(a):
    t = (ROOT / f"Assets/LR2/Data/Weapons/WD_{a}.asset").read_text(encoding="utf-8")
    steps = list(zip(map(float, re.findall(r"maxDistance: ([\d.]+)", t)), map(float, re.findall(r"  damage: ([\d.]+)", t))))
    return steps, int(re.search(r"magazineSize: (\d+)", t)[1])


def read():
    c = collections.defaultdict(lambda: {"shot": 0, "zone": collections.Counter(), "dist": [], "gap": []})
    for f in glob.glob(LOGS + "/*/match_*/Events_*.csv"):
        s = f.replace("\\", "/").split("/")
        if (s[-3], int(re.search(r"match_(\d+)", s[-2])[1])) in HELD: continue
        day, last = dt.date.fromtimestamp(os.path.getmtime(f)), {}
        for e in csv.DictReader(open(f, encoding="utf-8", errors="replace", newline="")):
            if e.get("actor_id") != "1" or e["event_type"] not in ("SHOT", "HIT") or e.get("weapon") not in NAME: continue
            g = NAME[e["weapon"]]; r = c[(day, g)]
            if e["event_type"] == "SHOT":
                t = float(e["match_time"]); r["shot"] += 1
                if 0 < t - last.get(g, -9) < .6: r["gap"].append(t - last[g])
                last[g] = t
            elif e.get("zone") in ZONE:
                r["zone"][e["zone"]] += 1; r["dist"].append(float(e["dist_m"] or 0))
    return c


def main():
    c, rng = read(), np.random.default_rng(3)
    days = sorted({d for d, _ in c}); new = days[-1]
    def pool(g, which): x = [c[(d, g)] for d in which if (d, g) in c]; return sum(r["shot"] for r in x), sum(sum(r["zone"].values()) for r in x), sum((r["gap"] for r in x), [])
    parts = [([new], 2.0), (days[:-1], 1.0)]
    base = sum(k * pool("MK18", w)[1] / max(pool("MK18", w)[0], 1) for w, k in parts) / 3
    z = np.array([sum(k * sum(c[(d, g)]["zone"][n] for d in w for g in GUNS if (d, g) in c) / max(1, sum(pool(g, w)[1] for g in GUNS)) for w, k in parts) for n in ZONE]); z /= z.sum()
    dist, mul = np.concatenate([c[(new, g)]["dist"] for g in GUNS if (new, g) in c]), np.array(list(ZONE.values())); ref = None
    for g, a in GUNS.items():
        if sum(pool(g, w)[0] for w, _ in parts) < MIN_SHOTS: print(f"{g:7s} not enough rounds fired by the player, no value"); continue
        num = den = 0
        for w, k in parts:
            (s, h, _), (s0, h0, _) = pool(g, w), pool("MK18", w)
            if min(h, h0) < 10: continue
            q = k / ((2 * (1 / h + 1 / h0) if g != "MK18" else 1) + .0025); num += q * np.log((h / s) / (h0 / s0)); den += q
        p = base * np.exp(num / den); gap = np.mean(pool(g, [new])[2] * 3 + pool(g, days[:-1])[2]); steps, mag = asset(a)
        d = rng.choice(dist, FIGHTS); dmg = np.select([d <= m for m, _ in steps], [x for _, x in steps]); got = np.zeros(FIGHTS); n = np.zeros(FIGHTS, int); up = np.ones(FIGHTS, bool)
        while up.any(): got += up * (rng.random(FIGHTS) < p) * dmg * rng.choice(mul, FIGHTS, p=z); n += up; up &= got < FULL - .001
        t = ((n - 1) * gap + (n - 1) // mag * RELOAD).mean(); ref = ref or t
        print(f"{g:7s} damage {'/'.join(f'{x:g}' for _, x in steps):15s} player hits {100*p:4.1f} of 100 rounds, one round every {1000*gap:3.0f} ms, mean time to kill {t:4.2f} s ({100*t/ref-100:+3.0f} % against the MK18), {n.mean():4.1f} rounds")


if __name__ == "__main__":
    main()

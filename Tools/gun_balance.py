"""Balance of the regular guns: prints the table and ends with exit code 1 when a rule is broken.

    py -3 -X utf8 Tools/gun_balance.py                     table and rules, from the data files and LR2RosterGuns.cs
    py -3 -X utf8 Tools/gun_balance.py --md                the table for Docs/TOOLING.md
    py -3 -X utf8 Tools/gun_balance.py --json out.json     numbers for the switch -lr2GunNumbers (never the MK18)
    py -3 -X utf8 Tools/gun_balance.py --log gun_range.csv compares the shooting range of the game (-lr2GunRange) with the table
    py -3 -X utf8 Tools/gun_balance.py --same a.csv b.csv  the MK18 (or --gun NAME) of two ranges, round by round

A soldier has 100 health and 50 armour. Time to kill = (hits - 1) x 60 / rate, hits on the upper chest (x1.1) if nothing else is said.
The measure is the MK18, which is never changed. Averages run over 0 to 50 m, weighted by where fights happen: the owner's recorded
matches and bot matches (sittings of 12-22 to 12-24 and the city map, without the held-out matches). Older tool with the owner's own
share of hits: Tools/gun_accuracy.py.
"""
import argparse, csv, hashlib, json, math, re, sys
from pathlib import Path
import numpy as np

ROOT = Path(__file__).resolve().parents[1]; LR2 = ROOT / "Assets/LR2"
FULL, EPS = 150.0, .001
# share of the fights per 2 m from 0 to 50 m, of 1000
SHARE = [27.2, 35.6, 56.5, 67.4, 71.9, 68.1, 75.1, 65.6, 71.0, 69.9, 67.0, 58.5, 48.3, 40.3, 40.1, 30.3, 29.6, 20.0, 14.8, 14.6, 7.3, 7.1, 6.2, 3.9, 3.8]
W = np.repeat(SHARE, 2); W = W / W.sum(); D = np.arange(50) + .5
# the owner's hits by zone: head, upper chest, lower body, arms and legs
ZONES = np.array([.054, .253, .262, .431])
MK18_SHA = "0e7148b20038fa68387f937804fa81baa2ba225719899863e6da9092ea746ec2"       # data file of the MK18, line ends as in the repository
PACK = {"Mk18": "MK18", "AK12": "AK-12", "AK74N": "AK-74N", "FAL": "FAL", "SVD": "SVD", "Mk23": "MK23"}
ROSTER = {"Smg": "PIKE PDW-9", "Shotgun": "GRAVEL 12", "BoltRifle": "HARROW LR-8", "Lmg": "BULWARK G-80", "Revolver": "TALON .44", "BattleRifle": "VESPER BR-7"}
NAME = {**PACK, **ROSTER}
AUTO = ["Smg", "Lmg", "AK12", "AK74N", "BattleRifle", "FAL"]; LONG = ["Mk18"] + AUTO
SIDE = ["Mk23", "Revolver"]; ORDER = ["Mk18"] + AUTO + ["SVD", "BoltRifle", "Shotgun"] + SIDE
FIELDS = ["rpm", "magazineSize", "headMultiplier", "upperTorsoMultiplier", "lowerTorsoMultiplier", "limbMultiplier", "adsTime", "sprintToFireTime",
          "effectiveRange", "adsSpread", "reloadTime", "emptyReloadTime", "pellets", "recoilPatternScale", "recoilPatternHorizontalScale"]
KICK = ["back", "rise", "side", "pitch", "yaw", "roll", "settle", "climb", "drift", "punch", "first", "gun"]
RELOAD = {"Mk18": (2.2, 2.7), "AK12": (2.2, 2.7), "AK74N": (2.2, 2.7), "FAL": (2.2, 2.7), "SVD": (2.2, 2.7), "Mk23": (2.2, 2.7), "Smg": (1.8, 2.3),
          "Shotgun": (2.5, 3.0), "BoltRifle": (2.6, 3.2), "Lmg": (4.6, 5.4), "Revolver": (2.4, 2.8), "BattleRifle": (2.5, 3.0)}
FEEL = {"Mk18": "hard snap, the measure", "Smg": "light buzz, drifts to the sides", "Lmg": "first round jumps, then steady", "AK12": "low climb, fast",
        "AK74N": "steady straight climb", "BattleRifle": "hard single pushes, straight", "FAL": "hardest automatic push, slow", "SVD": "big slow kick",
        "BoltRifle": "biggest kick, 1.43 s between rounds", "Shotgun": "heavy blow", "Mk23": "short hop", "Revolver": "heavy hop"}


def read():
    guns = {}
    for a in PACK:
        t = (LR2 / f"Data/Weapons/WD_{a}.asset").read_text(encoding="utf-8")
        g = {k: float(re.search(rf"^  {k}: ([-\d.]+)", t, re.M)[1]) for k in FIELDS}
        g.update({k: float(re.search(rf"^    {k}: ([-\d.]+)", t, re.M)[1]) for k in KICK})
        g["steps"] = [(float(x), float(y)) for x, y in re.findall(r"maxDistance: ([\d.]+)\s+damage: ([\d.]+)", t)]
        g["kick"] = {k: float(v) for k, v in re.findall(r"^    (\w+): ([-\d.]+)", t.split("  recoilKick:")[1], re.M)}; guns[a] = g
    defaults = {"headMultiplier": 1.5, "upperTorsoMultiplier": 1.1, "lowerTorsoMultiplier": 1., "limbMultiplier": .9, "pellets": 1.,
                "recoilPatternScale": 1., "recoilPatternHorizontalScale": 1., "gun": 1., "punch": .17, "first": 1.45, "drift": .22}
    s = (LR2 / "Runtime/Weapons/Roster/LR2RosterGuns.cs").read_text(encoding="utf-8")
    for a, b in re.findall(r"case RosterGun\.(\w+):[^\n]*\n(                    .*?)break;", s, re.S):
        b = re.sub(r"//[^\n]*", "", b); g = dict(defaults)
        for pre, keys in (("d", FIELDS), ("k", KICK)):
            for k in keys:
                m = re.search(rf"\b{pre}\.{k} = ([-\d.]+)f?;", b)
                if m: g[k] = float(m[1])
        n = [float(x) for x in re.search(r"Damage\(d, ([^)]*)\)", b)[1].replace("f", "").split(",")]
        g["steps"] = [(n[0], n[1]), (n[2], n[3]), (999., n[4])]; g["magazineSize"] = float(re.search(r"Ammo\(d, (\d+)", b)[1]); guns[a] = g
    return guns


def damage(g, d): return next(x for m, x in g["steps"] if d <= m)
def hits(x): return math.ceil((FULL - EPS) / x - 1e-9)
def gap(g): return 60000 / g["rpm"]
def ttk(g, d, zone="upperTorsoMultiplier"): return (hits(damage(g, d) * g[zone]) - 1) * gap(g)
def average(g): return float((W * [ttk(g, d) for d in D]).sum())


def mixed(g):
    """Average when every round hits, in the zones the owner really hits."""
    m = np.array([g["headMultiplier"], g["upperTorsoMultiplier"], g["lowerTorsoMultiplier"], g["limbMultiplier"]]); out = {}
    draw = np.random.default_rng(5).choice(4, (40000, 14), p=ZONES / ZONES.sum())
    for _, x in g["steps"]:
        out[x] = float(((np.cumsum(m[draw] * x, 1) < FULL - EPS).sum(1)).mean()) * gap(g)
    return float((W * [out[damage(g, d)] for d in D]).sum())


def shells(g, d, n=4000):
    """Shotgun held on the middle of the chest: shares killed by one and by two shells (body as simple boxes, the game's own scatter)."""
    r = np.random.default_rng(int(d * 10)); P = int(g["pellets"]); a = r.uniform(0, 2 * np.pi, (n, 2, P))
    q = np.radians((r.random((n, 2, P)) + r.random((n, 2, P))) * .5 * g["adsSpread"]) * d; X, Y = np.abs(q * np.cos(a)), q * np.sin(a)
    v = g["headMultiplier"] * ((X < .10) & (Y > .28) & (Y < .53)) + g["upperTorsoMultiplier"] * ((X < .20) & (Y <= .28) & (Y > -.05)) \
        + g["lowerTorsoMultiplier"] * ((X < .18) & (Y <= -.05) & (Y > -.38)) + g["limbMultiplier"] * (((X >= .20) & (X < .30) & (Y <= .22) & (Y > -.40)) | ((X < .20) & (Y <= -.38)))
    c = np.cumsum(v.sum(2) * damage(g, d), 1); return float((c[:, 0] >= FULL - EPS).mean()), float((c[:, 1] >= FULL - EPS).mean())


def rules(G):
    bad = []; M = G["Mk18"]; m0, x0 = average(M), mixed(M)
    def must(ok, text):
        if not ok: bad.append(text)
    raw = (LR2 / "Data/Weapons/WD_Mk18.asset").read_bytes().replace(b"\r\n", b"\n")
    must(hashlib.sha256(raw).hexdigest() == MK18_SHA, "the MK18's data file has changed")
    for n in NAME: must((G[n]["reloadTime"], G[n]["emptyReloadTime"]) == RELOAD[n], f"{NAME[n]}: reload time changed")
    for n in AUTO:
        g = G[n]; own = ttk(g, g["steps"][0][0]); a, x = 100 * average(g) / m0 - 100, 100 * mixed(g) / x0 - 100
        must(240 <= round(own) <= 280, f"{NAME[n]}: {own:.0f} ms in its own range, not 240 to 280")
        must(abs(a) <= 8, f"{NAME[n]}: average {a:+.1f} % against the MK18 (8 allowed)")
        must(abs(x) <= 10, f"{NAME[n]}: average in the owner's zones {x:+.1f} % (10 allowed)")
        d = [ttk(g, v) - ttk(M, v) for v in D]
        must(min(d) < 0 < max(d), f"{NAME[n]}: never slower or never faster than the MK18 between 0 and 50 m")
    for what, least in (("rpm", 1.07), ("step", 1.07)):
        v = sorted((G[n]["steps"][0][0] if what == "step" else G[n]["rpm"], NAME[n]) for n in LONG)
        for (a, p), (b, q) in zip(v, v[1:]): must(b / a >= least - 1e-9, f"{p} and {q}: {'rate' if what == 'rpm' else 'first range'} too near ({a:g} and {b:g})")
    for i, a in enumerate(LONG):
        for b in LONG[i + 1:]:
            near = sum(abs(math.log(G[a][k] / G[b][k])) for k in ("climb", "drift", "first")); must(near >= .3, f"{NAME[a]} and {NAME[b]}: nearly the same recoil")
    # steps: one limb hit among body hits does not cost a round, and no body hit fewer is enough by a hair
    for n in AUTO + ["SVD"] + SIDE:
        g = G[n]
        for m, x in g["steps"]:
            k = hits(x * 1.1); weak = x * ((k - 1) * g["lowerTorsoMultiplier"] + g["limbMultiplier"]); strong = (k - 1) * x * 1.1
            must(weak >= FULL + 1, f"{NAME[n]} at {m:g} m ({x:g}): {k} hits, one of them a limb, make only {weak:.1f}")
            must(strong <= FULL - 1.9, f"{NAME[n]} at {m:g} m ({x:g}): {k - 1} chest hits make {strong:.1f}, too near to 150")
    raised = lambda g: 1000 * g["adsTime"] + average(g); r = 100 * raised(G["SVD"]) / raised(M) - 100
    must(abs(r) <= 8, f"SVD: raise and kill {r:+.1f} % against the MK18")
    b = G["BoltRifle"]
    must(all(hits(x * 1.1) == 1 and x * 1.1 >= FULL + 4 for m, x in b["steps"][:2]), "bolt rifle: no safe kill with one round to the chest")
    must(b["adsTime"] >= .33, "bolt rifle: raised too fast for a gun that kills with one round")
    s = G["Shotgun"]; near, far, two = shells(s, 5)[0], shells(s, 8)[0], shells(s, 10)[1]
    must(near >= .9 and far <= .05 and two >= .85, f"shotgun: one shell kills {near:.2f} at 5 m and {far:.2f} at 8 m, two kill {two:.2f} at 10 m")
    for n in SIDE: must(ttk(G[n], G[n]["effectiveRange"]) <= 1.3 * ttk(M, G[n]["effectiveRange"]), f"{NAME[n]}: more than 1.3 times the MK18 at its own range")
    return bad + builder(G)


def builder(G):
    """LR2ContentBuilder writes the data files anew from its own list: both must say the same."""
    t = (LR2 / "Editor/LR2ContentBuilder.cs").read_text(encoding="utf-8"); bad = []
    for a in PACK:
        i = t.index(f'new WeaponSpec {{ id = "{a}"'); j = t.find("new WeaponSpec {", i + 10); s = re.sub(r"//[^\n]*", "", t[i:j if j > 0 else t.index("\n        };", i)]); cut = s.index("new RecoilKick")
        def num(name, part, other): m = re.search(rf"(?<![A-Za-z]){name} = ([-\d.]+)f", part); return float(m[1]) if m else other
        g = G[a]; r = num("range", s[:cut], 32.); want = {"rpm": (g["rpm"], 700.), "near": (g["steps"][0][1], 33.), "mid": (g["steps"][1][1], 27.), "far": (g["steps"][2][1], 23.), "range": (g["effectiveRange"], 32.),
            "step1": (g["steps"][0][0], r * .62), "step2": (g["steps"][1][0], r * 1.25), "adsTime": (g["adsTime"], .15), "pattern": (g["recoilPatternScale"], .24), "patternH": (g["recoilPatternHorizontalScale"], .24), "ads": (g["adsSpread"], .035)}
        for k, (v, other) in want.items():
            if abs(num(k, s[:cut], other) - v) > 1e-3: bad.append(f"LR2ContentBuilder: {NAME[a]} {k} is not {v:g}")
        for k in KICK:
            if abs(num(k, s[cut:], 0.) - g[k]) > 1e-3: bad.append(f"LR2ContentBuilder: {NAME[a]} recoil {k} is not {g[k]:g}")
    return bad


def dmg(g): return " / ".join(f"{x:g} to {m:g} m" if m < 900 else f"{x:g}" for m, x in g["steps"])


def table(G, md):
    M = G["Mk18"]; m0, x0 = average(M), mixed(M); rows = []
    for n in ORDER:
        g = G[n]; one = n in ("Shotgun", "BoltRifle")
        cells = [NAME[n], f"{g['rpm']:.0f}", dmg(g)]
        if n == "Shotgun":
            cells += [f"{d} m: {shells(g, d)[0]:.0%} / {shells(g, d)[1]:.0%}" for d in (4, 6, 8, 10, 13)] + ["share killed by 1 / 2 shells"]
        else:
            cells += [f"{hits(damage(g, d) * 1.1)} / {ttk(g, d):.0f}" for d in (5, 15, 25, 40, 60)] + ["-" if one else f"{100 * average(g) / m0 - 100:+.0f} % ({100 * mixed(g) / x0 - 100:+.0f} %)"]
        rows.append(cells + [f"{g['adsTime']:.2f} s", f"{g['climb']:g} / {g['drift']:g} / {g['first']:g}", FEEL[n]])
    head = ["Gun", "Rounds a minute", "Damage"] + [f"{d} m" for d in (5, 15, 25, 40, 60)] + ["Average 0 to 50 m", "Raise", "Climb / drift / first", "Recoil in words"]
    if md: print("| " + " | ".join(head) + " |\n|" + "---|" * len(head)); [print("| " + " | ".join(r) + " |") for r in rows]; return
    wide = [max(len(r[i]) for r in rows + [head]) for i in range(len(head))]
    for r in [head] + rows: print("  ".join(c.ljust(w) for c, w in zip(r, wide)))
    print("hits / milliseconds to kill on the upper chest; the average against the MK18, in brackets with the owner's own mix of body zones")
    print("\nhits on head / upper chest / lower body / limb at every step, in brackets 150 over the damage of one hit")
    for n in ORDER:
        if n == "Shotgun": continue
        g = G[n]; print(f"{NAME[n]:13s}" + "   ".join(f"{'to ' + format(m, 'g') + ' m' if m < 900 else 'beyond'}: " + "/".join(f"{hits(x * g[z])}" for z in ("headMultiplier", "upperTorsoMultiplier", "lowerTorsoMultiplier", "limbMultiplier"))
              + " (" + " ".join(f"{FULL / (x * g[z]):.2f}" for z in ("headMultiplier", "upperTorsoMultiplier", "lowerTorsoMultiplier", "limbMultiplier")) + ")" for m, x in g["steps"]))


def log(G, path, hz=120.):
    """The game's own rounds: a round leaves on a frame, so the gap is the next whole frame after 60 / rate."""
    rows = {}; bad = 0
    for r in csv.DictReader(open(path, encoding="utf-8")): rows.setdefault((r["gun"], r["test"], float(r["metres"])), []).append(r)
    short = {v.upper(): k for k, v in NAME.items()}
    for (gun, test, m), rs in rows.items():
        n = short.get(gun.upper())
        if n is None: continue
        g = G[n]
        if test == "climb":
            last = rs[-1]; print(f"{gun:13s} {len(rs)} rounds without a hand: {float(rs[0]['pitch']) - float(last['pitch']):.2f} deg up at round {last['round']}, side {max(abs(float(r['yaw']) - float(rs[0]['yaw'])) for r in rs):.2f} deg"); continue
        k = next((i for i, r in enumerate(rs) if float(r["health_done"]) >= FULL - EPS), None)
        if k is None: print(f"{gun:13s} {m:3.0f} m: no kill in {len(rs)} rounds, {float(rs[-1]['health_done']):.0f} damage"); bad += n != "Shotgun"; continue
        t, zones = float(rs[k]["t_ms"]), {r["zone"] for r in rs[:k + 1]}
        if n == "Shotgun": print(f"{gun:13s} {m:3.0f} m: {k + 1} shells, {t:.0f} ms"); continue
        h = hits(damage(g, m) * 1.1); slack = h * 3 * 1000 / hz + 1; ok = h == k + 1 and -1 <= t - ttk(g, m) <= slack; bad += not ok
        print(f"{gun:13s} {m:3.0f} m: {k + 1} rounds {t:5.0f} ms, table {h} rounds {ttk(g, m):5.0f} ms, zones {'+'.join(sorted(zones))} {'' if ok else '  DIFFERENT'}")
    return bad


def same(a, b, gun):
    x, y = ([r for r in csv.DictReader(open(p, encoding="utf-8")) if r["gun"].upper() == gun.upper()] for p in (a, b))
    other = [(i, k, p[k], q[k]) for i, (p, q) in enumerate(zip(x, y)) for k in p if p[k] != q[k]]
    print(f"{gun}: {len(x)} and {len(y)} rounds, {len(other)} values differ"); [print("  row %d %s: %s against %s" % o) for o in other[:12]]
    return not x or len(x) != len(y) or bool(other)


def main():
    p = argparse.ArgumentParser(); p.add_argument("--md", action="store_true"); p.add_argument("--json"); p.add_argument("--log"); p.add_argument("--hz", type=float, default=120.); p.add_argument("--same", nargs=2); p.add_argument("--gun", default="MK18")
    o = p.parse_args(); G = read()
    if o.same: sys.exit(1 if same(*o.same, o.gun) else 0)
    if o.log: sys.exit(1 if log(G, o.log, o.hz) else 0)
    if o.json:
        out = {}
        for a in NAME:
            if a == "Mk18": continue
            g = G[a]; out[("WD_" if a in PACK else "Roster_") + a] = {**{k: (int(g[k]) if k in ("pellets", "magazineSize") else g[k]) for k in FIELDS if k not in ("reloadTime", "emptyReloadTime")},
                "damageSteps": [{"maxDistance": m, "damage": x} for m, x in g["steps"]], "recoilKick": g["kick"] if "kick" in g else {k: g[k] for k in KICK if k in g}}
        Path(o.json).write_text(json.dumps(out, indent=1), encoding="utf-8"); print(len(out), "guns written to", o.json); return
    table(G, o.md)
    if o.md: return
    bad = rules(G); print("\n" + ("all rules kept" if not bad else "BROKEN RULES")); [print("  " + b) for b in bad]; sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()

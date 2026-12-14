"""Compare two map gameplay fingerprints (LR2MapGameplayFingerprint, 12-13 map overhaul guard).

Usage: py -3 Tools/map_fingerprint_diff.py <labelA> <labelB> [--show N]
Reads Logs/LR2_MapFingerprint/<label>/<map>.txt. Each line is one collider with its resolved surface and path (C|...),
one gameplay point (P|...), one gameplay component's serialized values (J|...), one nav mesh obstacle (O|...), one rigidbody
(R|...) or the nav mesh checksum (N|...). Lines are compared as multisets per map: anything only in A was removed or moved,
anything only in B was added or moved. A visual-only overhaul must report 0 differences on every map.
"""
import sys
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent / "Logs" / "LR2_MapFingerprint"


def load(label, name):
    p = ROOT / label / name
    return Counter(p.read_text(encoding="utf-8").splitlines()) if p.exists() else None


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    show = 12
    if "--show" in sys.argv:
        show = int(sys.argv[sys.argv.index("--show") + 1])
        args = [a for a in args if a != str(show)]
    if len(args) != 2:
        print(__doc__)
        return 2
    a, b = args
    maps = sorted({p.name for p in (ROOT / a).glob("*.txt")} | {p.name for p in (ROOT / b).glob("*.txt")})
    maps = [m for m in maps if m != "summary.txt"]
    total = 0
    for m in maps:
        ca, cb = load(a, m), load(b, m)
        if ca is None or cb is None:
            print(f"{m}: missing in {'A' if ca is None else 'B'}")
            total += 1
            continue
        only_a, only_b = ca - cb, cb - ca
        n = sum(only_a.values()) + sum(only_b.values())
        total += n
        kinds = Counter(l.split("|", 1)[0] for l in list(only_a.elements()) + list(only_b.elements()))
        print(f"{m[:-4]}: {n} differing lines {dict(kinds) if n else ''} (A {sum(ca.values())}, B {sum(cb.values())})")
        for tag, side in (("-", only_a), ("+", only_b)):
            for line in sorted(side.elements())[:show]:
                print(f"   {tag} {line}")
    print(f"TOTAL differing lines: {total}")
    return 0 if total == 0 else 1


if __name__ == "__main__":
    sys.exit(main())

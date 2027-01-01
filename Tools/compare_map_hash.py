"""Did all PCs of a match build the same map? Compares the lines "[LR2] MAP HASH <map> solids n:hash look n:hash starts n:hash walk n:hash".

  python Tools/compare_map_hash.py host.log client.log [more.log ...]

Exit code 0: the same everywhere. 1: a difference. 2: nothing to compare. A PC that loads a map twice must get the same both times as well.
"""
import re
import sys

LINE = re.compile(r"\[LR2\] MAP HASH (\S+) (.*?) in \d+ ms")
seen: dict[str, dict[str, list[str]]] = {}
for path in sys.argv[1:]:
    for name, parts in LINE.findall(open(path, encoding="utf-8", errors="replace").read()):
        seen.setdefault(name, {}).setdefault(parts, []).append(path)
bad = 0
for name, forms in seen.items():
    builds = [p for who in forms.values() for p in who]
    if len(forms) == 1:
        print(f"{name}: the same in {len(builds)} builds of {len(set(builds))} logs: {next(iter(forms))}")
        continue
    bad += 1
    print(f"{name}: DIFFERENT")
    for parts, who in forms.items():
        print(f"  {parts}  {', '.join(who)}")
if not any(len(w) > 1 for forms in seen.values() for w in forms.values()) and not bad:
    print("nothing to compare")
    sys.exit(2)
sys.exit(1 if bad else 0)

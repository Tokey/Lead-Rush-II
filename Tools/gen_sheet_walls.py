# B424: writes World/LR2SheetWalls.Data.cs from walls_chosen.tsv (the test build takes C# only).
# usage: py -3 Tools/gen_sheet_walls.py <walls_chosen.tsv>
import csv, os, sys
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
rows = list(csv.DictReader(open(sys.argv[1], encoding="utf-8-sig"), delimiter="\t"))
out = os.path.join(root, "Assets/LR2/Runtime/World/LR2SheetWalls.Data.cs")
with open(out, "w", encoding="utf-8", newline="\n") as f:
    f.write("// Written by Tools/gen_sheet_walls.py. One wall per line: map|path|t(in) or w(ood)|u0|v0|u1|v1 (metres on the wall).\n")
    f.write("namespace LR2.World\n{\n    public static partial class LR2SheetWalls\n    {\n        private const string Table = @\"\n")
    for r in rows:
        f.write("|".join([r["map"], r["path"], r["material"][0], r["u0"], r["v0"], r["u1"], r["v1"]]).replace('"', '""') + "\n")
    f.write("\";\n    }\n}\n")
print(len(rows), "rows ->", out)

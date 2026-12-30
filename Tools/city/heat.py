"""B426: where bots walk, shoot from and die, drawn over the plan. py -3 Tools/city/heat.py <out.png> <run folder> [more run folders]
Reads city_kills.csv and city_walk.csv of -lr2CityCheck. Four maps: station, street, floor 2 with deck, floor 3. Blue: time spent; red dot:
death; line: from the killer."""
import csv, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
out, runs = sys.argv[1], sys.argv[2:]; sys.argv = sys.argv[:1]
import plan_draw as P
S = 8; W, H = int(2*P.X*S), int(2*P.Z*S)
LEVELS = [("station", P.SUB), ("street", P.CURB), ("floor 2 and deck", P.F2), ("floor 3 and roofs", P.F3)]
def lev(y): return 0 if y < -2 else 1 if y < 3 else 2 if y < 7.5 else 3
walk = np.zeros((4, int(2*P.X/2), int(2*P.Z/2))); kills = []
for r in runs:
    for w in csv.DictReader(open(os.path.join(r, "city_walk.csv"))):
        i, j = int((float(w["x"])+P.X)/2), int((float(w["z"])+P.Z)/2)
        if 0 <= i < walk.shape[1] and 0 <= j < walk.shape[2]: walk[lev(float(w["y"])), i, j] += 1
    kills += list(csv.DictReader(open(os.path.join(r, "city_kills.csv"))))
sheet = Image.new("RGB", ((W+10)*4, H+24), "#222"); top = max(1, np.percentile(walk[walk > 0], 97))
for k, (name, y) in enumerate(LEVELS):
    im = Image.new("RGB", (W, H), "#ddd7cc"); d = ImageDraw.Draw(im, "RGBA")
    def px(x, z): return ((x+P.X)*S, (P.Z-z)*S)
    for b in P.SOLIDS:
        if b[9] == "slab" and abs(b[5]-y) < .02: d.rectangle([px(b[1], b[6]), px(b[4], b[3])], fill="#cbbca3")
    for i in range(walk.shape[1]):
        for j in range(walk.shape[2]):
            v = min(1, walk[k, i, j]/top)
            if v > 0: d.rectangle([px(i*2-P.X, j*2+2-P.Z), px(i*2+2-P.X, j*2-P.Z)], fill=(20, 90, 220, int(30+200*v)))
    for b in P.SOLIDS + P.SHEETS:
        if len(b) > 9 and b[9] in ("slab", "ground", "lid"): continue
        if b[2] < y+1.5 and b[5] > y+.5: d.rectangle([px(b[1], b[6]), px(b[4], b[3])], fill="#2d2926" if b[5] > y+1.5 else "#5f8a4a")
    for e in kills:
        a, b = (float(e["kx"]), float(e["kz"])), (float(e["vx"]), float(e["vz"]))
        if lev(float(e["vy"])) == k or lev(float(e["ky"])) == k: d.line([px(*a), px(*b)], fill=(230, 120, 0, 120))
        if lev(float(e["vy"])) == k: q = px(*b); d.ellipse([q[0]-4, q[1]-4, q[0]+4, q[1]+4], fill=(210, 20, 20, 255))
    sheet.paste(im, (k*(W+10), 24)); ImageDraw.Draw(sheet).text((k*(W+10)+6, 4), f"{name}: {100*walk[k].sum()/walk.sum():.0f} % of the time, {sum(lev(float(e['vy']))==k for e in kills)} of {len(kills)} deaths", fill="#fff", font=ImageFont.load_default(16))
sheet.save(out)

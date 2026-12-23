"""Regenerate the HLI v3 status block in README.md (between <!-- HLI3:BEGIN --> and <!-- HLI3:END -->) and the
iteration table in Docs/Research/HLI_v3/README.md from Docs/Research/HLI_v3/iterations/*.json. Run from the repo root
after every bench, before the push."""
import json, glob
it="Docs/Research/HLI_v3/iterations"; rows=[]
for f in sorted(glob.glob(it+"/v3i*.json")):
    if f.endswith("_profile.json"): continue
    e=json.load(open(f,encoding='utf-8')); g=e["groups"].get("HumanFitted",{}); ci=g.get("hli_ci80")
    rows.append((e["tag"],e["time"][:16].replace("T"," "),g.get("hli"),f"{ci[0]}-{ci[1]}" if ci else "",g.get("hli_seg_mean"),g.get("c2st_auc"),e.get("note","").replace("|","/")))
rows.sort(key=lambda r:r[1]); best=max(rows,key=lambda r:r[2] or 0); last=rows[-1]
H="https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/HLI_v3/hli-v3-terms.html"
p="Docs/Research/HLI_v3/README.md"; s=open(p,encoding="utf-8").read()
head=s[:s.index("**Latest run (HLI v3):**")]
md=head+(f"**Latest run (HLI v3):** `{last[0]}` scored **{last[2]}** (80 % interval {last[3]}, detector AUC {last[5]}). The best single run is **{best[2]}** (`{best[0]}`), the highest of many runs and so a noise maximum; runs of the same profile differ by about 4 points (standard deviation). The latest per-segment mean is {last[4]}, so the detector term (0.5 = it cannot tell bots from the player) is what holds the score down.\n\n")
md+=s[s.index("- [Method"):s.index("| Run |")]
md+="| Run | Time | TOKEY FIT HLI v3 | 80 % interval | Segment mean | Detector AUC | What changed |\n|---|---|---|---|---|---|---|\n"
md+="".join(f"| {r[0]} | {r[1]} | **{r[2]}** | {r[3]} | {r[4]} | {r[5]} | {r[6]} |\n" for r in rows)
open(p,"w",encoding="utf-8",newline="").write(md)
p="README.md"; s=open(p,encoding="utf-8",newline="").read()
import os, sys
sys.path.insert(0, os.path.join("Tools","hli3"))
# 12-23: the numbers of the page (overview.py), on the ruler in use
_o=json.load(open("Docs/Research/HLI_v3/overview.json",encoding="utf-8")); _s=_o["shipped"]; _p=_o["player"]; _r=_o["rival"]
_pt="p < 0.01" if _r["p"]<0.01 else f"p = {_r['p']}"
_diff=(f"a real difference ({_pt}); it comes into the game after its held-out exam" if _r["hli"]>_s["hli"] else f"which is really worse ({_pt})") if _r["p"]<0.05 else f"which is not a real difference ({_pt})"
blk=(f"<!-- HLI3:BEGIN -->\n**Human-likeness (HLI v3.3, against the newest matches of the player, updated after every round):** the fitted bot in the research build, `{_s['arm']}`, which plays from short recorded pieces of the player's own mouse and keys, scores **{_s['hli']}** "
     f"(mean of {_s['n']} benches, {_s['lo']} to {_s['hi']}, detector AUC {_s['auc']}). The public edition has the bot before it, `{_o['public']['arm']}`, with {_o['public']['hli']}. On matches of the player that were held out until the end, the detector reads {_o['exam']['held']['g1']:.2f} for the new bot and {_o['exam']['held']['b0h']:.2f} for the old one (0.5 is guessing). The player's own matches score {_p['hli']} on the same ruler, the old hand-written bot {_o['research']['hli']}, and the deliberately robotic one {_o['dumb']['hli']}. "
     f"The best other form so far, `{_r['arm']}`, reads {_r['hli']} on {_r['n']} benches, {_diff}. "
     f"The target is 90. Each stretch of play alone already scores {_s['seg']} (the player {_p['seg']}); what is missing is the detector, which would have to fall to about {_o['need_auc']:.2f}. All rounds: **[ROUNDS.md](Docs/Research/HLI_v3/ROUNDS.md)**.\n\n"
     f"On the older ruler, HLI v3, the last run of the series that ended on 12-14, `{last[0]}`, scored **{last[2]}** (80 % interval {last[3]}, detector AUC {last[5]}). The best single run is **{best[2]}** (`{best[0]}`), the highest of many runs and so a noise maximum. The target is 90. Runs of the same profile differ by about 4 points (standard deviation), so a single run is not the level of a profile. The player's own held-out segments score 95.4 on average. "
     f"A repaired second score, HLI v3.1, reads 86.7 on 8 runs of the shipped profile (standard deviation 1.4). HLI v3, v3.1, v3.2 and v3.3 use different rulers and must not be compared with each other. "
     f"One run decides nothing: a profile is replaced only after 8 benches per arm run in turns. HLI v3.1 is not a share of being human: bad old bots read about 50 to 60 on it. "
     f"See the **[HLI v3 hub](Docs/Research/HLI_v3/README.md)** · **[Every term, evaluated]({H})** · [Method](Docs/Research/HLI_v3/HLI_V3_METHOD.md).\n<!-- HLI3:END -->\n\n")
a=s.index("<!-- HLI3:BEGIN -->"); b=s.index("<!-- HLI3:END -->")+len("<!-- HLI3:END -->\n\n"); s=s[:a]+blk+s[b:]
open(p,"w",encoding="utf-8",newline="").write(s); print(last[:3], best[:3])
# B210: rebuild the one-page explainer so that it shows this iteration too (the artifact copy is republished by the agent).
import os, subprocess, sys
_hub=os.path.join("Tools","build_hub.py")
if os.path.exists(_hub):
    _r=subprocess.run([sys.executable,_hub],capture_output=True,text=True,encoding="utf-8",errors="replace")
    print("build_hub.py:", "ok" if _r.returncode==0 else "FAILED (see python Tools/build_hub.py)")

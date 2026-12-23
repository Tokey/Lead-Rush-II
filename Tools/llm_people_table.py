#!/usr/bin/env python3
"""Writes the table of the general human player of the LLM bots into C#.

  python Tools/llm_people_table.py            reads Data/LlmPeople/people.json, writes two files in Assets/LR2/Runtime/AI

Only knobs that HumanBehaviorProfile has are written. The others (rules that did not pass their bench) are named in the head of the
file. The knobs of NOT_ACCEPTED are in the game's code but switched off, and count as not there; when such a rule passes its bench,
move its field out of those files (or change NOT_ACCEPTED) and run this again.
"""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
AI = ROOT / "Assets/LR2/Runtime/AI"
TRAITS = ["skill", "hand", "view", "keys", "haste", "drive", "steady", "nades"]
SCALES = {"add": "Add", "log": "Log", "logit": "Logit", "logitShiftOfList": "LogitList", "logShiftOfList": "LogList", "addShiftOfList": "AddList"}
# parts of the profile whose rules are off in the shipped bot: the LLM bots must not get them
NOT_ACCEPTED = ("HumanBehaviorProfile.Habits.cs", "HumanBehaviorProfile.Fragments.cs")
# numbers of the list "fixed" that only make sense with a rule the game does not have
NOT_WITHOUT_RULE = {"ContinuousTier": "held by BotController.ContinuousTier", "grenadeStopSec": "needs grenadeStopProb: people stand for half of their throws, the game could only do it for all"}


def fields():
    """Every number, switch and list of the profile."""
    out = {}
    for f in sorted(AI.glob("HumanBehaviorProfile*.cs")):
        if f.name in NOT_ACCEPTED:
            continue
        text = f.read_text(encoding="utf-8").split("public static class HumanBehaviorProfileLoader")[0]
        for m in re.finditer(r"^\s*public (float|bool|int)(\[\])? ([^;(){}]*(?:\{[^}]*\})?[^;(){}]*);", text, re.M):
            kind = m.group(1) + (m.group(2) or "")
            body = re.sub(r"\{[^}]*\}|new float\[[^\]]*\]", "", m.group(3))
            for part in body.split(","):
                name = part.split("=")[0].strip()
                if re.fullmatch(r"[A-Za-z]\w*", name):
                    out[name] = kind
    return out


def num(v):
    s = repr(round(float(v), 6))
    return (s[:-2] if s.endswith(".0") else s) + "f"


def main():
    people = json.loads((ROOT / "Data/LlmPeople/people.json").read_text(encoding="utf-8"))
    have = fields()
    knobs = [k for k in people["knobs"] if k["field"] in have]
    skipped = [k["field"] for k in people["knobs"] if k["field"] not in have]
    place = {k["field"]: i for i, k in enumerate(knobs)}

    def loads(k):
        return ", ".join(num(k.get("load_" + t, 0)) for t in TRAITS)

    t = ["// Written by Tools/llm_people_table.py from Data/LlmPeople/people.json (version %s, %s, %s). Do not edit by hand." % (
        people["meta"]["version"], people["meta"]["date"], people["meta"]["writtenBy"])]
    t.append("// %d knobs of a person. Not in the game (rules that did not pass their bench): %s." % (len(knobs), ", ".join(skipped) or "none"))
    t += ["namespace LR2.AI.LLM", "{", "    public static partial class HumanPopulation", "    {",
          "        public const string Table = \"people.json %s, version %s\";" % (people["meta"]["date"], people["meta"]["version"]),
          "        public static readonly string[] TraitNames = { %s };" % ", ".join('"%s"' % x for x in TRAITS), "",
          "        // name, scale, middle, shift against the fitted profile (NaN = the middle always holds), without a fitted value: 1 = take the middle, 0 = leave it off,",
          "        // spread between people, lowest, highest, follows the draw of, own part, loads of the traits",
          "        internal static readonly Knob[] Knobs =", "        {"]
    for k in knobs:
        follow = k.get("follow") or ""
        if follow and follow not in place:
            raise SystemExit("%s follows %s, which the game does not have" % (k["field"], follow))
        t.append('            new Knob("%s", Scale.%s, %s, %s, %d, %s, %s, %s, %d, %s, %s),' % (
            k["field"], SCALES[k["scale"]], num(k["mid"]) if k["mid"] is not None else "0f",
            "float.NaN" if k["midRule"] == "absolute" else num(k["shift"]), 0 if k["whenOff"] == "leave off" else 1,
            num(k["sdBetween"]), num(k["min"]), num(k["max"]), place[follow] if follow else -1, num(k["own"]), loads(k)))
    t += ["        };", "",
          "        // the numbers of his head (LlmPerson); Percentile: the place among all people, 0 to 1", "        internal static readonly Knob[] MindKnobs =", "        {"]
    for k in people["mind"]:
        pct = k["scale"] == "percentile"
        same = place["grenadeRatePerMin"] if k["field"] in ("grenades", "grenadesPerMin") else -1
        t.append('            new Knob("%s", Scale.%s, %s, float.NaN, 1, %s, %s, %s, %d, %s, %s),' % (
            k["field"], "Percentile" if pct else SCALES[k["scale"]], num(k["mid"]), num(k["sdBetween"]), num(k["min"]), num(k["max"]), same, num(k["own"]), loads(k)))
    t += ["        };", "", "        private static void SetMind(LlmPerson p, int i, float v)", "        {", "            switch (i)", "            {"]
    t += ["                case %d: p.%s = v; break;" % (i, k["field"]) for i, k in enumerate(people["mind"])]
    t += ["            }", "        }", "    }", "}", ""]
    (AI / "LLM/HumanPopulation.Table.cs").write_text("\n".join(t), encoding="utf-8", newline="\n")

    b = ["// Written by Tools/llm_people_table.py from Data/LlmPeople/people.json. Do not edit by hand.", "namespace LR2.AI.LLM", "{",
         "    public static partial class HumanPopulation", "    {", "        private static float Get(HumanBehaviorProfile p, int i)", "        {", "            switch (i)", "            {"]
    single = [k for k in knobs if not have[k["field"]].endswith("[]")]
    b += ["                case %d: return p.%s;" % (place[k["field"]], k["field"]) for k in single]
    b += ["                default: return 0f;", "            }", "        }", "", "        private static void Set(HumanBehaviorProfile p, int i, float v)", "        {", "            switch (i)", "            {"]
    b += ["                case %d: p.%s = v; break;" % (place[k["field"]], k["field"]) for k in single]
    b += ["            }", "        }", "", "        private static float[] GetList(HumanBehaviorProfile p, int i)", "        {", "            switch (i)", "            {"]
    lists = [k for k in knobs if have[k["field"]].endswith("[]")]
    b += ["                case %d: return p.%s;" % (place[k["field"]], k["field"]) for k in lists]
    b += ["                default: return null;", "            }", "        }", "", "        private static void SetList(HumanBehaviorProfile p, int i, float[] v)", "        {", "            switch (i)", "            {"]
    b += ["                case %d: p.%s = v; break;" % (place[k["field"]], k["field"]) for k in lists]
    b += ["            }", "        }", "", "        /// <summary>What is the same for all people.</summary>", "        private static void SetFixed(HumanBehaviorProfile p)", "        {"]
    for f in people["fixed"]:
        name, v = f["field"], f["value"]
        if name in NOT_WITHOUT_RULE or name not in have or v is None:
            if name in NOT_WITHOUT_RULE:
                b.append("            // %s %s: %s" % (name, v, NOT_WITHOUT_RULE[name]))
            continue
        b.append("            p.%s = %s;" % (name, ("true" if v else "false") if have[name] == "bool" else num(v)))
    b += ["        }", "    }", "}", ""]
    (AI / "LLM/HumanPopulation.Fields.cs").write_text("\n".join(b), encoding="utf-8", newline="\n")
    print(len(knobs), "knobs written,", len(skipped), "not in the game:", ", ".join(skipped))


if __name__ == "__main__":
    main()

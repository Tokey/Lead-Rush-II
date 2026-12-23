using System.Collections.Generic;

namespace LR2.AI.LLM
{
    /// <summary>The hands, eyes and feet of one person: a copy of the fitted profile with his own numbers in it.</summary>
    public static partial class HumanPopulation
    {
        /// <param name="fitted">The fitted profile of the day; it is not changed.</param>
        /// <param name="log">Gets every number that was drawn, by name. May be null.</param>
        public static HumanBehaviorProfile Body(Draw d, float tier, HumanBehaviorProfile fitted, IDictionary<string, float> log)
        {
            var p = fitted.Copy();
            float skill = Skill(d, tier);
            for (int i = 0; i < Knobs.Length; i++)
            {
                ref readonly var k = ref Knobs[i];
                float z = PlaceOf(i, d, skill);
                if (k.IsList)
                {
                    var list = Values(k, z, GetList(fitted, i));
                    if (list == null) continue;
                    SetList(p, i, list);
                    if (log != null) log[k.field + ".move"] = k.sd * z;
                    continue;
                }
                float v = Value(k, z, Get(fitted, i));
                if (float.IsNaN(v)) continue;
                Set(p, i, v);
                if (log != null) log[k.field] = v;
            }
            // The exponent turns the line of peak speed over size around a turn of 30 degrees; the speed there is the person's.
            float middle = fitted.scanMainSeqExp != 0f ? fitted.scanMainSeqExp : 0.78f;
            p.scanMainSeqK *= UnityEngine.Mathf.Pow(30f, middle - p.scanMainSeqExp);
            if (log != null) log["scanMainSeqK"] = p.scanMainSeqK;
            SetFixed(p);
            p.sourceSession = "general human, person " + d.index + " of match " + d.matchSeed + " on " + fitted.sourceSession;
            return p;
        }
    }
}

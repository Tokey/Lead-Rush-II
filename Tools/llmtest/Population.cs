using System;
using System.Collections.Generic;
using System.Globalization;
using LR2.AI.LLM;

/// <summary>People for the tests: the real population at difficulty 3.</summary>
static class LlmPeople
{
    public static LlmPerson For(int seed, int index, int count) => HumanPopulation.Person(HumanPopulation.Make(seed, index), 3f);
}

static partial class Program
{
    /// <summary>The draw of the bodies against the table it comes from: middles, spreads, limits, what belongs together.</summary>
    static void Population()
    {
        const int matches = 4000, bots = 4;
        var knobs = HumanPopulation.Knobs;
        var z = new double[knobs.Length][];
        for (int k = 0; k < knobs.Length; k++) z[k] = new double[matches * bots];
        int cutMost = 0; string cutName = "";
        double worstMid = 0, worstSd = 0; string midName = "", sdName = "";
        double closest = 9; int alike = 0;
        for (int m = 0; m < matches; m++)
        {
            var d = new HumanPopulation.Draw[bots];
            for (int i = 0; i < bots; i++)
            {
                d[i] = HumanPopulation.Make(m, i);
                float skill = HumanPopulation.Skill(d[i], 3f);
                for (int k = 0; k < knobs.Length; k++) z[k][m * bots + i] = HumanPopulation.PlaceOf(k, d[i], skill);
                for (int j = 0; j < i; j++)
                {
                    double sum = 0;
                    for (int t = 0; t < 8; t++) sum += Math.Abs(d[i].traits[t] - d[j].traits[t]);
                    closest = Math.Min(closest, sum / 8);
                    if (sum / 8 < 0.4) alike++;
                }
            }
        }
        for (int k = 0; k < knobs.Length; k++)
        {
            if (knobs[k].IsList) continue;
            var v = new List<double>();
            int cut = 0;
            foreach (double x in z[k])
            {
                float a = HumanPopulation.Value(knobs[k], (float)x, 0f);
                if (float.IsNaN(a)) break;
                v.Add(x);
                if (a <= knobs[k].min * 1.0001f || a >= knobs[k].max * 0.9999f) cut++;
                if (a < knobs[k].min - 1e-4f || a > knobs[k].max + 1e-4f) { Check("limits", false, knobs[k].field); return; }
            }
            if (v.Count == 0) continue;
            double mean = 0, sd = 0;
            foreach (double x in v) mean += x; mean /= v.Count;
            foreach (double x in v) sd += (x - mean) * (x - mean); sd = Math.Sqrt(sd / v.Count);
            if (Math.Abs(mean) > worstMid) { worstMid = Math.Abs(mean); midName = knobs[k].field; }
            if (Math.Abs(sd - 1) > worstSd) { worstSd = Math.Abs(sd - 1); sdName = knobs[k].field; }
            if (cut > cutMost) { cutMost = cut; cutName = knobs[k].field; }
        }
        string N(double x) => x.ToString("0.000", CultureInfo.InvariantCulture);
        Check("the population has the middle of the table", worstMid < 0.05, "farthest " + midName + " " + N(worstMid) + " SD");
        Check("and its spread", worstSd < 0.16, "farthest " + sdName + " " + N(worstSd));
        Check("few people stand at a limit", cutMost < matches * bots * 0.20, cutName + " " + N(cutMost / (double)(matches * bots)));
        Check("no two bots of a match are alike", closest > 0.12 && alike < matches * 6 * 0.02, "closest two " + N(closest) + " SD, under 0.4 SD: " + alike + " of " + matches * 6);

        int K(string f) => Array.FindIndex(knobs, x => x.field == f);
        double Corr(int a, int b)
        {
            double ma = 0, mb = 0, ab = 0, aa = 0, bb = 0; int n = z[a].Length;
            for (int i = 0; i < n; i++) { ma += z[a][i]; mb += z[b][i]; } ma /= n; mb /= n;
            for (int i = 0; i < n; i++) { ab += (z[a][i] - ma) * (z[b][i] - mb); aa += (z[a][i] - ma) * (z[a][i] - ma); bb += (z[b][i] - mb) * (z[b][i] - mb); }
            return ab / Math.Sqrt(aa * bb);
        }
        Check("quick hands go with short turns, as in people", Corr(K("fittsB"), K("scanMainSeqK")) < -0.75, N(Corr(K("fittsB"), K("scanMainSeqK"))) + " (table -0.88)");

        // the middle follows the fitted profile of the day, a habit that is off stays off
        var hold = knobs[K("sprayHoldSec")];
        Check("the middle follows the fitted profile", Math.Abs(HumanPopulation.Value(hold, 0f, 1.25f) - 1.17675f) < 0.002 && Math.Abs(HumanPopulation.Value(hold, 0f, 2.5f) - 2.3535f) < 0.004);
        Check("a habit that is off there stays off", float.IsNaN(HumanPopulation.Value(knobs[K("sprintRunMedianSec")], 1f, 0f)) && HumanPopulation.Values(knobs[K("reloadProbByFill")], 1f, new float[0]) == null);

        // the same person at five difficulties
        var one = HumanPopulation.Make(5, 1);
        bool up = true;
        for (int t = 1; t <= 4; t++) up &= HumanPopulation.Skill(one, t) >= HumanPopulation.Skill(one, t - 1);
        Check("difficulty makes the same person better", up && HumanPopulation.Person(one, 0).decideSec > HumanPopulation.Person(one, 4).decideSec && HumanPopulation.Person(one, 0).company == HumanPopulation.Person(one, 4).company,
              "skill " + N(HumanPopulation.Person(one, 0).skill) + " to " + N(HumanPopulation.Person(one, 4).skill));
    }
}

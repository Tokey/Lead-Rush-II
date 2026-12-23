using System;

namespace LR2.AI.LLM
{
    /// <summary>
    /// The people the LLM bots are drawn from (12-22): the middle, the spread and what belongs together were measured on 220 ordinary players of
    /// another shooter, on published studies and on the player of this project (Data/LlmPeople, table in HumanPopulation.Table.cs). Every
    /// LLM bot of a match is one person, for the whole match; the difficulty of the match moves only how skilled the people are.
    /// No Unity in this file and in the table, so the test in Tools/llmtest runs the real draw.
    /// </summary>
    public static partial class HumanPopulation
    {
        internal enum Scale { Add, Log, Logit, LogitList, LogList, AddList, Percentile }

        internal readonly struct Knob
        {
            public readonly string field;
            public readonly Scale scale;
            public readonly float mid, shift, sd, min, max, own;
            /// <summary>A middle also where the fitted profile has the habit switched off; false: it stays off.</summary>
            public readonly bool whenOff;
            public readonly int follow;
            public readonly float[] loads;

            public Knob(string field, Scale scale, float mid, float shift, int whenOff, float sd, float min, float max, int follow, float own, params float[] loads)
            {
                this.field = field; this.scale = scale; this.mid = mid; this.shift = shift; this.whenOff = whenOff != 0;
                this.sd = sd; this.min = min; this.max = max; this.follow = follow; this.own = own; this.loads = loads;
            }

            public bool IsList => scale == Scale.LogitList || scale == Scale.LogList || scale == Scale.AddList;
        }

        /// <summary>The dice of one person. They never change; what comes out of them depends on the difficulty and on the fitted profile of the day.</summary>
        public sealed class Draw
        {
            public int matchSeed, seed, index;
            /// <summary>The eight traits as normal numbers; the skill is a place among people of the same difficulty.</summary>
            public readonly float[] traits = new float[8];
            internal float[] own, mindOwn;
        }

        // ------------------------------------------------------------------ dice
        private const float Cut = 2.2f;
        // steps from bot to bot that never come back to the same place and keep up to eight bots well apart: every trait has its own
        private static readonly double[] Steps = { 0.6180339887, 0.4142135624, 0.7320508076, 0.2360679775, 0.6457513111, 0.3166247904, 0.3588989435, 0.5677643628 };

        /// <summary>Person number <paramref name="index"/> of the match. Every trait is spread over the bots of the match, so two of
        /// them are never alike by chance, however many there are.</summary>
        public static Draw Make(int matchSeed, int index)
        {
            var match = new MindRandom(matchSeed);
            var own = new MindRandom(MindRandom.Combine(matchSeed, index + 1));
            var d = new Draw { matchSeed = matchSeed, seed = MindRandom.Combine(matchSeed, index + 1), index = index, own = new float[Knobs.Length], mindOwn = new float[MindKnobs.Length] };
            int turn = match.Index(Steps.Length);
            for (int i = 0; i < d.traits.Length; i++)
            {
                double u = match.Next() + index * Steps[(i + turn) % Steps.Length];
                u = u - Math.Floor(u) + own.Range(-0.04f, 0.04f);
                u -= Math.Floor(u);
                d.traits[i] = Clip((float)NormalPlace(u));
            }
            for (int i = 0; i < d.own.Length; i++) d.own[i] = own.Gauss();
            for (int i = 0; i < d.mindOwn.Length; i++) d.mindOwn[i] = own.Gauss();
            return d;
        }

        // How skilled the middle person of a difficulty is, in spreads of all people, and how far the people of one difficulty lie apart.
        private static readonly float[] SkillOfTier = { -1.3f, -0.7f, -0.3f, 0f, 1.3f };
        private const float SkillSpread = 0.6f;

        /// <summary>The skill of this person among all people (normal number) at a difficulty from 0 to 4.</summary>
        public static float Skill(Draw d, float tier)
        {
            if (tier < 0f) return Clip(SkillOfTier[0] + 0.6f * Math.Max(-1f, tier) + SkillSpread * d.traits[0]);      // 12-23: an easier Recruit (SoftTier)
            float t = Math.Min(4f, Math.Max(0f, float.IsNaN(tier) ? 3f : tier));
            int i = Math.Min(3, (int)t);
            return Clip(SkillOfTier[i] + (SkillOfTier[i + 1] - SkillOfTier[i]) * (t - i) + SkillSpread * d.traits[0]);
        }

        private static float Place(in Knob k, Draw d, float skill, float own)
        {
            float z = k.own * own + k.loads[0] * skill;
            for (int i = 1; i < d.traits.Length; i++) z += k.loads[i] * d.traits[i];
            return Clip(z);
        }

        /// <summary>How far this person lies from the middle in one knob of the body.</summary>
        internal static float PlaceOf(int knob, Draw d, float skill)
        {
            for (int guard = 0; Knobs[knob].follow >= 0 && guard < 4; guard++) knob = Knobs[knob].follow;
            return Place(Knobs[knob], d, skill, d.own[knob]);
        }

        // ------------------------------------------------------------------ values
        /// <summary>The value of one knob. <paramref name="fitted"/> is what the fitted profile has there, 0 = nothing. NaN as a result: leave
        /// it as it is.</summary>
        internal static float Value(in Knob k, float z, float fitted)
        {
            double mid = k.mid, lo = k.min, hi = k.max;
            if (!float.IsNaN(k.shift))
            {
                if (fitted != 0f)
                {
                    // the middle moves with the profile of the day, and the limits with the middle
                    double at = On(k.scale, fitted) + k.shift, off = at - On(k.scale, k.mid);
                    mid = Back(k.scale, at);
                    lo = Back(k.scale, On(k.scale, lo) + off);
                    hi = Back(k.scale, On(k.scale, hi) + off);
                }
                else if (!k.whenOff) return float.NaN;
            }
            double v = Back(k.scale, On(k.scale, mid) + k.sd * z);
            return (float)Math.Min(hi, Math.Max(lo, v));
        }

        /// <summary>A list moves as a whole; an empty one stays empty, and a zero in it stays zero.</summary>
        internal static float[] Values(in Knob k, float z, float[] fitted)
        {
            if (fitted == null || fitted.Length == 0) return null;
            var one = k.scale == Scale.LogitList ? Scale.Logit : k.scale == Scale.LogList ? Scale.Log : Scale.Add;
            float move = Math.Min(k.max, Math.Max(k.min, k.sd * z)) + (float.IsNaN(k.shift) ? 0f : k.shift);
            var list = new float[fitted.Length];
            for (int i = 0; i < list.Length; i++)
                list[i] = one != Scale.Add && fitted[i] <= 0f ? 0f : (float)Back(one, On(one, one == Scale.Logit ? Math.Min(0.995f, Math.Max(0.005f, fitted[i])) : fitted[i]) + move);
            return list;
        }

        private static double On(Scale s, double v) =>
            s == Scale.Log ? Math.Log(Math.Max(1e-9, v)) : s == Scale.Logit ? Logit(v) : v;

        private static double Back(Scale s, double y) =>
            s == Scale.Log ? Math.Exp(y) : s == Scale.Logit ? 1.0 / (1.0 + Math.Exp(-y)) : y;

        private static double Logit(double p)
        {
            p = Math.Min(1.0 - 1e-6, Math.Max(1e-6, p));
            return Math.Log(p / (1.0 - p));
        }

        private static float Clip(float z) => Math.Min(Cut, Math.Max(-Cut, z));

        /// <summary>Share of all people below this place (normal distribution).</summary>
        internal static float Share(float z)
        {
            double t = 1.0 / (1.0 + 0.2316419 * Math.Abs(z));
            double tail = 0.3989422804 * Math.Exp(-0.5 * z * z) * t * (0.319381530 + t * (-0.356563782 + t * (1.781477937 + t * (-1.821255978 + t * 1.330274429))));
            return (float)(z >= 0 ? 1.0 - tail : tail);
        }

        /// <summary>The way back: where somebody stands who has this share of all people below him.</summary>
        internal static double NormalPlace(double u)
        {
            u = Math.Min(0.995, Math.Max(0.005, u));
            double q = Math.Min(u, 1.0 - u), t = Math.Sqrt(-2.0 * Math.Log(q));
            double z = t - (2.515517 + t * (0.802853 + t * 0.010328)) / (1.0 + t * (1.432788 + t * (0.189269 + t * 0.001308)));
            return u < 0.5 ? -z : z;
        }

        // ------------------------------------------------------------------ the head
        /// <summary>Who this person is for the mind and for the prompt.</summary>
        public static LlmPerson Person(Draw d, float tier)
        {
            float skill = Skill(d, tier);
            var p = new LlmPerson { seed = d.seed, id = "P" + d.index.ToString(System.Globalization.CultureInfo.InvariantCulture), source = Table };
            for (int i = 0; i < MindKnobs.Length; i++)
            {
                ref readonly var k = ref MindKnobs[i];
                float z = Place(k, d, skill, k.follow >= 0 ? d.own[k.follow] : d.mindOwn[i]);
                SetMind(p, i, k.scale == Scale.Percentile ? Share(z) : Value(k, z, 0f));
            }
            for (int i = 0; i < d.traits.Length; i++) p.body["trait." + TraitNames[i]] = i == 0 ? skill : d.traits[i];
            return p.Checked();
        }
    }
}

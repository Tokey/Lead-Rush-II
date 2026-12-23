using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LR2.AI.LLM
{
    /// <summary>The random numbers of one person: seeded, a stream of his own, no Unity. The other bots' draws stay as they are.</summary>
    public sealed class MindRandom
    {
        private uint _s;

        public MindRandom(int seed)
        {
            _s = Mix((uint)seed);
            if (_s == 0) _s = 0x9E3779B9u;
        }

        public static uint Mix(uint x)
        {
            unchecked
            {
                x += 0x9E3779B9u;
                x = (x ^ (x >> 16)) * 0x85EBCA6Bu;
                x = (x ^ (x >> 13)) * 0xC2B2AE35u;
                return x ^ (x >> 16);
            }
        }

        /// <summary>One seed out of two numbers.</summary>
        public static int Combine(int a, int b)
        {
            unchecked { return (int)(Mix((uint)a ^ Mix((uint)b)) & 0x7FFFFFFFu); }
        }

        /// <summary>0 to 1, 1 not included.</summary>
        public float Next()
        {
            unchecked
            {
                _s ^= _s << 13;
                _s ^= _s >> 17;
                _s ^= _s << 5;
                return (_s >> 8) * (1f / 16777216f);
            }
        }

        public float Range(float from, float to) => from + (to - from) * Next();
        public int Index(int count) => count <= 1 ? 0 : Math.Min(count - 1, (int)(Next() * count));
        public bool Chance(float p) => Next() < p;

        public float Gauss()
        {
            float u = Math.Max(1e-6f, Next());
            return (float)(Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * Next()));
        }

        /// <summary>A time or a size around its median, with a long tail upwards, kept inside the limits.</summary>
        public float LogNormal(float median, float sigma, float low, float high) =>
            Math.Min(high, Math.Max(low, (float)(median * Math.Exp(sigma * Gauss()))));

        /// <summary>One of the choices, each as likely as its weight.</summary>
        public int Pick(params float[] weights)
        {
            float sum = 0f;
            foreach (float w in weights) sum += Math.Max(0f, w);
            if (sum <= 0f) return 0;
            float x = Next() * sum;
            for (int i = 0; i < weights.Length; i++)
            {
                x -= Math.Max(0f, weights[i]);
                if (x < 0f) return i;
            }
            return weights.Length - 1;
        }
    }

    /// <summary>
    /// The person behind one LLM bot: who he is, not what he does. Drawn once when the match starts and kept to its end.
    /// The prompt describes him in words (<see cref="Describe"/>), the mind (<see cref="MindCore"/>) takes his times and
    /// likings from here, and the body gets its own numbers for the same person (<see cref="HumanPopulation"/>). Traits run from 0 to 1 and 0.5 is the middle of all players.
    /// </summary>
    [Serializable]
    public sealed class LlmPerson
    {
        public int seed;
        /// <summary>Which row of the population he comes from; "own" is the draw in this file.</summary>
        public string id = "own";
        /// <summary>Two to four plain words, as a player would describe him. Empty: made from the traits.</summary>
        public string character = "";
        /// <summary>Where the numbers come from, for the log.</summary>
        public string source = "built in";

        // ------------------------------------------------------------------ traits, 0 to 1
        /// <summary>Hands and aim. The mind only tells it to the model; the body has to act on it.</summary>
        public float skill = 0.5f;
        /// <summary>Goes in instead of backing off.</summary>
        public float courage = 0.5f;
        /// <summary>Waits, holds an angle, stays at a place.</summary>
        public float patience = 0.5f;
        /// <summary>Hears a lot and can tell where a sound or a hit came from.</summary>
        public float awareness = 0.5f;
        /// <summary>Keeps to his plan after a hit or a death.</summary>
        public float calm = 0.5f;
        /// <summary>Walks the whole map instead of his own corner.</summary>
        public float roaming = 0.5f;
        /// <summary>Stays close to his team.</summary>
        public float company = 0.5f;
        /// <summary>Liking for grenades.</summary>
        public float grenades = 0.5f;
        /// <summary>How often he does what he had set out to do.</summary>
        public float consistency = 0.5f;

        // ------------------------------------------------------------------ numbers of his head
        /// <summary>Median time (s) from an event to a changed decision, and its spread (log normal). Not the reaction of the hand:
        /// that belongs to the body.</summary>
        public float decideSec = 0.55f;
        public float decideSigma = 0.38f;
        /// <summary>Share of health under which he feels hurt.</summary>
        public float hurtAt = 0.38f;
        /// <summary>Share of the magazine under which he feels short of rounds.</summary>
        public float lowAmmoAt = 0.28f;
        /// <summary>What he calls near and far (m).</summary>
        public float nearM = 9f, farM = 26f;
        /// <summary>Median stay at a place, median chase after somebody who went out of sight, and the time without an enemy after which
        /// it becomes too quiet for him (s).</summary>
        public float staySec = 5f, chaseSec = 5f, quietSec = 18f;
        /// <summary>Grenades a minute while there is somebody to throw at. Used only while the body has no rate of its own.</summary>
        public float grenadesPerMin = 1.6f;
        /// <summary>How well he places a hit or a sound he cannot see: error of the direction (deg) and of the distance (log).</summary>
        public float directionErrorDeg = 14f, distanceErrorSigma = 0.30f;

        /// <summary>Free numbers of the body (name and value) that belong into the log with the person. May stay empty.</summary>
        public readonly SortedDictionary<string, float> body = new SortedDictionary<string, float>(StringComparer.Ordinal);

        /// <summary>Takes over all numbers of another one: the same person at another difficulty.</summary>
        public void Become(LlmPerson o)
        {
            if (o == null || o == this) return;
            seed = o.seed; id = o.id; character = o.character; source = o.source;
            skill = o.skill; courage = o.courage; patience = o.patience; awareness = o.awareness; calm = o.calm;
            roaming = o.roaming; company = o.company; grenades = o.grenades; consistency = o.consistency;
            decideSec = o.decideSec; decideSigma = o.decideSigma; hurtAt = o.hurtAt; lowAmmoAt = o.lowAmmoAt;
            nearM = o.nearM; farM = o.farM; staySec = o.staySec; chaseSec = o.chaseSec; quietSec = o.quietSec;
            grenadesPerMin = o.grenadesPerMin; directionErrorDeg = o.directionErrorDeg; distanceErrorSigma = o.distanceErrorSigma;
            body.Clear();
            foreach (var kv in o.body) body[kv.Key] = kv.Value;
        }

        private static float Lim(float v, float low, float high, float otherwise) =>
            float.IsNaN(v) || float.IsInfinity(v) ? otherwise : Math.Min(high, Math.Max(low, v));

        /// <summary>Whatever a file or a formula put in here, the mind gets numbers it can work with.</summary>
        public LlmPerson Checked()
        {
            skill = Lim(skill, 0f, 1f, 0.5f); courage = Lim(courage, 0f, 1f, 0.5f); patience = Lim(patience, 0f, 1f, 0.5f);
            awareness = Lim(awareness, 0f, 1f, 0.5f); calm = Lim(calm, 0f, 1f, 0.5f); roaming = Lim(roaming, 0f, 1f, 0.5f);
            company = Lim(company, 0f, 1f, 0.5f); grenades = Lim(grenades, 0f, 1f, 0.5f); consistency = Lim(consistency, 0f, 1f, 0.5f);
            decideSec = Lim(decideSec, 0.2f, 2f, 0.55f); decideSigma = Lim(decideSigma, 0f, 0.8f, 0.38f);
            hurtAt = Lim(hurtAt, 0.08f, 0.7f, 0.38f); lowAmmoAt = Lim(lowAmmoAt, 0f, 0.6f, 0.28f);
            nearM = Lim(nearM, 4f, 16f, 9f); farM = Lim(farM, nearM + 6f, 60f, 26f);
            staySec = Lim(staySec, 0f, 25f, 5f); chaseSec = Lim(chaseSec, 0.5f, 14f, 5f); quietSec = Lim(quietSec, 6f, 60f, 18f);
            grenadesPerMin = Lim(grenadesPerMin, 0f, 8f, 1.6f);
            directionErrorDeg = Lim(directionErrorDeg, 0f, 45f, 14f); distanceErrorSigma = Lim(distanceErrorSigma, 0f, 0.8f, 0.3f);
            if (string.IsNullOrWhiteSpace(character)) character = Character();
            id ??= ""; source ??= "";
            return this;
        }

        private string Character()
        {
            if (skill < 0.25f) return courage > 0.6f ? "eager beginner" : "careful beginner";
            if (courage > 0.65f && patience < 0.4f) return "rusher";
            if (patience > 0.65f && courage < 0.45f) return "waiter in a good spot";
            if (skill > 0.7f && calm > 0.6f) return "old hand";
            if (company > 0.75f) return "team player";
            if (roaming > 0.7f) return "wanderer";
            if (calm < 0.3f) return "hothead";
            if (awareness > 0.7f) return "careful listener";
            return "all rounder";
        }

        /// <summary>The person in words for the prompt. Only what is not ordinary about him is told.</summary>
        public string Describe()
        {
            var sb = new StringBuilder(160);
            sb.Append(string.IsNullOrWhiteSpace(character) ? Character() : character);
            int told = 0;
            void Say(float v, string low, string high)
            {
                string s = v < 0.33f ? low : v > 0.67f ? high : null;
                if (s == null) return;
                sb.Append(told++ == 0 ? ": " : ", ").Append(s);
            }
            Say(skill, "aims badly", "aims well");
            Say(courage, "avoids open fights", "goes in hard");
            Say(patience, "cannot wait", "waits for his chance");
            Say(awareness, "misses sounds", "hears a lot");
            Say(calm, "gets angry", "keeps calm");
            Say(roaming, "stays in one area", "walks the whole map");
            Say(company, "plays alone", "stays with his team");
            Say(grenades, "forgets his grenades", "throws many grenades");
            if (told == 0) sb.Append(": nothing special about him");
            return sb.ToString();
        }

        /// <summary>The person as a JSON object, for Meta and for the log of the calls.</summary>
        public string ToJson()
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(512);
            sb.Append("{\"seed\":").Append(seed.ToString(ci));
            void Text(string name, string v) => sb.Append(",\"").Append(name).Append("\":\"").Append(LlmJson.Escape(v)).Append('"');
            void Num(string name, float v) => sb.Append(",\"").Append(name).Append("\":").Append(LlmJson.Number(v));
            Text("id", id); Text("character", character); Text("source", source);
            Num("skill", skill); Num("courage", courage); Num("patience", patience); Num("awareness", awareness); Num("calm", calm);
            Num("roaming", roaming); Num("company", company); Num("grenades", grenades); Num("consistency", consistency);
            Num("decideSec", decideSec); Num("decideSigma", decideSigma); Num("hurtAt", hurtAt); Num("lowAmmoAt", lowAmmoAt);
            Num("nearM", nearM); Num("farM", farM); Num("staySec", staySec); Num("chaseSec", chaseSec); Num("quietSec", quietSec);
            Num("grenadesPerMin", grenadesPerMin); Num("directionErrorDeg", directionErrorDeg); Num("distanceErrorSigma", distanceErrorSigma);
            if (body.Count > 0)
            {
                sb.Append(",\"body\":{");
                bool first = true;
                foreach (var kv in body)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(LlmJson.Escape(kv.Key)).Append("\":").Append(LlmJson.Number(kv.Value));
                }
                sb.Append('}');
            }
            return sb.Append('}').ToString();
        }
    }
}

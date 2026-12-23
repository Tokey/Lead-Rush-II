using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LR2.AI.LLM
{
    // ====================================================================== the map in words
    /// <summary>One place of the map that a player would have a name for.</summary>
    public sealed class MindPlace
    {
        public string name = "P1";
        public string about = "";
        public float x, y, z;
        public float weight;
        public bool high, narrow, inside, spawn;
        /// <summary>0 = the middle of the map, 1 = its edge.</summary>
        public float ring;
    }

    /// <summary>A point of the map before it is a place (from the tactical points and the spawn areas).</summary>
    public struct MindSpot
    {
        public float x, y, z, weight;
        public bool high, narrow, inside, spawn;
    }

    /// <summary>What everybody who has played the map knows about it: a dozen places with a side and a kind.</summary>
    public sealed class MindMap
    {
        public const int MostPlaces = 12, FewestPlaces = 6;
        public readonly List<MindPlace> places = new List<MindPlace>();
        public float centreX, centreZ, radius = 1f;

        public int Count => places.Count;

        public static MindMap Build(IEnumerable<MindSpot> spots)
        {
            var map = new MindMap();
            var all = new List<MindSpot>(spots ?? new List<MindSpot>());
            if (all.Count == 0) return map;
            var heights = new List<float>();
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var s in all)
            {
                heights.Add(s.y);
                minX = Math.Min(minX, s.x); maxX = Math.Max(maxX, s.x);
                minZ = Math.Min(minZ, s.z); maxZ = Math.Max(maxZ, s.z);
            }
            heights.Sort();
            float ground = heights[heights.Count / 2];
            map.centreX = (minX + maxX) * 0.5f;
            map.centreZ = (minZ + maxZ) * 0.5f;
            foreach (var s in all) map.radius = Math.Max(map.radius, Flat(s.x - map.centreX, s.z - map.centreZ));

            // the heavy points first; whatever lies next to a taken one belongs to it
            all.Sort((a, b) =>
            {
                int byKind = a.spawn.CompareTo(b.spawn);
                return byKind != 0 ? byKind : b.weight.CompareTo(a.weight);
            });
            void Take(bool spawns, float gap)
            {
                foreach (var s in all)
                {
                    if (map.places.Count >= MostPlaces) return;
                    if (s.spawn != spawns) continue;
                    bool near = false;
                    foreach (var p in map.places)
                        if (Flat(s.x - p.x, s.z - p.z) < gap && Math.Abs(s.y - p.y) < 2.5f) { near = true; break; }
                    if (near) continue;
                    map.places.Add(new MindPlace
                    {
                        x = s.x, y = s.y, z = s.z, weight = s.weight, narrow = s.narrow, inside = s.inside, spawn = s.spawn,
                        high = s.high || s.y > ground + 2.2f,
                        ring = Flat(s.x - map.centreX, s.z - map.centreZ) / map.radius
                    });
                }
            }
            Take(false, 5f);
            Take(true, map.places.Count < FewestPlaces ? 7f : 11f);
            if (map.places.Count == 0) Take(true, 3f);

            // numbered from the middle outwards and clockwise, so the numbers mean something to a reader too
            map.places.Sort((a, b) =>
            {
                bool ma = a.ring < 0.3f, mb = b.ring < 0.3f;
                if (ma != mb) return ma ? -1 : 1;
                return map.Bearing(a).CompareTo(map.Bearing(b));
            });
            for (int i = 0; i < map.places.Count; i++)
            {
                var p = map.places[i];
                p.name = "P" + (i + 1).ToString(CultureInfo.InvariantCulture);
                p.about = (p.high ? "high ground" : p.narrow ? "narrow way" : p.inside ? "inside" : p.spawn ? "spawn area" : "open ground") + " " + map.Side(p);
            }
            return map;
        }

        private static float Flat(float dx, float dz) => (float)Math.Sqrt(dx * dx + dz * dz);

        private double Bearing(MindPlace p)
        {
            double a = Math.Atan2(p.x - centreX, p.z - centreZ) * 180.0 / Math.PI;
            return a < 0 ? a + 360.0 : a;
        }

        private static readonly string[] Sides = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
        private string Side(MindPlace p) => p.ring < 0.3f ? "middle" : Sides[(int)Math.Round(Bearing(p) / 45.0) % 8];

        /// <summary>The place next to a point, or -1 on a map without places.</summary>
        public int Nearest(float x, float y, float z)
        {
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < places.Count; i++)
            {
                var p = places[i];
                float d = Flat(p.x - x, p.z - z) + Math.Abs(p.y - y) * 1.5f;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public float Distance(int a, int b) =>
            a < 0 || b < 0 || a >= places.Count || b >= places.Count ? 0f : Flat(places[a].x - places[b].x, places[a].z - places[b].z);

        public float Distance(int place, float x, float z) =>
            place < 0 || place >= places.Count ? 0f : Flat(places[place].x - x, places[place].z - z);
    }

    // ====================================================================== the plan
    public enum PlanNear { Push, Strafe, Back }
    public enum PlanFar { Hold, Peek, Close, Leave }
    public enum PlanMany { Fight, Cover, Leave }
    public enum PlanUnseen { Turn, Cover, Run }
    public enum PlanHurt { Cover, Fight, Run }
    public enum PlanAmmo { Cover, Fight, Away }
    /// <summary>Watch: moves about near by with the crosshair on the place, what most people do.</summary>
    public enum PlanLost { Chase, Wait, Flank, Leave, Watch }
    public enum PlanHeard { Go, Wait, Pass }
    public enum PlanQuiet { Roam, Listen, Centre, Edge, Seek }
    public enum PlanNades { None, Rare, Some, Often }
    [Flags] public enum PlanNadeFor { Nothing = 0, Flush = 1, Corner = 2, Group = 4, Escape = 8 }
    public enum PlanPace { Slow, Normal, Fast }
    [Flags] public enum PlanChange { Nothing = 0, Death = 1, Kill = 2, Quiet = 4, Losing = 8 }

    /// <summary>What a person knows at the moment he makes a plan of his own.</summary>
    public struct MindSituation
    {
        /// <summary>The place he stands at, -1 = unknown.</summary>
        public int here;
        public bool knowsEnemy;
        public float enemyX, enemyZ;
        /// <summary>Kills he is behind the best player (negative: ahead).</summary>
        public int behind;
        public int deathsInRow;
    }

    /// <summary>
    /// A plan with conditions: where a person goes and what he does when something happens. It stays good until the next one, so an
    /// answer that comes once a minute is enough. A plan from the model and a plan a person makes for himself have the same shape,
    /// and every word a model leaves out or gets wrong is filled from the person's own plan.
    /// </summary>
    public sealed class LlmPlan
    {
        public string me = "", why = "";
        /// <summary>Places in the order he wants to go there (indexes of <see cref="MindMap.places"/>).</summary>
        public int[] go = Array.Empty<int>();
        /// <summary>Seconds he means to stay at each place.</summary>
        public float stay = 4f;
        public PlanNear near = PlanNear.Strafe;
        public PlanFar far = PlanFar.Peek;
        public PlanMany many = PlanMany.Cover;
        public PlanUnseen unseen = PlanUnseen.Run;
        public PlanHurt hurt = PlanHurt.Cover;
        /// <summary>Share of health under which he feels hurt.</summary>
        public float hurtAt = 0.38f;
        public PlanAmmo ammo = PlanAmmo.Cover;
        public PlanLost lost = PlanLost.Chase;
        public PlanHeard heard = PlanHeard.Go;
        public PlanQuiet quiet = PlanQuiet.Roam;
        public PlanNades nade = PlanNades.Some;
        public PlanNadeFor nadeFor = PlanNadeFor.Flush;
        public PlanPace pace = PlanPace.Normal;
        public PlanChange change = PlanChange.Death;

        /// <summary>True when a model wrote it, false when the person made it himself.</summary>
        public bool fromModel;
        public string model = "";
        /// <summary>Words of the answer that could be used, and words that had to come from the person.</summary>
        public int wordsRead, wordsOwn;

        public const int Words = 15;

        public LlmPlan Copy()
        {
            var c = (LlmPlan)MemberwiseClone();
            c.go = (int[])go.Clone();
            return c;
        }

        /// <summary>How many of the words (not the places) two plans have in common.</summary>
        public int SameWords(LlmPlan o)
        {
            if (o == null) return 0;
            int n = 0;
            if (near == o.near) n++;
            if (far == o.far) n++;
            if (many == o.many) n++;
            if (unseen == o.unseen) n++;
            if (hurt == o.hurt) n++;
            if (ammo == o.ammo) n++;
            if (lost == o.lost) n++;
            if (heard == o.heard) n++;
            if (quiet == o.quiet) n++;
            if (nade == o.nade) n++;
            if (pace == o.pace) n++;
            return n;
        }

        public bool SamePlaces(LlmPlan o)
        {
            if (o == null || o.go.Length != go.Length) return false;
            for (int i = 0; i < go.Length; i++) if (go[i] != o.go[i]) return false;
            return true;
        }

        // ------------------------------------------------------------------ a plan of his own
        /// <summary>How likely a word is for this person: the share of all people who do it, moved by a trait as far as people differ.</summary>
        private static float Share(float ofPeople, float spread, float trait) => ofPeople * (float)Math.Exp(spread * 3.2f * (trait - 0.5f));

        /// <summary>
        /// The plan this person makes without any help. How often people do what was counted on 220 players and the player of this project
        /// (Data/LlmPeople/people.json, "choices"): most fight on when hurt, few run after somebody, few stand still, going back is
        /// rare. His character moves the shares, it does not turn them round. The words nobody could count are judged.
        /// </summary>
        public static LlmPlan Own(LlmPerson p, MindMap map, in MindSituation s, MindRandom r)
        {
            float c = p.courage, w = p.patience, a = p.awareness, k = p.skill;
            if (s.behind >= 4) c = Math.Min(1f, c + 0.15f * (1f - p.calm));            // who is behind takes more risks
            if (s.deathsInRow >= 3) c = Math.Max(0f, c - 0.2f * (1f - p.calm));        // and who dies again and again gets careful
            var plan = new LlmPlan
            {
                me = p.character,
                near = (PlanNear)r.Pick(Share(0.44f, 0.33f, c), 0.49f, Share(0.07f, -0.3f, c)),
                far = (PlanFar)r.Pick(Share(0.40f, 0.3f, w), Share(0.21f, 0.2f, w), Share(0.33f, 0.35f, c), Share(0.06f, -0.4f, 0.5f * (c + k))),
                many = (PlanMany)r.Pick(Share(0.75f, 0.2f, c), Share(0.14f, -0.3f, c), Share(0.11f, -0.4f, c)),
                // of those who live long enough the most turn to the gun
                unseen = (PlanUnseen)r.Pick(Share(0.60f, 0.25f, a), Share(0.16f, -0.3f, c), Share(0.24f, -0.2f, p.calm)),
                hurt = (PlanHurt)r.Pick(Share(0.23f, 0.25f, w), Share(0.60f, 0.28f, c), Share(0.17f, -0.45f, c)),
                hurtAt = p.hurtAt + r.Range(-0.06f, 0.06f),
                ammo = (PlanAmmo)r.Pick(0.8f, 0.2f + 0.6f * c, 0.1f + 0.4f * (1f - c)),
                lost = (PlanLost)r.Pick(Share(0.18f, 0.44f, c), Share(0.08f, 0.39f, w), Share(0.08f, 0.35f, p.roaming), Share(0.14f, -0.33f, w), 0.52f),
                heard = (PlanHeard)r.Pick(0.3f + 0.9f * c, 0.2f + 0.9f * w, 0.15f + 0.5f * (1f - a)),
                quiet = (PlanQuiet)r.Pick(0.4f + 0.9f * p.roaming, 0.1f + 0.6f * w, 0.15f + 0.4f * c, 0.15f + 0.4f * (1f - c), 0.3f + 0.5f * c),
                pace = (PlanPace)r.Pick(0.06f + 0.6f * w * (1f - c), 0.8f, 0.25f + 0.9f * (1f - w)),
                stay = r.LogNormal(Math.Max(0.5f, p.staySec), 0.35f, 0f, 20f)
            };
            float like = p.grenades + 0.1f * r.Gauss();
            plan.nade = like < 0.12f ? PlanNades.None : like < 0.36f ? PlanNades.Rare : like < 0.68f ? PlanNades.Some : PlanNades.Often;
            if (r.Chance(0.65f)) plan.nadeFor |= PlanNadeFor.Flush;
            if (r.Chance(0.5f)) plan.nadeFor |= PlanNadeFor.Corner;
            if (r.Chance(0.35f)) plan.nadeFor |= PlanNadeFor.Group;
            if (r.Chance(0.15f + 0.4f * (1f - c))) plan.nadeFor |= PlanNadeFor.Escape;
            plan.change = PlanChange.Nothing;
            if (r.Chance(0.35f + 0.45f * (1f - p.calm))) plan.change |= PlanChange.Death;
            if (r.Chance(0.25f)) plan.change |= PlanChange.Kill;
            if (r.Chance(0.5f + 0.35f * (1f - w))) plan.change |= PlanChange.Quiet;
            if (r.Chance(0.2f + 0.35f * c)) plan.change |= PlanChange.Losing;
            plan.go = OwnPlaces(p, map, s, r, c);
            plan.Fit(map);
            return plan;
        }

        private static int[] OwnPlaces(LlmPerson p, MindMap map, in MindSituation s, MindRandom r, float courage)
        {
            int n = map != null ? map.Count : 0;
            if (n == 0) return Array.Empty<int>();
            int want = Math.Min(n, 2 + r.Index(3));
            var list = new List<int>(want);
            int from = s.here;
            for (int step = 0; step < want; step++)
            {
                int best = -1;
                float bestScore = float.MinValue;
                for (int i = 0; i < n; i++)
                {
                    if (list.Contains(i) || (step == 0 && i == from && n > 1)) continue;
                    var q = map.places[i];
                    float way = from >= 0 ? map.Distance(from, i) / map.radius : 0.5f;           // 0 to about 2
                    float score = r.Next() * 1.1f + q.weight * 0.35f;
                    score -= Math.Abs(way - (0.35f + 0.9f * p.roaming)) * 0.9f;                  // as far as he likes to walk
                    score += (p.patience - 0.5f) * ((q.high ? 0.8f : 0f) + q.ring * 0.4f);       // waiters like high ground and the edge
                    score += (courage - 0.5f) * (1f - q.ring) * 0.9f;                            // who is brave goes through the middle
                    if (s.knowsEnemy)
                    {
                        float d = map.Distance(i, s.enemyX, s.enemyZ) / map.radius;
                        score += (courage - 0.4f) * (1f - Math.Min(1.4f, d)) * 1.1f;
                    }
                    if (score > bestScore) { bestScore = score; best = i; }
                }
                if (best < 0) break;
                list.Add(best);
                from = best;
            }
            return list.ToArray();
        }

        // ------------------------------------------------------------------ the check
        /// <summary>Brings a plan into the limits of the game. Afterwards every place exists and no number is out of range.</summary>
        public void Fit(MindMap map)
        {
            int n = map != null ? map.Count : 0;
            var list = new List<int>();
            foreach (int i in go)
                if (i >= 0 && i < n && list.Count < 5 && (list.Count == 0 || list[list.Count - 1] != i)) list.Add(i);
            if (list.Count > 1 && list[0] == list[list.Count - 1]) list.RemoveAt(list.Count - 1);     // it starts again from the front anyway
            go = list.ToArray();
            stay = float.IsNaN(stay) ? 4f : Math.Min(20f, Math.Max(0f, stay));
            hurtAt = float.IsNaN(hurtAt) ? 0.38f : Math.Min(0.65f, Math.Max(0.1f, hurtAt));
            if (nade != PlanNades.None && nadeFor == PlanNadeFor.Nothing) nadeFor = PlanNadeFor.Flush;
            me = Cut(me, 90);
            why = Cut(why, 110);
        }

        private static string Cut(string s, int max)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            s = s.Replace('\n', ' ').Replace('\r', ' ').Replace('"', '\'').Trim();
            return s.Length > max ? s.Substring(0, max).TrimEnd() : s;
        }

        // ------------------------------------------------------------------ as text
        public string Route(MindMap map)
        {
            var sb = new StringBuilder(24);
            foreach (int i in go)
            {
                if (map == null || i < 0 || i >= map.Count) continue;
                if (sb.Length > 0) sb.Append(" > ");
                sb.Append(map.places[i].name);
            }
            return sb.Length > 0 ? sb.ToString() : "-";
        }

        private static string Low(Enum e) => e.ToString().ToLowerInvariant().Replace(", ", "+");

        /// <summary>One line for the screen and for the next prompt.</summary>
        public string Short(MindMap map) =>
            Route(map) + ", near " + Low(near) + ", far " + Low(far) + ", many " + Low(many) + ", hurt " + Low(hurt) + ", lost " + Low(lost) +
            ", grenades " + Low(nade) + ", pace " + Low(pace);

        public string ToJson(MindMap map)
        {
            var sb = new StringBuilder(420);
            sb.Append("{\"from\":\"").Append(fromModel ? LlmJson.Escape(model) : "own").Append('"');
            void Text(string name, string v) => sb.Append(",\"").Append(name).Append("\":\"").Append(LlmJson.Escape(v)).Append('"');
            Text("me", me);
            sb.Append(",\"go\":[");
            for (int i = 0; i < go.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('"').Append(map != null && go[i] < map.Count ? map.places[go[i]].name : "P" + (go[i] + 1)).Append('"');
            }
            sb.Append(']');
            if (why.Length > 0) Text("why", why);
            sb.Append(",\"stay\":").Append(LlmJson.Number(Math.Round(stay, 1)));
            Text("near", Low(near)); Text("far", Low(far)); Text("many", Low(many)); Text("unseen", Low(unseen)); Text("hurt", Low(hurt));
            sb.Append(",\"hurtAt\":").Append(LlmJson.Number(Math.Round(hurtAt * 100f)));
            Text("ammo", Low(ammo)); Text("lost", Low(lost)); Text("heard", Low(heard)); Text("quiet", Low(quiet));
            Text("nade", Low(nade)); Text("nadeFor", Low(nadeFor)); Text("pace", Low(pace)); Text("change", Low(change));
            if (fromModel) sb.Append(",\"wordsRead\":").Append(wordsRead).Append(",\"wordsOwn\":").Append(wordsOwn);
            return sb.Append('}').ToString();
        }
    }

    // ====================================================================== the answer of the model
    /// <summary>
    /// Makes plans out of the answer of a model. It forgives a lot (see <see cref="LlmJson"/>): other spellings, whole sentences in
    /// place of one word, plans in a list or under another name, missing words. A plan with too few usable words is not taken.
    /// </summary>
    public static class LlmPlanReader
    {
        /// <summary>Fewer readable words than this and the answer for this person is not a plan.</summary>
        public const int FewestWords = 5;

        public sealed class Result
        {
            /// <summary>One entry per person, null where the answer held nothing usable for him.</summary>
            public LlmPlan[] plans = Array.Empty<LlmPlan>();
            public int found, refused, wordsOwn, twins;
            public bool cutOff;
            /// <summary>What was wrong with the answer, empty when nothing was.</summary>
            public string note = "";
        }

        /// <param name="keys">The letters of the persons as the prompt named them.</param>
        /// <param name="own">The person's own plan for a place in <paramref name="keys"/>; its words fill the gaps.</param>
        public static Result Read(string text, IReadOnlyList<string> keys, MindMap map, Func<int, LlmPlan> own)
        {
            var res = new Result { plans = new LlmPlan[keys.Count] };
            var roots = LlmJson.ReadAll(text, out res.cutOff);
            var bodies = new LlmNode[keys.Count];
            foreach (var n in roots) Collect(n, keys, bodies, 0);
            if (keys.Count == 1 && bodies[0] == null)
                foreach (var n in roots) if (bodies[0] == null) bodies[0] = Lone(n, 0);

            var notes = new List<string>();
            for (int i = 0; i < keys.Count; i++)
            {
                if (bodies[i] == null) continue;
                var mine = own(i);
                var plan = ReadPlan(bodies[i], map, mine);
                if (plan == null)
                {
                    res.refused++;
                    notes.Add(keys[i] + ": too few words");
                    continue;
                }
                res.plans[i] = plan;
                res.found++;
                res.wordsOwn += plan.wordsOwn;
            }

            // Copies: a model that fills in the same words for everybody makes four times the same player. The first one keeps the plan,
            // the others take every second word and the places from their own.
            for (int i = 1; i < keys.Count; i++)
            {
                if (res.plans[i] == null) continue;
                for (int j = 0; j < i; j++)
                {
                    if (res.plans[j] == null || res.plans[i].SameWords(res.plans[j]) < 11 || !res.plans[i].SamePlaces(res.plans[j])) continue;
                    MixIn(res.plans[i], own(i), i, map);
                    res.twins++;
                    break;
                }
            }
            if (res.twins > 0) notes.Add(res.twins.ToString(CultureInfo.InvariantCulture) + " copies mixed");
            if (roots.Count == 0) notes.Add("no JSON in the answer");
            else if (res.found == 0 && res.refused == 0) notes.Add("no person of the prompt in the answer");
            else if (res.found + res.refused < keys.Count) notes.Add((keys.Count - res.found - res.refused).ToString(CultureInfo.InvariantCulture) + " persons missing");
            if (res.cutOff) notes.Add("answer cut off");
            res.note = string.Join("; ", notes);
            return res;
        }

        private static void MixIn(LlmPlan p, LlmPlan own, int salt, MindMap map)
        {
            var r = new MindRandom(salt * 7919 + 17);
            if (own.go.Length > 0) p.go = (int[])own.go.Clone();
            if (r.Chance(0.5f)) p.near = own.near;
            if (r.Chance(0.5f)) p.far = own.far;
            if (r.Chance(0.5f)) p.many = own.many;
            if (r.Chance(0.5f)) p.unseen = own.unseen;
            if (r.Chance(0.5f)) p.hurt = own.hurt;
            if (r.Chance(0.5f)) p.ammo = own.ammo;
            if (r.Chance(0.5f)) p.lost = own.lost;
            if (r.Chance(0.5f)) p.heard = own.heard;
            if (r.Chance(0.5f)) p.quiet = own.quiet;
            if (r.Chance(0.5f)) p.nade = own.nade;
            if (r.Chance(0.5f)) p.pace = own.pace;
            p.stay = own.stay;
            p.hurtAt = own.hurtAt;
            p.Fit(map);
        }

        // ------------------------------------------------------------------ finding the persons
        private static readonly string[] IdNames = { "id", "bot", "person", "player", "name", "who", "key", "letter" };

        private static int KeyOf(string raw, IReadOnlyList<string> keys)
        {
            if (string.IsNullOrWhiteSpace(raw)) return -1;
            string s = raw.Trim();
            for (int i = 0; i < keys.Count; i++) if (string.Equals(keys[i], s, StringComparison.OrdinalIgnoreCase)) return i;
            if (s.Length > 40) return -1;
            foreach (var part in s.Split(new[] { ' ', ':', '-', '_', '.', '(', ')', '"', '\'', '#', '/' }, StringSplitOptions.RemoveEmptyEntries))
                for (int i = 0; i < keys.Count; i++) if (string.Equals(keys[i], part, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private static void Collect(LlmNode n, IReadOnlyList<string> keys, LlmNode[] bodies, int depth)
        {
            if (n == null || depth > 6) return;
            if (n.IsList)
            {
                bool named = false;
                foreach (var it in n.items) if (it.IsObject && IdOf(it, keys) >= 0) named = true;
                if (named) { foreach (var it in n.items) Collect(it, keys, bodies, depth + 1); return; }
                // a list without names: in the order of the prompt, if it holds one plan for everybody
                if (n.items.Count == keys.Count)
                    for (int i = 0; i < keys.Count; i++)
                        if (bodies[i] == null && KnownWords(n.items[i]) >= FewestWords) bodies[i] = n.items[i];
                foreach (var it in n.items) if (it.IsObject && KnownWords(it) < FewestWords) Collect(it, keys, bodies, depth + 1);
                return;
            }
            if (!n.IsObject) return;
            int self = IdOf(n, keys);
            if (self >= 0)
            {
                var body = Lone(n, 0);
                if (body != null && bodies[self] == null) { bodies[self] = body; return; }
            }
            foreach (var m in n.members)
            {
                if (!m.Value.IsObject && !m.Value.IsList) continue;
                int k = KeyOf(m.Key, keys);
                if (k >= 0 && m.Value.IsObject)
                {
                    var body = Lone(m.Value, 0);
                    if (bodies[k] == null) { bodies[k] = body ?? m.Value; continue; }
                }
                if (KnownWords(m.Value) < FewestWords || m.Value.IsList) Collect(m.Value, keys, bodies, depth + 1);
            }
        }

        private static int IdOf(LlmNode n, IReadOnlyList<string> keys)
        {
            foreach (string name in IdNames)
            {
                var v = n.Get(name);
                if (v == null || v.kind != LlmNode.Kind.Text) continue;
                int k = KeyOf(v.text, keys);
                if (k >= 0) return k;
            }
            return -1;
        }

        /// <summary>The plan inside an object, also when it is wrapped once more ({"A":{"plan":{...}}}).</summary>
        private static LlmNode Lone(LlmNode n, int depth)
        {
            if (n == null || depth > 3) return null;
            if (n.IsObject)
            {
                if (KnownWords(n) >= FewestWords) return n;
                foreach (var m in n.members)
                {
                    var inner = m.Value.IsObject || m.Value.IsList ? Lone(m.Value, depth + 1) : null;
                    if (inner != null) return inner;
                }
            }
            else if (n.IsList && n.items.Count == 1) return Lone(n.items[0], depth + 1);
            return null;
        }

        private static readonly string[] Fields =
        {
            "go", "stay", "near", "far", "many", "unseen", "hurt", "hurtAt", "ammo", "lost", "heard", "quiet", "nade", "nadeFor", "pace", "change"
        };

        private static int KnownWords(LlmNode n)
        {
            if (n == null || !n.IsObject) return 0;
            int c = 0;
            foreach (string f in Fields) if (Field(n, f) != null) c++;
            return c;
        }

        // other names a model may give a field
        private static readonly Dictionary<string, string[]> Aliases = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "go", new[] { "places", "route", "goto", "where" } },
            { "near", new[] { "close", "seeNear", "see_near" } },
            { "far", new[] { "seeFar", "see_far", "long" } },
            { "many", new[] { "several", "group", "more" } },
            { "unseen", new[] { "shot", "hit", "shotAt", "shot_at" } },
            { "hurtAt", new[] { "hurt_at", "hurtat", "hurtBelow" } },
            { "ammo", new[] { "lowAmmo", "low_ammo", "reload" } },
            { "lost", new[] { "lostSight", "lost_sight", "gone" } },
            { "heard", new[] { "hear", "noise", "sound" } },
            { "nade", new[] { "nades", "grenade", "grenades", "frag", "frags" } },
            { "nadeFor", new[] { "nade_for", "nadesFor", "grenadeFor", "grenadesFor" } },
            { "pace", new[] { "speed" } },
            { "change", new[] { "changeWhen", "change_when", "until" } }
        };

        private static LlmNode Field(LlmNode n, string name)
        {
            var v = n.Get(name);
            if (v == null && Aliases.TryGetValue(name, out var others))
                foreach (string o in others) { v = n.Get(o); if (v != null) break; }
            return v == null || v.kind == LlmNode.Kind.Null ? null : v;
        }

        // ------------------------------------------------------------------ words
        private struct Stem<T> { public string s; public T v; }

        private static Stem<T>[] Stems<T>(params (T v, string stems)[] groups)
        {
            var list = new List<Stem<T>>();
            foreach (var g in groups)
                foreach (string s in g.stems.Split(' ')) list.Add(new Stem<T> { s = s, v = g.v });
            return list.ToArray();
        }

        private static readonly Stem<PlanNear>[] NearWords = Stems(
            (PlanNear.Push, "push rush charg attack clos advanc forward press aggress chas slid"),
            (PlanNear.Strafe, "straf dodg fight shoot duel stand side jiggl danc jump circl"),
            (PlanNear.Back, "back retreat away fall cover withdr kit leav run disengag hid"));
        private static readonly Stem<PlanFar>[] FarWords = Stems(
            (PlanFar.Hold, "hold stay aim shoot snip wait fight tap"),
            (PlanFar.Peek, "peek jiggl cover corner"),
            (PlanFar.Close, "clos push approach advanc rush forward flank"),
            (PlanFar.Leave, "leav avoid run away back retreat ignor disengag"));
        private static readonly Stem<PlanMany>[] ManyWords = Stems(
            (PlanMany.Fight, "fight push attack shoot spray rush hold"),
            (PlanMany.Cover, "cover hid corner back wait"),
            (PlanMany.Leave, "leav run away retreat avoid disengag escap flee"));
        private static readonly Stem<PlanUnseen>[] UnseenWords = Stems(
            (PlanUnseen.Turn, "turn look face fight search shoot spin return"),
            (PlanUnseen.Cover, "cover hid corner duck"),
            (PlanUnseen.Run, "run leav mov sprint away escap jump keep flee"));
        private static readonly Stem<PlanHurt>[] HurtWords = Stems(
            (PlanHurt.Cover, "cover hid heal back retreat wait"),
            (PlanHurt.Fight, "fight push attack stand shoot keep"),
            (PlanHurt.Run, "run leav away escap flee sprint"));
        private static readonly Stem<PlanAmmo>[] AmmoWords = Stems(
            (PlanAmmo.Cover, "cover hid reload back safe"),
            (PlanAmmo.Fight, "fight keep shoot push swap switch pistol"),
            (PlanAmmo.Away, "away run leav retreat escap"));
        private static readonly Stem<PlanLost>[] LostWords = Stems(
            (PlanLost.Chase, "chas push follow hunt rush go"),
            (PlanLost.Wait, "wait hold aim stay listen camp peek"),
            (PlanLost.Flank, "flank around side circl"),
            (PlanLost.Leave, "leav ignor mov away roam forget"),
            (PlanLost.Watch, "watch keep prefir straf shuffl"));
        private static readonly Stem<PlanHeard>[] HeardWords = Stems(
            (PlanHeard.Go, "go check investig push hunt toward attack chas"),
            (PlanHeard.Wait, "wait hold listen stay aim stop prefire"),
            (PlanHeard.Pass, "pass ignor avoid leav keep away roam"));
        private static readonly Stem<PlanQuiet>[] QuietWords = Stems(
            (PlanQuiet.Roam, "roam mov walk explor patrol run"),
            (PlanQuiet.Listen, "listen wait hold stay camp stop"),
            (PlanQuiet.Centre, "cent middl mid"),
            (PlanQuiet.Edge, "edg side outer border flank"),
            (PlanQuiet.Seek, "seek search hunt spawn push find chas look"));
        private static readonly Stem<PlanNades>[] NadeWords = Stems(
            (PlanNades.None, "none no never zero not false"),
            (PlanNades.Rare, "rare few seldom littl low onc"),
            (PlanNades.Some, "som normal medium moder averag occas"),
            (PlanNades.Often, "oft many lot alway high frequen spam max true"));
        private static readonly Stem<PlanNadeFor>[] NadeForWords = Stems(
            (PlanNadeFor.Flush, "flush camp hid cover clear room lost"),
            (PlanNadeFor.Corner, "corner door entr pre peek check"),
            (PlanNadeFor.Group, "group many crowd cluster multi team"),
            (PlanNadeFor.Escape, "escap retreat run away back hurt"));
        private static readonly Stem<PlanPace>[] PaceWords = Stems(
            (PlanPace.Slow, "slow walk quiet sneak careful calm"),
            (PlanPace.Normal, "normal medium stead moder jog mix"),
            (PlanPace.Fast, "fast run sprint quick rush high"));
        private static readonly Stem<PlanChange>[] ChangeWords = Stems(
            (PlanChange.Death, "death die dead killed respawn"),
            (PlanChange.Kill, "kill frag win"),
            (PlanChange.Quiet, "quiet empty nobody silen bor calm"),
            (PlanChange.Losing, "los behind score trail"));

        private static IEnumerable<string> Tokens(LlmNode n)
        {
            if (n == null) yield break;
            if (n.IsList)
            {
                foreach (var it in n.items) foreach (string t in Tokens(it)) yield return t;
                yield break;
            }
            if (n.IsObject)
            {
                foreach (var m in n.members) foreach (string t in Tokens(m.Value)) yield return t;
                yield break;
            }
            string s = n.AsText().ToLowerInvariant();
            int from = -1;
            for (int i = 0; i <= s.Length; i++)
            {
                bool letter = i < s.Length && char.IsLetter(s[i]);
                if (letter && from < 0) from = i;
                else if (!letter && from >= 0) { yield return s.Substring(from, i - from); from = -1; }
            }
        }

        private static bool Matches(string token, string stem) =>
            stem.Length <= 2 ? token == stem : token.StartsWith(stem, StringComparison.Ordinal);

        private static bool Word<T>(LlmNode n, Stem<T>[] table, ref T v)
        {
            foreach (string t in Tokens(n))
                foreach (var s in table)
                    if (Matches(t, s.s)) { v = s.v; return true; }
            return false;
        }

        private static bool Flags(LlmNode n, Stem<PlanNadeFor>[] table, ref PlanNadeFor v)
        {
            PlanNadeFor sum = PlanNadeFor.Nothing;
            foreach (string t in Tokens(n))
                foreach (var s in table) if (Matches(t, s.s)) { sum |= s.v; break; }
            if (sum == PlanNadeFor.Nothing) return false;
            v = sum;
            return true;
        }

        private static bool Flags(LlmNode n, Stem<PlanChange>[] table, ref PlanChange v)
        {
            PlanChange sum = PlanChange.Nothing;
            foreach (string t in Tokens(n))
                foreach (var s in table) if (Matches(t, s.s)) { sum |= s.v; break; }
            if (sum == PlanChange.Nothing) return false;
            v = sum;
            return true;
        }

        private static bool Places(LlmNode n, MindMap map, ref int[] go)
        {
            if (n == null || map == null || map.Count == 0) return false;
            var list = new List<int>();
            void One(LlmNode v)
            {
                if (v.IsList) { foreach (var it in v.items) One(it); return; }
                if (v.kind == LlmNode.Kind.Number) { Add((int)v.number - 1); return; }
                string s = v.AsText();
                bool any = false;
                for (int i = 0; i < s.Length; i++)
                {
                    if ((s[i] != 'P' && s[i] != 'p') || (i > 0 && char.IsLetterOrDigit(s[i - 1]))) continue;
                    int j = i + 1;
                    while (j < s.Length && (s[j] == ' ' || s[j] == '-' || s[j] == '#')) j++;
                    int from = j;
                    while (j < s.Length && char.IsDigit(s[j])) j++;
                    if (j == from || j - from > 2) continue;
                    any = true;
                    Add(int.Parse(s.Substring(from, j - from), CultureInfo.InvariantCulture) - 1);
                    i = j - 1;
                }
                if (any) return;
                if (int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int num)) { Add(num - 1); return; }
                // by its description
                for (int i = 0; i < map.Count; i++)
                    if (s.Length > 3 && s.IndexOf(map.places[i].about, StringComparison.OrdinalIgnoreCase) >= 0) { Add(i); return; }
            }
            void Add(int i)
            {
                if (i >= 0 && i < map.Count && (list.Count == 0 || list[list.Count - 1] != i)) list.Add(i);
            }
            One(n);
            if (list.Count == 0) return false;
            go = list.ToArray();
            return true;
        }

        private static LlmPlan ReadPlan(LlmNode n, MindMap map, LlmPlan own)
        {
            var p = own.Copy();
            p.fromModel = true;
            int read = 0, mine = 0;
            void Count(bool ok) { if (ok) read++; else mine++; }

            Count(Places(Field(n, "go"), map, ref p.go));
            var stay = Field(n, "stay");
            bool hasStay = stay != null && stay.AsNumber(out double sec) && sec >= 0 && sec < 600;
            if (hasStay) { stay.AsNumber(out sec); p.stay = (float)sec; }
            Count(hasStay);
            Count(Word(Field(n, "near"), NearWords, ref p.near));
            Count(Word(Field(n, "far"), FarWords, ref p.far));
            Count(Word(Field(n, "many"), ManyWords, ref p.many));
            Count(Word(Field(n, "unseen"), UnseenWords, ref p.unseen));
            Count(Word(Field(n, "hurt"), HurtWords, ref p.hurt));
            var at = Field(n, "hurtAt");
            bool hasAt = at != null && at.AsNumber(out double pct) && pct > 0 && pct <= 100;
            if (hasAt)
            {
                at.AsNumber(out pct);
                p.hurtAt = (float)(pct <= 1.0 ? pct : pct / 100.0);
            }
            Count(hasAt);
            Count(Word(Field(n, "ammo"), AmmoWords, ref p.ammo));
            Count(Word(Field(n, "lost"), LostWords, ref p.lost));
            Count(Word(Field(n, "heard"), HeardWords, ref p.heard));
            Count(Word(Field(n, "quiet"), QuietWords, ref p.quiet));
            Count(Word(Field(n, "nade"), NadeWords, ref p.nade));
            Count(Word(Field(n, "pace"), PaceWords, ref p.pace));
            Count(Flags(Field(n, "change"), ChangeWords, ref p.change));
            Flags(Field(n, "nadeFor"), NadeForWords, ref p.nadeFor);        // not counted: an extra
            if (read < FewestWords) return null;
            p.wordsRead = read;
            p.wordsOwn = mine;
            string me = n.Get("me")?.AsText(), why = n.Get("why")?.AsText();
            if (!string.IsNullOrWhiteSpace(me)) p.me = me;
            p.why = why ?? "";
            p.Fit(map);
            if (p.go.Length == 0) p.go = (int[])own.go.Clone();
            return p;
        }
    }
}

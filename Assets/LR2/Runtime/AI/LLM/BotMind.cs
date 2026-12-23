using System;
using System.Collections.Generic;
using System.Globalization;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace LR2.AI.LLM
{
    /// <summary>What the LLM bots of one match share: the seed their people are drawn from, the places of the map, and the numbers
    /// (E1, E2, ...) by which everybody is called in the prompts.</summary>
    public static class MindMatch
    {
        private static Scene _scene;
        private static bool _begun, _on;
        private static float _mapTriedAt = -99f;
        private static int _mapTries;
        private static readonly Dictionary<Combatant, string> Names = new Dictionary<Combatant, string>();
        private static readonly Dictionary<BotController, HumanPopulation.Draw> Draws = new Dictionary<BotController, HumanPopulation.Draw>();
        private static readonly List<Vector3> Places = new List<Vector3>();

        public static readonly List<BotMind> Minds = new List<BotMind>();
        public static int Seed { get; private set; }
        public static MindMap Map { get; private set; } = new MindMap();
        /// <summary>True when the LLM bots of this match have a mind of their own (mode Person), false in the three old modes.</summary>
        public static bool On => _begun && _on;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Forget();
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        /// <summary>The people go with their match: the next one may have no LLM bot, and nothing would clear them there (Meta asks
        /// <see cref="AnyPeople"/>). When the next match has already begun with its own people, they stay.</summary>
        private static void OnSceneUnloaded(Scene s)
        {
            if (_begun && s == _scene) Forget();
        }

        private static void Forget()
        {
            foreach (var m in Minds) m.Dispose();
            Minds.Clear();
            Names.Clear();
            Draws.Clear();
            Places.Clear();
            Map = new MindMap();
            _begun = _on = false;
            _mapTriedAt = -99f;
            _mapTries = 0;
        }

        private static bool Begin(BotController bot)
        {
            if (!LR2Edition.Research || bot == null) return false;
            var scene = bot.gameObject.scene;
            if (!_begun || scene != _scene)
            {
                if (!Application.isPlaying) return false;
                Forget();
                _scene = scene;
                _begun = true;
                var mode = LLMCommanderConfig.Mode();
                _on = (mode == LlmIntegrationMode.Person || mode == LlmIntegrationMode.Off) && !MatchManager.IsAimLabActive;
                Seed = PickSeed();
            }
            return true;
        }

        /// <summary>The dice of the person behind this LLM bot; every bot of the match has other ones. Null outside a match.</summary>
        internal static HumanPopulation.Draw DrawFor(BotController bot)
        {
            if (!Begin(bot)) return null;
            if (!Draws.TryGetValue(bot, out var d)) Draws[bot] = d = HumanPopulation.Make(Seed, Draws.Count);
            return d;
        }

        /// <summary>The mind of this bot, or null when the match runs one of the old modes. Cheap: it is asked on every call.</summary>
        internal static BotMind Make(BotController bot)
        {
            if (!Begin(bot) || !_on) return null;
            var mind = new BotMind(bot, Minds.Count, Seed);
            Minds.Add(mind);
            return mind;
        }

        /// <summary>Makes the minds and reads the places during the countdown, so the first moment of the fight does not pay for it. True when
        /// there is nothing left to do.</summary>
        internal static bool Prepare()
        {
            if (Combatant.All.Count == 0) return false;
            bool any = false;
            for (int i = 0; i < Combatant.All.Count; i++)
            {
                var c = Combatant.All[i];
                if (c == null || !c.IsBot) continue;
                var b = c.GetComponent<BotController>();
                if (b == null || b.Archetype != BotArchetype.LlmEnhanced) continue;
                if (b.Mind == null) return true;                     // an old mode: no minds, no places
                any = true;
            }
            return !any || MapReady();
        }

        /// <summary>True when an LLM bot has been in this match.</summary>
        public static bool AnyPeople => _begun && Draws.Count > 0;

        /// <summary>Everybody drawn for this match with his numbers, for Meta; in the old modes without a mind.</summary>
        public static string PeopleJson()
        {
            var sb = new System.Text.StringBuilder("[");
            foreach (var bot in Draws.Keys)
            {
                if (bot == null || bot.Person == null) continue;
                if (sb.Length > 1) sb.Append(',');
                var mind = Minds.Find(m => m.bot == bot);
                if (mind != null) { sb.Append(mind.ToJson()); continue; }
                sb.Append("{\"actor\":\"").Append(LlmJson.Escape(bot.Combatant != null ? bot.Combatant.DisplayName : "")).Append("\",\"tier\":")
                  .Append(LlmJson.Number(Math.Round(bot.DifficultyTier, 2))).Append(",\"body\":\"").Append(BotController.PeopleOn ? "own" : "fitted")
                  .Append("\",\"person\":").Append(bot.Person.ToJson()).Append('}');
            }
            return sb.Append(']').ToString();
        }

        /// <summary>The same people again with <c>-lr2LlmSeed</c>, others in every match of a session, others every time elsewhere.</summary>
        private static int PickSeed()
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (string.Equals(a[i], "-lr2LlmSeed", StringComparison.OrdinalIgnoreCase) && int.TryParse(a[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                    return n;
            if (ExperimentSessionRunner.IsSessionActive)
                return MindRandom.Combine(ExperimentSessionRunner.SessionNumId, ExperimentSessionRunner.CurrentQueueIndex + 1);
            return MindRandom.Combine(Environment.TickCount, (int)(DateTime.UtcNow.Ticks >> 12));
        }

        /// <summary>The places of the map; false while the floor of the map is not ready yet.</summary>
        internal static bool MapReady()
        {
            if (Map.Count > 0) return true;
            if (_mapTries >= 10) return true;                        // a map without any point: the minds work without places
            float t = Time.unscaledTime;
            if (t - _mapTriedAt < 0.5f) return false;
            _mapTriedAt = t;
            _mapTries++;
            var spots = new List<MindSpot>();
            void Add(Vector3 p, float weight, bool high, bool narrow, bool spawn)
            {
                if (!NavMesh.SamplePosition(p, out var hit, 2.5f, NavMesh.AllAreas)) return;
                spots.Add(new MindSpot
                {
                    x = hit.position.x, y = hit.position.y, z = hit.position.z, weight = weight, high = high, narrow = narrow, spawn = spawn,
                    inside = Physics.Raycast(hit.position + Vector3.up * 1.2f, Vector3.up, 9f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                });
            }
            foreach (var tp in TacticalPoint.All)
                if (tp != null) Add(tp.transform.position, tp.weight, tp.type == TacticalPointType.Overlook || tp.type == TacticalPointType.Sniper, tp.type == TacticalPointType.Choke, false);
            foreach (var sp in SpawnPoint.All)
                if (sp != null) Add(sp.transform.position, 0.3f, false, false, true);
            KeepReachable(spots);
            Map = MindMap.Build(spots);
            Places.Clear();
            foreach (var p in Map.places) Places.Add(new Vector3(p.x, p.y, p.z));
            return Map.Count > 0 || _mapTries >= 10;
        }

        /// <summary>Only places one can walk to: a plan must not send anybody to a roof without stairs.</summary>
        private static void KeepReachable(List<MindSpot> spots)
        {
            int from = spots.FindIndex(s => s.spawn);
            if (from < 0) return;
            var start = new Vector3(spots[from].x, spots[from].y, spots[from].z);
            var path = new NavMeshPath();
            var good = spots.FindAll(s => NavMesh.CalculatePath(start, new Vector3(s.x, s.y, s.z), NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete);
            if (good.Count < 3) return;                              // the first spawn is cut off, or the floor is in pieces: keep all
            spots.Clear();
            spots.AddRange(good);
        }

        public static Vector3 PlacePos(int i) => i >= 0 && i < Places.Count ? Places[i] : Vector3.zero;

        /// <summary>Everybody has a number instead of a name: no player name leaves this PC and the model cannot tell who is a person.</summary>
        internal static string NameOf(Combatant c)
        {
            if (c == null) return "somebody";
            if (!Names.TryGetValue(c, out string n)) Names[c] = n = "E" + (Names.Count + 1).ToString(CultureInfo.InvariantCulture);
            return n;
        }
    }

    /// <summary>
    /// The game side of one LLM bot's head: it brings what the bot sees, hears and feels to <see cref="MindCore"/>, keeps what this
    /// person could remember (never what he could not know), and tells the prompt about him. <see cref="TacticalBotBrain"/> carries
    /// out what the core decides. Made for LLM bots in the mode Person only; in the old modes there is none.
    /// </summary>
    public sealed class BotMind
    {
        public readonly BotController bot;
        /// <summary>The letter in the prompt: A, B, ...</summary>
        public readonly string key;
        public readonly int index;
        public readonly LlmPerson person;

        /// <summary>Null until the map is ready (the first moments of a match).</summary>
        public MindCore core { get; private set; }
        /// <summary>Counts his lives; the brain starts anew with each.</summary>
        public int Life { get; private set; }

        // ------------------------------------------------------------------ what he knows
        public Combatant LastSeenWho { get; private set; }
        public Vector3 LastSeenPos { get; private set; }
        public Vector3 LastSeenVelocity { get; private set; }
        public float LastSeenAt { get; private set; } = -1e6f;
        /// <summary>Where he believes the last shots at him came from; never the true place.</summary>
        public Vector3 ShotFrom { get; private set; }
        public float ShotAt { get; private set; } = -1e6f;
        public Vector3 HeardPos { get; private set; }
        public float HeardAt { get; private set; } = -1e6f;
        public bool HeardGun { get; private set; }

        private struct Guess { public Vector3 pos; public float at, drawnAt; public int hits; }
        private struct Memory { public int place; public float at; }
        private readonly Dictionary<Combatant, Guess> _guesses = new Dictionary<Combatant, Guess>();
        private readonly Dictionary<Combatant, Memory> _seen = new Dictionary<Combatant, Memory>();
        private readonly List<(float at, string text)> _happened = new List<(float, string)>();
        private static readonly List<ThreatRecord> Threats = new List<ThreatRecord>();
        private readonly MindRandom _dice;                           // for what his senses make of the world
        private readonly SoldierLife _life;
        private float _nextStep, _nextSlow, _lastUnseenNote = -99f;
        private int _stamp;
        private MindSituation _situation;

        internal BotMind(BotController bot, int index, int matchSeed)
        {
            this.bot = bot;
            this.index = index;
            key = LlmPrompt.Letter(index);
            person = bot.Person;
            _dice = new MindRandom(MindRandom.Combine(person.seed, 4711 + index));
            _life = new SoldierLife(this);
        }

        internal void Dispose() => _life.End();

        /// <summary>How much more or less than usual he runs with the plan he has.</summary>
        public float SprintScale => core != null ? core.SprintScale : 1f;

        // ================================================================ every moment
        /// <summary>Takes in the situation, about 20 times a second. True when he has just made up his mind about something.</summary>
        public bool Step(float now)
        {
            if (now < _nextStep) return false;
            _nextStep = now + 0.05f;
            var bb = bot.Blackboard;
            var senses = bot.Perception;
            if (bb == null || senses == null) return false;
            if (core == null)
            {
                if (!MindMatch.MapReady()) return false;
                core = new MindCore(person, MindMatch.Map, person.seed);
                senses.MemorySeconds = 8f + 9f * person.awareness;
                core.OnRespawn(now);
            }

            float seenAt = -1e6f;
            int lately = 0;
            senses.CopyThreatsNonAlloc(Threats);
            foreach (var r in Threats)
            {
                if (r.visible || now - r.lastSeenTime < 2.5f) lately++;
                if (r.visible) Remember(r.combatant, r.combatant.Position, now);
                if (r.visible) seenAt = now;
                else if (r.lastSeenTime > seenAt) seenAt = r.lastSeenTime;
            }
            bool sees = bb.targetVisible && bb.target != null;
            if (sees)
            {
                LastSeenWho = bb.target;
                LastSeenPos = bb.target.Position;
                LastSeenVelocity = bb.target.Velocity;
                LastSeenAt = now;
            }
            if (now >= _nextSlow)
            {
                _nextSlow = now + 0.7f;
                LookAround(now);
            }

            var s = new MindSense
            {
                now = now,
                health = bb.health01,
                ammo = bb.ammo01,
                reloading = bb.isReloading,
                sees = sees,
                distance = bb.targetDistance,
                seenLately = lately,
                knowsOne = LastSeenWho != null && LastSeenWho.IsAlive && now - LastSeenAt < 12f,
                sinceSeen = now - seenAt,
                sinceHit = now - bb.lastDamageTime,
                sinceMiss = now - senses.LastNearMissTime,
                sinceHeard = now - HeardAt,
                heardDistance = Vector3.Distance(bb.position, HeardPos),
                placeDistance = core.Place >= 0 ? Way(bb.position, MindMatch.PlacePos(core.Place)) : 1e6f,
                noiseDistance = Vector3.Distance(bb.position, HeardPos),
                situation = _situation
            };
            core.Step(s);

            unchecked
            {
                int stamp = core.FightSerial * 2 + (core.Overlooks ? 1 : 0);
                stamp = stamp * 31 + (int)core.Fight;
                stamp = stamp * 31 + core.HurtSerial * 2 + (core.Hurt ? 1 : 0);
                stamp = stamp * 31 + core.UnseenSerial * 2 + (core.Unseen ? 1 : 0);
                stamp = stamp * 31 + core.LostSerial * 2 + (core.Lost ? 1 : 0);
                stamp = stamp * 31 + core.HeardSerial * 2 + (core.Heard ? 1 : 0);
                stamp = stamp * 31 + core.AmmoSerial * 2 + (core.LowAmmo ? 1 : 0);
                stamp = stamp * 31 + core.PlaceSerial * 2 + (core.Staying ? 1 : 0);
                bool changed = stamp != _stamp;
                _stamp = stamp;
                if (core.Unseen && now - _lastUnseenNote > 12f)
                {
                    _lastUnseenNote = now;
                    Note(now, "shot at from around " + PlaceName(ShotFrom) + ", saw nobody");
                }
                return changed;
            }
        }

        private static float Way(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz) + Mathf.Abs(a.y - b.y) * 1.2f;
        }

        /// <summary>The slow things: where he is, how the match stands (the score is open to everybody).</summary>
        private void LookAround(float now)
        {
            var me = bot.Combatant;
            _situation.here = MindMatch.Map.Nearest(bot.transform.position.x, bot.transform.position.y, bot.transform.position.z);
            _situation.knowsEnemy = LastSeenWho != null && LastSeenWho.IsAlive && now - LastSeenAt < 25f;
            Vector3 foe = _situation.knowsEnemy ? LastSeenPos : HeardPos;
            if (!_situation.knowsEnemy && now - HeardAt < 12f) _situation.knowsEnemy = true;
            _situation.enemyX = foe.x;
            _situation.enemyZ = foe.z;
            int best = 0;
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i] != me && all[i].stats != null && all[i].Team != TeamId.Hostile) best = Mathf.Max(best, all[i].stats.kills);
            _situation.behind = me != null && me.stats != null ? best - me.stats.kills : 0;
        }

        // ================================================================ senses (called by BotPerception)
        /// <summary>Where he thinks a shot came from that hit or nearly hit him. The direction is about right, the distance hardly;
        /// more shots from the same gun make it better.</summary>
        internal Vector3 GuessShot(Combatant shooter, Vector3 truth, float now)
        {
            _guesses.TryGetValue(shooter, out var g);
            bool same = g.hits > 0 && now - g.at < 3f;
            int hits = same ? g.hits + 1 : 1;
            Vector3 pos = g.pos;
            float drawnAt = g.drawnAt;
            if (!same || now - g.drawnAt > 0.7f)
            {
                pos = Blur(truth, 1.25f / Mathf.Sqrt(hits), true);
                drawnAt = now;
            }
            _guesses[shooter] = new Guess { pos = pos, at = now, drawnAt = drawnAt, hits = hits };
            ShotFrom = pos;
            ShotAt = now;
            return pos;
        }

        /// <summary>Whether he takes in this sound at all: a shot always, steps the better the closer and the more he listens.</summary>
        internal bool Notices(NoiseType type, float distance, float radius)
        {
            if (type == NoiseType.Gunshot || type == NoiseType.Explosion) return true;
            float near = 1f - Mathf.Clamp01(distance / Mathf.Max(1f, radius));
            return _dice.Chance(0.15f + 0.55f * person.awareness + 0.5f * near);
        }

        internal Vector3 GuessSound(Vector3 truth, NoiseType type, float now)
        {
            Vector3 pos = Blur(truth, type == NoiseType.Gunshot || type == NoiseType.Explosion ? 0.8f : 0.65f, false);
            // he goes on with the first idea he had of the place while the same noise goes on
            if (now - HeardAt < 1.2f && (pos - HeardPos).sqrMagnitude < 64f) pos = Vector3.Lerp(HeardPos, pos, 0.35f);
            HeardPos = pos;
            HeardAt = now;
            HeardGun = type == NoiseType.Gunshot;
            return pos;
        }

        /// <summary>A call of a team mate: rough and late, and sometimes not taken in.</summary>
        internal bool TakesCall(out float delay, out Vector3 error)
        {
            delay = _dice.LogNormal(1.1f + 0.5f * person.decideSec, 0.4f, 0.6f, 3.5f);
            error = new Vector3(_dice.Range(-3.5f, 3.5f), 0f, _dice.Range(-3.5f, 3.5f));
            return _dice.Chance(0.35f + 0.55f * person.awareness);
        }

        private Vector3 Blur(Vector3 truth, float scale, bool distanceUnknown)
        {
            Vector3 me = bot.transform.position;
            Vector3 to = truth - me;
            float high = to.y;
            to.y = 0f;
            float d = to.magnitude;
            if (d < 0.5f) return truth;
            float turn = _dice.Gauss() * person.directionErrorDeg * scale;
            float seems = d * Mathf.Exp(_dice.Gauss() * person.distanceErrorSigma * scale);
            if (distanceUnknown) seems = Mathf.Exp(Mathf.Lerp(Mathf.Log(seems), Mathf.Log(15f), 0.45f));   // a hit does not tell how far the gun is
            Vector3 at = me + Quaternion.AngleAxis(turn, Vector3.up) * (to / d) * Mathf.Clamp(seems, 2f, 70f);
            at.y = me.y + high;
            return NavMesh.SamplePosition(at, out var hit, 5f, NavMesh.AllAreas) ? hit.position : at;
        }

        private void Remember(Combatant c, Vector3 at, float now) =>
            _seen[c] = new Memory { place = MindMatch.Map.Nearest(at.x, at.y, at.z), at = now };

        // ================================================================ events of the match
        /// <summary>Listens to the events of the match for one bot and lets go when the bot is gone.</summary>
        private sealed class SoldierLife
        {
            private readonly BotMind _m;
            private readonly LR2.Characters.SoldierController _soldier;

            public SoldierLife(BotMind m)
            {
                _m = m;
                _soldier = m.bot.Soldier != null ? m.bot.Soldier : m.bot.GetComponent<LR2.Characters.SoldierController>();
                GameEvents.Killed += OnKilled;
                if (_soldier != null) _soldier.Respawned += OnRespawned;
            }

            public void End()
            {
                GameEvents.Killed -= OnKilled;
                if (_soldier != null) _soldier.Respawned -= OnRespawned;
            }

            private void OnKilled(KillEvent e)
            {
                if (_m.bot == null) { End(); return; }
                _m.Killed(e);
            }

            private void OnRespawned(LR2.Characters.SoldierController s)
            {
                if (_m.bot != null) _m.Respawned();
            }
        }

        private void Killed(KillEvent e)
        {
            float now = Time.time;
            var me = bot.Combatant != null ? bot.Combatant : bot.GetComponent<Combatant>();
            if (e.victim != null) { _seen.Remove(e.victim); _guesses.Remove(e.victim); }
            if (e.victim != null && e.victim == me)
            {
                bool saw = e.killer != null && e.killer == LastSeenWho && now - LastSeenAt < 3f;
                if (e.killer != null && e.killer != me)
                    Note(now, "killed by " + MindMatch.NameOf(e.killer) + " (" + Mathf.RoundToInt(e.distance).ToString(CultureInfo.InvariantCulture) + " m" + (saw ? "" : ", did not see him before") + ")");
                else Note(now, "died without an enemy");
                core?.OnDeath(now);
            }
            else if (e.killer != null && e.killer == me && e.victim != null)
            {
                Note(now, "killed " + MindMatch.NameOf(e.victim) + " at " + PlaceName(e.victimPosition));
                core?.OnKill(now);
            }
        }

        private void Respawned()
        {
            Life++;
            LastSeenWho = null;
            LastSeenAt = HeardAt = ShotAt = -1e6f;
            _guesses.Clear();
            _nextStep = 0f;
            core?.OnRespawn(Time.time);
        }

        private void Note(float now, string text)
        {
            _happened.Add((now, text));
            if (_happened.Count > 8) _happened.RemoveAt(0);
        }

        // ================================================================ for the prompt
        internal static string PlaceName(Vector3 p)
        {
            int i = MindMatch.Map.Nearest(p.x, p.y, p.z);
            return i >= 0 ? MindMatch.Map.places[i].name : "somewhere";
        }

        internal MindSituation Situation => _situation;

        /// <summary>What the prompt may tell about him: only what he himself knows.</summary>
        internal PersonReport Report(float now)
        {
            var ci = CultureInfo.InvariantCulture;
            var bb = bot.Blackboard;
            var me = bot.Combatant;
            var r = new PersonReport
            {
                key = key,
                who = person.Describe(),
                alive = me != null && me.IsAlive,
                health = Mathf.RoundToInt(bb.health01 * 100f),
                magazine = Mathf.RoundToInt(bb.ammo01 * 100f),
                grenades = bot.Soldier != null ? bot.Soldier.GrenadesLeft : 0,
                here = _situation.here,
                plan = core != null ? core.Plan.Short(MindMatch.Map) : ""
            };
            if (me != null && me.stats != null)
            {
                r.kills = me.stats.kills;
                r.deaths = me.stats.deaths;
                r.rank = 1;
                foreach (var c in Combatant.All)
                {
                    if (c == null || c.stats == null || c.Team == TeamId.Hostile) continue;
                    r.of++;
                    if (c != me && c.stats.kills > r.kills) r.rank++;
                }
                var mm = MatchManager.Instance;
                if (mm != null && mm.IsTeamMode && me.Team != TeamId.None)
                {
                    r.teamScore = mm.GetTeamScore(me.Team);
                    r.otherScore = mm.GetBestOpponentScore(me);
                }
            }
            for (int i = _happened.Count - 1; i >= 0 && r.happened.Count < 4; i--)
                if (now - _happened[i].at < 90f) r.happened.Add(Mathf.RoundToInt(now - _happened[i].at).ToString(ci) + " s ago " + _happened[i].text);

            if (r.alive)
            {
                var known = new List<KeyValuePair<Combatant, Memory>>(_seen);
                known.Sort((a, b) => b.Value.at.CompareTo(a.Value.at));
                foreach (var kv in known)
                {
                    if (r.knows.Count >= 4) break;
                    if (kv.Key == null || !kv.Key.IsAlive || now - kv.Value.at > 40f) continue;
                    string place = kv.Value.place >= 0 ? MindMatch.Map.places[kv.Value.place].name : "somewhere";
                    int ago = Mathf.RoundToInt(now - kv.Value.at);
                    r.knows.Add(MindMatch.NameOf(kv.Key) + (ago < 1 ? " in view at " + place : " seen " + ago.ToString(ci) + " s ago at " + place));
                }
                if (now - HeardAt < 15f)
                    r.knows.Add((HeardGun ? "shots " : "steps ") + Mathf.RoundToInt(now - HeardAt).ToString(ci) + " s ago near " + PlaceName(HeardPos));
                if (me != null && me.Team != TeamId.None)
                {
                    var mates = new List<string>();
                    foreach (var c in Combatant.All)
                        if (c != null && c != me && c.Team == me.Team && c.IsAlive && mates.Count < 4) mates.Add(PlaceName(c.Position));
                    r.knows.Add(mates.Count > 0 ? "own people at " + string.Join(", ", mates) : "alone in his team at the moment");
                }
            }
            return r;
        }

        /// <summary>His own words for the gaps of an answer.</summary>
        internal LlmPlan OwnWords() =>
            core != null ? core.OwnNow(_situation) : LlmPlan.Own(person, MindMatch.Map, new MindSituation { here = -1 }, _dice);

        // ================================================================ for Meta
        public string ToJson()
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder(900);
            sb.Append("{\"key\":\"").Append(key).Append("\",\"actor\":\"").Append(LlmJson.Escape(bot != null && bot.Combatant != null ? bot.Combatant.DisplayName : "")).Append('"');
            sb.Append(",\"tier\":").Append(LlmJson.Number(bot != null ? Math.Round(bot.DifficultyTier, 2) : 0));
            sb.Append(",\"plansReceived\":").Append((core != null ? core.PlansReceived : 0).ToString(ci));
            sb.Append(",\"plansUsed\":").Append((core != null ? core.PlansUsed : 0).ToString(ci));
            sb.Append(",\"ownPlans\":").Append((core != null ? core.OwnPlans : 0).ToString(ci));
            sb.Append(",\"decisions\":").Append((core != null ? core.Decisions : 0).ToString(ci));
            sb.Append(",\"meanDecisionSec\":").Append(LlmJson.Number(core != null ? Math.Round(core.MeanDecisionSec, 3) : 0));
            sb.Append(",\"body\":\"").Append(BotController.PeopleOn ? "own" : "fitted").Append('"');
            if (core != null) sb.Append(",\"lastPlan\":").Append(core.Plan.ToJson(MindMatch.Map));
            return sb.Append(",\"person\":").Append(person.ToJson()).Append('}').ToString();
        }
    }
}

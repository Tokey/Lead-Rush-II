using System;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.AI
{
    public class ThreatRecord
    {
        public Combatant combatant;
        public Vector3 lastKnownPosition;
        public float lastSeenTime = -999f;
        public float lastHeardTime = -999f;
        public float lastFeltTime = -999f;    // a round of this enemy hit me or passed close
        public float detection;     // 0..1+, >= 1 means spotted
        public bool visible;
        public bool aware;
        public float awareSince = -999f;
        public bool attackedMe;

        public float LastInfoTime => Mathf.Max(lastSeenTime, lastHeardTime);
        /// <summary>Seen, or felt as a hit or a near miss. Not: heard somewhere, or told by a teammate.</summary>
        public float LastContactTime => Mathf.Max(lastSeenTime, lastFeltTime);
    }

    /// <summary>
    /// Bot senses: vision with a human-like detection meter, hearing (GameEvents.Noise), damage/near-miss awareness,
    /// team callouts (delayed sharing) and short-term memory of last known positions.
    /// </summary>
    public partial class BotPerception : IDisposable
    {
        private struct PendingShare
        {
            public Combatant enemy;
            public Vector3 position;
            public float applyAt;
        }

        private static event Action<TeamId, Combatant, Combatant, Vector3> TeamSighting;
        /// <summary>
        /// B331 stage 2: a teamed bot's sight meter has just filled on an enemy (team, spotter, enemy, where). The HUD
        /// shows it to that team as a spotted mark. Observer only: no bot reads it, so bot behaviour and the bench
        /// stay as they are. Not raised when a bot is shot (OnDamaged shares that too, but it is no sighting).
        /// </summary>
        public static event Action<TeamId, Combatant, Combatant, Vector3> TeamSpotted;

        private const float VisionInterval = 0.1f;
        private const float ShareDelay = 0.6f;

        private readonly BotController _bot;
        private readonly Combatant _self;
        private readonly Dictionary<Combatant, ThreatRecord> _threats = new Dictionary<Combatant, ThreatRecord>();
        private readonly List<PendingShare> _pending = new List<PendingShare>();
        private readonly List<Combatant> _toRemove = new List<Combatant>();
        private float _nextVision;

        public float MemorySeconds = 12f;
        public ThreatRecord BestThreat { get; private set; }
        public bool HasNoise { get; private set; }
        public Vector3 NoisePosition { get; private set; }
        public float NoiseTime { get; private set; } = -999f;
        public float LastNearMissTime { get; private set; } = -999f;
        public Vector3 LastDamageDirection { get; private set; }
        public int KnownEnemyCount { get; private set; }
        public IEnumerable<ThreatRecord> Threats => _threats.Values;
        public float NextVisionTime => _nextVision;
        public float VisionIntervalSeconds => VisionInterval;
        public float NoiseMemorySeconds => 10f;

        /// <summary>Populates <paramref name="destination"/> with active threat records without enumerator boxing.</summary>
        public void CopyThreatsNonAlloc(List<ThreatRecord> destination)
        {
            if (destination == null) return;
            destination.Clear();
            foreach (var kv in _threats)
                if (kv.Value != null) destination.Add(kv.Value);
        }

        public BotPerception(BotController bot)
        {
            _bot = bot;
            _self = bot.GetComponent<Combatant>();
            _nextVision = Time.time + UnityEngine.Random.value * VisionInterval; // stagger bots
            GameEvents.Noise += OnNoise;
            GameEvents.NearMiss += OnNearMiss;
            TeamSighting += OnTeamSighting;
            var h = bot.GetComponent<Health>();
            if (h != null) h.Damaged += OnDamaged;
        }

        public void Dispose()
        {
            GameEvents.Noise -= OnNoise;
            GameEvents.NearMiss -= OnNearMiss;
            TeamSighting -= OnTeamSighting;
            var h = _bot != null ? _bot.GetComponent<Health>() : null;
            if (h != null) h.Damaged -= OnDamaged;
        }

        public void Clear()
        {
            _threats.Clear();
            _pending.Clear();
            BestThreat = null;
            HasNoise = false;
            NoiseTime = -999f;
        }

        private bool IsFastHumanVision() =>
            _bot != null && _bot.Archetype != BotArchetype.DumbRobotic && _bot.ActiveProfile != null && _bot.ActiveProfile.fittedPlaystyle;

        public void Tick(float dt)
        {
            float now = Time.time;
            bool throttled = _bot != null && _bot.IsDistantOffscreenThrottled;
            float interval = (LR2.Game.MatchManager.IsAimLabActive || IsFastHumanVision()) ? 0.05f : (throttled ? 0.25f : VisionInterval);
            if (!throttled && _nextVision > now + interval)
                _nextVision = now + interval;
            if (now >= _nextVision)
            {
                _nextVision = now + interval;
                UpdateVision(interval);
            }

            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (now < _pending[i].applyAt) continue;
                var p = _pending[i];
                _pending.RemoveAt(i);
                if (p.enemy == null || !p.enemy.IsAlive) continue;
                var rec = Get(p.enemy);
                if (now - rec.lastSeenTime > 0.5f)
                {
                    rec.lastKnownPosition = p.position;
                    rec.lastHeardTime = now;
                    rec.aware = true;
                    rec.detection = Mathf.Max(rec.detection, 0.5f);
                }
            }

            _toRemove.Clear();
            KnownEnemyCount = 0;
            foreach (var kv in _threats)
            {
                var r = kv.Value;
                // B320 12-18: a record that only sight has filled has no seen or heard time yet (-999), so the memory rule
                // dropped it in the tick it was made and the meter could never fill over several ticks. Live play and
                // network matches keep it while the meter is above zero (it drains at 0.5 per second without sight).
                if (kv.Key == null || !kv.Key.IsAlive || now - r.LastInfoTime > MemorySeconds && !r.visible && !(r.detection > 0f && KeepsFillingMeter()))
                    _toRemove.Add(kv.Key);
                else if (r.aware) KnownEnemyCount++;
            }
            foreach (var c in _toRemove) _threats.Remove(c);

            BestThreat = PickBest(now);
            if (CloseMatch.Directs) CloseMatch.Chose(_bot, BestThreat, now);
            if (HasNoise && now - NoiseTime > 10f) HasNoise = false;
        }

        // read once: the memory rule asks for every bot, enemy and frame
        private static readonly bool LiveSenses = !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2LiveSenses");

        /// <summary>Off in automated runs, whose old results were made without it, unless <c>-lr2LiveSenses</c> asks for the rule of live
        /// play (the bench does) or a network match is running.</summary>
        private static bool KeepsFillingMeter() => LiveSenses || LR2.Net.NetGame.Instance != null;

        private ThreatRecord Get(Combatant c)
        {
            if (!_threats.TryGetValue(c, out var r))
            {
                r = new ThreatRecord { combatant = c, lastKnownPosition = c.Position };
                _threats[c] = r;
            }
            return r;
        }

        private void UpdateVision(float step)
        {
            var diff = _bot.ActiveDifficulty;
            float range = diff != null ? diff.visionRange : 70f;
            float halfFov = (diff != null ? diff.fieldOfView : 110f) * 0.5f;
            float speedMul = diff != null ? diff.detectionSpeed : 1f;
            Vector3 eye = _self.EyePosition;
            Vector3 view = _self.ViewDirection.sqrMagnitude > 0.01f ? _self.ViewDirection : _bot.transform.forward;
            float now = Time.time;

            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || c == _self || !c.IsAlive || !_self.IsHostileTo(c)) continue;

                Vector3 toHead = c.HeadPosition - eye;
                float dist = toHead.magnitude;
                bool candidate = dist <= range;
                float angle = candidate ? Vector3.Angle(view, toHead) : 180f;
                bool inCone = angle <= halfFov || (dist < 6f && angle < 100f);
                bool los = candidate && inCone && (HasLos(eye, c.HeadPosition) || HasLos(eye, c.ChestPosition));

                _threats.TryGetValue(c, out var rec);
                if (los)
                {
                    rec ??= Get(c);
                    float rate;
                    if (LR2.Game.MatchManager.IsAimLabActive)
                    {
                        // Stationary AimLab range targets are unobstructed in front of the bay: crisp visual acquisition
                        // (human visuomotor reaction delay still runs in BotController._reactionReadyAt).
                        rate = 25f;
                    }
                    else if (IsFastHumanVision() && angle <= 24f)
                    {
                        // Foveal / parafoveal cone spots crisply (~50ms), while BotController models visuomotor reaction latency.
                        rate = 20f;
                    }
                    else if (IsFastHumanVision() && angle <= 55f)
                    {
                        // Natural peripheral human awareness (~0.22-0.32s) outside the central 48-degree cone.
                        rate = speedMul * (3.2f + 8.0f / Mathf.Max(dist, 2.0f));
                    }
                    else if (_bot != null && _bot.Archetype == BotArchetype.DumbRobotic)
                    {
                        rate = speedMul * 2.25f;
                    }
                    else
                    {
                        rate = speedMul * (0.9f + 9f / Mathf.Max(dist, 1.5f));
                        if (c.Velocity.sqrMagnitude > 4f) rate *= 1.35f;
                        if (now - c.LastLoudShotTime < 1f) rate *= 2.2f;
                        if (angle < 12f) rate *= 1.4f;
                        if (c.HeadPosition.y - c.Position.y < 1.3f) rate *= 0.7f; // crouched
                    }
                    rec.detection = Mathf.Min(1.25f, rec.detection + rate * step);
                    if (rec.detection >= 1f)
                    {
                        if (!rec.visible)
                        {
                            Share(c, c.Position);
                            if (_self.Team != TeamId.None && _self.Team != TeamId.Hostile) TeamSpotted?.Invoke(_self.Team, _self, c, c.Position);
                        }
                        rec.visible = true;
                        rec.lastSeenTime = now;
                        rec.lastKnownPosition = c.Position;
                        if (!rec.aware)
                        {
                            rec.aware = true;
                            rec.awareSince = now;
                        }
                    }
                }
                else if (rec != null)
                {
                    rec.visible = false;
                    rec.detection = Mathf.Max(0f, rec.detection - 0.5f * step);
                }
            }
        }

        private static bool HasLos(Vector3 from, Vector3 to)
        {
            return !Physics.Linecast(from, to, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)
                && LR2.World.LR2DustSim.Through(from, to) > LR2.World.LR2DustPlan.BotsSee;       // what hides them from the player hides the player from them
        }

        private ThreatRecord PickBest(float now)
        {
            ThreatRecord best = null, held = null;
            float bestScore = float.MinValue;
            Vector3 pos = _bot.transform.position;
            bool fastHuman = IsFastHumanVision();
            foreach (var r in _threats.Values)
            {
                if (!r.aware || r.combatant == null || !r.combatant.IsAlive) continue;
                float age = now - r.LastInfoTime;
                if (!r.visible && age > MemorySeconds) continue;
                float dist = Vector3.Distance(pos, r.lastKnownPosition);
                float score = (r.visible ? 100f : 0f) - dist * (fastHuman ? 1.15f : 0.6f) - age * 4f;
                if (r == BestThreat) score += (fastHuman ? 8f : 18f);             // hysteresis: keep current target
                if (r.attackedMe && now - r.lastSeenTime < 4f) score += 25f;
                if (CloseMatch.Directs)
                {
                    float bias = CloseMatch.TargetBias(_bot, r, now, BestThreat);      // 12-23: how many go for the player at once
                    if (float.IsNaN(bias)) continue;
                    score += bias;
                    if (bias < 0f && r.visible) held = r;
                }
                if (LR2.Game.MatchManager.IsAimLabActive)
                {
                    Vector3 view = _self.ViewDirection.sqrMagnitude > 0.01f ? _self.ViewDirection : _bot.transform.forward;
                    float ang = Vector3.Angle(view, r.lastKnownPosition - _self.EyePosition);
                    score -= ang * 0.85f; // pick nearest angular range target cleanly
                }
                else if (r.combatant.Team == TeamId.Hostile)
                {
                    score -= 10f;  // drones are lower priority than soldiers
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = r;
                }
            }
            if (held != null && best != null && !best.visible) return held;      // nobody looks past a player in plain view for somebody he remembers
            return best;
        }

        private void Share(Combatant enemy, Vector3 position)
        {
            if (_self.Team == TeamId.None || _self.Team == TeamId.Hostile) return;
            TeamSighting?.Invoke(_self.Team, _self, enemy, position);
        }

        private void OnTeamSighting(TeamId team, Combatant spotter, Combatant enemy, Vector3 position)
        {
            if (spotter == _self || team != _self.Team || enemy == null) return;
            if (_bot.Mind != null) { PersonCall(_bot.Mind, enemy, position); return; }
            _pending.Add(new PendingShare { enemy = enemy, position = position, applyAt = Time.time + ShareDelay });
        }

        /// <summary>D61: noises come from muzzles (about 1.45 m up) and bullet impacts (anywhere on a wall); the brain looks
        /// 1.4 m above a known position, so ungrounded noise points made searching bots stare at the sky. Snap to the floor.</summary>
        internal static Vector3 GroundPoint(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, out var hit, 4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                return hit.point;
            return p;
        }

        private void OnNoise(NoiseEvent e)
        {
            if (e.source == _self) return;
            Vector3 pos = _bot.transform.position;
            float hearing = _bot.Difficulty != null ? _bot.Difficulty.hearingMultiplier : 1f;
            float dist = Vector3.Distance(pos, e.position);
            if (dist > e.radius * hearing) return;

            if (e.source != null && !_self.IsHostileTo(e.source)) return;
            if (_bot.Mind != null) { PersonNoise(_bot.Mind, e, dist); return; }
            if (CloseMatch.Directs && CloseMatch.LeavesNoise(_bot, e.source, dist)) return;
            float now = Time.time;
            Vector3 fuzz = UnityEngine.Random.insideUnitSphere * Mathf.Min(6f, dist * 0.08f);
            fuzz.y = 0f;
            Vector3 heardAt = GroundPoint(e.position);
            if (e.source != null)
            {
                var rec = Get(e.source);
                if (!rec.visible)
                {
                    rec.lastKnownPosition = heardAt + fuzz;
                    rec.lastHeardTime = now;
                }
                rec.aware = true;
                if (e.type == NoiseType.Gunshot) rec.detection = Mathf.Max(rec.detection, 0.65f);
            }
            if (e.type == NoiseType.Gunshot || e.type == NoiseType.Explosion || e.source == null || dist < 12f)
            {
                HasNoise = true;
                NoisePosition = heardAt + fuzz;
                NoiseTime = now;
            }
        }

        private void OnNearMiss(NearMissEvent e)
        {
            if (e.listener != _self || e.shooter == null || !_self.IsHostileTo(e.shooter)) return;
            LastNearMissTime = Time.time;
            if (_bot.Mind != null) { PersonFelt(_bot.Mind, e.shooter, false); return; }
            var rec = Get(e.shooter);
            rec.aware = true;
            rec.detection = Mathf.Max(rec.detection, 0.9f);
            rec.lastFeltTime = Time.time;
            if (!rec.visible)
            {
                rec.lastKnownPosition = e.shooter.Position;
                rec.lastHeardTime = Time.time;
            }
        }

        private void OnDamaged(DamageInfo info)
        {
            _nextVision = 0f;
            if (info.direction.sqrMagnitude > 0.001f) LastDamageDirection = info.direction;
            if (info.attacker == null || info.attacker == _self || !_self.IsHostileTo(info.attacker)) return;
            if (_bot.Mind != null)
            {
                PersonFelt(_bot.Mind, info.attacker, true);
                Share(info.attacker, Get(info.attacker).lastKnownPosition);
                return;
            }
            var rec = Get(info.attacker);
            rec.aware = true;
            rec.attackedMe = true;
            rec.detection = Mathf.Max(rec.detection, 1f);
            rec.lastKnownPosition = info.attacker.Position;
            rec.lastHeardTime = rec.lastFeltTime = Time.time;
            Share(info.attacker, info.attacker.Position);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { TeamSighting = null; TeamSpotted = null; }
    }
}

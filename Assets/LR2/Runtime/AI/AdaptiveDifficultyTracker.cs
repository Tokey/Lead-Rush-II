using System;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.AI
{
    public struct AdaptiveShiftEvent
    {
        public float time;
        public float fromTier;
        public float toTier;
        public string reason;
    }

    /// <summary>
    /// Live Continuous Adaptive Difficulty Spectrum Engine (<c>0.00..4.00</c> across Recruit -> Regular -> Hardened -> Veteran -> God):
    /// Adapts smoothly mid-match in BOTH Player-vs-Bot matches (rolling 30-shot accuracy, 20s damage exchange ratio, duel K/D,
    /// fast-TTK &amp; headshot streaks, and tactical counter style) AND AI-vs-AI Spectate matches (per-bot underdog/momentum regulation
    /// and mid-duel damage feedback), plus optional `[`/`]` manual spectator nudging.
    /// </summary>
    public static class AdaptiveDifficultyTracker
    {
        public const float MinTier = 0.0f;
        public const float MaxTier = 4.0f;
        private static readonly string[] TierShortNames = { "REC", "REG", "HRD", "VET", "GOD" };

        public static float SpectrumTier => _global.currentTier;
        public static float Skill01 => Mathf.Clamp01(_global.currentTier / MaxTier);
        public static float PlayerAccuracy01 { get; private set; } = 0.25f;
        public static float PlayerHeadshotRate01 { get; private set; } = 0.12f;
        public static float PlayerRushTendency01 { get; private set; } = 0.50f;
        public static float PlayerCrouchRate01 { get; private set; } = 0.25f;

        private sealed class SpectrumState
        {
            public float currentTier = 2.00f;
            public float previousTier = 2.00f;
            public float lastShiftDelta;
            public float lastShiftTime = -1f;
            public string lastShiftReason = "Baseline Hardened";
            public string counterTag = "BALANCED";
            public int shiftCount;
            public int winStreak;
            public int lossStreak;
            public float firstHitAt = -1f;
            public float nextTickAt = 1.5f;
            public float damageDealtInLife;
            public readonly Queue<(float time, float dmgDealt, float dmgTaken)> dmgWindow = new Queue<(float, float, float)>(64);
            public readonly AdaptiveShiftEvent[] history = new AdaptiveShiftEvent[16];
            public int historyHead, historyCount;

            public void Reset(float startTier, string initReason)
            {
                currentTier = previousTier = Mathf.Clamp(startTier, MinTier, MaxTier);
                lastShiftDelta = 0f;
                lastShiftTime = -1f;
                lastShiftReason = initReason;
                counterTag = "BALANCED";
                shiftCount = winStreak = lossStreak = 0;
                firstHitAt = -1f;
                nextTickAt = 1.5f;
                damageDealtInLife = 0f;
                dmgWindow.Clear();
                historyHead = historyCount = 0;
            }

            public void RecordWindowDmg(float now, float dealt, float taken)
            {
                dmgWindow.Enqueue((now, dealt, taken));
                PruneWindow(now);
            }

            public void PruneWindow(float now)
            {
                float cut = now - 20f;
                while (dmgWindow.Count > 0 && dmgWindow.Peek().time < cut)
                    dmgWindow.Dequeue();
            }

            public void GetWindowTotals(float now, out float dealt, out float taken)
            {
                PruneWindow(now);
                dealt = taken = 0f;
                foreach (var entry in dmgWindow)
                {
                    dealt += entry.dmgDealt;
                    taken += entry.dmgTaken;
                }
            }

            public void Shift(float now, float delta, string reason, bool forceLog = false)
            {
                float before = currentTier;
                float next = Mathf.Clamp(before + delta, MinTier, MaxTier);
                float actual = next - before;
                if (Mathf.Abs(actual) < 0.008f && !forceLog) return;
                if (Mathf.Abs(actual) >= 0.015f || now - lastShiftTime > 4.0f)
                    previousTier = before;
                currentTier = next;
                lastShiftDelta = actual;
                lastShiftTime = now;
                lastShiftReason = reason;
                shiftCount++;
                history[historyHead] = new AdaptiveShiftEvent
                {
                    time = now,
                    fromTier = before,
                    toTier = next,
                    reason = reason
                };
                historyHead = (historyHead + 1) % history.Length;
                historyCount = Mathf.Min(history.Length, historyCount + 1);
            }
        }

        private static readonly SpectrumState _global = new SpectrumState();
        private static readonly Dictionary<Combatant, SpectrumState> _botStates = new Dictionary<Combatant, SpectrumState>(16);
        private static readonly Dictionary<Combatant, BotController> _botCache = new Dictionary<Combatant, BotController>(16);
        private static readonly bool[] _shotRing = new bool[30];
        private static readonly bool[] _hsRing = new bool[30];
        private static int _shotRingHead, _shotRingCount;
        private static int _playerShots, _playerHits, _playerHeadshots;
        private static float _nextPeriodicTick;
        private static bool _subscribed;

        public struct SpectrumSnapshot
        {
            public float currentTier;
            public float previousTier;
            public float lastDelta;
            public float lastShiftTime;
            public string reason;
            public string counterTag;
            public int shiftCount;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _global.Reset(2.00f, "Baseline Hardened");
            _botStates.Clear();
            _botCache.Clear();
            _shotRingHead = _shotRingCount = 0;
            _playerShots = _playerHits = _playerHeadshots = 0;
            _nextPeriodicTick = 0f;
            PlayerAccuracy01 = 0.25f;
            PlayerHeadshotRate01 = 0.12f;
            PlayerRushTendency01 = 0.50f;
            PlayerCrouchRate01 = 0.25f;
            if (_subscribed)
            {
                GameEvents.ShotFired -= OnShotFired;
                GameEvents.Hit -= OnHit;
                GameEvents.Killed -= OnKilled;
                GameEvents.MatchStateChanged -= OnMatchState;
                _subscribed = false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureSubscribed()
        {
            if (_subscribed) return;
            _subscribed = true;
            GameEvents.ShotFired += OnShotFired;
            GameEvents.Hit += OnHit;
            GameEvents.Killed += OnKilled;
            GameEvents.MatchStateChanged += OnMatchState;
        }

        private static bool HasLocalHumanPlayer()
        {
            var mm = MatchManager.Instance;
            return mm != null && mm.LocalPlayer != null;
        }

        private static SpectrumState GetOrCreateBotState(Combatant c)
        {
            if (c == null) return _global;
            if (!_botStates.TryGetValue(c, out var st))
            {
                st = new SpectrumState();
                int stagger = (_botStates.Count % 3);
                float start = stagger == 0 ? 2.00f : (stagger == 1 ? 1.65f : 2.35f);
                st.Reset(start, $"Spawned at {FormatTierShort(start)}");
                _botStates[c] = st;
            }
            return st;
        }

        private static SpectrumState ResolveStateForBot(BotController bot)
        {
            if (HasLocalHumanPlayer()) return _global;
            var c = bot != null ? bot.Combatant : null;
            return c != null ? GetOrCreateBotState(c) : _global;
        }

        private static SpectrumState ResolveStateForCombatant(Combatant c)
        {
            if (HasLocalHumanPlayer()) return _global;
            return c != null ? GetOrCreateBotState(c) : _global;
        }

        public static float GetBotSpectrumTier(BotController bot) => CloseMatch.On && bot != null ? bot.CloseLevel : ResolveStateForBot(bot).currentTier;

        public static SpectrumSnapshot GetSnapshot(BotController bot = null)
        {
            if (CloseMatch.On) return CloseMatch.Snapshot(bot != null ? bot.Combatant : null);
            var st = ResolveStateForBot(bot);
            return new SpectrumSnapshot
            {
                currentTier = st.currentTier,
                previousTier = st.previousTier,
                lastDelta = st.lastShiftDelta,
                lastShiftTime = st.lastShiftTime,
                reason = st.lastShiftReason,
                counterTag = st.counterTag,
                shiftCount = st.shiftCount
            };
        }

        public static SpectrumSnapshot GetSnapshotForCombatant(Combatant c)
        {
            if (CloseMatch.On) return CloseMatch.Snapshot(c);
            var st = ResolveStateForCombatant(c);
            return new SpectrumSnapshot
            {
                currentTier = st.currentTier,
                previousTier = st.previousTier,
                lastDelta = st.lastShiftDelta,
                lastShiftTime = st.lastShiftTime,
                reason = st.lastShiftReason,
                counterTag = st.counterTag,
                shiftCount = st.shiftCount
            };
        }

        public static string FormatTierShort(float tierF)
        {
            int idx = Mathf.Clamp(Mathf.RoundToInt(tierF), 0, TierShortNames.Length - 1);
            return TierShortNames[idx];
        }

        public static string FormatTierLabel(float tierF)
        {
            float clamped = Mathf.Clamp(tierF, MinTier, MaxTier);
            int low = Mathf.Clamp(Mathf.FloorToInt(clamped), 0, TierShortNames.Length - 1);
            float frac = clamped - low;
            if (low >= TierShortNames.Length - 1 || frac < 0.18f) return TierShortNames[low];
            if (frac > 0.82f) return TierShortNames[low + 1];
            return $"{TierShortNames[low]}>{TierShortNames[low + 1]}";
        }

        public static void ManualNudge(BotController bot, float deltaTier)
        {
            EnsureSubscribed();
            var st = ResolveStateForBot(bot);
            st.Shift(Time.time, deltaTier, "Spectator manual nudge", forceLog: true);
        }

        public static void TickSpectrum(float now)
        {
            EnsureSubscribed();
            if (CloseMatch.On) { CloseMatch.Tick(now); return; }      // 12-23: a match that somebody plays for himself
            if (now < _nextPeriodicTick) return;
            _nextPeriodicTick = now + 1.25f;

            var mm = MatchManager.Instance;
            if (mm == null || mm.State != MatchState.Playing) return;

            var parts = mm.Participants;
            if (HasLocalHumanPlayer())
            {
                var p = mm.LocalPlayer;
                int bestBotScore = 0;
                for (int i = 0; i < parts.Count; i++)
                {
                    var c = parts[i];
                    if (c != null && c != p && c.stats.kills > bestBotScore) bestBotScore = c.stats.kills;
                }

                float kd = (float)p.stats.kills / Mathf.Max(1, p.stats.deaths);
                float kdFactor = Mathf.Clamp((kd - 1.0f) * 0.75f, -0.8f, 1.0f);
                float leadFactor = Mathf.Clamp((p.stats.kills - bestBotScore) * 0.14f, -0.6f, 0.8f);
                _global.GetWindowTotals(now, out float dDealt, out float dTaken);
                float dmgRatio = (dDealt + dTaken) > 25f ? (dDealt / (dDealt + dTaken) - 0.5f) * 2.0f : 0f;
                float accFactor = _shotRingCount >= 10 ? Mathf.Clamp((PlayerAccuracy01 - 0.22f) * 4.5f, -0.8f, 1.0f) : 0f;

                float targetTier = Mathf.Clamp(2.0f + kdFactor * 0.8f + leadFactor * 0.6f + dmgRatio * 0.7f + accFactor * 0.6f, MinTier, MaxTier);
                float err = targetTier - _global.currentTier;
                if (Mathf.Abs(err) > 0.14f)
                {
                    float step = Mathf.Sign(err) * Mathf.Min(Mathf.Abs(err) * 0.18f, 0.08f);
                    string r = err > 0f
                        ? (leadFactor > 0.2f ? "Player leading · pressure up" : "High flow · ramping up")
                        : (leadFactor < -0.2f ? "Trailing bots · easing" : "Flow balancing");
                    _global.Shift(now, step, r);
                }
                UpdateCounterTag(_global);
                return;
            }

            // AI-vs-AI / Spectate: continuously regulate Adaptive bots from rolling damage exchange & K/D
            float avgKills = 0f;
            int cnt = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                var c = parts[i];
                if (c != null && c.IsBot) { avgKills += c.stats.kills; cnt++; }
            }
            if (cnt > 0) avgKills /= cnt;

            for (int i = 0; i < parts.Count; i++)
            {
                var c = parts[i];
                if (c == null || !c.IsBot) continue;
                if (!_botCache.TryGetValue(c, out var b) || b == null)
                {
                    b = c.GetComponent<BotController>();
                    _botCache[c] = b;
                }
                if (b == null || !b.IsAdaptiveMode) continue;
                var st = GetOrCreateBotState(c);
                st.GetWindowTotals(now, out float dealt, out float taken);
                if (dealt + taken < 30f && (c.stats.kills + c.stats.deaths) < 1) continue;

                float kd = (float)c.stats.kills / Mathf.Max(1, c.stats.deaths);
                float dmgMargin = (dealt + taken) > 20f ? (dealt - taken) / (dealt + taken) : 0f;
                float scoreDiff = avgKills - c.stats.kills;
                // Underdog bots lock in toward Veteran/God; runaway leaders ease slightly to stay competitive
                float desiredShift = scoreDiff * 0.03f - dmgMargin * 0.045f + (kd < 0.85f ? 0.04f : kd > 1.75f ? -0.035f : 0f);
                if (Mathf.Abs(desiredShift) >= 0.015f)
                {
                    string reason = desiredShift > 0f
                        ? (dmgMargin < -0.15f ? "Under heavy fire · locking in" : "Trailing pace · ramping up")
                        : "Controlling lobby · easing";
                    st.Shift(now, Mathf.Clamp(desiredShift, -0.07f, 0.07f), reason);
                }
            }
        }

        private static void UpdateCounterTag(SpectrumState st)
        {
            if (PlayerRushTendency01 >= 0.65f) st.counterTag = "ANTI-RUSH";
            else if (PlayerRushTendency01 <= 0.35f) st.counterTag = "FLANK/FLUSH";
            else if (PlayerCrouchRate01 >= 0.42f) st.counterTag = "PEEK COUNTER";
            else st.counterTag = "BALANCED";
        }

        private static void OnMatchState(MatchStateEvent e)
        {
            if (e.current == MatchState.Countdown || e.current == MatchState.Playing && _global.lastShiftTime < 0f && _global.shiftCount == 0 && e.previous == MatchState.Countdown)
            {
                if (e.current == MatchState.Countdown)
                {
                    _playerShots = _playerHits = _playerHeadshots = 0;
                    _shotRingHead = _shotRingCount = 0;
                    _nextPeriodicTick = 0f;
                    _global.Reset(2.00f, "Match start (Hardened)");
                    _botStates.Clear();
                }
            }
        }

        private static void OnShotFired(ShotEvent e)
        {
            if (e.shooter == null || !e.shooter.IsLocalPlayer) return;
            _playerShots++;
            _shotRing[_shotRingHead] = false;
            _hsRing[_shotRingHead] = false;
            _shotRingHead = (_shotRingHead + 1) % _shotRing.Length;
            if (_shotRingCount < _shotRing.Length) _shotRingCount++;

            if (_shotRingCount >= 6)
            {
                int hits = 0, hs = 0;
                for (int i = 0; i < _shotRingCount; i++)
                {
                    if (_shotRing[i]) hits++;
                    if (_hsRing[i]) hs++;
                }
                PlayerAccuracy01 = (float)hits / _shotRingCount;
                PlayerHeadshotRate01 = (float)hs / Mathf.Max(3, hits);
                if (_shotRingCount >= 14 && PlayerAccuracy01 < 0.13f && _playerShots % 8 == 0)
                    _global.Shift(Time.time, -0.045f, "Low hit rate · easing");
            }
        }

        private static void OnHit(HitEvent e)
        {
            if (e.blockedBySpawnShield) return; // the spawn shield took it: not a damaging hit, so not a skill signal
            float now = Time.time;
            if (e.attacker != null && e.attacker.IsLocalPlayer)
            {
                _playerHits++;
                int lastIdx = (_shotRingHead - 1 + _shotRing.Length) % _shotRing.Length;
                if (_shotRingCount > 0)
                {
                    _shotRing[lastIdx] = true;
                    if (e.zone == HitZone.Head)
                    {
                        _playerHeadshots++;
                        _hsRing[lastIdx] = true;
                    }
                    int hits = 0, hs = 0;
                    for (int i = 0; i < _shotRingCount; i++) { if (_shotRing[i]) hits++; if (_hsRing[i]) hs++; }
                    PlayerAccuracy01 = (float)hits / _shotRingCount;
                    PlayerHeadshotRate01 = (float)hs / Mathf.Max(3, hits);
                }

                if (_global.firstHitAt < 0f || now - _global.firstHitAt > 4f)
                    _global.firstHitAt = now;
                _global.RecordWindowDmg(now, e.damage, 0f);
                _global.damageDealtInLife += e.damage;

                if (e.zone == HitZone.Head && !e.killed)
                    _global.Shift(now, +0.055f, "Headshot laser · stepping up");
                else if (_global.damageDealtInLife >= 75f && !e.killed)
                {
                    _global.damageDealtInLife = 0f;
                    _global.Shift(now, +0.040f, "Strong beam · ramping");
                }
            }
            else if (e.victim != null && e.victim.IsLocalPlayer)
            {
                _global.RecordWindowDmg(now, 0f, e.damage);
            }
            else if (!HasLocalHumanPlayer())
            {
                // AI-vs-AI live exchange tracking
                if (e.attacker != null && e.attacker.IsBot)
                {
                    var ab = e.attacker.GetComponent<BotController>();
                    if (ab != null && ab.IsAdaptiveMode)
                        GetOrCreateBotState(e.attacker).RecordWindowDmg(now, e.damage, 0f);
                }
                if (e.victim != null && e.victim.IsBot)
                {
                    var vb = e.victim.GetComponent<BotController>();
                    if (vb != null && vb.IsAdaptiveMode)
                    {
                        var st = GetOrCreateBotState(e.victim);
                        st.RecordWindowDmg(now, 0f, e.damage);
                        if (e.zone == HitZone.Head && !e.killed)
                            st.Shift(now, +0.075f, "Headshot taken · bracing up");
                    }
                }
            }
        }

        private static void OnKilled(KillEvent e)
        {
            if (e.victim == null || e.killer == null) return;
            CloseMatch.Killed(in e);
            float now = Time.time;

            if (e.victim.IsLocalPlayer)
            {
                var sc = e.victim.GetComponent<LR2.Characters.SoldierController>();
                if (sc != null) PlayerCrouchRate01 = Mathf.Lerp(PlayerCrouchRate01, sc.IsCrouching ? 1f : 0f, 0.25f);
            }

            if (HasLocalHumanPlayer())
            {
                if (e.killer.IsLocalPlayer)
                {
                    _global.winStreak++;
                    _global.lossStreak = 0;
                    PlayerRushTendency01 = Mathf.Lerp(PlayerRushTendency01, e.distance < 15f ? 1f : 0f, 0.25f);
                    UpdateCounterTag(_global);

                    float delta = 0.18f;
                    if (_global.winStreak >= 2) delta += 0.10f;
                    if (e.headshot) delta += 0.09f;
                    if (_global.firstHitAt > 0f && (now - _global.firstHitAt) < 0.75f) delta += 0.08f;
                    delta += Mathf.Clamp01(PlayerAccuracy01 - 0.18f) * 0.25f;
                    _global.firstHitAt = -1f;
                    _global.damageDealtInLife = 0f;

                    string reason = _global.winStreak >= 3 ? $"Player {_global.winStreak}x streak · locking in"
                                  : e.headshot ? "Player headshot kill · escalating"
                                  : "Player won duel · stepping up";
                    _global.Shift(now, delta, reason, forceLog: true);
                }
                else if (e.victim.IsLocalPlayer)
                {
                    _global.lossStreak++;
                    _global.winStreak = 0;
                    _global.firstHitAt = -1f;

                    float delta = -0.15f;
                    if (_global.lossStreak >= 2) delta -= 0.11f;
                    if (_global.damageDealtInLife < 35f) delta -= 0.06f;
                    _global.damageDealtInLife = 0f;

                    string reason = _global.lossStreak >= 2 ? $"Bot {_global.lossStreak}x duel streak · easing" : "Duel lost · balancing";
                    _global.Shift(now, delta, reason, forceLog: true);
                }
                return;
            }

            // AI-vs-AI Spectate: adjust winner/loser Adaptive states dynamically
            if (e.killer.IsBot)
            {
                var kb = e.killer.GetComponent<BotController>();
                if (kb != null && kb.IsAdaptiveMode)
                {
                    var st = GetOrCreateBotState(e.killer);
                    st.winStreak++;
                    st.lossStreak = 0;
                    if (st.winStreak >= 2)
                        st.Shift(now, -0.18f - Mathf.Min(0.14f, (st.winStreak - 2) * 0.06f), $"{st.winStreak}x kill streak · easing", forceLog: true);
                }
            }
            if (e.victim.IsBot)
            {
                var vb = e.victim.GetComponent<BotController>();
                if (vb != null && vb.IsAdaptiveMode)
                {
                    var st = GetOrCreateBotState(e.victim);
                    st.lossStreak++;
                    st.winStreak = 0;
                    float boost = 0.24f + Mathf.Min(0.20f, (st.lossStreak - 1) * 0.10f) + (e.headshot ? 0.06f : 0f);
                    string r = e.headshot ? "Shot down by headshot · adapting up"
                             : st.lossStreak >= 2 ? $"{st.lossStreak}x deaths · surging toward Vet/God"
                             : "Lost duel · adapting up";
                    st.Shift(now, boost, r, forceLog: true);
                }
            }
        }

        // 5-anchor curves over Recruit..God (indices 0..4). Not a copy of the BotDifficulty assets (review F12, Dec 10):
        // every asset uses fieldOfView 110, strafeInterval (0.45, 1.2) and burstPause (0.18, 0.4), while the adaptive
        // curves below spread FOV over 92-136 and lerp strafe and burst timing, so adaptive at tier 3 (VET) is not the Veteran asset.
        private static readonly float[] ReactMinAnchors = { 0.58f, 0.40f, 0.29f, 0.19f, 0.155f };
        private static readonly float[] ReactMaxAnchors = { 0.86f, 0.58f, 0.43f, 0.30f, 0.215f };
        private static readonly float[] FovAnchors = { 92f, 102f, 114f, 126f, 136f };
        private static readonly float[] DetectAnchors = { 0.72f, 1.13f, 1.45f, 1.90f, 2.35f };
        private static readonly float[] AimSpeedAnchors = { 4.2f, 6.1f, 7.8f, 9.6f, 11.8f };
        private static readonly float[] InitErrAnchors = { 6.8f, 4.6f, 3.4f, 2.5f, 1.6f };
        private static readonly float[] SettledErrAnchors = { 1.55f, 0.88f, 0.54f, 0.32f, 0.18f };
        private static readonly float[] ErrDecayAnchors = { 1.25f, 2.1f, 2.8f, 3.5f, 4.4f };
        private static readonly float[] HsChanceAnchors = { 0.06f, 0.13f, 0.20f, 0.28f, 0.34f };
        private static readonly float[] TolAnchors = { 4.8f, 3.8f, 3.0f, 2.2f, 1.5f };
        private static readonly float[] AggrAnchors = { 0.35f, 0.51f, 0.69f, 0.88f, 0.94f };
        private static readonly float[] ComposureAnchors = { 0.06f, 0.25f, 0.45f, 0.66f, 0.92f };
        private static readonly float[] StrafeAnchors = { 0.14f, 0.35f, 0.61f, 0.88f, 0.92f };
        private static readonly float[] SlideAnchors = { 0.00f, 0.09f, 0.19f, 0.30f, 0.38f };
        private static readonly float[] FlankAnchors = { 0.08f, 0.22f, 0.38f, 0.55f, 0.68f };
        private static readonly float[] CrouchPeekAnchors = { 0.04f, 0.12f, 0.20f, 0.28f, 0.34f };
        private static readonly float[] BurstMinAnchors = { 2f, 3f, 3f, 4f, 5f };
        private static readonly float[] BurstMaxAnchors = { 4f, 5f, 7f, 8f, 10f };
        private static readonly float[] OvershootAnchors = { 0.10f, 0.15f, 0.22f, 0.28f, 0.34f };
        private static readonly float[] PreFireAnchors = { 0.00f, 0.13f, 0.27f, 0.42f, 0.52f };

        private static float Sample(float[] arr, float tierF)
        {
            float t = Mathf.Clamp(tierF, 0f, arr.Length - 1);
            int i0 = Mathf.Clamp(Mathf.FloorToInt(t), 0, arr.Length - 1);
            int i1 = Mathf.Min(arr.Length - 1, i0 + 1);
            return Mathf.Lerp(arr[i0], arr[i1], t - i0);
        }

        /// <summary>Populates a runtime BotDifficulty copy smoothly across the continuous Recruit..God spectrum.</summary>
        public static void FillAdaptiveProfile(BotDifficulty dst, BotDifficulty fallbackTemplate, BotController bot = null)
        {
            if (dst == null) return;
            EnsureSubscribed();

            bool close = CloseMatch.On && bot != null;
            float tierF = close ? bot.CloseLevel : ResolveStateForBot(bot).currentTier;
            float s = Mathf.Clamp01(tierF / MaxTier);
            // the new rule does not answer a player's good aim with more head shots and strafing of the bots
            float hsBonus = !close && HasLocalHumanPlayer() ? Mathf.Clamp01(PlayerHeadshotRate01 * 1.4f) : 0f;
            float accBonus = !close && HasLocalHumanPlayer() ? Mathf.Clamp01((PlayerAccuracy01 - 0.20f) * 1.3f) : 0f;

            dst.displayName = "Adaptive";
            dst.reactionTime = new Vector2(Sample(ReactMinAnchors, tierF), Sample(ReactMaxAnchors, tierF));
            dst.fieldOfView = Sample(FovAnchors, tierF);
            dst.visionRange = fallbackTemplate != null ? fallbackTemplate.visionRange : 75f;
            dst.detectionSpeed = Sample(DetectAnchors, tierF);
            dst.hearingMultiplier = Mathf.Lerp(0.82f, 1.42f, s);

            dst.aimSpeed = Sample(AimSpeedAnchors, tierF);
            dst.initialAimError = Sample(InitErrAnchors, tierF);
            dst.settledAimError = Sample(SettledErrAnchors, tierF);
            dst.errorDecay = Sample(ErrDecayAnchors, tierF);
            dst.headshotChance = Mathf.Clamp(Sample(HsChanceAnchors, tierF) * (1f + hsBonus * 0.15f), 0.05f, 0.38f);
            dst.fireTolerance = Sample(TolAnchors, tierF);
            dst.overshootChance = Sample(OvershootAnchors, tierF);
            dst.preFireChance = Sample(PreFireAnchors, tierF);
            dst.composure = Sample(ComposureAnchors, tierF);

            float antiCampFlank = HasLocalHumanPlayer() ? Mathf.Clamp01(0.10f + (1f - PlayerRushTendency01) * 0.20f) : 0f;
            float rushDamp = HasLocalHumanPlayer() ? PlayerRushTendency01 * 0.10f : 0f;
            dst.aggression = Mathf.Clamp(Sample(AggrAnchors, tierF) - rushDamp, 0.25f, 0.96f);
            dst.strafeChance = Mathf.Clamp(Sample(StrafeAnchors, tierF) + accBonus * 0.08f, 0.12f, 0.95f);
            dst.strafeInterval = new Vector2(Mathf.Lerp(0.95f, 0.28f, s), Mathf.Lerp(1.65f, 0.62f, s));
            dst.crouchPeekChance = Mathf.Clamp01(Sample(CrouchPeekAnchors, tierF) + (HasLocalHumanPlayer() ? PlayerCrouchRate01 * 0.12f : 0f));
            dst.slideChance = Sample(SlideAnchors, tierF);
            dst.flankChance = Mathf.Clamp01(Sample(FlankAnchors, tierF) + antiCampFlank * 0.5f);
            dst.burstSize = new Vector2Int(Mathf.RoundToInt(Sample(BurstMinAnchors, tierF)), Mathf.RoundToInt(Sample(BurstMaxAnchors, tierF)));
            dst.burstPause = new Vector2(Mathf.Lerp(0.36f, 0.11f, s), Mathf.Lerp(0.64f, 0.22f, s));
            dst.retreatHealth = Mathf.Lerp(0.28f, 0.44f, s);
            dst.useCoverChance = Mathf.Lerp(0.38f, 0.86f, s);
            if (tierF < 0f) SoftTier.Ease(dst, -tierF);      // only the new rule goes under 0
        }
    }
}

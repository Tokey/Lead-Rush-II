using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.AI
{
    /// <summary>
    /// 12-23: gives <see cref="CloseMatchRule"/> the score of an adaptive match and its answer to the bots. Only in a match that somebody plays for
    /// himself (<see cref="SoftTier.OwnMatch"/>); everywhere else <see cref="On"/> is false and the old <see cref="AdaptiveDifficultyTracker"/> works
    /// as before. A bot takes a new level only while it is out of a fight or when it comes back to life. Nothing here touches damage or health.
    ///
    /// <c>-lr2CloseMatch</c> turns it on in a scripted run too; in AI against AI the first bot that is not adaptive then stands for the player.
    /// <c>-lr2OldAdaptive</c> gives the old rule back.
    /// </summary>
    public static class CloseMatch
    {
        private const string Key = "LR2.v2.CloseMatch.";
        private const float TickSeconds = 0.5f;

        private sealed class Rival
        {
            public BotController bot;
            public float level, before, at = -1f;      // at: when it last changed
            public int deaths = -1;
            public bool onHim;                         // his target is the player
            public float onHimSince = -99f, onHimAt = -99f;
        }

        private static CloseMatchRule _rule;
        private static MatchManager _match;
        private static Combatant _me;
        private static readonly Dictionary<Combatant, Rival> _rivals = new Dictionary<Combatant, Rival>(24);
        private static float _nextTick, _startBase, _startPlayer;
        private static int _seed;
        private static Combatant _topRival;
        private static bool _saved, _hunterLimits, _fired;
        private static float _baseSum;
        private static int _baseCount;
        private static string _slot = "";

        /// <summary>The new rule leads this match.</summary>
        public static bool On => _rule != null && _match != null;
        /// <summary>Some bot of this match has a limit on how many go for the player at once (adaptive ones, Recruits, Regulars).</summary>
        public static bool Directs => _hunterLimits && _match != null;
        public static Combatant Me => _me;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Stop();

        private static void Stop()
        {
            _rule = null;
            _match = null;
            _me = _topRival = null;
            _hunterLimits = false;
            _rivals.Clear();
        }

        // ------------------------------------------------------------------ the match
        /// <summary>From the match itself: the countdown or play begins, or the match has ended.</summary>
        public static void StateChanged(MatchState state)
        {
            if (state == MatchState.Ended) { Save(); return; }
            if (state != MatchState.Countdown && state != MatchState.Playing) return;
            var mm = MatchManager.Instance;
            if (mm == null || mm == _match) return;
            Save();      // the last match was left before its end
            Stop();
            _match = mm;
            if (!SoftTier.OwnMatch("-lr2CloseMatch") && !SoftTier.OwnMatch("-lr2SoftTiers")) return;

            int rivals = 0, adaptive = 0;
            bool free = !mm.IsTeamMode, stands = LR2RunFlags.HasFlag("-lr2CloseMatch") || LR2RunFlags.HasFlag("-lr2SoftTiers");
            var all = mm.Participants;
            _me = mm.LocalPlayer;
            for (int i = 0; i < all.Count && _me == null && stands; i++)
            {
                var b = all[i] != null ? all[i].GetComponent<BotController>() : null;
                if (b != null && !b.PlaysAdaptive && float.IsNaN(b.SoftLevel)) _me = all[i];
            }
            if (_me == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                var b = c != null && c != _me ? c.GetComponent<BotController>() : null;
                if (b == null) continue;
                bool hostile = TeamUtil.AreHostile(_me, c);
                if (hostile) rivals++;
                if (hostile && b.PlaysAdaptive) adaptive++;       // adaptive team mates alone have nobody to be close to
                if (hostile && (b.PlaysAdaptive || !float.IsNaN(b.SoftLevel))) _hunterLimits = true;
                _rivals[c] = new Rival { bot = b };
            }
            if (adaptive == 0 || LR2RunFlags.HasFlag("-lr2OldAdaptive") || !SoftTier.OwnMatch("-lr2CloseMatch")) return;

            _slot = free ? (rivals > 1 ? "Free" + (rivals > 4 ? "Many" : "Few") : "Duel") : "Team";
            _startPlayer = CloseMatchRule.NewPlayer;
            _startBase = CloseMatchRule.FirstBase(_startPlayer, free, rivals);
            if (!LR2RunFlags.IsAutomatedRun)            // what the last matches of this kind taught
            {
                _startPlayer = PlayerPrefs.GetFloat(Key + "Player", _startPlayer);
                _startBase = PlayerPrefs.GetFloat(Key + _slot, CloseMatchRule.FirstBase(_startPlayer, free, rivals));
            }
            _seed = LR2RunFlags.IsAutomatedRun ? (int)LR2RunFlags.Number("-lr2CloseMatch", 1f) : System.Environment.TickCount;
            _rule = new CloseMatchRule(_seed, mm.ScoreLimit, mm.Settings != null ? mm.Settings.timeLimitSeconds : 600f, _startBase, _startPlayer);
            _nextTick = _baseSum = 0f;
            _baseCount = 0;
            _saved = _fired = false;
            Application.quitting -= Save;      // the game may be closed in the middle of a match
            Application.quitting += Save;
            Debug.Log($"[LR2] close match rule on: {_slot}, {rivals} rivals, start level {_startBase:0.00}, player level {_startPlayer:0.00}");
        }

        private static void Save()
        {
            if (_rule == null || _saved || LR2RunFlags.IsAutomatedRun || _rule.Seconds < 60f || !_fired || _baseCount == 0) return;      // nobody at the mouse teaches nothing
            _saved = true;
            PlayerPrefs.SetFloat(Key + "Player", Learned(_startPlayer, _rule.PlayerLevel));
            PlayerPrefs.SetFloat(Key + _slot, Learned(_startBase, _baseSum / _baseCount));     // the mean: its last value hangs on how the match ended
            PlayerPrefs.Save();
        }

        /// <summary>One match moves what is kept by half a level at most.</summary>
        private static float Learned(float from, float to) => Mathf.MoveTowards(from, Mathf.Lerp(from, to, 0.7f), 0.5f);

        public static void Killed(in KillEvent e)
        {
            if (_rule == null || _me == null || e.victim == null || e.killer == null || e.killer == e.victim || _match == null || _match.State != MatchState.Playing) return;
            if (e.victim.Team == TeamId.Hostile || e.killer.Team == TeamId.Hostile) return;      // drones
            if (e.killer == _me) _rule.Killed();
            else if (e.victim == _me) _rule.Died();
        }

        /// <summary>Called by every adaptive bot; works twice a second.</summary>
        public static void Tick(float now)
        {
            if (_rule == null || now < _nextTick) return;
            _nextTick = now + TickSeconds;
            if (_match == null || _me == null || _match.State != MatchState.Playing) return;
            float mine = _match.GetDisplayScore(_me), rival = _match.GetBestOpponentScore(_me);
            _rule.Tick(_match.ElapsedPlayingSeconds, mine, rival);
            _rule.Log(mine, rival);
            _baseSum += _rule.Base;
            _baseCount++;
            _fired |= _me.stats.shotsFired > 0;

            _topRival = null;
            float best = 0f;
            if (!_match.IsTeamMode)
                foreach (var kv in _rivals)
                    if (kv.Key != null && kv.Key.stats.kills > best) { best = kv.Key.stats.kills; _topRival = kv.Key; }
        }

        // ------------------------------------------------------------------ the level of one bot
        private static float Wanted(Combatant c)
        {
            if (!TeamUtil.AreHostile(_me, c)) return _rule.AllyLevel;
            float points = 0f, others = 0f;
            int n = 0;
            bool leads = false;
            if (!_match.IsTeamMode)
            {
                points = c.stats.kills;
                foreach (var kv in _rivals)
                    if (kv.Key != null && kv.Key != c) { others += kv.Key.stats.kills; n++; }
                leads = c == _topRival;
            }
            else
            {
                points = _match.GetTeamScore(c.Team);
                foreach (var t in _match.TeamsInPlay)
                    if (t != c.Team && t != _me.Team) { others += _match.GetTeamScore(t); n++; }
                leads = points >= _match.GetBestOpponentScore(_me);
            }
            float level = _rule.Level + (n > 0 ? _rule.RivalOffset(points, others / n, leads) : 0f);
            return Mathf.Clamp(level, CloseMatchRule.MinLevel, CloseMatchRule.MaxLevel);
        }

        /// <summary>The level this bot plays at now. It changes at a new life, and by at most half a level at a time while it sees nobody, is not
        /// shot at and has not fired for a moment.</summary>
        public static float LevelOf(BotController bot, float now)
        {
            var c = bot.Combatant;
            if (_rule == null || c == null || _me == null) return 2f;
            if (!_rivals.TryGetValue(c, out var r)) _rivals[c] = r = new Rival { bot = bot };
            bool newLife = r.deaths != c.stats.deaths;
            var bb = bot.Blackboard;
            bool calm = !bb.targetVisible && !bb.underFire && bot.TimeSinceLastShot > 1.5f && (bb.target == null || bb.TimeSinceSeen > 1.5f);
            if (!newLife && !calm) return r.level;
            float want = Wanted(c), next = newLife ? want : Mathf.MoveTowards(r.level, want, 0.5f);
            if (newLife || Mathf.Abs(next - r.level) > 0.02f)
            {
                r.before = r.deaths < 0 ? next : r.level;
                r.level = next;
                r.at = now;
            }
            r.deaths = c.stats.deaths;
            return r.level;
        }

        public static AdaptiveDifficultyTracker.SpectrumSnapshot Snapshot(Combatant c)
        {
            Rival r = null;
            if (c != null) _rivals.TryGetValue(c, out r);
            float cur = r != null ? r.level : _rule.Level, before = r != null ? r.before : cur;
            return new AdaptiveDifficultyTracker.SpectrumSnapshot
            {
                currentTier = Mathf.Max(0f, cur), previousTier = Mathf.Max(0f, before), lastDelta = cur - before,
                lastShiftTime = r != null ? r.at : -1f, reason = _rule.Why, counterTag = "CLOSE MATCH", shiftCount = 0
            };
        }

        // ------------------------------------------------------------------ how many go for him
        private static int HunterLimit(BotController bot)
        {
            if (_rule != null && bot.PlaysAdaptive) return _rule.Hunters;
            if (float.IsNaN(bot.SoftLevel)) return int.MaxValue;
            return bot.TierIndex == 0 ? SoftTier.RecruitHunters : SoftTier.RegularHunters;
        }

        /// <summary>True when enough others are after the player already, so that this bot leaves him to them.</summary>
        private static bool Enough(BotController bot, out Rival me)
        {
            me = null;
            var self = bot.Combatant;
            if (self == null || _me == null || !_rivals.TryGetValue(self, out me) || !TeamUtil.AreHostile(_me, self)) return false;
            int limit = HunterLimit(bot);
            if (limit == int.MaxValue) return false;
            int n = 0;
            float now = Time.time;
            foreach (var kv in _rivals)
            {
                var o = kv.Value;
                if (o == me || !o.onHim || now - o.onHimAt > 1f || kv.Key == null || !kv.Key.IsAlive) continue;
                if (me.onHim && o.onHimSince > me.onHimSince) continue;       // who was after him first goes on
                n++;
            }
            return n >= limit;
        }

        /// <summary>
        /// For the choice of a target (<see cref="BotPerception"/>). NaN: no target for this bot. A bot that sees the player always fights him when
        /// nobody else is in view, and one that he has just shot at fights back; only the running after him from afar has a limit.
        /// </summary>
        public static float TargetBias(BotController bot, ThreatRecord t, float now, ThreatRecord current)
        {
            if (bot.Mind != null) return 0f;
            if (t.combatant != _me)
                return _rule != null && _rule.Need > 0.2f && t.combatant == _topRival && bot.PlaysAdaptive ? 12f * Mathf.Min(1f, _rule.Need) : 0f;   // they turn on the leader
            if (!Enough(bot, out var me) || me == null) return 0f;
            bool provoked = now - t.lastFeltTime < 4f;
            if (provoked) return 0f;
            if (t.visible) return t == current ? 0f : -40f;
            return now - t.lastSeenTime < 1.5f ? 0f : float.NaN;
        }

        /// <summary>The bot has chosen its target.</summary>
        public static void Chose(BotController bot, ThreatRecord best, float now)
        {
            if (bot.Combatant == null || !_rivals.TryGetValue(bot.Combatant, out var r)) return;
            bool on = best != null && best.combatant == _me;
            if (on && !r.onHim) r.onHimSince = now;
            if (on) r.onHimAt = now;
            r.onHim = on;
        }

        /// <summary>A sound of the player that this bot leaves to others: enough are after him, and it is not close.</summary>
        public static bool LeavesNoise(BotController bot, Combatant source, float distance) =>
            source == _me && source != null && distance > 14f && bot.Mind == null && Enough(bot, out var me) && me != null && !me.onHim;

        /// <summary>The player needs room: no grenades and few flanks at him.</summary>
        public static bool GoesEasyOn(BotController bot, Combatant target) =>
            _rule != null && target == _me && target != null && bot.PlaysAdaptive && (_rule.Breather || _rule.Need > 0.45f);

        // ------------------------------------------------------------------ zones and spawns
        /// <summary>
        /// Capture the flag: points come from the zone as well, so while the player's side needs points only one bot of each rival team goes there,
        /// the nearest one. The others go on fighting for the way.
        /// </summary>
        public static bool StaysOffZone(BotController bot, Vector3 zone)
        {
            if (_rule == null || _rule.Need <= 0.35f || !bot.PlaysAdaptive) return false;
            var self = bot.Combatant;
            if (self == null || !TeamUtil.AreHostile(_me, self) || !_match.IsTeamMode) return false;
            float mine = (self.Position - zone).sqrMagnitude;
            foreach (var kv in _rivals)
                if (kv.Key != null && kv.Key != self && kv.Key.IsAlive && kv.Key.Team == self.Team && (kv.Key.Position - zone).sqrMagnitude < mine) return true;
            return false;
        }

        /// <summary>From which progress on a rival team drops everything for the zone (0.35 in all other matches).</summary>
        public static float ZoneAlarm(BotController bot, float usual)
        {
            if (_rule == null || !bot.PlaysAdaptive || !TeamUtil.AreHostile(_me, bot.Combatant)) return usual;
            return _rule.Need < -0.4f ? 0.2f : _rule.Need > 0.35f ? 0.55f : usual;
        }

        /// <summary>
        /// Points for a spawn place: while the player needs room, adaptive rivals start further from him, and after three deaths he himself starts
        /// further from everybody. 0 in all other matches.
        /// </summary>
        public static float SpawnBonus(Combatant who, Vector3 place, float nearestHostile)
        {
            if (_rule == null || who == null || _me == null) return 0f;
            if (who == _me) return _rule.Breather ? Mathf.Clamp(nearestHostile, 0f, 60f) * 0.6f : 0f;
            if (!_me.IsAlive || !(_rule.Breather || _rule.Need > 0.35f) || !TeamUtil.AreHostile(_me, who)
                || !_rivals.TryGetValue(who, out var r) || r.bot == null || !r.bot.PlaysAdaptive) return 0f;
            return -30f * Mathf.Clamp01(1f - Vector3.Distance(place, _me.Position) / 40f);
        }

        // ------------------------------------------------------------------ the log
        /// <summary>For the rules in the Meta file; null when the rule was not on.</summary>
        public static string MetaJson()
        {
            if (_rule == null) return null;
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return "{\"rule\":\"close match 1\",\"seed\":" + _seed + ",\"kind\":\"" + _slot + "\",\"startBase\":" + _startBase.ToString("0.00", c)
                + ",\"startPlayerLevel\":" + _startPlayer.ToString("0.00", c) + ",\"endBase\":" + _rule.Base.ToString("0.00", c)
                + ",\"endPlayerLevel\":" + _rule.PlayerLevel.ToString("0.00", c) + ",\"shareLow\":" + CloseMatchRule.LowShare.ToString("0.00", c)
                + ",\"shareHigh\":" + CloseMatchRule.HighShare.ToString("0.00", c) + ",\"columns\":\"" + CloseMatchRule.LogColumns + "\",\"rows\":" + _rule.LogRows + "}";
        }
    }
}

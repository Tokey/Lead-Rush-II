using System;
using System.Globalization;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-22 (user: "Maybe have a thunder hit something and then initiate the levolution. Around 50-60% of the game."): once in a match, at a
    /// moment between 50 and 60 % of its time (or of its score limit, if the leader gets there first), lightning hits the large thing of
    /// the map and brings it down. Share, notice and fall are drawn once at the start by whoever runs the match and are in the
    /// BIG_STANDS row.
    /// <para>Notice: 25 to 40 s before, a storm cell comes nearer: thunder from far off, then closer and closer, a gust, the clouds grow
    /// (<see cref="WeatherSystem.StormCell"/>: the light on the ground stays; no rain that the map would not have). Then the bolt, 2 s of creaking, the fall. The
    /// bolt hurts nobody. If the thing has fallen before, nothing of this happens.</para>
    /// Not in a replay (the log has the bolt and the fall), in a network match by the server's word (<see cref="NetWorld"/>), in automated runs
    /// only with <c>-lr2LevoAt seconds</c>, which sets the moment of the strike by hand.
    /// </summary>
    internal sealed class LR2LevoStrike : MonoBehaviour
    {
        private const float LeastNotice = 25f, MostNotice = 40f;
        private enum Phase { Waits, Comes, Done }

        /// <summary>What was drawn for this match, for the BIG_STANDS row; empty when lightning will not strike.</summary>
        public static string Drawn { get; private set; } = "";
        /// <summary>For checks: seconds until the bolt, -1 when none is on its way.</summary>
        public static float Left { get; private set; } = -1f;
        /// <summary>How long the storm cell was on its way before the bolt, for the BIG_FALL row; 0: there was none.</summary>
        public static float Came { get; private set; }

        // how near the thunder is after which part of the notice, metres
        private static readonly float[] At = { 0f, 0.28f, 0.52f, 0.72f, 0.88f }, Far = { 2600f, 1500f, 800f, 420f, 230f };

        private Phase _phase = Phase.Waits;
        private bool _drawn;
        private float _share, _notice, _comesAt, _strikesAt, _least, _nextLook, _boltAt = -1f, _by;
        private int _seed, _step;
        private static float s_forced = float.NaN;

        private static float Forced { get { if (float.IsNaN(s_forced)) s_forced = LR2RunFlags.HasFlag("-lr2LevoAt") ? Mathf.Max(1f, LR2RunFlags.Number("-lr2LevoAt", 30f)) : -1f; return s_forced; } }
        /// <summary>The draw is still to come: the row that says the thing stands waits for it.</summary>
        public static bool Pending { get; private set; }
        public static bool Wanted => !LR2RunFlags.IsAutomatedRun || LR2RunFlags.ServesPeople || Forced > 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Came = 0f; s_replayAt = float.NaN; Drawn = ""; Pending = false; Left = -1f; s_forced = float.NaN; }

        private static LR2LevoStrike s_instance;
        private float _said;

        private void Awake()
        {
            s_instance = this;
            Pending = Wanted && !NetWorld.Shows;       // a client draws nothing
        }

        private void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
            Pending = false;
            WeatherSystem.StormCell = 0f;
            WeatherSystem.Gust = 0f;
            Drawn = "";
            Left = -1f;
            Came = 0f;
        }

        // ------------------------------------------------------------------------------------------------ when (numbers only, checked outside the game)

        /// <summary>The draw: which share of the match, how much notice, which fall.</summary>
        public static void Draw(System.Random rng, out float share, out float notice, out int seed)
        {
            share = 0.5f + 0.1f * (float)rng.NextDouble();
            notice = LeastNotice + (MostNotice - LeastNotice) * (float)rng.NextDouble();
            seed = rng.Next(0, 0x10000);
        }

        /// <summary>Seconds of the match at which lightning strikes, as it looks now. <paramref name="limit"/> 0: no time limit;
        /// <paramref name="scoreLimit"/> 0: no score limit. The leader's pace so far says when he will be at his share; a pace is
        /// believed from three tenths of the limit on.</summary>
        public static float StrikesAt(float share, float elapsed, float limit, float lead, float scoreLimit)
        {
            float byTime = limit > 1f ? share * limit : float.MaxValue, byScore = float.MaxValue;
            if (scoreLimit > 0f && lead >= 0.3f * scoreLimit && elapsed > 20f) byScore = elapsed * share * scoreLimit / Mathf.Max(0.01f, lead);
            return Mathf.Min(byTime, byScore);
        }

        /// <summary>The strike of a cell that is on its way already: it follows the leader's pace, but never comes with less notice than
        /// <paramref name="least"/> and never hangs over the map for more than a minute.</summary>
        public static float Follow(float comesAt, float least, float at) => Mathf.Clamp(at, comesAt + least, comesAt + Mathf.Max(60f, least));

        // ------------------------------------------------------------------------------------------------ the match

        private void Update()
        {
            if (NetWorld.Shows) { Follow(); return; }
            if (_phase == Phase.Done) { After(); return; }
            if (_phase == Phase.Waits)
            {
                if (Time.time < _nextLook) return;
                _nextLook = Time.time + 0.5f;
            }
            var mm = MatchManager.Instance;
            if (mm == null || TelemetryMatchReplayer.IsPlaying || mm.IsAimLabMode || !Wanted) { Pending = false; Stop(); return; }
            if (mm.State != MatchState.Playing) { if (_phase == Phase.Comes) Stop(); return; }
            if (!_drawn)
            {
                _drawn = true;
                Draw(new System.Random(), out _share, out _notice, out _seed);
                Pending = false;
                Drawn = FormattableString.Invariant($"at={_share:0.000};notice={_notice:0};mark={_seed}");
            }
            var thing = Target();
            if (thing == null) { Stop(); _phase = Phase.Done; return; }        // the players were faster
            float elapsed = mm.ElapsedPlayingSeconds, limit = mm.Settings != null ? mm.Settings.timeLimitSeconds : 0f, lead = 0f, at = Forced;
            bool looks = _phase == Phase.Waits;
            if (!looks && Forced <= 0f && Time.time >= _nextLook && elapsed < _comesAt + 0.85f * (_strikesAt - _comesAt)) { _nextLook = Time.time + 1f; looks = true; }
            if (looks && Forced <= 0f)
            {
                var who = mm.Participants;
                for (int i = 0; i < who.Count; i++) if (who[i] != null) lead = Mathf.Max(lead, mm.GetDisplayScore(who[i]));
                at = StrikesAt(_share, elapsed, limit, lead, mm.ScoreLimit);
                if (_phase == Phase.Comes) _strikesAt = Follow(_comesAt, _least, at);
            }
            if (_phase == Phase.Waits)
            {
                // a very short match gets a shorter notice, never less than what one needs to get away
                float notice = Forced > 0f ? Mathf.Min(_notice, Mathf.Max(3f, Forced - 2f)) : limit > 1f ? Mathf.Clamp(limit * 0.25f, 8f, _notice) : _notice;
                if (elapsed < at - notice) return;
                _phase = Phase.Comes;
                _comesAt = elapsed;
                _least = Mathf.Min(notice, LeastNotice);
                _strikesAt = Mathf.Max(at, elapsed + _least);
                _step = 0;
                Storm()?.Quiet(_strikesAt - elapsed + 15f);       // the fall has flashes of its own (LR2LevoFlicker)
                Debug.Log(FormattableString.Invariant($"[LR2] Levolution: a storm cell comes, lightning in {_strikesAt - elapsed:0.0} s (share {_share:0.000}, {elapsed:0} of {limit:0} s, leader {lead:0} of {mm.ScoreLimit})"));
            }
            float all = Mathf.Max(0.1f, _strikesAt - _comesAt), k = Mathf.Clamp01((elapsed - _comesAt) / all);
            Left = _strikesAt - elapsed;
            // the clients are told at the start and whenever the moment moves
            if (NetWorld.Decides && (_step == 0 && _said == 0f || Mathf.Abs(_strikesAt - _said) > 0.5f)) { _said = _strikesAt; NetWorld.StormComes(_seed, Left); }
            Blows(k);
            if (_step < At.Length && k >= At[_step])
            {
                Nearer(thing, _seed, _step++);
                thing.GetReady(WayOf(thing));
            }
            if (elapsed >= _strikesAt) Hit(thing);
        }

        private static float Sq(float v) => v * v;

        /// <summary>Cell and gusts at this part of the notice, 0..1.</summary>
        private static void Blows(float k)
        {
            WeatherSystem.StormCell = Mathf.SmoothStep(0f, 1f, k * 1.6f);
            // one gust in the middle, the stronger one just before the bolt
            WeatherSystem.Gust = 0.35f * Mathf.Exp(-Sq((k - 0.45f) / 0.1f)) + 0.8f * Mathf.Exp(-Sq((k - 0.9f) / 0.08f));
        }

        /// <summary>The cell moves on, so many seconds after the bolt was called.</summary>
        private static void Goes(float after)
        {
            float gone = after / 25f;
            WeatherSystem.StormCell = Mathf.Clamp01(1f - gone);
            WeatherSystem.Gust = 0.5f * Mathf.Clamp01(1f - gone * 6f);
        }

        private void Stop()
        {
            if (Left < 0f && _phase != Phase.Comes) return;
            WeatherSystem.StormCell = WeatherSystem.Gust = 0f;
            Left = -1f;
            if (_phase == Phase.Comes) { _phase = Phase.Done; NetWorld.StormStops(); }
        }

        // ------------------------------------------------------------------------------------------------ a client of a network match

        private float _netCame, _netStrikes;

        /// <summary>The storm as the server has it: it came <paramref name="since"/> seconds ago and strikes in <paramref name="left"/>.</summary>
        internal static void NetComes(int seed, float since, float left)
        {
            var s = s_instance;
            if (s == null || s._phase == Phase.Done) return;
            s._netCame = Time.time - since;
            s._netStrikes = Time.time + left;
            s._seed = seed;
            if (s._phase == Phase.Comes) return;
            s._phase = Phase.Comes;
            // who joins in the middle of the notice does not hear the thunder that is over
            s._step = 0;
            float k = since / Mathf.Max(0.1f, since + left);
            while (s._step < At.Length && At[s._step] < k - 0.05f) s._step++;
            Storm()?.Quiet(left + 15f);
            Debug.Log(FormattableString.Invariant($"[LR2] Levolution: a storm cell comes, lightning in {left:0.0} s by the server's word"));
        }

        internal static void NetStops() { if (s_instance != null) s_instance.Stop(); }

        /// <summary>The server's lightning hit <paramref name="since"/> seconds ago. The fall has an entry of its own.</summary>
        internal static void NetBolt(float came, float since)
        {
            var s = s_instance;
            Came = came;
            if (s == null) return;
            s._phase = Phase.Done;
            Left = -1f;
            var thing = Target();
            if (thing == null || since >= 25f) { WeatherSystem.StormCell = WeatherSystem.Gust = 0f; return; }
            if (since < 1f && WeatherSystem.Instance != null) WeatherSystem.Instance.StrikeThing(thing.Top);
            s._boltAt = -1f;
            s._by = Time.time - since;
            s._thing = thing;
        }

        private void Follow()
        {
            if (_phase == Phase.Done) { After(); return; }
            if (_phase != Phase.Comes) return;
            var mm = MatchManager.Instance;
            var thing = Target();
            if (mm == null || thing == null || mm.State == MatchState.Ended) { Stop(); return; }
            float k = Mathf.Clamp01((Time.time - _netCame) / Mathf.Max(0.1f, _netStrikes - _netCame));
            Left = _netStrikes - Time.time;
            Blows(k);
            if (_step < At.Length && k >= At[_step])
            {
                Nearer(thing, _seed, _step++);
                thing.GetReady(WayOf(thing));
            }
        }

        private int WayOf(LR2BigThing thing) => _seed % Mathf.Max(1, thing.Ways);

        private static LR2BigThing Target()
        {
            foreach (var s in LR2Levolution.Stacks) if (s != null && s.isActiveAndEnabled && s.Stands) return s;
            return null;
        }

        private static LR2StormFx Storm() => WeatherSystem.Instance != null ? WeatherSystem.Instance.StormFx : null;

        private static void Nearer(LR2BigThing thing, int seed, int step)
        {
            // it comes from behind the thing that it will hit
            Vector3 from = thing.Foot;
            from.y = 0f;
            float turn = Mathf.Atan2(from.x, from.z) * Mathf.Rad2Deg + LR2ShellMesh.Rnd(seed, step, 61) * 50f - 25f;
            WeatherSystem.Instance?.Thunderhead(Quaternion.Euler(0f, turn, 0f) * Vector3.forward, Far[step]);
            if (step == 1 || step == 3) LR2LevoSounds.Gust(LR2.Audio.LR2Audio.ListenerPosition + Vector3.up * 9f + thing.Foot.normalized * 12f, step == 1 ? 0.35f : 0.6f);
        }

        private void Hit(LR2BigThing thing)
        {
            _phase = Phase.Done;
            Left = -1f;
            Came = Mathf.Max(0.1f, _strikesAt - _comesAt);
            NetWorld.Bolt(Came);
            bool seen = WeatherSystem.Instance != null && WeatherSystem.Instance.StrikeThing(thing.Top);
            _boltAt = Time.time + (seen ? LR2StormFx.Leader : 0f);
            _by = Time.time;
            _thing = thing;
        }

        private LR2BigThing _thing;

        private void After()
        {
            if (_boltAt >= 0f && Time.time >= _boltAt)
            {
                _boltAt = -1f;
                if (_thing != null && _thing.Stands) _thing.Begin(WayOf(_thing), _seed, null, replay: false, lightning: true);
            }
            if (_thing == null) return;
            // the cell moves on
            Goes(Time.time - _by);
            if (Time.time - _by >= 25f) _thing = null;
        }

        private static float s_replayAt = float.NaN;

        /// <summary>The notice of a match that is watched again, the same as it was: cell, gusts and the thunder that comes nearer.</summary>
        /// <param name="since">Seconds after the BIG_FALL row, which is written when the bolt lands; below 0 before it.</param>
        /// <param name="came">How long the cell was on its way (<see cref="Came"/>).</param>
        internal static void Replay(float since, float came, int seed)
        {
            float after = since + LR2StormFx.Leader, k = (after + came) / came, was = s_replayAt;
            s_replayAt = k;
            if (came <= 0f || k < 0f || after > 25f) { WeatherSystem.StormCell = WeatherSystem.Gust = 0f; return; }
            if (after >= 0f) { Goes(after); return; }
            Blows(k);
            if (!(k > was) || (k - was) * came > 0.6f) return;      // a jump: what thundered before it is over
            for (int i = 0; i < At.Length; i++)
            {
                if (k < At[i] || was >= At[i]) continue;
                var thing = Target();
                if (thing == null) return;
                if (i == 0) Storm()?.Quiet(came + 15f);
                Nearer(thing, seed, i);
            }
        }
    }
}

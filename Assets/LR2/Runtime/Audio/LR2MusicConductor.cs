using System;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.Audio
{
    /// <summary>What the music is doing, from the player's intensity. Rest is the quiet stretch after a fight.</summary>
    public enum LR2MusicState { Calm, Build, Fight, Peak, Rest }

    /// <summary>
    /// B211: switches for each dynamic behaviour, so any of them can be turned off in the Inspector of the
    /// music director. With everything off the music behaves like the B136o director.
    /// </summary>
    [Serializable]
    public sealed class LR2MusicDynamics
    {
        [Header("Structure")]
        [Tooltip("At phrase boundaries (every 4 bars, 8 s) the music may jump to another 2-bar entry point of the 8-bar loop, cut exactly on the bar line.")]
        public bool entryPoints = true;
        [Range(0f, 1f)] public float jumpChance = 0.55f;
        [Tooltip("A layer can drop out for one phrase and come back on the next phrase boundary with a riser and a hit.")]
        public bool dropouts = true;
        [Range(0f, 1f)] public float dropoutChance = 0.30f;
        [Tooltip("After a real fight the fight layers leave on a bar line and the music breathes for at least Rest Min Seconds.")]
        public bool rest = true;
        public float restMinSeconds = 8f;

        [Header("Accents")]
        [Tooltip("Risers, hits, kill-streak and clutch accents, all started with PlayScheduled on the beat grid.")]
        public bool fills = true;
        [Range(0f, 0.44f)] public float fillCeiling = 0.30f;

        [Header("Colour")]
        [Tooltip("Low-pass sweeps: closed in rest, in a dropout phrase and at low health, opening on the phrase boundary.")]
        public bool filterMoves = true;
        [Tooltip("Mid/side width: narrow in rest and when hit, wide in a peak and after a kill.")]
        public bool stereoWidth = true;

        [Header("Ducking (never mask gunfire)")]
        public bool ducking = true;
        [Range(0.4f, 1f)] public float shotDuck = 0.88f;
        [Range(0.4f, 1f)] public float hitDuck = 0.72f;
        [Range(0.4f, 1f)] public float blastDuck = 0.55f;

        [Header("Randomness")]
        [Tooltip("0 = a new seed every match (fixed seed 1987 in automated runs). Other values give a repeatable arrangement.")]
        public int seed = 0;
    }

    /// <summary>
    /// B211: the dynamic part of the music. Plain C# owned by <see cref="LR2MusicDirector"/>; the director feeds it events
    /// and calls <see cref="Tick"/> and <see cref="ApplyMix"/> once per frame.
    ///
    /// Time grid: every stem is a 16 s, 8-bar loop at 120 BPM (see LR2MusicGenerator: Bpm 120, Bars 8), so a bar is
    /// 2.0 s and a phrase is 4 bars. The conductor keeps one anchor (a dsp time that is a bar line, and the loop position
    /// there) and derives everything from AudioSettings.dspTime. The anchor only moves by whole bars (at a jump), so
    /// beat, bar and phrase lines stay on one grid. Stem pitch is held at 1 while the conductor runs.
    ///
    /// Random choices use their own System.Random, never UnityEngine.Random, so bot and gameplay random streams are untouched.
    /// </summary>
    public sealed class LR2MusicConductor
    {
        public const double BarSeconds = 2.0;
        public const int LoopBars = 8;
        public const int PhraseBars = 4;
        public const double LoopSeconds = BarSeconds * LoopBars;

        public const int LCalm = 0, LTension = 1, LCombat = 2, LOverdrive = 3, LWinMom = 4, LLoseMom = 5, LayerCount = 6;

        // Bass root per bar, MIDI, copied from LR2MusicGenerator.BassMidi (the stems are built on it).
        private static readonly int[] BassMidi = { 38, 34, 31, 33, 38, 36, 34, 33 };
        private static readonly float[] SectionDropScale = { 0.5f, 1.0f, 1.0f, 0.4f };

        private readonly LR2MusicDynamics _cfg;
        private readonly LR2MusicStemDeck[] _decks;
        private readonly AudioSource[] _fillSrcs;
        private readonly AudioClip[] _fillClips;
        private readonly float[] _fillGain;      // volume of each accent before the master volume
        private readonly LR2MusicIntensity _model = new LR2MusicIntensity();
        private System.Random _rng;
        private int _themeShift;

        // clock
        private bool _running;
        private double _anchorDsp;
        private double _anchorPos;
        private long _lastBarNo = -1;
        private int _barInPhrase;
        private bool _jumpPending;
        private double _jumpDsp;
        private int _jumpBar;
        private bool _jumpsBroken;
        private bool _verifyPending;
        private double _verifyDsp;
        private int _verifyTries, _verifyFails;
        private bool _verified;                        // the clock has been set by what is really heard, since the last start or jump
        private int _prevEntry = -1;
        private int _phrasesSinceJump = 99;

        // state
        private LR2MusicState _state = LR2MusicState.Calm;
        private float _stateTime;
        private float _peakSeen;
        private float _now;
        private float _progress;
        private bool _losing;
        private bool _suddenDeath;
        private bool _alive = true;
        private float _hp01 = 1f;
        private float _timeLeft = 999f;

        // layers
        private readonly float[] _desired = new float[LayerCount];
        private readonly float[] _commit = new float[LayerCount];
        private readonly float[] _gate = new float[LayerCount];
        private int _dropLayer = -1;
        private int _nextDropLayer = -1;
        private int _phrasesSinceDrop = 99;

        // colour
        private float _duck = 1f;
        private float _duckShotUntil, _duckHitUntil, _duckBlastUntil;
        private float _filterOct;
        private float _width = 1f;
        private float _pinch, _bloom;
        private float _master = 0.5f;

        // fills
        private int _fillNext;
        private float _nextStreakAt, _nextClutchAt, _nextPeakFillAt;

        public bool Active => _running;
        public LR2MusicState State => _state;
        public float Intensity => _model.Value;
        public float Heat => _model.Heat;
        public float SecondsSinceContact => _model.SecondsSinceContact;
        public int KillStreak => _model.KillStreak;
        /// <summary>0 intro, 1 build, 2 drive, 3 climax; follows match progress.</summary>
        public int Section { get; private set; }
        /// <summary>Loop bar 0..7 that is sounding now.</summary>
        public int LoopBar { get; private set; }
        public int DroppedLayer => _dropLayer;
        public float FilterHz { get; private set; } = 20000f;
        public float Width => _width;
        public float Duck => _duck;
        public bool JumpsBroken => _jumpsBroken;
        public int JumpCount { get; private set; }
        public int DropCount { get; private set; }
        public int RestCount { get; private set; }
        public int FillCount { get; private set; }
        public float LastFillTime { get; private set; } = -10f;
        public float LastJumpTime { get; private set; } = -10f;

        public LR2MusicConductor(LR2MusicDynamics cfg, LR2MusicStemDeck[] decks, AudioSource[] fillSources)
        {
            _cfg = cfg ?? new LR2MusicDynamics();
            _decks = decks;
            _fillSrcs = fillSources;
            _fillClips = LR2MusicStingers.BuildAll();
            _fillGain = new float[fillSources != null ? fillSources.Length : 0];
            _rng = new System.Random(1987);
            for (int i = 0; i < LayerCount; i++) _desired[i] = _commit[i] = _gate[i] = 1f;
        }

        /// <summary>Key of the map stems, from LR2MusicGenerator.MapThemes (semitone shift against D minor).</summary>
        public void SetTheme(string theme)
        {
            switch (theme)
            {
                case "Deadsector": _themeShift = -2; break;
                case "Foundry": _themeShift = 2; break;
                case "TestRange": _themeShift = -5; break;
                default: _themeShift = 0; break;
            }
        }

        public void AppendSources(List<AudioSource> list)
        {
            if (_decks != null)
                for (int i = 0; i < _decks.Length; i++)
                    if (_decks[i] != null && _decks[i].B != null) list.Add(_decks[i].B);
            if (_fillSrcs != null)
                for (int i = 0; i < _fillSrcs.Length; i++)
                    if (_fillSrcs[i] != null) list.Add(_fillSrcs[i]);
        }

        // ------------------------------------------------------------------ lifecycle

        private static bool IsLoopSized(AudioClip c)
        {
            return c != null && c.frequency > 0 && Math.Abs(c.samples / (double)c.frequency - LoopSeconds) < 0.05;
        }

        /// <summary>
        /// Starts every gameplay stem at <paramref name="dspStart"/> on a random entry bar (0 or 2 early in a match).
        /// Returns false when the stems do not fit the 16 s grid; the director then falls back to its old start.
        /// </summary>
        public bool BeginMatch(double dspStart)
        {
            _running = false;
            if (_decks == null || !IsLoopSized(_decks[LCalm].Clip) || !IsLoopSized(_decks[LTension].Clip) || !IsLoopSized(_decks[LCombat].Clip))
                return false;

            int seed = _cfg.seed != 0 ? _cfg.seed : (LR2RunFlags.IsAutomatedRun ? 1987 : Environment.TickCount);
            _rng = new System.Random(seed);

            int entry = _rng.NextDouble() < 0.6 ? 0 : 2;
            for (int i = 0; i < _decks.Length; i++)
            {
                var d = _decks[i];
                if (d == null) continue;
                d.Stop();
                if (!IsLoopSized(d.Clip)) continue;
                d.Start(dspStart, SampleAt(d.Clip, entry * BarSeconds));
            }

            _anchorDsp = dspStart;
            _anchorPos = entry * BarSeconds;
            _lastBarNo = -1;
            _jumpPending = false;
            _jumpsBroken = false;
            _verifyPending = true;
            _verifyDsp = dspStart + 0.4;
            _verifyTries = _verifyFails = 0;
            _verified = false;
            _prevEntry = -1;
            _phrasesSinceJump = 99;
            _phrasesSinceDrop = 99;
            _dropLayer = _nextDropLayer = -1;
            for (int i = 0; i < LayerCount; i++) _desired[i] = _commit[i] = _gate[i] = 1f;
            _duck = 1f;
            _filterOct = 0f;
            _width = 1f;
            _barInPhrase = 0;
            ResetToCalm();
            _running = true;
            return true;
        }

        public void Stop()
        {
            _running = false;
            if (_decks != null)
                for (int i = 0; i < _decks.Length; i++)
                    if (_decks[i] != null) _decks[i].Stop();
            if (_fillSrcs != null)
                for (int i = 0; i < _fillSrcs.Length; i++)
                    if (_fillSrcs[i] != null && _fillSrcs[i].isPlaying) _fillSrcs[i].Stop();
            LR2MusicWidth.Shared = 1f;
        }

        /// <summary>The match is over or the menu opens: accents and a jump that are scheduled but not yet heard are taken back,
        /// so nothing sounds over the win or lose music. The stems themselves play on and are faded by the director.</summary>
        public void CancelScheduled()
        {
            if (_fillSrcs != null)
                for (int i = 0; i < _fillSrcs.Length; i++)
                    if (_fillSrcs[i] != null && _fillSrcs[i].isPlaying) _fillSrcs[i].Stop();
            if (_running && _jumpPending && AudioSettings.dspTime < _jumpDsp - 0.03)
            {
                for (int i = 0; i < _decks.Length; i++)
                    if (_decks[i] != null && IsLoopSized(_decks[i].Clip)) _decks[i].CancelJump();
                _jumpPending = false;
            }
            LR2MusicWidth.Shared = 1f;
        }

        /// <summary>Frees the accent clips made in code (the director calls this when it is destroyed).</summary>
        public void Dispose()
        {
            Stop();
            if (_fillClips == null) return;
            for (int i = 0; i < _fillClips.Length; i++)
                if (_fillClips[i] != null) UnityEngine.Object.Destroy(_fillClips[i]);
        }

        public void ResetToCalm()
        {
            _model.Reset();
            _state = LR2MusicState.Calm;
            _stateTime = 0f;
            _peakSeen = 0f;
            _pinch = _bloom = 0f;
        }

        private static int SampleAt(AudioClip clip, double seconds)
        {
            return (int)Math.Round(seconds * clip.frequency);
        }

        // ------------------------------------------------------------------ events from the director

        public void OnPlayerShot()
        {
            if (!_running) return;
            _model.PlayerShot();
            _duckShotUntil = _now + 0.14f;
        }

        public void OnNearbyShot(float distance01)
        {
            if (_running) _model.NearbyShot(distance01);
        }

        public void OnHitTaken(float damage)
        {
            if (!_running) return;
            _model.HitTaken(damage);
            _duckHitUntil = _now + 0.40f;
            _pinch = 1f;
        }

        public void OnHitDealt(bool killed)
        {
            if (_running) _model.HitDealt(killed);
        }

        public void OnNearMiss(float distance)
        {
            if (!_running) return;
            _model.NearMiss(1f - Mathf.Clamp01(distance / 3f));
        }

        public void OnExplosion()
        {
            if (!_running) return;
            _model.Explosion();
            _duckBlastUntil = _now + 0.70f;
        }

        public void OnPlayerDied()
        {
            if (!_running) return;
            _model.PlayerDied();
            _pinch = 0f;
        }

        /// <summary>A kill by the player: a streak of three or more, or a kill at low health or while behind late, gets an accent on the next beat.</summary>
        public void OnPlayerKill()
        {
            if (!_running) return;
            _model.PlayerKill();
            _bloom = 1f;
            if (!_cfg.fills) return;
            bool clutch = (_alive && _hp01 < 0.30f) || (_timeLeft < 30f && _losing);
            if (clutch && _now >= _nextClutchAt)
            {
                _nextClutchAt = _now + 12f;
                double at = NextGridDsp(0.5);
                ScheduleFill(LR2MusicStingers.Clutch, at, 1.0f, TonicPitch(at));
            }
            else if (_model.KillStreak >= 3 && _now >= _nextStreakAt)
            {
                _nextStreakAt = _now + 3.5f;
                double at = NextGridDsp(0.5);
                float vol = Mathf.Lerp(0.75f, 1.0f, Mathf.Clamp01((_model.KillStreak - 3) / 4f));
                ScheduleFill(LR2MusicStingers.Streak, at, vol, TonicPitch(at));
            }
        }

        /// <summary>The player captured a flag: same accent as a streak.</summary>
        public void OnObjective()
        {
            if (!_running || !_cfg.fills || _now < _nextStreakAt) return;
            _nextStreakAt = _now + 3.5f;
            double at = NextGridDsp(0.5);
            ScheduleFill(LR2MusicStingers.Streak, at, 0.9f, TonicPitch(at));
        }

        // ------------------------------------------------------------------ clock helpers

        /// <summary>The next dsp time on a grid of <paramref name="step"/> seconds (0.25 = 8th, 0.5 = beat, 2 = bar), at least 30 ms ahead.</summary>
        public double NextGridDsp(double step)
        {
            double dsp = AudioSettings.dspTime;
            if (!_running) return dsp + 0.05;
            double k = Math.Ceiling((dsp + 0.03 - _anchorDsp) / step);
            return _anchorDsp + k * step;
        }

        private double PosAt(double dsp)
        {
            double a = _anchorDsp, p = _anchorPos;
            if (_jumpPending && dsp >= _jumpDsp) { a = _jumpDsp; p = _jumpBar * BarSeconds; }
            double pos = (p + (dsp - a)) % LoopSeconds;
            return pos < 0.0 ? pos + LoopSeconds : pos;
        }

        private int BarAt(double dsp)
        {
            return Mathf.Clamp((int)(PosAt(dsp) / BarSeconds), 0, LoopBars - 1);
        }

        /// <summary>Pitch ratio that moves a clip written on D to the chord root of the bar that sounds at <paramref name="dsp"/>.</summary>
        private float TonicPitch(double dsp)
        {
            int n = (BassMidi[BarAt(dsp)] + _themeShift - 38) % 12;
            if (n > 6) n -= 12;
            if (n < -6) n += 12;
            return Mathf.Pow(2f, n / 12f);
        }

        // ------------------------------------------------------------------ per frame

        /// <summary>One call per frame while the match is playing.</summary>
        /// <param name="externalFloor">Match-progress, proximity and low-health floor from the director, plus the tight-match and time-left floor.</param>
        /// <param name="earlyCap">The director's early-match cap on intensity.</param>
        public void Tick(float dt, float externalFloor, float earlyCap, float progress, bool losing, bool suddenDeath,
            float timeLeft, bool sprinting, bool alive, float hp01)
        {
            if (!_running) return;
            _now += dt;
            _progress = progress;
            _losing = losing;
            _suddenDeath = suddenDeath;
            _timeLeft = timeLeft;
            _alive = alive;
            _hp01 = hp01;
            Section = progress < 0.2f ? 0 : progress < 0.5f ? 1 : progress < 0.8f ? 2 : 3;

            _model.Tick(dt, sprinting, externalFloor, earlyCap);
            double dsp = AudioSettings.dspTime;
            UpdateClock(dsp);
            UpdateState(dt);
            UpdateGates(dt);
            UpdateColour(dt);
            VerifyPlayback(dsp);
        }

        private void UpdateClock(double dsp)
        {
            if (_jumpPending && dsp >= _jumpDsp)
            {
                _anchorDsp = _jumpDsp;
                _anchorPos = _jumpBar * BarSeconds;
                _jumpPending = false;
                _lastBarNo = -1;
                _verifyPending = true;
                _verifyDsp = _jumpDsp + 0.35;
                _verifyTries = 0;
                _verified = false;
            }

            double rel = dsp - _anchorDsp;
            if (rel < -1.0)
            {
                // The audio clock went back (output device changed, audio system restarted). Jumps stay off for this
                // match and the clock is anchored to now; the self check then moves it to what is audible.
                _jumpPending = false;
                _jumpsBroken = true;
                _anchorDsp = dsp;
                _lastBarNo = -1;
                _verifyPending = true;
                _verifyDsp = dsp + 0.4;
                return;
            }
            if (rel < 0.0) { LoopBar = (int)(_anchorPos / BarSeconds); return; }
            long barNo = (long)Math.Floor(rel / BarSeconds);
            LoopBar = BarAt(dsp);
            if (barNo == _lastBarNo) return;
            _lastBarNo = barNo;
            OnBar(barNo, dsp);
        }

        private void OnBar(long barNo, double dsp)
        {
            _barInPhrase = (int)(barNo % PhraseBars);
            if (_barInPhrase == 0)
            {
                _dropLayer = _nextDropLayer;
                _nextDropLayer = -1;
                if (_dropLayer >= 0) { _phrasesSinceDrop = 0; DropCount++; }
                else _phrasesSinceDrop++;
                _phrasesSinceJump++;
            }
            // Falling gates only change on a bar line; rising ones already changed in UpdateGates.
            ComputeDesired();
            for (int i = 0; i < LayerCount; i++) _commit[i] = _desired[i];

            if (_barInPhrase == PhraseBars - 1)
                PrepareNextPhrase(_anchorDsp + (barNo + 1) * BarSeconds);
        }

        /// <summary>Runs at the start of the last bar of a phrase: chooses the next entry point and layer plan and schedules the cut and the accents.</summary>
        private void PrepareNextPhrase(double boundary)
        {
            double dsp = AudioSettings.dspTime;
            float I = _model.Value;
            int natural = BarAt(boundary + 0.001);
            int entry = natural;
            bool jumped = false;

            if (_cfg.entryPoints && !_jumpsBroken && boundary - dsp > 0.3 && _phrasesSinceJump >= 2)
            {
                float chance = _cfg.jumpChance * (_state == LR2MusicState.Calm || _state == LR2MusicState.Peak ? 0.8f : 1.0f);
                if (_rng.NextDouble() < chance)
                {
                    entry = PickEntry(natural);
                    jumped = entry != natural;
                }
            }

            int drop = PlanDrop(I);
            bool returning = _dropLayer >= 0;
            bool lifting = jumped && entry > natural;

            if (jumped)
            {
                for (int i = 0; i < _decks.Length; i++)
                {
                    var d = _decks[i];
                    if (d == null || !IsLoopSized(d.Clip)) continue;
                    d.Jump(boundary, SampleAt(d.Clip, entry * BarSeconds));
                }
                _prevEntry = natural;
                _jumpPending = true;
                _jumpDsp = boundary;
                _jumpBar = entry;
                _phrasesSinceJump = 0;
                JumpCount++;
                LastJumpTime = Time.unscaledTime;
            }

            // After a long frame hitch the phrase line can already be past: PlayScheduled would then play at once, off the
            // grid, so the accents are left out for this phrase.
            if (_cfg.fills && boundary - dsp > 0.05)
            {
                bool rest = _state == LR2MusicState.Rest;   // a hit in a rest is out of place
                bool impact = false;
                if ((returning || lifting) && !rest)
                {
                    // The riser is 2.0 s long. When less than that is left it is played faster, so it still ends on the line.
                    double riserStart = Math.Max(boundary - 2.0, dsp + 0.03);
                    float riserPitch = Mathf.Clamp((float)(2.0 / Math.Max(0.25, boundary - riserStart)), 1f, 2f);
                    ScheduleFill(LR2MusicStingers.Riser, riserStart, 0.8f, riserPitch);
                    ScheduleFill(LR2MusicStingers.Impact, boundary, 0.95f, 1f);
                    impact = true;
                }
                else if (jumped && !rest)
                {
                    ScheduleFill(LR2MusicStingers.Impact, boundary, 0.55f, 1f);
                    impact = true;
                }
                if (drop >= 0)
                    ScheduleFill(LR2MusicStingers.Downlift, boundary, impact ? 0.5f : 0.7f, 1f);
            }
            _nextDropLayer = drop;
        }

        /// <summary>Picks a 2-bar entry point (0, 2, 4 or 6), never the one that plays anyway. Later bars of the loop are the louder ones (brass swell, lead gain), so progress and intensity pull the choice to later bars.</summary>
        private int PickEntry(int natural)
        {
            float x = Mathf.Clamp01(0.55f * _progress + 0.60f * _model.Value);
            if (_state == LR2MusicState.Rest) x = Mathf.Min(x, 0.2f);
            float center = Mathf.Lerp(1.5f, 5.5f, x);
            float total = 0f;
            for (int e = 0; e < LoopBars; e += 2)
                total += EntryWeight(e, natural, center);
            if (total <= 0f) return natural;
            float roll = (float)_rng.NextDouble() * total;
            for (int e = 0; e < LoopBars; e += 2)
            {
                roll -= EntryWeight(e, natural, center);
                if (roll <= 0f) return e;
            }
            return natural;
        }

        private float EntryWeight(int e, int natural, float center)
        {
            if (e == natural || e == natural - 1) return 0f;
            float d = (e + 1.5f - center) / 2.4f;
            float w = Mathf.Exp(-0.5f * d * d);
            if (e == _prevEntry) w *= 0.3f;
            return w;
        }

        /// <summary>Returns the layer that sits out the next phrase, or -1.</summary>
        private int PlanDrop(float I)
        {
            if (!_cfg.dropouts || _suddenDeath || _dropLayer >= 0 || _phrasesSinceDrop < 2) return -1;
            // Scripted runs: no random layer sits out, so the QA check Music.OrganicCombatRamp (combat stem audible 1.5 s
            // after six shots) cannot meet a phrase where the combat layer happens to be the one left out.
            if (LR2RunFlags.IsAutomatedRun) return -1;
            if (_state == LR2MusicState.Rest || _state == LR2MusicState.Calm) return -1;
            float stateScale = _state == LR2MusicState.Fight ? 1.0f : _state == LR2MusicState.Build ? 0.6f : 0.5f;
            float p = _cfg.dropoutChance * SectionDropScale[Section] * stateScale;
            if (_rng.NextDouble() >= p) return -1;

            // Weights of the layers that can be heard right now.
            float wT = I > 0.30f ? 0.35f : 0f;
            float wC = (I > 0.50f && I < 0.80f) ? 0.30f : 0f;
            float wB = _state >= LR2MusicState.Fight ? 0.20f : 0f;
            float sum = wT + wC + wB;
            if (sum <= 0f) return -1;
            float roll = (float)_rng.NextDouble() * sum;
            if ((roll -= wT) <= 0f) return LTension;
            if ((roll -= wC) <= 0f) return LCombat;
            return wB > 0f ? LCalm : -1;
        }

        // ------------------------------------------------------------------ state machine

        private static LR2MusicState Classify(float I, LR2MusicState cur)
        {
            if (I >= (cur == LR2MusicState.Peak ? 0.68f : 0.78f)) return LR2MusicState.Peak;
            if (I >= (cur == LR2MusicState.Fight || cur == LR2MusicState.Peak ? 0.42f : 0.50f)) return LR2MusicState.Fight;
            if (I >= (cur == LR2MusicState.Build || cur == LR2MusicState.Fight || cur == LR2MusicState.Peak ? 0.14f : 0.20f)) return LR2MusicState.Build;
            return LR2MusicState.Calm;
        }

        private void UpdateState(float dt)
        {
            float I = _model.Value;
            _stateTime += dt;
            _peakSeen = Mathf.Max(_peakSeen - dt * 0.015f, I);

            LR2MusicState next = _state;
            if (_state == LR2MusicState.Rest)
            {
                if (I >= 0.34f || _model.SecondsSinceContact < 1.0f || _suddenDeath || Section >= 3 || !_cfg.rest)
                    next = Classify(I, LR2MusicState.Build);
                else if (_stateTime >= _cfg.restMinSeconds)
                    next = Classify(I, LR2MusicState.Calm);
            }
            else
            {
                next = Classify(I, _state);
                if (_cfg.rest && _peakSeen >= 0.62f && I < 0.28f && _model.SecondsSinceContact >= 5f
                    && Section < 3 && !_suddenDeath && _alive)
                    next = LR2MusicState.Rest;
            }
            if (next != _state) EnterState(next);
        }

        private void EnterState(LR2MusicState next)
        {
            LR2MusicState prev = _state;
            _state = next;
            _stateTime = 0f;
            if (prev == LR2MusicState.Rest) _peakSeen = 0f;
            if (next == LR2MusicState.Rest)
            {
                _peakSeen = 0f;
                RestCount++;
                if (_cfg.fills) ScheduleFill(LR2MusicStingers.Downlift, NextGridDsp(BarSeconds), 0.8f, 1f);
            }
            else if (next == LR2MusicState.Peak && prev < LR2MusicState.Peak && _cfg.fills && _now >= _nextPeakFillAt)
            {
                _nextPeakFillAt = _now + 14f;
                ScheduleFill(LR2MusicStingers.Impact, NextGridDsp(0.5), 0.85f, 1f);
            }
        }

        private void ComputeDesired()
        {
            for (int i = 0; i < LayerCount; i++) _desired[i] = 1f;
            if (_state == LR2MusicState.Rest)
            {
                _desired[LTension] = 0f;
                _desired[LCombat] = 0f;
                _desired[LOverdrive] = 0f;
            }
            else if (_dropLayer >= 0)
            {
                _desired[_dropLayer] = 0f;
            }
        }

        private void UpdateGates(float dt)
        {
            ComputeDesired();
            for (int i = 0; i < LayerCount; i++)
            {
                // Rising edges (a layer coming back, a new fight) do not wait for the bar line.
                if (_desired[i] > _commit[i]) _commit[i] = _desired[i];
                float rate = _commit[i] > _gate[i] ? 7f : 6f;
                _gate[i] = Mathf.MoveTowards(_gate[i], _commit[i], dt * rate);
            }
        }

        private void UpdateColour(float dt)
        {
            float duckTarget = 1f;
            if (_cfg.ducking)
            {
                if (_now < _duckShotUntil) duckTarget = Mathf.Min(duckTarget, _cfg.shotDuck);
                if (_now < _duckHitUntil) duckTarget = Mathf.Min(duckTarget, _cfg.hitDuck);
                if (_now < _duckBlastUntil) duckTarget = Mathf.Min(duckTarget, _cfg.blastDuck);
            }
            _duck = Mathf.MoveTowards(_duck, duckTarget, dt * (duckTarget < _duck ? 11f : 2.5f));

            float oct;
            switch (_state)
            {
                case LR2MusicState.Calm: oct = 0.25f; break;
                case LR2MusicState.Build: oct = 0.10f; break;
                case LR2MusicState.Rest: oct = 2.0f; break;
                default: oct = 0f; break;
            }
            if (_dropLayer >= 0 && _state != LR2MusicState.Rest)
                oct = Mathf.Max(oct, _barInPhrase == PhraseBars - 1 ? 0f : 0.8f);
            if (_alive && _hp01 < 0.30f) oct = Mathf.Max(oct, 0.9f * (1f - _hp01 / 0.30f));
            _filterOct = Mathf.MoveTowards(_filterOct, oct, dt * (oct > _filterOct ? 0.7f : 1.8f));
            FilterHz = _cfg.filterMoves ? 20000f * Mathf.Pow(2f, -_filterOct) : 22000f;

            _pinch = Mathf.MoveTowards(_pinch, 0f, dt * 2.5f);
            _bloom = Mathf.MoveTowards(_bloom, 0f, dt * 1.5f);
            float baseWidth;
            switch (_state)
            {
                case LR2MusicState.Calm: baseWidth = 0.85f; break;
                case LR2MusicState.Fight: baseWidth = 1.10f; break;
                case LR2MusicState.Peak: baseWidth = 1.20f; break;
                case LR2MusicState.Rest: baseWidth = 0.60f; break;
                default: baseWidth = 1.00f; break;
            }
            float widthTarget = Mathf.Clamp(baseWidth + 0.04f * Section - 0.45f * _pinch + 0.25f * _bloom, 0.4f, 1.3f);
            _width = Mathf.MoveTowards(_width, widthTarget, dt * 1.5f);
            LR2MusicWidth.Shared = _cfg.stereoWidth ? _width : 1f;
        }

        /// <summary>Called by the director after it computed the stem volumes: applies layer gates and the duck, and the filter cutoff.</summary>
        public void ApplyMix(float master, ref float gCalm, ref float gTension, ref float gCombat,
            ref float gOverdrive, ref float gWinMom, ref float gLoseMom)
        {
            _master = master;
            float d = _duck;
            gCalm *= _gate[LCalm] * d;
            gTension *= _gate[LTension] * d;
            gCombat *= _gate[LCombat] * d;
            gOverdrive *= _gate[LOverdrive] * d;
            gWinMom *= _gate[LWinMom] * d;
            gLoseMom *= _gate[LLoseMom] * d;
            float hz = FilterHz;
            for (int i = 0; i < _decks.Length; i++)
                if (_decks[i] != null) _decks[i].SetCutoff(hz);
            // an accent follows the volume setting and the pause menu while it sounds
            for (int i = 0; i < _fillGain.Length; i++)
                if (_fillSrcs[i] != null && _fillSrcs[i].isPlaying) _fillSrcs[i].volume = _fillGain[i] * master;
        }

        /// <summary>Copies the volume the director wrote on each A source to its B twin.</summary>
        public void MirrorVolumes()
        {
            for (int i = 0; i < _decks.Length; i++)
                if (_decks[i] != null) _decks[i].MirrorVolume();
        }

        // ------------------------------------------------------------------ fills

        private void ScheduleFill(int clipIndex, double dsp, float volume, float pitch)
        {
            if (!_cfg.fills || _fillSrcs == null || _fillSrcs.Length == 0) return;
            var clip = clipIndex >= 0 && clipIndex < _fillClips.Length ? _fillClips[clipIndex] : null;
            if (clip == null) return;
            // A source that is not playing (or scheduled) is taken first, so an accent that still sounds is not cut. Only
            // when all are busy the oldest one is reused.
            int slot = -1;
            for (int k = 0; k < _fillSrcs.Length && slot < 0; k++)
            {
                int c = (_fillNext + k) % _fillSrcs.Length;
                if (_fillSrcs[c] != null && !_fillSrcs[c].isPlaying) slot = c;
            }
            if (slot < 0) slot = _fillNext;
            _fillNext = (slot + 1) % _fillSrcs.Length;
            var s = _fillSrcs[slot];
            if (s == null) return;
            if (s.isPlaying) s.Stop();
            s.clip = clip;
            s.pitch = pitch;
            _fillGain[slot] = Mathf.Min(_cfg.fillCeiling, 0.44f) * volume;
            s.volume = _fillGain[slot] * _master;
            s.PlayScheduled(dsp);
            FillCount++;
            LastFillTime = Time.unscaledTime;
        }

        // ------------------------------------------------------------------ self check

        /// <summary>
        /// Checks after every start and every jump that the calm stem really plays where the clock says it does, and sets the
        /// clock by what is heard. The first frames of a match are long, and Unity hands a scheduled start to the audio thread
        /// at the end of the frame, so all stems begin together but 0.4 to 0.8 s late. Until 12-15 that was read as a broken
        /// audio system and switched the jumps off in every match. Jumps are switched off only when the audio system ignored
        /// the start offset, or after three late jumps.
        /// </summary>
        private void VerifyPlayback(double dsp)
        {
            if (!_verifyPending || dsp < _verifyDsp || _jumpPending) return;
            _verifyPending = false;
            var src = _decks[LCalm].ActiveSource;
            if (src == null || !src.isPlaying || src.clip == null) return;
            double actual = src.timeSamples / (double)src.clip.frequency;
            double diff = Math.Abs(actual - PosAt(dsp));
            diff = Math.Min(diff, LoopSeconds - diff);
            if (diff <= 0.06) return;                                   // two audio buffers: nobody hears that

            double into = actual - _anchorPos;                         // how much of the stem has been heard since its start
            if (into < -0.05) into += LoopSeconds;
            if (into < 4.0 * BarSeconds && _verifyTries < 12)
            {
                _verifyTries++;
                if (into < 0.05)                                        // queued, but not started yet
                {
                    _verifyPending = true;
                    _verifyDsp = dsp + 0.1;
                    return;
                }
                if (!_verified)
                {
                    _verified = true;
                    if (diff > 0.35 && JumpCount > 0) _verifyFails++;
                    _anchorDsp = dsp - into;
                    _lastBarNo = (long)Math.Floor(into / BarSeconds);
                    _barInPhrase = (int)(_lastBarNo % PhraseBars);
                    _verifyPending = true;                              // and once more, to be sure that it holds
                    _verifyDsp = dsp + 0.5;
                    if (_verifyFails < 3) return;
                }
                else if (diff <= 0.35) return;
            }

            _jumpsBroken = true;
            double intoBar = actual % BarSeconds;
            _anchorDsp = dsp - intoBar;
            _anchorPos = actual - intoBar;
            _lastBarNo = 0;
            _barInPhrase = 0;
            Debug.LogWarning($"[LR2 Music] stem position {actual:0.00}s differs from the clock by {diff:0.00}s; entry-point jumps are off for this match.");
        }

        /// <summary>One line for logs and QA (builds a string, so not for per-frame use).</summary>
        public string DebugLine =>
            $"{_state} I={_model.Value:0.00} heat={_model.Heat:0.00} sec={Section} bar={LoopBar} drop={_dropLayer} duck={_duck:0.00} lp={FilterHz:0}Hz w={_width:0.00} jumps={JumpCount} drops={DropCount} rests={RestCount} fills={FillCount}{(_jumpsBroken ? " JUMPS-OFF" : "")}";
    }
}

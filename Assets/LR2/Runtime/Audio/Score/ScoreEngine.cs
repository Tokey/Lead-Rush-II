using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace LR2.Score
{
    /// <summary>
    /// One piece of music while it plays: the clock with its bar lines, the composer who writes the next bar shortly before it sounds, and the mixer.
    /// The game (LR2ScorePlayer) and the console renderer use this class in the same way: give it the state, push events, take sound. One
    /// thread calls <see cref="Render"/>; <see cref="SetState"/> and <see cref="Push"/> may come from another one.
    /// </summary>
    public sealed unsafe class ScoreEngine : IDisposable
    {
        public readonly ScoreMixer mixer;
        /// <summary>How long before its bar line a bar is written, in bars. The later, the fresher the state of the game in it.</summary>
        public double leadBars = 0.5;

        private const int Remember = 16, QueueMax = 32;
        private readonly ScoreClock[] _bars = new ScoreClock[Remember];
        private readonly ScoreMix[] _mixes = new ScoreMix[Remember];
        private int _made;                              // bars written so far
        private int _beatBar, _beat;                    // the next beat the composer is asked about
        private ScoreClock _next;
        private double _nextLength;
        private bool _nextKnown;
        private readonly List<NoteEvent> _notes = new List<NoteEvent>(2048);
        private IScoreComposer _composer;

        private readonly object _lock = new object();
        private ScoreState _state, _stateIn;
        private readonly ScoreEvent[] _queue = new ScoreEvent[QueueMax], _taken = new ScoreEvent[QueueMax];
        private int _queued;

        /// <summary>Time spent in the composer and in the mixer, in ticks of the Stopwatch.</summary>
        public long composeTicks, mixTicks;
        public int BarsWritten => _made;
        public string LastError { get; private set; } = "";

        // for tools only: what was written and when
        public Action<ScoreClock, ScoreState, List<NoteEvent>, ScoreMix> onBar;
        public Action<ScoreEvent, ScoreClock, List<NoteEvent>, ScoreMix> onReact;

        public ScoreEngine(int rate) { mixer = new ScoreMixer(rate); }

        public void Dispose() => mixer.Dispose();

        public double Time => mixer.Time;
        public bool Playing => _composer != null;
        /// <summary>The bar that sounds now.</summary>
        public ScoreClock Clock => _made == 0 ? _next : BarAt(mixer.Time, out _);
        public ScoreState State { get { lock (_lock) return _stateIn; } }

        /// <summary>Starts a new piece at bar 0 a moment from now.</summary>
        public void Begin(in ScoreSetup setup, ScoreKit kit, IScoreComposer composer, in ScoreState state, float fadeIn)
        {
            var s = setup;
            s.sampleRate = mixer.Rate;
            mixer.SetKit(kit);
            mixer.SetSeed(s.seed);
            _state = state;
            mixer.roomLevel = Distance(state);
            switch (s.map)
            {
                case "Deadsector": mixer.SetRoom(2.4f, 1.15f, 0.2f, 1.1f); break;       // cold and empty
                case "Foundry": mixer.SetRoom(1.9f, 1.05f, 0.12f, 1f); break;           // a hall of metal
                case "TestRange": mixer.SetRoom(1.1f, 0.8f, 0.16f, 0.85f); break;
                case "Manhattan": mixer.SetRoom(3.2f, 1.2f, 0.18f, 1.15f); break;        // the street canyon
                case "Jungle": mixer.SetRoom(1.8f, 0.9f, 0.22f, 1.0f); break;            // damp canopy
                case "Desert": mixer.SetRoom(1.4f, 0.85f, 0.14f, 0.9f); break;           // wide dry air
                case "Menu": mixer.SetRoom(3f, 1.2f, 0.2f, 1.2f); break;
                default: mixer.SetRoom(1.6f, 1f, 0.16f, 1f); break;
            }
            _composer = composer;
            lock (_lock) { _stateIn = state; _queued = 0; }
            _made = _beatBar = _beat = 0;
            composer.Begin(s, kit);
            _next = new ScoreClock { bar = 0, barStart = mixer.Time + 0.08, secondsPerBeat = 0.5, beatsPerBar = 4 };
            _nextKnown = false;
            mixer.Fade(0f, 0f);
            mixer.Fade(1f, Math.Max(0.02f, fadeIn));
        }

        /// <summary>No piece any more; the mixer gives silence until the next <see cref="Begin"/>. Fade out before.</summary>
        public void End()
        {
            _composer = null;
            _made = 0;
            mixer.SetKit(null);
        }

        /// <summary>A fight is close, a calm stretch is wide, and to a dead player everything is far away.</summary>
        private static float Distance(in ScoreState s)
        {
            if (!s.alive) return 1.7f;
            float hot = ScoreMath.Clamp01((s.intensity - 0.15f) / 0.55f);
            return ScoreMath.Lerp(1.25f, 0.75f, hot * hot * (3f - 2f * hot));
        }

        public void SetState(in ScoreState s) { lock (_lock) _stateIn = s; }

        public void Push(ScoreEventKind kind, float size)
        {
            lock (_lock)
            {
                if (_queued >= QueueMax) return;
                _queue[_queued++] = new ScoreEvent(kind, size, 0.0);
            }
        }

        /// <summary>Stereo frames, as many as asked for.</summary>
        public void Render(float* dst, int frames)
        {
            while (frames > 0)
            {
                int n = Math.Min(frames, ScoreMixer.Chunk * 4);
                Think();
                long t0 = Stopwatch.GetTimestamp();
                mixer.Render(dst, n);
                mixTicks += Stopwatch.GetTimestamp() - t0;
                dst += n * 2;
                frames -= n;
            }
        }

        private void Think()
        {
            if (_composer == null) return;
            int events;
            lock (_lock)
            {
                _state = _stateIn;
                events = _queued;
                if (events > 0) Array.Copy(_queue, _taken, events);
                _queued = 0;
            }
            mixer.roomLevel = Distance(_state);
            long t0 = Stopwatch.GetTimestamp();
            try
            {
                Bars();
                for (int i = 0; i < events; i++) React(_taken[i], mixer.Time);
                Beats();
            }
            catch (Exception e)
            {
                // a mistake of the composer must not stop the sound for good: this bar stays as it is, the next one is tried again
                LastError = e.ToString();
                _nextKnown = false;
                if (_made > 0)
                {
                    var last = _bars[(_made - 1) % Remember];
                    if (_next.barStart <= mixer.Time) { _next = last; _next.bar++; _next.barStart = mixer.Time + 0.5; }
                }
            }
            composeTicks += Stopwatch.GetTimestamp() - t0;
        }

        private static double Length(in ScoreClock c) => Math.Max(0.4, c.secondsPerBeat * Math.Max(1, c.beatsPerBar));

        private void Bars()
        {
            double now = mixer.Time;
            for (int guard = 0; guard < 4; guard++)
            {
                if (!_nextKnown)
                {
                    _composer.NextBar(ref _next);
                    if (_next.beatsPerBar < 1) _next.beatsPerBar = 4;
                    if (_next.secondsPerBeat < 0.2 || _next.secondsPerBeat > 2.0) _next.secondsPerBeat = 0.5;
                    _nextLength = Length(_next);
                    _nextKnown = true;
                }
                double lead = ScoreMath.Clamp((float)leadBars, 0.05f, 0.95f) * (_made == 0 ? _nextLength : Length(_bars[(_made - 1) % Remember]));
                if (now < _next.barStart - lead) return;

                var mix = ScoreMix.Unity;
                _notes.Clear();
                _composer.ComposeBar(_next, _state, _notes, ref mix);
                TakeBack();
                mixer.Plan(_notes);
                mixer.BarMix(mix, _next.barStart, _nextLength);
                mixer.beatSeconds = _next.secondsPerBeat;
                _bars[_made % Remember] = _next;
                _mixes[_made % Remember] = mix;
                _made++;
                onBar?.Invoke(_next, _state, _notes, mix);
                _next.barStart += _nextLength;
                _next.bar++;
                _nextKnown = false;
            }
        }

        /// <summary>Once per beat, just before it sounds, React with kind None: the composer answers what has no event (sprint, aim, contact, health).</summary>
        private void Beats()
        {
            double now = mixer.Time;
            while (_beatBar < _made)
            {
                if (_beatBar < _made - Remember + 1) { _beatBar = _made - 1; _beat = 0; }
                var c = _bars[_beatBar % Remember];
                double at = c.barStart + _beat * c.secondsPerBeat;
                if (now < at - 0.02) return;
                if (++_beat >= c.beatsPerBar) { _beat = 0; _beatBar++; }
                if (now < at + 0.1) React(new ScoreEvent(ScoreEventKind.None, 0f, 0.0), Math.Max(at, now));
            }
        }

        private void TakeBack()
        {
            double from = Math.Max(_composer.StopFrom, 0.0);
            mixer.DropPlanned(_composer.StopGroup, from);
            mixer.LetGo(_composer.ReleaseGroup, Math.Max(from, mixer.Time));
        }

        /// <summary>The written bar that sounds at this moment, or the nearest one.</summary>
        private ScoreClock BarAt(double t, out int slot)
        {
            slot = 0;
            for (int i = _made - 1; i >= 0 && i > _made - Remember; i--)
            {
                slot = i % Remember;
                if (_bars[slot].barStart <= t + 1e-6) return _bars[slot];
            }
            return _bars[slot];
        }

        private void React(ScoreEvent what, double time)
        {
            if (_made == 0) return;
            what.time = time;
            var clock = BarAt(what.time, out int slot);
            var bar = _mixes[slot];
            var mix = bar;
            mix.hold = 0f;
            _notes.Clear();
            _composer.React(what, clock, _state, _notes, ref mix);
            TakeBack();
            mixer.Plan(_notes);
            if (!Same(mix, bar))
                mixer.ReactMix(mix, mix.hold > 0f ? what.time + mix.hold : clock.barStart + Length(clock));
            onReact?.Invoke(what, clock, _notes, mix);
        }

        private static bool Same(in ScoreMix a, in ScoreMix b) =>
            a.drums == b.drums && a.bass == b.bass && a.harmony == b.harmony && a.lead == b.lead && a.fx == b.fx &&
            a.cutoff == b.cutoff && a.sideChain == b.sideChain && a.width == b.width;
    }
}

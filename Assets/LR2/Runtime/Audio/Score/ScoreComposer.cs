using System;
using System.Collections.Generic;

namespace LR2.Score
{
    /// <summary>Own small random generator (splitmix64): the same seed gives the same piece on every machine; the random numbers of the game stay untouched.</summary>
    internal struct ScoreRandom
    {
        private ulong _s;
        public ScoreRandom(ulong seed) { _s = seed; Next(); }
        private static ulong Mix(ulong z) { z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; return z ^ (z >> 31); }
        /// <summary>A stream of its own for one bar and one layer: a bar that is written again comes out the same.</summary>
        public static ScoreRandom For(ulong seed, int a, int b) => new ScoreRandom(Mix(seed + 0x9E3779B97F4A7C15UL * (ulong)(uint)(a + 1)) ^ Mix(0xD1B54A32D192ED03UL * (ulong)(uint)(b + 7)));
        public ulong Next() { _s += 0x9E3779B97F4A7C15UL; return Mix(_s); }
        public float Value => (Next() >> 40) * (1f / 16777216f);
        public float Range(float a, float b) => a + (b - a) * Value;
        public int Int(int n) => n <= 1 ? 0 : (int)(Next() >> 33) % n;
        public bool Chance(float p) => Value < p;
        /// <summary>-1..1, mostly near 0.</summary>
        public float Bell() => (Value + Value + Value) * (2f / 3f) - 1f;
        public int Pick(float[] weights, int n)
        {
            float sum = 0f;
            for (int i = 0; i < n; i++) if (weights[i] > 0f) sum += weights[i];
            if (sum <= 0f) return 0;
            float v = Value * sum; int last = 0;
            for (int i = 0; i < n; i++)
            {
                if (weights[i] <= 0f) continue;
                last = i; v -= weights[i];
                if (v < 0f) return i;
            }
            return last;
        }
    }

    /// <summary>
    /// Writes the music of the game bar by bar while the match is played. Three speeds: within one beat (React: accents, filter, what plays at all),
    /// at the next phrase (StartPhrase: role, chords, figures, tune), over the match (form: keys, turning points, the last 30 seconds).
    /// It writes for a rock band: guitars, picked bass, drums; synth pulse, drone and clean guitar are the colour behind it. Straight time, open fifths.
    /// Rule by rule in the other files: Harmony, Riff, Drums, Bass, Motif, Form, React; the character of the maps in ScoreStyles.
    /// Everything is allocated in Begin.
    /// </summary>
    public sealed partial class ScoreComposer : IScoreComposer
    {
        internal enum Ins : byte
        {
            Kick, Kick2, Snare, Snare2, Clap, TomL, TomM, TomH, BigDrum, MetalA, MetalB, HatC, HatO, Ride, Shaker, Perc1, Perc2, Crash,
            BassSus, BassPluck, BassGrit, OstA, OstB, Arp, PadDark, PadWarm, Strings, Brass, LeadA, LeadB, Stab, Riser, Downlift, Impact, Sub, Texture1, Texture2, Heartbeat,
            GtrMute, GtrChord, GtrNote, Scrape, Count
        }

        private static readonly string[] InsNames =
        {
            "kick", "kick2", "snare", "snare2", "clap", "tomL", "tomM", "tomH", "bigdrum", "metalA", "metalB", "hatC", "hatO", "ride", "shaker", "perc1", "perc2", "crash",
            "bassSus", "bassPluck", "bassGrit", "ostA", "ostB", "arp", "padDark", "padWarm", "strings", "brass", "leadA", "leadB", "stab", "riser", "downlift", "impact", "sub", "texture1", "texture2", "heartbeat",
            "gtrMute", "gtrChord", "gtrNote", "scrape"
        };

        [Flags]
        internal enum Part : uint
        {
            None = 0, Bass = 1, Grit = 2, Sub = 4, OstA = 8, OstB = 16, Arp = 32, PadDark = 64, PadWarm = 128, Strings = 256, Brass = 512, Tex1 = 2048, Tex2 = 4096, Riff = 8192
        }

        /// <summary>The figures of one half of a phrase (4 bars).</summary>
        private sealed class Half
        {
            public readonly Groove groove = new Groove();
            public BassKind bass;
            public Riff riff;                                       // one of the riffs of the match, never written to
            public readonly Figure ostA = new Figure(), ostB = new Figure(), arp = new Figure();
        }

        private sealed class PhrasePlan
        {
            public int number, startBar, bars, tonic, stage;
            public ScoreScale mode;
            public Role role;
            public Cycle cycle;
            public readonly Chord[] chord = new Chord[16];          // by half bars
            public readonly bool[] sameAs = new bool[16];           // the chord of the half bar before goes on
            public readonly sbyte[] pad = new sbyte[17 * 4];        // four voices per half bar; the first four are those before the phrase
            public readonly Half[] half = { new Half(), new Half() };
            public readonly TuneNote[] tune = new TuneNote[TuneMax];
            public int tunes, tuneInBass;
            public LeadForm form;
            public Part parts, partsLate;                           // late: from the second half on
            public Fill fillMid, fillEnd;
            public int fillMidStep, fillEndStep, strip;
            public float fillEndSize, crash, sweepFrom, sweepTo;
            public bool softStart, riser;
            public ulong alt;                                       // instruments that take the sound of the other palette
            public Half Half(int inPhrase) => half[inPhrase >= 4 ? 1 : 0];
            public int Slot(int inPhrase, int step) => Math.Min(bars * 2 - 1, Math.Max(0, inPhrase * 2 + (step >= 8 ? 1 : 0)));
            /// <summary>Step 16 asks for the chord of the next bar; behind the end the phrase begins again.</summary>
            public Chord At(int inPhrase, int step) { int s = inPhrase * 2 + step / 8; return chord[s >= bars * 2 ? 0 : s]; }
            public Chord AtStep(int step) => chord[Math.Min(bars * 2 - 1, Math.Max(0, step / 8))];
            public bool ChangesAt(int inPhrase, int step) { int s = inPhrase * 2 + step / 8; return s < bars * 2 && !sameAs[s]; }
            /// <summary>Steps until the chord changes.</summary>
            public int StepsLeft(int inPhrase, int step, int most)
            {
                int s = inPhrase * 2 + step / 8, n = 1;
                while (s + n < bars * 2 && sameAs[s + n]) n++;
                return Math.Min(most, n * 8);
            }
        }

        private sealed class BarPlan
        {
            public int bar = -1, inPhrase, beats = 4;
            public double start, spb, limit = double.MaxValue;      // limit: held notes end here (a phrase that was cut)
            public PhrasePlan phrase;
            public float energy, energyEnd;
            public bool floor, run, quietPulse, quietBass, padAgain, tuneInBass, tuneWithoutFloor, dead;
            public Fill fill; public int fillStep; public float fillSize, crash;
            public Part parts;
            public int climb;
            public float gtrGain, gtrCut;
            public bool wash;                                       // a second crash inside a wide part
            public readonly bool[] mute = new bool[Lanes];
            public readonly float[] lift = new float[Lanes];
            public float drumGain, bassLift, bassCut, bassGain, dry, ostLift, ostGain, ostCut, padGain, padCut, leadGain, leadCut, brassGain, stringsGain;
            public ScoreMix mix;
            public float EnergyAt(float step) => energy + (energyEnd - energy) * step * 0.0625f;
            public double End => start + spb * beats;
        }

        // ---------------------------------------------------------------- the contract
        public short StopGroup { get; private set; }
        public double StopFrom { get; private set; }
        public short ReleaseGroup { get; private set; }

        private ulong _seed;
        private ScoreRandom _rng;
        private ScoreStyle _style;
        private float _matchSeconds;
        private readonly short[] _ins = new short[(int)Ins.Count], _insAlt = new short[(int)Ins.Count];
        private readonly float[] _insLow = new float[(int)Ins.Count], _insHigh = new float[(int)Ins.Count], _altLow = new float[(int)Ins.Count], _altHigh = new float[(int)Ins.Count];
        private ulong _alt, _altNow;        // bit per instrument: this one plays with the sound of the other palette (another scene, another band)
        private float _riserSeconds, _downSeconds;

        private const int Ring = 8;
        private readonly BarPlan[] _bars = new BarPlan[Ring];
        private readonly PhrasePlan[] _phrases = new PhrasePlan[Ring];
        private int _lastBar;               // the last bar that is planned

        /// <summary>For tools only: one line of text per phrase and per bar (null in the game).</summary>
        public static Action<string> Trace;

        // writing
        private List<NoteEvent> _out;
        private short _mask, _again;
        private double _from, _limit = double.MaxValue;
        private bool _allocated;

        public void Begin(in ScoreSetup setup, IScoreKit kit)
        {
            if (!_allocated)
            {
                for (int i = 0; i < Ring; i++) { _bars[i] = new BarPlan(); _phrases[i] = new PhrasePlan(); }
                for (int i = 0; i < _cycles.Length; i++) _cycles[i] = new Cycle();
                _tryCycle = new Cycle(); _bestCycle = new Cycle();
                for (int i = 0; i < _grooves.Length; i++) _grooves[i] = new Groove();
                for (int i = 0; i < _riffs.Length; i++) _riffs[i] = new Riff();
                _tryRiff = new Riff();
                for (int i = 0; i < _ostinatos.Length; i++) _ostinatos[i] = new Figure();
                for (int i = 0; i < _arps.Length; i++) _arps[i] = new Figure();
                _allocated = true;
            }
            _seed = setup.seed ^ MapHash(setup.map);
            _style = ScoreStyles.For(setup.map);
            _matchSeconds = setup.matchSeconds;
            _rng = new ScoreRandom(_seed ^ 0x5C0E5C0E5C0E5C0EUL);
            for (int i = 0; i < Ring; i++) _bars[i].bar = -1;
            _lastBar = -1;
            ReadKit(kit);
            PlanHarmony(ref _rng);
            PlanMotifs(ref _rng);
            PlanRiffs(ref _rng);
            PlanGrooves(ref _rng);
            PlanFigures(ref _rng);
            PlanForm(ref _rng);
            ResetReact();
            if (Trace != null) TracePlan();
            StopGroup = 0; ReleaseGroup = 0; StopFrom = 0d;
        }

        /// <summary>The same number on two maps gives two pieces.</summary>
        private static ulong MapHash(string map)
        {
            ulong h = 14695981039346656037UL;
            if (map != null) for (int i = 0; i < map.Length; i++) h = (h ^ char.ToLowerInvariant(map[i])) * 1099511628211UL;
            return h;
        }

        private void ReadKit(IScoreKit kit)
        {
            for (int i = 0; i < (int)Ins.Count; i++)
            {
                short main = kit.Find(InsNames[i]);
                _ins[i] = main;
                short night = kit.Find("nd." + InsNames[i]), war = kit.Find("wm." + InsNames[i]);
                _insAlt[i] = night >= 0 && night != main ? night : war >= 0 && war != main ? war : main;
                _insLow[i] = _altLow[i] = 0f; _insHigh[i] = _altHigh[i] = 127f;
                if (main < 0) continue;
                kit.Range(main, out float low, out float high);
                if (high > low) { _insLow[i] = low; _insHigh[i] = high; }
                kit.Range(_insAlt[i], out low, out high);
                if (high > low) { _altLow[i] = low; _altHigh[i] = high; }
            }
            _riserSeconds = _ins[(int)Ins.Riser] >= 0 ? kit.Seconds(_ins[(int)Ins.Riser]) : 0f;
            _downSeconds = _ins[(int)Ins.Downlift] >= 0 ? kit.Seconds(_ins[(int)Ins.Downlift]) : 0f;
        }

        public void NextBar(ref ScoreClock clock)
        {
            clock.beatsPerBar = 4;
            clock.secondsPerBeat = 60.0 / NextTempo(clock.bar);
        }

        public void ComposeBar(in ScoreClock clock, in ScoreState state, List<NoteEvent> notes, ref ScoreMix mix)
        {
            StopGroup = 0; ReleaseGroup = 0; StopFrom = 0d;
            ScoreState st = state;
            Follow(ref st, clock.barStart - 2.0 * clock.secondsPerBeat);
            BarPlan b = _bars[clock.bar & (Ring - 1)];
            b.bar = clock.bar; b.start = clock.barStart; b.spb = clock.secondsPerBeat; b.beats = clock.beatsPerBar;
            b.limit = double.MaxValue; b.padAgain = false;
            _lastBar = Math.Max(_lastBar, clock.bar);
            if ((_cut || b.bar == _cutAt) && _phrase != null && b.bar < _phrase.startBar + _phrase.bars) { StopGroup = ScoreLayer.All; StopFrom = b.start - Early; ReleaseGroup = Held; }
            PlanBar(b, st);
            Write(b, ScoreLayer.All, notes, double.MinValue, 0);
            mix = b.mix;
            if (Trace != null) TraceBar(b);
        }

        // ---------------------------------------------------------------- writing

        private void Write(BarPlan b, short mask, List<NoteEvent> notes, double from, short again)
        {
            _out = notes; _mask = mask; _from = from; _again = again; _limit = b.limit; _alt = b.phrase.alt;
            WriteDrums(b);
            WriteBass(b);
            WriteRiff(b);
            WriteOstinato(b);
            WriteHarmony(b);
            WriteLead(b);
            WriteFx(b);
            _out = null; _mask = 0; _from = double.MinValue; _again = 0; _limit = double.MaxValue;
        }

        private double At(BarPlan b, float step) => b.start + step * b.spb * 0.25;
        private double StepSeconds(BarPlan b) => b.spb * 0.25;
        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);

        private static bool Pitched(Ins ins) => ins >= Ins.BassSus && ins <= Ins.Stab || ins == Ins.Sub || ins >= Ins.GtrMute && ins <= Ins.GtrNote;

        private void Add(short layer, Ins ins, double start, double length, float midi, float vel, float pan = 0f, float cut = 1f, float slide = 0f, float attack = 0f, float release = 0f)
        {
            if ((layer & _mask) == 0 || vel < 0.03f) return;
            bool other = ((_alt >> (int)ins) & 1UL) != 0UL;
            short index = other ? _insAlt[(int)ins] : _ins[(int)ins];
            if (index < 0) return;
            if (start < _from)
            {
                // a held note that was cut goes on from here, everything else that is over stays over
                if ((layer & _again) == 0 || start + length < _from + 0.25) return;
                length -= _from - start; start = _from; attack = Math.Max(attack, 0.04f);
            }
            if (start < 0.0) start = 0.0;
            if (start >= _limit) return;
            if (start + length > _limit + 0.05) length = _limit + 0.05 - start;
            if (Pitched(ins))
            {
                float low = other ? _altLow[(int)ins] : _insLow[(int)ins], high = other ? _altHigh[(int)ins] : _insHigh[(int)ins];
                midi = FoldF(midi, low, high);
                if (slide > 0f) slide = FoldF(slide, low, high);
            }
            _out.Add(new NoteEvent
            {
                start = start, length = (float)Math.Max(0.02, length), instrument = index, midi = midi, velocity = Clamp01(vel), pan = pan < -1f ? -1f : pan > 1f ? 1f : pan,
                cutoff = Clamp01(cut), slideTo = slide, group = layer, attack = attack, release = release
            });
        }
    }
}

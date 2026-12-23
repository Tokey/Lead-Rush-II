using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace LR2.Score
{
    /// <summary>
    /// The live score as a stream of sound. A worker thread runs the composer and the mixer and keeps a few hundredths of a second ready; the audio
    /// thread only copies (<see cref="Read"/>); a second thread reads the instruments of the next piece from the disk while the piece before it
    /// plays on. So neither a slow frame nor a loading map stops the music, and the music costs the frame nothing. No UnityEngine here: the
    /// console renderer plays the same class against a clock (render stream).
    /// </summary>
    public sealed unsafe class ScoreStream : IDisposable
    {
        private const int RingFrames = 1 << 15, Block = 128;

        /// <summary>Volume, muffling and the hole for steps and shots, set by the main thread.</summary>
        public readonly ScorePost post;
        public readonly int rate;
        /// <summary>Seconds of sound kept ready: how late the music answers. Short in a match, long in the menu and while a map loads.</summary>
        public volatile float ready = 0.07f;
        /// <summary>The music stands still and costs nothing (the slider of the player is at zero).</summary>
        public volatile bool hold;
        /// <summary>Why there is no music, or null. After that the stream stays silent for good.</summary>
        public string Failed { get; private set; }

        private readonly string _root;
        private readonly Func<IScoreComposer> _makeComposer;
        private readonly float[] _ring = new float[RingFrames * 2];
        private long _written, _read;
        private readonly AutoResetEvent _wake = new AutoResetEvent(false);
        private readonly Thread _thread;
        private volatile bool _quit, _sounding;

        // from the main thread to the worker, under the lock
        private readonly object _gate = new object();
        private string _wantKit, _prepare;
        private ScoreSetup _wantSetup;
        private float _wantOut, _wantIn;
        private int _wantId;
        private ScoreState _state;
        private readonly ScoreEvent[] _events = new ScoreEvent[64];
        private int _eventN;

        // the worker's own
        private ScoreKit _kit, _next;
        private string _nextName;
        private int _nowId, _fadeFor;
        private long _mix0, _compose0;
        private double _time0;
        private int _bars, _extra;

        // the thread that reads kits
        private Thread _loader;
        private string _loadName, _loadError;
        private ScoreKit _loadKit;
        private double _loadSeconds;
        private volatile bool _loadDone, _loadCancel;

        // the audio thread's own
        private float _in, _lastL, _lastR;
        private int _gaps;

        /// <summary>How often the ring ran dry.</summary>
        public int Gaps => _gaps;
        public bool Sounding => _sounding;
        /// <summary>Number of the piece that plays now, as returned by <see cref="Play"/>.</summary>
        public int Now => _nowId;
        public string KitLine { get; private set; } = "";
        public string LastError { get; private set; } = "";
        public int Voices { get; private set; }

        public ScoreStream(string packRoot, Func<IScoreComposer> makeComposer, int rate)
        {
            _root = packRoot;
            _makeComposer = makeComposer;
            this.rate = rate;
            post = new ScorePost(rate);
            _thread = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "LR2 score" };
            _thread.Start();
        }

        // ------------------------------------------------------------------------------------------------ main thread

        /// <summary>Another piece: its kit is read, then the piece that plays now fades out and the new one starts. Returns its number.</summary>
        public int Play(string kit, in ScoreSetup setup, in ScoreState state, float fadeOut, float fadeIn)
        {
            int id;
            lock (_gate)
            {
                _wantKit = kit; _wantSetup = setup; _wantOut = fadeOut; _wantIn = fadeIn;
                _state = state;
                _eventN = 0;
                id = ++_wantId;
            }
            _wake.Set();
            return id;
        }

        /// <summary>This kit will be wanted soon: it is read while the piece that plays now goes on.</summary>
        public void Prepare(string kit)
        {
            lock (_gate) _prepare = kit;
            _wake.Set();
        }

        public void Stop(float fadeOut)
        {
            lock (_gate) { _wantKit = null; _wantOut = fadeOut; _eventN = 0; ++_wantId; }
            _wake.Set();
        }

        /// <summary>The newest state of the piece asked for last; the one that is still fading out does not hear of it.</summary>
        public void SetState(in ScoreState s) { lock (_gate) _state = s; }

        public void Push(ScoreEventKind kind, float size)
        {
            lock (_gate) if (_eventN < _events.Length) _events[_eventN++] = new ScoreEvent(kind, size, 0.0);
            _wake.Set();
        }

        public void Dispose()
        {
            _quit = true;
            _loadCancel = true;
            _wake.Set();
            if (Thread.CurrentThread != _thread) _thread.Join(1000);
        }

        /// <summary>What the piece that plays now has cost so far.</summary>
        public string Report()
        {
            lock (_gate) return _report ?? "";
        }
        private string _report;

        // ------------------------------------------------------------------------------------------------ audio thread

        /// <summary>Stereo frames, always as many as asked for; silence when there is nothing.</summary>
        public void Read(float* dst, int frames)
        {
            long r = _read, w = Volatile.Read(ref _written);
            int have = (int)Math.Min(frames, Math.Max(0L, w - r));
            if (have > 0)
            {
                fixed (float* ring = _ring)
                {
                    int at = (int)(r & (RingFrames - 1)), first = Math.Min(have, RingFrames - at);
                    float* s = ring + at * 2;
                    for (int i = 0; i < first * 2; i++) dst[i] = s[i];
                    float* d = dst + first * 2;
                    for (int i = 0; i < (have - first) * 2; i++) d[i] = ring[i];
                }
                Volatile.Write(ref _read, r + have);
            }
            // the start and the end of a gap must not click: the sound comes in within 5 ms, and runs out from its last value
            for (int i = 0; i < have && (_in < 1f || _lastL != 0f || _lastR != 0f); i++)
            {
                dst[i * 2] = dst[i * 2] * _in + _lastL;
                dst[i * 2 + 1] = dst[i * 2 + 1] * _in + _lastR;
                _in = Math.Min(1f, _in + 1f / 240f);
                RunOut();
            }
            if (have < frames)
            {
                if (_in > 0f)
                {
                    if (_sounding && !hold) _gaps++;
                    _in = 0f;
                    if (have > 0) { _lastL = dst[(have - 1) * 2]; _lastR = dst[(have - 1) * 2 + 1]; }
                    else { _lastL = _endL; _lastR = _endR; }
                }
                for (int i = have; i < frames; i++)
                {
                    RunOut();
                    dst[i * 2] = _lastL;
                    dst[i * 2 + 1] = _lastR;
                }
            }
            _endL = dst[(frames - 1) * 2]; _endR = dst[(frames - 1) * 2 + 1];
            post.Process(dst, frames);
            if (_sounding && !hold && w - r - have < (long)(ready * rate) + _extra) _wake.Set();
        }

        private float _endL, _endR;

        private void RunOut()
        {
            _lastL *= 0.975f; _lastR *= 0.975f;
            if (Math.Abs(_lastL) < 1e-5f) _lastL = 0f;
            if (Math.Abs(_lastR) < 1e-5f) _lastR = 0f;
        }

        // ------------------------------------------------------------------------------------------------ worker

        private void Work()
        {
            ScoreEngine e = null;
            try
            {
                e = new ScoreEngine(rate);
                int gapsKnown = 0;
                fixed (float* ring = _ring)
                    while (!_quit)
                    {
                        Turn(e);
                        if (_sounding && !hold)
                        {
                            // a ring that ran dry gets more to hold, up to an eighth of a second
                            int gaps = Volatile.Read(ref _gaps);
                            if (gaps != gapsKnown) { gapsKnown = gaps; _extra = Math.Min(_extra + rate / 60, rate / 8); }
                            int target = Math.Min(RingFrames - 2 * Block, (int)(ready * rate) + _extra);
                            long w = _written;
                            while (!_quit && w - Volatile.Read(ref _read) < target)
                            {
                                e.Render(ring + (w & (RingFrames - 1)) * 2, Block);
                                w += Block;
                                Volatile.Write(ref _written, w);
                            }
                            if (e.BarsWritten != _bars) Note(e);
                        }
                        _wake.WaitOne(_sounding && !hold ? 10 : 50);
                    }
            }
            catch (Exception x) { Fail("the worker stopped: " + x); }
            finally
            {
                _sounding = false;
                e?.Dispose();
                _kit?.Release();
                _next?.Release();
                _kit = _next = null;
            }
        }

        private void Fail(string why)
        {
            if (Failed == null) Failed = why;
        }

        /// <summary>Once per bar: the cost so far, for the log.</summary>
        private void Note(ScoreEngine e)
        {
            _bars = e.BarsWritten;
            Voices = e.mixer.ActiveVoices;
            if (e.LastError.Length > 0 && LastError.Length == 0) LastError = e.LastError;
            if (_bars % 8 != 0) return;
            double f = Stopwatch.Frequency, s = Math.Max(0.5, e.Time - _time0);
            string line = string.Format(CultureInfo.InvariantCulture, "{0} bars, {1:0} s, mixer {2:0.0} ms and composer {3:0.00} ms per second of sound, {4} voices taken away, {5} notes too late, {6} gaps",
                _bars, s, (e.mixTicks - _mix0) / f * 1000.0 / s, (e.composeTicks - _compose0) / f * 1000.0 / s, e.mixer.Stolen, e.mixer.Late, _gaps);
            lock (_gate) _report = line;
        }

        /// <summary>Takes over what the main thread wants: news of the match, or another piece.</summary>
        private void Turn(ScoreEngine e)
        {
            int id;
            string kitName, soon;
            ScoreSetup setup;
            float fadeOut, fadeIn;
            lock (_gate)
            {
                id = _wantId;
                soon = _prepare;
                if (id == _nowId)
                {
                    if (_sounding)
                    {
                        e.SetState(_state);
                        for (int i = 0; i < _eventN; i++) e.Push(_events[i].kind, _events[i].size);
                    }
                    _eventN = 0;
                }
                kitName = _wantKit; setup = _wantSetup; fadeOut = _wantOut; fadeIn = _wantIn;
            }

            if (id == _nowId)
            {
                if (soon != null && (_kit == null || _kit.Name != soon)) Fetch(soon);
                return;
            }

            // a new piece needs its instruments first; the one before plays on until they are there
            bool same = kitName != null && _kit != null && _kit.Name == kitName;
            if (kitName != null && !same && !Fetch(kitName)) return;

            if (e.Playing)
            {
                if (_fadeFor != id) { _fadeFor = id; e.mixer.Fade(0f, Math.Max(0.03f, fadeOut)); }
                if (e.mixer.FadeNow > 0f) return;
            }

            var old = _kit;
            _sounding = false;
            e.End();
            if (kitName == null) _kit = null;
            else
            {
                if (!same) { _kit = _next; _next = null; _nextName = null; }
                ScoreState state;
                lock (_gate) { state = _state; _eventN = 0; }
                e.Begin(setup, _kit, _makeComposer(), state, fadeIn);
                _mix0 = e.mixTicks; _compose0 = e.composeTicks; _time0 = e.Time;
                _bars = -1;
                _sounding = true;
            }
            if (old != null && old != _kit) old.Release();
            lock (_gate) if (_prepare == kitName) _prepare = null;
            _nowId = id;
        }

        /// <summary>True when the kit lies ready in <see cref="_next"/>. One at a time is read, by a thread of its own.</summary>
        private bool Fetch(string name)
        {
            if (_next != null)
            {
                if (_nextName == name) return true;
                _next.Release();
                _next = null;
            }
            if (Failed != null) return false;
            if (_loader != null)
            {
                if (!_loadDone) { if (_loadName != name) _loadCancel = true; return false; }
                _loader = null;
                var got = _loadKit;
                _loadKit = null;
                if (_loadName == name)
                {
                    if (got == null) { Fail(_loadError ?? "no pack for the kit " + name); return false; }
                    _next = got;
                    _nextName = name;
                    KitLine = string.Format(CultureInfo.InvariantCulture, "kit {0}: {1} instruments, {2:0.0} MB, read in {3:0.00} s{4}", name, got.instruments.Length, got.Bytes / 1048576.0, _loadSeconds, got.Missing.Length > 0 ? ", MISSING " + got.Missing : "");
                    return true;
                }
                got?.Release();
            }
            _loadName = name;
            _loadError = null;
            _loadDone = _loadCancel = false;
            _loader = new Thread(ReadKit) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "LR2 score kit" };
            _loader.Start();
            return false;
        }

        private void ReadKit()
        {
            var watch = Stopwatch.StartNew();
            ScoreKit kit = null;
            try
            {
                kit = ScoreKitFile.Load(_root, _loadName, () => _quit || _loadCancel);
                if (kit != null && kit.instruments.Length == 0) { kit.Release(); kit = null; _loadError = "the kit " + _loadName + " has no instruments"; }
            }
            catch (Exception x) { _loadError = "the kit " + _loadName + " cannot be read: " + x.Message; }
            _loadSeconds = watch.Elapsed.TotalSeconds;
            if (_quit && kit != null) { kit.Release(); kit = null; }
            _loadKit = kit;
            _loadDone = true;
            try { _wake.Set(); } catch (ObjectDisposedException) { }
        }
    }
}

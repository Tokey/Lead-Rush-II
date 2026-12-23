using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.LowLevel;

namespace LR2.Core
{
    /// <summary>
    /// B290, part 0.1: which event stands behind a frame that takes too long. On 12-17 (B283) about one frame a second took 20 to
    /// 28 ms in place of 12, in the wait for the animation jobs; the suspects (weapon animators bound anew at a reload, a respawn
    /// that rebuilds its animation graph, a far soldier whose animator is switched on again) all happen at an event, not on a
    /// clock. With <c>-lr2HitchLog</c> (or <c>-lr2HitchLog 18</c> for the limit in ms) those places leave a mark, and every frame
    /// over the limit is logged with the marks of its own frame and of the frame before. Every 10 s a summary line counts the long
    /// frames per cause. Without the flag a mark costs one test of a bool.
    /// </summary>
    public static class LR2HitchLog
    {
        public static readonly bool On = LR2RunFlags.HasFlag("-lr2HitchLog");

        private static readonly StringBuilder s_now = new StringBuilder(256);
        private static string s_before = "";
        private static readonly Dictionary<string, int> s_marked = new Dictionary<string, int>(), s_inLong = new Dictionary<string, int>();
        private static readonly List<string> s_nowList = new List<string>(8);

        /// <summary>Something happened in this frame that may cost time. <paramref name="what"/> must be a constant text.</summary>
        public static void Mark(string what)
        {
            if (!On) return;
            if (!s_nowList.Contains(what)) s_nowList.Add(what);
            if (s_now.Length < 240) s_now.Append(what).Append("; ");
            s_marked.TryGetValue(what, out int n);
            s_marked[what] = n + 1;
        }

        private static long Ticks => System.Diagnostics.Stopwatch.GetTimestamp();
        private static double Ms(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        /// <summary>Raises an event and notes every listener that took more than 0.4 ms. Only call it when <see cref="On"/>.</summary>
        public static void Raise<T>(Action<T> listeners, T e)
        {
            if (listeners == null) return;
            foreach (var one in listeners.GetInvocationList())
            {
                long from = Ticks;
                ((Action<T>)one)(e);
                Took((one.Target != null ? one.Target.GetType().Name : one.Method.DeclaringType?.Name) + "." + one.Method.Name, from);
            }
        }

        /// <summary>A stretch of work that began at <see cref="Begin"/>; it is noted when it took more than 0.4 ms.</summary>
        public static void Took(string what, long begin)
        {
            if (!On) return;
            double ms = Ms(Ticks - begin);
            if (ms > 0.4 && s_now.Length < 400) s_now.Append(what).Append(' ').Append(ms.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append(" ms; ");
        }
        public static long Begin => On ? Ticks : 0L;

        // work done in many small pieces (one script on every soldier): the sum of a frame, listed from 1 ms
        private static readonly Dictionary<string, double> s_sums = new Dictionary<string, double>();
        private static readonly List<KeyValuePair<string, double>> s_sorted = new List<KeyValuePair<string, double>>();
        public static void Sum(string what, long begin)
        {
            if (!On) return;
            s_sums.TryGetValue(what, out double ms);
            s_sums[what] = ms + Ms(Ticks - begin);
        }
        private static string Sums()
        {
            if (s_sums.Count == 0) return "";
            s_sorted.Clear();
            foreach (var one in s_sums) if (one.Value >= 1.0) s_sorted.Add(one);
            s_sums.Clear();
            if (s_sorted.Count == 0) return "";
            s_sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
            var text = new StringBuilder(" | parts ms: ");
            foreach (var one in s_sorted) text.Append(one.Key).Append(' ').Append(Text(one.Value)).Append(", ");
            return text.ToString();
        }

        // where the time of a frame went: a clock before every step of every phase of the player loop. A step holds all scripts of one
        // kind (every LateUpdate, say); which script it was only a development build tells (-lr2GpuProbe with -lr2SpikeFrames).
        private const int MaxSteps = 256;
        private static readonly string[] s_step = new string[MaxSteps];
        private static readonly int[] s_stepPhase = new int[MaxSteps];
        private static readonly double[] s_stepMs = new double[MaxSteps];
        private static readonly string[] s_phase = new string[16];
        private static int s_steps, s_phases, s_inStep = -1;
        private static long s_stepFrom, s_stepFromBytes;
        // memory the main thread asked for in every step since the last summary: what fills up is what the collector has to clear
        private static readonly long[] s_stepBytes = new long[MaxSteps];

        private static void Step(int k)
        {
            long now = Ticks;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            if (s_inStep >= 0)
            {
                s_stepMs[s_inStep] += Ms(now - s_stepFrom);
                s_stepBytes[s_inStep] += bytes - s_stepFromBytes;
            }
            s_stepFromBytes = bytes;
            s_inStep = k;
            s_stepFrom = now;
        }

        private struct LR2HitchClock { }

        private static PlayerLoopSystem Clock(int phase, string name)
        {
            int k = s_steps++;
            s_step[k] = name;
            s_stepPhase[k] = phase;
            return new PlayerLoopSystem { type = typeof(LR2HitchClock), updateDelegate = () => Step(k) };
        }

        private static void Clocks()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length && s_phases < s_phase.Length; i++)
            {
                int p = s_phases++;
                s_phase[p] = loop.subSystemList[i].type.Name;
                var old = loop.subSystemList[i].subSystemList ?? Array.Empty<PlayerLoopSystem>();
                var list = new List<PlayerLoopSystem>(old.Length * 2 + 1);
                if (old.Length == 0) list.Add(Clock(p, s_phase[p]));
                foreach (var one in old)
                {
                    if (s_steps < MaxSteps) list.Add(Clock(p, one.type != null ? one.type.Name : "unnamed"));
                    list.Add(one);
                }
                loop.subSystemList[i].subSystemList = list.ToArray();
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        private static string PhaseTimes()
        {
            Step(s_inStep);
            var text = new StringBuilder(160);
            for (int p = 0; p < s_phases; p++)
            {
                double all = 0;
                for (int k = 0; k < s_steps; k++) if (s_stepPhase[k] == p) all += s_stepMs[k];
                if (all < 0.5) continue;
                text.Append(s_phase[p]).Append(' ').Append(Text(all));
                bool any = false;
                for (int k = 0; k < s_steps; k++)
                {
                    if (s_stepPhase[k] != p || s_stepMs[k] < 1.0) continue;
                    text.Append(any ? ", " : " (").Append(s_step[k]).Append(' ').Append(Text(s_stepMs[k]));
                    any = true;
                }
                text.Append(any ? "), " : ", ");
            }
            Array.Clear(s_stepMs, 0, s_steps);
            return text.ToString();
        }

        /// <summary>The steps that asked for the most memory since the last call, in KB per frame, from 0.1 KB.</summary>
        private static string Memory(int frames)
        {
            var text = new StringBuilder(160);
            for (int n = 0; n < 8; n++)
            {
                int most = -1;
                for (int k = 0; k < s_steps; k++) if (s_stepBytes[k] > 0 && (most < 0 || s_stepBytes[k] > s_stepBytes[most])) most = k;
                if (most < 0) break;
                double kb = s_stepBytes[most] / 1024.0 / Math.Max(1, frames);
                if (kb < 0.1) break;
                text.Append(s_step[most]).Append(' ').Append(Text(kb)).Append(", ");
                s_stepBytes[most] = 0;
            }
            Array.Clear(s_stepBytes, 0, s_steps);
            return text.Length > 0 ? text.ToString() : "nothing";
        }

        private static string Text(double ms) => ms.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        // Was the main thread at work in that time, or did it wait (for jobs, the graphics card, a processor another program had)?
        // And how much of the processor did other programs use: a run beside a compiler says nothing about the game.
        private static class Load
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
            [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
            [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
            [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
            [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr process, out long made, out long ended, out long kernel, out long user);
            private static ulong s_cycles;
            private static double s_perMs;
            private static long s_idle, s_all, s_own;
            private static float s_next;

            public static void Start()
            {
                // the unit of the counter: a stretch of pure work, long enough to be exact to about a percent
                QueryThreadCycleTime(GetCurrentThread(), out ulong a);
                long from = Ticks;
                while (Ms(Ticks - from) < 30.0) { }
                QueryThreadCycleTime(GetCurrentThread(), out s_cycles);
                s_perMs = (s_cycles - a) / Ms(Ticks - from);
            }
            /// <summary>Time in ms the main thread has run since the last call.</summary>
            public static double Worked()
            {
                QueryThreadCycleTime(GetCurrentThread(), out ulong now);
                double ms = s_perMs > 0.0 ? (now - s_cycles) / s_perMs : 0.0;
                s_cycles = now;
                return ms;
            }
            /// <summary>Share of the whole processor other programs used in the last half second, 0 to 1.</summary>
            public static double Others { get; private set; }
            public static void Look()
            {
                if (Time.unscaledTime < s_next) return;
                s_next = Time.unscaledTime + 0.5f;
                if (!GetSystemTimes(out long idle, out long kernel, out long user) || !GetProcessTimes(GetCurrentProcess(), out _, out _, out long k, out long u)) return;
                long all = kernel + user, own = k + u;     // the kernel time holds the idle time
                if (s_all != 0 && all > s_all) Others = Math.Max(0.0, (all - s_all - (idle - s_idle) - (own - s_own)) / (double)(all - s_all));
                s_idle = idle; s_all = all; s_own = own;
            }
#else
            public static void Start() { }
            public static double Worked() => 0.0;
            public static double Others => 0.0;
            public static void Look() { }
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!On) return;
            Clocks();
            var go = new GameObject("[LR2 Hitch Log]") { hideFlags = HideFlags.DontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Watch>();
        }

        [DefaultExecutionOrder(-32000)]
        private sealed class Watch : MonoBehaviour
        {
            private float _limit, _nextLine, _worst;
            private int _frames, _long, _longMarked, _collections;
            private double _sum, _others, _compiled, _compiledInAll, _compiledInLong;
            private int _compiledMethods, _framesInLine;
            private double _paused, _pausedInAll, _pausedWorst, _pausedInLong;
            private int _full, _fullInAll, _collectionsInAll;
            private long _asked;

            private void Awake()
            {
                _limit = Mathf.Clamp(LR2RunFlags.Number("-lr2HitchLog", 18f), 4f, 500f) * 0.001f;
                _collections = GC.CollectionCount(0);
                _full = GC.CollectionCount(2);
                _paused = GC.GetTotalPauseDuration().TotalMilliseconds;
                _asked = GC.GetTotalAllocatedBytes(false);
                _nextLine = Time.unscaledTime + 10f;
                Load.Start();
#if !UNITY_EDITOR
                LR2JitNames.Begin();
#endif
                Debug.Log(FormattableString.Invariant($"[LR2] HITCH log on: frames over {_limit * 1000f:0.#} ms are listed with what happened in them"));
            }

            // first in the frame: the time that has passed belongs to the frame before, and so do the marks collected until now
            private void Update()
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                float took = Time.unscaledDeltaTime;
                string phases = PhaseTimes();
                string sums = Sums();
                double worked = Load.Worked();
                Load.Look();
                int collections = GC.CollectionCount(0), full = GC.CollectionCount(2);
                double paused = GC.GetTotalPauseDuration().TotalMilliseconds, pausing = paused - _paused;
                // methods compiled at their first call, by this thread, in this frame
                double compiled = System.Runtime.JitInfo.GetCompilationTime(true).TotalMilliseconds, compiling = compiled - _compiled;
                int methods = (int)System.Runtime.JitInfo.GetCompiledMethodCount(true), fresh = methods - _compiledMethods;
                _compiled = compiled;
                _compiledMethods = methods;
#if !UNITY_EDITOR
                string names = LR2JitNames.Take(took > _limit && fresh > 20);
#else
                const string names = "";
#endif
                if (Time.frameCount > 30)
                {
                    _frames++;
                    _sum += took;
                    _others += Load.Others;
                    _framesInLine++;
                    _compiledInAll += compiling;
                    _pausedInAll += pausing;
                    _pausedWorst = Math.Max(_pausedWorst, pausing);
                    _collectionsInAll += collections - _collections;
                    _fullInAll += full - _full;
                    if (took > _limit)
                    {
                        _long++;
                        _compiledInLong += compiling;
                        _pausedInLong += pausing;
                        _worst = Mathf.Max(_worst, took);
                        bool gc = collections != _collections;
                        if (s_nowList.Count > 0 || gc) _longMarked++;
                        for (int i = 0; i < s_nowList.Count; i++)
                        {
                            s_inLong.TryGetValue(s_nowList[i], out int n);
                            s_inLong[s_nowList[i]] = n + 1;
                        }
                        Debug.Log(FormattableString.Invariant($"[LR2] HITCH frame {Time.frameCount - 1}: {took * 1000f:0.0} ms at {Time.unscaledTime:0.00} s; in it: {(s_now.Length > 0 ? s_now.ToString() : "nothing marked")}{(gc ? FormattableString.Invariant($" garbage collection {(full != _full ? "(full) " : "")}{pausing:0.0} ms;") : "")}{(compiling > 0.4 ? FormattableString.Invariant($" {fresh} methods compiled {compiling:0.0} ms;") : "")} the frame before: {(s_before.Length > 0 ? s_before : "nothing marked")} | at work {worked:0.0} ms, other programs {Load.Others * 100.0:0} % | {phases}{sums}") + names);
                    }
                }
                _collections = collections;
                _full = full;
                _paused = paused;
                s_before = s_now.Length > 0 ? s_now.ToString() : "";
                s_now.Clear();
                s_nowList.Clear();
                if (Time.unscaledTime >= _nextLine) Line();
                // the texts of this log are not the game's; loading and the first frames do not count
                long own = GC.GetAllocatedBytesForCurrentThread() - before;
                s_stepFromBytes += own;
                _asked += own;
                if (Time.frameCount <= 30) { Array.Clear(s_stepBytes, 0, s_steps); _asked = GC.GetTotalAllocatedBytes(false); }
            }

            private void Line()
            {
                _nextLine = Time.unscaledTime + 10f;
                if (_frames == 0) return;
                var text = new StringBuilder(256);
                foreach (var pair in s_marked)
                {
                    s_inLong.TryGetValue(pair.Key, out int n);
                    text.Append(pair.Key).Append(' ').Append(n).Append(" of ").Append(pair.Value).Append("; ");
                }
                Debug.Log(FormattableString.Invariant($"[LR2] HITCH summary: {_frames} frames, average {_sum / _frames * 1000.0:0.00} ms, {_long} over {_limit * 1000f:0.#} ms (worst {_worst * 1000f:0.0} ms), other programs used {_others / _frames * 100.0:0} % of the processor, compiling methods took {_compiledInAll:0} ms ({_compiledInLong:0} ms of it in long frames), {_longMarked} of them with a marked event. Long frames per event, of all its frames: {(text.Length > 0 ? text.ToString() : "no event yet")}"));
                long asked = GC.GetTotalAllocatedBytes(false);
                Debug.Log(FormattableString.Invariant($"[LR2] HITCH memory: {_collectionsInAll} garbage collections ({_fullInAll} full) stopped the game for {_pausedInAll:0.0} ms in all, {_pausedWorst:0.0} ms at most in one frame, {_pausedInLong:0.0} ms of it in long frames. All threads asked for {(asked - _asked) / 1024.0 / Math.Max(1, _framesInLine):0.0} KB per frame in the last stretch; the main thread by step, KB per frame: {Memory(_framesInLine)}"));
                _asked = asked;
                _framesInLine = 0;
            }

            private void OnApplicationQuit() => Line();
        }
    }
}

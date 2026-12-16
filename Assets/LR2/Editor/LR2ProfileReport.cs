using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B236: says where the processor time of a frame goes. Reads a profiler log of a development build and writes the mean
    /// time per frame of every marker on the main thread and on the render thread.
    ///
    /// Record: "&lt;development build&gt;.exe" -lr2AimBench ... -profiler-enable -profiler-log-file &lt;file&gt;.raw
    /// Report: Unity -batchmode -executeMethod LR2.EditorTools.LR2ProfileReport.RunBatch -lr2ProfileLog &lt;file&gt;.raw -lr2ProfileOut &lt;file&gt;.txt
    /// </summary>
    public static class LR2ProfileReport
    {
        public static void RunBatch()
        {
            int code = 0;
            try { Run(Arg("-lr2ProfileLog"), Arg("-lr2ProfileOut")); }
            catch (Exception ex) { Debug.LogError($"[LR2] profile report failed: {ex}"); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static string Arg(string key)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, key);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        private struct Sum { public double total, self; public long calls; }

        private static void Run(string log, string outFile)
        {
            if (string.IsNullOrEmpty(log) || !File.Exists(log)) throw new FileNotFoundException("no profiler log", log);
            // the editor keeps 300 frames by default; the setting has no public name
            var settings = typeof(ProfilerDriver).Assembly.GetType("UnityEditorInternal.ProfilerUserSettings")
                ?? typeof(ProfilerDriver).Assembly.GetType("UnityEditor.Profiling.ProfilerUserSettings");
            settings?.GetProperty("frameCount", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.SetValue(null, 300);
            if (!ProfilerDriver.LoadProfile(log, false)) throw new IOException("the profiler log cannot be read");
            int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
            // the first frames are the scene load, the last ones the shutdown
            first = Mathf.Min(last, first + 5);
            last = Mathf.Max(first, last - 10);

            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;
            foreach (string thread in new[] { "Main Thread", "Render Thread" })
            {
                var sums = new Dictionary<string, Sum>();
                var paths = new Dictionary<string, double>();
                int frames = 0;
                double frameMs = 0;
                for (int f = first; f <= last; f++)
                {
                    int ti = ThreadIndex(f, thread);
                    if (ti < 0) continue;
                    using var v = ProfilerDriver.GetRawFrameDataView(f, ti);
                    if (v == null || !v.valid || v.sampleCount == 0) continue;
                    frames++;
                    frameMs += v.frameTimeMs;
                    int i = 1;                                       // sample 0 is the thread itself
                    int top = v.GetSampleChildrenCount(0);
                    for (int c = 0; c < top; c++) i = Walk(v, i, "", 0, sums, paths, new HashSet<string>());
                }
                if (frames == 0) { sb.AppendLine($"{thread}: no frames"); continue; }
                sb.AppendLine($"=== {thread}: {frames} frames, {(frameMs / frames).ToString("0.00", ci)} ms per frame");
                sb.AppendLine("--- tree (ms per frame, from 0.10)");
                foreach (var p in paths.Where(p => p.Value / frames >= 0.10).OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    int depth = p.Key.Count(ch => ch == '\u0001') - 1;
                    sb.AppendLine($"{(p.Value / frames).ToString("0.00", ci),7}  {new string(' ', depth * 2)}{p.Key.Substring(p.Key.LastIndexOf('\u0001') + 1)}");
                }
                sb.AppendLine("--- own time (ms per frame, the 45 largest)");
                foreach (var s in sums.OrderByDescending(s => s.Value.self).Take(45))
                    sb.AppendLine($"{(s.Value.self / frames).ToString("0.000", ci),8}  total {(s.Value.total / frames).ToString("0.000", ci),8}  calls {((double)s.Value.calls / frames).ToString("0.0", ci),7}  {s.Key}");
            }
            // what the job threads do, all of them together
            var jobs = new Dictionary<string, Sum>();
            int jobFrames = 0;
            for (int f = first; f <= last; f++, jobFrames++)
                for (int t = 0; t < 96; t++)
                {
                    using var v = ProfilerDriver.GetRawFrameDataView(f, t);
                    if (v == null || !v.valid) break;
                    if (!v.threadGroupName.StartsWith("Job") && !v.threadName.StartsWith("Job")) continue;
                    if (v.sampleCount == 0) continue;
                    int i = 1, top = v.GetSampleChildrenCount(0);
                    for (int c = 0; c < top; c++) i = Walk(v, i, "", 99, jobs, null, new HashSet<string>());
                }
            sb.AppendLine("=== Job threads together: own time (ms per frame, the 30 largest)");
            foreach (var s in jobs.OrderByDescending(s => s.Value.self).Take(30))
                sb.AppendLine($"{(s.Value.self / jobFrames).ToString("0.000", ci),8}  calls {((double)s.Value.calls / jobFrames).ToString("0.0", ci),7}  {s.Key}");

            string path = string.IsNullOrEmpty(outFile) ? log + ".txt" : outFile;
            File.WriteAllText(path, sb.ToString());
            Debug.Log($"[LR2] profile report: {path}");
        }

        private static int ThreadIndex(int frame, string name)
        {
            for (int t = 0; t < 64; t++)
            {
                using var v = ProfilerDriver.GetRawFrameDataView(frame, t);
                if (v == null || !v.valid) return -1;
                if (v.threadName == name) return t;
            }
            return -1;
        }

        /// <summary>Adds a sample and everything below it; returns the index after its last child.</summary>
        private static int Walk(RawFrameDataView v, int i, string path, int depth, Dictionary<string, Sum> sums, Dictionary<string, double> paths, HashSet<string> open)
        {
            string name = v.GetSampleName(i);
            double ms = v.GetSampleTimeMs(i), below = 0;
            int children = v.GetSampleChildrenCount(i);
            string here = path + '\u0001' + name;
            if (depth < 9) { paths.TryGetValue(here, out double had); paths[here] = had + ms; }
            bool outer = open.Add(name);
            int next = i + 1;
            for (int c = 0; c < children; c++)
            {
                below += v.GetSampleTimeMs(next);
                next = Walk(v, next, here, depth + 1, sums, paths, open);
            }
            sums.TryGetValue(name, out Sum s);
            s.self += ms - below;
            if (outer) { s.total += ms; open.Remove(name); }
            s.calls++;
            sums[name] = s;
            return next;
        }
    }
}

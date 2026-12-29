using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// Measurements for the picture, used with a scripted run (<c>-lr2AimBench</c>). They answer questions a screenshot cannot:
    /// <list type="bullet">
    /// <item><c>-lr2GpuProbe</c> (B258, development builds): mean graphics card time of every HDRP pass, in gpu_passes.txt.
    /// <c>-lr2GpuProbeAt 14</c> second of the map, <c>-lr2GpuProbeFrames 240</c>. The processor time follows in cpu_markers.txt: main
    /// thread, render thread, and every marker of the main thread.</item>
    /// <item><c>-lr2SpikeFrames 120</c>, <c>-lr2SpikeMs 20</c> (B283): with <c>-lr2GpuProbe</c>, the ten largest markers of every frame whose
    /// main thread took longer, in spikes.txt; gpu_passes.txt also counts the objects in the ray tracing scene.</item>
    /// <item><c>-lr2ProbeShot 20,40</c> (B283): pictures shot_0.png, shot_1.png at those seconds after the match started.</item>
    /// <item><c>-lr2MemProbe</c> (B258): what fills the graphics memory (textures, render targets, meshes), in gpu_memory.txt.</item>
    /// <item><c>-lr2FlickerProbe x,y,z,yaw[;x,y,z,yaw...]</c> (B257): a camera stands at each place for 6 s, then walks 5 m ahead and back.
    /// The brightness of 27 x 11 fields of every frame goes to flicker.csv, so a lamp that jumps shows up as a number. The soldiers
    /// are hidden and the weather is clear. <c>-lr2FlickerShots</c> adds pictures.</item>
    /// <item><c>-lr2FeedProbe</c> (B256): five bursts of made-up kills; the place of every kill feed line as it was drawn goes to feed.csv.</item>
    /// </list>
    /// All files go to <c>-lr2OutDir</c>; <c>Tools/render_probe_report.py</c> reads them.
    /// </summary>
    public sealed class LR2RenderProbes : MonoBehaviour
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private string _out;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (LR2RunFlags.HasFlag("-lr2AimBench") || LR2MemoryCensus.Wanted) LR2RtTest.Begin();       // -lr2RtTest a,b in a bench: what ray tracing costs without these
            LR2RtLeakTest.Begin();
            if (!LR2Edition.Research) return;       // these take the game over: not in a public build
            if (!(LR2RunFlags.HasFlag("-lr2GpuProbe") || LR2RunFlags.HasFlag("-lr2MemProbe") || Arg("-lr2FlickerProbe") != null || LR2RunFlags.HasFlag("-lr2FeedProbe")
                  || Arg("-lr2ProbeShot") != null)) return;
            if (FindAnyObjectByType<LR2RenderProbes>() != null) return;
            var go = new GameObject("[LR2 RenderProbes]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2RenderProbes>();
        }

        private static string Arg(string key)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, key);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        private static float Number(string key, float fallback) =>
            float.TryParse(Arg(key), NumberStyles.Float, Inv, out float v) ? v : fallback;

        private IEnumerator Start()
        {
            _out = Arg("-lr2OutDir") ?? "Logs/LR2_Media";
            Directory.CreateDirectory(_out);
            float give = Time.realtimeSinceStartup + 90f;
            while (Time.realtimeSinceStartup < give)
            {
                var mm = MatchManager.Instance;
                if (mm != null && mm.State == MatchState.Playing && !SceneManager.GetActiveScene().name.Contains("Menu")) break;
                yield return null;
            }
            if (Arg("-lr2ProbeShot") != null) StartCoroutine(Shots(Arg("-lr2ProbeShot")));
            if (LR2RunFlags.HasFlag("-lr2GpuProbe")) { yield return GpuPasses(); yield return CpuMarkers(); }
            if (LR2RunFlags.HasFlag("-lr2MemProbe")) yield return Memory();
            if (LR2RunFlags.HasFlag("-lr2FeedProbe")) yield return Feed();
            if (Arg("-lr2FlickerProbe") != null) yield return Flicker(Arg("-lr2FlickerProbe"));
            if (LR2RunFlags.HasFlag("-lr2ProbeQuit")) Application.Quit(0);
        }

        // B283: pictures at given seconds after the match started (to see the HUD of a bench run)
        private IEnumerator Shots(string list)
        {
            float t0 = Time.realtimeSinceStartup;
            var parts = list.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, Inv, out float at)) continue;
                while (Time.realtimeSinceStartup - t0 < at) yield return null;
                string file = Path.Combine(_out, "shot_" + i + ".png");
                ScreenCapture.CaptureScreenshot(file);
                Debug.Log("[LR2] PROBE SHOT " + file);
            }
        }

        // B283: objects in HDRP's ray tracing scene (its structure is internal, read by reflection; -1 when that fails)
        private static System.Reflection.FieldInfo s_rtasManager, s_rtasField;
        /// <summary>What each camera on the screen is told to ray trace, and the time of the graphics card (B413).</summary>
        internal static string RayState()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in Camera.allCameras)
            {
                var hd = HDCamera.GetOrCreate(c);
                var gi = hd.volumeStack?.GetComponent<GlobalIllumination>();
                var refl = hd.volumeStack?.GetComponent<ScreenSpaceReflection>();
                sb.Append($"{c.name}: rt {hd.frameSettings.IsEnabled(FrameSettingsField.RayTracing)}, gi {gi?.enable.value} {gi?.tracing.value}, reflections {refl?.enabled.value} {refl?.tracing.value}, size {hd.actualWidth}x{hd.actualHeight}; ");
            }
            foreach (var l in FindObjectsByType<HDAdditionalLightData>()) if (l.useRayTracedShadows && l.isActiveAndEnabled) { sb.Append("sun traced; "); break; }
            FrameTimingManager.CaptureFrameTimings();
            var t = new FrameTiming[1];
            if (FrameTimingManager.GetLatestTimings(1, t) > 0) sb.Append(FormattableString.Invariant($"card {t[0].gpuFrameTime:0.0} ms"));
            return sb.ToString();
        }
        internal static long RtasInstances()
        {
            try
            {
                var hd = RenderPipelineManager.currentPipeline as HDRenderPipeline;
                if (hd == null) return -1;
                if (s_rtasManager == null) s_rtasManager = typeof(HDRenderPipeline).GetField("m_RTASManager", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var mgr = s_rtasManager?.GetValue(hd);
                if (mgr == null) return -1;
                if (s_rtasField == null) s_rtasField = mgr.GetType().GetField("rtas");
                var rtas = s_rtasField?.GetValue(mgr) as RayTracingAccelerationStructure;
                return rtas != null ? (long)rtas.GetInstanceCount() : -1;
            }
            catch (Exception) { return -1; }
        }

        // ------------------------------------------------------------------ graphics card time of each pass
        private IEnumerator GpuPasses()
        {
            yield return new WaitForSecondsRealtime(Number("-lr2GpuProbeAt", 14f));
            var ids = typeof(HDRenderPipeline).Assembly.GetType("UnityEngine.Rendering.HighDefinition.HDProfileId");
            if (ids == null) { Debug.LogWarning("[LR2] GPU PROBE: HDProfileId not found"); yield break; }
            var names = new List<string>(Enum.GetNames(ids));
            var rec = new List<Recorder>();
            var sum = new double[names.Count];
            var cpu = new double[names.Count];
            foreach (var n in names)
            {
                var r = Recorder.Get(n);
                r.enabled = true;
                rec.Add(r);
            }
            for (int i = 0; i < 8; i++) yield return null; // results arrive a few frames late
            int frames = (int)Number("-lr2GpuProbeFrames", 240f);
            var t = new FrameTiming[1];
            double frameMs = 0, gpuMs = 0; int gpuCount = 0;
            double mainMs = 0, renderMs = 0, waitMs = 0;
            long rtMin = long.MaxValue, rtMax = -1, rtSum = 0; int rtCount = 0;
            for (int f = 0; f < frames; f++)
            {
                yield return null;
                frameMs += Time.unscaledDeltaTime * 1000.0;
                long rtNow = RtasInstances();
                if (rtNow >= 0) { rtMin = Math.Min(rtMin, rtNow); rtMax = Math.Max(rtMax, rtNow); rtSum += rtNow; rtCount++; }
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, t) > 0 && t[0].gpuFrameTime > 0.01) { gpuMs += t[0].gpuFrameTime; mainMs += t[0].cpuMainThreadFrameTime; renderMs += t[0].cpuRenderThreadFrameTime; waitMs += t[0].cpuMainThreadPresentWaitTime; gpuCount++; }
                for (int i = 0; i < rec.Count; i++)
                {
                    if (rec[i].gpuSampleBlockCount > 0) sum[i] += rec[i].gpuElapsedNanoseconds / 1e6;
                    cpu[i] += rec[i].elapsedNanoseconds / 1e6;
                }
            }
            var order = new List<int>();
            for (int i = 0; i < names.Count; i++) { rec[i].enabled = false; if (sum[i] > 0) order.Add(i); }
            order.Sort((a, b) => sum[b].CompareTo(sum[a]));
            var sb = new StringBuilder();
            sb.AppendLine(FormattableString.Invariant($"{SceneManager.GetActiveScene().name} {Screen.width}x{Screen.height} {UpscalerBackend.ActiveUpscalerLabel()} | {LR2RayTracingController.LastState}"));
            sb.AppendLine(rtCount > 0 ? FormattableString.Invariant($"ray tracing scene: {rtSum / (double)rtCount:0} objects on average (fewest {rtMin}, most {rtMax})") : "ray tracing scene: not readable");
            sb.AppendLine(FormattableString.Invariant($"frames {frames} frame {frameMs / frames:0.00} ms, graphics card {(gpuCount > 0 ? gpuMs / gpuCount : 0):0.00} ms, main thread {mainMs / Math.Max(1, gpuCount):0.00}, render thread {renderMs / Math.Max(1, gpuCount):0.00}, waiting {waitMs / Math.Max(1, gpuCount):0.00} (parents include their children)"));
            foreach (int i in order) sb.AppendLine(FormattableString.Invariant($"{sum[i] / frames,8:0.000} ms  cpu {cpu[i] / frames,7:0.000}  {names[i]}"));
            File.WriteAllText(Path.Combine(_out, "gpu_passes.txt"), sb.ToString());
            Debug.Log("[LR2] GPU PROBE written");
        }

        private IEnumerator CpuMarkers()
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var names = new List<string>();
            var rec = new List<ProfilerRecorder>();
            foreach (var h in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(h);
                if (d.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds || (d.Flags & MarkerFlags.Counter) != 0 || rec.Count >= 2500) continue;
                // 12-17: StartImmediately was missing, so no recorder ever ran and the list came out empty (runs of 12-16)
                var r = new ProfilerRecorder(h, 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.CollectOnlyOnCurrentThread
                    | ProfilerRecorderOptions.StartImmediately);
                names.Add(d.Name);
                rec.Add(r);
            }
            for (int i = 0; i < 8; i++) yield return null;
            // B283: -lr2SpikeFrames N watches N frames (default 120) and writes the ten largest markers of every frame whose main thread
            // took longer than -lr2SpikeMs (default 20) to spikes.txt, so that the cause of the slow frames can be read off
            int frames = Mathf.Max(30, (int)Number("-lr2SpikeFrames", 120f));
            float spikeMs = Number("-lr2SpikeMs", 20f);
            var spikes = new StringBuilder();
            int spikeCount = 0;
            var now = new double[rec.Count];
            var top = new List<int>();
            float started = Time.realtimeSinceStartup;
            int loop = names.IndexOf("PlayerLoop");
            var sum = new double[rec.Count];
            var hits = new long[rec.Count];
            double main = 0, render = 0, present = 0, gpu = 0, frame = 0; int timed = 0;
            var t = new FrameTiming[1];
            for (int f = 0; f < frames; f++)
            {
                yield return null;
                FrameTimingManager.CaptureFrameTimings();
                bool got = FrameTimingManager.GetLatestTimings(1, t) > 0;
                if (got)
                {
                    main += t[0].cpuMainThreadFrameTime; render += t[0].cpuRenderThreadFrameTime; present += t[0].cpuMainThreadPresentWaitTime;
                    gpu += t[0].gpuFrameTime; frame += t[0].cpuFrameTime; timed++;
                }
                for (int i = 0; i < rec.Count; i++)
                {
                    now[i] = 0;
                    if (!rec[i].Valid || rec[i].Count == 0) continue;
                    var s = rec[i].GetSample(rec[i].Count - 1);
                    // some markers of this Unity version give broken values, far longer than the frame they were in
                    if (s.Value < 0 || s.Value / 1e6 > Time.unscaledDeltaTime * 2000.0 + 50.0) continue;
                    now[i] = s.Value / 1e6;
                    sum[i] += now[i]; hits[i] += s.Count;
                }
                // the frame timings come a few frames late; the PlayerLoop marker belongs to the same frame as the other markers
                double mainNow = loop >= 0 && now[loop] > 0 ? now[loop] : (got ? t[0].cpuMainThreadFrameTime : 0);
                if (mainNow > spikeMs && spikeCount < 400)
                {
                    spikeCount++;
                    top.Clear();
                    for (int i = 0; i < rec.Count; i++) if (now[i] > 0.3) top.Add(i);
                    top.Sort((a, b) => now[b].CompareTo(now[a]));
                    spikes.Append(FormattableString.Invariant($"{Time.realtimeSinceStartup - started,7:0.00} s  frame {f,5}  main {mainNow,6:0.0} ms  gpu {t[0].gpuFrameTime,5:0.0} ms |"));
                    for (int k = 0; k < top.Count && k < 10; k++) spikes.Append(FormattableString.Invariant($" {names[top[k]]} {now[top[k]]:0.0};"));
                    spikes.AppendLine();
                }
            }
            var order = new List<int>();
            for (int i = 0; i < rec.Count; i++) { rec[i].Dispose(); if (sum[i] > 0) order.Add(i); }
            order.Sort((a, b) => sum[b].CompareTo(sum[a]));
            var sb = new StringBuilder();
            int n = Mathf.Max(1, timed);
            sb.AppendLine(FormattableString.Invariant($"frame {frame / n:0.00} ms, main thread {main / n:0.00}, render thread {render / n:0.00}, main thread waiting for present {present / n:0.00}, graphics card {gpu / n:0.00} ({timed} frames, {rec.Count} markers)"));
            sb.AppendLine("main thread markers (parents include their children):");
            foreach (int i in order) if (sum[i] / frames > 0.01) sb.AppendLine(FormattableString.Invariant($"{sum[i] / frames,8:0.000} ms  x{hits[i] / (double)frames,6:0.0}  {names[i]}"));
            File.WriteAllText(Path.Combine(_out, "cpu_markers.txt"), sb.ToString());
            File.WriteAllText(Path.Combine(_out, "spikes.txt"), FormattableString.Invariant($"{spikeCount} frames of {frames} over {spikeMs:0} ms on the main thread (ten largest markers of each, ms; parents include their children){System.Environment.NewLine}") + spikes);
            Debug.Log("[LR2] CPU MARKERS written");
        }

        // ------------------------------------------------------------------ graphics memory
        private IEnumerator Memory()
        {
            yield return new WaitForSecondsRealtime(Number("-lr2MemProbeAt", 4f));
            var rows = new List<(string kind, string name, string what, long bytes)>();
            foreach (var tex in Resources.FindObjectsOfTypeAll<Texture>())
            {
                long b = Profiler.GetRuntimeMemorySizeLong(tex);
                string what = FormattableString.Invariant($"{tex.width}x{tex.height} {tex.graphicsFormat} mips {tex.mipmapCount}");
                if (tex is RenderTexture r) what += FormattableString.Invariant($" depth {r.depthStencilFormat} slices {r.volumeDepth} dyn {r.useDynamicScale}");
                rows.Add((tex.GetType().Name, tex.name, what, b));
            }
            foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>())
                rows.Add(("Mesh", m.name, FormattableString.Invariant($"{m.vertexCount} vertices"), Profiler.GetRuntimeMemorySizeLong(m)));
            rows.Sort((a, b) => b.bytes.CompareTo(a.bytes));
            var sums = new Dictionary<string, (long bytes, int n)>();
            foreach (var r in rows) { sums.TryGetValue(r.kind, out var s); sums[r.kind] = (s.bytes + r.bytes, s.n + 1); }
            var sb = new StringBuilder();
            sb.AppendLine(FormattableString.Invariant($"{SceneManager.GetActiveScene().name} {Screen.width}x{Screen.height} graphics driver {Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576.0:0} MB, card {SystemInfo.graphicsMemorySize} MB"));
            foreach (var s in sums) sb.AppendLine(FormattableString.Invariant($"{s.Value.bytes / 1048576.0,8:0.0} MB  {s.Value.n,5} x {s.Key}"));
            sb.AppendLine();
            for (int i = 0; i < Mathf.Min(rows.Count, 260); i++)
                sb.AppendLine(FormattableString.Invariant($"{rows[i].bytes / 1048576.0,8:0.0} MB  {rows[i].kind}  {rows[i].name}  {rows[i].what}"));
            File.WriteAllText(Path.Combine(_out, "gpu_memory.txt"), sb.ToString());
            Debug.Log("[LR2] MEMORY PROBE written");
        }

        // ------------------------------------------------------------------ kill feed
        private IEnumerator Feed()
        {
            yield return new WaitForSecondsRealtime(6f);
            var hud = FindAnyObjectByType<HUDController>();
            if (hud == null || hud.killFeedRoot == null) { Debug.LogWarning("[LR2] FEED PROBE: no HUD"); yield break; }
            var sb = new StringBuilder("frame;t;dt;burst;line;x;y;scale;alpha\n");
            var eof = new WaitForEndOfFrame();
            string[] guns = { "AK-12", "MK18", "FRAG", "SVD", "AK-74N" };
            var ids = new Dictionary<int, int>();
            int frame = 0, made = 0;
            float t0 = Time.unscaledTime;
            for (int burst = 0; burst < 5; burst++)
            {
                int kills = burst + 2, sent = 0;
                float start = Time.unscaledTime, next = start;
                while (Time.unscaledTime - start < 2.2f)
                {
                    if (sent < kills && Time.unscaledTime >= next && Combatant.All.Count > 1)
                    {
                        var all = Combatant.All;
                        GameEvents.RaiseKilled(new KillEvent
                        {
                            killer = all[made % all.Count], victim = all[(made + 1) % all.Count], weaponName = guns[made % guns.Length],
                            headshot = made % 3 == 0, type = DamageType.Bullet
                        });
                        made++; sent++;
                        next += 0.18f;
                    }
                    yield return eof; // after the layout groups have run: this is what was drawn
                    frame++;
                    for (int i = 0; i < hud.killFeedRoot.childCount; i++)
                    {
                        if (!(hud.killFeedRoot.GetChild(i) is RectTransform rt) || !rt.gameObject.activeSelf) continue;
                        int key = rt.GetHashCode();
                        if (!ids.TryGetValue(key, out int id)) ids[key] = id = ids.Count;
                        var corners = new Vector3[4];
                        rt.GetLocalCorners(corners);
                        Vector3 right = hud.killFeedRoot.InverseTransformPoint(rt.TransformPoint((corners[2] + corners[3]) * 0.5f));
                        var cg = rt.GetComponent<CanvasGroup>();
                        sb.AppendLine(FormattableString.Invariant($"{frame};{Time.unscaledTime - t0:0.0000};{Time.unscaledDeltaTime:0.0000};{burst};{id};{right.x:0.00};{right.y:0.00};{rt.localScale.x:0.000};{(cg != null ? cg.alpha : 1f):0.00}"));
                    }
                    if (burst == 3 && (frame & 1) == 0 && LR2RunFlags.HasFlag("-lr2FeedShots")) yield return Shot($"feed_{frame:0000}");
                }
            }
            File.WriteAllText(Path.Combine(_out, "feed.csv"), sb.ToString());
            Debug.Log("[LR2] FEED PROBE written");
        }

        private IEnumerator Shot(string name)
        {
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_out, name + ".jpg"), tex.EncodeToJPG(88));
            Destroy(tex);
            yield break;
        }

        // ------------------------------------------------------------------ lamps
        private readonly StringBuilder _lum = new StringBuilder();
        private int _pending;

        private IEnumerator Flicker(string spec)
        {
            var weather = WeatherSystem.Instance;
            if (weather != null) { weather.ForceWeatherNow(WeatherKind.DuskClear); weather.EndThunderRain(); }
            yield return new WaitForSecondsRealtime(9f);
            // nobody shoots, so no muzzle flash lights the hall
            foreach (var b in FindObjectsByType<LR2.AI.BotController>()) b.enabled = false;
            foreach (var c in new List<Combatant>(Combatant.All))
                if (c != null) foreach (var r in c.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            // the same step of game time in every frame: the walk is even, whatever the frame rate
            int oldCapture = Time.captureFramerate;
            Time.captureFramerate = 60;

            var camGo = new GameObject("FlickerCam");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<HDAdditionalCameraData>();
            var rt = new RenderTexture(1728, 704, 24, RenderTextureFormat.ARGB32) { useMipMap = true, autoGenerateMips = false };
            rt.Create();
            cam.targetTexture = rt;
            cam.fieldOfView = 58.7f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 2000f;
            var others = new List<Camera>();
            foreach (var c in Camera.allCameras) if (c != cam && c.targetTexture == null) { others.Add(c); c.enabled = false; }

            bool shots = LR2RunFlags.HasFlag("-lr2FlickerShots");
            int place = 0;
            foreach (var part in spec.Split(';'))
            {
                var v = Array.ConvertAll(part.Split(','), s => float.Parse(s, NumberStyles.Float, Inv));
                Vector3 p0 = new Vector3(v[0], v[1], v[2]);
                Quaternion q = Quaternion.Euler(0f, v[3], 0f);
                for (int mode = 0; mode < 2; mode++)
                {
                    float len = mode == 0 ? 6f : 5f, warm = Time.time + 1.5f;
                    camGo.transform.SetPositionAndRotation(p0, q);
                    while (Time.time < warm) yield return null;   // exposure and denoisers settle
                    float start = Time.time, nextShot = start;
                    int n = 0;
                    while (Time.time - start < len)
                    {
                        float t = Time.time - start;
                        // 5 m ahead and back at walking speed, in a smooth motion
                        float s = mode == 0 ? 0f : 2.5f * (1f - Mathf.Cos(t / len * Mathf.PI * 2f));
                        camGo.transform.SetPositionAndRotation(p0 + q * Vector3.forward * s, q);
                        yield return new WaitForEndOfFrame();
                        rt.GenerateMips();
                        string head = FormattableString.Invariant($"{place};{mode};{n};{t:0.0000}");
                        n++;
                        _pending++;
                        AsyncGPUReadback.Request(rt, 6, TextureFormat.RGBA32, r =>
                        {
                            _pending--;
                            if (r.hasError) return;
                            var px = r.GetData<Color32>();
                            _lum.Append(head);
                            for (int i = 0; i < px.Length; i++)
                                _lum.Append(';').Append((0.2126f * px[i].r + 0.7152f * px[i].g + 0.0722f * px[i].b).ToString("0.0", Inv));
                            _lum.Append('\n');
                        });
                        if (shots && Time.time >= nextShot)
                        {
                            nextShot += mode == 0 ? 2f : 0.5f;
                            var prev = RenderTexture.active;
                            RenderTexture.active = rt;
                            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                            tex.Apply();
                            RenderTexture.active = prev;
                            File.WriteAllBytes(Path.Combine(_out, $"flicker_{place}_{mode}_{n:0000}.jpg"), tex.EncodeToJPG(88));
                            Destroy(tex);
                        }
                    }
                }
                place++;
            }
            float wait = Time.realtimeSinceStartup + 2f;
            while (_pending > 0 && Time.realtimeSinceStartup < wait) yield return null;
            Time.captureFramerate = oldCapture;
            File.WriteAllText(Path.Combine(_out, "flicker.csv"), "# " + LR2RayTracingController.LastState + "\n" + _lum);
            foreach (var c in others) if (c != null) c.enabled = true;
            cam.targetTexture = null;
            Destroy(camGo);
            rt.Release();
            Destroy(rt);
            Debug.Log("[LR2] FLICKER PROBE written");
        }
    }
}

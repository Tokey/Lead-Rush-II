using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using LR2.Core;
using LR2.Game;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace LR2.World
{
    /// <summary>
    /// Films shots of a logged match for a trailer: <c>-lr2Trailer &lt;shots.json&gt;</c> (research edition). The match is replayed with its
    /// recorded poses, walls, weather and falls in the picture of this build, at a fixed step per frame, so the film is smooth however long a
    /// frame takes. Every shot becomes one video (through ffmpeg) and one sound file. A camera that follows soldiers plans its way: of many
    /// places round them it takes the one from which they stay in sight, out of the walls, for the whole shot. This is no scripted run
    /// (<see cref="LR2RunFlags"/>): everything of live play is on. See Docs/TOOLING.md.
    /// </summary>
    [DefaultExecutionOrder(20000)]
    public class LR2TrailerRig : MonoBehaviour
    {
        [Serializable] public class Shot
        {
            public string name = "shot";
            public float t, dur = 3f;                 // match time at the start; length of the film
            public int a = -1, b = -1;                // the soldier it is about, and the other one
            public string cam = "orbit";              // eye, orbit, follow, point, path
            public float weightB = 0.35f;             // how much the picture leans to the other one
            public float dist = 3.6f, height = 0.4f, swing = 35f, push = 0f;   // push: metres nearer over the shot
            public float fov = 45f, fovEnd = 0f, roll = 0f, shake = 0f;
            public float az = -999f;                  // fixed angle; else the best one
            public float front = 0.35f;               // how much a view of his face is worth
            public float slowAt = -1f, slow = 0.25f, slowFor = 1f, slowEase = 0.25f;     // match time around which time runs slowly, and for how long (match seconds)
            public Vector3 p0, p1, look0, look1;      // path: from, to, looking at; point: p0
            public bool hud;
        }
        [Serializable] public class Film
        {
            public string matchDir = "", outDir = "", ffmpeg = "ffmpeg", codec = "-c:v hevc_nvenc -preset p5 -cq 16 -pix_fmt p010le";
            public int width = 2560, height = 1440, fps = 60;
            public bool sound = true, stills = false; // stills: three pictures of each shot instead of the film
            public float tallFov = 1f;
            public List<Shot> shots = new List<Shot>();
        }

        private static bool _started;
        /// <summary>The overlays of a watched replay are left out of the picture.</summary>
        public static bool NoOverlay { get; private set; }

        /// <summary>A shot without the HUD: marks that float over an objective stay away too.</summary>
        public static bool NoMarks { get; private set; }

        private Film _film;
        private Shot _shot;
        private TelemetryMatchReplayer _rep;
        private bool _drives;
        private readonly List<Vector3> _way = new List<Vector3>(), _look = new List<Vector3>();
        private readonly List<float> _speed = new List<float>();
        private int _frame, _frames;
        private RenderTexture _rt;
        private bool _hideHud;

        public static bool TryStartFromMenu(Func<TuringLogMatchInfo, bool> startViewer)
        {
            string file = LR2RunFlags.HasFlag("-lr2Trailer") ? Word("-lr2Trailer") : null;
            if (!LR2Edition.Research || string.IsNullOrEmpty(file) || _started || startViewer == null) return false;
            _started = true;
            NoOverlay = true;
            LR2RtTest.Begin();
            Application.runInBackground = true;
            var go = new GameObject("[LR2 Trailer]");
            DontDestroyOnLoad(go);
            var rig = go.AddComponent<LR2TrailerRig>();
            rig._film = JsonUtility.FromJson<Film>(File.ReadAllText(file));
            Directory.CreateDirectory(rig._film.outDir);
            var info = ReplayCheck.MatchOf(rig._film.matchDir);
            if (info == null || !startViewer(info)) { Debug.Log("[LR2] TRAILER no match: " + rig._film.matchDir + " " + ReplayStudio.LastError); Application.Quit(2); }
            return true;
        }

        private static string Word(string flag)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (string.Equals(a[i], flag, StringComparison.OrdinalIgnoreCase)) return a[i + 1];
            return null;
        }

        private IEnumerator Start()
        {
            float give = Time.realtimeSinceStartup + 180f;
            while (Time.realtimeSinceStartup < give && (TelemetryMatchReplayer.Instance == null || TelemetryMatchReplayer.Instance.MatchTime < 1f || !TelemetryMatchReplayer.Instance.WorldSet))
                yield return null;
            _rep = TelemetryMatchReplayer.Instance;
            if (_rep == null || SpectatorCamera.Instance == null) { Debug.Log("[LR2] TRAILER the replay never started"); Application.Quit(3); yield break; }
            Screen.SetResolution(_film.width, _film.height, FullScreenMode.Windowed);
            for (int i = 0; i < 90; i++) yield return null;
            Debug.Log($"[LR2] TRAILER world: {_rep.WorldNote}; screen {Screen.width}x{Screen.height}, HDR {(HDROutputSettings.main != null && HDROutputSettings.main.active)}, pose log {_rep.UsingPoseLog}");
            foreach (var s in _film.shots) yield return FilmShot(s);
            Debug.Log("[LR2] TRAILER done");
            Time.captureDeltaTime = 0f; Time.timeScale = 1f;
            Application.Quit(0);
        }

        private IEnumerator FilmShot(Shot s)
        {
            _shot = s;
            var spec = SpectatorCamera.Instance;
            spec.AutoDirector = false;
            Time.captureDeltaTime = 1f / _film.fps;
            Time.timeScale = 1f;
            const float lead = 1.6f;                  // seen by nobody: smoke, dust, sounds and the picture's history settle
            _drives = false;
            _rep.SeekTo(Mathf.Max(0.2f, s.t - lead - 0.2f));
            var a = _rep.SoldierOf(s.a);
            if (a != null) spec.SetTarget(a);
            bool eye = s.cam == "eye";
            spec.SetViewTransient(eye ? (int)SpectatorCamera.ViewMode.Eye : (int)SpectatorCamera.ViewMode.Free);
            _hideHud = NoMarks = !s.hud;
            yield return null;
            Plan(s);
            _frame = 0;
            _drives = !eye;
            while (_rep.MatchTime < s.t && !_rep.Finished) { Overlays(); yield return null; }

            string path = Path.Combine(_film.outDir, s.name);
            Process ff = null;
            BlockingCollection<byte[]> queue = null;
            Thread writer = null;
            FileStream pcm = null;
            int w = Screen.width, h = Screen.height;
            bool hdr = HDROutputSettings.main != null && HDROutputSettings.main.active;      // then the picture is PQ, 10 bits a colour
            if (_rt == null || _rt.width != w || _rt.height != h)
            {
                if (_rt != null) _rt.Release();
                _rt = hdr ? new RenderTexture(w, h, 0, UnityEngine.Experimental.Rendering.GraphicsFormat.A2B10G10R10_UNormPack32)
                          : new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            }
            if (!_film.stills)
            {
                ff = Process.Start(new ProcessStartInfo(_film.ffmpeg, $"-hide_banner -loglevel error -y -f rawvideo -pix_fmt {(hdr ? "x2bgr10le" : "rgba")} -s {w}x{h} -r {_film.fps} -i - -vf vflip,scale=out_color_matrix={(hdr ? "bt2020" : "bt709")}:out_range=tv {_film.codec} {(hdr ? "-color_primaries bt2020 -color_trc smpte2084 -colorspace bt2020nc" : "-color_primaries bt709 -color_trc bt709 -colorspace bt709")} -color_range tv \"{path}.mp4\"")
                    { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true });
                queue = new BlockingCollection<byte[]>(12);
                var q = queue; var pipe = ff.StandardInput.BaseStream;
                writer = new Thread(() => { try { foreach (var d in q.GetConsumingEnumerable()) pipe.Write(d, 0, d.Length); pipe.Flush(); pipe.Close(); } catch (Exception e) { Debug.Log("[LR2] TRAILER pipe: " + e.Message); while (q.TryTake(out _, 2000)) { } } });
                writer.Start();
                if (_film.sound) { pcm = File.Create(path + ".f32"); AudioRenderer.Start(); }
            }
            float began = Time.realtimeSinceStartup;
            for (int f = 0; f < _frames; f++)
            {
                _frame = f;
                Time.timeScale = _speed[f];
                if (_film.sound) AudioListener.volume = 1f;
                Overlays();
                yield return new WaitForEndOfFrame();
                if (pcm != null)
                {
                    int n = AudioRenderer.GetSampleCountForCaptureFrame() * (AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : Channels());
                    if (n > 0)
                    {
                        var buf = new NativeArray<float>(n, Allocator.Temp);
                        if (AudioRenderer.Render(buf)) pcm.Write(buf.Reinterpret<byte>(4).ToArray(), 0, n * 4);
                        buf.Dispose();
                    }
                }
                if (_film.stills)
                {
                    if (f == _frames / 10 || f == _frames / 2 || f == _frames * 9 / 10)
                    {
                        var tex = ScreenCapture.CaptureScreenshotAsTexture();
                        File.WriteAllBytes($"{path}_{(f < _frames / 3 ? 1 : f < _frames * 2 / 3 ? 2 : 3)}.jpg", tex.EncodeToJPG(88));
                        Destroy(tex);
                    }
                }
                else
                {
                    ScreenCapture.CaptureScreenshotIntoRenderTexture(_rt);
                    var ask = hdr ? AsyncGPUReadback.Request(_rt, 0) : AsyncGPUReadback.Request(_rt, 0, TextureFormat.RGBA32);
                    ask.WaitForCompletion();
                    if (!ask.hasError) queue.Add(ask.GetData<byte>().ToArray());
                }
                if (_rep.Finished) break;
                yield return null;
                // one rendered frame belongs to one filmed frame: the wait above ends in the next one
            }
            if (pcm != null) { AudioRenderer.Stop(); pcm.Dispose(); AudioListener.volume = 0f; }
            if (queue != null) { queue.CompleteAdding(); writer.Join(60000); ff.WaitForExit(120000); }
            Time.timeScale = 1f;
            Debug.Log($"[LR2] TRAILER {s.name}: {_frames} frames {w}x{h} in {Time.realtimeSinceStartup - began:F1} s, sound {AudioSettings.outputSampleRate} Hz x{Channels()}, {_planned}");
        }

        private static int Channels()
        {
            switch (AudioSettings.speakerMode)
            {
                case AudioSpeakerMode.Mono: return 1;
                case AudioSpeakerMode.Quad: return 4;
                case AudioSpeakerMode.Surround: return 5;
                case AudioSpeakerMode.Mode5point1: return 6;
                case AudioSpeakerMode.Mode7point1: return 8;
                default: return 2;
            }
        }

        private void Overlays()
        {
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                if (c.isRootCanvas && c.renderMode != RenderMode.WorldSpace)
                {
                    if (_hideHud && c.enabled) { c.enabled = false; _off.Add(c); }
                }
            if (!_hideHud) { foreach (var c in _off) if (c != null) c.enabled = true; _off.Clear(); }
        }
        private readonly List<Canvas> _off = new List<Canvas>();

        // ---------------------------------------------------------------------------------------------- the way of the camera

        private string _planned = "";

        private float SpeedAt(Shot s, float t)
        {
            if (s.slowAt < 0f) return 1f;
            float half = s.slowFor * 0.5f, off = Mathf.Abs(t - s.slowAt) - half;
            return Mathf.Lerp(s.slow, 1f, Mathf.SmoothStep(0f, 1f, off / Mathf.Max(0.01f, s.slowEase)));
        }

        private Vector3 Chest(int id, float t, Vector3 other)
        {
            // mean over a second: a camera does not nod with every step
            Vector3 sum = Vector3.zero; int n = 0;
            for (int k = -5; k <= 5; k++)
                if (_rep.PlaceAt(id, t + k * 0.09f, out var p, out _, out bool alive) && (alive || n == 0)) { sum += p; n++; }
            return n > 0 ? sum / n + Vector3.up * 1.25f : other;
        }

        private void Plan(Shot s)
        {
            _frames = Mathf.Max(2, Mathf.RoundToInt(s.dur * _film.fps));
            _way.Clear(); _look.Clear(); _speed.Clear(); _planned = s.cam;
            var times = new List<float>();
            float t = s.t;
            for (int f = 0; f < _frames; f++) { float v = SpeedAt(s, t); _speed.Add(v); times.Add(t); t += v / _film.fps; }
            if (s.cam == "eye") return;
            var focus = new List<Vector3>(_frames);
            for (int f = 0; f < _frames; f++)
            {
                if (s.cam == "path" || s.cam == "point" || s.a < 0) { focus.Add(s.p0); continue; }
                Vector3 pa = Chest(s.a, times[f], s.p0);
                focus.Add(s.b >= 0 ? Vector3.Lerp(pa, Chest(s.b, times[f], pa), s.weightB) : pa);
            }
            if (s.cam == "path")
            {
                for (int f = 0; f < _frames; f++)
                {
                    float u = Ease(f / (float)(_frames - 1));
                    _way.Add(Vector3.Lerp(s.p0, s.p1, u)); _look.Add(Vector3.Lerp(s.look0, s.look1, u));
                }
                return;
            }
            float best = float.MinValue, bestAz = 0f, bestSwing = s.swing, bestDist = s.dist, bestHeight = s.height;
            const int N = 12;
            foreach (float swing in s.cam == "follow" ? new[] { s.swing } : new[] { s.swing, -s.swing })
                foreach (float height in new[] { s.height, s.height + 0.7f, s.height - 0.5f, s.height + 1.6f })
                    foreach (float dist in new[] { s.dist, s.dist * 0.75f, s.dist * 1.3f })
                        for (int k = 0; k < 24; k++)
                        {
                            if (s.az > -900f && k > 0) break;
                            float az = s.az > -900f ? s.az : k * 15f;
                            float score = -Mathf.Abs(dist / s.dist - 1f) * 2f - Mathf.Abs(height - s.height) * 0.8f;
                            Vector3 last = default;
                            for (int i = 0; i < N; i++)
                            {
                                float u = i / (N - 1f); int f = Mathf.Min(_frames - 1, Mathf.RoundToInt(u * (_frames - 1)));
                                Vector3 c = At(s, focus[f], az, swing, dist, height, u, times[f]);
                                if (Physics.CheckSphere(c, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) score -= 4f;
                                if (i > 0 && Physics.Linecast(last, c, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) score -= 4f;
                                last = c;
                                if (s.a >= 0)
                                {
                                    if (!_rep.PlaceAt(s.a, times[f], out var pa, out float yaw, out _)) continue;
                                    bool sees = !Physics.Linecast(c, pa + Vector3.up * 1.35f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                                    score += sees ? 2f : -1.5f;
                                    if (sees && !Physics.Linecast(c, pa + Vector3.up * 0.6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) score += 0.5f;
                                    Vector3 to = c - pa; to.y = 0f;
                                    score += s.front * Vector3.Dot(to.normalized, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
                                    if (s.b >= 0 && _rep.PlaceAt(s.b, times[f], out var pb, out _, out _))
                                    {
                                        score += Physics.Linecast(c, pb + Vector3.up * 1.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? -0.7f : 1.4f;
                                        // both in the picture: the angle between them from here
                                        float ang = Vector3.Angle(pa + Vector3.up - c, pb + Vector3.up - c);
                                        if (ang > s.fov * 1.25f) score -= 1f;
                                    }
                                }
                                else if (!Physics.Linecast(c, focus[f], LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) score += 2f;
                                else if (!Physics.Linecast(c, focus[f] + Vector3.up * 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) score += 1f;
                                else score -= 1f;
                            }
                            if (score > best) { best = score; bestAz = az; bestSwing = swing; bestDist = dist; bestHeight = height; }
                        }
            for (int f = 0; f < _frames; f++)
            {
                float u = f / (float)(_frames - 1);
                _way.Add(At(s, focus[f], bestAz, bestSwing, bestDist, bestHeight, u, times[f]));
                _look.Add(focus[f]);
            }
            _planned = $"{s.cam} score {best:F1} of {N * 2.5f + (s.b >= 0 ? N * 1.4f : 0f):F0}, angle {bestAz:F0}, swing {bestSwing:F0}, {bestDist:F1} m, height {bestHeight:F1}";
        }

        private static float Ease(float u) => Mathf.Lerp(u, u * u * (3f - 2f * u), 0.7f);

        private Vector3 At(Shot s, Vector3 focus, float az, float swing, float dist, float height, float u, float t)
        {
            float k = Ease(u);
            float a = az + swing * (k - 0.5f);
            if (s.cam == "follow")
            {
                // the angle is counted from the way he looks, slowly
                float x = 0f, z = 0f;
                for (int i = -6; i <= 6; i++) if (_rep.PlaceAt(s.a, t + i * 0.12f, out _, out float yaw, out _)) { x += Mathf.Sin(yaw * Mathf.Deg2Rad); z += Mathf.Cos(yaw * Mathf.Deg2Rad); }
                a += Mathf.Atan2(x, z) * Mathf.Rad2Deg;
            }
            return focus + Quaternion.Euler(0f, a, 0f) * Vector3.forward * Mathf.Max(0.8f, dist - s.push * k) + Vector3.up * height;
        }

        private void LateUpdate()
        {
            var spec = SpectatorCamera.Instance;
            if (spec == null || _shot == null) return;
            if (!_drives) return;
            if (_way.Count == 0) return;
            int f = Mathf.Clamp(_frame, 0, _way.Count - 1);
            float u = f / (float)Mathf.Max(1, _way.Count - 1), time = f / (float)_film.fps;
            Vector3 p = _way[f], l = _look[f];
            if (_shot.shake > 0f)
                l += new Vector3(Mathf.PerlinNoise(time * 1.3f, 1f) - 0.5f, Mathf.PerlinNoise(time * 1.7f, 5f) - 0.5f, Mathf.PerlinNoise(time * 1.1f, 9f) - 0.5f) * _shot.shake;
            Quaternion q = Quaternion.LookRotation((l - p).normalized) * Quaternion.Euler(0f, 0f, _shot.roll);
            spec.transform.SetPositionAndRotation(p, q);
            spec.Cam.nearClipPlane = 0.05f;
            float fov = Mathf.Lerp(_shot.fov, _shot.fovEnd > 0f ? _shot.fovEnd : _shot.fov, Ease(u));
            spec.Cam.fieldOfView = _film.height > _film.width ? Mathf.Min(100f, fov * _film.tallFov) : fov;
        }
    }
}

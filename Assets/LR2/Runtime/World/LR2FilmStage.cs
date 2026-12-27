using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// 12-24 (user: "make one that looks like bf trailers"): films directed shots: <c>-lr2FilmStage &lt;film.json&gt;</c> (research
    /// edition). A map is loaded as an AI against AI match without bots; the soldiers of a shot are spawned with their brains off and
    /// played by timed cues through the same <see cref="LR2.Characters.SoldierInput"/> a player fills, so every movement of the game
    /// is in the picture. Weather, lightning, falls, blasts and walls are cues too; the camera follows keys. Time runs at a fixed step
    /// per frame (slow motion by speed keys), so the film is smooth however long a frame takes. Capture and sound are
    /// <see cref="LR2FilmCapture"/> (as the trailer rig's). No match log is written and nothing of the player's is saved. This is no
    /// scripted run (<see cref="LR2RunFlags"/>): everything of live play is on. All times of a film file are seconds of the film,
    /// counted from the shot's first delivered beat. See Docs/TOOLING.md.
    /// </summary>
    [DefaultExecutionOrder(-20000)]
    public partial class LR2FilmStage : MonoBehaviour
    {
        private const float Unset = -999f;

        [Serializable] public class Anchor { public string id = ""; public float[] pos; public float yaw; }
        [Serializable] public class SpeedKey { public float t; public float v = 1f; }
        [Serializable] public class Weather
        {
            public string kind = "";                        // DuskClear, Overcast, Drizzle, Thunderstorm, Fog
            public float matchPlace = -1f, rain = -1f;      // where in a match the sky is (as -lr2DarkAt), rain 0..1
            public float sunYaw = Unset, sunElev = Unset;
            public bool quiet = true;                       // no lightning by itself
        }
        [Serializable] public class Hide { public bool hud = true, lensRain = true, lensStreak = true, laser = true; }
        [Serializable] public class Shot
        {
            public string name = "shot", map = "";
            public float dur = 3f, preroll = 1.6f, handle = 0.5f, filmStart;
            public int seed = 1, takes = 1, subframes = -1;
            public float dust = 1f;                         // how much dust anything raises in this shot (a blown out wall hides its gap for 5 s at 1)
            public string clouds = "";                      // this shot's own clouds, see SkyCloudMotion.ShotClouds
            public float soot = 2f;                         // how much greyer than in play the black of burnt fuel is
            public float haze = 1f;                         // the dust that hangs over the place after a fall (a fog volume, not in dust)
            public string[] without;                        // things of the map that are not there in this shot: a part of their names
            public float[] stillsAt;                        // more pictures in stills mode, at these times
            public List<Anchor> anchors = new List<Anchor>();
            public Weather weather = new Weather();
            public List<SpeedKey> speed = new List<SpeedKey>();
            public List<Actor> actors = new List<Actor>();
            public List<Cue> events = new List<Cue>();
            public Cam camera = new Cam();
            public Hide hide = new Hide();
        }
        [Serializable] public class Film
        {
            public string outDir = "", ffmpeg = "ffmpeg", codec = "-c:v hevc_nvenc -preset p5 -cq 16 -pix_fmt p010le";
            public string previewCodec = "-c:v libx264 -preset veryfast -crf 22 -pix_fmt yuv420p";
            public int width = 2560, height = 1440, fps = 60, subframes = 8;
            public bool sound = true;
            public List<Anchor> anchors = new List<Anchor>();
            public List<Shot> shots = new List<Shot>();
        }

        [Serializable] private class Happened { public int frame; public float t; public string type = "", id = "", note = ""; }
        [Serializable] private class Report
        {
            public string shot = "";
            public int fps, frames, subframes, sampleRate, channels;
            public float handle;
            public List<Happened> events = new List<Happened>();
            public List<string> problems = new List<string>();
        }

        /// <summary>A film is being staged in this run: no match log, no replay overlays.</summary>
        public static bool Active { get; private set; }

        private static bool _started, _directed;
        /// <summary>Actors are hurt only by their own "die" cue: stray rounds and blasts of a shot kill nobody.</summary>
        public static bool Protects => Active && !_directed;
        private Film _film;
        private Shot _shot;
        private Report _report;
        private Func<MatchSettings> _launch;
        private MatchSettings _settings;
        private readonly List<Shot> _wanted = new List<Shot>();
        private bool _stills, _preview;
        private int _fps, _subframes;
        private string _outName;

        // the clock: film time and game time of the frame that is being made
        private float _t, _next, _dt, _handle;
        private bool _clockRuns;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _started = _directed = false;
            Active = false;
            LR2Session.SceneOverride = null;
            LR2.Weapons.WeaponLaser.Hidden = false;
            LR2LensRain.Hidden = false;
        }

        public static bool TryStartFromMenu(Func<MatchSettings> launch)
        {
            string file = LR2RunFlags.Text("-lr2FilmStage", null);
            if (!LR2Edition.Research || string.IsNullOrEmpty(file) || _started || launch == null) return false;
            _started = true;
            Film film = null;
            try { film = JsonUtility.FromJson<Film>(File.ReadAllText(file)); }
            catch (Exception e) { Debug.Log("[LR2] FILM cannot read " + file + ": " + e.Message); }
            if (film == null || film.shots.Count == 0 || string.IsNullOrEmpty(film.outDir)) { Debug.Log("[LR2] FILM no shots or no outDir in " + file); Application.Quit(2); return true; }
            var go = new GameObject("[LR2 Film Stage]");
            DontDestroyOnLoad(go);
            var stage = go.AddComponent<LR2FilmStage>();
            go.AddComponent<LR2FilmLens>().stage = stage;
            stage._film = film;
            stage._launch = launch;
            stage._stills = LR2RunFlags.HasFlag("-lr2FilmStills");
            stage._preview = LR2RunFlags.HasFlag("-lr2FilmPreview");
            string only = LR2RunFlags.Text("-lr2FilmOnly", "");
            var names = new HashSet<string>(only.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
            foreach (var s in film.shots) if (names.Count == 0 || names.Contains(s.name)) stage._wanted.Add(s);
            if (stage._wanted.Count == 0) { Debug.Log("[LR2] FILM no shot is named " + only); Application.Quit(2); return true; }
            Active = true;
            LR2TrailerRig.NoOverlay = true;
            Application.runInBackground = true;
            Directory.CreateDirectory(film.outDir);
            return true;
        }

        private IEnumerator Start()
        {
            if (!Active) yield break;
            for (int i = 0; i < 30; i++) yield return null;       // the menu finishes building itself
            bool first = true;
            foreach (var shot in _wanted)
                for (int take = 1; take <= Mathf.Max(1, shot.takes); take++)
                {
                    _outName = shot.takes > 1 ? $"{shot.name}_t{take}" : shot.name;
                    _shot = shot;
                    yield return Load(shot, first);
                    first = false;
                    if (MatchManager.Instance == null || SpectatorCamera.Instance == null)
                    {
                        Debug.Log("[LR2] FILM " + _outName + ": the map never came up"); Application.Quit(3); yield break;
                    }
                    yield return FilmShot(shot);
                }
            Debug.Log("[LR2] FILM done");
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            Application.Quit(0);
        }

        private IEnumerator Load(Shot shot, bool fromMenu)
        {
            string map = string.IsNullOrEmpty(shot.map) ? "LR2_Deadsector" : shot.map;
            _clockRuns = false;
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            LR2Session.SceneOverride = map;
            WeatherSystem.s_darkAt = shot.weather.matchPlace >= 0f ? shot.weather.matchPlace : -1f;
            WeatherSystem.s_rainAt = shot.weather.rain >= 0f ? shot.weather.rain : (float?)null;
            if (fromMenu)
            {
                _settings = _launch();
                if (_settings == null) { Debug.Log("[LR2] FILM the menu did not start a match"); Application.Quit(3); yield break; }
                Rules(_settings);
            }
            else
            {
                Rules(_settings);
                LR2Session.PendingSettings = _settings;
                SceneManager.LoadScene(map);
                yield return null;
            }
            float give = Time.realtimeSinceStartup + 120f;
            while (Time.realtimeSinceStartup < give && (SceneManager.GetActiveScene().name != map || MatchManager.Instance == null
                   || MatchManager.Instance.State != MatchState.Playing || SpectatorCamera.Instance == null))
                yield return null;
            // loading screen, the map's late builders and the opening sounds are over before anything is filmed
            float settle = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < settle) yield return null;
        }

        private static void Rules(MatchSettings m)
        {
            m.countdownSeconds = 0f;
            m.timeLimitSeconds = 7200f;     // no weather arc, no timed lightning on the map's large thing
            m.scoreLimit = 9999;
            m.respawnDelay = 9999f;
            m.spawnOrbs = false;
        }

        // ---------------------------------------------------------------------------------------------- the clock

        private float[] _g;             // game seconds against film seconds, from -handle, in steps of GStep
        private const float GStep = 0.002f;

        private float SpeedAt(float t)
        {
            var k = _shot.speed;
            if (t < -_handle || k.Count == 0) return 1f;
            if (t <= k[0].t) return Mathf.Max(0.02f, k[0].v);
            for (int i = 1; i < k.Count; i++)
                if (t < k[i].t)
                    return Mathf.Max(0.02f, Mathf.Lerp(k[i - 1].v, k[i].v, Mathf.SmoothStep(0f, 1f, (t - k[i - 1].t) / Mathf.Max(0.001f, k[i].t - k[i - 1].t))));
            return Mathf.Max(0.02f, k[k.Count - 1].v);
        }

        private void Tabulate()
        {
            int n = Mathf.CeilToInt((_shot.dur + 2f * _handle + 2f) / GStep) + 2;
            _g = new float[n];
            for (int i = 1; i < n; i++) _g[i] = _g[i - 1] + SpeedAt(-_handle + (i - 0.5f) * GStep) * GStep;
        }

        /// <summary>Game seconds since the first delivered frame at this film time.</summary>
        private float GameAt(float t)
        {
            if (t <= -_handle) return t + _handle;
            float x = (t + _handle) / GStep;
            int i = Mathf.Min(_g.Length - 2, (int)x);
            return Mathf.LerpUnclamped(_g[i], _g[i + 1], x - i);
        }

        private float FilmAt(float game)
        {
            if (game <= 0f) return game - _handle;
            int i = Array.BinarySearch(_g, game);
            if (i < 0) i = ~i;
            if (i >= _g.Length) return -_handle + (_g.Length - 1) * GStep;
            float a = _g[Mathf.Max(0, i - 1)], b = _g[i];
            return -_handle + (i - 1 + (b > a ? (game - a) / (b - a) : 1f)) * GStep;
        }

        /// <summary>The start of something that must be seen at <paramref name="land"/> and takes <paramref name="lead"/> game seconds to get there.</summary>
        private float Starts(float t, float land, float lead) => land > Unset ? FilmAt(GameAt(land) - lead) : t > Unset ? t : -_handle;

        /// <summary>Sets how much time the next frame covers: called at the end of the one before.</summary>
        private void Step(float film)
        {
            _dt = film;
            Time.captureDeltaTime = film;
            Time.timeScale = SpeedAt(_t + film * 0.5f);
            _next = _t + film;
        }

        private void Update()
        {
            if (!_clockRuns) return;
            _t = _next;
            RunCues();
        }

        /// <param name="seen">Film time at which it is seen, when that is later than now (a grenade's fuse, a fall's build-up):
        /// the edit slips its cuts by this frame.</param>
        private void Note(string type, string id, string note = "", float seen = Unset)
        {
            float t = seen > Unset ? seen : _t;
            int frame = Mathf.RoundToInt((t + _handle) * _fps);
            _report.events.Add(new Happened { frame = frame, t = t, type = type, id = id ?? "", note = note });
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[LR2] FILM {0} t={1:0.000} frame {2}: {3} {4} {5}", _outName, t, frame, type, id, note));
        }

        private void Problem(string what)
        {
            if (_report.problems.Contains(what)) return;
            _report.problems.Add(what);
            Debug.Log($"[LR2] FILM {_outName} PROBLEM: {what}");
        }

        // ---------------------------------------------------------------------------------------------- one shot

        private IEnumerator FilmShot(Shot s)
        {
            _fps = _preview ? 30 : _film.fps;
            _handle = s.handle;
            _subframes = _preview || _stills ? 1 : Mathf.Clamp(s.subframes >= 0 ? s.subframes : _film.subframes, 1, 32);
            _subframes = Mathf.Max(1, (int)LR2RunFlags.Number("-lr2FilmSubframes", _subframes));
            _report = new Report { shot = _outName, fps = _fps, handle = _handle };
            s.speed.Sort((x, y) => x.t.CompareTo(y.t));
            Tabulate();
            UnityEngine.Random.InitState(s.seed);

            bool tall = _film.height > _film.width;
            int width = _stills ? (tall ? 720 : 1280) : _preview ? (tall ? 540 : 960) : _film.width;
            int height = _stills ? (tall ? 1280 : 720) : _preview ? (tall ? 960 : 540) : _film.height;
            Screen.SetResolution(width, height, FullScreenMode.Windowed);
            // the first shot of a launch was filmed in the size of the old window (569 x 320, 12-24)
            for (int i = 0; i < 240 && (Screen.width != width || Screen.height != height); i++) yield return null;
            if (Screen.width != width || Screen.height != height) Problem($"the window is {Screen.width}x{Screen.height}, not {width}x{height}");
            // pipes blow steam on a clock of their own and hid the men in one take of five
            foreach (var leak in FindObjectsByType<LR2SteamLeak>(FindObjectsInactive.Exclude)) leak.gameObject.SetActive(false);
            SpectatorCamera.Instance.AutoDirector = false;
            SpectatorCamera.Instance.SetViewTransient((int)SpectatorCamera.ViewMode.Free);
            NoMarksAndLenses(s);
            SetWeather(s);
            LR2DustPlan.Much = Mathf.Clamp(s.dust, 0f, 5f);
            LR2DustSim.FixedStep = 1f / 60f;
            LR2Fallout.HangsMuch = Mathf.Clamp(s.haze, 0f, 2f);
            LR2Blast.Paler = Mathf.Clamp(s.soot, 1f, 8f);       // the black of burnt fuel stands in a wide picture like a hole
            Without(s);
            LR2TextureTry.Apply();
            SkyCloudMotion.ShotClouds = s.clouds ?? "";
            yield return Cast(s);
            PlanCues(s);
            PlanCamera(s);
            for (int i = 0; i < 60; i++) yield return null;

            // the clock starts: the pre-roll runs at the game's own speed and nobody sees it
            float step = 1f / _fps;
            int preFrames = Mathf.CeilToInt(Mathf.Max(0.2f, s.preroll) * _fps);
            _t = _next = -_handle - preFrames * step;
            Place();
            _clockRuns = true;
            Step(step);
            for (int i = 0; i < preFrames - 1; i++)
            {
                Hidden(s);
                yield return null;
                Step(step);
            }
            yield return null;
            // now _t is -handle: the first delivered frame

            int frames = Mathf.Max(1, Mathf.RoundToInt((s.dur + 2f * _handle) * _fps));
            _report.frames = frames;
            string path = Path.Combine(_film.outDir, _outName);
            var cap = new LR2FilmCapture("FILM");
            if (!_stills) cap.Open(path, _film.ffmpeg, _preview ? _film.previewCodec : _film.codec, _fps, _film.sound, _subframes > 1);
            int k = cap.Blurs ? _subframes : 1;
            _report.subframes = k;
            _report.sampleRate = AudioSettings.outputSampleRate;
            _report.channels = LR2FilmCapture.Channels();
            var stillFrames = StillFrames(s, frames);
            float began = Time.realtimeSinceStartup;
            for (int f = 0; f < frames; f++)
            {
                float start = -_handle + f * step;
                // half of the frame's time the shutter is open (180 degrees), in k pictures; the closed half is one step more
                for (int i = 0; i < (k > 1 ? k + 1 : 1); i++)
                {
                    Hidden(s);
                    if (_film.sound && !_stills) AudioListener.volume = 1f;
                    yield return new WaitForEndOfFrame();
                    cap.Sound();
                    if (_stills)
                    {
                        if (stillFrames.Contains(f))
                        {
                            LR2FilmCapture.Still($"{path}_{f:0000}.jpg");
                            Look(f);
                        }
                    }
                    else if (k == 1) cap.Picture();
                    else if (i < k) cap.Expose(i, k);
                    if (i == 0) EyeRow(f);
                    if (f % 10 == 0 && i == 0) CameraCheck(f);
                    if (k == 1) Step(step);
                    else
                    {
                        // the open steps are half a frame in k parts; after the last of them one step of the other half
                        float open = step * 0.5f / k;
                        Step(i < k - 1 ? open : i == k - 1 ? open : step * 0.5f);
                    }
                    yield return null;
                }
                if (k > 1) { cap.Develop(); _next = start + step; _t = _next; }
            }
            _clockRuns = false;
            cap.Close();
            Time.timeScale = 1f;
            Time.captureDeltaTime = 0f;
            EndCues();
            File.WriteAllText(path + ".events.json", JsonUtility.ToJson(_report, true));
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[LR2] FILM {0}: {1} frames {2}x{3} at {4} fps, {5} pictures a frame, HDR {6}, {7:0.0} s of work, sound {8:0.00} s, {9} problems",
                _outName, frames, Screen.width, Screen.height, _fps, k, cap.Hdr, Time.realtimeSinceStartup - began,
                cap.SoundSamples / (float)Mathf.Max(1, AudioSettings.outputSampleRate), _report.problems.Count));
        }

        private HashSet<int> StillFrames(Shot s, int frames)
        {
            var set = new HashSet<int>();
            if (!_stills) return set;
            // three pictures: near the start, the middle, near the end of the part that is cut in
            foreach (float u in new[] { 0.08f, 0.5f, 0.92f }) set.Add(Mathf.Clamp(Mathf.RoundToInt((_handle + s.dur * u) * _fps), 0, frames - 1));
            var more = new List<float>(s.stillsAt ?? Array.Empty<float>());
            foreach (var c in s.events) if (c.land > Unset) more.Add(c.land);
            foreach (var actor in s.actors) foreach (var a in actor.actions) if (a.land > Unset) more.Add(a.land);
            foreach (float t in more) set.Add(Mathf.Clamp(Mathf.RoundToInt((t + _handle) * _fps), 0, frames - 1));
            return set;
        }

        private void Without(Shot s)
        {
            if (s.without == null || s.without.Length == 0) return;
            var found = new int[s.without.Length];
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
                for (int i = 0; i < s.without.Length; i++)
                    if (s.without[i].Length > 2 && t != null && t.name.IndexOf(s.without[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        found[i]++;
                        // both: forceRenderingOff alone leaves it in the ray tracing (a hidden container kept its shade, a hidden beacon its red light)
                        foreach (var r in t.GetComponentsInChildren<Renderer>()) { r.forceRenderingOff = true; r.enabled = false; }
                        foreach (var lamp in t.GetComponentsInChildren<LR2Lamp>()) lamp.enabled = false;
                        foreach (var l in t.GetComponentsInChildren<Light>()) l.enabled = false;
                        foreach (var f in t.GetComponentsInChildren<UnityEngine.Rendering.LensFlareComponentSRP>()) f.enabled = false;
                    }
            for (int i = 0; i < found.Length; i++) if (found[i] == 0) Problem("nothing on this map is named " + s.without[i]);
        }

        private void NoMarksAndLenses(Shot s)
        {
            LR2TrailerRig.NoMarks = s.hide.hud;
            LR2.Weapons.WeaponLaser.Hidden = s.hide.laser;
            LR2LensRain.Hidden = s.hide.lensRain;
            LR2.FX.LR2LensStreak.Apply(!s.hide.lensStreak && LR2Settings.LensStreak);
        }

        private void Hidden(Shot s) => LR2FilmCapture.HideCanvases(s.hide.hud);

        private void SetWeather(Shot s)
        {
            var w = WeatherSystem.Instance;
            if (w == null) return;
            WeatherSystem.StrikesFromLog = s.weather.quiet;      // no bolts of the storm's own: they are cues
            w.EndThunderRain();                                  // nor a shower left over from before
            if (string.IsNullOrEmpty(s.weather.kind)) return;
            if (!Enum.TryParse(s.weather.kind, true, out WeatherKind kind) || !w.ForceWeatherNow(kind)) Problem("weather not known: " + s.weather.kind);
        }
    }
}

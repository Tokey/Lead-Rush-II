using System;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// 12-22 (owner: "also during dark times, the players are hard to see. ... the graphics look INCREDIBLE tho.... so how can player
    /// visibility be improved?"): in the dark every other soldier gets a little more of the light that is there. Two weak lights stand
    /// behind him, left and right above his shoulders as the camera sees him, the stronger one on the side of the real sun and in its
    /// colour. They touch nothing but soldiers (their own rendering layer, <see cref="Bit"/>), throw no shadow and show in no fog. The
    /// scene stays as it is, walls and smoke hide him as before; what he gains is his edge: helmet, shoulders, arms and gun stand off
    /// what is behind him, and he still looks like a soldier in the shade.
    /// <para>How strong: the shade of a dark map is 10 to 30 times darker than what stands in the light, and the exposure follows the
    /// light, so a soldier in the shade was within one step of 255 of the wall behind him. A fixed strength cannot be right, because the
    /// exposure moves by four stops between two views. So the light is set from the exposure the camera has at that moment (one texel,
    /// read back from the graphics card): the brightest tenth of the soldier comes to <see cref="Close"/> of the exposed picture up to
    /// 8 m and to <see cref="Distant"/> from 70 m on (2.2 times the first values since 12-22 19:20, owner: "Can the visibility be more improved?"; his brightest tenth comes to sRGB 0.29). It is
    /// never more light than 13 times what the sun of the storm gives at that moment, and who stands in the sun gets a sixth of it.</para>
    /// <para>Only before something dark: in front of a wall in the light of a lamp a soldier in the shade is a dark shape, the best outline
    /// there is, and light would take it away. So the picture around every soldier is looked at eight times a second (<see cref="Squares"/>),
    /// and his light goes out while more than half of it is brighter than <see cref="LightBehind"/>.</para>
    /// <para>Off by day (<see cref="WeatherSystem.Night"/> up to 0.25), the same for every kind of player and in the kill replay, never
    /// on the soldier whose eyes the camera uses. The dead lose it within two seconds, so that a lit soldier is a living one.
    /// Live play; automated runs only with <c>-lr2SoldierRim</c> (a number after it scales the light, default 1); off with
    /// <c>-lr2NoSoldierRim</c>. The check with numbers is the picture part <c>dark</c> (Docs/TOOLING.md).</para>
    /// </summary>
    [DefaultExecutionOrder(10200)]      // after the cameras, the bodies' own motion and the replayed poses (10050, 10100)
    public sealed class LR2SoldierRim : MonoBehaviour
    {
        /// <summary>"Light Layer 4": every soldier but the one seen from his own eyes (5 is the shooter's glow, 6 the neural look, 7 the gun's colour pickup).</summary>
        public const uint Bit = 1u << 4;

        // the exposed picture is scene light times exposure: 1 would be white, the mean of a dark picture is 0.018
        private const float Close = 0.057f, Distant = 0.165f, CloseTo = 8f, DistantFrom = 70f;
        private const float NightFrom = 0.25f, NightFull = 0.8f;
        private const float InTheSun = 0.16f;           // share of the light for a soldier the sun reaches: he is lit already, and stays as he was
        private const float Reach = 150f;               // metres
        // the player aims, with any sight ("Or maybe soldiers more env less", "keep the soldier already lit. Raise it even higher on ads",
        // 12-22 19:24 to 19:26): this much more light on them, on top of what they have from the hip. Since 20:30 only on those seen through the
        // sight ("just make the ads sight bright, keep rest as is"); the glass itself brightens everything behind it (LR2SightMirror, 2.2 times)
        private static readonly float OnAds = Mathf.Clamp(LR2RunFlags.Number("-lr2SoldierRimAds", 1.25f), 1f, 4f);
        private float _aim;
        // where the two lights stand: degrees round the soldier from straight behind him, and above the horizon; share of the two
        private const float Aside = 60f, Above = 40f, AboveLean = 5f, Share = 0.675f, ShareLean = 0.325f;
        private const float Wide = 2.8f, Deep = 3.4f;   // metres of parallel light around one soldier, standing or prone with the gun held out
        // what the brightest tenth of a soldier sends back per lux (cd/m2), from the textures and HDRP's own reflection model: the
        // sheen of any cloth, and the cloth itself. The tan uniform of the enemy gives 1.6 times the green one, so it gets less light
        private const float Sheen = 0.010f, GreenOld = 0.015f, TanOld = 0.030f;
        // the new pictures (LR2SoldierLook): the green print sends back a quarter more than the old one, the tan a sixth less
        private static float Green => LR2SoldierLook.Enabled ? 0.019f : GreenOld;
        private static float Tan => LR2SoldierLook.Enabled ? 0.025f : TanOld;
        private const float MostExposure = 0.25f;       // the game's exposure stays below; 1 is a texture nobody has measured into yet
        // what is behind him: a square of points round his chest in the picture, without the ones he covers himself
        private const float LightBehind = 0.024f;       // of the exposed picture (sRGB 0.08): over this a dark soldier stands out by himself
        private const float Square = 2.4f;              // metres at his distance
        private const int Points = 16, Across = 4;      // points along a side of a square, squares along a side of the texture

        private static bool? s_on;
        // 12-22, first pictures in the game: held to the light of the sun (1 x) he gained next to nothing (visible edge 0.48 to 0.52), the sun of the storm is that weak
        private static readonly float OverSun = LR2RunFlags.Number("-lr2SoldierRimOverSun", 13f);
        private static float? s_strength;
        /// <summary>False by launch flags or in a scripted run. Nothing is lit by day either way.</summary>
        public static bool Enabled => s_on ??= !LR2RunFlags.HasFlag("-lr2NoSoldierRim")
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2SoldierRim") || LR2RunFlags.HasFlag("-lr2CompareAB"));
        /// <summary>The one number for all of it: 1 is the light described above, <c>-lr2SoldierRim 0.5</c> half of it.</summary>
        public static float Strength => s_strength ??= Mathf.Clamp(LR2RunFlags.Number("-lr2SoldierRim", 1f), 0f, 4f);
        /// <summary>Takes the light away and leaves everything else running (pictures and cost with and without it).</summary>
        public static bool Hidden;

        private static LR2SoldierRim s_instance;
        private static readonly List<Renderer> s_found = new List<Renderer>(64);
        private static Camera[] s_cameras = new Camera[8];
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>One pair of eyes (the camera, or the lens of a magnifying sight) and the exposure it has.</summary>
        private sealed class Eye
        {
            private Camera _cam;
            private bool _asked;
            private float _askedAt, _read;
            private readonly Action<AsyncGPUReadbackRequest> _answer;
            public Eye() { _answer = Answer; }

            /// <summary>Scene light times this is the picture before the tone curve; 0 while nothing is known.</summary>
            public float Exposure(Camera cam)
            {
                if (cam != _cam) { _cam = cam; _read = 0f; }
                if (cam == null) return 0f;
                float now = Time.unscaledTime;
                if (_asked && now < _askedAt + 1f) return _read;
                // the same one texel HDRP reads back for DLSS: red is the multiplier, green the EV
                var history = HDCamera.GetOrCreate(cam).GetCurrentFrameRT((int)HDCameraFrameHistoryType.Exposure);
                if (history == null || history.rt == null) return _read;
                _asked = true;
                _askedAt = now;
                AsyncGPUReadback.Request(history.rt, 0, 0, 1, 0, 1, 0, 1, _answer);
                return _read;
            }

            private void Answer(AsyncGPUReadbackRequest request)
            {
                _asked = false;
                if (request.hasError) return;
                float e = request.GetData<float>()[0];
                if (e > 0f && e < MostExposure) _read = e;
            }
        }

        private sealed class Soldier
        {
            public Combatant who;               // null: a copy in the kill replay
            public SoldierController controller;
            public Transform root, gun;         // gun: only of a copy, whose gun is an object of its own
            public SkinnedMeshRenderer body;
            public Transform middle;            // a bone of the back
            public float returns = Sheen + Green;
            public bool own;                    // seen from his own eyes
            public float nextLook, nextRay, life, sun;
            public bool sunny;
            public Light right, left;
            public Rect square;                 // of the picture, 0 to 1
            public float behind = -1f, knownAt; // share of the points round him that are light; -1: not looked at yet
            public bool against;                // he stands before light
            public int looks;                   // that said something else than against, in a row
            public float open = 1f;             // follows against
            public float sight;                 // 1 while he is seen through the raised sight
            // of this frame
            public bool shown;
            public Vector3 at, way;
            public float far;
        }

        /// <summary>
        /// Copies what is round the soldiers out of the finished light of a frame, the smoke in it and the tone curve still to come: for
        /// each of them a square of 16 by 16 points into one small texture. Off but for the eight frames a second that ask for it.
        /// </summary>
        private sealed class Squares : CustomPass
        {
            public readonly List<Soldier> of = new List<Soldier>(Across * Across);
            public Camera view;
            public RenderTexture points;
            public bool drawn;

            protected override void Execute(CustomPassContext ctx)
            {
                if (drawn || points == null || ctx.hdCamera.camera != view) return;
                RTHandle picture = ctx.cameraColorBuffer;
                Vector4 used = picture.useScaling ? picture.rtHandleProperties.rtHandleScale : Vector4.one;      // the part this camera fills
                Matrix4x4 glass = view.projectionMatrix;
                CoreUtils.SetRenderTarget(ctx.cmd, points);
                for (int i = 0; i < of.Count; i++)
                {
                    Vector3 at = view.WorldToViewportPoint(of[i].at);
                    float half = Square * 0.25f / Mathf.Max(at.z, 0.5f), x = half * glass.m00, y = half * glass.m11;
                    of[i].square = Rect.MinMaxRect(at.x - x, at.y - y, at.x + x, at.y + y);
                    Blitter.BlitQuad(ctx.cmd, picture, new Vector4(2f * x * used.x, 2f * y * used.y, (at.x - x) * used.x, (at.y - y) * used.y),
                        new Vector4(1f / Across, 1f / Across, i % Across / (float)Across, i / Across / (float)Across), 0, true);
                }
                drawn = true;
            }
        }

        private readonly Eye _view = new Eye(), _lens = new Eye();
        private readonly Dictionary<Combatant, Soldier> _of = new Dictionary<Combatant, Soldier>();
        private readonly List<Soldier> _all = new List<Soldier>(24);
        private WeatherSystem _weather;
        private float _exposure, _sunLux, _nextCount, _logAt;
        private bool _lit, _made;
        // for Describe
        private int _shownCount, _litCount;
        private float _nearest, _nearestLux, _nearestBehind, _mostLux, _dark;
        private int _againstCount;
        private Squares _squares;
        private CustomPassVolume _volume;
        private Action<AsyncGPUReadbackRequest> _answer;
        private bool _waiting;
        private float _nextPeek;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_on = null; s_strength = null; s_instance = null; Hidden = false; s_found.Clear(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (s_instance != null || !Enabled || Strength <= 0f || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var go = new GameObject("[LR2 Soldier Rim]");
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<LR2SoldierRim>();
        }

        /// <summary>The kill replay shows copies: a body, and his gun beside it. They are forgotten when the copies are destroyed.</summary>
        public static void Copy(GameObject body, GameObject gun)
        {
            if (s_instance == null || body == null) return;
            var s = new Soldier { root = body.transform, gun = gun != null ? gun.transform : null, life = 1f };
            s_instance._all.Add(s);
        }

        /// <summary>The arms and the gun the replay's camera looks over: the copies carry the layer of the soldier they were made from.</summary>
        public static void OwnCopy(GameObject body, GameObject gun)
        {
            if (s_instance == null) return;
            if (body != null) Dress(body.transform, false);
            if (gun != null) Dress(gun.transform, false);
        }

        /// <summary>State in one line (checks and logs).</summary>
        public static string Describe()
        {
            if (s_instance == null) return $"soldier rim: {(Enabled ? "no graphics or strength 0" : "off")}";
            var r = s_instance;
            return FormattableString.Invariant($"soldier rim: strength {Strength:0.##}{(Hidden ? ", hidden" : "")}, night {WeatherSystem.Night:0.00} gives {r._dark:0.00}, exposure {r._exposure:0.000000}, sun {r._sunLux:0} lux, {r._litCount} of {r._shownCount} soldiers lit, {r._againstCount} before light, the nearest at {r._nearest:0.0} m with {r._nearestLux:0} lux, {r._nearestBehind:0.00} of what is round him is light, most {r._mostLux:0} lux");
        }

        private void LateUpdate()
        {
            float now = Time.unscaledTime, dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var weather = WeatherSystem.Instance;
            if (weather != _weather) { _weather = weather; Clear(); }      // another map, or the menu
            // Turing test with two cameras side by side: no place is behind a soldier for both, so it stays as it was
            _dark = weather == null || SideBySideView.Instance != null ? 0f
                : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(NightFrom, NightFull, WeatherSystem.Night));
            if (_dark <= 0f) { if (_lit) Off(); return; }
            var cam = LR2Math.CachedMainCamera();
            if (cam == null) return;
            _lit = true;
            _made = false;

            // the more sensitive of the two eyes counts: set from the wide view, a soldier in the lens could be far too bright
            var lens = Lens(cam);
            float seen = Mathf.Max(_view.Exposure(cam), _lens.Exposure(lens));
            if (seen <= 0f) { if (_exposure <= 0f) return; seen = _exposure; }
            // a view that turns to the dark is followed at once, one that turns to the light a little later: never too bright for a moment
            _exposure = seen >= _exposure || _exposure <= 0f ? seen : Mathf.Lerp(_exposure, seen, 1f - Mathf.Exp(-dt / 0.25f));

            var sun = weather.SunLight;
            if (sun == null) _sunLux = 1000f;
            else if (weather.LightningFlash < 0.02f || _sunLux <= 0f) _sunLux = sun.isActiveAndEnabled ? sun.intensity : 0f;
            Vector3 toSun = sun != null ? -sun.transform.forward : Vector3.up;

            if (now >= _nextCount || _of.Count != Combatant.All.Count) { _nextCount = now + 1f; Count(); }

            Vector3 eye = cam.transform.position, ahead = cam.transform.forward;
            ahead.y = 0f;
            _aim = LR2SightMirror.Raised;       // also the killer's sight in the kill replay
            for (int i = 0; i < _all.Count; i++)
            {
                Look(_all[i], now, dt, eye, ahead, toSun, i);
                if (_all[i].shown) _all[i].sight = Mathf.MoveTowards(_all[i].sight, lens != null && Within(lens, _all[i].at) ? 1f : LR2SightMirror.Through(eye, _all[i].at), dt / 0.12f);
                var c = _all[i].controller;
                if (_all[i].own && !LR2SightMirror.Plain && c != null && c.ActiveFirearm != null && _all[i].who.IsAlive) _aim = Mathf.Max(_aim, Mathf.Clamp01(c.ActiveFirearm.AdsEased));
            }
            if (!Hidden && weather.LightningFlash < 0.02f) Peek(cam, lens, now);

            _shownCount = _litCount = _againstCount = 0;
            _nearest = _mostLux = _nearestLux = 0f;
            _nearestBehind = -1f;
            for (int i = 0; i < _all.Count; i++)
            {
                var s = _all[i];
                float lux = s.shown ? Lux(s) : 0f;
                if (s.shown)
                {
                    _shownCount++;
                    if (lux > 0f) _litCount++;
                    if (s.against) _againstCount++;
                    if (_shownCount == 1 || s.far < _nearest) { _nearest = s.far; _nearestLux = lux; _nearestBehind = s.behind; }
                    _mostLux = Mathf.Max(_mostLux, lux);
                }
                Place(s, Hidden ? 0f : lux, toSun, sun);
            }
            if (_logAt <= 0f) _logAt = now + 2f;
            else if (now >= _logAt && _litCount > 0) { _logAt = float.MaxValue; Debug.Log("[LR2] " + Describe()); }      // one line for every match
        }

        /// <summary>How much light one soldier gets now.</summary>
        private float Lux(Soldier s)
        {
            float exposed = Mathf.Lerp(Close, Distant, Mathf.InverseLerp(Mathf.Log(CloseTo), Mathf.Log(DistantFrom), Mathf.Log(Mathf.Max(s.far, 0.1f))));
            float lux = Mathf.Min(exposed / (_exposure * s.returns), _sunLux * OverSun);
            // who stands close beside him stands in his light too: both together give what one would get
            float together = 1f;
            for (int i = 0; i < _all.Count; i++)
            {
                var o = _all[i];
                if (o != s && o.shown) together += o.life * o.open * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 1.6f, Vector3.Distance(o.at, s.at))));
            }
            lux *= 1f + (OnAds - 1f) * _aim * s.sight;
            lux *= _dark * Strength * s.life * s.open * Mathf.Lerp(1f, InTheSun, s.sun) * Mathf.InverseLerp(Reach, Reach * 0.85f, s.far) / together;
            return lux > 0.02f ? lux : 0f;
        }

        private void Look(Soldier s, float now, float dt, Vector3 eye, Vector3 ahead, Vector3 toSun, int number)
        {
            s.shown = false;
            if (s.root == null) return;
            bool own = s.who != null && (s.who.IsLocalPlayer || (s.controller != null && s.controller.IsViewedFirstPerson));
            if (own != s.own || now >= s.nextLook)
            {
                s.own = own;
                s.nextLook = now + 2f + number * 0.07f;       // guns, sights and suppressors come and go
                if (s.body == null) Find(s);
                if (s.body != null) s.returns = Returns(s.body.sharedMaterial);
                Dress(s.root, !own);
                if (s.gun != null) Dress(s.gun, !own);
            }
            bool living = s.who == null || s.who.IsAlive;
            s.life = Mathf.MoveTowards(s.life, living ? 1f : 0f, dt / (living ? 0.3f : 1.8f));
            // the kill replay switches the live bodies off while it shows their copies
            if (own || s.life <= 0f || s.body == null || !s.body.enabled || !s.body.gameObject.activeInHierarchy) return;
            s.at = s.middle != null ? s.middle.position : s.body.bounds.center;
            Vector3 way = s.at - eye;
            s.far = way.magnitude;
            if (s.far > Reach) return;
            way.y = 0f;
            s.way = (way.sqrMagnitude > 0.01f ? way : ahead.sqrMagnitude > 0.0001f ? ahead : Vector3.forward).normalized;
            s.shown = true;
            if (now >= s.nextRay)
            {
                s.nextRay = now + 0.25f + (number % 5) * 0.01f;
                s.sunny = !Physics.Raycast(s.at + Vector3.up * 0.3f, toSun, 120f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            }
            s.sun = Mathf.MoveTowards(s.sun, s.sunny ? 1f : 0f, dt / 0.4f);
            if (now > s.knownAt + 3f) s.against = false;        // off the screen for a while: as if never looked at
            s.open = Mathf.MoveTowards(s.open, s.against ? 0f : 1f, dt / 0.35f);
        }

        /// <summary>Eight times a second a look at what is round the soldiers on the screen: ask, draw, read back, judge (<see cref="Judge"/>).</summary>
        private void Peek(Camera cam, Camera lens, float now)
        {
            if (_squares == null)
            {
                _answer = Judge;
                _squares = new Squares { name = "LR2 behind the soldiers", enabled = false, targetColorBuffer = CustomPass.TargetBuffer.None, targetDepthBuffer = CustomPass.TargetBuffer.None };
                _squares.points = new RenderTexture(Points * Across, Points * Across, 0, GraphicsFormat.R32G32B32A32_SFloat) { name = "LR2 behind the soldiers", hideFlags = HideFlags.HideAndDontSave };
                _volume = gameObject.AddComponent<CustomPassVolume>();
                _volume.injectionPoint = CustomPassInjectionPoint.BeforePostProcess;
                _volume.customPasses.Add(_squares);
            }
            if (_squares.enabled && _squares.drawn)
            {
                _squares.enabled = _squares.drawn = false;
                _waiting = true;
                AsyncGPUReadback.Request(_squares.points, 0, _answer);
                return;
            }
            if (now < _nextPeek + ((_squares.enabled || _waiting) ? 1f : 0f)) return;      // an answer that does not come is given up
            _nextPeek = now + 0.12f;
            _waiting = false;
            _squares.of.Clear();
            for (int i = 0; i < _all.Count && _squares.of.Count < Across * Across; i++)
            {
                var s = _all[i];
                if (!s.shown) continue;
                // in a magnifying sight he is somewhere else in the picture: what was seen before the sight was raised stays
                if (lens != null && Within(lens, s.at)) { s.knownAt = now; continue; }
                if (Within(cam, s.at)) _squares.of.Add(s);
            }
            _squares.view = _volume.targetCamera = cam;
            _squares.enabled = _squares.of.Count > 0;
        }

        private static bool Within(Camera cam, Vector3 at)
        {
            Vector3 p = cam.WorldToViewportPoint(at);
            return p.z > 0.5f && p.x > 0f && p.x < 1f && p.y > 0f && p.y < 1f;
        }

        private void Judge(AsyncGPUReadbackRequest request)
        {
            if (!_waiting) return;
            _waiting = false;
            if (request.hasError) return;
            var points = request.GetData<Color>();
            for (int i = 0; i < _squares.of.Count; i++)
            {
                var s = _squares.of[i];
                int all = 0, light = 0;
                for (int y = 0; y < Points; y++)
                    for (int x = 0; x < Points; x++)
                    {
                        float u = (x + 0.5f) / Points, v = (y + 0.5f) / Points;     // row 0 is the lowest
                        if (Mathf.Abs(u - 0.5f) * Square < 0.55f && (v - 0.5f) * Square < 0.7f) continue;      // himself
                        float px = s.square.x + s.square.width * u, py = s.square.y + s.square.height * v;
                        if (px < 0f || px > 1f || py < 0f || py > 1f) continue;     // beside the screen
                        Color c = points[(i / Across * Points + y) * Points * Across + i % Across * Points + x];
                        all++;
                        if (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b > LightBehind) light++;
                    }
                if (all < 40) continue;
                s.behind = light / (float)all;
                s.knownAt = Time.unscaledTime;
                bool against = s.behind > (s.against ? 0.4f : 0.6f);
                s.looks = against == s.against ? 0 : s.looks + 1;
                // the flash of a gun is over by the next look. Lit is the safer state, so it comes back sooner than it goes
                if (s.looks >= (against ? 4 : 2)) { s.against = against; s.looks = 0; }
            }
        }

        private void Place(Soldier s, float lux, Vector3 toSun, Light sun)
        {
            if (lux <= 0f)
            {
                if (s.right != null && s.right.enabled) s.right.enabled = false;
                if (s.left != null && s.left.enabled) s.left.enabled = false;
                return;
            }
            if (s.right == null)
            {
                if (_made) return;      // one pair a frame
                _made = true;
                s.right = Make("right");
                s.left = Make("left");
            }
            toSun.y = 0f;
            // -1 with the sun on the left of the picture, 0 with it in front of or behind the camera, 1 on the right: no jump anywhere
            float side = toSun.sqrMagnitude > 0.0001f ? Mathf.Sin(Vector3.SignedAngle(s.way, toSun, Vector3.up) * Mathf.Deg2Rad) : 0f;
            Place(s.right, s, Aside, Above + AboveLean * side, lux * (Share + ShareLean * side), sun);
            Place(s.left, s, -Aside, Above - AboveLean * side, lux * (Share - ShareLean * side), sun);
        }

        private static void Place(Light l, Soldier s, float aside, float above, float lux, Light sun)
        {
            float up = above * Mathf.Deg2Rad;
            Vector3 to = Quaternion.AngleAxis(aside, Vector3.up) * s.way * Mathf.Cos(up) + Vector3.up * Mathf.Sin(up);
            l.transform.SetPositionAndRotation(s.at + to * (Deep * 0.5f), Quaternion.LookRotation(-to, Vector3.up));
            if (sun != null)
            {
                l.color = sun.color;
                l.useColorTemperature = sun.useColorTemperature;
                if (sun.useColorTemperature) l.colorTemperature = sun.colorTemperature;
            }
            l.intensity = lux;
            if (!l.enabled) l.enabled = true;
        }

        /// <summary>A box of parallel light (lux, the same everywhere in the box) for the soldiers' layer alone.</summary>
        private Light Make(string side)
        {
            var go = new GameObject("Soldier Rim " + side);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Box;
            l.shadows = LightShadows.None;
            l.lightUnit = LightUnit.Lux;
            l.intensity = 0f;
            l.enabled = false;
            var data = go.AddComponent<HDAdditionalLightData>();
            data.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)Bit;
            data.applyRangeAttenuation = false; // or a box gets darker along its depth: 0.88 at the soldier, 0.5 at his side of the camera
            data.affectsVolumetric = false;
            data.includeForRayTracing = false;
            data.includeForPathTracing = false;
            l.areaSize = new Vector2(Wide, Wide);
            l.range = Deep;
            data.UpdateAllLightValues();        // the bounds HDRP finds the box by
            return l;
        }

        /// <summary>The lens of a magnifying sight that is open now: a second camera beside the first that looks the same way.</summary>
        private static Camera Lens(Camera main)
        {
            int n = Camera.allCamerasCount;
            if (n < 2) return null;
            if (s_cameras.Length < n) s_cameras = new Camera[n + 4];
            n = Camera.GetAllCameras(s_cameras);
            var m = main.transform;
            Camera lens = null;
            for (int i = 0; i < n; i++)
            {
                var c = s_cameras[i];
                s_cameras[i] = null;
                if (lens != null || c == null || c == main || c.targetTexture == null) continue;
                var t = c.transform;
                if ((t.position - m.position).sqrMagnitude < 1f && Vector3.Dot(t.forward, m.forward) > 0.9f) lens = c;
            }
            return lens;
        }

        // the soldiers of the match; copies come through Copy
        private void Count()
        {
            for (int i = _all.Count - 1; i >= 0; i--)
            {
                var s = _all[i];
                if (s.root != null && (s.who == null || s.who.isActiveAndEnabled)) continue;
                Forget(s);
                _all.RemoveAt(i);
            }
            _of.Clear();
            for (int i = 0; i < _all.Count; i++) if (_all[i].who != null) _of[_all[i].who] = _all[i];
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || _of.ContainsKey(c)) continue;
                var s = new Soldier { who = c, controller = c.GetComponent<SoldierController>(), root = c.transform, life = c.IsAlive ? 1f : 0f, nextLook = Time.unscaledTime + _all.Count * 0.03f };
                _of[c] = s;
                _all.Add(s);
            }
        }

        private static void Find(Soldier s)
        {
            int most = 0;
            foreach (var r in s.root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!r.enabled || r.sharedMesh == null || r.sharedMesh.vertexCount <= most || r.GetComponentInParent<LR2Item>() != null) continue;
                most = r.sharedMesh.vertexCount;
                s.body = r;
            }
            if (s.body == null) return;
            s.middle = s.body.rootBone;
            foreach (var bone in s.body.bones)
                if (bone != null && (bone.name.EndsWith("Spine1", StringComparison.Ordinal) || bone.name == "Chest")) { s.middle = bone; break; }
        }

        private static float Returns(Material uniform)
        {
            if (uniform == null) return Sheen + Green;
            float cloth = uniform.name.IndexOf("Enemy", StringComparison.OrdinalIgnoreCase) >= 0 ? Tan : Green;
            if (uniform.HasProperty(BaseColorId))       // the third and fourth team wear a tint of one of the two
            {
                Color c = uniform.GetColor(BaseColorId).linear;
                cloth *= 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            }
            return Sheen + cloth;
        }

        private static void Dress(Transform root, bool on)
        {
            root.GetComponentsInChildren(true, s_found);
            foreach (var r in s_found)
            {
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                uint has = r.renderingLayerMask, want = on ? has | Bit : has & ~Bit;
                if (has != want) r.renderingLayerMask = want;
            }
            s_found.Clear();
        }

        private void Off()
        {
            _lit = false;
            _exposure = _sunLux = 0f;
            _shownCount = _litCount = _againstCount = 0;
            _nearest = _nearestLux = _mostLux = 0f;
            _nearestBehind = -1f;
            _waiting = false;
            if (_squares != null) { _squares.enabled = _squares.drawn = false; _squares.of.Clear(); }
            foreach (var s in _all)
            {
                if (s.right != null) s.right.enabled = false;
                if (s.left != null) s.left.enabled = false;
            }
        }

        private void OnDestroy()
        {
            if (_squares == null || _squares.points == null) return;
            _squares.points.Release();
            Destroy(_squares.points);
        }

        private void Clear()
        {
            Off();
            foreach (var s in _all) Forget(s);
            _all.Clear();
            _of.Clear();
            _nextCount = _logAt = 0f;
        }

        private static void Forget(Soldier s)
        {
            if (s.right != null) Destroy(s.right.gameObject);
            if (s.left != null) Destroy(s.left.gameObject);
            s.right = s.left = null;
        }
    }
}

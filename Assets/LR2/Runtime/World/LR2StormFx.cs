using System;
using LR2.Audio;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B281: what a thunderstorm shows and sounds like. Flashes that sit inside the clouds and flicker like a strobe, a few bolts that
    /// come down on the map with a short light of their own, and thunder that arrives late when the flash was far away.
    /// The weather system owns it and asks it in every frame; it draws no number from UnityEngine.Random (own hash sequence), adds
    /// no collider, and does not exist in automated runs without the new look. Bolts are for the eye only: nobody is hurt.
    /// </summary>
    internal sealed partial class LR2StormFx
    {
        public const string OffFlag = "-lr2NoStormFx";
        public const string SoftFlag = "-lr2SoftStorm";
        /// <summary>B420 (owner, 12-28: "dark thunder scenes", "HDR ultra extreme"): a brighter bolt that strikes again and again with
        /// dark between, throws its shadows from a new side each time and lights the cloud from inside. <c>-lr2OldStorm</c>: as before.</summary>
        public static bool War => s_war ??= !LR2.Core.LR2RunFlags.HasFlag("-lr2OldStorm") && !LR2.Core.LR2RunFlags.HasFlag(SoftFlag);
        private static bool? s_war;
        private const string ObjectName = "Storm FX";
        private const int Glows = 6, Branches = 32, MainPoints = 129, BranchPoints = 33;
        private const float SoundSpeed = 343f;
        /// <summary>B289: strikes nearer than this get the close recordings, the rest the far ones.</summary>
        private const float NearThunder = 90f;

        /// <summary>0..1 and a little above: what the sun and the sky add in this frame.</summary>
        public float Flash { get; private set; }
        /// <summary>A bolt stands in the picture: its long bright channel would make the lens draw a ladder of streaks.</summary>
        public static bool BoltShowing { get; private set; }
        public int CloudFlashes { get; private set; }
        public int Strikes { get; private set; }
        public Vector3 LastStrikePoint { get; private set; }
        /// <summary>Picture runs: the running flash or bolt stays at its peak until this time.</summary>
        public float HoldUntil { get; private set; }
        private float _holdFrom;

        /// <summary>Picture runs: what starts from now on stays at its peak for this long.</summary>
        public void Hold(float seconds) { _holdFrom = Time.time - 0.0001f; HoldUntil = seconds > 0f ? Time.time + seconds : 0f; }

        /// <summary>Picture runs: nothing new by itself for this long.</summary>
        public void Quiet(float seconds)
        {
            _nextCloud = Mathf.Max(_nextCloud, Time.time + seconds);
            if (_nextStrike >= 0f) _nextStrike = Mathf.Max(_nextStrike, Time.time + seconds);
        }

        private readonly WeatherSystem _weather;
        private readonly bool _soft;
        private readonly float _glowGain, _boltGain, _lightGain, _flashEv;
        private float _strikeNear, _dim;

        /// <summary>
        /// B289 (user 12-18: "lighting should be extremely bright, with intense HDR flash when it hits"): stops of exposure the
        /// strike adds to the whole view. Up to +2.6 at the return stroke of a strike close by under the open sky (the picture
        /// burns out, and on an HDR screen the bolt and the lit ground go to the top of its range); less far off and under a
        /// roof. After it the view is up to 0.55 of a stop darker and comes back within about two seconds, as a camera does that
        /// closed down for the flash. Read by <see cref="LR2LookDirector"/>. <c>-lr2StormFlashEv</c> sets the size (0 = off).
        /// </summary>
        public static float ViewExposure { get; private set; }
        private const float DimEv = 0.55f, DimSeconds = 0.9f;
        private GameObject _root;
        private Texture2D _glowTex, _boltTex, _haloTex;
        private LineRenderer _halo;
        private Material _haloMat;
        private Mesh _quad;
        private readonly Transform[] _glowT = new Transform[Glows];
        private readonly Material[] _glowM = new Material[Glows];
        private readonly Renderer[] _glowR = new Renderer[Glows];
        private readonly Vector3[] _glowDir = new Vector3[Glows];     // sky direction, or a place in the world when _glowWorld is set
        private readonly bool[] _glowWorld = new bool[Glows];
        private readonly float[] _glowSize = new float[Glows];        // tangent of the half angle, or metres for a place in the world
        private readonly float[] _glowPeak = new float[Glows];
        private readonly float[] _glowAt = new float[Glows];          // time of the pulse
        private readonly float[] _glowTau = new float[Glows];
        private LineRenderer _main;
        private readonly LineRenderer[] _branch = new LineRenderer[Branches];
        private Material _mainMat, _branchMat;
        private readonly Vector3[] _mainPts = new Vector3[MainPoints];
        private readonly Vector3[][] _branchPts = new Vector3[Branches][];
        private readonly float[] _branchWidth = new float[Branches];
        private readonly bool[] _branchCrawl = new bool[Branches];     // B289: an arm of the web under the cloud base
        private Material _crawlMat;
        private float _crawlWidth = 4f;
        private int _branchCount;
        private Light _light;
        private AudioClip _crack;

        // one cloud flash: a short row of pulses
        private readonly float[] _pulseAt = new float[8];
        private readonly float[] _pulsePeak = new float[8];
        private int _pulses, _pulseNext;
        private Vector3 _cloudDir;
        private float _cloudSize, _cloudScene;

        // one bolt
        private bool _boltOn;
        private float _boltStart, _boltLeader, _boltEnd;
        private readonly float[] _strokeAt = new float[5];
        private readonly float[] _strokePeak = new float[5];
        private int _strokes;
        private float _boltWidth;

        private float _nextCloud = -1f, _nextStrike = -1f;
        private uint _seq = 281001u;

        public static LR2StormFx Create(WeatherSystem weather)
        {
            if (weather == null || LR2.Core.LR2RunFlags.HasFlag(OffFlag)) return null;
            var shader = Shader.Find("LR2/ParticleUnlit");
            if (shader == null) return null;
            var s = new LR2StormFx(weather);
            s.Build(shader);
            return s;
        }

        private LR2StormFx(WeatherSystem weather)
        {
            _weather = weather;
            _soft = LR2.Core.LR2RunFlags.HasFlag(SoftFlag) || PlayerPrefs.GetInt("lr2.softStorm", 0) != 0;
            _glowGain = LR2.Core.LR2RunFlags.Number("-lr2StormGlow", 1f);
            _boltGain = LR2.Core.LR2RunFlags.Number("-lr2StormBolt", 1f);
            _lightGain = LR2.Core.LR2RunFlags.Number("-lr2StormLight", 1f);
            _flashEv = Mathf.Clamp(LR2.Core.LR2RunFlags.Number("-lr2StormFlashEv", 2.6f), 0f, 5f);
            ViewExposure = 0f;
            BoltShowing = false;
        }

        private float Next()
        {
            uint h = _seq++ * 0x9e3779b9u;
            h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; h *= 0x297a2d39u; h ^= h >> 15;
            return (h >> 8) * (1f / 16777216f);
        }

        private float Range(float a, float b) => a + (b - a) * Next();

        // ------------------------------------------------------------------------------------------------ building

        private void Build(Shader shader)
        {
            _root = new GameObject(ObjectName);
            _glowTex = GlowTexture();
            _boltTex = BoltTexture();
            _haloTex = BoltTexture(true);
            _quad = new Mesh { name = "Storm Quad" };
            _quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            _quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            _quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _quad.bounds = new Bounds(Vector3.zero, Vector3.one);
            for (int i = 0; i < Glows; i++)
            {
                var go = new GameObject("Cloud Flash " + i);
                go.transform.SetParent(_root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = _quad;
                var r = go.AddComponent<MeshRenderer>();
                _glowM[i] = Additive(shader, _glowTex, 2901);
                r.sharedMaterial = _glowM[i];
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.enabled = false;
                _glowT[i] = go.transform;
                _glowR[i] = r;
                _glowAt[i] = -99f;
            }
            _mainMat = Additive(shader, _boltTex, 2905);
            _branchMat = Additive(shader, _boltTex, 2904);
            _crawlMat = Additive(shader, _boltTex, 2904);
            _haloMat = Additive(shader, _haloTex, 2903);
            _halo = Line("Bolt Glow", _haloMat);        // the air around the channel glows; does not wait for the bloom
            _main = Line("Bolt", _mainMat);
            for (int i = 0; i < Branches; i++)
            {
                _branch[i] = Line("Bolt Branch " + i, _branchMat);
                _branchPts[i] = new Vector3[BranchPoints];
            }
            // top of the main channel hidden in the cloud, branches thin out toward their ends
            var gMain = new Gradient();
            gMain.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 1f) });
            _main.colorGradient = gMain;
            _halo.colorGradient = gMain;
            var gBranch = new Gradient();
            gBranch.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0f, 1f) });
            for (int i = 0; i < Branches; i++) _branch[i].colorGradient = gBranch;

            var lightGo = new GameObject("Bolt Light");
            lightGo.transform.SetParent(_root.transform, false);
            _light = lightGo.AddComponent<Light>();
            _light.type = LightType.Spot;
            _light.spotAngle = BoltAngle;
            _light.innerSpotAngle = BoltInner;
            _light.color = new Color(0.78f, 0.86f, 1f);
            _light.range = 260f;
            // from above and with shadows: a roof stops it, so no room lights up through its ceiling (B257)
            _light.shadows = LightShadows.Hard;
            _light.lightUnit = LightUnit.Candela;
            _light.intensity = 0f;
            var hd = lightGo.AddComponent<HDAdditionalLightData>();
            hd.EnableShadows(true);
            hd.SetShadowResolution(1024);
            hd.volumetricDimmer = 0.25f;
            _light.enabled = false;
            BuildFlicker(shader);
            _crack = CrackClip();
        }

        private static Material Additive(Shader shader, Texture tex, int queue)
        {
            var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            m.SetTexture("_MainTex", tex);
            m.SetColor("_Color", new Color(0.66f, 0.76f, 1f, 1f));
            m.SetFloat("_Intensity", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.renderQueue = queue;
            return m;
        }

        private LineRenderer Line(string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.alignment = LineAlignment.View;
            lr.textureMode = LineTextureMode.Stretch;
            lr.numCornerVertices = 0;
            lr.numCapVertices = 0;
            lr.sharedMaterial = mat;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.positionCount = 0;
            lr.enabled = false;
            return lr;
        }

        /// <summary>A storm cloud with a light behind it: bright in the gaps, lit faces of the billows, dark creases between them, thick
        /// parts that hide the light, and a rim that wanders off to nothing. No disc, no ring, no lamp to be seen.</summary>
        private static Texture2D GlowTexture()
        {
            const int s = 256;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "Storm Glow" };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s * 2f - 1f, v = (y + 0.5f) / s * 2f - 1f;
                    float n1 = Mathf.PerlinNoise(u * 1.6f + 11.3f, v * 1.6f + 4.1f);
                    float n2 = Mathf.PerlinNoise(u * 3.7f + 2.7f, v * 3.7f + 9.9f);
                    float n3 = Mathf.PerlinNoise(u * 8.1f + 6.2f, v * 8.1f + 1.4f);
                    float n4 = Mathf.PerlinNoise(u * 17f + 3.3f, v * 17f + 7.7f);
                    float r = Mathf.Sqrt(u * u + v * v) * (0.95f + 0.55f * n1 + 0.25f * n2);
                    float fall = Mathf.Pow(Mathf.Clamp01(1f - r), 2.4f);
                    float billow = 0.50f * Mathf.Abs(2f * n2 - 1f) + 0.32f * Mathf.Abs(2f * n3 - 1f) + 0.18f * Mathf.Abs(2f * n4 - 1f);
                    float lump = Mathf.SmoothStep(0.06f, 0.42f, billow);                               // dark in the creases, lit on the faces
                    float thick = Mathf.SmoothStep(0.36f, 0.70f, 0.50f * n1 + 0.32f * n2 + 0.18f * n3);  // thick cloud hides the light
                    float a = fall * (1f - 0.85f * thick) * (0.30f + 0.70f * lump) * 1.9f;
                    float core = Mathf.Exp(-r * r * 7f) * 0.55f * (1f - thick) * (0.5f + 0.5f * lump);
                    byte b = (byte)Mathf.RoundToInt(Mathf.Clamp01(a + core) * 255f);
                    px[y * s + x] = new Color32(255, 255, 255, b);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Across the channel: a thin hot core in a soft sleeve.</summary>
        private static Texture2D BoltTexture(bool halo = false)
        {
            const int h = 32;
            var tex = new Texture2D(2, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Storm Bolt" };
            var px = new Color32[2 * h];
            for (int y = 0; y < h; y++)
            {
                float v = Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                float a = halo ? Mathf.Exp(-v * v * 3.5f) * (1f - v) * (1f - v)
                               : Mathf.Clamp01(Mathf.Exp(-v * v * 30f) + 0.35f * Mathf.Exp(-v * v * 4f) * (1f - v));
                byte b = (byte)Mathf.RoundToInt(a * 255f);
                px[y * 2] = px[y * 2 + 1] = new Color32(255, 255, 255, b);
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>The thunder of a bolt that came down close by: a tearing crack, a heavy blow, a short roll. Fixed seed.</summary>
        private static AudioClip CrackClip()
        {
            const int sr = 44100;
            const float dur = 3.4f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            var rng = new System.Random(2811);
            float lp = 0f, lpSub = 0f, hold = 1f, peak = 0f;
            int holdLeft = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.30f * (w - lp);
                lpSub += 0.008f * (w - lpSub);
                if (holdLeft-- <= 0) { hold = 0.25f + 0.75f * (float)rng.NextDouble(); holdLeft = 260 + rng.Next(420); }   // 6 to 15 ms steps: the tearing
                float tear = (w - lp) * hold * Mathf.Exp(-t * 7.5f) * Mathf.Clamp01(t / 0.002f);
                float blow = Mathf.Sin(2f * Mathf.PI * (52f - 14f * Mathf.Min(t, 1f)) * t) * Mathf.Exp(-t * 3.2f) * Mathf.Clamp01(t / 0.012f);
                float roll = lpSub * 7f * Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * 1.15f) * (1f + 0.3f * Mathf.Sin(t * 11f));
                float v = tear * 1.1f + blow * 0.85f + roll;
                v *= Mathf.Clamp01((dur - t) / 0.25f);
                data[i] = v;
                peak = Mathf.Max(peak, Mathf.Abs(v));
            }
            float gain = peak > 1e-4f ? 0.92f / peak : 1f;
            for (int i = 0; i < n; i++) data[i] *= gain;
            var clip = AudioClip.Create("ProceduralThunderCrack", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ------------------------------------------------------------------------------------------------ every frame

        /// <summary><paramref name="storm"/> is the share of the thunderstorm in the weather, 0..1. Called once per frame by the weather.</summary>
        public void Tick(float storm, Camera cam)
        {
            if (_root == null) return;
            float now = Time.time;
            // B289: what the strike does when its crack arrives, and where the bolt meets the ground
            if (_arriveAt >= 0f && now >= _arriveAt) { _arriveAt = -1f; Arrive(_arriveDist); }
            if (_groundAt >= 0f && now >= _groundAt) { _groundAt = -1f; if (_groundIsTop) TopHit(_groundPoint); else GroundHit(_groundPoint); }
            TickScorch(now);
            if (storm <= 0.06f || cam == null)
            {
                _nextCloud = _nextStrike = -1f;
            }
            else
            {
                if (_nextCloud < 0f) _nextCloud = now + Range(1.5f, 5f);
                if (now >= _nextCloud)
                {
                    _nextCloud = now + Mathf.Lerp(10f, 2.4f, storm) * Range(0.45f, 1.5f) * (_soft ? 1.8f : 1f);
                    CloudFlash(cam, storm, null);
                }
                // B289 (user 12-18: "I need lightning strikes on the groud, during the strom"): from the middle of the storm on, a
                // strike every 7 to 18 s (B281: 16 to 38 s and only over 0.8, so a match saw a handful)
                if (storm < 0.55f || WeatherSystem.StrikesFromLog) _nextStrike = -1f;
                else
                {
                    if (_nextStrike < 0f) _nextStrike = now + Range(3f, 9f);
                    if (now >= _nextStrike)
                    {
                        _nextStrike = now + (War ? Range(4.5f, 11f) : Range(7f, 18f)) * (_soft ? 1.8f : 1f);
                        if (!Strike(cam)) CloudFlash(cam, storm, null);
                    }
                }
            }
            float bolt = DrawBolt(cam, now);
            Flash = Mathf.Max(Mathf.Max(DrawCloud(cam, now), DrawFlicker(cam)), bolt);
            // the flash in the eye: up at once with every stroke, and the view stays closed down a moment after it
            float seen = bolt * _strikeNear * (LR2Audio.ListenerIndoors ? 0.35f : 1f);
            _dim = Mathf.Max(_dim * Mathf.Exp(-Time.deltaTime / DimSeconds), seen);
            ViewExposure = _dim < 0.004f ? 0f : _flashEv * seen - DimEv * (_dim - seen) * Mathf.Clamp01(_flashEv);
        }

        private float Pulse(float now, float at, float tau)
        {
            if (now < at) return 0f;
            if (now < HoldUntil && at >= _holdFrom) return 1f;
            return Mathf.Exp(-(now - at) / tau);
        }

        // ------------------------------------------------------------------------------------------------ flashes in the clouds

        /// <summary>A flash inside the clouds. <paramref name="toward"/>: a direction for picture runs, null for a place of its own.</summary>
        public void CloudFlash(Camera cam, float storm, Vector3? toward, float far = 0f)
        {
            if (cam == null || _root == null) return;
            // far off and low over the horizon while the storm is still coming, overhead once it is here
            float near = Mathf.Clamp01((storm - 0.25f) / 0.6f);
            Vector3 dir;
            if (toward.HasValue) dir = toward.Value.normalized;
            else
            {
                float az = near < 0.5f ? 232f + Range(-55f, 55f) : Range(0f, 360f);
                float el = Mathf.Lerp(Range(7f, 16f), Range(18f, 70f), near);
                dir = Quaternion.Euler(-el, az, 0f) * Vector3.forward;
            }
            float metres = Mathf.Lerp(Range(3500f, 8000f), Range(500f, 2600f), near);
            if (far > 0f) metres = far;
            _cloudDir = dir;
            _cloudSize = Mathf.Lerp(Range(0.10f, 0.16f), Range(0.22f, 0.40f), near);
            _cloudScene = Mathf.Lerp(0.10f, 0.42f, near) * Range(0.6f, 1f);
            _pulses = _soft ? 1 : 3 + (int)(Next() * 4.99f);
            float t = Time.time;
            for (int i = 0; i < _pulses; i++)
            {
                _pulseAt[i] = t;
                _pulsePeak[i] = i == 0 ? 1f : Range(0.35f, 1f);
                t += Range(0.05f, 0.15f);
            }
            _pulseNext = 0;
            CloudFlashes++;
            LR2HoleLight.Sky(dir, Mathf.Lerp(0.15f, 0.8f, near), 0.3f);      // B424: through the holes too
            Thunder(metres, false, Vector3.zero);
        }

        private float DrawCloud(Camera cam, float now)
        {
            // each pulse lights another lump of the cloud, so the light jumps about inside it
            while (_pulseNext < _pulses && now >= _pulseAt[_pulseNext])
            {
                int g = _pulseNext % (Glows - 2);          // the last two belong to the bolt
                Vector3 side = Vector3.Cross(_cloudDir, Vector3.up);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                side.Normalize();
                Vector3 up = Vector3.Cross(side, _cloudDir);
                float off = _pulseNext == 0 ? 0f : _cloudSize * 0.8f;
                _glowDir[g] = (_cloudDir + side * Range(-off, off) + up * Range(-off, off) * 0.6f).normalized;
                _glowWorld[g] = false;
                _glowSize[g] = _cloudSize * Range(0.7f, 1.25f);
                _glowPeak[g] = _pulsePeak[_pulseNext] * (_soft ? 0.5f : 1f);
                _glowAt[g] = _pulseAt[_pulseNext];
                _glowTau[g] = _soft ? 0.35f : Range(0.035f, 0.075f);
                _roll[g] = Range(-25f, 25f) + (Next() < 0.5f ? 180f : 0f);
                _pulseNext++;
            }
            float scene = 0f;
            for (int g = 0; g < Glows; g++)
            {
                float k = _glowPeak[g] * Pulse(now, _glowAt[g], _glowTau[g]);
                bool on = k > 0.004f && cam != null;
                if (_glowR[g].enabled != on) _glowR[g].enabled = on;
                if (!on) continue;
                Vector3 camPos = cam.transform.position;
                if (_glowWorld[g])
                {
                    _glowT[g].position = _glowDir[g];
                    _glowT[g].rotation = Quaternion.LookRotation(_glowDir[g] - camPos, Vector3.up) * Quaternion.Euler(0f, 0f, _roll[g]);
                    _glowT[g].localScale = Vector3.one * _glowSize[g];
                    _glowM[g].SetFloat("_Intensity", 2.5f * k * _glowGain);
                }
                else
                {
                    float d = Mathf.Min(cam.farClipPlane * 0.8f, 1400f);
                    _glowT[g].position = camPos + _glowDir[g] * d;
                    _glowT[g].rotation = Quaternion.LookRotation(_glowDir[g], Vector3.up) * Quaternion.Euler(0f, 0f, _roll[g]);
                    float w = 2f * d * _glowSize[g];
                    _glowT[g].localScale = new Vector3(w * 1.55f, w, 1f);            // a lit cloud is wider than high
                    // low over the horizon the rain and the fog take most of it
                    float low = Mathf.SmoothStep(0.25f, 1f, Mathf.InverseLerp(0.05f, 0.5f, _glowDir[g].y));
                    _glowM[g].SetFloat("_Intensity", 1.6f * k * low * _glowGain);
                    scene = Mathf.Max(scene, k * _cloudScene);
                }
            }
            return scene;
        }

        private readonly float[] _roll = new float[Glows];

        // ------------------------------------------------------------------------------------------------ bolts

        /// <summary>A bolt on the map near the view. False when no place was found (nothing solid under the sky there).</summary>
        public bool Strike(Camera cam)
        {
            if (cam == null || _root == null) return false;
            Vector3 camPos = cam.transform.position;
            float yaw = cam.transform.eulerAngles.y;
            bool found = false;
            Vector3 best = default;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < 28; i++)
            {
                // mostly where the player looks, so they are seen; tall things draw it. The maps are small: most tries are close,
                // and when the front holds nothing the tries go all around.
                float az = (i % 4 == 3 || i >= 16 ? Range(0f, 360f) : yaw + Range(-65f, 65f)) * Mathf.Deg2Rad;
                float u = Next();
                float dist = 18f + 130f * u * u;
                Vector3 from = new Vector3(camPos.x + Mathf.Sin(az) * dist, camPos.y + 320f, camPos.z + Mathf.Cos(az) * dist);
                if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 700f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                // a wall nobody can see must not catch it: what has a picture comes first
                bool seen = hit.collider.GetComponent<Renderer>() != null || hit.collider.GetComponentInParent<Renderer>() != null;
                float score = hit.point.y * 1.5f + Range(0f, 8f) + (seen ? 1000f : 0f);
                if (score > bestScore) { bestScore = score; best = hit.point; found = true; }
            }
            if (!found) return false;
            StrikeAt(cam, best);
            return true;
        }

        /// <summary>How long the leader feels its way down before the first stroke.</summary>
        public const float Leader = 0.12f;

        /// <summary>12-22, the storm cell of <see cref="LR2LevoStrike"/>: a flash in the clouds over there and its thunder, so many metres away.</summary>
        public void Thunderhead(Camera cam, Vector3 toward, float metres)
        {
            if (cam == null || _root == null) return;
            float near = Mathf.InverseLerp(2600f, 230f, metres);
            toward.y = 0f;
            CloudFlash(cam, Mathf.Lerp(0.3f, 0.7f, near), toward.normalized + Vector3.up * Mathf.Lerp(0.16f, 0.5f, near), metres);
        }

        /// <summary>A bolt on this place. <paramref name="aimed"/>: the one that hits the top of something large (12-22): the bolt and its light as
        /// always with one or two return strokes, sparks there, but no glow in the air round the place, nothing in the exposure
        /// of the view, no mark on the ground and no rain of its own.</summary>
        public void StrikeAt(Camera cam, Vector3 point, bool aimed = false)
        {
            if (cam == null || _root == null) return;
            _groundIsTop = aimed;
            float az = Range(0f, 360f) * Mathf.Deg2Rad, lean = Range(40f, 120f);
            float height = Mathf.Min(Range(170f, 260f), cam.farClipPlane * 0.6f);
            Vector3 top = point + new Vector3(Mathf.Sin(az) * lean, height, Mathf.Cos(az) * lean);
            bool fine = LR2LightLook.Bolt;
            Jag(_mainPts, top, point, fine ? 0.21f : 0.11f);
            if (fine) Crackle(_mainPts, Mathf.Clamp(Vector3.Distance(cam.transform.position, point) * 0.012f, 0.3f, 1.4f));
            // B289 (user 12-18 00:43 "More dramatic, spiderwebb ish"): a web, not a few twigs. Forks leave the channel and forks
            // leave the forks; under the cloud base the discharge crawls out sideways in long branching arms ("spider lightning"),
            // lit again by every stroke.
            int n = 0;
            int forks = _soft ? 2 : 6 + (int)(Next() * 3.99f);
            for (int b = 0; b < forks && n < Branches - 12; b++)
            {
                // most forks low on the channel, where a player looking level sees them (at 30 to 100 m only the lowest 10 to 40 m
                // of the channel are in the picture)
                int at = (int)Mathf.Lerp(MainPoints * 0.3f, MainPoints * 0.93f, Mathf.Sqrt((b + Next()) / forks));
                Vector3 a = _mainPts[at];
                Vector3 down = (_mainPts[Mathf.Min(at + 6, MainPoints - 1)] - a).normalized;
                float baz = Range(0f, 360f) * Mathf.Deg2Rad;
                Vector3 outward = new Vector3(Mathf.Sin(baz), 0f, Mathf.Cos(baz));
                Vector3 dir = (fine ? Vector3.down + outward * Range(0.3f, 0.9f) : down + outward * Range(0.7f, 1.5f)).normalized;
                float len = Mathf.Max(10f, (a.y - point.y) * Range(0.35f, 0.8f));
                int parent = n;
                AddBranch(ref n, a, a + dir * len, fine ? 0.22f : 0.13f, 0.42f, false);
                int subs = _soft ? 0 : (int)(Next() * 2.99f);
                for (int s = 0; s < subs && n < Branches - 12; s++)
                {
                    int sat = (int)Range(BranchPoints * 0.2f, BranchPoints * 0.65f);
                    Vector3 sa = _branchPts[parent][sat];
                    Vector3 along = (_branchPts[parent][Mathf.Min(sat + 4, BranchPoints - 1)] - sa).normalized;
                    Vector3 side = new Vector3(Range(-1f, 1f), Range(-0.7f, 0.1f), Range(-1f, 1f));
                    if (fine) side.y = Range(-1.4f, -0.4f);
                    AddBranch(ref n, sa, sa + (along + side * 0.9f).normalized * len * Range(0.25f, 0.5f), fine ? 0.24f : 0.16f, 0.26f, false);
                }
            }
            // the arms run along the cloud deck far off in the direction of the bolt, 10 to 22 degrees over the horizon, where
            // the player sees them; seen from the ground, spider lightning spreads across the sky like this
            Vector3 camPos = cam.transform.position;
            Vector3 toBolt = point - camPos;
            float skyR = Mathf.Min(cam.farClipPlane * 0.8f, 1400f);
            float webAz = Mathf.Atan2(toBolt.x, toBolt.z) + Range(-0.4f, 0.4f), webEl = Range(10f, 22f) * Mathf.Deg2Rad;
            Vector3 c0 = camPos + SkyDir(webAz, webEl) * skyR;
            _crawlWidth = skyR * 0.005f;
            // near by, the sky web hung in the picture as a white spider of its own; far off it leaves from the top of the channel
            bool nearBy = fine && Vector3.Distance(camPos, point) < 150f;
            if (fine) c0 = _mainPts[0];
            int arms = nearBy ? 0 : _soft ? 1 : 4 + (int)(Next() * 3.99f);
            float armPhase = Range(0f, Mathf.PI * 2f);
            for (int c = 0; c < arms && n < Branches; c++)
            {
                float phi = armPhase + (c + Range(-0.3f, 0.3f)) / arms * Mathf.PI * 2f;
                float span = Range(10f, 30f) * Mathf.Deg2Rad;
                float el = Mathf.Clamp(webEl + Mathf.Sin(phi) * span * 0.3f, 4f * Mathf.Deg2Rad, 40f * Mathf.Deg2Rad);
                Vector3 end = camPos + SkyDir(webAz + Mathf.Cos(phi) * span, el) * skyR;
                int arm = n;
                AddBranch(ref n, c0, end, 0.16f, 0.6f, true);
                float armLen = Vector3.Distance(c0, end);
                int twigs = _soft ? 0 : 1 + (int)(Next() * 2.99f);
                for (int s = 0; s < twigs && n < Branches; s++)
                {
                    int sat = (int)Range(BranchPoints * 0.2f, BranchPoints * 0.75f);
                    Vector3 sa = _branchPts[arm][sat];
                    Vector3 along = (_branchPts[arm][Mathf.Min(sat + 4, BranchPoints - 1)] - sa).normalized;
                    Vector3 side = Vector3.Cross(along, (sa - camPos).normalized).normalized;   // across the arm, on the deck
                    float turn = (Next() < 0.5f ? -1f : 1f) * Range(0.5f, 1.1f);
                    Vector3 tdir = (along * Mathf.Cos(turn) + side * Mathf.Sin(turn)).normalized;
                    AddBranch(ref n, sa, sa + tdir * armLen * Range(0.3f, 0.6f), 0.2f, 0.38f, true);
                }
            }
            _branchCount = n;
            float dist = Vector3.Distance(cam.transform.position, point);
            _strikeNear = aimed ? 0f : Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(150f, 30f, dist));
            _boltWidth = fine ? Mathf.Clamp(dist * 0.0055f, 0.22f, 1.5f) : Mathf.Clamp(dist * 0.011f, 0.5f, 3f);
            float now = Time.time;
            _boltStart = now;
            _boltLeader = _soft ? 0.05f : Leader;   // B289: long enough to see the web feel its way down
            _strokes = _soft ? 1 : War ? 3 + (int)(Next() * (aimed ? 1f : 2.99f)) : 2 + (int)(Next() * (aimed ? 1.99f : 2.99f));
            float t = now + _boltLeader;
            for (int i = 0; i < _strokes; i++)
            {
                _strokeAt[i] = t;
                _strokePeak[i] = i == 0 ? 1f : Range(0.4f, 0.85f);
                t += War ? Range(0.08f, 0.19f) : Range(0.055f, 0.12f);
            }
            _boltEnd = t + 0.45f;
            _boltOn = true;
            LastStrikePoint = point;
            Strikes++;

            // the lamp hangs in the channel above the place and looks down on it
            Vector3 lamp = _mainPts[MainPoints - 1 - MainPoints / 7];
            lamp.y = Mathf.Max(lamp.y, point.y + 35f);
            BoltLamp();
            _light.transform.position = lamp;
            _light.transform.rotation = Quaternion.LookRotation((point - lamp).normalized, Vector3.forward);
            _lampAt = lamp; _lampStroke = 0;

            // where it lands, and where it leaves the cloud
            if (!aimed) Glow(Glows - 1, point + Vector3.up * 1.2f, true, Mathf.Clamp(dist * 0.09f, 5f, 16f), now + _boltLeader, 0.10f);
            Vector3 topDir = (top - cam.transform.position).normalized;
            Glow(Glows - 2, topDir, false, 0.30f, now + _boltLeader, 0.09f);
            _cloudScene = 0f;
            // the discharge runs on inside the cloud: each stroke lights another lump of it
            for (int i = 0; War && i < Mathf.Min(_strokes, Glows - 2); i++)
            {
                Vector3 about = Quaternion.Euler(Range(-9f, 5f), Range(-28f, 28f), 0f) * topDir;
                Glow(i, about.normalized, false, Range(0.24f, 0.46f), _strokeAt[i], Range(0.05f, 0.09f));
            }
            if (!aimed) _weather.TriggerThunderRain(0.95f, 38f);
            Thunder(Vector3.Distance(LR2Audio.ListenerPosition, point), true, point);
            _groundAt = now + _boltLeader;
            _groundPoint = point;
        }

        /// <summary>B289: where the bolt meets the ground: a blinding light at the ground, sparks, and grit thrown up. Hurts nobody.</summary>
        private void GroundHit(Vector3 point)
        {
            LR2.FX.ExplosionFlash.Spawn(point + Vector3.up * 0.8f, new Color(0.74f, 0.82f, 1f), (LR2LightLook.Bolt ? 1.2e6f : 9e6f) * _lightGain, LR2LightLook.Bolt ? 45f : 120f, LR2LightLook.Bolt ? 0.2f : 0.4f);
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib != null && lib.packSparks != null)
            {
                LR2.FX.PackFx.Spawn(lib.packSparks, point + Vector3.up * 0.15f, Quaternion.LookRotation(Vector3.up), 2.4f, 2.5f);
                LR2.FX.PackFx.Spawn(lib.packSparks, point + Vector3.up * 0.15f, Quaternion.LookRotation(new Vector3(Range(-0.7f, 0.7f), 1f, Range(-0.7f, 0.7f))), 1.7f, 2.5f);
            }
            for (int i = 0; i < 3; i++)
            {
                float a = Range(0f, Mathf.PI * 2f);
                Vector3 side = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 n = (Vector3.up + side * 0.5f).normalized;
                LR2.FX.ImpactSystem.SpawnBulletImpact(point + side * 0.6f + Vector3.up * 0.05f, n, -n, LR2.Combat.SurfaceType.Concrete, false, null, false);
            }
            Scorch(point);
        }

        /// <summary>12-22: the top of a steel mast or a chimney: a short hard light, sparks that rain down, a little smoke where it burnt.</summary>
        private void TopHit(Vector3 point)
        {
            LR2.FX.ExplosionFlash.Spawn(point, new Color(0.78f, 0.85f, 1f), 2.4e6f * _lightGain, 70f, 0.12f);
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib != null && lib.packSparks != null)
                for (int i = 0; i < 4; i++)
                    LR2.FX.PackFx.Spawn(lib.packSparks, point + Vector3.up * 0.1f, Quaternion.LookRotation(new Vector3(Range(-1f, 1f), Range(-0.4f, 0.9f), Range(-1f, 1f))), Range(2f, 3.4f), 3f);
            LR2Fallout.Smoulder(point, new Color(0.16f, 0.15f, 0.145f), 0.5f, 9);
        }

        private bool _groundIsTop;
        private Vector3 _lampAt;
        private int _lampStroke;

        // B289: the mark on the ground: a burnt branching figure that stays a while, and its core that glows and cools
        private const int Scorches = 4;
        private const float ScorchStay = 40f, ScorchFade = 8f, GlowCool = 4.5f;
        private readonly DecalProjector[] _scorch = new DecalProjector[Scorches];
        private readonly DecalProjector[] _scorchGlow = new DecalProjector[Scorches];
        private readonly float[] _scorchAt = new float[Scorches];
        private int _scorchNext;

        private void Scorch(Vector3 point)
        {
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib == null || lib.lightningScorch == null) return;
            int i = _scorchNext;
            _scorchNext = (_scorchNext + 1) % Scorches;
            if (_scorch[i] == null)
            {
                _scorch[i] = NewDecal("Strike Scorch " + i, lib.lightningScorch);
                if (lib.lightningGlow != null) _scorchGlow[i] = NewDecal("Strike Glow " + i, lib.lightningGlow);
            }
            float size = Range(4.6f, 6f);   // 2.8 to 3.6 until 12-18
            var rot = Quaternion.Euler(90f, Range(0f, 360f), 0f);    // straight down, turned at random
            PlaceDecal(_scorch[i], point, rot, size);
            PlaceDecal(_scorchGlow[i], point, rot, size);
            _scorchAt[i] = Time.time;
        }

        private DecalProjector NewDecal(string name, Material mat)
        {
            // made inactive first, as ImpactSystem does: a projector enabled without a material registers an empty decal set
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(_root.transform, false);
            var dp = go.AddComponent<DecalProjector>();
            dp.material = mat;
            dp.pivot = Vector3.zero;
            dp.startAngleFade = 40f;   // on the ground; not up walls and steep slopes
            dp.endAngleFade = 70f;
            dp.drawDistance = 250f;
            dp.fadeScale = 0.9f;
            return dp;
        }

        private static void PlaceDecal(DecalProjector dp, Vector3 point, Quaternion rot, float size)
        {
            if (dp == null) return;
            // the box reaches 0.45 m below the hit and 0.55 m above it: a strike on a crate or a pallet marks the floor around it too
            dp.transform.SetPositionAndRotation(point + Vector3.up * 0.05f, rot);
            dp.size = new Vector3(size, size, 1f);
            dp.fadeFactor = 1f;
            if (!dp.gameObject.activeSelf) dp.gameObject.SetActive(true);
        }

        private void TickScorch(float now)
        {
            for (int i = 0; i < Scorches; i++)
            {
                if (_scorch[i] == null || !_scorch[i].gameObject.activeSelf) continue;
                float age = now - _scorchAt[i];
                float stay = 1f - Mathf.Clamp01((age - ScorchStay) / ScorchFade);
                if (stay <= 0f) _scorch[i].gameObject.SetActive(false);
                else _scorch[i].fadeFactor = stay;
                var g = _scorchGlow[i];
                if (g == null || !g.gameObject.activeSelf) continue;
                float hot = 1f - Mathf.Clamp01(age / GlowCool);
                if (hot <= 0f) g.gameObject.SetActive(false);
                else g.fadeFactor = hot * hot;                     // cools fast at first, then embers
            }
        }

        /// <summary>B289: the crack reaches the player: the body jolts, a close one drowns the rest out, a very close one deafens.</summary>
        private static void Arrive(float metres)
        {
            // B289 (user 12-18 00:43 "shake the cam when it happens, (without ruining aim)"): the view rolls about its own axis and,
            // from the hip, goes a little up and down. Nothing turns it, so the sight and the bullets stay where they were.
            if (metres < 300f) LR2.Characters.CameraShake.AddRumble(Mathf.Clamp01(Mathf.Pow(25f / Mathf.Max(metres, 25f), 0.9f)));
            if (metres < 45f) LR2Audio.Duck(Mathf.Lerp(0.85f, 0.35f, Mathf.InverseLerp(20f, 45f, metres)));
            if (metres < 30f) LR2Audio.TriggerExplosionMuffle(Mathf.Lerp(0.75f, 0.3f, Mathf.InverseLerp(15f, 30f, metres)), LR2GunAudio.GetExplosionRingClip());
        }

        private static Vector3 SkyDir(float az, float el) => new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));

        private void AddBranch(ref int n, Vector3 a, Vector3 b, float jag, float width, bool crawl)
        {
            Jag(_branchPts[n], a, b, jag);
            _branchWidth[n] = width;
            _branchCrawl[n] = crawl;
            _branch[n].sharedMaterial = crawl ? _crawlMat : _branchMat;
            n++;
        }

        private void Glow(int g, Vector3 where, bool world, float size, float at, float tau)
        {
            _glowDir[g] = where; _glowWorld[g] = world; _glowSize[g] = size; _glowPeak[g] = _soft ? 0.5f : 1f; _glowAt[g] = at;
            _glowTau[g] = _soft ? 0.3f : tau;
            _roll[g] = Range(0f, 360f);
        }

        /// <summary>The small crooks of the channel, under the size the halving makes: every point a little off its line.</summary>
        private void Crackle(Vector3[] pts, float metres)
        {
            for (int i = 1; i < pts.Length - 1; i++)
                pts[i] += new Vector3(Range(-metres, metres), Range(-metres, metres) * 0.6f, Range(-metres, metres));
        }

        /// <summary>A jagged line from <paramref name="a"/> to <paramref name="b"/>: each half is pushed aside, by less and less.</summary>
        private void Jag(Vector3[] pts, Vector3 a, Vector3 b, float amount)
        {
            int last = pts.Length - 1;
            pts[0] = a; pts[last] = b;
            for (int step = last; step > 1; step /= 2)
            {
                int half = step / 2;
                for (int i = 0; i + step <= last; i += step)
                {
                    Vector3 p = pts[i], q = pts[i + step];
                    Vector3 along = q - p;
                    float len = along.magnitude;
                    Vector3 s1 = Vector3.Cross(along, Vector3.up);
                    if (s1.sqrMagnitude < 1e-6f) s1 = Vector3.Cross(along, Vector3.right);
                    s1.Normalize();
                    Vector3 s2 = Vector3.Cross(along, s1).normalized;
                    float ang = Range(0f, Mathf.PI * 2f), push = len * amount * Range(0.35f, 1f);
                    pts[i + half] = (p + q) * 0.5f + (s1 * Mathf.Cos(ang) + s2 * Mathf.Sin(ang)) * push;
                }
            }
        }

        private float DrawBolt(Camera cam, float now)
        {
            if (!_boltOn) return 0f;
            bool held = now < HoldUntil && _boltStart >= _holdFrom;
            if (!held && now > _boltEnd)
            {
                _boltOn = false;
                BoltShowing = false;
                _main.enabled = false;
                _halo.enabled = false;
                for (int i = 0; i < Branches; i++) _branch[i].enabled = false;
                _light.enabled = false;
                return 0f;
            }
            // the leader feels its way down, dim; then the strokes run up the finished channel
            float grown = held ? 1f : Mathf.Clamp01((now - _boltStart) / _boltLeader);
            float crawlGrown = held ? 1f : Mathf.Clamp01((now - _boltStart) / (_boltLeader + 0.18f));
            float k = 0.10f * grown, branchK = 0.12f * grown, crawlK = 0.16f * crawlGrown;
            if (held) { k = 1f; branchK = 0.55f; crawlK = 0.45f; }
            else if (now >= _strokeAt[0])
            {
                int last = 0;
                for (int i = 1; i < _strokes; i++) if (now >= _strokeAt[i]) last = i;
                bool final = last == _strokes - 1;
                float e = _strokePeak[last] * Mathf.Exp(-(now - _strokeAt[last]) / (final ? 0.085f : 0.04f));
                k = final ? e : Mathf.Max(e, War ? 0.02f : 0.10f);            // between two strokes the channel keeps a dim glow
                if (War && last != _lampStroke)
                {
                    // the next stroke takes another path through the cloud: its light, and every shadow, comes from a new side
                    _lampStroke = last;
                    float a = last * 2.4f + _strokeAt[0];
                    Vector3 from = _lampAt + new Vector3(Mathf.Cos(a) * 24f, last % 2 == 0 ? 6f : -10f, Mathf.Sin(a) * 24f);
                    _light.transform.position = from;
                    _light.transform.rotation = Quaternion.LookRotation((LastStrikePoint - from).normalized, Vector3.forward);
                }
                // B289: every stroke lights the web again, the first one most
                branchK = (last == 0 ? 0.6f : 0.28f) * e;
                crawlK = Mathf.Max((last == 0 ? 0.55f : 0.35f) * e, final ? 0f : 0.05f);
            }
            if (_soft) { k *= 0.5f; branchK *= 0.5f; crawlK *= 0.5f; }
            BoltShowing = LR2LightLook.Bolt;
            Show(_main, _mainPts, grown, _boltWidth);
            _mainMat.SetFloat("_Intensity", (War ? 130f : 64f) * k * _boltGain);       // B289: 26 until 12-18; far over white, for the bloom and an HDR screen
            Show(_halo, _mainPts, grown, _boltWidth * 3.5f);     // wider and it stands in the sky like a searchlight
            _haloMat.SetFloat("_Intensity", (War ? 4f : 2.6f) * k * _boltGain);
            for (int i = 0; i < Branches; i++)
            {
                bool crawl = _branchCrawl[i];
                bool on = i < _branchCount && (crawl ? crawlK : branchK) > 0.004f;
                if (on) Show(_branch[i], _branchPts[i], crawl ? crawlGrown : grown, (crawl ? _crawlWidth : _boltWidth) * _branchWidth[i]);
                else if (_branch[i].enabled) _branch[i].enabled = false;
            }
            _branchMat.SetFloat("_Intensity", (War ? 100f : 48f) * branchK * _boltGain);
            _crawlMat.SetFloat("_Intensity", (War ? 80f : 48f) * crawlK * _boltGain);
            bool lit = k > 0.12f;
            if (_light.enabled != lit) _light.enabled = lit;
            // the new strike: full for the first instant of each stroke, a quarter after it, so the eye gets a flash and not a second of day
            bool fine = LR2LightLook.Bolt;
            float shape = 1f;
            if (fine && !held)
                for (int i = _strokes - 1; i >= 0; i--)
                    if (now >= _strokeAt[i]) { if (now - _strokeAt[i] > 0.045f) shape = 0.25f; break; }
            if (lit) _light.intensity = (fine ? War ? 2.2e8f : 1.1e8f : 3.2e8f) * k * shape * _lightGain;
            return k > 0.11f ? k * shape : 0f;
        }

        private static void Show(LineRenderer lr, Vector3[] pts, float grown, float width)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(grown * pts.Length), 2, pts.Length);
            if (!lr.enabled) lr.enabled = true;
            if (lr.positionCount != n) lr.positionCount = n;
            lr.SetPositions(pts);
            lr.widthMultiplier = width;
        }

        // ------------------------------------------------------------------------------------------------ thunder

        /// <summary>B289: the strike marks on the ground now (picture runs log it).</summary>
        public string ScorchState
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < Scorches; i++)
                {
                    var d = _scorch[i];
                    if (d == null) continue;
                    var g = _scorchGlow[i];
                    Vector3 p = d.transform.position;
                    sb.Append(FormattableString.Invariant($"[{i}: on {d.isActiveAndEnabled}, fade {d.fadeFactor:0.00}, {(d.material != null ? d.material.name : "no material")}, size {d.size.x:0.0}, at {p.x:0.0},{p.y:0.0},{p.z:0.0}; glow on {(g != null && g.isActiveAndEnabled)}, fade {(g != null ? g.fadeFactor : 0f):0.00}] "));
                }
                return sb.Length > 0 ? sb.ToString() : "no marks (library material missing?)";
            }
        }

        /// <summary>B289: how many forks and sky arms the last bolt had (picture runs log it).</summary>
        public string LastBranches
        {
            get
            {
                int arms = 0;
                for (int i = 0; i < _branchCount; i++) if (_branchCrawl[i]) arms++;
                return FormattableString.Invariant($"{_branchCount - arms} forks, {arms} sky arms and twigs, sky deck at {_crawlWidth / 0.005f:0} m");
            }
        }

        /// <summary>B289: what the last bolt's thunder did (picture runs log it).</summary>
        public string LastThunder { get; private set; } = "";
        private float _arriveAt = -1f, _arriveDist, _groundAt = -1f;
        private Vector3 _groundPoint;
        private readonly float[] _echoPath = new float[8];
        private readonly int[] _echoDir = new int[8];
        private readonly System.Text.StringBuilder _report = new System.Text.StringBuilder(200);
        private static readonly Vector3[] EchoDirs =
        {
            new Vector3(0f, 0f, 1f), new Vector3(0.7071f, 0f, 0.7071f), new Vector3(1f, 0f, 0f), new Vector3(0.7071f, 0f, -0.7071f),
            new Vector3(0f, 0f, -1f), new Vector3(-0.7071f, 0f, -0.7071f), new Vector3(-1f, 0f, 0f), new Vector3(-0.7071f, 0f, 0.7071f),
        };

        // B302 (user 12-18: "the lighting and thunder sounds should be as loud as the grenade/gun" / "just needs immersive sound"): full
        // loudness up to 110 m (it was 40 m), and a far strike keeps 0.4 of it (was 0.22); the recordings were brought up 2 to 8 dB
        // (limiter, originals in _Local/AudioBackup/B302_1218). The strike plays in the gun category, so the ducking under gunfire
        // does not take it down.
        private static float ThunderGain(float metres) => Mathf.Clamp(Mathf.Pow(110f / Mathf.Max(metres, 1f), 0.6f), 0.4f, 1f);
        private static float ThunderCutoff(float metres) => Mathf.Clamp(20000f * Mathf.Pow(40f / Mathf.Max(metres, 1f), 0.8f), 2500f, 22000f);

        /// <summary>
        /// B289: a recorded strike (close or far by distance), put in the direction of the bolt near the listener, so that only this
        /// code sets its loudness: quieter and duller with distance (the air takes the highs), the crack after distance / 343 m/s.
        /// Then the walls around the listener send it back: up to three echoes, the shortest ways round, later, quieter and duller.
        /// When the crack arrives, <see cref="Arrive"/> shakes, ducks and deafens by distance.
        /// </summary>
        private bool StrikeThunder(float metres, Vector3 point, Vector3 l, float delay)
        {
            var common = LR2CommonSounds.Instance;
            if (common == null) return false;
            var set = metres < NearThunder ? common.lightningClose : common.lightningFar;
            if (set == null || !set.IsValid) set = metres < NearThunder ? common.lightningFar : common.lightningClose;
            if (set == null || !set.IsValid) return false;
            var clip = set.clips[Mathf.Min((int)(Next() * set.clips.Length), set.clips.Length - 1)];
            if (clip == null) return false;
            float pitch = Range(0.96f, 1.04f);
            Vector3 flat = point - l;
            flat.y = 0f;
            Vector3 dir = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector3.forward;
            float gain = set.volume * ThunderGain(metres), cut = ThunderCutoff(metres);
            var src = LR2Audio.PlayClip(clip, l + dir * 8f, gain, pitch, 12f, 900f, metres < NearThunder ? 0.5f : 0.8f, AudioCategory.Weapons, 10, delay, null, true);
            // a close strike: the same crack a second time, from the other side and 11 ms later, so that it fills the head (the
            // crack of a bolt comes from its whole length, not from one point)
            if (metres < NearThunder)
            {
                var wide = LR2Audio.PlayClip(clip, l - dir * 8f + Vector3.up * 6f, gain * 0.7f, pitch * 0.985f, 12f, 900f, 0.7f, AudioCategory.Weapons, 12, delay + 0.011f, null, true);
                LR2Audio.LimitCutoff(wide, cut * 0.6f);
            }
            LR2Audio.LimitCutoff(src, cut);
            _report.Clear();
            _report.Append(FormattableString.Invariant($"{metres:0} m, {clip.name}, crack after {delay:0.00} s, volume {gain:0.00}, highs up to {cut:0} Hz"));
            Roar(common, metres, l, dir, delay, gain);
            Jolt(common, metres, l, dir, delay);

            int n = 0;
            Vector3 ear = l + Vector3.up * 0.2f;
            for (int i = 0; i < EchoDirs.Length; i++)
            {
                if (!Physics.Raycast(ear, EchoDirs[i], out RaycastHit h, 70f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || h.distance < 6f) continue;
                _echoPath[n] = Vector3.Distance(point, h.point) + h.distance;
                _echoDir[n] = i;
                n++;
            }
            // shortest first; an echo less than 9 m (26 ms) behind the last one would only double it, so it is left out
            int echoes = 0, merged = 0;
            float lastPath = -1e3f;
            while (echoes < 3 && n > 0)
            {
                int best = 0;
                for (int i = 1; i < n; i++) if (_echoPath[i] < _echoPath[best]) best = i;
                float path = _echoPath[best];
                int dirIdx = _echoDir[best];
                n--;
                _echoPath[best] = _echoPath[n];
                _echoDir[best] = _echoDir[n];
                if (path - lastPath < 9f) { merged++; continue; }
                lastPath = path;
                var e = LR2Audio.PlayClip(clip, l + EchoDirs[dirIdx] * 8f, set.volume * ThunderGain(path) * 0.42f, pitch, 12f, 900f, 0.9f,
                    AudioCategory.Weapons, 40, path / SoundSpeed, null, true);
                LR2Audio.LimitCutoff(e, Mathf.Min(ThunderCutoff(path), 5000f));
                echoes++;
                _report.Append(FormattableString.Invariant($"; echo {echoes} after {path / SoundSpeed:0.00} s ({path - metres:0} m longer)"));
            }
            if (merged > 0) _report.Append(FormattableString.Invariant($"; {merged} echo(es) too close to another left out"));
            if (echoes == 0) _report.Append("; no wall near enough for an echo");
            _arriveAt = Time.time + delay;
            _arriveDist = metres;
            LastThunder = _report.ToString();
            return true;
        }

        /// <summary>
        /// B302 (user 12-18: "after the strike sfx, there should be extremly intense thunder roaring. like scary roaring."): the
        /// thunder that rolls after the crack. The sound of the bolt's far parts arrives later and later, and the clouds and the
        /// ground throw it back, so it rumbles on for many seconds (Ribner and Roy 1982). Two long recordings of rolling thunder,
        /// slowed to 0.78 to 0.86 so that the rumble goes deep, one from each side above the listener and a little apart in time,
        /// start while the crack still sounds. The nearer the bolt, the sooner and the louder. <c>-lr2NoRoar</c> leaves it out.
        /// </summary>
        /// <summary>
        /// B305 (user 12-18: "the lighting sound also needs to have an intense lighting electrical jolt sfx, which is missing"): the
        /// crack of the bolt. It runs ahead of the thunder (a quarter of its way, at most 0.35 s after the flash), so the strike
        /// is heard as a hard blow first and then as the rolling air. Loud and bright up to 160 m, duller and quieter further out.
        /// No draw of the storm's random numbers: the take and pitch follow the distance, so the storm's sequence stays as it was.
        /// hud25 (user 12-18: "your jold sounds like electrical issue not thunder"): the takes are now the crack of recorded
        /// close strikes (see <see cref="LR2CommonSounds.lightningJolt"/>), a little lower in pitch, and both ears get them.
        /// </summary>
        private void Jolt(LR2CommonSounds common, float metres, Vector3 l, Vector3 dir, float delay)
        {
            var set = common.lightningJolt;
            if (set == null || !set.IsValid || metres > 700f) return;
            int take = Mathf.Abs((int)(metres * 7.31f)) % set.clips.Length;
            var clip = set.clips[take];
            if (clip == null) return;
            float pitch = 0.86f + Mathf.Repeat(metres * 0.137f, 1f) * 0.12f;
            float level = Mathf.Clamp(Mathf.Pow(160f / Mathf.Max(metres, 1f), 0.7f), 0.3f, 1f) * set.volume;
            float at = Mathf.Min(0.35f, 0.02f + delay * 0.25f);
            var src = LR2Audio.PlayClip(clip, l + dir * 6f + Vector3.up * 4f, level, pitch, 12f, 900f, 0.6f, AudioCategory.Weapons, 9, at, null, true);
            LR2Audio.LimitCutoff(src, Mathf.Min(22000f, ThunderCutoff(metres) * 1.6f));
            if (metres < NearThunder)      // close: the other ear gets it too, 7 ms later
                LR2Audio.PlayClip(clip, l - dir * 6f + Vector3.up * 5f, level * 0.8f, pitch * 0.97f, 12f, 900f, 0.6f, AudioCategory.Weapons, 11, at + 0.009f, null, true);
            _report.Append(FormattableString.Invariant($", jolt {clip.name} after {at:0.00} s at {level:0.00}"));
        }

        private void Roar(LR2CommonSounds common, float metres, Vector3 l, Vector3 dir, float delay, float gain)
        {
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2NoRoar")) return;
            var set = common.lightningFar != null && common.lightningFar.IsValid ? common.lightningFar : common.lightningClose;
            if (set == null || !set.IsValid) return;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            float start = delay + Mathf.Lerp(0.25f, 0.9f, Mathf.Clamp01(metres / 400f));
            float level = Mathf.Clamp(gain * 1.1f, 0.55f, 1f);
            for (int i = 0; i < 2; i++)
            {
                var clip = set.clips[(Mathf.Min((int)(Next() * set.clips.Length), set.clips.Length - 1) + i) % set.clips.Length];
                if (clip == null) continue;
                var src = LR2Audio.PlayClip(clip, l + side * (i == 0 ? 10f : -10f) + Vector3.up * 12f + dir * 6f, level * (i == 0 ? 1f : 0.85f),
                    Range(0.78f, 0.86f), 12f, 900f, 0.55f, AudioCategory.Weapons, 11 + i, start + i * 0.37f, null, true);
                LR2Audio.LimitCutoff(src, Mathf.Clamp(9000f * Mathf.Pow(110f / Mathf.Max(metres, 1f), 0.5f), 2200f, 12000f));
            }
            _report.Append(FormattableString.Invariant($"; roar from {start:0.00} s at {level:0.00}"));
        }

        private void Thunder(float metres, bool close, Vector3 point)
        {
            float delay = metres / SoundSpeed;
            Vector3 l = LR2Audio.ListenerPosition;
            if (close && StrikeThunder(metres, point, l, delay)) return;
            if (close && _crack != null)
            {
                Vector3 at = Vector3.Lerp(l, point + Vector3.up * 20f, 0.6f);
                LR2Audio.PlayClip(_crack, at, 1f, Range(0.94f, 1.04f), 40f, 900f, 0.55f, AudioCategory.Sfx, 20, delay);
                delay += 0.25f;
            }
            var clips = _weather.thunderClips;
            if (clips == null || clips.Length == 0) return;
            var clip = clips[Mathf.Min((int)(Next() * clips.Length), clips.Length - 1)];
            if (clip == null) return;
            float ang = Range(0f, Mathf.PI * 2f);
            // far thunder is quiet, late and deep
            float far = Mathf.Clamp01(metres / 6000f);
            LR2Audio.PlayClip(clip, l + new Vector3(Mathf.Sin(ang) * 60f, 30f, Mathf.Cos(ang) * 60f),
                Mathf.Lerp(1f, 0.45f, far), Mathf.Lerp(Range(0.9f, 1.05f), 0.72f, far), 30f, 400f, 0.6f, AudioCategory.Weapons, 30, delay);
        }

        public void Destroy()
        {
            ViewExposure = 0f;
            BoltShowing = false;
            if (_root != null) UnityEngine.Object.Destroy(_root);
            for (int i = 0; i < Glows; i++) if (_glowM[i] != null) UnityEngine.Object.Destroy(_glowM[i]);
            for (int i = 0; i < 2; i++) if (_softM[i] != null) UnityEngine.Object.Destroy(_softM[i]);
            if (_mainMat != null) UnityEngine.Object.Destroy(_mainMat);
            if (_branchMat != null) UnityEngine.Object.Destroy(_branchMat);
            if (_crawlMat != null) UnityEngine.Object.Destroy(_crawlMat);
            if (_haloMat != null) UnityEngine.Object.Destroy(_haloMat);
            if (_haloTex != null) UnityEngine.Object.Destroy(_haloTex);
            if (_glowTex != null) UnityEngine.Object.Destroy(_glowTex);
            if (_boltTex != null) UnityEngine.Object.Destroy(_boltTex);
            if (_quad != null) UnityEngine.Object.Destroy(_quad);
            if (_crack != null) UnityEngine.Object.Destroy(_crack);
            _root = null;
        }
    }
}

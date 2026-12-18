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
    internal sealed class LR2StormFx
    {
        public const string OffFlag = "-lr2NoStormFx";
        public const string SoftFlag = "-lr2SoftStorm";
        private const string ObjectName = "Storm FX";
        private const int Glows = 6, Branches = 5, MainPoints = 65, BranchPoints = 17;
        private const float SoundSpeed = 343f;

        /// <summary>0..1 and a little above: what the sun and the sky add in this frame.</summary>
        public float Flash { get; private set; }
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
        private readonly float _glowGain, _boltGain, _lightGain;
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
            _light.spotAngle = 150f;
            _light.innerSpotAngle = 120f;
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
                if (storm < 0.8f) _nextStrike = -1f;
                else
                {
                    if (_nextStrike < 0f) _nextStrike = now + Range(6f, 14f);
                    if (now >= _nextStrike)
                    {
                        _nextStrike = now + Range(16f, 38f);
                        if (!Strike(cam)) CloudFlash(cam, storm, null);
                    }
                }
            }
            Flash = Mathf.Max(DrawCloud(cam, now), DrawBolt(cam, now));
        }

        private float Pulse(float now, float at, float tau)
        {
            if (now < at) return 0f;
            if (now < HoldUntil && at >= _holdFrom) return 1f;
            return Mathf.Exp(-(now - at) / tau);
        }

        // ------------------------------------------------------------------------------------------------ flashes in the clouds

        /// <summary>A flash inside the clouds. <paramref name="toward"/>: a direction for picture runs, null for a place of its own.</summary>
        public void CloudFlash(Camera cam, float storm, Vector3? toward)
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

        /// <summary>A bolt on this place.</summary>
        public void StrikeAt(Camera cam, Vector3 point)
        {
            if (cam == null || _root == null) return;
            float az = Range(0f, 360f) * Mathf.Deg2Rad, lean = Range(40f, 120f);
            float height = Mathf.Min(Range(170f, 260f), cam.farClipPlane * 0.6f);
            Vector3 top = point + new Vector3(Mathf.Sin(az) * lean, height, Mathf.Cos(az) * lean);
            Jag(_mainPts, top, point, 0.11f);
            _branchCount = _soft ? 2 : 3 + (int)(Next() * 2.99f);
            for (int b = 0; b < _branchCount; b++)
            {
                int at = (int)Mathf.Lerp(MainPoints * 0.30f, MainPoints * 0.88f, (b + Next()) / _branchCount);
                Vector3 a = _mainPts[at];
                Vector3 down = (_mainPts[Mathf.Min(at + 6, MainPoints - 1)] - a).normalized;
                float baz = Range(0f, 360f) * Mathf.Deg2Rad;
                Vector3 outward = new Vector3(Mathf.Sin(baz), 0f, Mathf.Cos(baz));
                Vector3 dir = (down + outward * Range(0.45f, 0.95f)).normalized;
                float len = Mathf.Max(12f, (a.y - point.y) * Range(0.30f, 0.65f));
                Jag(_branchPts[b], a, a + dir * len, 0.13f);
            }
            float dist = Vector3.Distance(cam.transform.position, point);
            _boltWidth = Mathf.Clamp(dist * 0.011f, 0.5f, 3f);
            float now = Time.time;
            _boltStart = now;
            _boltLeader = _soft ? 0.05f : 0.09f;
            _strokes = _soft ? 1 : 2 + (int)(Next() * 2.99f);
            float t = now + _boltLeader;
            for (int i = 0; i < _strokes; i++)
            {
                _strokeAt[i] = t;
                _strokePeak[i] = i == 0 ? 1f : Range(0.4f, 0.85f);
                t += Range(0.055f, 0.12f);
            }
            _boltEnd = t + 0.45f;
            _boltOn = true;
            LastStrikePoint = point;
            Strikes++;

            // the lamp hangs in the channel above the place and looks down on it
            Vector3 lamp = _mainPts[MainPoints - 1 - MainPoints / 7];
            lamp.y = Mathf.Max(lamp.y, point.y + 35f);
            _light.transform.position = lamp;
            _light.transform.rotation = Quaternion.LookRotation((point - lamp).normalized, Vector3.forward);

            // where it lands, and where it leaves the cloud
            Glow(Glows - 1, point + Vector3.up * 1.2f, true, Mathf.Clamp(dist * 0.09f, 5f, 16f), now + _boltLeader, 0.10f);
            Vector3 topDir = (top - cam.transform.position).normalized;
            Glow(Glows - 2, topDir, false, 0.30f, now + _boltLeader, 0.09f);
            _cloudScene = 0f;
            _weather.TriggerThunderRain(0.95f, 38f);
            Thunder(dist, true, point);
        }

        private void Glow(int g, Vector3 where, bool world, float size, float at, float tau)
        {
            _glowDir[g] = where; _glowWorld[g] = world; _glowSize[g] = size; _glowPeak[g] = _soft ? 0.5f : 1f; _glowAt[g] = at;
            _glowTau[g] = _soft ? 0.3f : tau;
            _roll[g] = Range(0f, 360f);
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
                _main.enabled = false;
                _halo.enabled = false;
                for (int i = 0; i < Branches; i++) _branch[i].enabled = false;
                _light.enabled = false;
                return 0f;
            }
            // the leader feels its way down, dim; then the strokes run up the finished channel
            float grown = held ? 1f : Mathf.Clamp01((now - _boltStart) / _boltLeader);
            float k = 0.10f * grown, branchK = 0.10f * grown;
            if (held) { k = 1f; branchK = 0.55f; }
            else if (now >= _strokeAt[0])
            {
                int last = 0;
                for (int i = 1; i < _strokes; i++) if (now >= _strokeAt[i]) last = i;
                bool final = last == _strokes - 1;
                float e = _strokePeak[last] * Mathf.Exp(-(now - _strokeAt[last]) / (final ? 0.085f : 0.04f));
                k = final ? e : Mathf.Max(e, 0.10f);            // between two strokes the channel keeps a dim glow
                branchK = last == 0 ? 0.55f * e : 0f;           // only the first stroke lights the branches
            }
            if (_soft) k *= 0.5f;
            Show(_main, _mainPts, grown, _boltWidth);
            _mainMat.SetFloat("_Intensity", 26f * k * _boltGain);
            Show(_halo, _mainPts, grown, _boltWidth * 3.5f);     // wider and it stands in the sky like a searchlight
            _haloMat.SetFloat("_Intensity", 1.4f * k * _boltGain);
            for (int i = 0; i < Branches; i++)
            {
                bool on = i < _branchCount && branchK > 0.004f;
                if (on) Show(_branch[i], _branchPts[i], grown, _boltWidth * 0.42f);
                else if (_branch[i].enabled) _branch[i].enabled = false;
            }
            _branchMat.SetFloat("_Intensity", 26f * branchK * _boltGain);
            bool lit = k > 0.12f;
            if (_light.enabled != lit) _light.enabled = lit;
            if (lit) _light.intensity = 9e7f * k * _lightGain;
            return k > 0.11f ? k : 0f;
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

        private void Thunder(float metres, bool close, Vector3 point)
        {
            float delay = metres / SoundSpeed;
            Vector3 l = LR2Audio.ListenerPosition;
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
                Mathf.Lerp(close ? 0.85f : 1f, 0.30f, far), Mathf.Lerp(Range(0.9f, 1.05f), 0.72f, far), 30f, 400f, 0.6f, AudioCategory.Sfx, 30, delay);
        }

        public void Destroy()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            for (int i = 0; i < Glows; i++) if (_glowM[i] != null) UnityEngine.Object.Destroy(_glowM[i]);
            if (_mainMat != null) UnityEngine.Object.Destroy(_mainMat);
            if (_branchMat != null) UnityEngine.Object.Destroy(_branchMat);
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

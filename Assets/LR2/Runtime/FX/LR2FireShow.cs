using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>
    /// 12-23: one place that burns: its flames, smoke and sparks (three still meshes moved by their shaders, <see cref="LR2FireKit"/>), its
    /// light, its sound and its pops. <see cref="LR2BlastSite"/> has one with a dozen fires in it, a burning barrel one with a single fire.
    /// In a frame it sets six numbers and one lamp.
    /// </summary>
    internal sealed class LR2FireShow
    {
        private static readonly int s_pop = Shader.PropertyToID("_LR2Pop"), s_lamp = Shader.PropertyToID("_LR2FireLamp");
        /// <summary>Per fire of one object: x = 1 under a roof (LR2_SiteFire.hlsl).</summary>
        internal static readonly int RoofId = Shader.PropertyToID("_LR2FireRoof");
        internal const int MostFires = 16;

        public readonly LR2FireKit.Cards Flames = new LR2FireKit.Cards(), Smoke = new LR2FireKit.Cards(), Sparks = new LR2FireKit.Cards();
        private readonly Transform _parent;
        private readonly int _seed;
        private readonly System.Collections.Generic.List<Vector3> _feet = new System.Collections.Generic.List<Vector3>();
        private MeshRenderer _flames, _smoke, _sparks;
        private Mesh[] _meshes;
        private MaterialPropertyBlock _block;
        private struct FireLamp { public Light light; public float candela, wide, red; public int seed, fire; }
        private FireLamp[] _lamps = System.Array.Empty<FireLamp>();
        private float _reach = 70f;
        private Light _ground;
        private float _groundShare;
        private LR2FireSounds.Loop _loud, _hiss;
        private float _volume, _last = -1f;
        private int _popped = int.MinValue;
        private bool _on = true;
        private readonly Vector4[] _roof = new Vector4[MostFires];
        private readonly bool[] _covered = new bool[MostFires];
        private float _nextRoof;
        private bool _asked;

        /// <summary>Share of its fires that stand under a roof.</summary>
        public float Cover
        {
            get
            {
                if (_feet.Count == 0) return 0f;
                float sum = 0f;
                for (int i = 0; i < _feet.Count && i < MostFires; i++) sum += _roof[i].x;
                return sum / Mathf.Min(_feet.Count, MostFires);
            }
        }

        /// <summary>For pictures that measure (<c>-lr2SiteProbe</c>): the lamps of all fires times this.</summary>
        internal static float Gain = 1f;
        /// <summary>The lamps in the dark, 1 = as by day. A big fire has to be weaker there: the exposure of the picture goes up with it, and all it does not reach gets darker.</summary>
        public float InTheDark = 1.6f;
        /// <summary>Set before the lamps: a fire of the scenery, no part of a fall or blast, lights dust only as a lamp of the map does.</summary>
        public bool Scenery;
        /// <summary>It burns inside a house whose floors have no colliders: the rain does not reach it, whatever the rays say.</summary>
        public bool Indoors;
        /// <summary>Candela of the main fire now.</summary>
        public float Candela { get; private set; }
        /// <summary>False: the black column is not drawn, because something else draws it (<see cref="LR2BlastSite.SmokeElsewhere"/>).</summary>
        public bool OwnSmoke { set { if (_smoke != null && _smoke.enabled != (value && _on)) _smoke.enabled = value && _on; } }

        public LR2FireShow(Transform parent, int seed) { _parent = parent; _seed = seed; }

        private float R(int i, int k = 0) => LR2FireKit.Rnd(_seed, i, k + 200);

        // [cards: the offline pictures take this part as it is
        /// <summary>A tall fire over something that burns well: two whole flames out of step, one behind the other, and low flames round the foot.</summary>
        /// <param name="hurts">It burns who stands in it: in the rain a part of its low flames stays.</param>
        public void Tall(Vector3 foot, float height, float width, float strength, bool fuel, int id, bool hurts = false)
        {
            float s = height / LR2FireKit.BigShown, w = Mathf.Lerp(LR2FireKit.BigWide * s, LR2FireKit.BigWide * width / 0.84f, 0.5f);
            int kind = fuel ? 2 : 1;
            int fire = Next(foot);
            Flames.Flame(foot, R(id, 1), kind, w, LR2FireKit.BigHigh * s, 0f, strength, Vector2.right, fire: fire);
            float a = R(id, 2) * 6.28f;
            Flames.Flame(foot + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.28f * width), R(id, 3), kind, w * 0.72f, LR2FireKit.BigHigh * s * 0.68f, 37f, strength * 0.9f, Vector2.right, fire: fire);
            for (int i = 0; i < 5; i++)
            {
                float b = a + (i + 0.5f) * 1.257f, h = Mathf.Lerp(0.22f, 0.5f, R(id, 10 + i)) * Mathf.Min(1f, height * 0.6f) / LR2FireKit.LowShown;
                Flames.Flame(foot + new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)) * (0.42f * width), R(id, 20 + i), 0, LR2FireKit.LowWide * h * 0.75f, LR2FireKit.LowHigh * h, 64f * R(id, 30 + i), strength, new Vector2(-Mathf.Sin(b), Mathf.Cos(b)),
                    fire: fire, goes: Goes(id, i), stays: hurts && i % 2 == 0);
            }
            Embers(foot + Vector3.up * (0.12f * height), fuel ? 8 : Mathf.RoundToInt(10f + 6f * height), 0.5f * width, 1.1f + 0.55f * height, id, fire);
        }

        /// <summary>The next fire of this object and its number.</summary>
        private int Next(Vector3 foot)
        {
            _feet.Add(foot);
            return Mathf.Min(_feet.Count - 1, MostFires - 1);
        }

        /// <summary>The rain at which a low flame goes out, each its own; about a fifth of them last out the hardest rain.</summary>
        private float Goes(int id, int i) => 0.2f + LR2FireKit.Rnd(_seed, id, 900 + i);

        /// <summary>Low flames along an edge.</summary>
        public void Row(Vector3 foot, float height, float width, float turn, float strength, int id, bool hurts = false)
        {
            float h = height / LR2FireKit.LowShown, card = LR2FireKit.LowWide * h;
            // the row in the picture is three quarters of the card; neighbours lie over each other
            int n = Mathf.Max(1, Mathf.CeilToInt(width / (card * 0.62f)));
            float r = turn * Mathf.Deg2Rad;
            Vector2 way = new Vector2(Mathf.Cos(r), -Mathf.Sin(r));
            int fire = Next(foot);
            for (int i = 0; i < n + 1; i++)
            {
                float u = n == 1 && i == 1 ? 0.15f : ((i + 0.5f) / (n + 1) - 0.5f), back = 0.10f * (R(id, 40 + i) - 0.5f), k = 0.7f + 0.55f * R(id, 50 + i);
                Vector3 at = foot + new Vector3(way.x * u * width - way.y * back, 0f, way.y * u * width + way.x * back);
                Flames.Flame(at, R(id, 60 + i), 0, Mathf.Min(card, width * 1.5f) * (0.85f + 0.3f * k), LR2FireKit.LowHigh * h * k, 64f * R(id, 70 + i), strength, way,
                    fire: fire, goes: Goes(id, i), stays: hurts && i % 3 == 1);
            }
            Embers(foot + Vector3.up * 0.05f, 3, 0.6f * width, 0.9f, id, fire);
        }

        /// <summary>A small fire in a gap: two low flames across each other.</summary>
        public void Gap(Vector3 foot, float height, float width, float strength, int id, bool hurts = false)
        {
            float h = height / LR2FireKit.LowShown, a = R(id, 81) * 3.14f, card = Mathf.Min(LR2FireKit.LowWide * h, width * 1.9f);
            int fire = Next(foot);
            float goes = Goes(id, 0);
            Flames.Flame(foot, R(id, 82), 0, card, LR2FireKit.LowHigh * h, 64f * R(id, 83), strength, new Vector2(Mathf.Cos(a), Mathf.Sin(a)), fire: fire, goes: goes, stays: hurts);
            Flames.Flame(foot + Vector3.up * 0.01f, R(id, 84), 0, card * 0.8f, LR2FireKit.LowHigh * h * 0.8f, 64f * R(id, 85), strength, new Vector2(-Mathf.Sin(a), Mathf.Cos(a)), fire: fire, goes: goes, stays: hurts);
            Embers(foot, 2, width, 0.8f, id, fire);
        }

        private void Embers(Vector3 at, int n, float place, float speed, int id, int fire)
        {
            for (int i = 0; i < n; i++) Sparks.Spark(at, R(id, 100 + i), 0, place, Mathf.Lerp(1.3f, 3.6f, R(id, 130 + i)), speed * (0.7f + 0.6f * R(id, 160 + i)), Mathf.Lerp(0.0025f, 0.0075f, R(id, 190 + i) * R(id, 190 + i)), fire: fire);
        }

        // cards]

        /// <summary>The meshes, once all cards are there.</summary>
        /// <param name="reach">How far away anything of it is drawn.</param>
        public void Build(Bounds flames, Bounds smoke, float reach, bool pops)
        {
            if (pops) for (int i = 0; i < 16; i++) Sparks.Spark(Vector3.zero, R(i, 300), 1, 0.05f, 1.2f, 4.2f, 0.004f + 0.004f * R(i, 301));
            _reach = reach;
            _block = new MaterialPropertyBlock();
            _meshes = new[] { Smoke.Count > 0 ? Smoke.Mesh("LR2 fire smoke", smoke) : null, Flames.Mesh("LR2 flames", flames), Sparks.Count > 0 ? Sparks.Mesh("LR2 sparks", flames) : null };
            if (_meshes[0] != null) _smoke = LR2FireKit.Show(_parent, "Smoke", _meshes[0], LR2FireKit.Smoke);
            _flames = LR2FireKit.Show(_parent, "Flames", _meshes[1], LR2FireKit.Flames);
            if (_meshes[2] != null) _sparks = LR2FireKit.Show(_parent, "Sparks", _meshes[2], LR2FireKit.Sparks);
        }

        /// <summary>A lamp of the fires; the first is the main one. Only that one of a site has a shadow map; it is drawn when the site wakes, once more
        /// when the rubble is there (<see cref="ShadowAgain"/>), and kept.</summary>
        public void Lamp(Vector3 at, float wide, float candela, float range, bool shadow, int fire = 0)
        {
            System.Array.Resize(ref _lamps, _lamps.Length + 1);
            _lamps[_lamps.Length - 1] = new FireLamp { light = Make("Fire light", at, range, shadow), candela = candela, wide = wide, seed = _seed + 77 * (_lamps.Length - 1), fire = Mathf.Min(fire, MostFires - 1) };
        }

        /// <summary>A drum fire in the dark: a second lamp over its mouth that looks only down, so the dry ground round it is lit without
        /// the walls beside it burning white. Its shadow map is drawn once. In rain the wet ground mirrors the main lamp, and this one goes.</summary>
        public void GroundPool(Vector3 world, float share, float range)
        {
            if (_ground != null || _lamps.Length == 0 || share <= 0f) return;
            _groundShare = share;
            var l = Make("Fire ground light", _parent.InverseTransformPoint(world), range, true);
            l.type = LightType.Spot;
            l.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            l.spotAngle = 150f;
            l.innerSpotAngle = 40f;
            var hd = l.GetComponent<HDAdditionalLightData>();
            hd.affectsVolumetric = false;
            hd.SetCookie(Ring());      // none into the mouth of its own drum, which would burn white a metre under it
            hd.RequestShadowMapRendering();
            _ground = l;
        }

        private static Texture2D s_ring;
        private static Texture2D Ring()
        {
            if (s_ring != null) return s_ring;
            const int Size = 128;
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size * 2f - 1f, v = (y + 0.5f) / Size * 2f - 1f;
                    // the rim of a drum 1.5 m under the lamp is at 0.06 of the way to the edge of a 150 degree cone
                    byte s = (byte)(255f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.07f, 0.16f, Mathf.Sqrt(u * u + v * v))));
                    px[y * Size + x] = new Color32(s, s, s, 255);
                }
            s_ring = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false) { name = "LR2 fire ground ring", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            s_ring.SetPixels32(px);
            s_ring.Apply(false, true);
            return s_ring;
        }

        /// <summary>Draws the kept shadow map of the lamp once more.</summary>
        public void ShadowAgain()
        {
            foreach (var l in _lamps)
                if (l.light != null && l.light.shadows != LightShadows.None && l.light.TryGetComponent<HDAdditionalLightData>(out var hd)) hd.RequestShadowMapRendering();
        }

        /// <summary>What the light of a fire looks like on grey walls: 1, 0.40, 0.13 as light. The numbers of a colour here are those of the screen (0.47,
        /// 0.17 stood here as if they were light, which made 0.19, 0.02: a dark red lamp).</summary>
        private static readonly Color Glow = new Color(1f, 0.665f, 0.397f);
        /// <summary>The same in hard rain: the flames are cooler, their light redder.</summary>
        private static readonly Color WetGlow = new Color(1f, 0.61f, 0.34f);

        /// <summary>Which fires have the open sky over them: asked at the start and every 3 s, for a roof can fall. What changes, changes slowly.</summary>
        private void Roofs()
        {
            if (Time.unscaledTime >= _nextRoof)
            {
                _nextRoof = Time.unscaledTime + 3f;
                for (int i = 0; i < _feet.Count && i < MostFires; i++)
                {
                    _covered[i] = Indoors || LR2FireKit.Roofed(_parent.TransformPoint(_feet[i]) + Vector3.up * 1f);
                    if (!_asked) _roof[i].x = _covered[i] ? 1f : 0f;
                }
                _asked = true;
            }
            for (int i = 0; i < MostFires; i++) _roof[i].x = Mathf.MoveTowards(_roof[i].x, _covered[i] ? 1f : 0f, LR2FireKit.Delta * 0.2f);
        }

        /// <summary>0 = dry or under a roof, 1 = beaten down by rain.</summary>
        private static float Wet(float soak, float roofed)
        {
            float x = soak * (1f - roofed);
            return x * x * (3f - 2f * x);
        }

        /// <summary>For the picture run: what the rain has done to these fires.</summary>
        internal string RainReport()
        {
            Vector3 soak = LR2FireKit.Soak;
            Flames.Heights(_roof, soak.x, out float tall, out float low, out int outs, out int lows);
            float light = _lamps.Length > 0 ? 1f - 0.5f * Wet(soak.x, _roof[_lamps[0].fire].x) : 1f;
            return System.FormattableString.Invariant($"flames tall {tall:0.00} low {low:0.00} of dry ({outs} of {lows} low ones out), steam {soak.z * (1f - 0.82f * Cover):0.00}, embers dimmed {soak.y * (1f - Cover):0.00}, main light {light:0.00}, under a roof {Cover:0.00} of {_feet.Count} fires");
        }

        private Light Make(string name, Vector3 at, float range, bool shadow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_parent, false);
            go.transform.localPosition = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = Glow;
            l.range = range;
            l.lightUnit = LightUnit.Candela;
            l.intensity = 0f;
            l.shadows = shadow ? LightShadows.Soft : LightShadows.None;
            var hd = go.TryGetComponent<HDAdditionalLightData>(out var has) ? has : go.AddComponent<HDAdditionalLightData>();
            hd.fadeDistance = shadow ? 60f : 35f;
            l.shapeRadius = 0.18f;
            hd.affectsVolumetric = shadow;
            hd.volumetricDimmer = 0.3f;
            if (shadow)
            {
                hd.EnableShadows(true);
                hd.SetShadowResolutionOverride(true);
                hd.SetShadowResolution(256);
                hd.shadowNearPlane = 0.2f;
                hd.shadowFadeDistance = 35f;
                hd.shadowUpdateMode = ShadowUpdateMode.OnDemand;       // drawn when it wakes and when asked; with OnEnable HDRP does not listen to a request
            }
            if (Scenery) LR2DustLights.Also(l); else LR2DustLights.Own(l);
            return l;
        }

        public void Sound(Vector3 at, float volume, float near, float far)
        {
            LR2FireSounds.Warm();
            _volume = volume;
            _loud = new LR2FireSounds.Loop(_parent, at, near, far);
            _hiss = new LR2FireSounds.Loop(_parent, at, near * 0.7f, far * 0.6f);
        }

        public void Tick()
        {
            LR2FireKit.Tick();
            float t = LR2FireKit.Now;
            Vector3 soak = LR2FireKit.Soak;
            Roofs();
            float open = 1f - Cover, wet = Wet(soak.x, 1f - open);
            bool near = (LR2ParticleLightSync.ViewNear(_parent.position) - _parent.position).sqrMagnitude < _reach * _reach;
            // a pop: a jet out of one of the fires, sparks, a knock
            Vector4 pop = new Vector4(0f, -50f, 0f, -1f);
            float push = 0f;
            if (LR2FireKit.LastPop(t, _seed, out float age, out int which) && age < 1.4f && _feet.Count > 0)
            {
                Vector3 at = _feet[(int)(R(which, 400) * (_feet.Count - 0.01f))];
                pop = new Vector4(at.x, at.y + 0.08f, at.z, age);
                push = 0.45f * Mathf.Exp(-age * 7f) * (1f - wet);
                if (which != _popped && near && age < 0.25f && LR2FireKit.Delta > 0f && _loud != null) LR2FireSounds.Pop(_parent.TransformPoint(at), 0.5f * _volume * (1f - 0.7f * wet));
                _popped = which;
            }
            // in the dark the automatic exposure takes a part of what the fire gives; it shall be the main light of the place
            float eye = Mathf.Lerp(1f, InTheDark, WeatherSystem.Night);
            for (int i = 0; i < _lamps.Length; i++)
            {
                ref var l = ref _lamps[i];
                // in the rain: half the light, redder, and it stutters
                float k = Wet(soak.x, _roof[l.fire].x), stutter = k > 0f ? 1f + 0.45f * k * (LR2FireKit.Noise(t * 7f, l.seed + 23) - 0.5f) : 1f;
                float now = l.candela * eye * (1f - 0.5f * k) * stutter * (LR2FireKit.Flicker(t, l.wide, l.seed) + (i == 0 ? push : 0f));
                if (i == 0) Candela = now;
                if (l.light == null) continue;
                l.light.intensity = now * Gain;
                if (Mathf.Abs(k - l.red) > 0.01f) { l.red = k; l.light.color = Color.Lerp(Glow, WetGlow, k); }
                if (i == 0 && _ground != null)
                {
                    _ground.intensity = now * Gain * _groundShare * WeatherSystem.Night * (1f - k);
                    _ground.enabled = _on && _ground.intensity > 1f;
                }
            }
            if (near)
            {
                _block.SetVector(s_pop, pop);
                _block.SetVector(s_lamp, new Vector4(0.18f * Candela, 0f, 0f, 0f));      // soot in front of the flame hides most of it from the smoke
                _block.SetVectorArray(RoofId, _roof);
                if (_flames != null) _flames.SetPropertyBlock(_block);
                if (_sparks != null) _sparks.SetPropertyBlock(_block);
                if (_smoke != null) _smoke.SetPropertyBlock(_block);
            }
            if (_loud == null) return;
            // still while the time stands still (pause, end of a replay)
            if (LR2FireKit.Delta > 0f) _last = Time.unscaledTime;
            bool runs = _on && Time.unscaledTime - _last < 0.4f;
            // rain: a quieter and duller roar (the crackle is high up and goes first) and the hiss of water on hot things, loudest at first
            _loud.Tick(LR2FireSounds.FireLoop, runs ? _volume * (0.72f + 0.35f * LR2FireKit.Noise(t * 0.6f, _seed + 3)) * (1f - 0.4f * wet) : 0f, (0.96f + 0.06f * LR2FireKit.Noise(t * 0.2f, _seed + 5)) * (1f - 0.06f * wet),
                cut: wet > 0.001f ? 22000f * Mathf.Pow(0.09f, wet) : 22000f);
            float hiss = soak.z * (0.55f * open + 0.08f * (1f - open)) + Mathf.Clamp01(soak.z - soak.x) * 0.5f * open;
            _hiss.Tick(LR2FireSounds.HissLoop, runs ? _volume * hiss * (0.8f + 0.4f * LR2FireKit.Noise(t * 1.3f, _seed + 9)) : 0f);
        }

        public void Visible(bool on)
        {
            _on = on;
            if (_flames != null) _flames.enabled = on;
            if (_smoke != null) _smoke.enabled = on;
            if (_sparks != null) _sparks.enabled = on;
            foreach (var l in _lamps) if (l.light != null) l.light.enabled = on;
            if (_ground != null) _ground.enabled = on;
            if (!on) { _loud?.Stop(); _hiss?.Stop(); }
        }

        public void Drop()
        {
            if (_meshes == null) return;
            foreach (var m in _meshes) if (m != null) Object.Destroy(m);
            _meshes = null;
        }
    }
}

using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// 12-23: the water of a tank that bursts. A sheet of spray stands over the blow for a second and a half (large drops on ballistic
    /// paths and thin spray between them), a wave some 30 cm high runs out over the ground, slows down and sinks within four seconds, and
    /// the ground stays wet as far as it came (the marks of <see cref="LR2Fallout"/>, which grow with it). A function of the time since the blow
    /// alone; drops and wave are one draw call each and are gone after five seconds.
    /// </summary>
    internal sealed partial class LR2Fallout
    {
        private const int Drops = 300, Hops = 90, Dirs = 48, Across = 5, Rings = 7;
        private const float WaveFar = 14f, WaveSlows = 1.5f, WaveLife = 4.8f;

        private ParticleSystem _drops;
        private Material _dropMat, _waveMat;
        private Texture2D _dropTex;
        private GameObject _wave;
        private Mesh _waveMesh;
        private Vector3[] _waveV, _waveN;
        private readonly float[] _waveWay = new float[Dirs];
        private readonly float[] _waveGround = new float[Dirs * Rings];
        private Vector3 _spillAt, _spillAlong, _spillPush;
        private int _spillSeed;
        private float _spillFrom = -999f, _wetGrows = -1f;

        /// <summary>How far the wave has come, 0..1.</summary>
        private static float Out(float t) => 1f - Mathf.Exp(-Mathf.Max(0f, t) / WaveSlows);

        private void MakeWater(LR2FxLibrary lib)
        {
            _dropTex = DropPixels();
            _dropMat = new Material(lib.smokeLit) { name = "LR2 spilt drops", hideFlags = HideFlags.DontSave };
            _dropMat.SetTexture("_MainTex", _dropTex);
            _dropMat.SetFloat("_SoftFade", 0.05f);
            _dropMat.SetFloat("_NearFade", 0.5f);
            _dropMat.SetFloat("_AlphaScale", 1.2f);
            _dropMat.SetFloat("_LampScale", LampScale);
            _drops = System_("Drops", lib, _dropMat, Drops + Hops, 0.2f);
            var sheet = _drops.textureSheetAnimation;
            sheet.enabled = false;
            var r = _drops.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f;
            r.lengthScale = 1.6f;

            var lit = Shader.Find("HDRP/Lit");
            if (lit == null) return;
            _waveMat = new Material(lit) { name = "LR2 spilt water (runtime)", hideFlags = HideFlags.DontSave };
            _waveMat.SetColor("_BaseColor", new Color(0.17f, 0.16f, 0.14f, 1f));      // it takes the dirt of the ground with it
            _waveMat.SetFloat("_Smoothness", 0.94f);
            _waveMat.SetFloat("_Metallic", 0f);
            _waveV = new Vector3[(Dirs + 1) * Across];
            _waveN = new Vector3[_waveV.Length];
            var uv = new Vector2[_waveV.Length];
            var tan = new Vector4[_waveV.Length];
            var tri = new int[Dirs * (Across - 1) * 6];
            int k = 0;
            for (int i = 0; i <= Dirs; i++)
                for (int q = 0; q < Across; q++)
                {
                    int o = i * Across + q;
                    uv[o] = new Vector2(i * 0.5f, q * 0.4f);
                    tan[o] = new Vector4(1f, 0f, 0f, 1f);
                    _waveN[o] = Vector3.up;
                    if (i == Dirs || q == Across - 1) continue;
                    tri[k++] = o; tri[k++] = o + 1; tri[k++] = o + Across + 1;
                    tri[k++] = o; tri[k++] = o + Across + 1; tri[k++] = o + Across;
                }
            _waveMesh = new Mesh { name = "LR2 spilt water", hideFlags = HideFlags.DontSave };
            _waveMesh.MarkDynamic();
            _waveMesh.SetVertices(_waveV);
            _waveMesh.SetNormals(_waveN);
            _waveMesh.SetTangents(tan);
            _waveMesh.SetUVs(0, uv);
            _waveMesh.SetTriangles(tri, 0);
            _waveMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200f);
            _wave = new GameObject("Spilt water");
            _wave.SetActive(false);
            _wave.transform.SetParent(transform, false);
            _wave.AddComponent<MeshFilter>().sharedMesh = _waveMesh;
            var mr = _wave.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _waveMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static Texture2D DropPixels()
        {
            // one drop: light from the right, from above and from the front in RGB, as the smoke sheet has it
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, true, true) { name = "LR2 spilt drop", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s * 2f - 1f, v = (y + 0.5f) / s * 2f - 1f, r2 = u * u + v * v;
                    float a = Mathf.Clamp01((1f - r2) * 2.2f);
                    px[y * s + x] = new Color(Mathf.Clamp01(0.6f + 0.4f * u), Mathf.Clamp01(0.65f + 0.35f * v), 0.8f, a * 0.8f);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        private void FreeWater()
        {
            if (_dropMat != null) Destroy(_dropMat);
            if (_waveMat != null) Destroy(_waveMat);
            if (_dropTex != null) Destroy(_dropTex);
            if (_waveMesh != null) Destroy(_waveMesh);
        }

        private void DryWater()
        {
            _spillFrom = -999f;
            _wetGrows = -1f;
            if (_drops != null) _drops.Clear();
            if (_wave != null) _wave.SetActive(false);
        }

        /// <summary>The tank bursts.</summary>
        private void Spill(in Blow b, float since)
        {
            if (_drops == null || since > WaveLife) return;
            long from = LR2LevoClock.Begin;
            _spillAt = b.at;
            _spillAlong = b.along;
            _spillPush = b.push;
            _spillSeed = b.seed;
            _spillFrom = Time.time - since;
            for (int i = 0; i < Dirs; i++)
            {
                float a = i * Mathf.PI * 2f / Dirs;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                float want = WaveFar * R(b.seed, 900 + i / 3, 0.72f, 1f) * (1f + 0.22f * Vector3.Dot(dir, b.push));
                _waveWay[i] = Mathf.Min(want, Mathf.Max(0.6f, Way(b.at + Vector3.up * 0.35f, dir) - 0.2f));
                for (int q = 0; q < Rings; q++)
                {
                    Vector3 p = b.at + dir * (_waveWay[i] * q / (Rings - 1f));
                    _waveGround[i * Rings + q] = Physics.Raycast(p + Vector3.up * 1f, Vector3.down, out var floor, 2.6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && floor.point.y < b.at.y + 0.5f
                        ? floor.point.y : b.at.y;
                }
            }
            // thin spray between the drops: goes up, falls back, gone in two seconds
            for (int i = 0; i < 26 && _puffs.Count < MaxPuffs; i++)
            {
                float a = R(b.seed, 1000 + i, 0f, Mathf.PI * 2f);
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                _puffs.Add(new LR2FalloutCloud.Puff
                {
                    from = b.at + b.along * R(b.seed, 1030 + i, -1.3f, 1.3f), dir = dir, reach = R(b.seed, 1060 + i, 1.5f, 6.5f) * (1f + 0.4f * Vector3.Dot(dir, b.push)), born = _spillFrom, size = R(b.seed, 1090 + i, 2.6f, 4.4f),
                    high = R(b.seed, 1120 + i, 1.6f, 6.2f), alpha = 0.8f, hold = 0.7f, thins = 0.5f, life = 3.6f, falls = 1.9f, shade = 1f, look = (uint)(b.seed * 43 + i * 4999 + 9), own = new Color(0.80f, 0.84f, 0.88f, 1f)
                });
            }
            if (_wave != null) _wave.SetActive(true);
            LR2LevoClock.Took("the water bursts out", from);
        }

        private void Water(float now)
        {
            float t = now - _spillFrom;
            if (_wetGrows >= 0f) GrowWet(now);
            if (_drops == null || t > WaveLife + 0.5f || t < 0f)
            {
                if (_drops != null && _drops.particleCount > 0) _drops.Clear();
                if (_wave != null && _wave.activeSelf) _wave.SetActive(false);
                return;
            }
            int n = 0;
            var pale = new Color(0.80f, 0.85f, 0.90f, 1f);
            for (int i = 0; i < Drops; i++)
            {
                // from all of the tank's length, most of them low and wide, some high up
                float a = R(_spillSeed, i + 1200, 0f, Mathf.PI * 2f), up = R(_spillSeed, i + 1600, 0.35f, 1f) * R(_spillSeed, i + 2000, 1.5f, 10f), born = R(_spillSeed, i + 2400, 0f, 0.35f), s = t - born;
                if (s <= 0f) continue;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 v = dir * (R(_spillSeed, i + 2800, 1.2f, 7.5f) * (1f + 0.35f * Vector3.Dot(dir, _spillPush))) + Vector3.up * up;
                float grav = LR2.Core.LR2World.Gravity;
                Vector3 p = _spillAt + _spillAlong * R(_spillSeed, i + 3200, -1.4f, 1.4f) + Vector3.up * R(_spillSeed, i + 3600, 0.3f, 2.6f) + v * s + Vector3.down * (0.5f * grav * s * s);
                if (p.y < _spillAt.y) continue;
                Put(n, p, R(_spillSeed, i + 4000, 0.03f, 0.11f), new Color(pale.r, pale.g, pale.b, 0.85f), 0u);
                _p[n++].velocity = v + Vector3.down * (grav * s);
            }
            float edge = Out(t), low = Mathf.Exp(-t / 1.25f) * Mathf.Clamp01((WaveLife - t) / 0.8f);
            for (int i = 0; i < Hops && low > 0.05f; i++)
            {
                // drops that hop at the edge of the wave
                float a = R(_spillSeed, i + 4400, 0f, 1f) * Dirs, beat = t * R(_spillSeed, i + 4500, 1.8f, 3.2f) + R(_spillSeed, i + 4600, 0f, 1f), u = beat - Mathf.Floor(beat);
                int d = (int)a % Dirs;
                float ang = a * Mathf.PI * 2f / Dirs;
                var dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                Vector3 p = _spillAt + dir * (_waveWay[d] * edge + 0.5f * u) + Vector3.up * (Ground(d, edge) - _spillAt.y + (0.12f + 1.6f * u * (1f - u)) * low);
                Put(n, p, 0.05f * R(_spillSeed, i + 4700, 0.6f, 1.4f), new Color(pale.r, pale.g, pale.b, 0.8f * low), 0u);
                _p[n++].velocity = dir * 1.5f + Vector3.up * ((1f - 2f * u) * 3f * low);
            }
            _drops.SetParticles(_p, n);
            if (_wave == null) return;
            if (t > WaveLife) { if (_wave.activeSelf) _wave.SetActive(false); return; }
            Wave(t, edge, low);
        }

        private float Ground(int dir, float k)
        {
            float x = Mathf.Clamp01(k) * (Rings - 1f);
            int q = Mathf.Min(Rings - 2, (int)x);
            return Mathf.Lerp(_waveGround[dir * Rings + q], _waveGround[dir * Rings + q + 1], x - q);
        }

        // from behind the crest to its foot: how far back (m), how high
        private static readonly float[] s_back = { 2.6f, 1.3f, 0.45f, 0.12f, 0f }, s_high = { -0.03f, 0.5f, 1f, 0.55f, -0.04f };

        private void Wave(float t, float edge, float low)
        {
            for (int i = 0; i <= Dirs; i++)
            {
                int d = i % Dirs;
                float a = d * Mathf.PI * 2f / Dirs, far = Mathf.Max(0.3f, _waveWay[d] * edge), crest = 0.30f * low * R(_spillSeed, 4800 + d / 2, 0.55f, 1.25f) * (0.85f + 0.15f * Mathf.Sin(t * 7f + d * 1.9f));
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                for (int q = 0; q < Across; q++)
                {
                    float r = Mathf.Max(0f, far - s_back[q]);
                    Vector3 p = _spillAt + dir * r;
                    // sinks into the ground as it dies out
                    p.y = Ground(d, r / Mathf.Max(0.1f, _waveWay[d])) + 0.012f + crest * s_high[q] - 0.05f * (1f - Mathf.Clamp01(low * 4f));
                    _waveV[i * Across + q] = p;
                }
                var side = new Vector3(dir.z, 0f, -dir.x);
                for (int q = 0; q < Across; q++)
                {
                    Vector3 along = _waveV[i * Across + Mathf.Min(Across - 1, q + 1)] - _waveV[i * Across + Mathf.Max(0, q - 1)], n = Vector3.Cross(along, side).normalized;
                    _waveN[i * Across + q] = n.y < 0f ? -n : n.y > 0f ? n : Vector3.up;
                }
            }
            _waveMesh.SetVertices(_waveV);
            _waveMesh.SetNormals(_waveN);
        }

        /// <summary>The wet ground grows with the wave and stays.</summary>
        private void GrowWet(float now)
        {
            float t = now - _wetGrows, k = Mathf.Lerp(0.22f, 1f, Out(t * 1.15f));
            for (int i = 0; i < _marksUsed; i++)
            {
                float size = _markSize[i] * k;
                _marks[i].size = new Vector3(size, size, 1.3f);
            }
            if (t > 9f) _wetGrows = -1f;
        }
    }
}

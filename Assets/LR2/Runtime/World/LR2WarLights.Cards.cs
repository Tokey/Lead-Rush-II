using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2WarLights
    {
        /// <summary>Everything that glows: flat cards in one mesh, written anew every frame, added to the picture. The values are far
        /// over white, so that a lamp reaches the top of an HDR screen and the bloom makes its halo.</summary>
        private sealed partial class Runner
        {
            private Mesh _cards;
            private readonly Vector3[] _cv = new Vector3[Cards * 4];
            private readonly Color[] _cc = new Color[Cards * 4];
            private readonly Vector2[] _cu = new Vector2[Cards * 4];
            private int _n, _last;

            private void BuildCards()
            {
                var shader = Shader.Find("LR2/ParticleUnlit");
                if (shader == null) return;
                var tex = Atlas();
                var mat = new Material(shader) { name = "LR2 war glow", hideFlags = HideFlags.HideAndDontSave };
                mat.SetTexture("_MainTex", tex);
                mat.SetColor("_Color", Color.white);
                mat.SetFloat("_Intensity", 1f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.One);
                mat.SetFloat("_SoftFade", 0.12f);
                mat.renderQueue = (int)RenderQueue.Transparent - 2;       // smoke and rain lie over it
                _cards = new Mesh { name = "LR2 war glow", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt16 };
                _cards.MarkDynamic();
                var tri = new int[Cards * 6];
                for (int i = 0; i < Cards; i++)
                {
                    int v = i * 4, k = i * 6;
                    tri[k] = v; tri[k + 1] = v + 2; tri[k + 2] = v + 1; tri[k + 3] = v; tri[k + 4] = v + 3; tri[k + 5] = v + 2;
                }
                _cards.SetVertices(_cv);
                _cards.SetColors(_cc);
                _cards.SetUVs(0, _cu);
                _cards.SetTriangles(tri, 0, false);
                _cards.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
                var go = new GameObject("War glow") { layer = LR2.Core.LR2Layers.Debris };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = _cards;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.rayTracingMode = RayTracingMode.Off;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                _owned.Add(mat); _owned.Add(_cards); _owned.Add(tex);
            }

            private static Texture2D Atlas()
            {
                const int s = 128;
                var tex = new Texture2D(s * 5, s, TextureFormat.RGBA32, true, true) { name = "LR2 war glow", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                var px = new Color32[s * 5 * s];
                for (int y = 0; y < s; y++)
                    for (int x = 0; x < s; x++)
                    {
                        float u = (x + 0.5f) / s * 2f - 1f, v = (y + 0.5f) / s * 2f - 1f, r = Mathf.Sqrt(u * u + v * v);
                        float glow = Mathf.Exp(-r * r * 4.5f) * Mathf.Clamp01(1f - r) + 0.25f * Mathf.Pow(Mathf.Clamp01(1f - r), 3f);
                        float core = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.95f, r));
                        float along = (x + 0.5f) / s;
                        float streaks = 0.75f + 0.5f * Mathf.PerlinNoise(v * 5f + 3.1f, along * 1.5f);
                        float beam = Mathf.Exp(-v * v * 4f) * Mathf.Clamp01(1f - Mathf.Abs(v)) * Mathf.Pow(1f - along, 1.3f) * Mathf.Clamp01(along * 30f) * streaks;
                        float n = Mathf.PerlinNoise(u * 3.2f + 17f, v * 3.2f + 5f) + 0.5f * Mathf.PerlinNoise(u * 8f, v * 8f + 9f) - 0.25f;
                        float ridge = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(n - 0.5f) * 5f), 2f);
                        float crack = (ridge + 0.18f * Mathf.Clamp01(n - 0.45f)) * Mathf.Clamp01((1f - r) * 2.2f);
                        px[y * s * 5 + x] = Alpha(glow);
                        px[y * s * 5 + s + x] = Alpha(core);
                        px[y * s * 5 + 2 * s + x] = Alpha(beam);
                        px[y * s * 5 + 3 * s + x] = Alpha(crack);
                        // a cloud: lumps with a ragged edge, gone well before the sides
                        float lumps = Mathf.PerlinNoise(u * 2.1f + 31f, v * 2.6f + 2f) * 0.6f + Mathf.PerlinNoise(u * 5f + 4f, v * 6f) * 0.28f + Mathf.PerlinNoise(u * 13f, v * 13f + 7f) * 0.14f;
                        float cloud = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.36f, 0.72f, lumps)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - r) * 1.5f));
                        px[y * s * 5 + 4 * s + x] = Alpha(cloud);
                    }
                tex.SetPixels32(px);
                tex.Apply(true, true);
                return tex;
            }

            private static Color32 Alpha(float a) => new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));

            private void Card(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour, int cell)
            {
                if (_n >= Cards) return;
                int v = _n * 4;
                _cv[v] = a; _cv[v + 1] = b; _cv[v + 2] = c; _cv[v + 3] = d;
                colour.a = 1f;
                _cc[v] = _cc[v + 1] = _cc[v + 2] = _cc[v + 3] = colour;
                float u0 = cell * 0.2f + 0.002f, u1 = (cell + 1) * 0.2f - 0.002f;
                _cu[v] = new Vector2(u0, 0f); _cu[v + 1] = new Vector2(u1, 0f); _cu[v + 2] = new Vector2(u1, 1f); _cu[v + 3] = new Vector2(u0, 1f);
                _n++;
            }

            /// <summary>A card that faces the eye. Never under about a pixel and a half: a far lamp stays a point of light.</summary>
            private void Spot(Vector3 at, float radius, Color colour, int cell)
            {
                float d = (at - _view).magnitude;
                radius = Mathf.Max(radius, d * 0.0013f);
                Vector3 x = _right * radius, y = _up * radius;
                Card(at - x - y, at + x - y, at + x + y, at - x + y, colour, cell);
            }

            /// <summary>A card along a line, turned about it to face the eye: a beam, a tracer.</summary>
            private void Streak(Vector3 a, Vector3 b, float wideA, float wideB, Color colour, int cell)
            {
                Vector3 side = Vector3.Cross(b - a, (a + b) * 0.5f - _view);
                if (side.sqrMagnitude < 1e-8f) return;
                side.Normalize();
                Card(a - side * wideA, b - side * wideB, b + side * wideB, a + side * wideA, colour, cell);
            }

            /// <summary>A card that lies as it was put: half widths along two axes.</summary>
            private void Flat(Vector3 at, Vector3 x, Vector3 y, Color colour, int cell) =>
                Card(at - x - y, at + x - y, at + x + y, at - x + y, colour, cell);

            private void ShowCards()
            {
                if (_cards == null) return;
                // the whole array every time (a shorter write would shrink the mesh under its triangles); unused cards are folded to a point
                if (_n == 0 && _last == 0) return;
                for (int i = _n * 4; i < _last * 4; i++) _cv[i] = Vector3.zero;
                _last = _n;
                const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
                _cards.SetVertices(_cv, 0, _cv.Length, quiet);
                _cards.SetColors(_cc, 0, _cc.Length, quiet);
                _cards.SetUVs(0, _cu, 0, _cu.Length, quiet);
            }
        }
    }
}

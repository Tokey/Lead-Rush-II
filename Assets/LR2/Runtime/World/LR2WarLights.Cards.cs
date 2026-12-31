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
            private struct Corner { public Vector3 at; public Color colour; public Vector2 uv; }

            private Mesh _cards;
            private readonly Corner[] _cv = new Corner[Cards * 4];
            private int _n, _last;
            // what stands far off (the skyline's glow, the cloud) is a mesh of its own, drawn before the smoke columns; the near glows after
            private const int FarCards = 160;
            private Mesh _farCards;
            private readonly Corner[] _fv = new Corner[FarCards * 4];
            private int _fn, _flast;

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
                var far = new Material(mat) { name = "LR2 war glow far", hideFlags = HideFlags.HideAndDontSave, renderQueue = (int)RenderQueue.Transparent - 4 };
                _cards = CardMesh(mat, _cv, "War glow");
                _farCards = CardMesh(far, _fv, "War glow far");
                _owned.Add(mat); _owned.Add(far); _owned.Add(tex);
            }

            private Mesh CardMesh(Material mat, Corner[] at, string name)
            {
                int count = at.Length / 4;
                var mesh = new Mesh { name = "LR2 " + name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt16 };
                mesh.MarkDynamic();
                var tri = new int[count * 6];
                for (int i = 0; i < count; i++)
                {
                    int v = i * 4, k = i * 6;
                    tri[k] = v; tri[k + 1] = v + 2; tri[k + 2] = v + 1; tri[k + 3] = v; tri[k + 4] = v + 3; tri[k + 5] = v + 2;
                }
                mesh.SetVertexBufferParams(at.Length,
                    new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                    new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
                mesh.SetVertexBufferData(at, 0, 0, at.Length);
                mesh.SetTriangles(tri, 0, false);
                if (LR2.Core.LR2Tweaks.On("LiveCardsOnly")) mesh.SetSubMesh(0, new SubMeshDescriptor(0, 0), Quiet);
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
                var go = new GameObject(name) { layer = LR2.Core.LR2Layers.Debris };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.rayTracingMode = RayTracingMode.Off;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                _owned.Add(mesh);
                return mesh;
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
                Vector3 middle = (a + c) * 0.5f;
                bool far = middle.x * middle.x + middle.z * middle.z > 150f * 150f;
                if (far ? _fn >= FarCards : _n >= Cards) return;
                int v = (far ? _fn : _n) * 4;
                var to = far ? _fv : _cv;
                colour.a = 1f;
                float u0 = cell * 0.2f + 0.002f, u1 = (cell + 1) * 0.2f - 0.002f;
                to[v] = new Corner { at = a, colour = colour, uv = new Vector2(u0, 0f) };
                to[v + 1] = new Corner { at = b, colour = colour, uv = new Vector2(u1, 0f) };
                to[v + 2] = new Corner { at = c, colour = colour, uv = new Vector2(u1, 1f) };
                to[v + 3] = new Corner { at = d, colour = colour, uv = new Vector2(u0, 1f) };
                if (far) _fn++; else _n++;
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

            /// <summary>A beam that widens. One card for it showed ruled edges through the air (a card with unequal ends shears its
            /// picture along the diagonal, most when it passes near the eye), so it is made of short pieces, two across, that
            /// fade out close to the eye.</summary>
            private void Fan(Vector3 from, Vector3 to, float wideA, float wideB, Color colour, int cell)
            {
                const int pieces = 7;
                float u0 = cell * 0.2f + 0.002f, u1 = (cell + 1) * 0.2f - 0.002f;
                Vector3 a = from, sa = Vector3.zero;
                float wa = wideA, ua = u0;
                Color ca = default;
                for (int i = 0; i <= pieces; i++)
                {
                    float k = i / (float)pieces;
                    Vector3 b = Vector3.Lerp(from, to, k);
                    Vector3 sb = Vector3.Cross(to - from, b - _view).normalized;
                    float wb = Mathf.Lerp(wideA, wideB, k), ub = Mathf.Lerp(u0, u1, k);
                    Color cb = colour * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.5f, 7f, (b - _view).magnitude));
                    cb.a = 1f;
                    if (i > 0)
                    {
                        Piece(a - sa * wa, b - sb * wb, b, a, ca, cb, ua, ub, 0f, 0.5f);
                        Piece(a, b, b + sb * wb, a + sa * wa, ca, cb, ua, ub, 0.5f, 1f);
                    }
                    a = b; sa = sb; wa = wb; ua = ub; ca = cb;
                }
            }

            /// <summary>One card of a fan: a and d at one station of the beam, b and c at the next.</summary>
            private void Piece(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color near, Color next, float u0, float u1, float v0, float v1)
            {
                Vector3 middle = (a + c) * 0.5f;
                bool far = middle.x * middle.x + middle.z * middle.z > 150f * 150f;
                if (far ? _fn >= FarCards : _n >= Cards) return;
                int v = (far ? _fn : _n) * 4;
                var to = far ? _fv : _cv;
                to[v] = new Corner { at = a, colour = near, uv = new Vector2(u0, v0) };
                to[v + 1] = new Corner { at = b, colour = next, uv = new Vector2(u1, v0) };
                to[v + 2] = new Corner { at = c, colour = next, uv = new Vector2(u1, v1) };
                to[v + 3] = new Corner { at = d, colour = near, uv = new Vector2(u0, v1) };
                if (far) _fn++; else _n++;
            }

            /// <summary>A card that lies as it was put: half widths along two axes.</summary>
            private void Flat(Vector3 at, Vector3 x, Vector3 y, Color colour, int cell) =>
                Card(at - x - y, at + x - y, at + x + y, at - x + y, colour, cell);

            private void ShowCards()
            {
                Show(_cards, _cv, _n, ref _last);
                Show(_farCards, _fv, _fn, ref _flast);
            }

            private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

            /// <summary>The buffer keeps its full size; only the live cards are written and only they are drawn
            /// (<c>-lr2NoLiveCardsOnly</c>: all of it, unused cards folded to a point).</summary>
            private static void Show(Mesh mesh, Corner[] at, int n, ref int last)
            {
                if (mesh == null || (n == 0 && last == 0)) return;
                if (LR2.Core.LR2Tweaks.On("LiveCardsOnly"))
                {
                    if (n > 0) mesh.SetVertexBufferData(at, 0, 0, n * 4, 0, Quiet);
                    mesh.SetSubMesh(0, new SubMeshDescriptor(0, n * 6), Quiet);
                }
                else
                {
                    for (int i = n * 4; i < last * 4; i++) at[i] = default;
                    mesh.SetVertexBufferData(at, 0, 0, at.Length, 0, Quiet);
                }
                last = n;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B420 (owner: "the water tower and the other objects look too flat and low poly"): what makes the large things look built and
    /// fought over: surfaces put together at load from the photographed rust that the maps already carry, and the shapes to hang them
    /// on. For the eye only: no collider, no change to play. <c>-lr2NoBigDetail</c> shows them as before.
    /// </summary>
    internal static partial class LR2BigDetail
    {
        public static bool On => !LR2RunFlags.HasFlag("-lr2NoBigDetail");

        /// <summary>A photographed surface read back into numbers, so it can be laid at its real size by hand.</summary>
        internal sealed class Photo
        {
            public Color32[] px;
            public int size;
            public float metres = 2.4f;     // what the picture covers

            /// <summary>The same over a texel <paramref name="wide"/> metres across: four looks averaged, so large texels do not sparkle.</summary>
            public Color32 Over(float u, float v, float wide)
            {
                float q = wide * 0.25f;
                Color32 a = At(u - q, v - q), b = At(u + q, v - q), c = At(u - q, v + q), d = At(u + q, v + q);
                return new Color32((byte)((a.r + b.r + c.r + d.r) / 4), (byte)((a.g + b.g + c.g + d.g) / 4), (byte)((a.b + b.b + c.b + d.b) / 4), 255);
            }

            /// <summary>At (u, v) metres, tiled.</summary>
            public Color32 At(float u, float v)
            {
                int x = Mathf.FloorToInt(u / metres * size) % size, y = Mathf.FloorToInt(v / metres * size) % size;
                if (x < 0) x += size;
                if (y < 0) y += size;
                return px[y * size + x];
            }
        }

        private static Photo s_rust;

        // two surfaces at a time on a third of the processor: with every core painting, the frames of the load stalled
        private static readonly System.Threading.SemaphoreSlim s_painters = new System.Threading.SemaphoreSlim(3);
        private static readonly ParallelOptions Some = new ParallelOptions { MaxDegreeOfParallelism = Mathf.Max(2, Environment.ProcessorCount / 4) };
        private static Material s_template;

        private static Material Source()
        {
            if (s_template != null) return s_template;
            Material best = null;
            int rank = 9;
            string[] wanted = { "M_LR2_TR_RustPaint", "M_LR2_Rust", "M_LR2_RS_CraneYellow", "M_LR2_DarkMetal" };
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                for (int i = 0; i < wanted.Length && i < rank; i++)
                    if (m.name == wanted[i] && m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") != null) { best = m; rank = i; }
            return s_template = best;
        }

        private static TaskCompletionSource<bool> s_rustReady;

        /// <summary>The photographed rust (rusty paint of the range walls), read once; computed grain where a map has none.
        /// It comes back from the graphics card a few frames after it is asked for: only painting (off the main thread, started
        /// when it is there) may look into it.</summary>
        internal static Photo Rust()
        {
            if (s_rust != null) return s_rust;
            var from = Source();
            var tex = from != null ? from.GetTexture("_BaseColorMap") : null;
            const int size = 1024;
            var photo = s_rust = new Photo { size = size };
            var ready = s_rustReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Grain() => Task.Run(() =>
            {
                var px = new Color32[size * size];
                Color32 dark = new Color(0.2f, 0.11f, 0.07f), light = new Color(0.48f, 0.29f, 0.17f);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++) px[y * size + x] = Color32.Lerp(dark, light, Fbm(x / (float)size, y / (float)size, 8, 5, 3));
                photo.px = px;
                ready.TrySetResult(true);
            });
            if (tex == null) { Grain(); return photo; }
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var was = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = was;
            AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, got =>
            {
                RenderTexture.ReleaseTemporary(rt);
                if (got.hasError) { Grain(); return; }
                photo.px = got.GetData<Color32>().ToArray();
                ready.TrySetResult(true);
            });
            return photo;
        }

        /// <summary>Everything made for one thing: destroyed with it. It also puts the painted pictures on, one a frame.</summary>
        internal sealed class Owned : MonoBehaviour
        {
            internal readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
            private readonly List<(Task task, Action[] steps)> _later = new List<(Task, Action[])>();
            private readonly Queue<Action> _uploads = new Queue<Action>();

            /// <summary><paramref name="work"/> off the main thread once the photograph is there, then the steps, one a frame.</summary>
            internal void Later(Action work, params Action[] steps)
            {
                async Task InTurn(Task first)
                {
                    await first.ConfigureAwait(false);
                    await s_painters.WaitAsync().ConfigureAwait(false);
                    try { work(); }
                    finally { s_painters.Release(); }
                }
                var ready = s_rustReady != null ? (Task)s_rustReady.Task : Task.CompletedTask;
                _later.Add((Task.Run(() => InTurn(ready)), steps));
            }

            /// <summary>The numbers of a shape, on a thread of their own (behind no painting), then the step that makes it.</summary>
            internal void Shape(Action work, Action done) =>
                _later.Add((Task.Factory.StartNew(work, TaskCreationOptions.LongRunning), new[] { done }));

            private void Update()
            {
                for (int i = _later.Count - 1; i >= 0; i--)
                {
                    if (!_later[i].task.IsCompleted) continue;
                    var (task, steps) = _later[i];
                    _later.RemoveAt(i);
                    if (task.IsFaulted) Debug.LogWarning("[LR2] big detail: a surface failed: " + task.Exception);
                    else foreach (var s in steps) _uploads.Enqueue(s);
                }
                if (_uploads.Count > 0) _uploads.Dequeue()();      // one upload a frame
            }

            private void OnDestroy()
            {
                foreach (var o in made) if (o != null) Destroy(o);
                made.Clear();
            }
        }

        internal static Owned OwnerOn(GameObject go) => go.TryGetComponent(out Owned o) ? o : go.AddComponent<Owned>();

        private static Texture2D Tex(Owned by, bool srgb, Color32 flat)
        {
            // a few texels until the picture is painted (filling the full size here costs the frame)
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, true, !srgb) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, filterMode = FilterMode.Trilinear };
            var px = new Color32[16];
            for (int i = 0; i < 16; i++) px[i] = flat;
            t.SetPixels32(px);
            t.Apply(true, false);
            by.made.Add(t);
            return t;
        }

        /// <summary>The picture and its smaller copies, each the average of four texels of the one before.</summary>
        private static List<Color32[]> Mips(Color32[] px, int w, int h)
        {
            var all = new List<Color32[]> { px };
            while (w > 1 || h > 1)
            {
                int nw = Mathf.Max(1, w / 2), nh = Mathf.Max(1, h / 2), dx = w > 1 ? 1 : 0, dy = h > 1 ? w : 0;
                var from = all[all.Count - 1];
                var to = new Color32[nw * nh];
                for (int y = 0; y < nh; y++)
                    for (int x = 0; x < nw; x++)
                    {
                        int i = y * (h > 1 ? 2 : 1) * w + x * (w > 1 ? 2 : 1);
                        Color32 a = from[i], b = from[i + dx], c = from[i + dy], d = from[i + dy + dx];
                        to[y * nw + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) / 4), (byte)((a.g + b.g + c.g + d.g + 2) / 4),
                            (byte)((a.b + b.b + c.b + d.b + 2) / 4), (byte)((a.a + b.a + c.a + d.a + 2) / 4));
                    }
                all.Add(to);
                w = nw; h = nh;
            }
            return all;
        }

        private static void Put(Texture2D t, int w, int h, List<Color32[]> mips)
        {
            t.Reinitialize(w, h);
            if (t.mipmapCount == mips.Count)
            {
                for (int i = 0; i < mips.Count; i++) t.SetPixelData(mips[i], i);
                t.Apply(false, true);
            }
            else { t.SetPixels32(mips[0]); t.Apply(true, true); }
        }

        /// <summary>The fine grain that all painted steel shares, 0.6 m to the tile: paint skin, pits, hairline scratches. Close up
        /// the large picture has nothing left to show; this does.</summary>
        private static Texture2D s_grain;
        private const float GrainTile = 0.6f;

        private static Texture2D Grain(Owned by)
        {
            if (s_grain != null) return s_grain;
            const int n = 512;
            var t = s_grain = new Texture2D(4, 4, TextureFormat.RGBA32, true, true) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, filterMode = FilterMode.Trilinear, name = "LR2 steel grain" };
            var none = new Color32[16];
            for (int i = 0; i < 16; i++) none[i] = new Color32(128, 128, 128, 128);
            t.SetPixels32(none);
            t.Apply(true, false);
            // shared by every map and by the drone's paint, which outlives maps: it has a home of its own, else the first
            // map that asked took it with it when it was unloaded
            var home = new GameObject("[LR2 steel grain]");
            UnityEngine.Object.DontDestroyOnLoad(home);
            by = OwnerOn(home);
            by.made.Add(t);
            List<Color32[]> mips = null;
            by.Later(() =>
            {
                var high = new float[n * n];
                var tone = new float[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = x / (float)n, v = y / (float)n;
                        float skin = Fbm(u, v, 40, 40, 201), pit = Fbm(u, v, 96, 96, 202), fleck = Noise(u, v, 256, 256, 203), mottle = Fbm(u, v, 9, 9, 204);
                        float hole = Step(0.66f, 0.8f, pit);
                        high[y * n + x] = (skin - 0.5f) * 0.0009f - hole * 0.0011f;
                        tone[y * n + x] = 0.5f + (mottle - 0.5f) * 0.3f + (fleck - 0.5f) * 0.22f - hole * 0.2f + Step(0.9f, 0.98f, fleck) * 0.16f;
                    }
                var r = new System.Random(205);
                for (int k = 0; k < 220; k++)
                {
                    float x = (float)r.NextDouble() * n, y = (float)r.NextDouble() * n, a = (float)(r.NextDouble() * 6.28), len = 6f + (float)(r.NextDouble() * r.NextDouble()) * 90f;
                    float cx = Mathf.Cos(a), cy = Mathf.Sin(a), bright = r.Next(3) == 0 ? -0.16f : 0.2f;
                    for (int q = 0; q < len; q++)
                    {
                        int i = (Mathf.FloorToInt(y + cy * q) % n + n) % n * n + (Mathf.FloorToInt(x + cx * q) % n + n) % n;
                        tone[i] += bright * (1f - q / len);
                        high[i] -= 0.0004f * (1f - q / len);
                    }
                }
                float per = n / GrainTile * 0.5f;
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float a = Mathf.Clamp((high[y * n + (x + 1) % n] - high[y * n + (x + n - 1) % n]) * per, -1.5f, 1.5f);
                        float b = Mathf.Clamp((high[(y + 1) % n * n + x] - high[(y + n - 1) % n * n + x]) * per, -1.5f, 1.5f);
                        float l = 1f / Mathf.Sqrt(a * a + b * b + 1f), g = Mathf.Clamp01(tone[y * n + x]);
                        px[y * n + x] = new Color32((byte)(g * 255f), (byte)(127.5f - b * l * 127.5f), (byte)(Mathf.Clamp01(0.5f + (g - 0.5f) * 0.7f) * 255f), (byte)(127.5f - a * l * 127.5f));
                    }
                mips = Mips(px, n, n);
            }, () => Put(t, n, n, mips));
            return t;
        }

        /// <summary>A material whose three pictures are painted off the main thread by <paramref name="paint"/>. The textures are on it
        /// from the start, small and flat, and filled when ready: the weather works on copies of the materials, and a copy shares them.
        /// <paramref name="covers"/>: the size of one tile in the mesh's coordinates (metres), (1, 1) for a sheet laid 0..1.</summary>
        internal static Material Painted(Owned by, string name, Sheet sheet, Vector2 covers, Color meanwhile, Action paint)
        {
            var src = Source();
            if (src == null) return null;
            var m = new Material(src) { name = "LR2 big " + name, hideFlags = HideFlags.DontSave };
            by.made.Add(m);
            Texture2D bc = Tex(by, true, meanwhile), n = Tex(by, false, new Color32(128, 128, 255, 255)), mask = Tex(by, false, new Color32(0, 255, 255, 70));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_UVBase", 0f);
            m.SetVector("_UVMappingMask", new Vector4(1f, 0f, 0f, 0f));
            m.SetTexture("_BaseColorMap", bc);
            m.SetTexture("_NormalMap", n);
            m.SetTexture("_MaskMap", mask);
            var tile = new Vector2(1f / covers.x, 1f / covers.y);
            foreach (var p in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap" }) { m.SetTextureScale(p, tile); m.SetTextureOffset(p, Vector2.zero); }
            m.SetTexture("_DetailMap", Grain(by));
            m.SetTextureScale("_DetailMap", new Vector2(sheet.wide / covers.x / GrainTile, sheet.tall / covers.y / GrainTile));
            m.SetTextureOffset("_DetailMap", Vector2.zero);
            m.SetFloat("_LinkDetailsWithBase", 0f);
            m.SetFloat("_UVDetail", 0f);
            m.SetVector("_UVDetailsMappingMask", new Vector4(1f, 0f, 0f, 0f));
            m.SetFloat("_DetailAlbedoScale", 0.9f);
            m.SetFloat("_DetailNormalScale", 1f);
            m.SetFloat("_DetailSmoothnessScale", 0.8f);
            m.SetFloat("_NormalScale", 1f);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            HDMaterial.ValidateMaterial(m);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            List<Color32[]> colour = null, normals = null, masks = null;
            by.Later(() =>
                {
                    sheet.Take();
                    paint();
                    colour = Mips(sheet.colour, sheet.w, sheet.h);
                    normals = Mips(sheet.Normals(), sheet.w, sheet.h);
                    masks = Mips(sheet.Mask(), sheet.w, sheet.h);
                },
                () => Put(bc, sheet.w, sheet.h, colour),
                () => Put(n, sheet.w, sheet.h, normals),
                () =>
                {
                    Put(mask, sheet.w, sheet.h, masks);
                    Debug.Log($"[LR2] big detail: surface \"{name}\" {sheet.w}x{sheet.h} painted {clock.ElapsedMilliseconds} ms after it was asked for");
                });
            return m;
        }
    }
}

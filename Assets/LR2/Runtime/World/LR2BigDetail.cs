using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;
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

        /// <summary>The photographed rust (rusty paint of the range walls), read once; computed grain where a map has none.</summary>
        internal static Photo Rust()
        {
            if (s_rust != null) return s_rust;
            var from = Source();
            var tex = from != null ? from.GetTexture("_BaseColorMap") : null;
            const int size = 1024;
            if (tex != null)
            {
                var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var was = RenderTexture.active;
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var read = new Texture2D(size, size, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                RenderTexture.active = was;
                RenderTexture.ReleaseTemporary(rt);
                s_rust = new Photo { px = read.GetPixels32(), size = size };
                UnityEngine.Object.Destroy(read);
            }
            else
            {
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float n = Fbm(x / (float)size, y / (float)size, 8, 5, 3);
                        px[y * size + x] = (Color32)Color.Lerp(new Color(0.2f, 0.11f, 0.07f), new Color(0.48f, 0.29f, 0.17f), n);
                    }
                s_rust = new Photo { px = px, size = size };
            }
            return s_rust;
        }

        /// <summary>Everything made for one thing: destroyed with it. It also puts the painted pictures on, one a frame.</summary>
        internal sealed class Owned : MonoBehaviour
        {
            internal readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
            private readonly List<(Task task, Action done)> _later = new List<(Task, Action)>();

            internal void Later(Action work, Action done) => _later.Add((Task.Run(work), done));

            private void Update()
            {
                for (int i = _later.Count - 1; i >= 0; i--)
                {
                    if (!_later[i].task.IsCompleted) continue;
                    var (task, done) = _later[i];
                    _later.RemoveAt(i);
                    if (task.IsFaulted) Debug.LogWarning("[LR2] big detail: a surface failed: " + task.Exception);
                    else done();
                    break;      // one upload a frame
                }
            }

            private void OnDestroy()
            {
                foreach (var o in made) if (o != null) Destroy(o);
                made.Clear();
            }
        }

        internal static Owned OwnerOn(GameObject go) => go.TryGetComponent(out Owned o) ? o : go.AddComponent<Owned>();

        private static Texture2D Tex(Owned by, int w, int h, bool srgb)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, !srgb) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8, filterMode = FilterMode.Trilinear };
            by.made.Add(t);
            return t;
        }

        /// <summary>A material whose three pictures are painted off the main thread by <paramref name="paint"/>. The textures are on it
        /// from the start, flat, and filled when ready: the weather works on copies of the materials, and a copy shares them.
        /// <paramref name="covers"/>: the size of one tile in the mesh's coordinates (metres), (1, 1) for a sheet laid 0..1.</summary>
        internal static Material Painted(Owned by, string name, Sheet sheet, Vector2 covers, Color meanwhile, Action paint)
        {
            var src = Source();
            if (src == null) return null;
            var m = new Material(src) { name = "LR2 big " + name, hideFlags = HideFlags.DontSave };
            by.made.Add(m);
            Texture2D Flat(bool srgb, Color32 c)
            {
                var t = Tex(by, sheet.w, sheet.h, srgb);
                var px = new Color32[sheet.w * sheet.h];
                for (int i = 0; i < px.Length; i++) px[i] = c;
                t.SetPixels32(px);
                t.Apply(true, false);
                return t;
            }
            Texture2D bc = Flat(true, meanwhile), n = Flat(false, new Color32(128, 128, 255, 255)), mask = Flat(false, new Color32(0, 255, 0, 70));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_UVBase", 0f);
            m.SetVector("_UVMappingMask", new Vector4(1f, 0f, 0f, 0f));
            m.SetTexture("_DetailMap", null);
            m.SetTexture("_BaseColorMap", bc);
            m.SetTexture("_NormalMap", n);
            m.SetTexture("_MaskMap", mask);
            var tile = new Vector2(1f / covers.x, 1f / covers.y);
            foreach (var p in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap" }) { m.SetTextureScale(p, tile); m.SetTextureOffset(p, Vector2.zero); }
            m.SetFloat("_NormalScale", 1f);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            HDMaterial.ValidateMaterial(m);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            by.Later(paint, () =>
            {
                bc.SetPixels32(sheet.colour); bc.Apply(true, true);
                n.SetPixels32(sheet.Normals()); n.Apply(true, true);
                mask.SetPixels32(sheet.Mask()); mask.Apply(true, true);
                Debug.Log($"[LR2] big detail: surface \"{name}\" {sheet.w}x{sheet.h} painted {clock.ElapsedMilliseconds} ms after it was asked for");
            });
            return m;
        }
    }
}

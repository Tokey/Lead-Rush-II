using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // The map's stains, rust and cracks take their outline from one quarter of a shared mask picture, and several shapes run
        // up to the side of their quarter: on the wall that side shows as a dead straight cut through the patch. The masks are
        // copied once with every quarter's border torn away unevenly, and the materials get the copies. -lr2NoDecalEdges keeps them.

        private static readonly Dictionary<(Texture, float), Texture2D> s_tornMasks = new Dictionary<(Texture, float), Texture2D>();

        private static void BuildDecalEdges(Scene_ map)
        {
            var waiting = new List<(Material mat, Texture mask, float cell)>();
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var d in root.GetComponentsInChildren<DecalProjector>(true))
                {
                    var m = d.material;
                    // the maps' own decal graph: opacity is the red of the mask, one cell of it "_Scale" wide
                    if (m == null || !m.HasProperty("_MaskMap") || !m.HasProperty("_OffsetUV") || !m.HasProperty("_Scale")) continue;
                    if (m.HasProperty("_MaskFromBaseMap") && m.GetFloat("_MaskFromBaseMap") > 0.5f) continue;
                    var mask = m.GetTexture("_MaskMap");
                    if (mask == null || waiting.Exists(w => w.mat == m) || s_tornMasks.ContainsValue(mask as Texture2D)) continue;
                    waiting.Add((m, mask, Mathf.Clamp(m.GetFloat("_Scale"), 0.25f, 1f)));
                }
            if (waiting.Count == 0) return;
            map.tearing = true;
            var tearer = map.home.gameObject.AddComponent<Tearer>();
            tearer.StartCoroutine(Tear(tearer, map, waiting));
        }

        private sealed class Tearer : MonoBehaviour
        {
            internal RenderTexture reading;     // held over the frames of a read back: an unload stops the coroutine in between
            private void OnDestroy() { if (reading != null) RenderTexture.ReleaseTemporary(reading); }
        }

        private static IEnumerator Tear(Tearer tearer, Scene_ map, List<(Material mat, Texture mask, float cell)> waiting)
        {
            int made = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var (mat, mask, cell) in waiting)
            {
                if (!s_tornMasks.TryGetValue((mask, cell), out var torn) || torn == null)
                {
                    int w = Mathf.Min(mask.width, 2048), h = Mathf.Min(mask.height, 2048);
                    bool srgb = GraphicsFormatUtility.IsSRGBFormat(mask.graphicsFormat);
                    var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
                    var was = RenderTexture.active;
                    Graphics.Blit(mask, rt);
                    RenderTexture.active = was;
                    var read = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32);
                    tearer.reading = rt;
                    while (!read.done) yield return null;
                    tearer.reading = null;
                    RenderTexture.ReleaseTemporary(rt);
                    if (read.hasError) continue;
                    var from = read.GetData<Color32>().ToArray();
                    // one channel has no sRGB kind: the copy holds what the card would have decoded
                    var level = new byte[256];
                    for (int i = 0; i < 256; i++) level[i] = (byte)Mathf.RoundToInt((srgb ? Mathf.GammaToLinearSpace(i / 255f) : i / 255f) * 255f);
                    var work = Task.Run(() => TornRed(from, level, w, h, cell));
                    while (!work.IsCompleted) yield return null;
                    if (work.IsFaulted) { Debug.LogWarning("[LR2] decal edges: " + work.Exception); continue; }
                    torn = new Texture2D(w, h, TextureFormat.R8, true, true) { name = mask.name + " torn", hideFlags = HideFlags.DontSave, wrapMode = mask.wrapMode, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                    torn.SetPixelData(work.Result, 0);
                    torn.Apply(true, true);
                    s_tornMasks[(mask, cell)] = torn;
                    made++;
                    yield return null;
                }
                if (mat != null) mat.SetTexture("_MaskMap", torn);
            }
            map.tearing = false;
            Debug.Log($"[LR2] decal edges: {waiting.Count} materials, {made} masks torn in {clock.ElapsedMilliseconds} ms");
        }

        /// <summary>The red of the mask with every straight side torn: a side of a cell's shape that runs flat for a good part of
        /// its length (cut by the cell's border or drawn so) is bitten into, deeper here and less there.</summary>
        private static byte[] TornRed(Color32[] from, byte[] level, int w, int h, float cell)
        {
            var red = new byte[w * h];
            for (int i = 0; i < red.Length; i++) red[i] = level[from[i].r];
            int across = Mathf.Max(1, Mathf.RoundToInt(1f / cell)), cw = w / across, ch = h / across;
            for (int c = 0; c < across * across; c++) TearCell(from, red, w, h, c % across * cw, c / across * ch, cw, ch);
            return red;
        }

        private static void TearCell(Color32[] from, byte[] red, int w, int h, int ox, int oy, int cw, int ch)
        {
            const int Solid = 64;
            int left = cw, right = -1, low = ch, high = -1;
            for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                    if (from[(oy + y) * w + ox + x].r > Solid)
                    {
                        left = Mathf.Min(left, x); right = Mathf.Max(right, x); low = Mathf.Min(low, y); high = Mathf.Max(high, y);
                    }
            if (right < 0) return;
            // how much of a side of the shape's box the shape itself touches
            bool Flat(bool upright, int at, int inward)
            {
                int n = upright ? high - low + 1 : right - left + 1, touched = 0, deep = Mathf.Max(2, cw / 80);
                for (int k = 0; k < n; k++)
                    for (int q = 0; q < deep; q++)
                    {
                        int x = upright ? at + inward * q : left + k, y = upright ? low + k : at + inward * q;
                        if (x >= 0 && x < cw && y >= 0 && y < ch && from[(oy + y) * w + ox + x].r > Solid) { touched++; break; }
                    }
                return touched > n * 0.3f;
            }
            // the side of a thin line is as short as the line is wide: it is flat there too when the line runs to the border
            bool l = left <= 1 || Flat(true, left, 1), r = right >= cw - 2 || Flat(true, right, -1);
            bool b = low <= 1 || Flat(false, low, 1), t = high >= ch - 2 || Flat(false, high, -1);
            if (!(l || r || b || t)) return;
            for (int y = low; y <= high; y++)
                for (int x = left; x <= right; x++)
                {
                    int i = (oy + y) * w + ox + x;
                    if (red[i] == 0) continue;
                    float u = x / (float)cw, v = y / (float)ch, d = 1f;
                    if (l) d = Mathf.Min(d, (x - left) / (float)cw);
                    if (r) d = Mathf.Min(d, (right - x) / (float)cw);
                    if (b) d = Mathf.Min(d, (y - low) / (float)ch);
                    if (t) d = Mathf.Min(d, (high - y) / (float)ch);
                    if (d > 0.2f) continue;
                    // tongues and bites of three sizes
                    float n = Mathf.PerlinNoise(u * 9f + ox, v * 9f + oy) * 0.6f + Mathf.PerlinNoise(u * 27f + 7f, v * 27f) * 0.28f + Mathf.PerlinNoise(u * 80f, v * 80f + 3f) * 0.12f;
                    float inset = 0.006f + Mathf.Clamp01((n - 0.25f) * 1.8f) * 0.17f;
                    red[i] = (byte)(red[i] * Mathf.Clamp01((d - inset) / 0.012f + 0.5f));
                }
        }
    }
}

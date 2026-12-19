using System;
using LR2.Core;
using UnityEditor;
using UnityEngine;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    /// <summary>
    /// B331 stage 3: the minimap picture as a floor plan you can read at a glance. Open ground is light, rooms under a
    /// roof a shade darker, low cover mid grey, anything at head height (walls, containers, solid buildings) dark with a
    /// bright outline, so thin walls read as bright lines, and water or out of bounds one flat dark colour. Roofs are
    /// looked through, so the rooms show. Same CPU raycasts as before (no camera, works in batch mode); the full map
    /// build and the re-bake (<see cref="LR2MinimapRebake"/>) both call this, so they cannot disagree.
    /// </summary>
    public static partial class LR2MapBuilder
    {
        private const int MinimapWidth = 600;   // output pixels across (about 10 per metre)
        private const int MinimapSuper = 2;     // samples per output pixel, each way

        private static readonly Color MapWater = new Color(0.07f, 0.085f, 0.095f);
        private static readonly Color MapOpen = new Color(0.56f, 0.57f, 0.54f);
        private static readonly Color MapIndoor = new Color(0.39f, 0.40f, 0.39f);
        private static readonly Color MapLow = new Color(0.28f, 0.29f, 0.29f);
        private static readonly Color MapSolid = new Color(0.10f, 0.11f, 0.12f);
        private static readonly Color MapLine = new Color(0.90f, 0.91f, 0.87f);

        private enum MapCell : byte { Water, Open, Indoor, Low, Solid }

        internal static Texture2D BakeMinimapTexture(Vector2 min, Vector2 max)
        {
            // no physics sync here: in a full map build that would shift every random roll after it (the re-bake syncs)
            int w = MinimapWidth, h = Mathf.RoundToInt(w * (max.y - min.y) / (max.x - min.x));
            int W = w * MinimapSuper, H = h * MinimapSuper;
            float step = (max.x - min.x) / W;
            var cell = new MapCell[W * H];
            var ground = new float[W * H];
            var hits = new RaycastHit[32];
            var overlap = new Collider[4];
            int mask = LR2Layers.EnvironmentMask;
            Vector3 half = new Vector3(step * 0.5f, 0f, step * 0.5f);

            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float wx = Mathf.Lerp(min.x, max.x, (x + 0.5f) / W), wz = Mathf.Lerp(min.y, max.y, (y + 0.5f) / H);
                    int n = Physics.RaycastNonAlloc(new Vector3(wx, 40f, wz), Vector3.down, hits, 60f, mask, QueryTriggerInteraction.Ignore);
                    int i = y * W + x;
                    if (n == 0) { cell[i] = MapCell.Water; ground[i] = -2f; continue; }
                    float g = float.MaxValue, top = float.MinValue;
                    for (int k = 0; k < n; k++) { g = Mathf.Min(g, hits[k].point.y); top = Mathf.Max(top, hits[k].point.y); }
                    ground[i] = g;
                    if (g < -1f) { cell[i] = MapCell.Water; continue; }
                    // something at head height: wall, container, solid building, tall prop
                    half.y = 0.35f;
                    bool head = Physics.OverlapBoxNonAlloc(new Vector3(wx, g + 1.65f, wz), half, overlap, Quaternion.identity, mask, QueryTriggerInteraction.Ignore) > 0;
                    if (head) { cell[i] = MapCell.Solid; continue; }
                    bool low = Physics.OverlapBoxNonAlloc(new Vector3(wx, g + 0.75f, wz), half, overlap, Quaternion.identity, mask, QueryTriggerInteraction.Ignore) > 0;
                    if (low) { cell[i] = MapCell.Low; continue; }
                    cell[i] = top > g + 2.2f ? MapCell.Indoor : MapCell.Open;
                }

            // outline of everything solid, about 0.45 m wide so a thin wall still shows at 55 m range
            var edge = new bool[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (cell[i] != MapCell.Solid) continue;
                    bool b = x == 0 || y == 0 || x == W - 1 || y == H - 1
                        || cell[i - 1] != MapCell.Solid || cell[i + 1] != MapCell.Solid || cell[i - W] != MapCell.Solid || cell[i + W] != MapCell.Solid;
                    edge[i] = b;
                }
            int r = Mathf.Max(1, Mathf.RoundToInt(0.22f / step));
            var line = Dilate(edge, W, H, r);

            // shore: ground next to water gets a light rim
            var wet = new bool[W * H];
            for (int i = 0; i < wet.Length; i++) wet[i] = cell[i] == MapCell.Water;
            var shore = Dilate(wet, W, H, 2);

            var big = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    Color c;
                    switch (cell[i])
                    {
                        case MapCell.Water: c = MapWater; break;
                        case MapCell.Solid: c = MapSolid; break;
                        case MapCell.Low: c = MapLow; break;
                        case MapCell.Indoor: c = MapIndoor; break;
                        default:
                            c = MapOpen * (0.94f + 0.12f * Mathf.Clamp01(ground[i] / 6f)); // higher ground a touch lighter
                            break;
                    }
                    if (line[i] && cell[i] != MapCell.Water) c = MapLine;
                    else if (shore[i] && cell[i] != MapCell.Water) c = Color.Lerp(c, MapLine, 0.45f);
                    // B335: outside the play area's outline, a dim version, so the organic edge reads on the map
                    if (_outline != null && !InPlay(Mathf.Lerp(min.x, max.x, (x + 0.5f) / W), Mathf.Lerp(min.y, max.y, (y + 0.5f) / H)))
                        c = Color.Lerp(c, MapWater, 0.55f) * 0.8f;
                    // a little grit, so it is not a clean vector plan
                    float grit = (Mathf.PerlinNoise(x * 0.09f, y * 0.09f) - 0.5f) * 0.05f + (Hash(x, y) - 0.5f) * 0.025f;
                    big[i] = new Color(c.r + grit, c.g + grit, c.b + grit, 1f);
                }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            float inv = 1f / (MinimapSuper * MinimapSuper);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color s = Color.clear;
                    for (int sy = 0; sy < MinimapSuper; sy++)
                        for (int sx = 0; sx < MinimapSuper; sx++)
                            s += big[(y * MinimapSuper + sy) * W + x * MinimapSuper + sx];
                    s *= inv;
                    s.a = 1f;
                    px[y * w + x] = s;
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        /// <summary>Writes the minimap PNG and imports it uncompressed with mipmaps, so lines stay crisp when shown small and turning.</summary>
        internal static Texture2D SaveMinimapTexture(Texture2D tex, string path)
        {
            var saved = SaveTexture(tex, path, false, false, true);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer != null)
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.filterMode = FilterMode.Trilinear;
                importer.SaveAndReimport();
                saved = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            return saved;
        }

        private static bool[] Dilate(bool[] src, int w, int h, int r)
        {
            var tmp = new bool[src.Length];
            var dst = new bool[src.Length];
            for (int y = 0; y < h; y++)
            {
                // two sweeps: left to right and right to left
                int last = -10000;
                for (int x = 0; x < w; x++) { if (src[y * w + x]) last = x; tmp[y * w + x] = x - last <= r; }
                last = 10000;
                for (int x = w - 1; x >= 0; x--) { if (src[y * w + x]) last = x; if (last - x <= r) tmp[y * w + x] = true; }
            }
            for (int x = 0; x < w; x++)
            {
                int last = -10000;
                for (int y = 0; y < h; y++) { if (tmp[y * w + x]) last = y; dst[y * w + x] = y - last <= r; }
                last = 10000;
                for (int y = h - 1; y >= 0; y--) { if (tmp[y * w + x]) last = y; if (last - y <= r) dst[y * w + x] = true; }
            }
            return dst;
        }

        private static float Hash(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }
}

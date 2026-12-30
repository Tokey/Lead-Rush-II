using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // begun with the first step, so that the steps after the labels need not wait for the drawing of the sheet
        private static Task<Color32[]> s_labelSheet;

        /// <summary>
        /// Every crate carried the same blank beige plate. It gives way to a paper freight label of its own: invented goods,
        /// places and numbers, stencilled or stamped, stained, some with a corner torn off (-lr2NoCrateLabels). Only looks.
        /// </summary>
        private static void BuildCrateLabels(Scene_ map)
        {
            var found = new List<(MeshRenderer r, int slot)>();
            foreach (var r in map.renderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 1; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name.StartsWith("M_LR2_RS_Stencil", System.StringComparison.Ordinal)) { found.Add((r, i)); break; }
            }
            if (found.Count == 0) return;
            var task = s_labelSheet ?? Task.Run(WarArt.DrawLabels);
            s_labelSheet = null;
            Texture2D sheet = null;
            Material paper = null;
            void Hang()
            {
                if (!task.IsCompleted) { map.later.Add(Hang); return; }
                sheet = new Texture2D(WarArt.LabelWide * WarArt.LabelColumns, WarArt.LabelHigh * WarArt.LabelRows, TextureFormat.RGBA32, true, false)
                    { name = "LR2 freight labels", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
                sheet.SetPixels32(task.Result);
                sheet.Apply(true, true);
                map.owned.Add(sheet);
                int hung = 0;
                foreach (var (r, slot) in found)
                {
                    if (r == null || !r.TryGetComponent<MeshFilter>(out var filter)) continue;
                    var mesh = filter.sharedMesh;
                    if (mesh == null || !mesh.isReadable || r.isPartOfStaticBatch || slot >= mesh.subMeshCount) continue;
                    var mats = r.sharedMaterials;
                    if (paper == null)
                    {
                        paper = new Material(mats[slot]) { name = "LR2 freight label", hideFlags = HideFlags.DontSave };
                        paper.SetTexture("_BaseColorMap", sheet);
                        paper.SetColor("_BaseColor", new Color(0.8f, 0.8f, 0.8f, 1f));
                        if (paper.HasProperty("_Smoothness")) paper.SetFloat("_Smoothness", 0.2f);
                        map.owned.Add(paper);
                    }
                    if (!Labels(map, r, mesh, slot, paper)) continue;
                    mats[slot] = mats[0];      // the old plate is one with the body now
                    r.sharedMaterials = mats;
                    hung++;
                }
                Debug.Log($"[LR2] Places ({map.name}): freight labels on {hung} of {found.Count} things with a blank plate");
            }
            map.later.Add(Hang);
        }

        /// <summary>A label over each plate of this renderer: the plates are the boxes of one part of its mesh.</summary>
        private static bool Labels(Scene_ map, MeshRenderer r, Mesh mesh, int slot, Material paper)
        {
            var all = mesh.vertices;
            var tri = mesh.GetIndices(slot);
            if (tri.Length == 0 || tri.Length % 36 != 0) return false;      // 12 triangles to a box
            Vector3 p = r.transform.position;
            int which = (int)((uint)(Mathf.RoundToInt(p.x * 7.3f) * 73856093 ^ Mathf.RoundToInt(p.z * 7.3f) * 19349663 ^ Mathf.RoundToInt(p.y * 5.1f) * 83492791) % (WarArt.LabelColumns * WarArt.LabelRows));
            var rnd = new System.Random(which * 977 + Mathf.RoundToInt(p.x * 13f + p.z * 31f));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            Vector3 middle = mesh.bounds.center;
            var at = new List<Vector3>();
            var nor = new List<Vector3>();
            var uv = new List<Vector2>();
            var index = new List<int>();
            for (int box = 0; box < tri.Length; box += 36)
            {
                var b = new Bounds(all[tri[box]], Vector3.zero);
                for (int i = 1; i < 36; i++) b.Encapsulate(all[tri[box + i]]);
                Vector3 s = b.size;
                int thin = s.x < s.z ? 0 : 2;
                if (s[thin] > 0.05f || s.y < 0.04f) continue;
                Vector3 n = Vector3.zero;
                n[thin] = b.center[thin] >= middle[thin] ? 1f : -1f;
                Vector3 right = Vector3.Cross(n, Vector3.up);
                float wide = (thin == 0 ? s.z : s.x) * R(1.0f, 1.18f), high = s.y * R(1.05f, 1.3f);
                var lean = Quaternion.AngleAxis(R(-3.5f, 3.5f), n);
                Vector3 centre = b.center + n * (s[thin] * 0.5f + 0.0015f) + right * R(-0.03f, 0.03f) + Vector3.up * R(-0.015f, 0.015f);
                Vector3 x = lean * right, y = lean * Vector3.up;
                // the outline, clockwise from the top left: a ragged edge, sometimes a corner gone
                int torn = rnd.NextDouble() < 0.4 ? rnd.Next(4) : -1;
                float bite = R(0.22f, 0.42f);
                var edge = new List<Vector2>();
                Vector2[] corner = { new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 0f) };
                for (int c = 0; c < 4; c++)
                {
                    Vector2 from = corner[c], to = corner[(c + 1) % 4], before = corner[(c + 3) % 4];
                    if (c == torn)
                    {
                        Vector2 a = Vector2.Lerp(from, before, bite * 1.6f), z = Vector2.Lerp(from, to, bite);
                        for (int k = 0; k <= 6; k++)
                        {
                            Vector2 q = Vector2.Lerp(a, z, k / 6f);
                            if (k > 0 && k < 6) q += new Vector2(R(-0.035f, 0.035f), R(-0.09f, 0.09f));
                            edge.Add(q);
                        }
                        from = z;
                    }
                    else edge.Add(from);
                    float span = (torn == (c + 1) % 4 ? 1f - bite * 1.6f : 1f);
                    for (int k = 1; k < 6; k++)
                    {
                        Vector2 q = Vector2.Lerp(corner[c], to, k / 6f * span);
                        if (c == torn && Vector2.Distance(corner[c], q) <= bite) continue;
                        Vector2 inward = c == 0 ? Vector2.down : c == 1 ? Vector2.left : c == 2 ? Vector2.up : Vector2.right;
                        edge.Add(q + inward * R(0f, c % 2 == 0 ? 0.05f : 0.018f));
                    }
                }
                int first = at.Count;
                void Point(Vector2 q)
                {
                    at.Add(centre + x * ((q.x - 0.5f) * wide) + y * ((q.y - 0.5f) * high));
                    nor.Add(n);
                    uv.Add(new Vector2((which % WarArt.LabelColumns + 0.004f + Mathf.Clamp01(q.x) * 0.992f) / WarArt.LabelColumns,
                        (which / WarArt.LabelColumns + 0.008f + Mathf.Clamp01(q.y) * 0.984f) / WarArt.LabelRows));
                }
                Point(new Vector2(0.5f, 0.5f));
                foreach (var q in edge) Point(q);
                for (int k = 0; k < edge.Count; k++) { index.Add(first); index.Add(first + 1 + k); index.Add(first + 1 + (k + 1) % edge.Count); }
            }
            if (at.Count == 0) return false;
            var made = new Mesh { name = "LR2 freight label" };
            made.SetVertices(at);
            made.SetNormals(nor);
            made.SetUVs(0, uv);
            made.SetTriangles(index, 0);
            made.RecalculateTangents();
            made.RecalculateBounds();
            map.owned.Add(made);
            var go = new GameObject("LR2 freight label");
            go.layer = r.gameObject.layer;
            go.transform.SetParent(r.transform, false);        // gone or moved with the crate
            go.AddComponent<MeshFilter>().sharedMesh = made;
            var shown = go.AddComponent<MeshRenderer>();
            shown.sharedMaterial = paper;
            shown.shadowCastingMode = ShadowCastingMode.Off;
            shown.renderingLayerMask = r.renderingLayerMask;
            // damage darkens what the prop has listed: the label has to be on that list
            var prop = r.GetComponentInParent<DestructibleProp>();
            if (prop != null) prop.RefreshRenderers();
            return true;
        }

        private static partial class WarArt
        {
            public const int LabelWide = 512, LabelHigh = 170, LabelColumns = 2, LabelRows = 12;

            private static readonly string[] Goods =
            {
                "PUMP SEALS", "FIELD DRESSINGS", "LAMP OIL", "VALVE SET", "RATION PACKS", "CABLE CLAMPS", "BRINE FILTERS", "BOOT LEATHER",
                "GASKET STOCK", "SIGNAL FLARES", "WATER TABLETS", "DRILL BITS", "FUSE BLOCKS", "SEED GRAIN", "ROPE - HEMP", "GLASS JARS"
            };
            private static readonly string[] Places = { "ORREL QUAY", "TESSEL YARD", "BRACKWATER", "HOLM DEPOT", "VARN JUNCTION", "EASTMERE", "KILN STREET", "SOUTH WEIR" };

            /// <summary>One sheet of labels, each its own.</summary>
            public static Color32[] DrawLabels()
            {
                int W = LabelWide * LabelColumns;
                var px = new Color32[W * LabelHigh * LabelRows];
                var k = new Canvas();
                Color[] papers = { Rgb(196, 176, 134), Rgb(206, 201, 186), Rgb(172, 148, 108), Rgb(186, 132, 80), Rgb(160, 170, 168), Rgb(204, 182, 96) };
                Color ink = Rgb(28, 24, 20), red = Rgb(142, 34, 24);
                const float High = LabelHigh / (float)Cell, Wide = LabelWide / (float)Cell;      // the label's room on the canvas
                for (int n = 0; n < LabelColumns * LabelRows; n++)
                {
                    k.Start(8800 + n);
                    int kind = n % 4;
                    string number = "" + (char)('A' + k.rnd.Next(26)) + (char)('A' + k.rnd.Next(26)) + "-" + (1000 + k.rnd.Next(9000));
                    string goods = Goods[(n * 5 + 3) % Goods.Length], place = Places[(n * 3 + 1) % Places.Length];
                    if (kind == 0 || kind == 2)
                    {
                        Write(k, goods, 0.5f * Wide, 0.76f * High, 0.3f * High, ink, 0.95f, 0.011f, 0.001f, true, 0.9f);
                        Write(k, number, 0.36f * Wide, 0.42f * High, 0.24f * High, ink, 0.9f, 0.008f, 0.001f, false, 0.55f);
                        Write(k, "TO " + place, 0.5f * Wide, 0.15f * High, 0.16f * High, ink, 0.85f, 0.0055f, 0.001f, false, 0.86f);
                        // this way up
                        for (int a = 0; a < 2; a++)
                        {
                            float u = (0.76f + 0.11f * a) * Wide;
                            k.Line(new Vector2(u, 0.3f * High), new Vector2(u, 0.56f * High), 0.011f, ink, 0.95f);
                            k.Line(new Vector2(u - 0.03f, 0.45f * High), new Vector2(u, 0.57f * High), 0.011f, ink, 0.95f);
                            k.Line(new Vector2(u + 0.03f, 0.45f * High), new Vector2(u, 0.57f * High), 0.011f, ink, 0.95f);
                        }
                    }
                    else if (kind == 1)
                    {
                        Write(k, number, 0.5f * Wide, 0.66f * High, 0.46f * High, ink, 0.95f, 0.016f, 0.001f, true, 0.88f);
                        Write(k, "LOT " + (2 + k.rnd.Next(97)) + " - " + (12 + k.rnd.Next(60)) + " KG", 0.5f * Wide, 0.3f * High, 0.19f * High, ink, 0.9f, 0.007f, 0.001f, false, 0.86f);
                        // bars of a routing code
                        for (float u = 0.14f; u < 0.86f; u += k.R(0.012f, 0.026f))
                            k.Line(new Vector2(u * Wide, 0.05f * High), new Vector2(u * Wide, 0.18f * High), k.R(0.0025f, 0.007f), ink, 0.9f);
                    }
                    else
                    {
                        Write(k, place, 0.5f * Wide, 0.73f * High, 0.3f * High, ink, 0.95f, 0.012f, 0.001f, true, 0.9f);
                        Write(k, goods, 0.5f * Wide, 0.43f * High, 0.19f * High, ink, 0.9f, 0.007f, 0.001f, false, 0.86f);
                        Write(k, (n % 8 == 3 ? "KEEP DRY " : "NO. ") + number, 0.5f * Wide, 0.17f * High, 0.17f * High, ink, 0.85f, 0.006f, 0.001f, false, 0.86f);
                    }
                    // a stamp over some of them
                    if (n % 3 == 1)
                    {
                        string stamp = n % 9 == 1 ? "HELD" : n % 9 == 4 ? "URGENT" : "CHECKED";
                        float u = k.R(0.56f, 0.7f) * Wide, v = k.R(0.34f, 0.55f) * High;
                        Write(k, stamp, u, v, 0.3f * High, red, 0.8f, 0.01f, 0.003f, true, 0.45f);
                        foreach (float dv in new[] { -0.22f, 0.22f })
                            k.Line(new Vector2(u - 0.2f, v + dv * High), new Vector2(u + 0.2f, v + dv * High), 0.007f, red, 0.75f, 0.003f);
                    }
                    Color paper = papers[(n * 7 + n / 6) % papers.Length];
                    bool band = n % 5 == 2;
                    int seed = 1500 + n * 11, ox = n % LabelColumns * LabelWide, oy = n / LabelColumns * LabelHigh;
                    for (int y = 0; y < LabelHigh; y++)
                        for (int x = 0; x < LabelWide; x++)
                        {
                            float u = x / (float)LabelWide, v = y / (float)LabelHigh;
                            Color c = paper * (0.82f + 0.3f * Fbm(u * 7f, v * 3f, seed) + 0.12f * (Noise(u * 210f, v * 70f, seed + 1) - 0.5f));
                            if (band && v > 0.91f) c = Mathf.Repeat((x + y) / 34f, 1f) < 0.5f ? Rgb(190, 150, 30) : Rgb(30, 26, 22);
                            var on = k.c[y * Cell + x];
                            // the ink is rubbed off in places
                            float rub = Step(0.3f, 0.45f, Fbm(u * 26f, v * 9f, seed + 2));
                            c = Color.Lerp(c, on, on.a * (0.25f + 0.75f * rub));
                            // water stains, grime from the edges and along the foot, scuffs through to the pale fibre
                            float stain = Fbm(u * 5f, v * 2f, seed + 3);
                            c = Color.Lerp(c, Rgb(88, 66, 40), Sat((stain - 0.52f) * 3.2f) * 0.6f);
                            float rim = Mathf.Min(Mathf.Min(u, 1f - u) * 3f, Mathf.Min(v, 1f - v));
                            c = Color.Lerp(c, Rgb(58, 46, 32), Sat(1f - rim / (0.1f + 0.14f * Fbm(u * 16f, v * 6f, seed + 4))) * 0.7f);
                            c = Color.Lerp(c, Rgb(46, 38, 28), Sat((0.5f - v) * 1.6f) * Sat((Fbm(u * 12f, v * 8f, seed + 5) - 0.45f) * 3f));
                            if (Fbm(u * 3f + v * 9f, v * 34f, seed + 6) > 0.74f) c = Color.Lerp(c, Rgb(196, 188, 168), 0.45f);
                            c.a = 1f;
                            px[(oy + y) * W + ox + x] = c;
                        }
                }
                return px;
            }
        }
    }
}

using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    public static partial class LR2Places
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>
        /// Flat things that read as painted on by mistake, set right as the map loads. Nothing is removed from the scene and
        /// nothing moves: spray marks (purple blots on walls and crates) and the flat leaves of one plant are not drawn, crack and
        /// puddle marks lose the pale concrete and the milk in their picture, and the loose ground of the fallen part loses its
        /// shine.
        /// </summary>
        private static void BuildPaint(Scene_ map)
        {
            int sprayed = 0, dulled = 0, leaves = 0;
            var tinted = new Dictionary<Material, Material>();
            Texture2D shadow = null;
            var ground = new List<Terrain>();
            if (Part("-lr2NoBanks"))
                foreach (var root in map.scene.GetRootGameObjects()) ground.AddRange(root.GetComponentsInChildren<Terrain>(false));
            foreach (var root in map.scene.GetRootGameObjects())
            {
                foreach (var d in root.GetComponentsInChildren<DecalProjector>(true))
                {
                    var m = d.material;
                    if (m == null) continue;
                    string n = m.name;
                    if (n.StartsWith("M_Graffitti", System.StringComparison.Ordinal))
                    {
                        if (Part("-lr2Graffiti")) { d.enabled = false; sprayed++; }
                        continue;
                    }
                    // a mark that lies on the floor of the hill map runs up its slopes, drawn out into a pale smear
                    if (d.transform.forward.y < -0.7f && OnSlope(ground, d.transform.position)) { d.enabled = false; dulled++; continue; }
                    // the weather turns puddle marks into standing water (LR2MapPuddles); only without it are they handled here
                    if (LR2LightLook.MapPuddles && n.Contains("Puddle")) continue;
                    // one puddle mark drew a flat milky blot; the rain's own puddles remain
                    if (n.StartsWith("M_Decal_Puddle_A", System.StringComparison.Ordinal)) { d.enabled = false; dulled++; continue; }
                    bool crack = n.StartsWith("M_CrackDecal", System.StringComparison.Ordinal);
                    if (!crack && !n.Contains("Puddle")) continue;
                    if (!tinted.TryGetValue(m, out var dark))
                    {
                        dark = new Material(m) { name = n + " places", hideFlags = HideFlags.DontSave };
                        // the crack shader has no colour of its own: its picture of pale concrete is swapped for the dark of a gap
                        if (crack && dark.HasProperty("_BaseMap"))
                        {
                            if (shadow == null) map.owned.Add(shadow = Flat(new Color32(38, 33, 28, 255)));
                            dark.SetTexture("_BaseMap", shadow);
                        }
                        if (dark.HasProperty(BaseColorId)) dark.SetColor(BaseColorId, new Color(0.3f, 0.28f, 0.25f, 0.8f));
                        tinted[m] = dark;
                        map.owned.Add(dark);
                    }
                    d.material = dark;
                    dulled++;
                }
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var m = r.sharedMaterial;
                    if (m == null) continue;
                    if (m.name.StartsWith("M_Burdock", System.StringComparison.Ordinal))
                    {
                        r.forceRenderingOff = true;    // big flat green pads on the gravel; no collider
                        map.hidden.Add(r);
                        leaves++;
                    }
                }
            }
            DullSite();
            map.log.Append($" {sprayed} spray marks off, {dulled} marks darker, {leaves} leaf pads off;");
        }

        private static bool OnSlope(List<Terrain> ground, Vector3 at)
        {
            foreach (var t in ground)
            {
                Vector3 o = t.transform.position, s = t.terrainData.size;
                float u = (at.x - o.x) / s.x, w = (at.z - o.z) / s.z;
                if (u < 0f || u > 1f || w < 0f || w > 1f) continue;
                if (Mathf.Abs(at.y - o.y - t.terrainData.GetInterpolatedHeight(u, w)) > 0.8f) continue;
                // the mark's own reach counts, not only its middle
                for (int i = 0; i < 9; i++)
                    if (t.terrainData.GetSteepness(u + (i % 3 - 1) * 0.8f / s.x, w + (i / 3 - 1) * 0.8f / s.z) > 14f) return true;
            }
            return false;
        }

        /// <summary>The test panes read as flat green boards. Dirty wired glass in their place: a thin wire net, dirt that gathers
        /// along the foot and in the corners, runs from the top, an uneven shine and a crack or two. The same colour strength and
        /// alpha as before, so no more and no less is seen through them.</summary>
        private static void BuildGlass(Scene_ map)
        {
            int made = 0;
            foreach (var r in map.renderers)
            {
                if (r == null || r.sharedMaterial == null || !r.name.Contains("GlassPanel") || !r.sharedMaterial.name.StartsWith("M_LR2_Glass", System.StringComparison.Ordinal)) continue;
                var m = new Material(r.sharedMaterial) { name = r.sharedMaterial.name + " wired", hideFlags = HideFlags.DontSave };
                map.owned.Add(m);
                // one pane's pictures, made once a session: two thirds of a second otherwise on every load
                if (s_paneLook == null) Pane(new System.Random(77), out s_paneLook, out s_paneMask, out s_paneBumps);
                m.SetTexture("_BaseColorMap", s_paneLook);
                m.SetTexture("_MaskMap", s_paneMask);
                m.SetTexture("_NormalMap", s_paneBumps);
                bool clear = Part("-lr2NoPlain");
                m.SetFloat("_NormalScale", clear ? 0.2f : 0.6f);
                m.SetFloat("_SmoothnessRemapMin", clear ? 0.42f : 0.12f);
                m.SetFloat("_SmoothnessRemapMax", clear ? 0.97f : 0.86f);
                if (clear)
                {
                    // how much of the pane hides what is behind it is in the picture itself now
                    m.SetColor("_BaseColor", new Color(0.8f, 0.82f, 0.8f, 1f));
                    if (m.HasProperty("_TransmittanceColor")) m.SetColor("_TransmittanceColor", new Color(0.86f, 0.91f, 0.88f));
                }
                r.sharedMaterial = m;
                made++;
            }
            if (made > 0) map.log.Append($" {made} wired panes;");
        }

        private static Texture2D s_paneLook, s_paneMask, s_paneBumps;

        private static void Pane(System.Random rnd, out Texture2D look, out Texture2D mask, out Texture2D bumps)
        {
            const int W = 768, H = 528;      // the pane is 3.2 by 2.2 m
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            float ox = R(0f, 40f);
            var colour = new Color[W * H];
            var smooth = new float[W * H];
            var bend = new Vector2[W * H];
            bool clear = Part("-lr2NoPlain");
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (W - 1f), v = y / (H - 1f);
                    float n = Mathf.PerlinNoise(u * 9f + ox, v * 7f), fine = Mathf.PerlinNoise(u * 140f, v * 100f + ox);
                    float side = Mathf.Min(u, 1f - u) * 3.2f, end = Mathf.Min(v, 1f - v) * 2.2f;      // metres from the frame
                    float foot = Mathf.Clamp01(1.25f - v * 2.2f / (0.4f + n * 0.8f));
                    float rim = Mathf.Clamp01(1f - Mathf.Min(side, end) / 0.16f) * (0.6f + n);
                    float corner = Mathf.Clamp01(1.3f - Mathf.Sqrt(side * side + v * v * 4.84f) / 0.65f);
                    float run = Mathf.Clamp01((Mathf.PerlinNoise(u * 55f + ox, v * 1.6f) - 0.55f) * 3f) * Mathf.PerlinNoise(u * 17f, v * 3f + ox) * (0.35f + v);
                    float dirt = Mathf.Clamp01((foot * 0.9f + rim * 0.55f + corner * 0.9f + run * 0.75f + Mathf.Max(0f, n - 0.5f) * 0.55f) * (0.6f + fine * 0.9f));
                    // clean glass is nearly black in its picture, as the old one was: what is seen is the shine and what is behind
                    var col = Color.Lerp(new Color(0.09f, 0.1f, 0.095f), clear ? new Color(0.5f, 0.41f, 0.28f) * (0.7f + fine * 0.6f) : new Color(1.6f, 1.3f, 0.85f), dirt);
                    // the wire net inside, 7.5 cm, a little out of true
                    float wx = u * 3.2f / 0.075f + Mathf.Sin(v * 9f + ox) * 0.08f, wy = v * 2.2f / 0.075f + Mathf.Sin(u * 11f) * 0.08f;
                    float wire = Mathf.Max(Mathf.Clamp01(1.3f - Mathf.Abs(wx - Mathf.Round(wx)) * 24f), Mathf.Clamp01(1.3f - Mathf.Abs(wy - Mathf.Round(wy)) * 24f));
                    // dark against the light behind, and lost here and there under the dirt
                    col = Color.Lerp(col, new Color(0.02f, 0.022f, 0.02f), wire * (0.4f + 0.45f * Mathf.PerlinNoise(u * 13f, v * 9f + ox)) * (1f - dirt * 0.6f));
                    // each light of the steel window weathered its own way: some nearly clear, some milky
                    float own = 0f;
                    if (clear)
                    {
                        int light = Mathf.Min(3, (int)(u * 4f)) + 4 * Mathf.Min(2, (int)(v * 3f));
                        own = Mathf.Repeat(light * 0.618f + ox, 1f);
                        own *= own;
                        col = Color.Lerp(col, new Color(0.2f, 0.25f, 0.22f) * (0.8f + 0.5f * n), own * 0.8f * (1f - wire) * (1f - dirt));
                    }
                    col.a = clear ? Mathf.Clamp01(0.3f + own * 0.45f + dirt * 0.9f + wire * 0.15f) : 1f;
                    colour[y * W + x] = col;
                    smooth[y * W + x] = Mathf.Clamp01(1f - dirt * 1.1f - (n - 0.5f) * (clear ? 0.12f : 0.35f) - fine * 0.08f);
                    // old glass is not flat
                    bend[y * W + x] = new Vector2(Mathf.PerlinNoise(u * 6f, v * 4f + ox) - 0.5f, Mathf.PerlinNoise(u * 6f + ox, v * 4f) - 0.5f) * 0.14f;
                }
            // cracks running from a blow
            for (int hit = 0; hit < 2; hit++)
            {
                var from = new Vector2(R(0.2f, 0.8f) * W, R(0.25f, 0.75f) * H);
                for (int leg = 0; leg < 6; leg++)
                {
                    var at = from;
                    float a = leg * 1.05f + R(-0.4f, 0.4f), len = R(40f, 260f);
                    for (float d = 0f; d < len; d += 1f)
                    {
                        if (rnd.Next(14) == 0) a += R(-0.5f, 0.5f);
                        at += new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        int x = (int)at.x, y = (int)at.y;
                        if (x < 1 || y < 1 || x >= W - 2 || y >= H - 2) break;
                        float k = 1f - d / len;
                        // two to four dots wide and whiter than any dirt: a crack catches the light
                        // (finer and greyer in the clear panes: on dark glass the thick white ones sat there like spiders)
                        var white = (clear ? new Color(0.5f, 0.56f, 0.53f) : new Color(0.85f, 0.9f, 0.86f)) * (0.6f + 0.4f * k);
                        white.a = 1f;
                        int thick = k > (clear ? 0.8f : 0.55f) ? 2 : 1;
                        for (int ty = 0; ty < thick; ty++)
                            for (int tx = 0; tx < thick; tx++)
                            {
                                int at2 = Mathf.Min(H - 1, y + ty) * W + Mathf.Min(W - 1, x + tx);
                                colour[at2] = Color.Lerp(colour[at2], white, clear ? 0.45f + 0.35f * k : 0.6f + 0.4f * k);
                                smooth[at2] = 0.25f;
                            }
                        bend[y * W + x] = new Vector2(-Mathf.Sin(a), Mathf.Cos(a)) * 0.6f;
                    }
                }
            }
            var masks = new Color[W * H];
            var normals = new Color[W * H];
            for (int i = 0; i < masks.Length; i++)
            {
                masks[i] = new Color(0f, 1f, 0f, smooth[i]);
                // the layout HDRP unpacks: x in alpha, y in green, red left at one
                normals[i] = new Color(1f, 0.5f + bend[i].y * 0.5f, 1f, 0.5f + bend[i].x * 0.5f);
            }
            Texture2D Made(Color[] px, bool linear)
            {
                var t = new Texture2D(W, H, TextureFormat.RGBA32, true, linear) { name = "LR2 places pane", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
                t.SetPixels(px);
                t.Apply(true, true);
                return t;
            }
            look = Made(colour, false);
            mask = Made(masks, true);
            bumps = Made(normals, true);
        }

        /// <summary>The flat tops of the machines were one bare sheet of rust paint. Real ones are bolted panels with hatches, a
        /// louvre, lifting eyes, dust and oil. A few centimetres of relief on top of the collider, nothing to hide behind.</summary>
        private static void BuildLids(Scene_ map)
        {
            var rnd = new System.Random(WallBreach.StableHash(map.name + " lids"));
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            var grime = new List<Material>();
            foreach (var root in map.scene.GetRootGameObjects())
                foreach (var d in root.GetComponentsInChildren<DecalProjector>(false))
                    if (d.material != null && (d.material.name.Contains("StainSoil") || d.material.name.Contains("StainSoot") || d.material.name.Contains("RustDecal") || d.material.name.Contains("LeakDecal"))
                        && !grime.Contains(d.material)) grime.Add(d.material);
            int made = 0;
            foreach (var r in map.renderers)
            {
                if (r == null || !r.enabled || r.transform.parent == null || !r.transform.parent.name.StartsWith("Generator", System.StringComparison.Ordinal) || r.sharedMaterial == null) continue;
                var bb = r.bounds;
                if (!Physics.Raycast(bb.center + Vector3.up * (bb.extents.y + 1f), Vector3.down, out var hit, bb.size.y + 1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                float top = hit.point.y + 0.004f;
                var paint = map.Tinted(r.sharedMaterial, new Color(0.72f, 0.7f, 0.68f), 0.3f);
                var dark = map.Steel != null ? map.Tinted(map.Steel, new Color(0.45f, 0.42f, 0.4f), 0.25f) : paint;
                var dust = map.Tinted(map.Dirt ?? map.Concrete ?? r.sharedMaterial, new Color(0.7f, 0.66f, 0.6f), 0.05f);
                var g = new Builder(3, WallBreach.StableHash(PathOf(r.transform)));
                bool alongX = bb.size.x >= bb.size.z;
                float len = (alongX ? bb.size.x : bb.size.z) - 0.12f, deep = (alongX ? bb.size.z : bb.size.x) - 0.12f;
                Vector3 At(float x, float y, float z) => new Vector3(bb.center.x + (alongX ? x : z), top + y, bb.center.z + (alongX ? z : x));
                var turn = Quaternion.Euler(0f, alongX ? 0f : 90f, 0f);
                void Bolt(float x, float z, float y) => g.Box(1, At(x, y, z), new Vector3(0.026f, 0.018f, 0.026f), turn * Quaternion.Euler(0f, g.R(0f, 90f), 0f), 0.15f);
                // three roof panels with a gap between, lips and bolt rows
                for (int k = 0; k < 3; k++)
                {
                    float w = len / 3f, x = -len * 0.5f + w * (k + 0.5f);
                    g.Box(0, At(x, 0.009f, 0f), new Vector3(w - 0.025f, 0.018f, deep), turn * Quaternion.Euler(g.R(-0.3f, 0.3f), 0f, g.R(-0.4f, 0.4f)), 0.004f);
                    for (float u = -w * 0.5f + 0.06f; u < w * 0.5f; u += 0.2f) { Bolt(x + u, deep * 0.5f - 0.045f, 0.022f); Bolt(x + u, -deep * 0.5f + 0.045f, 0.022f); }
                }
                // a louvre
                float lx = -len * 0.28f;
                g.Box(1, At(lx, 0.022f, 0f), new Vector3(0.66f, 0.012f, deep * 0.56f), turn);
                for (float z = -deep * 0.25f; z < deep * 0.25f; z += 0.1f)
                    g.Box(0, At(lx, 0.048f, z), new Vector3(0.62f, 0.01f, 0.065f), turn * Quaternion.Euler(38f, 0f, 0f), 0.02f);
                // a hatch with its hinges and handle
                float hx = len * 0.22f;
                g.Box(0, At(hx, 0.03f, 0.02f), new Vector3(0.7f, 0.022f, deep * 0.6f), turn * Quaternion.Euler(0f, g.R(-1f, 1f), 0f), 0.01f);
                for (int k = -1; k <= 1; k += 2)
                {
                    g.Box(1, At(hx + k * 0.2f, 0.045f, -deep * 0.3f), new Vector3(0.11f, 0.022f, 0.045f), turn);
                    Bolt(hx + k * 0.3f, deep * 0.25f, 0.046f);
                }
                g.Bar(1, 0.009f, At(hx - 0.1f, 0.04f, deep * 0.22f), At(hx - 0.09f, 0.075f, deep * 0.22f), At(hx + 0.09f, 0.075f, deep * 0.22f), At(hx + 0.1f, 0.04f, deep * 0.22f));
                // lifting eyes at the corners, a cable, grit and flakes of rubbish
                for (int k = 0; k < 4; k++)
                {
                    float x = (len * 0.5f - 0.1f) * ((k & 1) * 2 - 1), z = (deep * 0.5f - 0.13f) * ((k & 2) - 1);
                    g.Bar(1, 0.012f, At(x - 0.05f, 0.015f, z), At(x - 0.03f, 0.07f, z), At(x + 0.03f, 0.07f, z), At(x + 0.05f, 0.015f, z));
                }
                var p0 = At(-len * 0.45f, 0.028f, -deep * 0.34f);
                var p1 = At(-len * 0.08f, 0.028f, -deep * 0.42f);
                var p2 = At(len * 0.1f, 0.028f, -deep * 0.2f);
                g.Bar(1, 0.011f, p0, Vector3.Lerp(p0, p1, 0.5f) + Vector3.forward * 0.05f, p1, p2, At(len * 0.45f, 0.028f, -deep * 0.3f));
                for (int k = 0; k < 700; k++)
                {
                    float sz = g.R(0f, 1f);
                    sz = 0.004f + sz * sz * sz * 0.015f;
                    // gathered along the edges
                    float x = g.R(-0.5f, 0.5f) * len, z = g.R(0f, 1f);
                    z = (0.5f - z * z * 0.45f) * deep * (g.rng.Next(2) == 0 ? 1f : -1f);
                    g.Box(2, At(x, 0.018f + sz * 0.15f, z), new Vector3(sz * 1.2f, sz * 0.5f, sz), Quaternion.Euler(g.R(-20f, 20f), g.R(0f, 360f), g.R(-20f, 20f)), 0.45f);
                }
                var mesh = g.Make("LR2 places lid");
                map.owned.Add(mesh);
                var go = Draw(map.home, "lid", mesh, new[] { paint, dark, dust }, false);
                go.transform.SetParent(r.transform, true);
                map.extra.Add(go);
                for (int k = 0; k < 7 && grime.Count > 0; k++)
                    Stain(go.transform, grime[rnd.Next(grime.Count)], new Vector3(bb.center.x + R(-0.45f, 0.45f) * bb.size.x, top - 0.02f, bb.center.z + R(-0.45f, 0.45f) * bb.size.z),
                        R(0.4f, 1.1f), R(0.3f, 0.9f), Quaternion.Euler(90f, R(0f, 360f), 0f), R(0.35f, 0.75f));
                made++;
            }
            if (made > 0) map.log.Append($" {made} machine lids;");
        }

        private static Texture2D Flat(Color32 c)
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "LR2 places flat", hideFlags = HideFlags.DontSave };
            var px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>The loose ground of the fallen part shone like foil in a low sun. The materials are loaded once and shared, so
        /// the cap is set on them (in memory only; not in the editor, where it would stay in the file).</summary>
        private static void DullSite()
        {
#if !UNITY_EDITOR
            foreach (var n in new[] { "Dirt", "Concrete", "Coat", "Brick", "Mortar", "Ash", "Char", "Sooty" })
            {
                var m = Resources.Load<Material>("LR2/Site/M_LR2_Site_" + n);
                if (m == null || !m.HasProperty("_SmoothnessRemapMax")) continue;
                m.SetFloat("_SmoothnessRemapMax", Mathf.Min(m.GetFloat("_SmoothnessRemapMax"), 0.18f));
            }
#endif
        }
    }
}

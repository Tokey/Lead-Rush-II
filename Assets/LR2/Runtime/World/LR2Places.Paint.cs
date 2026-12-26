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
        /// puddle marks lose the pale concrete and the milk in their picture, the green test glass turns to dirty grey (as clear
        /// as before), and the loose ground of the fallen part loses its shine.
        /// </summary>
        private static void BuildPaint(Scene_ map)
        {
            int sprayed = 0, dulled = 0, leaves = 0;
            var tinted = new Dictionary<Material, Material>();
            MaterialPropertyBlock glass = null;
            Texture2D shadow = null;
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
                    else if (r.name.StartsWith("TestGlassPanel", System.StringComparison.Ordinal))
                    {
                        if (glass == null) glass = new MaterialPropertyBlock();
                        Color c = m.HasProperty(BaseColorId) ? m.GetColor(BaseColorId) : Color.white;
                        float grey = (c.r + c.g + c.b) / 3f;
                        glass.SetColor(BaseColorId, new Color(grey * 1.04f, grey, grey * 0.93f, c.a));
                        r.SetPropertyBlock(glass);
                    }
                }
            }
            DullSite();
            map.log.Append($" {sprayed} spray marks off, {dulled} marks darker, {leaves} leaf pads off;");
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

using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>B420, second round: the three flattest things met from play positions. The drums on the pipe bridges were smooth
    /// low-sided cans, the bridges themselves single slabs, the range shelters' roofs a flat plane from below. Looks only: each
    /// new shape fills the outline of the old one (the colliders stay as they are), and what is added hangs above head height.</summary>
    internal static partial class LR2BigDetail
    {
        /// <summary>The short lengths of pipe lying on the bridges: the big pipe's own shape and fittings, at their size.</summary>
        private static void Modules(Transform home, Owned by, List<Transform> modules, List<Renderer> hidden)
        {
            Material[] mats = null;
            foreach (var t in modules)
            {
                var renderers = t.GetComponentsInChildren<MeshRenderer>(true);
                var drawn = new Bounds();
                bool any = false;
                foreach (var r in renderers)
                {
                    if (!r.enabled || !r.name.Contains("LOD0")) continue;
                    if (!any) drawn = r.bounds; else drawn.Encapsulate(r.bounds);
                    any = true;
                }
                if (!any || drawn.size.y < 1f || drawn.size.y > 2.2f) continue;
                bool alongZ = drawn.size.z > drawn.size.x;
                float scale = drawn.size.y / (2f * Flange), length = (alongZ ? drawn.size.z : drawn.size.x) / scale;
                mats ??= PipeCoats(by, length, new Color(0.34f, 0.4f, 0.37f), "module");
                if (mats == null) return;
                var s = new LR2SteelShape(Count);
                var materials = mats;
                var at = drawn.center;
                by.Shape(() => Pipe(s, length), () =>
                {
                    if (t == null) return;
                    var made = Put(home, by, "pipe module", s, materials, at, alongZ ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f), true);
                    made.transform.localScale = Vector3.one * scale;
                    var group = t.GetComponentInChildren<LODGroup>();
                    if (group != null) group.enabled = false;
                    foreach (var r in renderers) if (r != null) Hide(r, hidden);
                });
            }
        }

        /// <summary>A pipe bridge as it is built: two flanges and a web set back between them, stiffeners, rows of rivets,
        /// plates at the ends. The same box outside.</summary>
        private static void Girders(Transform home, Owned by, List<MeshRenderer> bridges, List<Renderer> hidden)
        {
            var rust = Rust();
            var sheet = new Sheet(1024, 1024, 2f, 2f);
            var mats = new Material[Count];
            mats[Paint] = Painted(by, "bridge steel", sheet, new Vector2(2f, 2f), new Color(0.16f, 0.09f, 0.06f), () => SteelTile(sheet, rust, new Color(0.27f, 0.25f, 0.22f), 0.52f, 171));
            if (mats[Paint] == null) return;
            foreach (var old in bridges)
            {
                var b = old.bounds;
                var s = new LR2SteelShape(Count);
                by.Shape(() => Girder(s, b.size), () =>
                {
                    if (old == null || !old.enabled) return;
                    Put(home, by, "bridge", s, mats, b.center, Quaternion.identity, true);
                    Hide(old, hidden);
                });
            }
        }

        private static void Girder(LR2SteelShape s, Vector3 size)
        {
            bool alongX = size.x >= size.z;
            float length = alongX ? size.x : size.z, width = alongX ? size.z : size.x, high = size.y;
            Vector3 V(float along, float y, float across) => alongX ? new Vector3(along, y, across) : new Vector3(across, y, along);
            float hl = length * 0.5f, hh = high * 0.5f, hw = width * 0.5f;
            const float Plate = 0.045f, Back = 0.07f;
            // top and bottom to the old faces
            s.Box(Paint, V(0f, hh - Plate * 0.5f, 0f), V(length, Plate, width));
            s.Box(Paint, V(0f, -hh + Plate * 0.5f, 0f), V(length, Plate, width));
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box(Paint, V(0f, 0f, side * (hw - Back)), V(length, high - 2f * Plate, 0.02f));
                for (float u = -hl + 0.05f; u <= hl - 0.04f; u += (length - 0.1f) / 14f)
                {
                    s.Box(Paint, V(u, 0f, side * (hw - Back * 0.5f)), V(0.025f, high - 2f * Plate, Back));
                    for (int k = -1; k <= 1; k++) s.Stud(Paint, V(u + 0.035f, k * (hh - 0.1f), side * (hw - Back + 0.01f)), V(0f, 0f, side), 0.016f, 0.012f);
                }
                for (float u = -hl + 0.12f; u < hl - 0.1f; u += 0.16f)
                {
                    s.Stud(Paint, V(u, hh - Plate * 0.5f, side * hw), V(0f, 0f, side), 0.014f, 0.01f);
                    s.Stud(Paint, V(u, -hh + Plate * 0.5f, side * hw), V(0f, 0f, side), 0.014f, 0.01f);
                }
                // splice plates, a third along
                foreach (float u in new[] { -length / 6f, length / 6f })
                {
                    s.Box(Paint, V(u, 0f, side * (hw - 0.012f)), V(0.5f, high - 2f * Plate, 0.022f));
                    for (int i = -2; i <= 2; i++)
                        for (int k = -1; k <= 1; k += 2) s.Stud(Paint, V(u + i * 0.1f, k * (hh - 0.11f), side * hw), V(0f, 0f, side), 0.018f, 0.014f);
                }
            }
            // underneath: the cross members that are seen by who walks below
            for (float u = -hl + 0.4f; u < hl - 0.3f; u += 1.1f)
            {
                s.Box(Paint, V(u, -hh - 0.02f, 0f), V(0.09f, 0.035f, width - 0.06f));
                for (int k = -1; k <= 1; k += 2) s.Stud(Paint, V(u, -hh - 0.035f, k * (hw - 0.12f)), Vector3.down, 0.02f, 0.015f);
            }
        }

        /// <summary>The range shelters' sheet from below: its corrugations, and the channels it is bolted to.</summary>
        private static void Undersides(Transform home, Owned by, List<Transform> roofs)
        {
            var rust = Rust();
            var sheet = new Sheet(1024, 1024, 2f, 2f);
            var mats = new Material[Count];
            mats[Paint] = Painted(by, "shelter tin", sheet, new Vector2(2f, 2f), new Color(0.18f, 0.18f, 0.18f), () => SteelTile(sheet, rust, new Color(0.4f, 0.42f, 0.43f), 0.3f, 181));
            var iron = new Sheet(512, 512, 2f, 2f);
            mats[Dark] = Painted(by, "shelter iron", iron, new Vector2(2f, 2f), new Color(0.1f, 0.07f, 0.05f), () => SteelTile(iron, rust, new Color(0.2f, 0.19f, 0.18f), 0.55f, 182));
            if (mats[Paint] == null) return;
            foreach (var roof in roofs)
            {
                float width = roof.lossyScale.x, slope = roof.lossyScale.z;
                var s = new LR2SteelShape(Count);
                var at = roof.position;
                var turn = roof.rotation;
                by.Shape(() => Underside(s, width, slope), () =>
                {
                    if (roof == null) return;
                    var r = Put(home, by, "shelter underside", s, mats, at, turn, false);
                    r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                });
            }
        }

        private static void Underside(LR2SteelShape s, float width, float slope)
        {
            const float Wave = 0.19f, Deep = 0.035f;
            float hw = width * 0.5f - 0.02f, hz = slope * 0.5f - 0.02f;
            // ridge, flank, valley, flank: the ends of the sheet a little ragged
            var rnd = new System.Random(91);
            var across = new[] { 0f, 0.3f, 0.5f, 0.8f, 1f };
            var down = new[] { 0.004f, 0.004f, Deep, Deep, 0.004f };
            for (float x = -hw; x < hw - 0.01f; x += Wave)
            {
                float front = -hz - (float)rnd.NextDouble() * 0.05f, back = hz + (float)rnd.NextDouble() * 0.03f;
                for (int k = 0; k < 4; k++)
                {
                    float x0 = Mathf.Min(hw, x + Wave * across[k]), x1 = Mathf.Min(hw, x + Wave * across[k + 1]);
                    if (x1 - x0 < 0.002f) continue;
                    var a = new Vector3(x0, -down[k], front);
                    var b = new Vector3(x1, -down[k + 1], front);
                    var n = Vector3.Cross(b - a, Vector3.forward).normalized;
                    if (n.y > 0f) n = -n;
                    s.Quad(Paint, a, b, new Vector3(x1, -down[k + 1], back), new Vector3(x0, -down[k], back), n);
                }
            }
            for (int i = 0; i < 5; i++)
            {
                float z = Mathf.Lerp(-hz + 0.12f, hz - 0.12f, i / 4f);
                s.Channel(Dark, new Vector3(-hw, -Deep - 0.03f, z), new Vector3(hw, -Deep - 0.03f, z), Vector3.up, Vector3.forward, 0.06f, 0.05f, 0.006f);
                for (float x = -hw + 0.095f; x < hw; x += Wave * 3f) s.Stud(Dark, new Vector3(x, -Deep - 0.06f, z), Vector3.down, 0.013f, 0.012f);
            }
        }
    }
}

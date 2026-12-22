using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// 12-19 (user: "and why isnt the cloth wind sim done ?"): cloth was only on Proving Grounds and Saltworks, so most matches never
    /// showed any. Foundry and Deadsector now get it from what the map already has, found by name at load:
    /// <list type="bullet">
    /// <item>every plank shelter roof (Barricade_ShelterRoof*, B335/B339) gets a torn canvas hanging from its open edge (the edge with
    /// no wall under it and room below), toward one end so the way in stays clear;</item>
    /// <item>three of the boundary fence panels (FencePanel*, the outline fences), spread round the map, get a tarp lashed to their
    /// inner face: pinned along the top and tied at the bottom corners, it ripples and bellies in the gusts but cannot swing
    /// through the fence (no point moves more than 10 cm, and it hangs 12 cm off the grate).</item>
    /// </list>
    /// A piece goes when what holds it is shot away (its roof broken). Same places every match.
    /// </summary>
    public static partial class LR2ClothWind
    {
        private static readonly Dictionary<Cloth, Collider> s_anchor = new Dictionary<Cloth, Collider>();
        private static readonly HashSet<Cloth> s_tied = new HashSet<Cloth>();
        private static Cloth s_last;

        private static void Yards(Scene scene, Transform root, LR2FxLibrary lib)
        {
            var roofs = new List<BoxCollider>();
            var panels = new List<BoxCollider>();
            foreach (var top in scene.GetRootGameObjects())
            {
                foreach (var bc in top.GetComponentsInChildren<BoxCollider>(false))
                {
                    if (bc == null || bc.isTrigger || !bc.enabled) continue;
                    if (bc.name.StartsWith("Barricade_ShelterRoof", System.StringComparison.Ordinal)) roofs.Add(bc);
                    else if (bc.name.StartsWith("FencePanel", System.StringComparison.Ordinal)) panels.Add(bc);
                }
            }
            roofs.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            int seed = 11;
            foreach (var roof in roofs) { RoofCanvas(root, roof, seed % 2 == 0 || lib.clothTarp == null ? lib.clothCanvas : lib.clothTarp, seed); seed++; }
            FenceTarps(root, panels, lib, 3, seed);
        }

        /// <summary>A torn canvas off the roof's open edge, toward one end.</summary>
        private static void RoofCanvas(Transform root, BoxCollider roof, Material mat, int seed)
        {
            var t = roof.transform;
            Vector3 c = t.TransformPoint(roof.center);
            Vector3 right = t.right, fwd = t.forward;
            right.y = 0f; fwd.y = 0f;
            if (right.sqrMagnitude < 0.5f || fwd.sqrMagnitude < 0.5f) return;   // not a level roof
            right.Normalize(); fwd.Normalize();
            float hx = roof.size.x * Mathf.Abs(t.lossyScale.x) * 0.5f, hz = roof.size.z * Mathf.Abs(t.lossyScale.z) * 0.5f;
            float bottom = c.y - roof.size.y * Mathf.Abs(t.lossyScale.y) * 0.5f;
            Vector3 under = new Vector3(c.x, bottom, c.z);
            // outward normal, half length of the edge, distance of the edge from the middle, direction of the edge
            var edges = new[] { (o: fwd, len: hx, reach: hz, along: right), (o: -fwd, len: hx, reach: hz, along: right),
                                (o: right, len: hz, reach: hx, along: fwd), (o: -right, len: hz, reach: hx, along: fwd) };
            // q133 pictures: testing the middle of an edge only missed a half wall that ends there, and the canvas lay on the wall.
            // Now 9 points along each edge: a point is open when no wall top is under the roof just inside the edge, no wall face is
            // just under it outside, and there is 1.9 m of room below. The canvas hangs from the longer open run at either end.
            const int N = 9;
            int pick = -1, pickRun = 0;
            bool pickFromLow = true;
            float best = -1f;
            var open = new bool[N];
            for (int e = 0; e < edges.Length; e++)
            {
                var ed = edges[e];
                Vector3 mid = under + ed.o * ed.reach;
                for (int k = 0; k < N; k++)
                {
                    Vector3 at = mid + ed.along * (Mathf.Lerp(-0.9f, 0.9f, k / (N - 1f)) * ed.len);
                    bool ok = true;
                    foreach (float inset in new[] { 0.05f, 0.15f, 0.27f, 0.42f })
                    {
                        // from just inside the roof's own underside (the ray starts in the roof, so it skips the roof): a wall top under it
                        if (Physics.Raycast(at - ed.o * inset + Vector3.up * 0.02f, Vector3.down, 0.7f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        { ok = false; break; }
                    }
                    // a wall face just under the edge, flush with it or a little outside
                    if (ok && Physics.Raycast(at + ed.o * 0.3f - Vector3.up * 0.5f, -ed.o, 0.45f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) ok = false;
                    if (ok && Physics.Raycast(at + ed.o * 0.15f - Vector3.up * 0.03f, Vector3.down, out var h, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                        && h.distance < 1.9f) ok = false;    // no room under it
                    open[k] = ok;
                }
                int low = 0, high = 0;
                while (low < N && open[low]) low++;
                while (high < N && open[N - 1 - high]) high++;
                int run = Mathf.Max(low, high);
                float span = run / (float)N * ed.len * 2f;
                if (run >= 3 && span > best) { best = span; pick = e; pickRun = run; pickFromLow = low >= high; }
            }
            if (pick < 0) return;
            var p = edges[pick];
            Vector3 edgeMid = under + p.o * (p.reach + 0.03f) - Vector3.up * 0.01f;
            float room = pickRun / (float)N * p.len * 2f - 0.2f;
            float w = Mathf.Min(room, p.len * 2f * 0.42f, 1.1f + 0.15f * (seed % 3)), hgt = 0.7f + 0.1f * (seed % 3);
            if (w < 0.6f) return;
            Vector3 start = pickFromLow ? edgeMid - p.along * (p.len - 0.2f) : edgeMid + p.along * (p.len - 0.2f - w);
            Piece(root, "Shelter canvas " + seed, start, Along(p.along), w, hgt, 12, 9, mat, pinHoist: false);
            if (s_last != null) s_anchor[s_last] = roof;
        }

        /// <summary>Tarps lashed to the inner face of fence panels spread round the map.</summary>
        private static void FenceTarps(Transform root, List<BoxCollider> panels, LR2FxLibrary lib, int want, int seed)
        {
            if (panels.Count == 0 || want <= 0) return;
            // by bearing from the middle of the map (the maps are built round the origin)
            panels.Sort((a, b) => Bearing(a).CompareTo(Bearing(b)));
            var used = new HashSet<BoxCollider>();
            int offset = Mathf.Abs(seed * 7) % panels.Count, per = Mathf.Max(1, panels.Count / want);
            for (int slot = 0; slot < want; slot++)
            {
                // evenly round the map: from the slot's own panel onward until one has room
                for (int k = 0; k < per; k++)
                {
                    var pnl = panels[(offset + slot * per + k) % panels.Count];
                    if (used.Contains(pnl)) continue;
                    if (Tarp(root, pnl, slot == 1 && lib.clothTarp != null ? lib.clothTarp : lib.clothCanvas, seed + slot)) { used.Add(pnl); break; }
                }
            }
        }

        private static float Bearing(Collider c)
        {
            Vector3 p = c.bounds.center;
            return Mathf.Atan2(p.z, p.x);
        }

        private static bool Tarp(Transform root, BoxCollider pnl, Material mat, int seed)
        {
            var t = pnl.transform;
            Vector3 along = t.right, up = t.up;
            float pw = pnl.size.x * Mathf.Abs(t.lossyScale.x), ph = pnl.size.y * Mathf.Abs(t.lossyScale.y);
            if (pw < 1.5f || ph < 1.6f) return false;
            Vector3 topMid = t.TransformPoint(pnl.center + new Vector3(0f, pnl.size.y * 0.5f, 0f));
            Vector3 n = Vector3.Cross(along, up).normalized;           // the panel's face
            Vector3 inward = -topMid; inward.y = 0f;
            if (Vector3.Dot(n, inward) < 0f) n = -n;
            // room on the inner side (nothing within 1.2 m at chest height), so it is seen and nothing stands in it
            Vector3 chest = topMid - up * (ph * 0.55f) + n * 0.15f;
            if (Physics.Raycast(chest, n, 1.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return false;
            if (Physics.CheckSphere(chest + n * 0.25f, 0.12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return false;
            float w = Mathf.Min(pw - 0.25f, 1.5f + 0.25f * (seed % 3)), h = Mathf.Min(ph - 0.6f, 1.05f + 0.15f * (seed % 3));
            Vector3 start = topMid - up * 0.12f - along * (w * 0.5f) + n * 0.12f;
            // the cloth's x along the panel, its y up the panel (it leans with it)
            var rot = Quaternion.LookRotation(Vector3.Cross(along, up), up);
            Piece(root, "Fence tarp " + seed, start, rot, w, h, 12, 9, mat, pinHoist: false);
            if (s_last == null) return false;
            Tie(s_last, 12, 9, w, h);
            s_anchor[s_last] = pnl;
            return true;
        }

        /// <summary>Lashed: the top pinned, the bottom corners tied, nothing more than 10 cm off its place.</summary>
        private static void Tie(Cloth cloth, int cols, int rows, float width, float height)
        {
            var cv = cloth.vertices;
            var co = cloth.coefficients;
            for (int i = 0; i < co.Length && i < cv.Length; i++)
            {
                float depth = Mathf.Clamp01(-cv[i].y / height), side = Mathf.Clamp01(Mathf.Min(cv[i].x, width - cv[i].x) / (width * 0.5f));
                float free = 0.10f * Mathf.SmoothStep(0f, 1f, depth * 2.5f);
                bool corner = depth > 0.92f && side < 0.08f;
                co[i].maxDistance = depth < 0.01f ? 0f : corner ? 0.02f : Mathf.Lerp(0.03f, free, Mathf.Clamp01(side * 3f));
            }
            cloth.coefficients = co;
            s_hanging.Remove(cloth);
            s_tied.Add(cloth);
        }

        /// <summary>Called by the runner: a piece whose roof or panel is gone goes too.</summary>
        private static bool Unheld(Cloth c)
        {
            if (!s_anchor.TryGetValue(c, out var a)) return false;
            // a hole shot in it turns the box into a cell wall (its box collider off): it still stands while that is there
            if (a != null && a.gameObject.activeInHierarchy && (a.enabled || a.GetComponent<CellWall>() != null)) return false;
            s_anchor.Remove(c);
            s_tied.Remove(c);
            s_hanging.Remove(c);
            var mesh = c.TryGetComponent(out SkinnedMeshRenderer smr) ? smr.sharedMesh : null;
            Object.Destroy(c.gameObject);
            if (mesh != null) Object.Destroy(mesh);   // the piece's own mesh (Piece), after the cloth that uses it
            return true;
        }
    }
}

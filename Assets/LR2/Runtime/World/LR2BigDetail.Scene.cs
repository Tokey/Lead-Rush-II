using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B420: the large things that only stand there get the same making: the cranes behind the walls, the round tanks and settling
    /// basins, and the big pipes (LR2BigDetail.Pipe.cs). Their old meshes are no longer drawn; colliders are not touched. Started as
    /// a step of <see cref="LR2Places"/> (an existing load path), so it runs after LR2BigFall has taken its cranes.
    /// </summary>
    internal static partial class LR2BigDetail
    {
        private const int Paint = 0, Dark = 1, Stone = 2, White = 3, Pane = 4, Extra = 5, Bare = 6, Innards = 7, Count = 8;

        internal static void Standing(Scene scene, Transform home, List<Renderer> hidden, List<Action> later)
        {
            if (!On) return;
            var go = new GameObject("[LR2 big things]");
            go.transform.SetParent(home, false);
            var by = OwnerOn(go);
            var cranes = new List<MeshRenderer>();
            var tanks = new List<Transform>();
            var pipes = new List<Transform>();
            var modules = new List<Transform>();
            var bridges = new List<MeshRenderer>();
            var sheets = new List<Transform>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(false))
                {
                    if (t.name == "RS_Crane" && t.TryGetComponent(out MeshRenderer r) && r.enabled) cranes.Add(r);
                    else if (t.name == "SM_Slio1" || t.name == "SM_Slio2" || t.name == "SM_CylenderBuilding") tanks.Add(t);
                    else if (t.name == "SM_BigPipe") pipes.Add(t);
                    else if (t.name.StartsWith("SM_PipeMadule", StringComparison.Ordinal) && !t.name.Contains("LOD")) modules.Add(t);
                    else if ((t.name == "PipeBridgeN" || t.name == "PipeBridgeS") && t.TryGetComponent(out MeshRenderer m) && m.enabled) bridges.Add(m);
                    else if (t.name == "Roof" && t.parent != null && t.parent.name.StartsWith("Shelter ", StringComparison.Ordinal)) sheets.Add(t);
                }
            int first = later.Count;
            // one thing a frame
            (Material yellow, Material white, Material dark) coats = default;
            if (cranes.Count > 0) later.Add(() => coats = CraneCoats(by, new Color(0.8f, 0.52f, 0.08f), 101));
            foreach (var r in cranes) later.Add(() => { if (coats.yellow != null && r != null && r.enabled) Crane(go.transform, by, r, coats, hidden); });
            if (tanks.Count + pipes.Count > 0) later.Add(() => Rust());
            int n = 0;
            foreach (var t in tanks) { int k = n++; later.Add(() => { if (t != null) Tank(go.transform, by, t, k, hidden); }); }
            if (pipes.Count > 0) later.Add(() => Pipes(go.transform, by, pipes, hidden));
            if (modules.Count > 0) later.Add(() => Modules(go.transform, by, modules, hidden));
            if (bridges.Count > 0) later.Add(() => Girders(go.transform, by, bridges, hidden));
            if (sheets.Count > 0) later.Add(() => Undersides(go.transform, by, sheets));
            // how long the longest of these frames takes, for the log
            double longest = 0;
            for (int i = first; i < later.Count; i++)
            {
                var step = later[i];
                bool last = i == later.Count - 1;
                later[i] = () =>
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    step();
                    longest = Math.Max(longest, clock.Elapsed.TotalMilliseconds);
                    if (last) Debug.Log($"[LR2] big detail: standing things made, longest frame {longest:0} ms");
                };
            }
        }

        /// <summary>The shape as a drawn thing at a place, its parts in <paramref name="mats"/>.</summary>
        private static MeshRenderer Put(Transform parent, Owned by, string name, LR2SteelShape s, Material[] mats, Vector3 at, Quaternion turn, bool shadows)
        {
            var used = new List<int>();
            var mesh = s.ToMesh("LR2 big " + name, Vector3.zero, used);
            by.made.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(at, turn);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            var m = new Material[used.Count];
            for (int i = 0; i < m.Length; i++) m[i] = mats[used[i]];
            r.sharedMaterials = m;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            long corners = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) corners += mesh.GetIndexCount(i);
            Debug.Log($"[LR2] big detail: {name}, {corners / 3} triangles in {mesh.subMeshCount} parts");
            return r;
        }

        private static void Hide(Renderer r, List<Renderer> hidden)
        {
            if (!r.enabled) return;
            r.enabled = false;
            hidden.Add(r);
        }

        // ------------------------------------------------------------------------------------------------ cranes

        private static void Crane(Transform home, Owned by, MeshRenderer old, (Material yellow, Material white, Material dark) coats, List<Renderer> hidden)
        {
            var was = old.sharedMaterials;
            Material Find(string part, Material otherwise)
            {
                foreach (var m in was) if (m != null && m.name.Contains(part)) return m;
                return otherwise;
            }
            var mats = new Material[Count];
            mats[Paint] = coats.yellow; mats[Dark] = coats.dark; mats[White] = coats.white;
            mats[Stone] = Find("Concrete", coats.dark);
            mats[Pane] = Find("Glass", coats.dark);
            var hull = Find("Hull", null);
            var s = new LR2SteelShape(Count);
            if (hull != null)
            {
                var sheet = new Sheet(512, 512, 2f, 2f);
                var rust = Rust();
                mats[Extra] = Painted(by, "barge hull", sheet, new Vector2(2f, 2f), new Color(0.05f, 0.05f, 0.06f), () => SteelTile(sheet, rust, new Color(0.1f, 0.13f, 0.17f), 0.45f, 131)) ?? hull;
            }
            by.Shape(() => { if (hull == null) TowerCrane(s); else Barge(s); }, () =>
            {
                if (old == null || !old.enabled) return;
                Put(home, by, "crane", s, mats, old.transform.position, old.transform.rotation, true);
                Hide(old, hidden);
            });
        }

        /// <summary>The tower crane of the walls, at its measures (LR2MapBuilder.TowerCraneParts).</summary>
        private static void TowerCrane(LR2SteelShape s)
        {
            const float H = 26f, LJ = 24f, LC = 8f, top = 1f + H, yJ = top + 1.4f;
            Vector3 V(float x, float y, float z = 0f) => new Vector3(x, y, z);
            s.Box(Stone, V(0f, 0.5f), V(4.6f, 1f, 4.6f));
            s.Lattice(Paint, V(0f, 1f), V(0f, top), 1.6f, 1.6f, 10, 0.14f, 0.07f, Vector3.forward);
            for (int i = -1; i <= 1; i += 2) s.Flat(Dark, V(i * 0.2f, 1f, 0.6f), V(i * 0.2f, top, 0.6f), Vector3.forward, 0.06f, 0.012f);
            for (float y = 1.3f; y < top; y += 0.3f) s.Rod(Dark, V(-0.2f, y, 0.6f), V(0.2f, y, 0.6f), 0.016f, 4);
            s.Box(Paint, V(0f, top + 0.35f), V(2.2f, 0.7f, 2.2f));
            s.Tube(Dark, V(0f, top - 0.12f), V(0f, 0.14f), 1.15f, 1.15f, 32, 1, true);
            Cab(s, White, Pane, Dark, V(0.4f, top - 0.4f, 1.55f), V(1.4f, 1.8f, 1.2f));
            Rails(s, Paint, V(1.2f, top + 0.7f, -1.2f), V(1.2f, top + 0.7f, 1.2f), V(-1.2f, top + 0.7f, 1.2f), V(-1.2f, top + 0.7f, -1.2f), V(1.2f, top + 0.7f, -1.2f));
            s.Lattice(Paint, V(1.1f, yJ), V(1.1f + LJ, yJ), 1.1f, 1.2f, 12, 0.12f, 0.06f, Vector3.up);
            s.Lattice(Paint, V(-1.1f, yJ), V(-1.1f - LC, yJ), 1.1f, 0.9f, 4, 0.12f, 0.06f, Vector3.up);
            Slabs(s, Stone, Dark, V(-1.1f - LC + 0.57f, yJ - 1.2f), V(0.553f, 0f), 4, V(0.5f, 2f, 1.5f));
            Vector3 apex = V(0f, top + 6.5f);
            s.Lattice(Paint, V(0f, top + 0.7f), apex, 1f, 1f, 3, 0.12f, 0.06f, Vector3.forward);
            Sheave(s, Dark, apex, Vector3.forward, 0.32f);
            s.Rod(Dark, apex, V(1.1f + LJ * 0.62f, yJ + 0.6f), 0.03f, 5);
            s.Rod(Dark, apex, V(-1.1f - LC, yJ + 0.45f), 0.03f, 5);
            float tx = 1.1f + LJ * 0.5f;
            s.Box(Dark, V(tx, yJ - 0.8f), V(0.9f, 0.35f, 1f));
            for (int i = -1; i <= 1; i += 2) s.Rod(Dark, V(tx + i * 0.12f, yJ - 0.95f), V(tx + i * 0.12f, yJ - 9.5f), 0.018f, 4);
            Hook(s, Paint, Dark, V(tx, yJ - 9.4f));
        }

        /// <summary>The floating crane moored at the quay, at its measures (LR2MapBuilder.FloatingCraneParts).</summary>
        private static void Barge(LR2SteelShape s)
        {
            const float dk = 1f, len = 16f, beam = 8f;
            Vector3 V(float x, float y, float z = 0f) => new Vector3(x, y, z);
            s.Box(Extra, V(0f, -0.2f), V(len, 2.4f, beam));
            for (int e = -1; e <= 1; e += 2) s.Box(Extra, V(e * (len * 0.5f + 0.5f), dk - 0.5f), V(1.4f, 1f, beam * 0.98f), Quaternion.Euler(0f, 0f, e * 35f));
            for (int j = -1; j <= 1; j += 2)
            {
                s.Flat(Dark, V(-len * 0.5f, dk - 0.1f, j * (beam * 0.5f + 0.06f)), V(len * 0.5f, dk - 0.1f, j * (beam * 0.5f + 0.06f)), Vector3.up, 0.22f, 0.14f);
                // old tyres as fenders
                for (float x = -len * 0.42f; x < len * 0.45f; x += 2.6f)
                {
                    for (int k = 0; k < 12; k++)
                    {
                        float a = k * Mathf.PI / 6f, b = (k + 1) * Mathf.PI / 6f;
                        s.Rod(Dark, V(x + Mathf.Cos(a) * 0.36f, 0.45f + Mathf.Sin(a) * 0.36f, j * (beam * 0.5f + 0.16f)), V(x + Mathf.Cos(b) * 0.36f, 0.45f + Mathf.Sin(b) * 0.36f, j * (beam * 0.5f + 0.16f)), 0.13f, 8);
                    }
                    s.Rod(Dark, V(x, 0.8f, j * (beam * 0.5f + 0.1f)), V(x, dk, j * (beam * 0.5f + 0.02f)), 0.02f, 4);
                }
                Rails(s, Dark, V(-len * 0.48f, dk, j * (beam * 0.5f - 0.15f)), V(len * 0.48f, dk, j * (beam * 0.5f - 0.15f)));
                for (int e = -1; e <= 1; e += 2)
                    for (int k = -1; k <= 1; k += 2)
                    {
                        Vector3 p = V(e * len * 0.44f + k * 0.2f, dk, j * (beam * 0.5f - 0.55f));
                        s.Rod(Dark, p, p + V(0f, 0.34f), 0.09f, 10);
                        s.Rod(Dark, p + V(0f, 0.34f), p + V(0f, 0.42f), 0.14f, 10);
                    }
            }
            s.Box(Paint, V(-3.5f, dk + 1.6f), V(5.2f, 3.2f, 4.6f));
            Cab(s, White, Pane, Dark, V(-1.2f, dk + 2.2f, 2f), V(1.4f, 1.8f, 1.2f));
            for (int k = 0; k < 9; k++) s.Box(Dark, V(-4.6f, dk + 1.3f + k * 0.13f, 2.31f), V(1.4f, 0.05f, 0.05f), Quaternion.Euler(28f, 0f, 0f));
            Rails(s, Paint, V(-1f, dk + 3.2f, -2.2f), V(-6f, dk + 3.2f, -2.2f), V(-6f, dk + 3.2f, 2.2f), V(-2f, dk + 3.2f, 2.2f));
            Slabs(s, Stone, Dark, V(-6.75f, dk + 1.2f), V(0.36f, 0f), 3, V(0.34f, 2.4f, 4.2f));
            Vector3 aTop = V(-2.2f, dk + 13f);
            for (int j = -1; j <= 1; j += 2)
            {
                s.Box(Paint, (V(-0.6f, dk, j * 2.6f) + aTop) * 0.5f, V(0.36f, Vector3.Distance(V(-0.6f, dk, j * 2.6f), aTop), 0.36f), Quaternion.FromToRotation(Vector3.up, aTop - V(-0.6f, dk, j * 2.6f)));
                s.Box(Paint, (V(-6.5f, dk, j * 2.8f) + aTop) * 0.5f, V(0.26f, Vector3.Distance(V(-6.5f, dk, j * 2.8f), aTop), 0.26f), Quaternion.FromToRotation(Vector3.up, aTop - V(-6.5f, dk, j * 2.8f)));
            }
            const float ang = 48f * Mathf.Deg2Rad, LB = 24f;
            Vector3 piv = V(0.8f, dk + 1.2f), tip = piv + V(Mathf.Cos(ang), Mathf.Sin(ang)) * LB;
            s.Lattice(Paint, piv, tip, 1.4f, 1.1f, 12, 0.14f, 0.07f, Vector3.up);
            s.Rod(Dark, aTop, tip, 0.04f, 5);
            s.Rod(Dark, aTop + V(0f, -0.5f), tip + V(-0.3f, -0.2f), 0.04f, 5);
            Sheave(s, Dark, aTop, Vector3.forward, 0.34f);
            Sheave(s, Dark, tip, Vector3.forward, 0.42f);
            s.Rod(Dark, tip, V(tip.x, dk + 4.2f), 0.025f, 4);
            Hook(s, Paint, Dark, V(tip.x, dk + 4.2f));
        }

        // ------------------------------------------------------------------------------------------------ tanks and basins

        private static bool Tank(Transform home, Owned by, Transform t, int n, List<Renderer> hidden)
        {
            var renderers = t.GetComponentsInChildren<MeshRenderer>(true);
            MeshRenderer lod0 = null;
            foreach (var r in renderers) if (r.enabled && r.name.EndsWith("LOD0", StringComparison.Ordinal)) lod0 = r;
            if (lod0 == null) return false;
            Bounds b = lod0.bounds;
            var rust = Rust();
            float r0 = Mathf.Min(b.size.x, b.size.z) * 0.5f;
            bool basin = b.size.y < 3.5f;
            var map = t.gameObject.scene.name;
            int seed = 300 + n * 13 + map.Length;
            // towards the middle of the map: where the holes and numbers go
            float face = Mathf.Atan2(-b.center.z, -b.center.x);
            var paints = new[] { new Color(0.66f, 0.62f, 0.52f), new Color(0.5f, 0.2f, 0.13f), new Color(0.3f, 0.42f, 0.34f), new Color(0.27f, 0.36f, 0.46f) };
            var v = new Vessel
            {
                foot = Vector3.zero, r = r0, seed = seed, paint = paints[(n + map.Length) % paints.Length], rusted = basin ? 0.45f : 0.24f,
                high = basin ? b.size.y : b.size.y * 0.84f, roof = b.size.y * 0.16f, apex = 0.5f, open = basin,
                plates = Mathf.Max(8, Mathf.RoundToInt(r0 * 6.28f / 3f)), perPlate = 7, rows = 4, roofSides = 72, buckle = 0.04f, lap = 0.03f,
                courses = basin ? 2 : Mathf.Max(3, Mathf.RoundToInt(b.size.y * 0.84f / 1.55f)), rivets = false,
                holeAt = face + (n % 2 == 0 ? 0.45f : -0.55f), holeY = b.size.y * 0.45f, holeR = basin ? 0f : n % 3 == 2 ? 0f : 0.95f,
                burntAt = n % 2 == 0 ? face - 0.6f : float.NaN, numberAt = face - (n % 2 == 0 ? 0.1f : -0.25f), number = basin ? "" : (11 + seed % 70).ToString(),
                limeAt = face + 0.9f, bullets = 30,
            };
            var skin = v.NewSheet(2048);
            var steel = new Sheet(512, 512, 2f, 2f);
            var inner = new Sheet(256, 256, 2f, 2f);
            var mats = new Material[Count];
            mats[Paint] = Painted(by, "tank " + seed, skin, Vector2.one, v.paint * 0.4f, () => v.Paint(skin, rust));
            mats[Dark] = Painted(by, "tank steel " + seed, steel, new Vector2(2f, 2f), new Color(0.1f, 0.07f, 0.05f), () => SteelTile(steel, rust, new Color(0.2f, 0.2f, 0.19f), 0.4f, seed));
            mats[Innards] = Painted(by, "tank inside " + seed, inner, new Vector2(2f, 2f), new Color(0.03f, 0.02f, 0.02f), () =>
            {
                SteelTile(inner, rust, new Color(0.06f, 0.05f, 0.04f), 0.5f, seed + 1);
                Array.Clear(inner.smooth, 0, inner.smooth.Length); Array.Clear(inner.metal, 0, inner.metal.Length);
            });
            if (mats[Paint] == null) return false;
            var s = new LR2SteelShape(Count);
            by.Shape(() => { v.Build(s, Paint, Innards, Dark); TankFittings(s, v, face, basin); }, () =>
            {
                if (t == null) return;
                Put(home, by, "tank", s, mats, new Vector3(b.center.x, b.min.y, b.center.z), Quaternion.identity, true);
                var group = t.GetComponentInChildren<LODGroup>();
                if (group != null) group.enabled = false;
                foreach (var r in renderers) if (r != null) Hide(r, hidden);
            });
            return true;
        }

        /// <summary>What a tank carries: rings, the stair that winds up it, the roof rail, hatches, pipes at its foot.</summary>
        private static void TankFittings(LR2SteelShape s, Vessel v, float face, bool basin)
        {
            float r = v.r, high = v.high;
            Vector3 At(float a, float radius, float y) => new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);
            const int Round = 64;
            for (int i = 0; i < Round; i++)
            {
                float a = i * Mathf.PI * 2f / Round, b = (i + 1) * Mathf.PI * 2f / Round;
                s.Flat(Dark, At(a, r + 0.07f, high), At(b, r + 0.07f, high), Vector3.up, 0.12f, 0.1f);
                s.Flat(Dark, At(a, r + 0.06f, 0.08f), At(b, r + 0.06f, 0.08f), Vector3.up, 0.16f, 0.08f);
            }
            // a footing of its own reaching into the ground
            s.Tube(Dark, new Vector3(0f, -1.2f, 0f), Vector3.up * 1.2f, r + 0.25f, r + 0.18f, Round, 1, false);
            if (basin)
            {
                // the raking bridge across, on a post in the middle
                float a = face + 1.1f;
                Vector3 p = At(a, r + 0.15f, high + 0.12f), q = At(a + Mathf.PI, r + 0.15f, high + 0.12f), side = At(a + Mathf.PI * 0.5f, 0.5f, 0f);
                for (int i = -1; i <= 1; i += 2)
                {
                    s.Channel(Dark, p + side * i, q + side * i, Vector3.up, side * i, 0.22f, 0.08f, 0.015f);
                    Rails(s, Dark, p + side * i, q + side * i);
                }
                for (float k = 0.02f; k < 1f; k += 0.035f) s.Flat(Dark, Vector3.Lerp(p, q, k) - side, Vector3.Lerp(p, q, k) + side, q - p, 0.1f, 0.02f);
                s.Rod(Dark, new Vector3(0f, 0f, 0f), new Vector3(0f, high + 0.8f, 0f), 0.14f, 14);
                s.Box(Dark, new Vector3(0f, high + 0.85f, 0f), new Vector3(0.7f, 0.5f, 0.55f));
                return;
            }
            // the stair: steps bracketed to the wall, their stringer and rail
            float turn = 0.19f / Mathf.Max(1f, r), rise = 0.17f;
            float start = face + 1.25f;
            Vector3 last = At(start, r + 0.9f, 0f);
            int steps = Mathf.FloorToInt(high / rise);
            for (int i = 0; i < steps; i++)
            {
                float a = start - i * turn * 1.4f, y = i * rise + 0.15f;
                bool gone = i > steps * 0.55f && i < steps * 0.55f + 4;      // a stretch is shot away
                Vector3 outer = At(a, r + 0.85f, y);
                if (!gone)
                {
                    s.Flat(Dark, At(a, r, y), outer, At(a + 1.5708f, 1f, 0f), 0.26f, 0.035f);
                    if (i % 4 == 0) { s.Rod(Dark, outer, outer + Vector3.up * 1f, 0.028f, 5); s.Rod(Dark, At(a, r, y - 0.5f), outer, 0.025f, 4); }
                    if (i > 0) { s.Flat(Dark, last - Vector3.up * 0.08f, outer - Vector3.up * 0.08f, Vector3.up, 0.2f, 0.03f); s.Rod(Dark, last + Vector3.up, outer + Vector3.up, 0.032f, 5); }
                }
                last = outer;
            }
            // the rail round the roof edge
            for (int i = 0; i < 32; i++)
            {
                if (i == 7) continue;
                float a = i * Mathf.PI / 16f, b = (i + 1) * Mathf.PI / 16f;
                Vector3 p = At(a, r - 0.05f, high + 0.06f), q = At(b, r - 0.05f, high + 0.06f);
                s.Rod(Dark, p, p + Vector3.up * 0.95f, 0.03f, 5);
                s.Rod(Dark, p + Vector3.up * 0.95f, i == 8 ? Vector3.Lerp(p, q, 0.6f) + Vector3.up * 0.3f : q + Vector3.up * 0.95f, 0.032f, 5);
                if (i != 8) s.Rod(Dark, p + Vector3.up * 0.5f, q + Vector3.up * 0.5f, 0.022f, 4);
            }
            // vents and a hatch on the dome, the manway low on the wall, a pipe down and away
            float top = high + v.roof;
            s.Tube(Dark, new Vector3(0f, top - 0.05f, 0f), Vector3.up * 0.45f, 0.45f, 0.45f, 24, 1, true);
            s.Tube(Dark, new Vector3(0f, top + 0.45f, 0f), Vector3.up * 0.2f, 0.7f, 0.15f, 24, 1, true);
            s.Box(Dark, At(face, r * 0.55f, high + v.roof * 0.48f), new Vector3(0.9f, 0.3f, 0.9f), Quaternion.Euler(0f, 25f, 12f));
            Vector3 n = At(face - 0.3f, 1f, 0f);
            s.Tube(Dark, At(face - 0.3f, r - 0.05f, 0.9f), n * 0.22f, 0.45f, 0.45f, 24, 1, true);
            for (int k = 0; k < 12; k++) s.Stud(Dark, At(face - 0.3f, r + 0.17f, 0.9f) + Vector3.Cross(Vector3.up, n) * (Mathf.Cos(k * 0.524f) * 0.38f) + Vector3.up * (Mathf.Sin(k * 0.524f) * 0.38f), n, 0.04f, 0.04f);
            float pa = face - 1.1f;
            Vector3 o0 = At(pa, r, high - 0.5f), o1 = At(pa, r + 0.55f, high - 0.6f), o2 = At(pa, r + 0.55f, 0.35f), o3 = At(pa, r + 2.6f, 0.35f);
            s.Rod(Dark, o0, o1, 0.17f, 14); s.Rod(Dark, o1, o2, 0.17f, 14); s.Rod(Dark, o2, o3, 0.17f, 14);
            foreach (var p in new[] { o0, o1, o2 }) s.Rod(Dark, p - Vector3.up * 0.06f, p + Vector3.up * 0.06f, 0.24f, 14);
            for (float y = 1.2f; y < high - 1f; y += 1.7f) s.Flat(Dark, At(pa, r, y), At(pa, r + 0.55f, y), Vector3.up, 0.1f, 0.03f);
        }
    }
}

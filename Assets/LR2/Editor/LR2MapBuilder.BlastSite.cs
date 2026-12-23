using System;
using System.Collections.Generic;
using System.IO;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using LR2.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;
using static LR2.EditorTools.LR2EditorUtil;
using Object = UnityEngine.Object;

namespace LR2.EditorTools
{
    /// <summary>
    /// 12-23 (user: "Make the map bigger to accomodate"): the part of a map where a missile hit, built from the numbers in
    /// LR2MapSitePlans.json with the same walls, berms, floors and props the map is made of. Called by <see cref="LR2MapSite"/> on a scene that
    /// is already built; it only ever adds its own root object. What stands in the way is listed, never changed here (LR2SiteGate switches it
    /// off while the part is open).
    /// </summary>
    public static partial class LR2MapBuilder
    {
        // ------------------------------------------------------------------------------------------------ the plan (JsonUtility)
#pragma warning disable 0649
        [Serializable] internal sealed class SitePlans { public SitePlan[] sites; }

        [Serializable]
        internal sealed class SitePlan
        {
            public string map;
            public int seed;
            public float radius, yaw, cx, cz;
            /// <summary>x, z, x, z ...: the new edge of the play area from one end of the old one to the other.</summary>
            public float[] edge;
            public SiteWall[] walls;
            /// <summary>Two openings, each x, z, x, z.</summary>
            public float[] open;
            /// <summary>Segments of the old outline that the openings are in.</summary>
            public int[] segments;
            /// <summary>Paths below the map's root: what the blast took away.</summary>
            public string[] off;
            public SiteItem[] clone, cover;
            /// <summary>x, z, yaw.</summary>
            public float[] spawn;
            public float[] patrol;
            public string[] ground;
            /// <summary>x from, x to, z from, z to: more floor where the map's floor ends.</summary>
            public float[] extra;
            public string lampFrom;
            /// <summary>x, height, z, direction the lamp faces.</summary>
            public float[] lamp;
            /// <summary>Saltworks: height of the earth behind the new walls, 0 for a flat map.</summary>
            public float hill;

            public Vector2 Middle => new Vector2(cx, cz);
            public Vector2[] Edge => Points(edge);
        }

        [Serializable] internal sealed class SiteWall { public string kind; public float h, y; public float[] p; }
        [Serializable] internal sealed class SiteItem { public string from; public float x, y, z, yaw, tip; }
#pragma warning restore 0649

        internal const string SiteRootName = "BlastSite";
        private const string SiteMeshDir = "Assets/LR2/Meshes/BlastSite";
        private const float FloorDrop = 0.6f;

        internal static Vector2[] Points(float[] a)
        {
            var p = new Vector2[a.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(a[2 * i], a[2 * i + 1]);
            return p;
        }

        /// <summary>Everything the step needs to know after building.</summary>
        internal sealed class SiteBuild
        {
            public SitePlan plan;
            public LR2BlastSiteShape shape;
            public Transform map, root, open, boundary, floor, clip, props, rubble, spawns, tactical, cover;
            public Vector2[] outline, union, edge;
            public readonly List<GameObject> walls = new List<GameObject>(), things = new List<GameObject>();
            public readonly List<string> why = new List<string>();
            public Terrain terrain;
            public RectInt heightsAt, layersAt;
            public byte[] heights = Array.Empty<byte>(), layers = Array.Empty<byte>();
            public LR2SiteGate gate;
            public int errors;

            public void Off(GameObject g, string reason, bool wall = false)
            {
                if (g == null || walls.Contains(g) || things.Contains(g)) return;
                (wall ? walls : things).Add(g);
                why.Add(FullPath(g.transform) + " | " + reason);
            }

            public void Error(string text) { errors++; Debug.LogError("[LR2 Site] " + plan.map + ": " + text); }
        }

        internal static string FullPath(Transform t)
        {
            string s = t.name;
            for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s;
            return s;
        }

        /// <summary>A group of the map by its path. Some maps hold an empty group of the same name before the real one: the one with the most in it.</summary>
        private static Transform Group(SiteBuild s, string path)
        {
            Transform best = null;
            void Walk(Transform t, string[] names, int at)
            {
                foreach (Transform c in t)
                {
                    if (c.name != names[at]) continue;
                    if (at < names.Length - 1) Walk(c, names, at + 1);
                    else if (best == null || c.childCount > best.childCount) best = c;
                }
            }
            Walk(s.map, path.Split('/'), 0);
            return best;
        }

        /// <summary>True in the new ground: inside the new edge and not inside the old one.</summary>
        internal static bool InSite(SiteBuild s, Vector2 p) => PointInPolygon(s.edge, p) && !PointInPolygon(s.outline, p);

        internal static Vector2[] OutlineOf(string map)
        {
            switch (map)
            {
                case "Saltworks": return SaltworksOutline;
                case "Foundry": return B335FoundryOutline;
                case "Deadsector": return B335DeadsectorOutline;
                case "TestRange": return B335TestRangeOutline;
                default: throw new ArgumentException("no outline for " + map);
            }
        }

        // ------------------------------------------------------------------------------------------------ build

        internal static SiteBuild BuildSite(SitePlan plan, Transform map)
        {
            var s = new SiteBuild { plan = plan, map = map, outline = OutlineOf(plan.map), edge = plan.Edge };
            s.shape = LR2BlastSiteShape.Make(plan.seed, plan.radius, plan.yaw, FloorDrop);
            s.union = Union(s);
            var savedMats = _m;
            var savedRnd = _rnd;
            var savedOutline = _outline;
            try
            {
                _rnd = new System.Random(plan.seed * 7919 + 13);
                _outline = s.union;
                _m = MatsOf(s);
                KeepSharedMeshes();
                EnsureFolder(SiteMeshDir);

                s.root = new GameObject(SiteRootName).transform;
                s.root.SetAsLastSibling();
                s.open = Child(s.root, "Open");
                s.boundary = Child(s.open, "Boundary");      // its parent is not "Structures": WallBreach leaves it alone when it rolls its holes, and still treats it as an outer wall
                s.floor = Child(s.open, "Ground");
                s.rubble = Child(s.open, "Rubble");
                s.props = Child(s.open, "Props");
                s.clip = Child(s.open, "PlayerClip");
                s.spawns = Child(s.open, "Spawns");
                s.tactical = Child(s.open, "Tactical");
                s.cover = Child(s.open, "Cover");

                TakenAway(s);
                SiteWalls(s);
                SiteFloor(s);
                Crater(s);
                SiteProps(s);
                SiteLamp(s);
                SiteClip(s);
                SitePoints(s);
                if (plan.hill > 0f) CutHill(s);
                Physics.SyncTransforms();
                LeftOver(s);
            }
            finally { _m = savedMats; _rnd = savedRnd; _outline = savedOutline; }
            return s;
        }

        /// <summary>The old outline with the piece between the two ends of the new edge replaced by the new edge.</summary>
        private static Vector2[] Union(SiteBuild s)
        {
            int Nearest(Vector2 p)
            {
                int best = 0;
                float d = float.MaxValue;
                for (int i = 0; i < s.outline.Length; i++)
                {
                    float q = DistanceToOutline(new[] { s.outline[i], s.outline[(i + 1) % s.outline.Length] }, p);
                    if (q < d) { d = q; best = i; }
                }
                return best;
            }
            var e = new List<Vector2>(s.edge);
            int a = Nearest(e[0]), b = Nearest(e[e.Count - 1]);
            if (a > b) { e.Reverse(); (a, b) = (b, a); }
            var u = new List<Vector2>();
            for (int i = 0; i <= a; i++) u.Add(s.outline[i]);
            u.AddRange(e);
            for (int i = b + 1; i < s.outline.Length; i++) u.Add(s.outline[i]);
            return u.ToArray();
        }

        /// <summary>The materials of the map's own edge, read from its walls, so nothing is made or saved again.</summary>
        private static Mats MatsOf(SiteBuild s)
        {
            Material Of(string start)
            {
                foreach (Transform c in Group(s, "Environment/Structures/Boundary"))
                    if (c.name.StartsWith(start, StringComparison.Ordinal) && c.TryGetComponent(out MeshRenderer r) && r.sharedMaterial != null) return r.sharedMaterial;
                return null;
            }
            var wall = Of("Wall_Edge");
            var berm = Of("Berm");
            var rust = Of("Rebar");
            if (wall == null || berm == null) s.Error("no material on Wall_Edge or Berm");
            return new Mats { wallPlaster = wall, concrete = berm, rust = rust != null ? rust : wall };
        }

        /// <summary>Meshes that other maps use too are taken as they are on disk; without this the builder would write them again.</summary>
        private static void KeepSharedMeshes()
        {
            foreach (var guid in AssetDatabase.FindAssets("SM_LR2_ t:Mesh", new[] { ProcMeshDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid), name = Path.GetFileNameWithoutExtension(path);
                if (_procMeshes.TryGetValue(name, out var there) && there != null) continue;
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (mesh != null) _procMeshes[name] = mesh;
            }
        }

        // ------------------------------------------------------------------------------------------------ what the blast took

        /// <summary>The object with this path below the map. Many props share a name: "path@x,z" is the one that stands there.</summary>
        private static GameObject One(SiteBuild s, string path)
        {
            string whole = path;
            Vector2 at = default;
            int sign = path.IndexOf('@');
            if (sign >= 0)
            {
                var xz = path.Substring(sign + 1).Split(',');
                at = new Vector2(float.Parse(xz[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(xz[1], System.Globalization.CultureInfo.InvariantCulture));
                path = path.Substring(0, sign);
            }
            GameObject found = null;
            int n = 0;
            void Walk(Transform t, string[] names, int i)
            {
                foreach (Transform c in t)
                {
                    if (c.name != names[i]) continue;
                    if (i < names.Length - 1) { Walk(c, names, i + 1); continue; }
                    if (sign >= 0 && (new Vector2(c.position.x, c.position.z) - at).sqrMagnitude > 0.64f) continue;
                    n++;
                    found = c.gameObject;
                }
            }
            Walk(s.map, path.Split('/'), 0);
            if (n != 1) { s.Error($"{whole}: found {n} times, expected once"); return null; }
            return found;
        }

        /// <summary>Distance in metres on the ground from a point to the box of a piece (0 inside).</summary>
        private static float Away(BoxCollider box, Vector3 p)
        {
            Vector3 q = box.transform.InverseTransformPoint(p) - box.center, h = box.size * 0.5f;
            Vector3 near = new Vector3(Mathf.Clamp(q.x, -h.x, h.x), Mathf.Clamp(q.y, -h.y, h.y), Mathf.Clamp(q.z, -h.z, h.z));
            Vector3 d = box.transform.TransformVector(q - near);
            return d.magnitude;
        }

        private static void TakenAway(SiteBuild s)
        {
            var gone = new List<BoxCollider>();
            foreach (var path in s.plan.off)
            {
                var g = One(s, path);
                if (g == null) continue;
                bool wall = path.StartsWith("Environment/Structures/Boundary/", StringComparison.Ordinal);
                s.Off(g, wall ? "torn away by the blast" : "stood in the way of an opening, or was hit", wall);
                if (wall && g.TryGetComponent(out BoxCollider b)) gone.Add(b);
            }
            // steel bars stick out of the top of a wall: they go with it
            var boundary = Group(s, "Environment/Structures/Boundary");
            var all = new List<BoxCollider>();
            foreach (Transform c in boundary) if (c.TryGetComponent(out BoxCollider b)) all.Add(b);
            foreach (Transform c in boundary)
            {
                if (c.name != "Rebar") continue;
                BoxCollider best = null;
                float d = 1.2f;
                foreach (var b in all) { float q = Away(b, c.position); if (q < d) { d = q; best = b; } }
                if (best != null && gone.Contains(best)) s.Off(c.gameObject, "steel bar of " + best.name, true);
            }
            // paint and leaks on a wall that is gone would land on the ground behind it
            foreach (var decal in s.map.GetComponentsInChildren<DecalProjector>(false))
            {
                BoxCollider on = null;
                foreach (var b in gone) if (Away(b, decal.transform.position) < 0.45f) { on = b; break; }
                if (on != null) s.Off(decal.gameObject, "decal on " + on.name);
            }
            foreach (var lamp in s.map.GetComponentsInChildren<LR2Lamp>(false))
            {
                BoxCollider on = null;
                foreach (var b in gone) if (b.name.StartsWith("Wall", StringComparison.Ordinal) && Away(b, lamp.transform.position) < 0.6f) { on = b; break; }
                if (on == null) continue;
                // the same lamp can hang where two pieces overlap: it stays if the other piece stays
                bool held = false;
                foreach (var b in all) if (!gone.Contains(b) && b.name.StartsWith("Wall", StringComparison.Ordinal) && Away(b, lamp.transform.position) < 0.25f) held = true;
                if (!held) s.Off(lamp.gameObject, "lamp on " + on.name);
            }
        }

        /// <summary>Points for bots that make no sense any more: cover points whose cover is gone, and points a new piece stands on.</summary>
        private static void LeftOver(SiteBuild s)
        {
            var hidden = new HashSet<Transform>();
            foreach (var g in s.walls) hidden.Add(g.transform);
            foreach (var g in s.things) hidden.Add(g.transform);
            bool Buried(Vector3 p)
            {
                foreach (var c in Physics.OverlapCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 1.4f, 0.25f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) if (c.transform.IsChildOf(s.open)) return true;
                return false;
            }
            foreach (var tp in s.map.GetComponentsInChildren<TacticalPoint>(false)) if (Buried(tp.transform.position)) s.Off(tp.gameObject, "a new piece stands on it");
            foreach (var sp in s.map.GetComponentsInChildren<SpawnPoint>(false)) if (Buried(sp.transform.position)) s.Error("a new piece stands on the spawn at " + sp.transform.position);
            foreach (var cp in s.map.GetComponentsInChildren<CoverPoint>(false))
            {
                var p = cp.transform.position;
                if (Buried(p)) { s.Off(cp.gameObject, "a new piece stands on it"); continue; }
                bool near = false;
                foreach (var g in s.walls) if ((g.transform.position - p).sqrMagnitude < 25f) { near = true; break; }
                foreach (var g in s.things) if (!near && (g.transform.position - p).sqrMagnitude < 6f) near = true;
                if (!near) continue;
                bool was = false, stays = false;
                foreach (var h in Physics.RaycastAll(p + Vector3.up * 0.9f, cp.transform.forward, 1.6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                {
                    bool gone = false;
                    for (var t = h.collider.transform; t != null; t = t.parent) if (hidden.Contains(t)) { gone = true; break; }
                    if (gone) was = true; else stays = true;
                }
                if (was && !stays) s.Off(cp.gameObject, "cover point behind a piece that is gone");
            }
        }

        // ------------------------------------------------------------------------------------------------ walls

        private static void SiteWalls(SiteBuild s)
        {
            var rnd = new System.Random(s.plan.seed);
            float Rn(float a, float b) => (float)(a + rnd.NextDouble() * (b - a));
            Vector3 W(Vector2 p, float y) => new Vector3(p.x, y, p.y);
            Mesh[] rubble = BermMeshes(s);
            int walls = 0, berms = 0;
            foreach (var w in s.plan.walls)
            {
                var pts = Points(w.p);
                for (int i = 0; i + 1 < pts.Length; i++)
                {
                    Vector2 a = pts[i], b = pts[i + 1], dir = (b - a).normalized;
                    float len = (b - a).magnitude;
                    if (w.kind == "berm")
                    {
                        for (float at = 0.4f; at < len + 0.4f; at += Rn(1.5f, 2.1f))
                        {
                            float h = w.h * Rn(0.75f, 1.1f);
                            var size = new Vector3(Rn(2.6f, 3.6f), h, Rn(2.3f, 3.1f));
                            var r = Box($"Berm_Site{berms}", s.boundary, W(a + dir * Mathf.Min(at, len), h * 0.38f), size, _m.concrete, LR2Layers.Default, SurfaceType.Concrete, YawAlong(dir) + Rn(-22f, 22f), bevel: false);
                            ApplyMeshKeepBoxCollider(r, rubble[berms % rubble.Length]);
                            r.transform.localRotation *= Quaternion.Euler(Rn(-6f, 6f), 0f, Rn(-8f, 8f));
                            berms++;
                        }
                        continue;
                    }
                    bool stub = w.kind == "stub";
                    int n = stub ? 1 : Mathf.Max(1, Mathf.CeilToInt(len / 4.6f));
                    for (int k = 0; k < n; k++)
                    {
                        float pl = len / n + (stub ? 0f : 0.6f), h = w.h * (stub ? 1f : Rn(0.82f, 1.06f)), yaw = YawAlong(dir) + (stub ? 0f : Rn(-2f, 2f));
                        Vector2 c = a + dir * (len * (k + 0.5f) / n);
                        var size = new Vector3(pl, h, stub ? 0.42f : 0.55f);
                        var g = Box($"Wall_Site{walls}", s.boundary, W(c, w.y + h * 0.5f - 0.05f), size, _m.wallPlaster, LR2Layers.Default, SurfaceType.Concrete, yaw, bevel: false);
                        ApplyMeshKeepBoxCollider(g, GetWarpedWallMesh(s.plan.seed * 31 + walls, size, true, stub ? 0.16f : Rn(0.2f, 0.34f), 0.05f));
                        AddWarTornWallDetails(s.boundary, W(c, w.y + h * 0.5f), pl, w.y + h - 0.3f, yaw, _m.wallPlaster, s.plan.seed * 17 + walls, true, w.y < 0.5f);
                        walls++;
                    }
                }
            }
            // the torn ends beside each opening: bricks and lumps of the wall that stood there, low enough to step over
            var o = s.plan.open;
            for (int i = 0; i < o.Length; i += 2)
            {
                var p = new Vector2(o[i], o[i + 1]);
                var other = i % 4 == 0 ? new Vector2(o[i + 2], o[i + 3]) : new Vector2(o[i - 2], o[i - 1]);
                Vector2 away = (p - other).normalized;
                for (int k = 0; k < 7; k++)
                {
                    Vector2 q = p + away * Rn(-0.9f, 0.5f) + new Vector2(away.y, -away.x) * Rn(-1.5f, 1.5f);
                    float h = Rn(0.16f, 0.42f);
                    var r = Box("RubbleChunk", s.boundary, W(q, h * 0.35f), new Vector3(Rn(0.35f, 0.9f), h, Rn(0.3f, 0.8f)), _m.wallPlaster, LR2Layers.Debris, SurfaceType.Concrete, Rn(0f, 360f), bevel: false);
                    ApplyMeshKeepBoxCollider(r, rubble[k % rubble.Length]);
                    Object.DestroyImmediate(r.GetComponent<Collider>());
                }
            }
            Debug.Log($"[LR2 Site] {s.plan.map}: {walls} new wall pieces, {berms} heaps");
        }

        private static Mesh[] BermMeshes(SiteBuild s)
        {
            var list = new List<Mesh>();
            foreach (Transform c in Group(s, "Environment/Structures/Boundary"))
                if (c.name.StartsWith("Berm", StringComparison.Ordinal) && c.TryGetComponent(out MeshFilter f) && f.sharedMesh != null && !list.Contains(f.sharedMesh)) list.Add(f.sharedMesh);
            list.Sort((x, y) => string.CompareOrdinal(x.name, y.name));
            if (list.Count == 0) { s.Error("no berm mesh"); list.Add(null); }
            return list.ToArray();
        }

        // ------------------------------------------------------------------------------------------------ floor

        private static void SiteFloor(SiteBuild s)
        {
            int n = 0;
            Material mat = null;
            float top = 0f, thick = 0.5f;
            SurfaceType surface = SurfaceType.Concrete;
            foreach (var path in s.plan.ground)
            {
                var g = One(s, path);
                if (g == null) continue;
                var b = g.GetComponent<BoxCollider>().bounds;
                mat = g.GetComponent<MeshRenderer>().sharedMaterial;
                if (g.TryGetComponent(out SurfaceIdentifier id)) surface = id.surface;
                top = b.max.y; thick = b.size.y;
                FloorWithHole(s, new Rect(b.min.x, b.min.z, b.size.x, b.size.z), top, thick, mat, surface, ref n);
                s.Off(g, "floor: drawn again with a round hole for the crater");
            }
            var e = s.plan.extra;
            if (e != null && e.Length == 4 && mat != null)
                FloorWithHole(s, new Rect(e[0], e[2], e[1] - e[0], e[3] - e[2]), 0f, 0.5f, mat, surface, ref n);
        }

        /// <summary>A rectangle of floor without the disc of the crater: boxes around the square of the disc, and one flat mesh between the
        /// square and the disc. The material is laid on in world space, so no seam shows.</summary>
        private static void FloorWithHole(SiteBuild s, Rect r, float top, float thick, Material mat, SurfaceType surface, ref int n)
        {
            float half = s.shape.Reach + 0.6f;
            Vector2 c = s.plan.Middle;
            var q = Rect.MinMaxRect(Mathf.Max(r.xMin, c.x - half), Mathf.Max(r.yMin, c.y - half), Mathf.Min(r.xMax, c.x + half), Mathf.Min(r.yMax, c.y + half));
            int count = n;
            void Slab(float x0, float x1, float z0, float z1)
            {
                if (x1 - x0 < 0.02f || z1 - z0 < 0.02f) return;
                Box("Floor_Site" + count++, s.floor, new Vector3((x0 + x1) * 0.5f, top - thick * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, thick, z1 - z0), mat, LR2Layers.Default, surface, 0f, bevel: false);
            }
            if (q.width <= 0f || q.height <= 0f) { Slab(r.xMin, r.xMax, r.yMin, r.yMax); n = count; return; }
            Slab(r.xMin, q.xMin, r.yMin, r.yMax);
            Slab(q.xMax, r.xMax, r.yMin, r.yMax);
            Slab(q.xMin, q.xMax, r.yMin, q.yMin);
            Slab(q.xMin, q.xMax, q.yMax, r.yMax);
            var mesh = DiscCut(q, c, s.shape.Reach, top, thick);
            if (mesh != null)
            {
                string key = $"LR2_{s.plan.map}_Floor{count}";
                var saved = SaveMesh(mesh, key);
                var go = new GameObject("Floor_Site" + count++);
                go.transform.SetParent(s.floor, false);
                go.AddComponent<MeshFilter>().sharedMesh = saved;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                go.AddComponent<MeshCollider>().sharedMesh = saved;
                go.AddComponent<SurfaceIdentifier>().surface = surface;
            }
            n = count;
        }

        /// <summary>The rectangle without a disc, as seen from the middle of the disc: along each direction the floor reaches from the disc (or
        /// from where the rectangle begins) to where the rectangle ends. At floor height the inner edge dips a little under the disc of the
        /// crater, so no line shows; a higher slab ends in a straight edge.</summary>
        internal static Mesh DiscCut(Rect q, Vector2 c, float reach, float top, float thick)
        {
            float r = reach - 0.03f;
            var angles = new List<float>();
            for (int i = 0; i < 96; i++) angles.Add(i * Mathf.PI * 2f / 96f);
            void At(float x, float z)
            {
                float a = Mathf.Atan2(z - c.y, x - c.x);
                if (a < 0f) a += Mathf.PI * 2f;
                angles.Add(a - 1e-4f < 0f ? a + 1e-4f : a - 1e-4f);
                angles.Add(a + 1e-4f);
            }
            At(q.xMin, q.yMin); At(q.xMax, q.yMin); At(q.xMin, q.yMax); At(q.xMax, q.yMax);
            foreach (float x in new[] { q.xMin, q.xMax })
            {
                float d = x - c.x, h = r * r - d * d;
                if (h > 0f) foreach (float z in new[] { c.y + Mathf.Sqrt(h), c.y - Mathf.Sqrt(h) }) if (z >= q.yMin && z <= q.yMax) At(x, z);
            }
            foreach (float z in new[] { q.yMin, q.yMax })
            {
                float d = z - c.y, h = r * r - d * d;
                if (h > 0f) foreach (float x in new[] { c.x + Mathf.Sqrt(h), c.x - Mathf.Sqrt(h) }) if (x >= q.xMin && x <= q.xMax) At(x, z);
            }
            angles.Sort();

            bool Ray(float a, out float t0, out float t1)
            {
                float dx = Mathf.Cos(a), dz = Mathf.Sin(a);
                t0 = 0f; t1 = float.MaxValue;
                foreach (var (o, d, lo, hi) in new[] { (c.x, dx, q.xMin, q.xMax), (c.y, dz, q.yMin, q.yMax) })
                {
                    if (Mathf.Abs(d) < 1e-7f) { if (o < lo || o > hi) return false; continue; }
                    float a0 = (lo - o) / d, a1 = (hi - o) / d;
                    if (a0 > a1) (a0, a1) = (a1, a0);
                    t0 = Mathf.Max(t0, a0); t1 = Mathf.Min(t1, a1);
                }
                t0 = Mathf.Max(t0, r);
                return t1 - t0 > 1e-3f;
            }

            var v = new List<Vector3>();
            var tri = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d)      // seen from the side it faces: a, b, cc, d clockwise
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(cc); v.Add(d);
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            Vector3 P(float a, float t, float y) => new Vector3(c.x + Mathf.Cos(a) * t, y, c.y + Mathf.Sin(a) * t);
            bool raised = top > 0.02f;
            for (int i = 0; i < angles.Count; i++)
            {
                float a = angles[i], b = i + 1 < angles.Count ? angles[i + 1] : angles[0] + Mathf.PI * 2f;
                if (b - a < 1e-6f || !Ray(a, out float a0, out float a1) || !Ray(b, out float b0, out float b1)) continue;
                // angle grows from x to z, which is anticlockwise seen from above (x right, z up)
                Quad(P(a, a0, top), P(b, b0, top), P(b, b1, top), P(a, a1, top));
                bool cut = a0 <= r + 1e-3f && b0 <= r + 1e-3f;
                float low = raised ? top - thick - 0.02f : top - 0.06f;
                if (raised) { Quad(P(b, b0, top), P(a, a0, top), P(a, a0, low), P(b, b0, low)); Quad(P(a, a1, top), P(b, b1, top), P(b, b1, low), P(a, a1, low)); }
                else if (cut) Quad(P(a, r - 0.32f, low), P(b, r - 0.32f, low), P(b, r, top), P(a, r, top));
            }
            if (tri.Count == 0) return null;
            var m = new Mesh();
            m.SetVertices(v);
            var uv = new List<Vector2>(v.Count);
            foreach (var p in v) uv.Add(new Vector2(p.x, p.z));
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Writes a mesh into its asset; an asset that is there keeps its guid.</summary>
        private static Mesh SaveMesh(Mesh m, string key)
        {
            m.name = key;
            string path = SiteMeshDir + "/" + key + ".asset";
            LR2ScopeBuilder.SaveOrReplaceMeshAsset(m, path);       // not CopySerialized: it leaves the vertices as they were
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        // ------------------------------------------------------------------------------------------------ crater and rubble

        private static void Crater(SiteBuild s)
        {
            var at = new Vector3(s.plan.cx, 0f, s.plan.cz);
            s.rubble.position = at;
            s.shape.Ground(24, 48, out var corners, out var triangles);
            var m = new Mesh();
            m.vertices = corners;
            m.triangles = triangles;
            m.RecalculateNormals();
            m.RecalculateBounds();
            var mesh = SaveMesh(m, $"LR2_{s.plan.map}_Crater");
            var disc = Child(s.rubble, "Crater");
            disc.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
            disc.gameObject.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Dirt;

            int k = 0;
            foreach (var p in s.shape.Pieces)
            {
                if (!p.solid) continue;
                var go = Child(s.rubble, $"Rubble{k++}_{p.kind}").gameObject;
                go.transform.localPosition = p.position;
                go.transform.localRotation = p.rotation;
                go.AddComponent<BoxCollider>().size = p.size;
                go.AddComponent<SurfaceIdentifier>().surface =
                    p.kind == LR2BlastKind.MissileBody || p.kind == LR2BlastKind.MissileTail || p.kind == LR2BlastKind.MissileMotor || p.kind == LR2BlastKind.BurntFrame || p.kind == LR2BlastKind.Beam || p.kind == LR2BlastKind.Sheet
                        ? SurfaceType.Metal : SurfaceType.Concrete;
                var mod = go.AddComponent<NavMeshModifier>();
                mod.overrideArea = true;
                mod.area = 1;       // Not Walkable: a way round a heap, never over its top
            }

            // the looks, the fire and its small heat: written by the fire agent; found by name so that this step says clearly what is missing
            var type = typeof(LR2SiteGate).Assembly.GetType("LR2.World.LR2BlastSite");
            if (type == null || !typeof(MonoBehaviour).IsAssignableFrom(type)) { s.Error("LR2.World.LR2BlastSite is not in this build: the rubble would be solid but not drawn"); return; }
            var site = s.rubble.gameObject.AddComponent(type);
            var so = new SerializedObject(site);
            void F(string name, Action<SerializedProperty> set)
            {
                var p = so.FindProperty(name);
                if (p == null) s.Error("LR2BlastSite has no field " + name); else set(p);
            }
            F("seed", p => p.intValue = s.plan.seed);
            F("craterRadius", p => p.floatValue = s.plan.radius);
            F("yaw", p => p.floatValue = s.plan.yaw);
            F("floorDrop", p => p.floatValue = FloorDrop);
            var floor = s.floor.GetComponentInChildren<MeshRenderer>();
            var material = so.FindProperty("ground");
            if (material != null) material.objectReferenceValue = floor != null ? floor.sharedMaterial : AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/M_LR2_Gravel.mat");   // Saltworks: mud, as in the terrain
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------------------------------------ cover, lamp

        /// <summary>A piece of the map set up once more: already dressed, breakable and with its obstacle for bots, like its model.</summary>
        private static GameObject Again(SiteBuild s, string path, string name)
        {
            Transform best = null;
            string whole = s.map.name + "/" + path;
            foreach (var t in s.map.GetComponentsInChildren<Transform>(false))
                if (t.name == whole.Substring(whole.LastIndexOf('/') + 1) && FullPath(t) == whole && Vector3.Angle(t.up, Vector3.up) < 1f | path.Contains("Container")) { best = t; break; }
            if (best == null) { s.Error("no " + path + " to set up again"); return null; }
            var go = Object.Instantiate(best.gameObject, s.props);
            go.name = name;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            go.transform.SetPositionAndRotation(best.position, best.rotation);
            return go;
        }

        private static void SiteProps(SiteBuild s)
        {
            int k = 0;
            foreach (var c in s.plan.cover ?? Array.Empty<SiteItem>())
            {
                var go = Again(s, c.from, c.from.Substring(c.from.LastIndexOf('/') + 1) + "_Site" + k++);
                if (go == null) continue;
                // pack props have their foot at the origin, blocks made of a box their middle
                float y = go.name.StartsWith("SM_", StringComparison.Ordinal) ? 0f : go.transform.position.y;
                go.transform.SetPositionAndRotation(new Vector3(c.x, y, c.z), Quaternion.Euler(0f, c.yaw - go.transform.eulerAngles.y, 0f) * go.transform.rotation);
            }
            foreach (var c in s.plan.clone ?? Array.Empty<SiteItem>())
            {
                var go = Again(s, c.from, c.from.Substring(c.from.LastIndexOf('/') + 1) + "_Site" + k++);
                if (go == null) continue;
                go.transform.SetParent(s.boundary, true);
                Vector3 size = go.GetComponent<BoxCollider>().size, scale = go.transform.lossyScale;
                size = Vector3.Scale(size, scale);
                Vector3 along = size.x >= size.y && size.x >= size.z ? go.transform.right : size.y >= size.z ? go.transform.up : go.transform.forward;
                along.y = 0f;
                var turn = Quaternion.FromToRotation(along.normalized, Quaternion.Euler(0f, c.yaw, 0f) * Vector3.forward);
                turn = Quaternion.Euler(0f, turn.eulerAngles.y, 0f);
                go.transform.SetPositionAndRotation(new Vector3(c.x, c.y > 0f ? c.y : go.transform.position.y, c.z), turn * go.transform.rotation);
            }
        }

        private static void SiteLamp(SiteBuild s)
        {
            var l = s.plan.lamp;
            if (l == null || l.Length != 4 || string.IsNullOrEmpty(s.plan.lampFrom)) return;
            var from = One(s, s.plan.lampFrom);
            if (from == null) return;
            var go = Object.Instantiate(from, s.props);
            go.name = "Lamp_Wall_Site";
            var light = go.GetComponentInChildren<Light>(true);
            var t = go.transform;
            t.SetPositionAndRotation(from.transform.position, from.transform.rotation);
            Vector3 face = light != null ? light.transform.position - t.position : t.forward;
            face.y = 0f;
            if (face.sqrMagnitude < 1e-4f) face = t.forward;
            Vector3 want = Quaternion.Euler(0f, l[3], 0f) * Vector3.forward;
            t.rotation = Quaternion.Euler(0f, Vector3.SignedAngle(face, want, Vector3.up), 0f) * t.rotation;
            // onto the face of the new wall behind it
            Physics.SyncTransforms();
            var p = new Vector3(l[0], l[1], l[2]);
            bool found = false;
            RaycastHit hit = default;
            foreach (var h in Physics.RaycastAll(p + want * 2.5f, -want, 5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                if (h.collider.transform.parent == s.boundary && h.collider.name.StartsWith("Wall_Site", StringComparison.Ordinal) && (!found || h.distance < hit.distance)) { found = true; hit = h; }
            if (!found) { s.Error("no new wall behind the lamp at " + p); return; }
            t.position = hit.point + want * 0.01f;
            var lamp = go.GetComponent<LR2Lamp>();
            var so = new SerializedObject(lamp);
            so.FindProperty("fault").intValue = (int)LampFault.Dying;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------------------------------------ clip, spawn, patrol

        private static void SiteClip(SiteBuild s)
        {
            var old = Group(s, "Environment/Structures/PlayerClip");
            BoxCollider roof = null;
            var strips = new List<BoxCollider>();
            foreach (Transform c in old)
            {
                var b = c.GetComponent<BoxCollider>();
                if (b == null) continue;
                if (b.size.y < 1f && b.size.x > 20f && b.size.z > 20f) roof = b; else strips.Add(b);
            }
            if (roof == null || strips.Count != s.outline.Length) { s.Error($"player clip: {strips.Count} strips for {s.outline.Length} segments"); return; }
            float height = strips[0].size.y, area = SignedArea(s.union);
            int made = 0;
            void Strip(Vector2 a, Vector2 b, float sign, float more)
            {
                if ((b - a).magnitude < 0.3f) return;
                Vector2 n = OutwardNormal(a, b, sign), mid = (a + b) * 0.5f + n * 0.35f;
                var go = new GameObject("Clip");
                go.transform.SetParent(s.clip, false);
                go.transform.localPosition = new Vector3(mid.x, height * 0.5f, mid.y);
                go.transform.localRotation = Quaternion.Euler(0f, YawAlong(b - a), 0f);
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = new Vector3((b - a).magnitude + more, height, 0.4f);
                go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
                made++;
            }
            // the strips across the openings: gone, and set up again on both sides of the hole
            float oldArea = SignedArea(s.outline);
            foreach (int i in s.plan.segments)
            {
                Vector2 a = s.outline[i], b = s.outline[(i + 1) % s.outline.Length], d = (b - a).normalized;
                float len = (b - a).magnitude;
                var strip = strips.Find(c => { var m = (a + b) * 0.5f + OutwardNormal(a, b, oldArea) * 0.35f; return Mathf.Abs(c.transform.position.x - m.x) < 0.05f && Mathf.Abs(c.transform.position.z - m.y) < 0.05f; });
                if (strip == null) { s.Error("no clip strip for segment " + i); continue; }
                s.Off(strip.gameObject, "invisible edge across an opening");
                float lo = float.MaxValue, hi = float.MinValue;
                var o = s.plan.open;
                for (int k = 0; k < o.Length; k += 4)
                {
                    Vector2 p = new Vector2(o[k], o[k + 1]), q = new Vector2(o[k + 2], o[k + 3]);
                    if (DistanceToOutline(new[] { a, b }, (p + q) * 0.5f) > 1.6f) continue;
                    float u = Vector2.Dot(p - a, d), v = Vector2.Dot(q - a, d);
                    lo = Mathf.Min(lo, Mathf.Min(u, v)); hi = Mathf.Max(hi, Mathf.Max(u, v));
                }
                if (lo > hi) { s.Error("no opening in segment " + i); continue; }
                if (lo > 0.3f) Strip(a - d * 0.35f, a + d * lo, oldArea, 0f);
                if (hi < len - 0.3f) Strip(a + d * hi, b + d * 0.35f, oldArea, 0f);
            }
            var u2 = s.union;
            for (int i = 0; i < u2.Length; i++)
            {
                Vector2 a = u2[i], b = u2[(i + 1) % u2.Length];
                if (Array.IndexOf(s.edge, a) >= 0 && Array.IndexOf(s.edge, b) >= 0) Strip(a, b, area, 0.7f);
            }
            Vector2 min = s.edge[0], max = s.edge[0];
            foreach (var p in s.edge) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            var top = new GameObject("Clip");
            top.transform.SetParent(s.clip, false);
            top.transform.localPosition = new Vector3((min.x + max.x) * 0.5f, roof.transform.position.y, (min.y + max.y) * 0.5f);
            top.layer = LR2Layers.PlayerClip;
            top.AddComponent<BoxCollider>().size = new Vector3(max.x - min.x + 4f, 0.4f, max.y - min.y + 4f);
            top.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            Debug.Log($"[LR2 Site] {s.plan.map}: player clip {made} strips and a roof at {roof.transform.position.y:F1} m");
        }

        private static void SitePoints(SiteBuild s)
        {
            var sp = Child(s.spawns, "Spawn_None");
            sp.SetPositionAndRotation(new Vector3(s.plan.spawn[0], 0.05f, s.plan.spawn[1]), Quaternion.Euler(0f, s.plan.spawn[2], 0f));
            sp.gameObject.AddComponent<SpawnPoint>().team = TeamId.None;
            foreach (var p in Points(s.plan.patrol))
            {
                var t = Child(s.tactical, "Tactical_Patrol");
                t.position = new Vector3(p.x, 0.05f, p.y);
                var tp = t.gameObject.AddComponent<TacticalPoint>();
                tp.type = TacticalPointType.Patrol;
                tp.weight = 0.5f;
            }
        }

        /// <summary>Cover points in the new part, with the rules of <see cref="GenerateCoverPoints"/>. Needs the new nav mesh. Not in or beside a
        /// fire that hurts.</summary>
        internal static List<(Vector3 at, Quaternion turn, bool crouch)> SiteCover(SiteBuild s)
        {
            var made = new List<(Vector3, Quaternion, bool)>();
            var there = new List<Vector3>();
            foreach (var c in s.map.GetComponentsInChildren<CoverPoint>(false)) if (!s.things.Contains(c.gameObject)) there.Add(c.transform.position);
            Vector2 min = s.edge[0], max = s.edge[0];
            foreach (var p in s.edge) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right, new Vector3(1, 0, 1).normalized, new Vector3(-1, 0, 1).normalized, new Vector3(1, 0, -1).normalized, new Vector3(-1, 0, -1).normalized };
            // half the step of the old points: the part is small and its rubble stands close
            for (float x = min.x + 0.5f; x < max.x; x += 1.1f)
                for (float z = min.y + 0.5f; z < max.y; z += 1.1f)
                {
                    if (!InSite(s, new Vector2(x, z)) || !NavMesh.SamplePosition(new Vector3(x, 0.1f, z), out var hit, 0.8f, NavMesh.AllAreas)) continue;
                    Vector3 p = hit.position;
                    if (!InSite(s, new Vector2(p.x, p.z)) || Mathf.Abs(p.y) > 0.9f || there.Exists(q => (q - p).sqrMagnitude < 6f)) continue;
                    bool hot = false;
                    foreach (var f in s.shape.Fires) if (f.hurts > 0f && new Vector2(f.position.x + s.plan.cx - p.x, f.position.z + s.plan.cz - p.z).magnitude < f.hurts + 0.6f) hot = true;
                    if (hot) continue;
                    foreach (var d in dirs)
                    {
                        if (!Physics.Raycast(p + Vector3.up * 0.9f, d, out var wall, 1.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        Vector3 n = wall.normal;
                        n.y = 0f;
                        if (n.sqrMagnitude < 0.1f) continue;
                        bool high = Physics.Raycast(p + Vector3.up * 1.6f, d, 1.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                        // a place at the outer wall that looks outwards is no cover from anybody
                        Vector3 behind = p - n.normalized * 2.2f;
                        if (!PointInPolygon(s.union, new Vector2(behind.x, behind.z))) continue;
                        made.Add((p, Quaternion.LookRotation(-n), !high));
                        there.Add(p);
                        break;
                    }
                }
            return made;
        }

        internal static void AddSiteCover(SiteBuild s, List<(Vector3 at, Quaternion turn, bool crouch)> points)
        {
            foreach (var (at, turn, crouch) in points)
            {
                var t = Child(s.cover, "Cover");
                t.SetPositionAndRotation(at, turn);
                t.gameObject.AddComponent<CoverPoint>().crouchCover = crouch;
            }
        }

        // ------------------------------------------------------------------------------------------------ Saltworks: the hill

        /// <summary>The hill behind Saltworks starts at the old edge. The blast cut a flat place into it: level inside the new edge, a bowl under
        /// the disc of the crater, and behind the new walls a steep cut that meets the old slope a few metres on. Stored as two small pictures;
        /// the terrain asset is not written.</summary>
        private static void CutHill(SiteBuild s)
        {
            s.terrain = s.map.GetComponentInChildren<Terrain>();
            if (s.terrain == null) { s.Error("no terrain"); return; }
            var data = s.terrain.terrainData;
            Vector3 origin = s.terrain.transform.position, size = data.size;
            const float around = 9f;
            Vector2 min = s.edge[0], max = s.edge[0];
            foreach (var p in s.edge) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            min -= Vector2.one * around; max += Vector2.one * around;

            RectInt Window(int res)
            {
                int x0 = Mathf.Clamp(Mathf.FloorToInt((min.x - origin.x) / size.x * (res - 1)), 0, res - 1), x1 = Mathf.Clamp(Mathf.CeilToInt((max.x - origin.x) / size.x * (res - 1)), 0, res - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt((min.y - origin.z) / size.z * (res - 1)), 0, res - 1), z1 = Mathf.Clamp(Mathf.CeilToInt((max.y - origin.z) / size.z * (res - 1)), 0, res - 1);
                return new RectInt(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
            }

            float NewHeight(Vector2 p, float old)
            {
                if (PointInPolygon(s.outline, p)) return old;
                if (PointInPolygon(s.edge, p))
                {
                    float r = (p - s.plan.Middle).magnitude, reach = s.shape.Reach;
                    if (r >= reach) return 0f;
                    // under the disc of the crater everywhere, also between two samples
                    float low = 0f;
                    for (int i = 0; i < 9; i++) low = Mathf.Min(low, s.shape.Height(p.x - s.plan.cx + (i % 3 - 1) * 0.6f, p.y - s.plan.cz + (i / 3 - 1) * 0.4f));
                    return low - 0.2f * Mathf.SmoothStep(0f, 1f, (reach - r) / 0.7f);
                }
                float d = DistanceToOpenLine(s.edge, p);
                return d < 0.9f ? Mathf.Min(old, 0f) : Mathf.Min(old, s.plan.hill - 0.6f + (d - 0.9f) * 2.2f);
            }

            s.heightsAt = Window(data.heightmapResolution);
            var was = data.GetHeights(s.heightsAt.x, s.heightsAt.y, s.heightsAt.width, s.heightsAt.height);
            s.heights = new byte[s.heightsAt.width * s.heightsAt.height * 2];
            float deepest = 0f;
            int changed = 0, atRim = 0;
            for (int z = 0, i = 0; z < s.heightsAt.height; z++)
                for (int x = 0; x < s.heightsAt.width; x++, i += 2)
                {
                    var p = new Vector2(origin.x + size.x * (s.heightsAt.x + x) / (data.heightmapResolution - 1), origin.z + size.z * (s.heightsAt.y + z) / (data.heightmapResolution - 1));
                    float old = was[z, x] * size.y + origin.y, now = NewHeight(p, old);
                    if (Mathf.Abs(now - old) > 0.02f)
                    {
                        changed++;
                        if (x == 0 || z == 0 || x == s.heightsAt.width - 1 || z == s.heightsAt.height - 1) atRim++;
                    }
                    deepest = Mathf.Max(deepest, old - now);
                    int v = Mathf.Clamp(Mathf.RoundToInt((now == old ? was[z, x] : (now - origin.y) / size.y) * 65535f), 0, 65535);
                    s.heights[i] = (byte)v;
                    s.heights[i + 1] = (byte)(v >> 8);
                }
            if (atRim > 0) Debug.LogWarning($"[LR2 Site] {s.plan.map}: the cut in the hill reaches the edge of its patch at {atRim} samples (a step would show)");

            // forest floor, mud, old concrete (BuildTerrain): broken concrete and mud in the part, bare earth in the cut
            int n = data.alphamapLayers;
            s.layersAt = Window(data.alphamapResolution);
            var a = data.GetAlphamaps(s.layersAt.x, s.layersAt.y, s.layersAt.width, s.layersAt.height);
            s.layers = new byte[s.layersAt.width * s.layersAt.height * n];
            for (int z = 0, i = 0; z < s.layersAt.height; z++)
                for (int x = 0; x < s.layersAt.width; x++, i += n)
                {
                    var p = new Vector2(origin.x + size.x * (s.layersAt.x + x) / (data.alphamapResolution - 1), origin.z + size.z * (s.layersAt.y + z) / (data.alphamapResolution - 1));
                    var w = new float[n];
                    for (int k = 0; k < n; k++) w[k] = a[z, x, k];
                    if (n >= 3 && !PointInPolygon(s.outline, p))
                    {
                        bool inside = PointInPolygon(s.edge, p);
                        float d = inside ? 0f : DistanceToOpenLine(s.edge, p), r = (p - s.plan.Middle).magnitude;
                        float mud = inside ? Mathf.Lerp(0.85f, 0.35f + 0.4f * Mathf.PerlinNoise(p.x * 0.35f + 7f, p.y * 0.35f + 3f), Mathf.InverseLerp(s.shape.Reach - 1f, s.shape.Reach + 1.5f, r)) : 1f;
                        float k = inside ? Mathf.Clamp01(DistanceToOutline(s.outline, p) / 1.2f) : Mathf.Clamp01((6f - d) / 2f);
                        w[0] = Mathf.Lerp(w[0], 0f, k); w[1] = Mathf.Lerp(w[1], mud, k); w[2] = Mathf.Lerp(w[2], 1f - mud, k);
                    }
                    for (int k = 0; k < n; k++) s.layers[i + k] = (byte)Mathf.Clamp(Mathf.RoundToInt(w[k] * 255f), 0, 255);
                }

            // plants and trees that stood on the earth that is gone
            var nature = Group(s, "Environment/Nature");
            int plants = 0;
            if (nature != null)
                foreach (Transform group in nature)
                    foreach (Transform plant in group)
                    {
                        if (!plant.gameObject.activeSelf) continue;
                        var p = new Vector2(plant.position.x, plant.position.z);
                        float old = s.terrain.SampleHeight(plant.position) + origin.y;
                        if (!InSite(s, p) && old - NewHeight(p, old) < 0.12f) continue;
                        s.Off(plant.gameObject, "stood on the earth that is gone");
                        plants++;
                    }
            Debug.Log($"[LR2 Site] {s.plan.map}: hill cut by up to {deepest:F1} m, {changed} of {s.heightsAt.width * s.heightsAt.height} samples, {plants} plants gone");
        }

        /// <summary>Distance to the line of the new edge, without the side that is open to the map.</summary>
        private static float DistanceToOpenLine(Vector2[] line, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                Vector2 a = line[i], ab = line[i + 1] - a;
                best = Mathf.Min(best, (a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)) - p).magnitude);
            }
            return best;
        }

        // ------------------------------------------------------------------------------------------------ minimap

        /// <summary>The minimap with the part open; the scene must be in the open state. Returns the picture's bounds.</summary>
        internal static Texture2D SiteMinimap(SiteBuild s, out Vector2 min, out Vector2 max)
        {
            var saved = _outline;
            _outline = s.union;
            try
            {
                OutlineBounds(out min, out max);
                min -= new Vector2(3f, 3f);
                max += new Vector2(3f, 3f);
                return SaveMinimapTexture(BakeMinimapTexture(min, max), $"Assets/LR2/UI/Minimap/{s.plan.map}_Minimap_BlastSite.png");
            }
            finally { _outline = saved; }
        }
    }
}

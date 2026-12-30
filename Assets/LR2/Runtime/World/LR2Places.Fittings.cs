using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>The mesh with its round parts shaded round: faces that meet at a small angle share their normals, so a
        /// sack or a pipe does not read as cut from flat facets; sharp edges stay sharp.</summary>
        private static Mesh Rounded(Builder b, string name)
        {
            var mesh = b.Make(name, true);
            var at = mesh.vertices;
            var flat = mesh.normals;
            var near = new Dictionary<Vector3Int, List<int>>();
            Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 2000f);
            for (int i = 0; i < at.Length; i++)
            {
                if (!near.TryGetValue(Key(at[i]), out var l)) near[Key(at[i])] = l = new List<int>(6);
                l.Add(i);
            }
            var round = new Vector3[at.Length];
            for (int i = 0; i < at.Length; i++)
            {
                Vector3 sum = Vector3.zero;
                foreach (int k in near[Key(at[i])]) if (Vector3.Dot(flat[k], flat[i]) > 0.6f) sum += flat[k];
                round[i] = sum.normalized;
            }
            mesh.normals = round;
            mesh.RecalculateTangents();
            if (!s_keepReadable && !RayTesting) mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>A round pipe through the points, mitred at the bends.</summary>
        private static void Tube(Builder b, int sub, float radius, params Vector3[] pts)
        {
            const int Sides = 10;
            var prev = new Vector3[Sides];
            var next = new Vector3[Sides];
            Vector3 side = Vector3.zero;
            for (int s = 0; s < pts.Length; s++)
            {
                Vector3 dir = s == 0 ? pts[1] - pts[0] : s == pts.Length - 1 ? pts[s] - pts[s - 1] : (pts[s + 1] - pts[s]).normalized + (pts[s] - pts[s - 1]).normalized;
                dir.Normalize();
                // the ring is carried on from the one before, so it does not twist
                side = s == 0 ? Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up) : side - dir * Vector3.Dot(side, dir);
                side.Normalize();
                Vector3 up = Vector3.Cross(dir, side);
                for (int i = 0; i < Sides; i++)
                {
                    float a = i * 6.2832f / Sides;
                    next[i] = pts[s] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius;
                }
                if (s > 0)
                    for (int i = 0; i < Sides; i++)
                    {
                        int j = (i + 1) % Sides;
                        Vector3 mid = (prev[i] + next[j]) * 0.5f, axis = (pts[s] + pts[s - 1]) * 0.5f;
                        b.Out(sub, prev[i], prev[j], next[j], mid - axis);
                        b.Out(sub, prev[i], next[j], next[i], mid - axis);
                    }
                System.Array.Copy(next, prev, Sides);
            }
        }

        /// <summary>
        /// The racking was flat slabs: a yellow board at each end and grey boards between. The ends become framed sheet (two
        /// posts, braces, foot plates), the shelves get beams along both edges and boards on top (-lr2NoRacking). Colliders stay.
        /// </summary>
        private static void BuildRacking(Scene_ map)
        {
            var ends = new List<MeshRenderer>();
            var shelves = new List<MeshRenderer>();
            foreach (var r in map.renderers)
            {
                if (r == null || r.transform.parent == null || r.transform.parent.name != "Rack") continue;
                if (r.name == "Upright") ends.Add(r);
                else if (r.name == "Shelf") shelves.Add(r);
            }
            if (ends.Count == 0 || map.Steel == null) return;
            var paint = ends[0].sharedMaterial;
            var mats = new[]
            {
                map.Tinted(paint, new Color(0.7f, 0.62f, 0.5f), 0.3f),         // old yellow paint
                map.Tinted(paint, new Color(0.72f, 0.3f, 0.3f), 0.3f),         // beams: orange
                map.Tinted(map.Steel, new Color(0.55f, 0.55f, 0.55f), 0.3f),   // rusted steel
                map.Wood != null ? map.Wood : map.Steel,
            };
            var sheet = mats[2];
            var b = new Builder(4, 7400);
            foreach (var r in ends)
            {
                Bounds at = r.bounds;
                r.sharedMaterial = sheet;
                float x = at.center.x, foot = at.min.y, top = at.max.y, z0 = at.min.z, z1 = at.max.z;
                foreach (float z in new[] { z0 + 0.02f, z1 - 0.02f })
                {
                    b.Box(0, new Vector3(x, (foot + top) * 0.5f + 0.04f, z), new Vector3(0.17f, top - foot + 0.08f, 0.09f), Quaternion.identity);
                    b.Box(2, new Vector3(x, foot + 0.015f, z), new Vector3(0.28f, 0.03f, 0.18f), Quaternion.identity);
                    // the slots the beams hook into
                    for (float y = foot + 0.2f; y < top - 0.05f; y += 0.16f)
                        foreach (float side in new[] { -1f, 1f }) b.Box(2, new Vector3(x + side * 0.087f, y, z), new Vector3(0.008f, 0.05f, 0.022f), Quaternion.identity);
                }
                foreach (float side in new[] { -1f, 1f })
                {
                    float out_ = x + side * (at.extents.x + 0.022f);
                    int k = 0;
                    for (float y = foot + 0.12f; y < top - 0.25f; y += 0.62f, k++)
                    {
                        float high = Mathf.Min(y + 0.62f, top - 0.08f);
                        Tube(b, 0, 0.022f, new Vector3(out_, y, z0 + 0.05f), new Vector3(out_, y, z1 - 0.05f));
                        Tube(b, 0, 0.018f, new Vector3(out_, k % 2 == 0 ? y : high, z0 + 0.05f), new Vector3(out_, k % 2 == 0 ? high : y, z1 - 0.05f));
                    }
                    Tube(b, 0, 0.022f, new Vector3(out_, top - 0.06f, z0 + 0.05f), new Vector3(out_, top - 0.06f, z1 - 0.05f));
                }
            }
            foreach (var r in shelves)
            {
                Bounds at = r.bounds;
                r.sharedMaterial = sheet;
                float x0 = at.min.x, x1 = at.max.x, y = at.center.y;
                foreach (float z in new[] { at.min.z - 0.012f, at.max.z + 0.012f })
                {
                    b.Box(1, new Vector3((x0 + x1) * 0.5f, y - 0.02f, z), new Vector3(x1 - x0 - 0.1f, 0.13f, 0.035f), Quaternion.identity);
                    b.Box(2, new Vector3((x0 + x1) * 0.5f, y - 0.092f, z), new Vector3(x1 - x0 - 0.1f, 0.016f, 0.05f), Quaternion.identity);
                    foreach (float end in new[] { x0 + 0.13f, x1 - 0.13f })
                    {
                        b.Box(2, new Vector3(end, y - 0.02f, z), new Vector3(0.09f, 0.17f, 0.048f), Quaternion.identity);
                        foreach (float dy in new[] { -0.045f, 0.045f })
                            b.Box(0, new Vector3(end, y - 0.02f + dy, z), new Vector3(0.025f, 0.025f, 0.062f), Quaternion.identity);
                    }
                }
                // loose boards, not one even slab: a gap between each, one now and then slid or split short
                for (float z = at.min.z + 0.1f; z < at.max.z - 0.05f; z += 0.19f)
                    for (float x = x0 + 0.1f; x < x1 - 0.4f;)
                    {
                        float length = Mathf.Min(b.R(1.1f, 2.4f), x1 - 0.1f - x);
                        b.Box(3, new Vector3(x + length * 0.5f, at.max.y + 0.006f, z + b.R(-0.012f, 0.012f)), new Vector3(length - 0.03f, 0.016f, 0.165f),
                            Quaternion.Euler(0f, b.R(-0.6f, 0.6f), 0f), 0.02f);
                        x += length;
                    }
            }
            Draw(map.home, "racking", b.Make("LR2 places racking"), mats, true);
            map.log.Append($" racking framed ({ends.Count} ends, {shelves.Count} shelves);");
        }

        /// <summary>
        /// The control house's three pipes ran out through the parapet and stopped in the open air. They stay (with their collider)
        /// and now run on from their ends: a loop back to the wall on a bracket over head height, along it and down to the ground,
        /// clamped, flanged and rusty (-lr2NoPipeRuns). Only looks.
        /// </summary>
        private static void BuildPipeRuns(Scene_ map)
        {
            if (map.name != "LR2_Saltworks" || map.Steel == null) return;
            MeshRenderer pipes = null;
            foreach (var r in map.renderers)
                if (r != null && r.name.StartsWith("SM_Smallpipe2", System.StringComparison.Ordinal) && !r.isPartOfStaticBatch && r.transform.parent != null
                    && r.transform.parent.parent != null && r.transform.parent.parent.name == "ControlHouse") { pipes = r; break; }
            if (pipes == null) return;
            Bounds was = pipes.bounds;
            var body = pipes.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            if (body == null || !body.isReadable) return;
            // the pack's pipes stay as they are, colliders and all: these run on from their open ends. Where each one ends:
            var ends = new List<(Vector3 sum, int n, Bounds box)>();
            var place = pipes.transform.localToWorldMatrix;
            foreach (var one in body.vertices)
            {
                Vector3 p = place.MultiplyPoint3x4(one);
                if (p.z < was.max.z - 0.03f) continue;
                int k = 0;
                while (k < ends.Count && new Vector2(p.x - ends[k].box.center.x, p.y - ends[k].box.center.y).magnitude > 0.13f) k++;
                if (k == ends.Count) ends.Add((p, 1, new Bounds(p, Vector3.zero)));
                else { var e = ends[k]; e.box.Encapsulate(p); ends[k] = (e.sum + p, e.n + 1, e.box); }
            }
            ends.RemoveAll(e => e.n < 4);
            if (ends.Count == 0 || ends.Count > 6) { map.log.Append($" the control house pipes end in {ends.Count} pieces, left as they are;"); return; }
            // the outermost comes back lowest, so that no two cross
            ends.Sort((c, d) => c.box.center.y.CompareTo(d.box.center.y));
            var mats = new[] { map.Tinted(map.Steel, new Color(0.85f, 0.72f, 0.6f), 0.35f), map.Tinted(map.Steel, new Color(0.45f, 0.45f, 0.45f), 0.3f) };
            var b = new Builder(2, 7500);
            const float Face = 5.61f;      // the north wall's outer face
            const float Ground = 0.05f;
            float low = 1e9f, high = -1e9f;
            foreach (var e in ends) { low = Mathf.Min(low, e.box.center.y); high = Mathf.Max(high, e.box.center.y); }
            for (int i = 0; i < ends.Count; i++)
            {
                Vector3 c = ends[i].box.center;
                float r = Mathf.Clamp(Mathf.Max(ends[i].box.extents.x, ends[i].box.extents.y), 0.04f, 0.09f);
                // a loop, as steam lines have to take up the heat: out, down and back to the wall, then along it and down to the ground
                float out_ = was.max.z + 0.1f + i * 0.2f, back = low - 0.42f - i * 0.2f, z = Face + 0.11f, down = -3.98f - i * 0.2f, along = back - 0.35f - i * 0.02f;
                Tube(b, 0, r * 0.97f,
                    new Vector3(c.x, c.y, was.max.z - 0.05f), new Vector3(c.x, c.y, out_ - 0.08f), new Vector3(c.x, c.y - 0.08f, out_),
                    new Vector3(c.x, back + 0.08f, out_), new Vector3(c.x, back, out_ - 0.08f),
                    new Vector3(c.x, back, z + 0.08f), new Vector3(c.x, back - 0.08f, z),
                    new Vector3(c.x, along + 0.09f, z), new Vector3(c.x - 0.09f, along, z),
                    new Vector3(down + 0.09f, along, z), new Vector3(down, along - 0.09f, z), new Vector3(down, Ground, z));
                float f = r + 0.024f;
                Tube(b, 1, f, new Vector3(c.x, c.y, was.max.z - 0.03f), new Vector3(c.x, c.y, was.max.z + 0.03f));
                Tube(b, 1, f, new Vector3(c.x, back, out_ - 0.22f), new Vector3(c.x, back, out_ - 0.17f));
                Tube(b, 1, f, new Vector3(c.x, back, z + 0.2f), new Vector3(c.x, back, z + 0.15f));
                foreach (float y in new[] { along - 0.5f, 0.5f }) Tube(b, 1, f, new Vector3(down, y + 0.025f, z), new Vector3(down, y - 0.025f, z));
            }
            // a bracket of angle iron carries the loop: an arm under the pipes, a strut back to the wall
            float under = low - 0.42f - (ends.Count - 1) * 0.2f - 0.12f, mid = was.center.x;
            foreach (float x in new[] { mid - 0.34f, mid + 0.34f })
            {
                b.Box(1, new Vector3(x, under, Face + 0.95f), new Vector3(0.05f, 0.05f, 1.9f), Quaternion.identity);
                b.Bar(1, 0.025f, new Vector3(x, under - 0.02f, Face + 1.7f), new Vector3(x, under - 0.95f, Face));
            }
            b.Box(1, new Vector3(mid, under, Face + 1.72f), new Vector3(0.74f, 0.05f, 0.05f), Quaternion.identity);
            // clamps that hold them to the wall on the way down
            float left = -3.98f - (ends.Count - 1) * 0.1f;
            foreach (float y in new[] { 0.85f, 1.95f })
                b.Box(1, new Vector3(left, y, Face + 0.05f), new Vector3(ends.Count * 0.2f + 0.02f, 0.07f, 0.1f), Quaternion.identity);
            Draw(map.home, "pipe runs", Rounded(b, "LR2 places pipe runs"), mats, true);
            map.log.Append($" the control house pipes ({ends.Count}, ends {low:F2} to {high:F2} m) run on down the wall;");
        }

        /// <summary>
        /// The sacks on the pallets were white bricks. Each is now a filled bag: round in the belly, pinched and sewn at the
        /// ends, slumped a little, with a coloured band (-lr2NoSacks). Same size and place, no collider changes.
        /// </summary>
        private static void BuildSacks(Scene_ map)
        {
            if (map.Pale == null) return;
            var mats = new[] { map.Tinted(map.Pale, new Color(1.05f, 0.97f, 0.8f), 0.12f), map.Tinted(map.Pale, new Color(0.82f, 0.68f, 0.47f), 0.12f),
                map.Tinted(map.Pale, new Color(0.3f, 0.42f, 0.55f), 0.15f) };
            int loads = 0, sacks = 0;
            foreach (var r in map.renderers)
            {
                if (r == null || r.isPartOfStaticBatch || !r.TryGetComponent<MeshFilter>(out var filter)) continue;
                var mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                var shared = r.sharedMaterials;
                int slot = -1;
                for (int i = 0; i < shared.Length && i < mesh.subMeshCount; i++)
                    if (shared[i] != null && shared[i].name.StartsWith("M_LR2_RS_Sack", System.StringComparison.Ordinal)) slot = i;
                if (slot < 0) continue;
                var all = mesh.vertices;
                var tri = mesh.GetIndices(slot);
                if (tri.Length == 0 || tri.Length % 72 != 0) continue;      // two boxes to a sack
                Vector3 scale = r.transform.lossyScale;
                var b = new Builder(3, 7600 + loads);
                for (int k = 0; k < tri.Length; k += 72)
                {
                    var box = new Bounds(all[tri[k]], Vector3.zero);
                    for (int i = 1; i < 72; i++) box.Encapsulate(all[tri[k + i]]);
                    Sack(b, box, b.rng.Next(10) < 6 ? 0 : 1);
                    sacks++;
                }
                var bare = Object.Instantiate(mesh);
                bare.name = mesh.name + " (no sacks)";
                bare.hideFlags = HideFlags.DontSave;
                bare.SetTriangles(System.Array.Empty<int>(), slot);
                map.owned.Add(bare);
                filter.sharedMesh = bare;
                var made = Rounded(b, "LR2 places sacks");
                map.owned.Add(made);
                var go = Draw(r.transform, "sacks", made, mats, true);
                go.layer = r.gameObject.layer;
                loads++;
            }
            if (loads > 0) map.log.Append($" {sacks} sacks filled out on {loads} pallets;");
        }

        private static void Sack(Builder b, Bounds box, int cloth)
        {
            const int Along = 16, Round = 16;
            Vector3 h = box.extents;
            bool alongX = h.x >= h.z;
            float half = alongX ? h.x : h.z, wide = alongX ? h.z : h.x;
            var turn = Quaternion.Euler(0f, (alongX ? 90f : 0f) + b.R(-5f, 5f), 0f);      // the sack's length is z
            var ring = new Vector3[Along + 1, Round];
            float slump = b.R(0f, 6.28f), band = b.R(0f, 1f);
            for (int i = 0; i <= Along; i++)
            {
                float t = i / (float)Along * 2f - 1f, end = t * t * t * t;
                float w = wide * Mathf.Lerp(1.04f, 0.82f, end), high = h.y * Mathf.Lerp(1.08f, 0.16f, end * t * t);
                for (int j = 0; j < Round; j++)
                {
                    float a = j * 6.2832f / Round, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                    var p = new Vector3(Mathf.Sign(cos) * Mathf.Pow(Mathf.Abs(cos), 0.6f) * w,
                        Mathf.Sign(sin) * Mathf.Pow(Mathf.Abs(sin), sin > 0f ? 0.85f : 0.45f) * high - h.y * 0.06f * end, t * half);
                    // lumps of what is in it
                    p.y += sin > 0f ? Mathf.Sin(t * 4f + slump + cos * 2f) * h.y * 0.12f * (1f - end) : 0f;
                    p.x += b.R(-0.006f, 0.006f);
                    ring[i, j] = box.center + turn * p;
                }
            }
            for (int i = 0; i < Along; i++)
            {
                float t = (i + 0.5f) / Along;
                int sub = band < 0.7f && (i == 4 || (band < 0.3f && i == 11)) ? 2 : cloth;
                Vector3 axis = box.center + turn * new Vector3(0f, 0f, (t * 2f - 1f) * half);
                for (int j = 0; j < Round; j++)
                {
                    int n = (j + 1) % Round;
                    Vector3 out_ = (ring[i, j] + ring[i + 1, n]) * 0.5f - axis;
                    b.Out(sub, ring[i, j], ring[i, n], ring[i + 1, n], out_);
                    b.Out(sub, ring[i, j], ring[i + 1, n], ring[i + 1, j], out_);
                }
            }
            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : Along;
                Vector3 mid = Vector3.zero;
                for (int j = 0; j < Round; j++) mid += ring[i, j] / Round;
                for (int j = 0; j < Round; j++) b.Out(cloth, mid, ring[i, j], ring[i, (j + 1) % Round], turn * (end == 0 ? Vector3.back : Vector3.forward));
                // the sewn lip
                b.Box(cloth, mid + turn * new Vector3(0f, 0f, end == 0 ? -0.008f : 0.008f), new Vector3(wide * 1.25f, 0.008f, 0.022f), turn);
            }
        }
    }
}

using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using Unity.AI.Navigation;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    /// <summary>
    /// B335 (user 12-19: "Also all the map bounds are square and boxy. Redesign all maps to have organic actual area - e
    /// bounds ... Everthing needs to have destruction modularity. U can make the maps slightly bigger in the process. Take care
    /// of each map individually"): a map's play area as a polygon instead of a rectangle, and the edge built along it.
    ///
    /// A map sets <see cref="_outline"/> (clockwise or counter-clockwise, x right, z up) before it builds its edge. Then:
    /// <list type="bullet">
    /// <item><see cref="AddPlayerClipBox"/> lays one invisible strip per outline segment instead of four straight walls;</item>
    /// <item><see cref="GenerateCoverPoints"/> and <see cref="BuildMinimap"/> work over the outline's bounds, skip what is outside,
    ///   and the minimap darkens the outside;</item>
    /// <item><see cref="BuildOrganicEdge"/> dresses each segment in three layers: breakable cover inside the line (Jersey
    ///   barriers, concrete blocks, barricades, crates: DestructibleProp), a solid core just outside it (broken masonry named
    ///   Wall* under Structures/Boundary, so WallBreach gives it shot holes but it never falls; rubble berms; container stacks;
    ///   fences), and the clip strip between them, so a player stops against something real.</item>
    /// </list>
    /// The edge code has its own random generator, so it never shifts the builder's shared rolls.
    /// </summary>
    public static partial class LR2MapBuilder
    {
        /// <summary>The current map's play-area polygon, or null for the old rectangle.</summary>
        private static Vector2[] _outline;

        internal enum EdgeKind
        {
            /// <summary>Broken masonry wall of varied height with rebar, rubble at its foot, concrete blocks in front.</summary>
            Ruin,
            /// <summary>Sloped rubble berm of fallen facade with a low ruin behind it.</summary>
            Berm,
            /// <summary>Line of Jersey barriers (breakable) in front of a lower ruin.</summary>
            Barrier,
            /// <summary>Shipping containers, one or two high, with barricades and crates in front.</summary>
            Containers,
            /// <summary>Steel grate fence on posts with concrete blocks at its foot and a low ruin far behind.</summary>
            Fence,
            /// <summary>A blocked road: a container on its side, barrels, crates and a Jersey chicane in front of a ruin.</summary>
            Roadblock,
        }

        // ----------------------------------------------------------------------------------------------- geometry

        /// <summary>True when (x, z) is inside the outline (always true without one).</summary>
        internal static bool InPlay(float x, float z) => _outline == null || PointInPolygon(_outline, new Vector2(x, z));

        internal static bool PointInPolygon(Vector2[] poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        /// <summary>Distance from p to the outline's nearest segment (metres).</summary>
        internal static float DistanceToOutline(Vector2[] poly, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                best = Mathf.Min(best, (a + ab * t - p).magnitude);
            }
            return best;
        }

        internal static float SignedArea(Vector2[] poly)
        {
            float s = 0f;
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length];
                s += a.x * b.y - b.x * a.y;
            }
            return s * 0.5f;
        }

        /// <summary>Outward unit normal of segment a to b of a polygon with the given signed area.</summary>
        private static Vector2 OutwardNormal(Vector2 a, Vector2 b, float signedArea)
        {
            Vector2 d = (b - a).normalized;
            // counter-clockwise (area > 0): the inside is on the left, so outward is the right-hand normal
            return signedArea > 0f ? new Vector2(d.y, -d.x) : new Vector2(-d.y, d.x);
        }

        /// <summary>Half an outline, point-mirrored: returns the points followed by every point mapped (x, z) to (-x, -z).
        /// Two teams that spawn opposite each other then have the same edge (fair spawns).</summary>
        internal static Vector2[] PointSymmetric(params Vector2[] half)
        {
            var all = new Vector2[half.Length * 2];
            for (int i = 0; i < half.Length; i++) { all[i] = half[i]; all[i + half.Length] = -half[i]; }
            return all;
        }

        internal static void OutlineBounds(out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in _outline) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        }

        /// <summary>Unity yaw (degrees) that turns local +x along the direction (dx, dz).</summary>
        private static float YawAlong(Vector2 d) => -Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;

        // ----------------------------------------------------------------------------------------------- clip

        /// <summary>One invisible PlayerClip strip per outline segment, a little outside the line, plus a roof.</summary>
        private static void AddPlayerClipOutline(float height)
        {
            var clip = Child(_structures, "PlayerClip");
            float area = SignedArea(_outline);
            for (int i = 0; i < _outline.Length; i++)
            {
                Vector2 a = _outline[i], b = _outline[(i + 1) % _outline.Length];
                Vector2 n = OutwardNormal(a, b, area), mid = (a + b) * 0.5f + n * 0.35f;
                float len = (b - a).magnitude + 0.7f;   // ends overlap, so no gap at a turn
                var go = new GameObject("Clip");
                go.transform.SetParent(clip, false);
                go.transform.localPosition = new Vector3(mid.x, height * 0.5f, mid.y);
                go.transform.localRotation = Quaternion.Euler(0f, YawAlong(b - a), 0f);
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = new Vector3(len, height, 0.4f);
                go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            }
            OutlineBounds(out var min, out var max);
            var roof = new GameObject("Clip");
            roof.transform.SetParent(clip, false);
            roof.transform.localPosition = new Vector3((min.x + max.x) * 0.5f, height + 0.2f, (min.y + max.y) * 0.5f);
            roof.layer = LR2Layers.PlayerClip;
            roof.AddComponent<BoxCollider>().size = new Vector3(max.x - min.x + 4f, 0.4f, max.y - min.y + 4f);
            roof.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            Debug.Log($"[LR2] B335 outline: {_outline.Length} points, area {Mathf.Abs(area):F0} m2, bounds {min} to {max}, clip {_outline.Length} strips");
        }

        // ----------------------------------------------------------------------------------------------- the edge

        /// <summary>
        /// Builds the edge along <see cref="_outline"/>. <paramref name="kindOf"/> picks a style per segment (index, start, end).
        /// <paramref name="wallMat"/> is the masonry of the map's own buildings; <paramref name="coreHeight"/> the tallest ruin.
        /// Call after the map's buildings and before <see cref="AddPlayerClipBox"/>.
        /// </summary>
        internal static void BuildOrganicEdge(System.Func<int, Vector2, Vector2, EdgeKind> kindOf, int seed, Material wallMat, float coreHeight = 5f)
        {
            if (_outline == null) { Debug.LogError("[LR2] B335 BuildOrganicEdge without an outline"); return; }
            var rnd = new System.Random(seed);
            var savedRnd = _rnd; _rnd = new System.Random(seed * 7919 + 13);   // Container() rolls R(): keep the builder's shared rolls unchanged
            float Rn(float a, float b) => (float)(a + rnd.NextDouble() * (b - a));
            var boundary = Child(_structures, "Boundary");          // Wall* here: shot holes, never falls (WallBreach)
            var cover = Child(_structures, "EdgeCover");           // ConcreteBlock / Barricade / Crate: DestructibleProp
            float area = SignedArea(_outline);
            int walls = 0, berms = 0, props = 0, conts = 0;

            Vector3 W(Vector2 p, float y) => new Vector3(p.x, y, p.y);

            // masonry core piece: warped broken top, rebar, rubble at the foot
            void Ruin(Vector2 a, Vector2 b, Vector2 n, float dOut, float hMin, float hMax)
            {
                float len = (b - a).magnitude;
                int pieces = Mathf.Max(1, Mathf.CeilToInt(len / Rn(4.5f, 7.5f)));
                Vector2 dir = (b - a) / Mathf.Max(0.01f, len);
                for (int k = 0; k < pieces; k++)
                {
                    float t0 = k / (float)pieces, t1 = (k + 1) / (float)pieces;
                    float pl = len / pieces + 0.9f;                             // overlap the next piece
                    Vector2 c = a + dir * (len * (t0 + t1) * 0.5f) + n * (dOut + Rn(-0.12f, 0.18f));
                    float h = Rn(hMin, hMax);
                    float yaw = YawAlong(dir) + Rn(-2.5f, 2.5f);
                    var size = new Vector3(pl, h, 0.55f);
                    var w = Box($"Wall_Edge{walls}", boundary, W(c, h * 0.5f - 0.05f), size, wallMat, LR2Layers.Default, SurfaceType.Concrete, yaw, bevel: false);
                    ApplyMeshKeepBoxCollider(w, GetWarpedWallMesh(seed * 31 + walls, size, true, Rn(0.18f, 0.34f), 0.05f));
                    AddWarTornWallDetails(boundary, W(c, h * 0.5f), pl, h - 0.3f, yaw, wallMat, seed * 17 + walls, true, true);
                    walls++;
                }
            }

            // rubble chunks along the line: a berm too steep to climb (the clip stops jumps)
            void Berm(Vector2 a, Vector2 b, Vector2 n, float dOut, float hMin, float hMax)
            {
                float len = (b - a).magnitude;
                Vector2 dir = (b - a) / Mathf.Max(0.01f, len);
                for (float s = -0.6f; s < len + 0.6f; s += Rn(1.6f, 2.6f))
                {
                    float h = Rn(hMin, hMax), wid = Rn(2.2f, 3.4f);
                    Vector2 c = a + dir * s + n * (dOut + Rn(-0.2f, 0.35f));
                    var size = new Vector3(Rn(2.4f, 3.6f), h, wid);
                    var r = Box($"Berm{berms}", boundary, W(c, h * 0.38f), size, _m.concrete, LR2Layers.Default, SurfaceType.Concrete, YawAlong(dir) + Rn(-25f, 25f), bevel: false);
                    ApplyMeshKeepBoxCollider(r, GetRubbleMesh(seed + berms));
                    r.transform.localRotation *= Quaternion.Euler(Rn(-6f, 6f), 0f, Rn(-8f, 8f));
                    berms++;
                }
            }

            // breakable cover just inside the line
            void Blocks(Vector2 a, Vector2 b, Vector2 n, float every)
            {
                float len = (b - a).magnitude;
                Vector2 dir = (b - a) / Mathf.Max(0.01f, len);
                for (float s = Rn(1.5f, every); s < len - 1.2f; s += Rn(every * 0.7f, every * 1.4f))
                {
                    Vector2 c = a + dir * s - n * Rn(0.7f, 1.1f);
                    if (rnd.NextDouble() < 0.55)
                    {
                        var size = new Vector3(Rn(0.9f, 1.5f), Rn(0.75f, 1.05f), Rn(0.6f, 0.9f));
                        var blk = Box($"ConcreteBlock_Edge{props}", cover, W(c, size.y * 0.5f), size, _m.concrete, LR2Layers.Default, SurfaceType.Concrete, YawAlong(dir) + Rn(-20f, 20f));
                        ApplyMeshKeepBoxCollider(blk, GetRubbleMesh(seed * 7 + props));
                    }
                    else
                        PropOrBox("SM_Crate_01", $"Crate_Edge{props}", cover, W(c, 0f), YawAlong(dir) + Rn(-30f, 30f), Rn(0.9f, 1.05f), new Vector3(0.95f, 0.9f, 0.95f), _m.wood, SurfaceType.Wood);
                    props++;
                }
            }

            void Jerseys(Vector2 a, Vector2 b, Vector2 n, float dIn)
            {
                float len = (b - a).magnitude;
                Vector2 dir = (b - a) / Mathf.Max(0.01f, len);
                for (float s = 1.4f; s < len - 1.0f; s += Rn(2.5f, 3.3f))
                {
                    Vector2 c = a + dir * s - n * (dIn + Rn(-0.15f, 0.2f));
                    var j = PropOrBox("SM_Jersey", $"Barricade_Jersey{props}", _props, W(c, 0f), YawAlong(dir) + Rn(-9f, 9f), 1f, new Vector3(2.4f, 1.04f, 0.75f), _m.concrete, SurfaceType.Concrete);
                    props++;
                }
            }

            void ContainerRow(Vector2 a, Vector2 b, Vector2 n, float dOut, bool stack)
            {
                float len = (b - a).magnitude;
                Vector2 dir = (b - a) / Mathf.Max(0.01f, len);
                int count = Mathf.Max(1, Mathf.CeilToInt((len + 1f) / 6.1f));
                for (int k = 0; k < count; k++)
                {
                    float s = (k + 0.5f) * (len / count);
                    Vector2 c = a + dir * s + n * (dOut + Rn(0f, 0.5f));
                    float yaw = YawAlong(dir) + Rn(-6f, 6f);
                    Container(boundary, $"EdgeContainer{conts}", W(c, 0f), yaw, seed + conts);
                    conts++;
                    if (stack && rnd.NextDouble() < 0.55)
                    {
                        Container(boundary, $"EdgeContainer{conts}", W(c + dir * Rn(-0.6f, 0.6f), 2.59f), yaw + Rn(-4f, 4f), seed + conts * 3);
                        conts++;
                    }
                }
            }

            void Fence(Vector2 a, Vector2 b, Vector2 n, float dOut)
            {
                float len = (b - a).magnitude;
                Vector2 dir = (b - a) / Mathf.Max(0.01f, len);
                int panels = Mathf.Max(1, Mathf.CeilToInt(len / 3.2f));
                for (int k = 0; k < panels; k++)
                {
                    float s = (k + 0.5f) * (len / panels), pl = len / panels + 0.15f;
                    Vector2 c = a + dir * s + n * dOut;
                    float lean = Rn(-7f, 7f), h = Rn(2.3f, 2.8f);
                    var p = Box($"FencePanel{walls}", boundary, W(c, h * 0.5f + 0.05f), new Vector3(pl, h, 0.06f), _m.steelGrate, LR2Layers.Default, SurfaceType.Metal, YawAlong(dir), bevel: false);
                    p.transform.localRotation *= Quaternion.Euler(lean, 0f, 0f);
                    var post = Box($"FencePost{walls}", boundary, W(c + dir * (len / panels * 0.5f), 1.4f), new Vector3(0.09f, 2.8f, 0.09f), _m.darkMetal, LR2Layers.Default, SurfaceType.Metal, YawAlong(dir) + lean, bevel: false);
                    walls++;
                }
            }

            void Roadblock(Vector2 a, Vector2 b, Vector2 n)
            {
                float len = (b - a).magnitude;
                Vector2 dir = (b - a) / Mathf.Max(0.01f, len), mid = (a + b) * 0.5f;
                // an overturned container across the road, then barrels and crates around it
                var c = Container(boundary, $"EdgeContainer{conts}", W(mid + n * 1.6f + dir * Rn(-1.5f, 1.5f), 0f), YawAlong(dir) + Rn(-14f, 14f), seed + conts);
                c.transform.localRotation *= Quaternion.Euler(Rn(84f, 92f), 0f, 0f);
                c.transform.localPosition = new Vector3(c.transform.localPosition.x, 1.22f, c.transform.localPosition.z);
                conts++;
                for (int k = 0; k < 4; k++)
                {
                    Vector2 p = mid + dir * Rn(-len * 0.45f, len * 0.45f) - n * Rn(0.8f, 1.6f);
                    if (k % 2 == 0) Prop(rnd.NextDouble() < 0.5 ? "SM_Barrel_01" : "SM_Barrel_02", _props, W(p, 0f), Rn(0f, 360f), 1f, true, SurfaceType.Metal);
                    else PropOrBox("SM_Crate_01", $"Crate_Edge{props}", cover, W(p, 0f), Rn(0f, 360f), 1f, new Vector3(0.95f, 0.9f, 0.95f), _m.wood, SurfaceType.Wood);
                    props++;
                }
                Jerseys(a + dir * (len * 0.15f), b - dir * (len * 0.15f), n, Rn(3.2f, 4.2f));
            }

            for (int i = 0; i < _outline.Length; i++)
            {
                Vector2 a = _outline[i], b = _outline[(i + 1) % _outline.Length];
                Vector2 n = OutwardNormal(a, b, area);
                switch (kindOf(i, a, b))
                {
                    case EdgeKind.Ruin:
                        Ruin(a, b, n, 0.6f, coreHeight * 0.55f, coreHeight);
                        Blocks(a, b, n, 5.5f);
                        break;
                    case EdgeKind.Berm:
                        Berm(a, b, n, 1.1f, 1.6f, 3.0f);
                        Ruin(a, b, n, 2.6f, coreHeight * 0.45f, coreHeight * 0.8f);
                        break;
                    case EdgeKind.Barrier:
                        Jerseys(a, b, n, 1.0f);
                        Ruin(a, b, n, 0.6f, 2.4f, Mathf.Min(3.4f, coreHeight));
                        break;
                    case EdgeKind.Containers:
                        ContainerRow(a, b, n, 1.6f, true);
                        Blocks(a, b, n, 4.5f);
                        break;
                    case EdgeKind.Fence:
                        Fence(a, b, n, 0.45f);
                        Blocks(a, b, n, 4f);
                        Ruin(a, b, n, 5.5f, 2.2f, 3.6f);
                        break;
                    case EdgeKind.Roadblock:
                        Roadblock(a, b, n);
                        Ruin(a, b, n, 3.4f, 2.6f, coreHeight * 0.85f);
                        break;
                }
                // a rubble heap on every turn hides the joint between two styles
                Vector2 bn = (n + OutwardNormal(b, _outline[(i + 2) % _outline.Length], area)).normalized;
                Berm(b - new Vector2(bn.y, -bn.x) * 0.5f, b + new Vector2(bn.y, -bn.x) * 0.5f, bn, 1.3f, 1.2f, 2.2f);
            }
            _rnd = savedRnd;
            Debug.Log($"[LR2] B335 edge: {walls} wall/fence pieces, {berms} rubble chunks, {conts} containers, {props} breakable cover pieces");
        }

        // ----------------------------------------------------------------------------------------------- B341 lobes and bays

        // the push used for each reshaped outline (no initializer: other files' static outlines call Reshape during type init)
        private static Dictionary<Vector2[], float[]> _pushOf;

        /// <summary>
        /// B341 (the B335 outlines still read roundish): moves every outline point along its outward bisector by
        /// push[i % push.Length] metres, + out (a lobe), - in (a bay). The pushes come from Logs/LR2_OutlineRoom (OutlineRoomBatch):
        /// a lobe stays 1.5 m short of where the ground ends, a bay 2 m short of the nearest building, prop or spawn. With a
        /// half-length push on a PointSymmetric outline both halves move alike (fair spawns).
        /// </summary>
        internal static Vector2[] Reshape(Vector2[] poly, params float[] push)
        {
            int n = poly.Length;
            float area = SignedArea(poly);
            var o = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 prev = poly[(i + n - 1) % n], v = poly[i], next = poly[(i + 1) % n];
                Vector2 outN = (OutwardNormal(prev, v, area) + OutwardNormal(v, next, area)).normalized;
                o[i] = v + outN * push[i % push.Length];
            }
            if (_pushOf == null) _pushOf = new Dictionary<Vector2[], float[]>();
            _pushOf[o] = push;
            return o;
        }

        /// <summary>
        /// B341: a small breakable group (a Jersey barrier and a crate) 3.4 m inside every lobe pushed 2 m or more, so the new
        /// ground is not open. On a point-symmetric map a group is placed only when its mirror spot is free too. Call after the
        /// map's own cover (the free check sees everything already built).
        /// </summary>
        internal static void LobeCover(int seed, bool pointSymmetric)
        {
            if (_outline == null || _pushOf == null || !_pushOf.TryGetValue(_outline, out var push)) return;
            Physics.SyncTransforms();
            var rnd = new System.Random(seed);
            int n = _outline.Length, placed = 0, skipped = 0, mask = ~(1 << LR2Layers.PlayerClip);
            float area = SignedArea(_outline);
            var spawnPos = new List<Vector2>();
            if (_spawns != null)
                foreach (var sp in _spawns.GetComponentsInChildren<SpawnPoint>(true)) spawnPos.Add(new Vector2(sp.transform.position.x, sp.transform.position.z));

            bool Free(Vector2 p, float r, out float y)
            {
                y = 0f;
                if (!InPlay(p.x, p.y) || DistanceToOutline(_outline, p) < 2.2f) return false;
                foreach (var s in spawnPos) if ((s - p).sqrMagnitude < 16f) return false;
                if (!Physics.Raycast(new Vector3(p.x, 30f, p.y), Vector3.down, out var h, 40f, mask, QueryTriggerInteraction.Ignore)) return false;
                if (h.normal.y < 0.8f || Mathf.Abs(h.point.y) > 1.5f) return false;
                y = h.point.y;
                return !Physics.CheckBox(new Vector3(p.x, y + 1.05f, p.y), new Vector3(r, 0.9f, r), Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
            }

            var jersey = new Vector3(2.4f, 1.04f, 0.75f);
            var crate = new Vector3(0.95f, 0.95f, 0.95f);
            void Piece(bool isJersey, Vector2 p, float yaw)
            {
                float r = isJersey ? 1.3f : 0.65f;
                if (!Free(p, r, out float y) || (pointSymmetric && !Free(-p, r, out _))) { skipped++; return; }
                for (int s = 0; s < (pointSymmetric ? 2 : 1); s++)
                {
                    Vector2 q = s == 0 ? p : -p;
                    Free(q, r, out float qy);
                    var pos = new Vector3(q.x, s == 0 ? y : qy, q.y);
                    float yw = yaw + (s == 0 ? 0f : 180f);
                    if (isJersey) PropOrBox("SM_Jersey", "Barricade_Lobe_B341", _props, pos, yw, 1f, jersey, _m.concrete, SurfaceType.Concrete);
                    else PropOrBox("SM_Crate_01", "Crate_Lobe_B341", _props, pos, yw, 1f, crate, _m.wood, SurfaceType.Wood);
                    placed++;
                }
                Physics.SyncTransforms();
            }

            int last = pointSymmetric ? n / 2 : n;
            for (int i = 0; i < last; i++)
            {
                if (push[i % push.Length] < 2f) continue;
                Vector2 prev = _outline[(i + n - 1) % n], v = _outline[i], next = _outline[(i + 1) % n];
                Vector2 outN = (OutwardNormal(prev, v, area) + OutwardNormal(v, next, area)).normalized;
                Vector2 along = new Vector2(-outN.y, outN.x);
                Vector2 c = v - outN * 3.4f;
                float yaw = YawAlong(along) + (float)(rnd.NextDouble() * 24.0 - 12.0);
                Piece(true, c, yaw);
                Piece(false, c + along * (rnd.NextDouble() < 0.5 ? 1.9f : -1.9f) - outN * 0.9f, yaw + 15f);
            }
            Debug.Log($"[LR2] B341 lobe cover: {placed} pieces placed, {skipped} spots not free");
        }

        /// <summary>Logs every spawn point outside the outline or within 2 m of its edge (B335 check).</summary>
        private static void CheckSpawnsInOutline()
        {
            if (_outline == null || _spawns == null) return;
            int bad = 0;
            foreach (var sp in _spawns.GetComponentsInChildren<SpawnPoint>(true))
            {
                var p = new Vector2(sp.transform.position.x, sp.transform.position.z);
                float d = DistanceToOutline(_outline, p);
                if (!PointInPolygon(_outline, p) || d < 2f)
                {
                    bad++;
                    Debug.LogWarning($"[LR2] B335 spawn {sp.name} at {p} is {(PointInPolygon(_outline, p) ? "inside" : "OUTSIDE")}, {d:F1} m from the edge");
                }
            }
            Debug.Log($"[LR2] B335 spawn check: {bad} spawns outside or within 2 m of the edge");
        }
    }
}

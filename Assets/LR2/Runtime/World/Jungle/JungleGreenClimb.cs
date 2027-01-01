using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Jungle
{
    /// <summary>Creepers on ruins, bridge and wreck, found with rays, so they fit whatever is built. Lianas between the great trees.</summary>
    internal static partial class JungleGreen
    {
        private static int s_climbers;

        private static bool Skin(Vector3 from, Vector3 dir, float reach, out RaycastHit hit)
        {
            if (!Physics.Raycast(from, dir, out hit, reach, s_mask, QueryTriggerInteraction.Ignore)) return false;
            // walls only: not the ground, not a trunk of ours, not a roof
            return Mathf.Abs(hit.normal.y) < 0.45f && hit.collider is BoxCollider && !hit.collider.transform.IsChildOf(s_home) && hit.distance > 0.05f;
        }

        private static void Patch(Vector3 at, Vector3 normal, float scale)
        {
            if (Indoors(at, 0.3f)) return;
            var q = Quaternion.LookRotation(normal) * Quaternion.Euler(0f, 0f, R(-35f, 35f));
            s_draw.Add(Plant.Ivy, Matrix4x4.TRS(at + normal * 0.07f, q, new Vector3(scale, scale, 1f)));
            s_climbers++;
        }

        // stores, sacks and drums that people moved lately carry no creepers
        private static bool Bare(string name) => name.StartsWith("Sandbags") || name.StartsWith("Crate") || name.StartsWith("Plane_Cargo")
            || name.Contains("Drum") || name.StartsWith("Net_") || name.StartsWith("Hut_Rail") || name.StartsWith("Event_")   // these move in a match
            || name.StartsWith("Pier_") || name.StartsWith("Truss_") || name.StartsWith("Girder")
            || name.StartsWith("Parapet") || name.StartsWith("Deck_") || name.StartsWith("Ramp");   // open ironwork: leaves hung in the air

        private static void Climbers()
        {
            s_climbers = 0;
            var walls = new List<BoxCollider>();
            foreach (var box in s_c.Structures.GetComponentsInChildren<BoxCollider>())
                if (box.gameObject.layer == LR2.Core.LR2Layers.Default && box.bounds.size.y > 0.7f && !Bare(box.name)) walls.Add(box);
            if (walls.Count == 0) return;

            foreach (var box in walls)
            {
                var b = box.bounds;
                bool temple = b.center.x < -14f;
                int seeds = Mathf.Clamp(Mathf.RoundToInt((b.size.x + b.size.z) * b.size.y * (temple ? 0.055f : 0.04f)), 1, temple ? 8 : 5);
                for (int i = 0; i < seeds && s_climbers < 620; i++)
                {
                    float a = R(0f, 6.283f);
                    var toward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var aim = new Vector3(R(b.min.x, b.max.x), R(b.min.y, b.min.y + b.size.y * 0.75f), R(b.min.z, b.max.z));
                    var from = aim - toward * (b.extents.magnitude + 1.5f);
                    if (!Skin(from, toward, b.extents.magnitude * 2f + 3f, out var hit)) continue;
                    var at = hit.point;
                    var n = hit.normal;
                    int grow = s_rng.Next(3, 10);
                    for (int k = 0; k < grow; k++)
                    {
                        Patch(at, n, R(0.55f, 1f));
                        var side = Vector3.Cross(Vector3.up, n).normalized;
                        var next = at + side * R(-0.65f, 0.65f) + Vector3.up * R(0.1f, 0.75f);
                        if (!Skin(next + n * 0.6f, -n, 1.1f, out var h2))
                        {
                            // over the top: a strand falls from the edge
                            var over = at + n * 0.14f + Vector3.up * 0.35f;
                            if (at.y - JunglePlan.GroundY(at.x, at.z) > 1.8f) Strand(over, n, at.y - JunglePlan.GroundY(at.x, at.z));
                            break;
                        }
                        at = h2.point; n = h2.normal;
                    }
                }
            }

            // strands from the upper edges
            foreach (var box in walls)
            {
                var b = box.bounds;
                float ground = JunglePlan.GroundY(b.center.x, b.center.z);
                if (b.max.y < ground + 2f) continue;
                for (int i = 0; i < 5; i++)
                {
                    float a = R(0f, 6.283f);
                    var toward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var aim = new Vector3(R(b.min.x, b.max.x), b.max.y - 0.25f, R(b.min.z, b.max.z));
                    if (!Skin(aim - toward * (b.extents.magnitude + 1f), toward, b.extents.magnitude * 2f + 2f, out var hit)) continue;
                    Strand(hit.point + hit.normal * 0.14f + Vector3.up * 0.2f, hit.normal, hit.point.y - JunglePlan.GroundY(hit.point.x, hit.point.z));
                    Patch(hit.point, hit.normal, R(0.6f, 0.95f));
                }
            }
        }

        private static void Strand(Vector3 from, Vector3 normal, float above)
        {
            float len = Mathf.Clamp((above - 0.6f) / 2.6f, 0.3f, 1.2f) * R(0.6f, 1f);
            var flat = new Vector3(normal.x, 0f, normal.z);
            if (flat.sqrMagnitude < 0.01f || Indoors(from, 0.6f) || Indoors(from + Vector3.down * (len * 2f), 0.6f)) return;
            s_draw.Add(Plant.Hang, Matrix4x4.TRS(from, Quaternion.LookRotation(flat.normalized), new Vector3(1f, len, 1f)));
        }

        /// <summary>Sagging lianas from trunk to trunk, high enough to walk under, leaves along them.</summary>
        private static void Lianas()
        {
            var tall = new List<Vector4>();
            foreach (var t in s_trunks) if (t.w > 0.38f) tall.Add(t);
            var m = new GreenMesh();
            int count = 0;
            for (int i = 0; i < tall.Count && count < 18; i++)
                for (int j = i + 1; j < tall.Count && count < 18; j++)
                {
                    Vector3 a = new Vector3(tall[i].x, tall[i].y + R(6.5f, 10f), tall[i].z), b = new Vector3(tall[j].x, tall[j].y + R(6.5f, 10f), tall[j].z);
                    float span = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
                    if (span < 6f || span > 27f) continue;
                    float sag = R(1.8f, 3.6f);
                    const int Segs = 14;
                    var pts = new Vector3[Segs + 1];
                    for (int k = 0; k <= Segs; k++)
                    {
                        float f = k / (float)Segs;
                        pts[k] = Vector3.Lerp(a, b, f) + Vector3.down * (sag * 4f * f * (1f - f));
                        pts[k] += new Vector3(Mathf.Sin(k * 1.9f + i) * 0.07f, 0f, Mathf.Cos(k * 1.4f + j) * 0.07f);
                    }
                    m.Tube(pts, 0.045f, 0.035f, 5, Leaf.Bark);
                    for (int k = 2; k < Segs - 1; k++)
                        if (Chance(0.45f))
                        {
                            float room = pts[k].y - JunglePlan.GroundY(pts[k].x, pts[k].z) - 3f;
                            if (room > 0.6f) s_draw.Add(Plant.Hang, Matrix4x4.TRS(pts[k], Quaternion.Euler(0f, R(0f, 360f), 0f), new Vector3(1f, Mathf.Min(1f, room / 2.6f) * R(0.5f, 1f), 1f)));
                        }
                    count++;
                }
            if (m.v.Count == 0) return;
            var mesh = m.ToMesh("J_Lianas");
            var go = new GameObject("Lianas");
            go.transform.SetParent(s_home, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = JungleGreenAtlas.Get(s_c);
            r.shadowCastingMode = ShadowCastingMode.On;
            go.layer = LR2.Core.LR2RtPlants.LeafLayer;
        }
    }
}

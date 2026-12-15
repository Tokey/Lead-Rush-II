using System.Collections.Generic;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B246: the rear iron sight as one modelled mesh: a thin round aperture ring on a slim tapered stem that stands on a
    /// small low foot. It replaces the rear sights the player looked through before (Mk18: a ring of ten cubes between two
    /// tall ears on a 16 mm wide block; AK-12 and FAL: a housing with a small hole; AK-74N: a wide leaf), which hid most of
    /// the view around the target.
    /// The ring is sized by the angle it covers from the eye point, so it looks the same on every gun: the opening about
    /// 5.8 degrees across (the front sight and the target area around it stay visible), the rim about 0.36 degrees thick.
    /// Everything else stays low and narrow: only the ring and the stem come near the line of sight. The foot is 6 mm wide
    /// and at most 1.6 mm tall. The second version had an 11 mm wide base up to 5 mm tall with two guards and a knob; 100 mm
    /// from the eye that was a black slab 6 degrees wide under the ring (run b246_sights3), so those parts are gone.
    /// The mesh is in the frame of its GameObject: origin at the centre of the opening, +z toward the muzzle, +y up.
    /// </summary>
    internal static class LR2IronSightModel
    {
        public struct Spec
        {
            /// <summary>Height of the surface the base sits on (rail top or receiver cover), weapon-root metres.</summary>
            public float seatY;
            /// <summary>Height of the line of sight (the iron aim point), weapon-root metres.</summary>
            public float apertureY;
            /// <summary>Distance from the eye point to the ring along the gun, metres.</summary>
            public float eyeDistance;
        }

        public struct Result
        {
            public Mesh mesh;
            public float innerRadius, rimThickness, baseTopY, stemHeight;
        }

        private const float OpeningHalfAngleDeg = 2.9f;
        private const float RimAngleDeg = 0.36f;
        private const int RingSegments = 48;

        public static Result Build(Spec s, string meshName)
        {
            float dist = Mathf.Clamp(s.eyeDistance, 0.05f, 0.25f);
            float rim = Mathf.Clamp(dist * Mathf.Tan(RimAngleDeg * Mathf.Deg2Rad), 0.00055f, 0.0010f);
            float inner = Mathf.Clamp(dist * Mathf.Tan(OpeningHalfAngleDeg * Mathf.Deg2Rad), 0.0038f, 0.0068f);

            // The ring has to clear the surface it stands over, with room for the foot and a short stem (2.2 mm together).
            float clearance = s.apertureY - s.seatY;
            inner = Mathf.Min(inner, Mathf.Max(0.0030f, clearance - rim - 0.0022f));
            float outer = inner + rim;

            float seat = -clearance - 0.0004f;                       // local y of the seat, sunk 0.4 mm so no gap shows
            float gap = -outer - seat;                               // seat to the underside of the ring
            float baseH = Mathf.Clamp(gap - 0.0010f, 0.0010f, 0.0016f);
            float baseTop = seat + baseH;
            float stemH = Mathf.Max(0f, -outer - baseTop);

            var b = new MeshBuilder();

            // Aperture ring: a chamfered rectangle turned about the line of sight.
            const float halfDepth = 0.0010f;
            float c = rim * 0.2f;
            var profile = new[]
            {
                new Vector2(inner, -halfDepth + c), new Vector2(inner + c, -halfDepth),
                new Vector2(outer - c, -halfDepth), new Vector2(outer, -halfDepth + c),
                new Vector2(outer, halfDepth - c), new Vector2(outer - c, halfDepth),
                new Vector2(inner + c, halfDepth), new Vector2(inner, halfDepth - c),
            };
            b.Lathe(profile, RingSegments);

            // Stem: from the base up into the underside of the ring, wider at the foot the taller it is.
            const float stemHalfDepth = 0.0009f;
            if (stemH > 0.0002f)
            {
                // Slim: 1.2 mm wide under the ring, at most 3.6 mm at the foot (the first version, 8 mm at the foot of the
                // Mk18's 23 mm stem, stood in the view as a 117 px wide column at 1440p).
                float topHalf = 0.0006f;
                float footHalf = Mathf.Min(0.0018f, 0.0009f + 0.04f * stemH);
                float yTop = -inner - rim * 0.5f;                    // ends inside the rim
                float yFoot = baseTop - 0.0003f;
                b.Prism(new[]
                {
                    new Vector2(-footHalf, yFoot), new Vector2(footHalf, yFoot),
                    new Vector2(topHalf, yTop), new Vector2(-topHalf, yTop),
                }, -stemHalfDepth, stemHalfDepth);
            }

            // Foot: a small low pad with chamfered top edges.
            const float baseHalfW = 0.0030f;
            const float baseHalfL = 0.0042f;
            float bc = Mathf.Min(0.0007f, baseH * 0.4f);
            b.Prism(new[]
            {
                new Vector2(-baseHalfW, seat), new Vector2(baseHalfW, seat),
                new Vector2(baseHalfW, baseTop - bc), new Vector2(baseHalfW - bc, baseTop),
                new Vector2(-baseHalfW + bc, baseTop), new Vector2(-baseHalfW, baseTop - bc),
            }, -baseHalfL, baseHalfL);

            var mesh = b.ToMesh(meshName);
            return new Result { mesh = mesh, innerRadius = inner, rimThickness = rim, baseTopY = s.apertureY + baseTop, stemHeight = stemH };
        }

        /// <summary>Collects flat-shaded faces; the ring keeps smooth normals around its circumference.</summary>
        private sealed class MeshBuilder
        {
            private readonly List<Vector3> _verts = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<int> _tris = new List<int>();

            /// <summary>Turns a closed profile (x = radius, y = position along z) about the z axis.</summary>
            public void Lathe(Vector2[] profile, int segments)
            {
                Vector2 centroid = Vector2.zero;
                foreach (var p in profile) centroid += p;
                centroid /= profile.Length;

                for (int k = 0; k < profile.Length; k++)
                {
                    Vector2 a = profile[k];
                    Vector2 bb = profile[(k + 1) % profile.Length];
                    Vector2 edge = (bb - a).normalized;
                    var n2 = new Vector2(edge.y, -edge.x);
                    if (Vector2.Dot(n2, 0.5f * (a + bb) - centroid) < 0f) n2 = -n2;

                    int start = _verts.Count;
                    for (int i = 0; i <= segments; i++)
                    {
                        float ang = i * (2f * Mathf.PI / segments);
                        float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                        var n = new Vector3(n2.x * cs, n2.x * sn, n2.y);
                        _verts.Add(new Vector3(a.x * cs, a.x * sn, a.y)); _normals.Add(n);
                        _verts.Add(new Vector3(bb.x * cs, bb.x * sn, bb.y)); _normals.Add(n);
                    }
                    for (int i = 0; i < segments; i++)
                    {
                        int v = start + i * 2;
                        AddTriFacing(v, v + 1, v + 2);
                        AddTriFacing(v + 1, v + 3, v + 2);
                    }
                }
            }

            /// <summary>Extrudes a convex polygon in the xy plane from z0 to z1, with end caps.</summary>
            public void Prism(Vector2[] poly, float z0, float z1)
            {
                Vector2 centroid = Vector2.zero;
                foreach (var p in poly) centroid += p;
                centroid /= poly.Length;

                for (int k = 0; k < poly.Length; k++)
                {
                    Vector2 a = poly[k];
                    Vector2 bb = poly[(k + 1) % poly.Length];
                    Vector2 edge = (bb - a).normalized;
                    var n2 = new Vector2(edge.y, -edge.x);
                    if (Vector2.Dot(n2, 0.5f * (a + bb) - centroid) < 0f) n2 = -n2;
                    Quad(new Vector3(a.x, a.y, z0), new Vector3(bb.x, bb.y, z0), new Vector3(bb.x, bb.y, z1), new Vector3(a.x, a.y, z1),
                         new Vector3(n2.x, n2.y, 0f));
                }
                for (int cap = 0; cap < 2; cap++)
                {
                    float z = cap == 0 ? z0 : z1;
                    var n = new Vector3(0f, 0f, cap == 0 ? -1f : 1f);
                    int start = _verts.Count;
                    foreach (var p in poly) { _verts.Add(new Vector3(p.x, p.y, z)); _normals.Add(n); }
                    for (int k = 1; k < poly.Length - 1; k++) AddTriFacing(start, start + k, start + k + 1);
                }
            }

            /// <summary>A short cylinder along x (knob, bolt head).</summary>
            public void CylinderX(Vector3 centre, float radius, float halfLength, int sides)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * (2f * Mathf.PI / sides), a1 = (i + 1) * (2f * Mathf.PI / sides);
                    var r0 = new Vector3(0f, Mathf.Cos(a0), Mathf.Sin(a0));
                    var r1 = new Vector3(0f, Mathf.Cos(a1), Mathf.Sin(a1));
                    Vector3 lo = Vector3.left * halfLength, hi = Vector3.right * halfLength;
                    Quad(centre + lo + r0 * radius, centre + lo + r1 * radius, centre + hi + r1 * radius, centre + hi + r0 * radius,
                         (r0 + r1).normalized);
                    for (int cap = -1; cap <= 1; cap += 2)
                    {
                        Vector3 n = Vector3.right * cap;
                        Vector3 mid = centre + n * halfLength;
                        int start = _verts.Count;
                        _verts.Add(mid); _normals.Add(n);
                        _verts.Add(mid + r0 * radius); _normals.Add(n);
                        _verts.Add(mid + r1 * radius); _normals.Add(n);
                        AddTriFacing(start, start + 1, start + 2);
                    }
                }
            }

            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
            {
                int start = _verts.Count;
                _verts.Add(a); _verts.Add(b); _verts.Add(c); _verts.Add(d);
                for (int i = 0; i < 4; i++) _normals.Add(normal);
                AddTriFacing(start, start + 1, start + 2);
                AddTriFacing(start, start + 2, start + 3);
            }

            /// <summary>Adds a triangle wound so its face points the way its vertex normals do.</summary>
            private void AddTriFacing(int a, int b, int c)
            {
                Vector3 face = Vector3.Cross(_verts[b] - _verts[a], _verts[c] - _verts[a]);
                Vector3 want = _normals[a] + _normals[b] + _normals[c];
                if (Vector3.Dot(face, want) >= 0f) { _tris.Add(a); _tris.Add(b); _tris.Add(c); }
                else { _tris.Add(a); _tris.Add(c); _tris.Add(b); }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_verts);
                mesh.SetNormals(_normals);
                mesh.SetTriangles(_tris, 0);
                var uv = new List<Vector2>(_verts.Count);
                for (int i = 0; i < _verts.Count; i++) uv.Add(new Vector2(_verts[i].x * 40f + 0.5f, _verts[i].y * 40f + 0.5f));
                mesh.SetUVs(0, uv);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}

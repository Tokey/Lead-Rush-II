using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.EditorTools
{
    /// <summary>
    /// B234: modelled aiming laser devices (rifle PEQ-style box and compact pistol unit) replacing the four-primitive
    /// placeholder in LR2ContentBuilder.Robot. Device frame: +x away from gun, y across, +z along the bore; the laser
    /// aperture is centred at x = 0, y = 0 so the beam from LaserEmitter (0, 0, len/2 + 6 mm) exits cleanly from its lens.
    /// </summary>
    internal static class LR2LaserModuleModel
    {
        private const string MeshDir = "Assets/LR2/Data/Weapons/Meshes";
        private const string MatDir = "Assets/LR2/Materials/Weapons";

        public static GameObject Build(Transform device, bool pistol, float thick, float wide, float len, Material polymer, Material lens)
        {
            var steel = GetOrCreateLitMaterial(MatDir + "/M_LaserDevice_Steel.mat", new Color(0.16f, 0.16f, 0.16f), 1f, 0.55f);
            var rubber = GetOrCreateLitMaterial(MatDir + "/M_LaserDevice_Rubber.mat", new Color(0.03f, 0.03f, 0.03f), 0f, 0.25f);
            var sticker = GetOrCreateLitMaterial(MatDir + "/M_LaserDevice_Sticker.mat", new Color(0.95f, 0.75f, 0.05f), 0f, 0.4f);
            var glass = GetOrCreateLitMaterial(MatDir + "/M_LaserDevice_Glass.mat", new Color(0.01f, 0.01f, 0.01f), 0f, 0.95f);

            string meshPath = MeshDir + (pistol ? "/Mesh_LaserDevice_Pistol.asset" : "/Mesh_LaserDevice_Rifle.asset");
            Mesh mesh = pistol
                ? BuildPistolMesh(thick, wide, len)
                : BuildRifleMesh(thick, wide, len);
            mesh = SaveOrReplaceMesh(mesh, meshPath);

            var body = new GameObject("Body");
            body.transform.SetParent(device, false);
            body.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = body.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { polymer, steel, rubber, sticker, glass, lens };
            mr.shadowCastingMode = ShadowCastingMode.On;
            return body;
        }

        private static Mesh BuildRifleMesh(float thick, float wide, float len)
        {
            const int subPoly = 0, subSteel = 1, subRubber = 2, subSticker = 3, subGlass = 4, subLens = 5;
            var mb = new MeshBuilder(6);

            float hx = thick * 0.5f;   // 14 mm
            float hy = wide * 0.5f;    // 17 mm
            float hyBot = hy + 0.002f; // 19 mm on -y side for clean illuminator clearance (never toward -x gun side)
            float hz = len * 0.5f;     // 36 mm
            float stepZ = hz - len / 3f; // front third starts at +12 mm
            float bevel = 0.0015f;     // 1.5 mm bevel on long edges

            // Rear two-thirds housing: full height [-hyBot, +hy], width [-hx, +hx]
            mb.ExtrudeZ(ChamferedRect(-hx, hx, -hyBot, hy, bevel), -hz, stepZ, subPoly);
            // Front third housing: top face 3 mm lower
            mb.ExtrudeZ(ChamferedRect(-hx, hx, -hyBot, hy - 0.003f, bevel), stepZ, hz, subPoly);

            // Side panel inset on +x face: frame raised 0.6 mm around the inset central panel (built as 4 border strips)
            float inset = 0.0006f;
            float panelY0 = -hyBot + 0.0045f, panelY1 = hy - 0.0055f;
            float panelZ0 = -hz + 0.005f, panelZ1 = stepZ - 0.002f;
            mb.Box(hx - inset, hx + 0.0001f, panelY0, panelY1, panelZ0, panelZ1, subRubber);
            // Four corner screws with slots on the +x panel
            float sy0 = panelY0 + 0.0025f, sy1 = panelY1 - 0.0025f;
            float sz0 = panelZ0 + 0.0028f, sz1 = panelZ1 - 0.0028f;
            AddSlottedScrewX(mb, hx, sy0, sz0, 0.0013f, 0.0005f, subSteel);
            AddSlottedScrewX(mb, hx, sy1, sz0, 0.0013f, 0.0005f, subSteel);
            AddSlottedScrewX(mb, hx, sy0, sz1, 0.0013f, 0.0005f, subSteel);
            AddSlottedScrewX(mb, hx, sy1, sz1, 0.0013f, 0.0005f, subSteel);

            // Front apertures: laser (6 mm opening) at centre (0, 0), illuminator (10 mm opening) below at (0, -10.5 mm)
            AddApertureZ(mb, new Vector3(0f, 0f, hz), 0.0030f, 0.0048f, 0.0032f, 0.0030f, 20, subPoly, subLens);
            AddApertureZ(mb, new Vector3(0f, -0.0105f, hz), 0.0050f, 0.0068f, 0.0032f, 0.0030f, 24, subPoly, subGlass);

            // Two fluted adjuster screws (12 flutes each): windage on +x, elevation on +y
            AddFlutedTurretX(mb, new Vector3(hx, 0.0055f, stepZ + 0.010f), 0.0042f, 0.0035f, 12, subSteel);
            AddFlutedTurretY(mb, new Vector3(0f, hy, -0.003f), 0.0045f, 0.0035f, 12, subSteel);

            // Battery cap at rear (-z) with knurled edge and coin slot
            AddBatteryCapZ(mb, new Vector3(0f, -0.002f, -hz), 0.0085f, 0.0042f, 16, subSteel);

            // Rubber fire button (oval, 1 mm proud) on top deck
            AddOvalButtonY(mb, new Vector3(0f, hy - 0.003f, stepZ + 0.011f), 0.0060f, 0.0080f, 0.0010f, 16, subRubber);

            // Rotary selector with pointer rib on outer face (+x)
            AddRotarySelectorX(mb, new Vector3(hx, -0.0035f, -0.013f), 0.0062f, 0.0020f, subRubber, subSteel);

            // Rail clamp on gun side (-x): two jaws with slanted inner faces + cross bolt with hex head
            AddRailClampX(mb, -hx, 0f, -0.003f, 0.036f, wide * 0.62f, subPoly, subSteel);

            // Small yellow triangle sticker (flat triangle with black border, no text) on outer face (+x)
            AddWarningStickerX(mb, hx + 0.00025f, 0.0055f, -0.013f, 0.0032f, subRubber, subSticker);

            return mb.ToMesh("Mesh_LaserDevice_Rifle");
        }

        private static Mesh BuildPistolMesh(float thick, float wide, float len)
        {
            const int subPoly = 0, subSteel = 1, subRubber = 2, subGlass = 4, subLens = 5;
            var mb = new MeshBuilder(6);

            float hx = thick * 0.5f;   // 11 mm
            float hxOut = hx + 0.005f; // 16 mm away from gun (+x is down on pistol) for light + laser stack
            float hy = wide * 0.5f;    // 15 mm
            float hz = len * 0.5f;     // 23 mm
            float bevel = 0.0014f;

            // Compact beveled housing
            mb.ExtrudeZ(ChamferedRect(-hx, hxOut, -hy, hy, bevel), -hz, hz, subPoly);

            // Laser aperture (4.2 mm opening) at centre (0, 0); its ring and the light's ring touch, neither covers the other
            AddApertureZ(mb, new Vector3(0f, 0f, hz), 0.0021f, 0.0032f, 0.0032f, 0.0030f, 20, subPoly, subLens);

            // Wide light lens below the laser along +x (away from gun)
            AddApertureZ(mb, new Vector3(0.0093f, 0f, hz), 0.0046f, 0.0060f, 0.0032f, 0.0030f, 24, subPoly, subGlass);

            // Two small paddle levers at the rear (-z, on -y and +y sides)
            mb.Box(-0.002f, 0.005f, -hy - 0.0015f, -hy + 0.0035f, -hz - 0.0055f, -hz + 0.002f, subRubber);
            mb.Box(-0.002f, 0.005f, hy - 0.0035f, hy + 0.0015f, -hz - 0.0055f, -hz + 0.002f, subRubber);

            // Rail groove clamp on -x side
            AddRailClampX(mb, -hx, 0f, -0.002f, len * 0.65f, wide * 0.62f, subPoly, subSteel);

            return mb.ToMesh("Mesh_LaserDevice_Pistol");
        }

        private static Vector2[] ChamferedRect(float x0, float x1, float y0, float y1, float c)
        {
            return new[]
            {
                new Vector2(x0 + c, y0), new Vector2(x1 - c, y0),
                new Vector2(x1, y0 + c), new Vector2(x1, y1 - c),
                new Vector2(x1 - c, y1), new Vector2(x0 + c, y1),
                new Vector2(x0, y1 - c), new Vector2(x0, y0 + c),
            };
        }

        private static void AddApertureZ(MeshBuilder mb, Vector3 frontCentre, float innerR, float outerR, float protrude, float recess, int sides, int bezelSub, int discSub)
        {
            float zFront = frontCentre.z + protrude;
            float zBottom = zFront - recess;
            float zBack = zBottom - 0.0004f;
            float c = (outerR - innerR) * 0.25f;

            // Closed CCW profile in (r, z) so outward normals point +r outside, +z at rim, -r inside bore
            var profile = new[]
            {
                new Vector2(outerR, zBack),
                new Vector2(outerR, zFront - c),
                new Vector2(outerR - c, zFront),
                new Vector2(innerR + c, zFront),
                new Vector2(innerR, zFront - c),
                new Vector2(innerR, zBottom),
                new Vector2(outerR, zBottom),
            };
            mb.LatheZ(frontCentre.x, frontCentre.y, profile, sides, bezelSub);
            mb.DiscZ(new Vector3(frontCentre.x, frontCentre.y, zBottom), innerR + 0.0001f, 1f, sides, discSub);
        }

        private static void AddFlutedTurretX(MeshBuilder mb, Vector3 basePos, float radius, float height, int flutes, int sub)
        {
            int pts = flutes * 2;
            var poly = new Vector2[pts];
            for (int i = 0; i < pts; i++)
            {
                float a = i * (2f * Mathf.PI / pts);
                float r = (i % 2 == 0) ? radius : radius * 0.86f;
                poly[i] = new Vector2(basePos.y + Mathf.Cos(a) * r, basePos.z + Mathf.Sin(a) * r);
            }
            mb.ExtrudeX(poly, basePos.x - 0.0003f, basePos.x + height, sub);
            // Centre slot rib on top
            mb.Box(basePos.x + height - 0.0002f, basePos.x + height + 0.0005f, basePos.y - radius * 0.6f, basePos.y + radius * 0.6f, basePos.z - 0.0005f, basePos.z + 0.0005f, sub);
        }

        private static void AddFlutedTurretY(MeshBuilder mb, Vector3 basePos, float radius, float height, int flutes, int sub)
        {
            int pts = flutes * 2;
            var poly = new Vector2[pts];
            for (int i = 0; i < pts; i++)
            {
                float a = i * (2f * Mathf.PI / pts);
                float r = (i % 2 == 0) ? radius : radius * 0.86f;
                poly[i] = new Vector2(basePos.x + Mathf.Cos(a) * r, basePos.z + Mathf.Sin(a) * r);
            }
            mb.ExtrudeY(poly, basePos.y - 0.0003f, basePos.y + height, sub);
            mb.Box(basePos.x - 0.0005f, basePos.x + 0.0005f, basePos.y + height - 0.0002f, basePos.y + height + 0.0005f, basePos.z - radius * 0.6f, basePos.z + radius * 0.6f, sub);
        }

        private static void AddBatteryCapZ(MeshBuilder mb, Vector3 rearPos, float radius, float depth, int knurls, int sub)
        {
            int pts = knurls * 2;
            var poly = new Vector2[pts];
            for (int i = 0; i < pts; i++)
            {
                float a = i * (2f * Mathf.PI / pts);
                float r = (i % 2 == 0) ? radius : radius * 0.90f;
                poly[i] = new Vector2(rearPos.x + Mathf.Cos(a) * r, rearPos.y + Mathf.Sin(a) * r);
            }
            mb.ExtrudeZ(poly, rearPos.z - depth, rearPos.z + 0.0004f, sub);
            // Raised coin-slot ridges (two parallel bars leaving a 1.4 mm coin slot across the middle)
            float zCap = rearPos.z - depth;
            mb.Box(rearPos.x - radius * 0.65f, rearPos.x + radius * 0.65f, rearPos.y + 0.0007f, rearPos.y + 0.0022f, zCap - 0.0009f, zCap + 0.0001f, sub);
            mb.Box(rearPos.x - radius * 0.65f, rearPos.x + radius * 0.65f, rearPos.y - 0.0022f, rearPos.y - 0.0007f, zCap - 0.0009f, zCap + 0.0001f, sub);
        }

        private static void AddSlottedScrewX(MeshBuilder mb, float xFace, float y, float z, float radius, float height, int sub)
        {
            const int sides = 8;
            var poly = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * (2f * Mathf.PI / sides);
                poly[i] = new Vector2(y + Mathf.Cos(a) * radius, z + Mathf.Sin(a) * radius);
            }
            mb.ExtrudeX(poly, xFace - 0.0002f, xFace + height, sub);
            // Raised slotted halves leaving a slot across z
            mb.Box(xFace + height - 0.0001f, xFace + height + 0.00025f, y - radius * 0.7f, y + radius * 0.7f, z + 0.00025f, z + radius * 0.65f, sub);
            mb.Box(xFace + height - 0.0001f, xFace + height + 0.00025f, y - radius * 0.7f, y + radius * 0.7f, z - radius * 0.65f, z - 0.00025f, sub);
        }

        private static void AddOvalButtonY(MeshBuilder mb, Vector3 basePos, float rx, float rz, float height, int sides, int sub)
        {
            var poly = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * (2f * Mathf.PI / sides);
                poly[i] = new Vector2(basePos.x + Mathf.Cos(a) * rx, basePos.z + Mathf.Sin(a) * rz);
            }
            mb.ExtrudeY(poly, basePos.y - 0.0004f, basePos.y + height, sub);
        }

        private static void AddRotarySelectorX(MeshBuilder mb, Vector3 basePos, float radius, float height, int dialSub, int ribSub)
        {
            const int sides = 16;
            var poly = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * (2f * Mathf.PI / sides);
                poly[i] = new Vector2(basePos.y + Mathf.Cos(a) * radius, basePos.z + Mathf.Sin(a) * radius);
            }
            mb.ExtrudeX(poly, basePos.x - 0.0003f, basePos.x + height, dialSub);

            // Pointer rib angled at 35 deg
            float ang = 35f * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            Vector2 perp = new Vector2(-dir.y, dir.x);
            float halfL = radius * 0.92f, halfW = 0.0011f;
            var rib = new[]
            {
                new Vector2(basePos.y, basePos.z) - dir * halfL - perp * halfW,
                new Vector2(basePos.y, basePos.z) + dir * (halfL * 1.1f) - perp * halfW,
                new Vector2(basePos.y, basePos.z) + dir * (halfL * 1.1f) + perp * halfW,
                new Vector2(basePos.y, basePos.z) - dir * halfL + perp * halfW,
            };
            mb.ExtrudeX(rib, basePos.x + height - 0.0002f, basePos.x + height + 0.0018f, ribSub);
        }

        private static void AddRailClampX(MeshBuilder mb, float xFace, float yMid, float zMid, float length, float spanY, int jawSub, int boltSub)
        {
            float z0 = zMid - length * 0.5f, z1 = zMid + length * 0.5f;
            float hy = spanY * 0.5f;
            float grabX = xFace - 0.0055f;
            float railGroove = hy * 0.42f;

            // Upper jaw (+y) with slanted inner face
            var upperJaw = new[]
            {
                new Vector2(xFace + 0.001f, yMid + railGroove),
                new Vector2(xFace + 0.001f, yMid + hy),
                new Vector2(grabX + 0.0015f, yMid + hy),
                new Vector2(grabX, yMid + railGroove + 0.0018f),
                new Vector2(grabX + 0.0022f, yMid + railGroove),
            };
            mb.ExtrudeZ(upperJaw, z0, z1, jawSub);

            // Lower jaw (-y) with slanted inner face
            var lowerJaw = new[]
            {
                new Vector2(xFace + 0.001f, yMid - hy),
                new Vector2(xFace + 0.001f, yMid - railGroove),
                new Vector2(grabX + 0.0022f, yMid - railGroove),
                new Vector2(grabX, yMid - railGroove - 0.0018f),
                new Vector2(grabX + 0.0015f, yMid - hy),
            };
            mb.ExtrudeZ(lowerJaw, z0, z1, jawSub);

            // Cross bolt along y with hexagonal head on +y side
            float boltX = xFace - 0.0026f;
            mb.CylinderY(new Vector3(boltX, yMid, zMid), 0.0020f, hy + 0.0012f, 8, boltSub);
            mb.CylinderY(new Vector3(boltX, yMid + hy + 0.0014f, zMid), 0.0036f, 0.0016f, 6, boltSub);
        }

        private static void AddWarningStickerX(MeshBuilder mb, float xFace, float y, float z, float radius, int borderSub, int fillSub)
        {
            // Flat equilateral triangle pointing +y, black border behind yellow fill
            mb.TriangleX(xFace, y, z, radius, borderSub);
            mb.TriangleX(xFace + 0.00012f, y, z, radius * 0.76f, fillSub);
        }

        private sealed class MeshBuilder
        {
            private readonly List<Vector3> _verts = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<int>[] _tris;

            public MeshBuilder(int submeshCount)
            {
                _tris = new List<int>[submeshCount];
                for (int i = 0; i < submeshCount; i++) _tris[i] = new List<int>();
            }

            public void Box(float x0, float x1, float y0, float y1, float z0, float z1, int sub)
            {
                var poly = new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) };
                ExtrudeZ(poly, z0, z1, sub);
            }

            public void ExtrudeZ(Vector2[] poly, float z0, float z1, int sub)
            {
                Vector2 centroid = Vector2.zero;
                foreach (var p in poly) centroid += p;
                centroid /= poly.Length;

                for (int k = 0; k < poly.Length; k++)
                {
                    Vector2 a = poly[k], b = poly[(k + 1) % poly.Length];
                    Vector2 e = (b - a).normalized;
                    var n2 = new Vector2(e.y, -e.x);
                    if (Vector2.Dot(n2, 0.5f * (a + b) - centroid) < 0f) n2 = -n2;
                    Quad(new Vector3(a.x, a.y, z0), new Vector3(b.x, b.y, z0), new Vector3(b.x, b.y, z1), new Vector3(a.x, a.y, z1),
                         new Vector3(n2.x, n2.y, 0f), sub);
                }
                for (int cap = 0; cap < 2; cap++)
                {
                    float z = cap == 0 ? z0 : z1;
                    var n = new Vector3(0f, 0f, cap == 0 ? -1f : 1f);
                    int start = _verts.Count;
                    foreach (var p in poly) { _verts.Add(new Vector3(p.x, p.y, z)); _normals.Add(n); }
                    for (int k = 1; k < poly.Length - 1; k++) AddTriFacing(start, start + k, start + k + 1, sub);
                }
            }

            public void ExtrudeX(Vector2[] polyYZ, float x0, float x1, int sub)
            {
                Vector2 centroid = Vector2.zero;
                foreach (var p in polyYZ) centroid += p;
                centroid /= polyYZ.Length;

                for (int k = 0; k < polyYZ.Length; k++)
                {
                    Vector2 a = polyYZ[k], b = polyYZ[(k + 1) % polyYZ.Length];
                    Vector2 e = (b - a).normalized;
                    var n2 = new Vector2(e.y, -e.x);
                    if (Vector2.Dot(n2, 0.5f * (a + b) - centroid) < 0f) n2 = -n2;
                    Quad(new Vector3(x0, a.x, a.y), new Vector3(x0, b.x, b.y), new Vector3(x1, b.x, b.y), new Vector3(x1, a.x, a.y),
                         new Vector3(0f, n2.x, n2.y), sub);
                }
                for (int cap = 0; cap < 2; cap++)
                {
                    float x = cap == 0 ? x0 : x1;
                    var n = new Vector3(cap == 0 ? -1f : 1f, 0f, 0f);
                    int start = _verts.Count;
                    foreach (var p in polyYZ) { _verts.Add(new Vector3(x, p.x, p.y)); _normals.Add(n); }
                    for (int k = 1; k < polyYZ.Length - 1; k++) AddTriFacing(start, start + k, start + k + 1, sub);
                }
            }

            public void ExtrudeY(Vector2[] polyXZ, float y0, float y1, int sub)
            {
                Vector2 centroid = Vector2.zero;
                foreach (var p in polyXZ) centroid += p;
                centroid /= polyXZ.Length;

                for (int k = 0; k < polyXZ.Length; k++)
                {
                    Vector2 a = polyXZ[k], b = polyXZ[(k + 1) % polyXZ.Length];
                    Vector2 e = (b - a).normalized;
                    var n2 = new Vector2(e.y, -e.x);
                    if (Vector2.Dot(n2, 0.5f * (a + b) - centroid) < 0f) n2 = -n2;
                    Quad(new Vector3(a.x, y0, a.y), new Vector3(b.x, y0, b.y), new Vector3(b.x, y1, b.y), new Vector3(a.x, y1, a.y),
                         new Vector3(n2.x, 0f, n2.y), sub);
                }
                for (int cap = 0; cap < 2; cap++)
                {
                    float y = cap == 0 ? y0 : y1;
                    var n = new Vector3(0f, cap == 0 ? -1f : 1f, 0f);
                    int start = _verts.Count;
                    foreach (var p in polyXZ) { _verts.Add(new Vector3(p.x, y, p.y)); _normals.Add(n); }
                    for (int k = 1; k < polyXZ.Length - 1; k++) AddTriFacing(start, start + k, start + k + 1, sub);
                }
            }

            public void CylinderY(Vector3 centre, float radius, float halfLength, int sides, int sub)
            {
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * (2f * Mathf.PI / sides), a1 = (i + 1) * (2f * Mathf.PI / sides);
                    var r0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                    var r1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                    Vector3 lo = Vector3.down * halfLength, hi = Vector3.up * halfLength;
                    Quad(centre + lo + r0 * radius, centre + lo + r1 * radius, centre + hi + r1 * radius, centre + hi + r0 * radius,
                         (r0 + r1).normalized, sub);
                    for (int cap = -1; cap <= 1; cap += 2)
                    {
                        Vector3 n = Vector3.up * cap;
                        Vector3 mid = centre + n * halfLength;
                        int start = _verts.Count;
                        _verts.Add(mid); _normals.Add(n);
                        _verts.Add(mid + r0 * radius); _normals.Add(n);
                        _verts.Add(mid + r1 * radius); _normals.Add(n);
                        AddTriFacing(start, start + 1, start + 2, sub);
                    }
                }
            }

            public void LatheZ(float cx, float cy, Vector2[] profileRZ, int sides, int sub)
            {
                for (int k = 0; k < profileRZ.Length; k++)
                {
                    Vector2 a = profileRZ[k], b = profileRZ[(k + 1) % profileRZ.Length];
                    Vector2 e = (b - a).normalized;
                    var n2 = new Vector2(e.y, -e.x); // CCW profile -> outward normal

                    int start = _verts.Count;
                    for (int i = 0; i <= sides; i++)
                    {
                        float ang = i * (2f * Mathf.PI / sides);
                        float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                        var n = new Vector3(n2.x * cs, n2.x * sn, n2.y);
                        _verts.Add(new Vector3(cx + a.x * cs, cy + a.x * sn, a.y)); _normals.Add(n);
                        _verts.Add(new Vector3(cx + b.x * cs, cy + b.x * sn, b.y)); _normals.Add(n);
                    }
                    for (int i = 0; i < sides; i++)
                    {
                        int v = start + i * 2;
                        AddTriFacing(v, v + 1, v + 2, sub);
                        AddTriFacing(v + 1, v + 3, v + 2, sub);
                    }
                }
            }

            public void DiscZ(Vector3 centre, float radius, float nz, int sides, int sub)
            {
                var n = new Vector3(0f, 0f, nz);
                int start = _verts.Count;
                _verts.Add(centre); _normals.Add(n);
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * (2f * Mathf.PI / sides);
                    _verts.Add(centre + new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
                    _normals.Add(n);
                }
                for (int i = 1; i <= sides; i++) AddTriFacing(start, start + i, start + i + 1, sub);
            }

            public void TriangleX(float x, float y, float z, float radius, int sub)
            {
                var n = Vector3.right;
                int start = _verts.Count;
                for (int i = 0; i < 3; i++)
                {
                    float a = Mathf.PI * 0.5f + i * (2f * Mathf.PI / 3f);
                    _verts.Add(new Vector3(x, y + Mathf.Sin(a) * radius, z + Mathf.Cos(a) * radius));
                    _normals.Add(n);
                }
                AddTriFacing(start, start + 1, start + 2, sub);
            }

            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, int sub)
            {
                int start = _verts.Count;
                _verts.Add(a); _verts.Add(b); _verts.Add(c); _verts.Add(d);
                for (int i = 0; i < 4; i++) _normals.Add(normal);
                AddTriFacing(start, start + 1, start + 2, sub);
                AddTriFacing(start, start + 2, start + 3, sub);
            }

            private void AddTriFacing(int a, int b, int c, int sub)
            {
                Vector3 face = Vector3.Cross(_verts[b] - _verts[a], _verts[c] - _verts[a]);
                Vector3 want = _normals[a] + _normals[b] + _normals[c];
                var list = _tris[sub];
                if (Vector3.Dot(face, want) >= 0f) { list.Add(a); list.Add(b); list.Add(c); }
                else { list.Add(a); list.Add(c); list.Add(b); }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_verts);
                mesh.SetNormals(_normals);
                mesh.subMeshCount = _tris.Length;
                for (int s = 0; s < _tris.Length; s++) mesh.SetTriangles(_tris[s], s);
                var uv = new List<Vector2>(_verts.Count);
                for (int i = 0; i < _verts.Count; i++) uv.Add(new Vector2(_verts[i].x * 40f + 0.5f, _verts[i].y * 40f + 0.5f));
                mesh.SetUVs(0, uv);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private static Material GetOrCreateLitMaterial(string path, Color baseColor, float metallic, float smoothness)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            EnsureFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
            var mat = new Material(Shader.Find("HDRP/Lit"));
            mat.color = baseColor;
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static Mesh SaveOrReplaceMesh(Mesh mesh, string path)
        {
            EnsureFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                string keepName = existing.name;
                EditorUtility.CopySerialized(mesh, existing);
                existing.name = keepName;
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder)) return;
            int slash = folder.LastIndexOf('/');
            if (slash > 0) EnsureFolder(folder.Substring(0, slash));
            AssetDatabase.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
        }
    }
}

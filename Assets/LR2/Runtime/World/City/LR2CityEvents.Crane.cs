using System.Collections.Generic;
using LR2.FX;
using UnityEngine;

namespace LR2.World.City
{
    // Lane D, round 2: what tears when the jib of the crane goes: its ropes part one after the other and whip back to the mast, it digs into the edge of the
    // roof, stones and pieces of its lattice fly over the deck. All of it from the seconds since the event began.
    internal sealed partial class CityCrane
    {
        private const int Links = 9;
        private struct Cord { public Vector3 from, to; public float parts; public int first; }
        private struct Chip { public Vector3 from, speed, axis; public float at, rate, size; public int bone; public Quaternion turn; }
        private readonly List<Cord> _cords = new List<Cord>();
        private readonly List<Chip> _chips = new List<Chip>();
        private CityBones _tears;

        private static float F(System.Random r, float a, float b) => a + (b - a) * (float)r.NextDouble();

        private void BuildTears()
        {
            var r = new System.Random(4351);
            _tears = new CityBones();
            var one = Matrix4x4.identity;
            // four ropes from the peak of the mast to the jib; in the end only half of them had carried it
            foreach (var (x, z, parts) in new[] { (-0.3f, 9f, Warn - 3.4f), (0.3f, 19f, Warn - 1.5f), (0.3f, 9f, Warn - 0.1f), (-0.3f, 19f, Warn) })
            {
                var c = new Cord { from = new Vector3(x * 0.3f, 5.1f, -1.3f), to = new Vector3(x, 0.1f, z), parts = parts, first = _tears.Count };
                float l = Vector3.Distance(c.from, c.to) / Links;
                for (int i = 0; i < Links; i++)
                {
                    var s = new CityShape();
                    s.Bar(CityMat.MetalDark, new Vector3(0f, 0f, -0.02f), new Vector3(0f, 0f, l + 0.02f), 0.05f);
                    if (i == Links - 1) for (int k = 0; k < 4; k++) s.Bent(CityMat.MetalDark, new Vector3(0f, 0f, l), new Vector3(F(r, -0.4f, 0.4f), F(r, -0.4f, 0.4f), 1f).normalized, 0.5f, 0.018f, 70f, r, 3);
                    _tears.Add(s, Host.Look, one, _tears.Bone(Vector3.zero));
                }
                _cords.Add(c);
            }
            for (int i = 0; i < 74; i++)
            {
                bool steel = i % 6 == 5, coping = i < 5;
                float size = coping ? F(r, 0.45f, 0.8f) : steel ? F(r, 0.7f, 1.7f) : F(r, 0.12f, 0.32f);
                var s = new CityShape();
                if (steel) s.Bent(CityMat.PaintYellow, Vector3.zero, Vector3.right, size, 0.07f, 60f, r, 4);
                else s.Lump(coping ? CityMat.Limestone : i % 3 == 0 ? CityMat.Concrete : CityMat.Brick, Vector3.zero, new Vector3(size, size * (coping ? 0.4f : 0.45f), size * 0.55f), Quaternion.identity, r, 0.25f);
                int bone = _tears.Bone(Vector3.zero);
                _tears.Add(s, Host.Look, one, bone);
                _chips.Add(new Chip
                {
                    bone = bone, size = size, from = Edge + new Vector3(F(r, -1.7f, 1.7f), F(r, -0.5f, 0.1f), F(r, -0.3f, 0.2f)), at = LandsRoof + (i % 4 == 0 ? F(r, 0.1f, 0.7f) : F(r, 0f, 0.06f)),
                    speed = new Vector3(F(r, -4.5f, 4.5f), F(r, 0.5f, 7f), F(r, 1f, 9f)) * (coping ? 0.6f : 1f), axis = new Vector3(F(r, -1f, 1f), F(r, -1f, 1f), F(r, -1f, 1f)).normalized, rate = F(r, 200f, 700f) / (1f + size * 2f),
                    turn = Quaternion.Euler(F(r, 0f, 360f), F(r, 0f, 360f), 0f)
                });
            }
            _tears.Make("Crane ropes and stones", Host.Home);
            _tears.On = true;
        }

        /// <summary>What is under a stone that comes off the roof: the roof, the street, the deck.</summary>
        private static float Under(Vector3 p) => p.z < Edge.z ? 8.7f : p.z > -5.6f && p.x > 15.3f ? 5.25f : 0.15f;

        private void PoseTears(float t, Vector3 root, Quaternion turn)
        {
            foreach (var c in _cords)
            {
                Vector3 a = root + turn * c.from, b = root + turn * c.to, d = b - a;
                float l = d.magnitude / Links, u = t - c.parts;
                if (u <= 0f)
                {
                    var q = Quaternion.LookRotation(d);
                    for (int i = 0; i < Links; i++) _tears.Set(c.first + i, a + d * (i / (float)Links), q);
                    continue;
                }
                // it parts at the jib and lashes back over the mast: a wave runs along it, then it hangs and swings
                Vector3 at = root + turn * c.from, flat = new Vector3(d.x, 0f, d.z).normalized, side = Vector3.Cross(Vector3.up, flat);
                float lean = Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude);
                for (int i = 0; i < Links; i++)
                {
                    float f = (i + 1f) / Links, w = Mathf.Max(0f, u - 0.12f * (Links - 1 - i) / Links);
                    float a0 = lean + Mathf.PI * 0.5f;                                            // from hanging down
                    float swing = a0 * Mathf.Exp(-w / 2.4f) * Mathf.Cos(w * 1.9f) + 1.5f * f * Mathf.Exp(-w / 0.7f) * Mathf.Sin(w * 9f - f * 3.2f) + 0.05f * Mathf.Sin(t * 1.1f + f);
                    float roll = 0.8f * f * Mathf.Exp(-w / 1.1f) * Mathf.Sin(w * 6.3f - f * 2.2f);
                    Vector3 way = (Vector3.down * Mathf.Cos(swing) + flat * Mathf.Sin(swing) + side * roll).normalized;
                    _tears.Set(c.first + i, at, Quaternion.LookRotation(way, side));
                    at += way * l;
                }
            }
            foreach (var c in _chips)
            {
                float u = t - c.at;
                if (u <= 0f) { _tears.Set(c.bone, default, Quaternion.identity, false); continue; }
                Vector3 p = LR2CityTower.Thrown(c.from, c.speed, 5f, u);
                float low = Under(p) + c.size * 0.14f, spin = u;
                if (p.y < low)
                {
                    float lo = 0f, hi = u;
                    for (int k = 0; k < 10; k++) { float m = (lo + hi) * 0.5f; Vector3 q = LR2CityTower.Thrown(c.from, c.speed, 5f, m); if (q.y < Under(q) + c.size * 0.14f) hi = m; else lo = m; }
                    Vector3 hit = LR2CityTower.Thrown(c.from, c.speed, 5f, lo);
                    const float hop = 1.6f; float last = 2f * hop / 9.81f, v = Mathf.Min(u - lo, last);
                    p = hit + new Vector3(c.speed.x, 0f, c.speed.z) * (0.25f * v) + Vector3.up * (hop * v - 4.905f * v * v);
                    spin = lo + v * 0.6f;
                }
                _tears.Set(c.bone, p, Quaternion.AngleAxis(c.rate * spin, c.axis) * c.turn);
            }
        }
    }
}

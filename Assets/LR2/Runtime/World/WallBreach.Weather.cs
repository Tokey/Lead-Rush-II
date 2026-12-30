using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// User 12-19 (with a picture of a clean plank wall on Proving Grounds): "some of the newer objects in the scene doesnt have that
    /// wartorn feel. fix like the wood here". The thin wooden cover of B339 came after the war-torn passes of B253 and B255, so its
    /// tops were ruler straight. <see cref="LR2CoverWear"/> turns such a wall into a cell wall at load and calls this: the top is
    /// bitten away in a few ragged places and its corners are knocked off, the way the outer walls look; under a roof the top
    /// stays (the roof rests on it). The bites never go below 1.25 m or 72 % of the wall, so the wall still covers a crouching
    /// soldier, and what is missing is missing for bullets too. q135 (the first pictures still read as new): every wall is also
    /// shot up (clusters of bullet holes), half have a board knocked out, some a burst through them.
    /// </summary>
    public sealed partial class CellWall
    {
        internal float Length => _len;
        internal float Height => _height;
        internal float Thickness => _thick;
        internal Vector3 AlongWorld => WorldAxisL;
        internal Vector3 ThroughWorld => WorldAxisT;
        /// <summary>Where <see cref="Weather"/> shot or broke through (u, v in metres, z the size), for the soot round them.</summary>
        internal readonly System.Collections.Generic.List<Vector3> Scars = new System.Collections.Generic.List<Vector3>();
        /// <summary>Old bullet holes (u, v in metres, z the face they came in by: +1 or -1), drawn as hole decals, not cut (a 5 cm cell
        /// cut reads as a square).</summary>
        internal readonly System.Collections.Generic.List<Vector3> Shots = new System.Collections.Generic.List<Vector3>();

        /// <summary>A point of the wall in the world: u along it from one end, v up from its foot, t through it from the middle (metres).</summary>
        internal Vector3 WorldAt(float u, float v, float t) => PlaneToWorld(u, v, t);

        /// <summary>Old damage; returns the number of cells taken away.</summary>
        internal int Weather(int seed, bool roofed)
        {
            var r = new System.Random(seed);
            int before = SolidCells();
            float keep = Mathf.Max(1.25f, _height * 0.72f);
            float room = _height - keep;
            if (!roofed && room > 0.06f)
            {
                // q135 pictures: one or two 5 cm blocks off the top read as new; deeper and wider now
                int bites = 1 + r.Next(1 + Mathf.FloorToInt(_len / 1.6f));
                for (int b = 0; b < bites; b++)
                {
                    float u = F(r, 0.12f, 0.88f) * _len;
                    float depth = F(r, Mathf.Min(0.14f, room), Mathf.Min(0.5f, room)) / 1.25f;   // Carve reaches up to 1.22 times its radius
                    int cuts = 3 + r.Next(2);
                    for (int k = 0; k < cuts; k++)
                    {
                        float rr = depth * F(r, 0.55f, 1f);
                        float cu = Mathf.Clamp(u + F(r, -1f, 1f) * depth * 2.2f, 0f, _len);
                        Carve(new Vector2(cu, _height), rr, seed + b * 31 + k * 7, new Vector2(cu, _height), 2f);
                    }
                }
            }
            if (!roofed)
                for (int end = 0; end < 2; end++)
                {
                    if (r.NextDouble() > 0.65) continue;
                    float rr = Mathf.Min(F(r, 0.07f, 0.18f), Mathf.Max(0.06f, room / 1.25f));
                    var c = new Vector2(end == 0 ? 0f : _len, _height);
                    Carve(c, rr, seed + 101 + end, c, 2f);
                }
            // q135: shot up. One to three clusters of bullet holes at chest and head height, on every wall (a roof does not stop bullets)
            Scars.Clear();
            Shots.Clear();
            float holeTop = Mathf.Min(Mathf.Min(1.6f, keep - 0.12f), _height - 0.15f);   // a low bench: under its top
            int clusters = 1 + r.Next(Mathf.Clamp(Mathf.FloorToInt(_len / 1.4f), 1, 3));
            for (int c = 0; c < clusters && holeTop > 0.6f; c++)
            {
                float cu = F(r, 0.15f, 0.85f) * _len, cv = F(r, 0.7f, holeTop);
                int n = 4 + r.Next(6);
                float side = r.NextDouble() < 0.5 ? -1f : 1f;
                for (int k = 0; k < n; k++)
                    Shots.Add(new Vector3(Mathf.Clamp(cu + F(r, -0.3f, 0.3f), 0.05f, _len - 0.05f), Mathf.Clamp(cv + F(r, -0.2f, 0.2f), 0.1f, _height - 0.08f), side));
                Scars.Add(new Vector3(cu, cv, 0.45f));
            }
            // a board knocked out on half the walls: a ragged slot about 18 cm high and 0.4 to 1 m long, seen through
            if (r.NextDouble() < 0.5 && _len > 1.2f && keep > 0.75f)
            {
                float v = F(r, 0.35f, Mathf.Max(0.36f, Mathf.Min(Mathf.Min(1.3f, keep - 0.25f), _height - 0.3f))), len = F(r, 0.4f, Mathf.Min(1f, _len * 0.4f));
                float u0 = F(r, 0.1f * _len, Mathf.Max(0.1f * _len, 0.9f * _len - len));
                for (float u = u0; u <= u0 + len; u += 0.06f)
                {
                    var p = new Vector2(u, v + F(r, -0.02f, 0.02f));
                    Carve(p, F(r, 0.07f, 0.1f), seed + 900 + Mathf.RoundToInt(u * 100f), p, 0.12f);
                }
                Scars.Add(new Vector3(u0 + len * 0.5f, v, len * 0.8f));
            }
            // now and then a burst through it at waist height, 25 to 40 cm across
            if (r.NextDouble() < 0.3 && _len > 1f)
            {
                var p = new Vector2(F(r, 0.2f, 0.8f) * _len, F(r, 0.6f, Mathf.Min(1.1f, keep - 0.25f)));
                Carve(p, F(r, 0.11f, 0.17f), seed + 1300, p, 0.26f);
                Scars.Add(new Vector3(p.x, p.y, 0.7f));
            }
            // knocks at the foot: kicked, hit by what fell
            for (int end = 0; end < 2; end++)
            {
                if (r.NextDouble() > 0.35) continue;
                var c = new Vector2(end == 0 ? 0f : _len, 0f);
                Carve(c, F(r, 0.04f, 0.08f), seed + 211 + end, c, 2f);
            }
            return before - SolidCells();
        }

        /// <summary>Every part of the wall, and what falls off it later, gets these materials.</summary>
        internal void UseMaterials(Material[] mats)
        {
            if (mats == null || mats.Length == 0) return;
            if (_orig != null) _orig.sharedMaterials = mats;
            if (_liningMat != null && mats.Length > 1) _liningMat = mats[1];
            if (HasCore) mats = WithCore(mats[0]);
            _drawMats = mats;
            if (_segs == null) return;
            for (int k = 0; k < _segs.Length; k++) if (_segs[k].mr != null) _segs[k].mr.sharedMaterials = mats;
        }

        private int SolidCells()
        {
            int n = 0;
            for (int i = 0; i < _solid.Length; i++) if (_solid[i]) n++;
            return n;
        }
    }
}

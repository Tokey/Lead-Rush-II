using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// Roofs from inside and outside. Halls: rafters with haunches, purlins, tie rods and bracing, sheet ribs, ridge cap, verge, gutters and
    /// downpipes. Houses: concrete beams, bars at the breach and in spalled places, drip edge, rainwater heads. Drawn once per building for
    /// the floor under it; what lies where a falling structure breaks the roof is drawn for that roof and goes with it.
    /// </summary>
    internal sealed partial class DetailRoofs : DetailFamily
    {
        public override string Id => "roofs";
        public override int Budget => 121000;

        public override bool Takes(DetailHost h, DetailMap map)
        {
            if (h.Kind == HostKind.Roof)
            {
                foreach (var b in map.Buildings) if (b.Roofs.Contains(h) && DetailFalls.RoofOf(map, b) == h) return true;
                return false;
            }
            if (h.Kind == HostKind.Parapet) return Walked(h, map) != null;
            if (h.Kind != HostKind.Ground && h.Kind != HostKind.Wall) return false;
            foreach (var b in map.Buildings) if (b.Roofs.Count > 0 && DetailHouse.AnchorOf(map, b) == h) return true;
            return false;
        }

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            if (h.Kind == HostKind.Parapet) { Flashing(h, map, s); return; }
            foreach (var b in map.Buildings)
            {
                bool falls = h.Kind == HostKind.Roof;
                if (falls ? DetailFalls.RoofOf(map, b) != h : DetailHouse.AnchorOf(map, b) != h) continue;
                var c = DetailHouse.Of(map, b);
                if (c == null) continue;
                var w = new DetailWork(c, map, s, falls);
                if (c.Steel) Hall(w); else House(w);
            }
        }

        /// <summary>Where the downpipes of a building stand on its side k (-1 or 1 along z), for all that must leave room for them.</summary>
        internal static List<float> PipesAt(DetailHouse c, DetailMap map, int k)
        {
            var l = new List<float>();
            if (c.Steel)
            {
                for (int e = -1; e <= 1; e += 2)
                {
                    float x = c.Free(map, 0f, k, e * (c.Ox - 0.35f), -e * 0.2f, 14, 0.11f, c.Floor + 0.25f, c.Under - 0.3f, true);
                    if (!float.IsNaN(x)) l.Add(x);
                }
                return l;
            }
            int way = (c.Seed >> (k + 2) & 1) * 2 - 1;
            for (int i = 0; i < 2 && l.Count == 0; i++, way = -way)
            {
                float x = c.Free(map, 0f, k, way * (c.Ox - 0.4f), -way * 0.2f, 18, 0.17f, c.Floor + 0.25f, c.Under - 0.2f, true);
                if (!float.IsNaN(x)) l.Add(x);
            }
            return l;
        }

        private static readonly Vector3 X = new Vector3(1f, 0f, 0f), Y = new Vector3(0f, 1f, 0f), Z = new Vector3(0f, 0f, 1f);
        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>
        /// Downpipe on a long wall from under its outlet to a shoe over the ground, in lengths of 1.6 m with sockets and clamps, each held by
        /// the wall behind it. It stands out 6 cm at the height of a soldier. <paramref name="torn"/>: the lower part is gone.
        /// </summary>
        private static void Down(DetailWork w, float nz, float x, float top, float outlet, bool torn, int salt)
        {
            const float r = 0.038f, off = 0.016f;
            float face = nz * (w.C.Oz + off), ground = w.Map.FloorAt(w.C.World(V(x, w.C.Floor + 0.2f, nz * (w.C.Oz + 0.12f)))), y = top;
            var rng = w.Rng(salt);
            if (outlet > 0f)
            {
                if (!w.OnWall(DetailMat.Sheet)) return;
                w.Hold(0f, nz, V(x, y - 0.75f, 0f), 0.24f, 0.5f);
                float zo = nz * (w.C.Oz + outlet);
                DetailKit.Tube(w.S, new[] { V(x, y, zo), V(x, y - 0.12f, zo), V(x, y - 0.42f, face), V(x, y - 0.95f, face) }, r, 0.07f, false, 16);
                Clamp(w.S, V(x, y - 0.6f, nz * w.C.Oz), nz, r, off);
                w.S.End();
                y -= 0.95f;
            }
            float end = torn ? ground + 1.7f + rng.Range(0f, 0.5f) : ground;
            while (y - end > 0.05f)
            {
                float next = y - 1.6f < end + 0.5f ? end : y - 1.6f;
                bool last = next <= end;
                if (w.OnWall(DetailMat.Sheet))
                {
                    w.Hold(0f, nz, V(x, (y + next) * 0.5f, 0f), 0.24f, y - next - 0.02f);
                    // the socket of the length below takes the upper one
                    DetailKit.Lathe(w.S, V(x, y - 0.07f, face), Y, new[] { new Vector2(r, 0f), new Vector2(r + 0.007f, 0.012f), new Vector2(r + 0.007f, 0.1f), new Vector2(r, 0.104f) }, 16);
                    if (last && !torn)
                        DetailKit.Tube(w.S, new[] { V(x, y, face), V(x, next + 0.055f, face), V(x, next + 0.045f, nz * (w.C.Oz + 0.17f)) }, r, 0.05f, true, 16);
                    else if (last)
                        DetailKit.Tube(w.S, new[] { V(x, y, face), V(x + rng.Range(-0.02f, 0.02f), next, face) }, r, 0f, true, 16);
                    else DetailKit.Rod(w.S, V(x, y, face), V(x, next, face), r, false, 16);
                    Clamp(w.S, V(x, y - 0.16f, nz * w.C.Oz), nz, r, off);
                    w.S.End();
                }
                y = next;
            }
            if (!torn) return;
            // the clamp that held the rest
            if (w.OnWall(DetailMat.Sheet, 25f)) { w.Hold(0f, nz, V(x, ground + 0.9f, 0f), 0.24f, 0.2f); Clamp(w.S, V(x, ground + 0.9f, nz * w.C.Oz), nz, r, off); w.S.End(); }
        }

        /// <summary>Band round the pipe with two ears screwed to the wall.</summary>
        private static void Clamp(DetailSink s, Vector3 wall, float nz, float r, float off)
        {
            DetailKit.Lathe(s, wall + V(0f, -0.015f, nz * off), Y, new[] { new Vector2(r, 0f), new Vector2(r + 0.0055f, 0f), new Vector2(r + 0.0055f, 0.03f), new Vector2(r, 0.03f) }, 12);
            for (int k = -1; k <= 1; k += 2)
            {
                DetailKit.Box(s, wall + V(k * (r + 0.022f), 0f, nz * 0.004f), V(0.05f, 0.03f, 0.008f), 0.001f, nz > 0f ? DetailKit.Faces.Back : DetailKit.Faces.Front);
                DetailKit.Bolt(s, wall + V(k * (r + 0.03f), 0f, nz * 0.008f), Z * nz, 0.008f, false);
            }
        }
    }
}

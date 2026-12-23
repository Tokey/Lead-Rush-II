using System;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// 12-23: door, gate and window openings of the buildings (lintels, frames, sills, thresholds, shutters, sliding gate rails, torn hinges,
    /// casements, glass left in the frames) and what makes a wall of them: plinth, brick piers, cornice, tie plates, loose render.
    /// All of it is drawn in the metres of the wall line and names the wall that holds it, so it goes when the wall opens.
    /// Limits: 0.15 to 2.2 m over the floor nothing stands more than 6 cm out of a face or 3 cm into an opening.
    /// </summary>
    internal sealed partial class DetailOpenings : DetailFamily
    {
        public override string Id => "openings";
        public override int Budget => 154000;
        public override bool Takes(DetailHost h, DetailMap map) => h.Kind == HostKind.Wall && map.WallOf(h) != null;

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            var w = map.WallOf(h);
            s.AtWorld(w.ToWorld);
            foreach (var o in map.OpeningsOf(h)) if (o.Kind != OpeningKind.Gap) new Hole(o, map, s).Draw();
            new Side(h, w, map, s).Draw();
        }

        private enum Stuff { Brick, Block, Render }

        private static Stuff Of(DetailHost h) => h.Has("WT_Brick") ? Stuff.Brick : h.Has("WT_Block") ? Stuff.Block : Stuff.Render;
        /// <summary>Height of a course in the picture of the wall; its joints lie at whole multiples of this in the world.</summary>
        private static float Course(Stuff m) => m == Stuff.Brick ? 0.08f : 0.2f;
        /// <summary>Metres from y of the wall line up to the next joint.</summary>
        private static float ToJoint(DetailWall w, float y, float course)
        {
            float k = (w.ToWorld.GetColumn(3).y + y) / course;
            float p = (Mathf.Ceil(k - 0.001f) - k) * course;
            return Mathf.Max(0f, p);
        }

        /// <summary>Is a lamp or another thing fixed to the wall in this box (metres of the wall line)?</summary>
        private static bool Free(DetailMap map, DetailWall w, float x0, float y0, float z0, float x1, float y1, float z1)
        {
            Vector3 mid = w.World((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), half = new Vector3(x1 - x0, y1 - y0, z1 - z0) * 0.5f;
            Vector3 X = w.ToWorld.GetColumn(0), Y = w.ToWorld.GetColumn(1), Z = w.ToWorld.GetColumn(2);
            foreach (var h in map.Near(mid, half.magnitude))
            {
                if (h.Kind == HostKind.Wall || h.Kind == HostKind.Ground || h.Kind == HostKind.Berm) continue;
                Vector3 d = h.Centre - mid;
                float R(Vector3 a) => Mathf.Abs(Vector3.Dot(h.ToWorld.GetColumn(0), a)) * h.Size.x * 0.5f + Mathf.Abs(Vector3.Dot(h.ToWorld.GetColumn(1), a)) * h.Size.y * 0.5f + Mathf.Abs(Vector3.Dot(h.ToWorld.GetColumn(2), a)) * h.Size.z * 0.5f;
                if (Mathf.Abs(Vector3.Dot(d, X)) < half.x + R(X) && Mathf.Abs(Vector3.Dot(d, Y)) < half.y + R(Y) && Mathf.Abs(Vector3.Dot(d, Z)) < half.z + R(Z)) return false;
            }
            return true;
        }

        private static readonly Vector3 Right = new Vector3(1f, 0f, 0f), Up = new Vector3(0f, 1f, 0f), Out = new Vector3(0f, 0f, 1f);
    }
}

using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>The made things of the riverbed: the fallen footbridge and two vehicles the last flood left.</summary>
    public static partial class DesertLandBed
    {
        private static void Footbridge(Kit k, float z)
        {
            float cx = DesertPlan.WadiX(z), bed = DesertPlan.WadiY;
            float west = cx - 6.8f, east = cx + 6.6f;
            float yw = DesertPlan.GroundY(west, z), ye = DesertPlan.GroundY(east, z);
            // abutments of cast concrete on both banks
            foreach (var (x, y) in new[] { (west, yw), (east, ye) })
            {
                k.con.Box(new Vector3(x, y - 0.15f, z), new Vector3(1.0f, 0.9f, 2.4f), Quaternion.identity, 0.09f, 401 + (int)x, 0.08f);
                DesertLand.Box(k.home, new Vector3(x, y - 0.15f, z), new Vector3(1.0f, 0.9f, 2.4f), Quaternion.identity, SurfaceType.Concrete);
            }
            // a leaning pier holds what is left of the east span
            float px = cx + 3.3f, top = ye + 0.22f;
            k.con.Box(new Vector3(px, (bed - 0.3f + top) * 0.5f, z), new Vector3(0.55f, top - bed + 0.3f, 1.3f), Quaternion.identity, 0.08f, 405, 0.07f);
            DesertLand.Box(k.home, new Vector3(px, (bed - 0.3f + top) * 0.5f, z), new Vector3(0.55f, top - bed + 0.3f, 1.3f), Quaternion.identity, SurfaceType.Concrete);
            Span(k, new Vector3(east - 0.3f, ye + 0.3f, z), new Vector3(cx + 2.5f, top + 0.1f, z), 411);
            // the west span has dropped: one end on its abutment, one in the bed. It can be walked.
            Span(k, new Vector3(west + 0.35f, yw + 0.22f, z), new Vector3(cx - 1.7f, bed + 0.08f, z - 0.35f), 431);
            // gusset plates with their bolts where the beams meet the abutments and the pier, and rail ends torn and bent
            foreach (var (gx, gy) in new[] { (east - 0.45f, ye + 0.18f), (px, top), (west + 0.5f, yw + 0.1f) })
                foreach (float s in new[] { -0.76f, 0.76f })
                {
                    k.rust.Box(new Vector3(gx, gy, z + s), new Vector3(0.42f, 0.34f, 0.025f), Quaternion.Euler(0f, 0f, k.R(-12f, 12f)), 0.07f, (int)(gx * 7f));
                    for (int b = 0; b < 4; b++)
                    {
                        var at = new Vector3(gx + (b % 2 == 0 ? -0.13f : 0.13f), gy + (b < 2 ? -0.1f : 0.1f), z + s);
                        k.steel.Bar(at, at + new Vector3(0f, 0f, Mathf.Sign(s) * 0.045f), 0.028f, 6, true);
                    }
                }
            foreach (float s in new[] { -0.74f, 0.74f })
            {
                var end = new Vector3(cx + 2.5f, top + 1.1f, z + s);
                k.steel.Tube(new[] { end, end + new Vector3(-0.45f, -0.12f, s * 0.2f), end + new Vector3(-0.7f, -0.55f, s * 0.45f) }, 0.028f, 5, false);
                // the broken stubs of the main beams hang from the gap
                k.rust.Tube(new[] { new Vector3(cx + 2.55f, top, z + s), new Vector3(cx + 1.9f, top - 0.2f, z + s * 1.1f), new Vector3(cx + 1.5f, top - 0.85f, z + s * 1.25f) }, 0.06f, 4);
            }
            // torn steel and boards under the gap
            for (int i = 0; i < 9; i++)
            {
                var p = At(z + k.R(-2f, 2f), k.R(-0.8f, 2.2f), 0.05f);
                k.wood.Box(p, new Vector3(k.R(0.7f, 1.6f), 0.06f, 0.2f), Quaternion.Euler(k.R(-6f, 6f), k.R(0f, 180f), k.R(-6f, 6f)), 0.04f, 440 + i);
            }
            k.rust.Bar(At(z - 1.4f, -0.5f, 0.1f), At(z + 0.6f, 1.9f, 0.5f), 0.07f, 6);
            k.rust.Bar(At(z + 1.5f, -0.9f, 0.08f), At(z + 0.2f, 1.6f, 0.2f), 0.06f, 6);
        }

        /// <summary>Two steel beams, boards with gaps and a bent rail from one end to the other.</summary>
        private static void Span(Kit k, Vector3 from, Vector3 to, int seed)
        {
            Vector3 run = to - from;
            float len = run.magnitude;
            var q = Quaternion.LookRotation(run / len);
            foreach (float s in new[] { -0.68f, 0.68f })
            {
                // an I section: web and two flanges, with stiffeners
                k.rust.Box(from + run * 0.5f + q * new Vector3(s, -0.12f, 0f), new Vector3(0.035f, 0.22f, len), q);
                foreach (float fy in new[] { -0.005f, -0.235f })
                    k.rust.Box(from + run * 0.5f + q * new Vector3(s, fy, 0f), new Vector3(0.15f, 0.026f, len), q);
                for (float d = 0.6f; d < len; d += 1.2f) k.rust.Box(from + q * new Vector3(s, -0.12f, d), new Vector3(0.14f, 0.2f, 0.02f), q);
                // posts and two rails, bent where the fall caught them
                int posts = Mathf.Max(2, Mathf.RoundToInt(len / 1.1f));
                Vector3 lastTop = Vector3.zero, lastMid = Vector3.zero;
                for (int i = 0; i <= posts; i++)
                {
                    float bend = LandNoise.Hash(seed, i + (int)(s * 9f), 135);
                    Vector3 foot = from + run * (i / (float)posts) + q * new Vector3(s * 1.08f, 0f, 0f);
                    Vector3 head = foot + q * new Vector3(Mathf.Sign(s) * Mathf.Max(0f, bend - 0.55f) * 0.9f, 1.0f - Mathf.Max(0f, bend - 0.7f), 0f);
                    k.steel.Bar(foot - q * new Vector3(0f, 0.2f, 0f), head, 0.028f);
                    Vector3 mid = Vector3.Lerp(foot, head, 0.55f);
                    if (i > 0 && !(seed > 420 && s > 0f && i == 2)) { k.steel.Bar(lastTop, head, 0.024f); k.steel.Bar(lastMid, mid, 0.018f); }
                    lastTop = head; lastMid = mid;
                }
            }
            for (float d = 0.12f; d < len; d += 0.235f)
            {
                float lost = LandNoise.Hash(seed, (int)(d * 40f), 136);
                if (lost < 0.09f) continue;
                var turn = q * Quaternion.Euler(0f, (lost - 0.5f) * 7f, (lost - 0.5f) * 4f);
                var mid = from + q * new Vector3((lost - 0.5f) * 0.09f, 0.03f, d);
                if (lost < 0.24f)
                {
                    // split: two ragged ends that sag into the gap
                    float cut = (lost - 0.165f) * 5f;
                    foreach (float e in new[] { -1f, 1f })
                    {
                        float half = 0.775f + e * cut - 0.06f;
                        k.wood.Box(mid + turn * new Vector3(e * (0.775f - half * 0.5f), -0.035f, 0f), new Vector3(half, 0.055f, 0.19f), turn * Quaternion.Euler(0f, e * 3f, e * 7f), 0.09f, seed + (int)(d * 10f) + (int)e);
                    }
                }
                else k.wood.Box(mid, new Vector3(1.55f + (lost - 0.6f) * 0.25f, 0.06f, 0.2f), turn, 0.035f, seed + (int)(d * 10f));
            }
            DesertLand.Box(k.home, from + run * 0.5f + q * new Vector3(0f, -0.04f, 0f), new Vector3(1.55f, 0.2f, len), q, SurfaceType.Wood);
        }

        /// <summary>A side outline (along, up) given thickness across, the upper points drawn in.</summary>
        private static void Shell(LandMesh m, Vector3 at, Quaternion q, Vector2[] side, float half, float belt, float inset)
        {
            var l = new Vector3[side.Length]; var r = new Vector3[side.Length];
            Vector3 lc = Vector3.zero, rc = Vector3.zero;
            for (int i = 0; i < side.Length; i++)
            {
                float w = half - Mathf.Max(0f, side[i].y - belt) * inset;
                l[i] = at + q * new Vector3(-w, side[i].y, side[i].x);
                r[i] = at + q * new Vector3(w, side[i].y, side[i].x);
                lc += l[i]; rc += r[i];
            }
            lc /= side.Length; rc /= side.Length;
            // the outline runs anticlockwise seen from the right hand side (+x)
            for (int i = 0; i < side.Length; i++)
            {
                int j = (i + 1) % side.Length;
                m.Quad(l[i], r[i], r[j], l[j]);
                m.Tri(rc, r[j], r[i]);
                m.Tri(lc, l[i], l[j]);
            }
        }

        private static void Wheel(Kit k, Vector3 hub, Quaternion q, float radius, bool tyre)
        {
            Vector3 axle = q * Vector3.right;
            if (tyre) k.rubber.Tube(new[] { hub - axle * 0.14f, hub - axle * 0.09f, hub + axle * 0.09f, hub + axle * 0.14f }, radius, 14);
            k.rust.Tube(new[] { hub - axle * 0.16f, hub + axle * 0.16f }, radius * (tyre ? 0.55f : 0.62f), 10);
            k.steel.Tube(new[] { hub - axle * 0.2f, hub + axle * 0.2f }, radius * 0.18f, 6);
        }

        /// <summary>A burnt saloon the flood rolled onto its side of the bed: body with wheel arches, empty windows, open bonnet.</summary>
        private static void Car(Kit k, Vector3 at, float yaw, float roll)
        {
            var q = Quaternion.Euler(3f, yaw, roll);
            at.y -= 0.14f;
            Vector2[] body =
            {
                new Vector2(2.15f, 0.42f), new Vector2(2.18f, 0.72f), new Vector2(1.95f, 0.88f), new Vector2(0.95f, 0.98f), new Vector2(-1.15f, 1.02f),
                new Vector2(-2.05f, 0.96f), new Vector2(-2.18f, 0.7f), new Vector2(-2.12f, 0.4f), new Vector2(-1.75f, 0.34f), new Vector2(-1.62f, 0.66f),
                new Vector2(-1.3f, 0.74f), new Vector2(-0.98f, 0.64f), new Vector2(-0.86f, 0.32f), new Vector2(0.86f, 0.32f), new Vector2(0.98f, 0.64f),
                new Vector2(1.32f, 0.74f), new Vector2(1.64f, 0.64f), new Vector2(1.78f, 0.36f),
            };
            Shell(k.rust, at, q, body, 0.86f, 0.75f, 0.1f);
            Vector3 P(float x, float y, float z) => at + q * new Vector3(x, y, z);
            foreach (float s in new[] { -0.78f, 0.78f })
            {
                k.burnt.Bar(P(s, 0.95f, 0.98f), P(s * 0.86f, 1.46f, 0.35f), 0.045f);
                k.burnt.Bar(P(s, 0.98f, -0.1f), P(s * 0.86f, 1.5f, -0.14f), 0.045f);
                k.burnt.Bar(P(s, 0.98f, -1.28f), P(s * 0.86f, 1.44f, -0.82f), 0.07f);
                k.burnt.Bar(P(s * 0.86f, 1.46f, 0.35f), P(s * 0.86f, 1.44f, -0.82f), 0.045f);
                k.burnt.Box(P(s * 1.08f, 0.62f, 0.45f), new Vector3(0.05f, 0.52f, 1.0f), q);
                Wheel(k, P(s * 1.02f, 0.34f, 1.32f), q, 0.34f, s > 0f);
                Wheel(k, P(s * 1.02f, 0.34f, -1.3f), q, 0.34f, true);
            }
            k.burnt.Box(P(0f, 1.49f, -0.24f), new Vector3(1.38f, 0.07f, 1.18f), q * Quaternion.Euler(2f, 0f, 1.5f), 0.09f, 451, 0.02f);
            k.rust.Box(P(0f, 1.34f, 1.42f), new Vector3(1.55f, 0.05f, 1.0f), q * Quaternion.Euler(-38f, 0f, 0f), 0.07f, 452);
            k.steel.Box(P(0f, 0.9f, 1.45f), new Vector3(0.9f, 0.3f, 0.7f), q, 0.12f, 453, 0.06f);
            foreach (float z in new[] { 2.24f, -2.24f }) k.steel.Bar(P(-0.8f, 0.5f, z), P(0.8f, 0.47f, z), 0.07f, 6);
            DesertLand.Box(k.home, P(0f, 0.66f, 0f), new Vector3(1.75f, 0.72f, 4.35f), q, SurfaceType.Metal);
            DesertLand.Box(k.home, P(0f, 1.26f, -0.25f), new Vector3(1.55f, 0.48f, 1.6f), q, SurfaceType.Metal);
            Scree(k, at, 2.8f, 20, 0.06f, 0.24f);
        }

        /// <summary>A small truck, nose in the gravel: cab with empty windows, a drop side bed and its bows.</summary>
        private static void Truck(Kit k, Vector3 at, float yaw, float roll)
        {
            var q = Quaternion.Euler(-3f, yaw, roll);
            at.y -= 0.18f;
            Vector3 P(float x, float y, float z) => at + q * new Vector3(x, y, z);
            Vector2[] front =
            {
                new Vector2(2.75f, 0.55f), new Vector2(2.78f, 1.25f), new Vector2(2.55f, 1.4f), new Vector2(0.75f, 1.45f), new Vector2(0.75f, 0.55f),
                new Vector2(1.3f, 0.55f), new Vector2(1.45f, 0.95f), new Vector2(2.2f, 0.95f), new Vector2(2.35f, 0.55f),
            };
            Shell(k.rust, at, q, front, 1.0f, 1.2f, 0.1f);
            foreach (float s in new[] { -0.92f, 0.92f })
            {
                k.rust.Bar(P(s, 1.4f, 2.05f), P(s * 0.9f, 2.25f, 1.82f), 0.06f);
                k.rust.Bar(P(s, 1.4f, 0.82f), P(s * 0.9f, 2.27f, 0.84f), 0.08f);
                k.rust.Box(P(s * 1.02f, 0.95f, -1.15f), new Vector3(0.08f, s > 0f ? 0.55f : 0.34f, 3.4f), q, 0.05f, 461);
                k.steel.Box(P(s * 0.5f, 0.55f, -0.2f), new Vector3(0.14f, 0.2f, 5.3f), q);
                // stakes and rails of the drop side, one board hanging
                for (float z = -2.8f; z < 0.5f; z += 0.8f)
                    k.steel.Box(P(s * 1.08f, 0.95f, z), new Vector3(0.05f, s > 0f ? 0.66f : 0.45f, 0.09f), q);
                k.steel.Box(P(s * 1.07f, s > 0f ? 1.24f : 1.13f, -1.15f), new Vector3(0.05f, 0.06f, 3.45f), q);
                k.wood.Box(P(s * 1.14f, s > 0f ? 0.86f : 0.72f, s > 0f ? -1.9f : -0.6f), new Vector3(0.04f, 0.17f, 1.5f), q * Quaternion.Euler(s * 13f, 0f, 0f), 0.03f, 465 + (int)s);
                k.rust.Box(P(s * 1.06f, 1.08f, 1.45f), new Vector3(0.05f, 0.62f, 1.0f), q, 0.04f, 467 + (int)s);
                Wheel(k, P(s * 1.08f, 0.5f, 1.85f), q, 0.5f, true);
                Wheel(k, P(s * 1.08f, 0.5f, -1.65f), q, 0.5f, s < 0f);
            }
            k.rust.Box(P(0f, 2.3f, 1.35f), new Vector3(1.85f, 0.09f, 1.15f), q * Quaternion.Euler(3f, 0f, -2f), 0.08f, 462, 0.03f);
            k.wood.Box(P(0f, 0.74f, -1.15f), new Vector3(2.04f, 0.1f, 3.4f), q, 0.04f, 463);
            k.rust.Box(P(0f, 0.98f, 0.5f), new Vector3(2.04f, 0.56f, 0.08f), q, 0.04f, 464);
            foreach (float z in new[] { -0.2f, -1.3f, -2.5f })
                k.steel.Tube(new[] { P(-0.98f, 1.2f, z), P(-0.9f, 2.0f, z), P(-0.3f, 2.3f, z + 0.05f), P(0.4f, 2.2f, z - 0.04f), P(0.96f, 1.6f, z + 0.1f) }, 0.028f, 5, false);
            for (int i = 0; i < 4; i++)
                k.wood.Box(P(-0.55f + (i % 2) * 0.9f, 1.02f, -0.3f - i * 0.6f), new Vector3(0.6f, 0.45f, 0.5f), q * Quaternion.Euler(0f, i * 23f, i == 3 ? 24f : 0f), 0.04f, 470 + i, 0.02f);
            DesertLand.Box(k.home, P(0f, 1.1f, 1.75f), new Vector3(2.0f, 1.2f, 2.0f), q, SurfaceType.Metal);
            DesertLand.Box(k.home, P(0f, 0.85f, -1.15f), new Vector3(2.12f, 0.7f, 3.45f), q, SurfaceType.Metal);
            Scree(k, at, 3.2f, 22, 0.06f, 0.24f);
        }
    }
}

// The per-texel part of LR2GunSurface.Fill, ported line for line: how the inputs of LR2SurfLook.Compose are filled, how
// the height and the rounded edges become the normal, and the marks of the moving parts. When LR2GunSurface.cs changes,
// change this too (or give gun.py another file with --fill).
using System;
using UnityEngine;
using L = LR2.EditorTools.LR2SurfLook;

namespace LR2.EditorTools
{
    internal sealed class Marks
    {
        public byte gun; public bool lever, mag; public Vector3 pivot; public float radius, from, to, side, magTop;

        public void At(in Vector3 p, in Vector3 n, byte tag, out float arc, out float magRub)
        {
            arc = 0f; magRub = 0f;
            if (mag && tag == 2) magRub = Mathf.Clamp01(1f - (magTop - p.y) / 0.075f);
            if (!lever || tag == 1 || n.x * side < 0.7f) return;
            float deep = (p.x - pivot.x) * side;
            if (deep < -0.006f || deep > 0.0015f) return;
            float dy = p.y - pivot.y, dz = p.z - pivot.z;
            float r = Mathf.Sqrt(dy * dy + dz * dz), a = Mathf.Atan2(dy, dz);
            if (a < from - 0.05f || a > to + 0.05f) return;
            float ends = Mathf.Clamp01((a - from + 0.05f) / 0.08f) * Mathf.Clamp01((to + 0.05f - a) / 0.08f);
            float t1 = Mathf.Clamp01(1f - Mathf.Abs(r - radius) / 0.0009f), t2 = Mathf.Clamp01(1f - Mathf.Abs(r - radius) / 0.004f) * 0.22f;
            arc = Mathf.Max(t1, t2) * ends;
        }
    }

    internal static class Fill
    {
        public const float Wear = 1f;

        /// <summary>The look of texel (x, y) on triangle t.</summary>
        public static void Look(LR2SurfBake bake, int t, int x, int y, Vector3 muzzle, Vector3 port, Marks marks, out L.Out o)
        {
            float inv = 1f / bake.R, u = (x + 0.5f) * inv, v = (y + 0.5f) * inv;
            bake.At(t, u, v, out LR2SurfBake.Point q);
            var c = new L.In { p = q.p, n = q.ns, finish = bake.tris[t].finish, texel = bake.texel, wear = Wear };
            c.edge = bake.NearEdge(q.p, q.ng, out c.sharp, out c.corner);
            c.crease = bake.NearEdge(false, q.p, q.ng, out _, out _);
            bake.Occlusion(u, v, out c.near, out c.far);
            float dm = (q.p - muzzle).magnitude, dp = (q.p - port).magnitude;
            c.soot = Mathf.Max(Mathf.Clamp01(1f - dm / 0.085f), 0.6f * Mathf.Clamp01(1f - dp / 0.04f));
            marks.At(q.p, q.ng, bake.tris[t].tag, out c.arc, out c.magRub);
            c.gun = marks.gun;
            bake.Contact(q.p, q.ng, out c.outer, out c.proud);
            c.heat = Mathf.Clamp01(1f - dm / 0.13f);
            L.Compose(c, out o);
        }

        /// <summary>The normal in gun space, from the heights of the four texels around and the rounded edges.</summary>
        public static Vector3 Normal(LR2SurfBake bake, int t, int x, int y, float h, float hl, float hr, float hd, float hu, int nu, int nv)
        {
            float inv = 1f / bake.R;
            ref LR2SurfBake.Tri tr = ref bake.tris[t];
            bake.At(t, (x + 0.5f) * inv, (y + 0.5f) * inv, out LR2SurfBake.Point q);
            float su = nu > 0 ? (hr - hl) / (nu * inv) : 0f, sv = nv > 0 ? (hu - hd) / (nv * inv) : 0f;
            float a = Vector3.Dot(tr.pu, tr.pu), b = Vector3.Dot(tr.pu, tr.pv), d = Vector3.Dot(tr.pv, tr.pv);
            float det = a * d - b * b;
            Vector3 g = det > 1e-20f ? (tr.pu * (su * d - sv * b) + tr.pv * (sv * a - su * b)) / det : Vector3.zero;
            float gl = g.magnitude;
            if (gl > 1.6f) g *= 1.6f / gl;
            float bevel = Mathf.Max(0.00042f, 2.2f * bake.texel), fillet = Mathf.Max(0.00028f, 1.6f * bake.texel);
            Vector3 n = q.ns;
            float e = bake.NearEdge(true, q.p, q.ng, out Vector3 across, out float sharp);
            float round = bevel;
            if (sharp > 0f && e < bevel * 2.1f)
            {
                L.Story(q.p, bake.texel, out float story, out float along);
                round = Mathf.Max(bevel * (0.72f + 1.1f * LR2SurfNoise.Smooth(0.10f, 0.30f, story) + 0.25f * along), 2f * bake.texel);
            }
            if (sharp > 0f && e < round)
            {
                float f = 1f - e / round;
                n = Vector3.Slerp(n, (q.ng + across).normalized, f * f * (3f - 2f * f) * 0.9f);
            }
            else
            {
                e = bake.NearEdge(false, q.p, q.ng, out across, out sharp);
                if (sharp > 0f && e < fillet) { float f = 1f - e / fillet; n = Vector3.Slerp(n, (q.ng + across).normalized, f * f * 0.7f); }
            }
            return LR2SurfNoise.Unit(n - g);
        }
    }
}

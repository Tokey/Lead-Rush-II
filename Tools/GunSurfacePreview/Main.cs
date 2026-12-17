using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using LR2.EditorTools;
using L = LR2.EditorTools.LR2SurfLook;

// Preview of the gun surface look on a flat test plate with many edges. edge <finish> <wear> <out.ppm> [texel mm]
static class Program
{
    static float Box(float x, float y, float cx, float cy, float hx, float hy, float r)
    {
        float dx = MathF.Abs(x - cx) - hx + r, dy = MathF.Abs(y - cy) - hy + r;
        float o = MathF.Sqrt(MathF.Max(dx, 0) * MathF.Max(dx, 0) + MathF.Max(dy, 0) * MathF.Max(dy, 0));
        return o + MathF.Min(MathF.Max(dx, dy), 0f) - r;
    }
    static float Oct(float x, float y, float cx, float cy, float hx, float hy, float cut)
    {
        float dx = MathF.Abs(x - cx), dy = MathF.Abs(y - cy);
        float d = MathF.Max(dx - hx, dy - hy);
        float c = (dx + dy - (hx + hy - cut)) * 0.70710678f;
        return MathF.Max(d, c);
    }
    // distance in metres to the nearest outline; x along the plate (0..0.11), y across (0..0.06)
    static float Edge(float x, float y, out float sharp)
    {
        sharp = 1f;
        float d = MathF.Abs(Box(x, y, 0.055f, 0.030f, 0.052f, 0.027f, 0.002f));
        float o = MathF.Abs(Oct(x, y, 0.028f, 0.030f, 0.018f, 0.020f, 0.006f)); if (o < d) d = o;
        o = MathF.Abs(Box(x, y, 0.028f, 0.030f, 0.011f, 0.008f, 0.0025f)); if (o < d) d = o;                // window in the housing
        o = MathF.Abs(MathF.Sqrt((x - 0.062f) * (x - 0.062f) + (y - 0.012f) * (y - 0.012f)) - 0.0045f); if (o < d) d = o;   // hole
        o = MathF.Abs(Box(x, y, 0.066f, 0.044f, 0.012f, 0.003f, 0.003f)); if (o < d) d = o;                // slot
        for (int i = 0; i < 6; i++) { o = MathF.Abs(Box(x, y, 0.086f + i * 0.0036f, 0.030f, 0.0011f, 0.022f, 0.0002f)); if (o < d) { d = o; } }   // rail ribs
        return d;
    }
    static int Main(string[] a)
    {
        if (a[0] == "stats") { Stats.Run(); return 0; }
        byte finish = byte.Parse(a[0]); float wear = float.Parse(a[1]); string path = a[2];
        float tx = a.Length > 3 ? float.Parse(a[3]) * 0.001f : 0.00012f;
        int W = (int)(0.110f / tx), H = (int)(0.060f / tx);
        var o = new L.Out[W * H];
        var hist = new int[20];
        Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                float px = (x + 0.5f) * tx, py = (y + 0.5f) * tx;
                var c = new L.In { p = new Vector3(0.02f + py, 0.07f, 0.10f + px), n = new Vector3(0, 1, 0), finish = finish, texel = tx, wear = wear };
                c.edge = Edge(px, py, out c.sharp); c.crease = 0.02f; c.near = 0.02f; c.far = 0.12f;
                L.Compose(c, out o[y * W + x]);
            }
        });
        var img = new byte[W * H * 3];
        Vector3 Ld = new Vector3(-0.35f, 0.45f, 0.82f).normalized, V = new Vector3(0, 0, 1);
        Vector3 Hh = (Ld + V).normalized;
        Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x; ref L.Out q = ref o[i];
                float hl = o[y * W + Math.Max(x - 1, 0)].height, hr = o[y * W + Math.Min(x + 1, W - 1)].height;
                float hd = o[Math.Max(y - 1, 0) * W + x].height, hu = o[Math.Min(y + 1, H - 1) * W + x].height;
                Vector3 n = new Vector3(-(hr - hl) / (2 * tx), -(hu - hd) / (2 * tx), 1f).normalized;
                float nl = MathF.Max(0f, Vector3.Dot(n, Ld)), nh = MathF.Max(0f, Vector3.Dot(n, Hh));
                float rough = MathF.Max(0.04f, (1f - q.smooth) * (1f - q.smooth)), a2 = rough * rough;
                float dd = nh * nh * (a2 - 1f) + 1f; float D = a2 / (3.14159f * dd * dd);
                float spec = MathF.Min(D * 0.25f, 6f) * nl;
                float env = 0.22f + 0.55f * q.smooth * (0.6f + 0.4f * n.y + 0.3f * n.x);
                for (int k = 0; k < 3; k++)
                {
                    float alb = k == 0 ? q.r : k == 1 ? q.g : q.b;
                    float f0 = 0.04f + (alb - 0.04f) * q.metal;
                    float v = alb * (1f - q.metal) * (0.25f + 0.9f * nl) * q.ao + f0 * (env + spec);
                    v = v * 1.6f; v = v / (1f + v * 0.35f);
                    v = v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1f / 2.4f) - 0.055f;
                    img[i * 3 + k] = (byte)(Mathf.Clamp01(v) * 255f + 0.5f);
                }
            }
        });
        using (var f = File.Create(path))
        {
            var head = System.Text.Encoding.ASCII.GetBytes($"P6\n{W} {H}\n255\n");
            f.Write(head, 0, head.Length); f.Write(img, 0, img.Length);
        }
        return 0;
    }
}

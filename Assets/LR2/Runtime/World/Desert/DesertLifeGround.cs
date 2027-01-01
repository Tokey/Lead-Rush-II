using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Desert
{
    /// <summary>What lies on the sand itself: drifts against walls and things, oil stains, tyre and drag marks (decals).</summary>
    public static class DesertLifeGround
    {
        /// <summary>A bank of sand along a foot line: x along it, z out from it, crest at z 0, running out to nothing.</summary>
        public static LifeShape Drift(System.Random r, float len, float deep, float high)
        {
            const int A = 8, B = 4;
            var g = new Vector3[A + 1, B + 1];
            float ph = (float)r.NextDouble() * 7f;
            for (int i = 0; i <= A; i++)
                for (int j = 0; j <= B; j++)
                {
                    float u = i / (float)A, w = j / (float)B;
                    float end = Mathf.Pow(Mathf.Sin(Mathf.PI * u), 0.6f);
                    float z = -0.12f + (deep + 0.12f) * w * (0.55f + 0.45f * end) * (1f + 0.2f * Mathf.Sin(u * 9f + ph));
                    float y = high * end * Mathf.Pow(1f - w, 1.7f) * (1f + 0.22f * Mathf.Sin(u * 13f + ph * 2f)) - 0.02f * w;
                    g[i, j] = new Vector3((u - 0.5f) * len, y, z);
                }
            var s = new LifeShape();
            // smooth: the normal from the neighbours
            var n = new Vector3[A + 1, B + 1];
            for (int i = 0; i <= A; i++)
                for (int j = 0; j <= B; j++)
                {
                    Vector3 du = g[Mathf.Min(i + 1, A), j] - g[Mathf.Max(i - 1, 0), j], dw = g[i, Mathf.Min(j + 1, B)] - g[i, Mathf.Max(j - 1, 0)];
                    Vector3 c = Vector3.Cross(dw, du);
                    n[i, j] = c.sqrMagnitude < 1e-9f ? Vector3.up : (c.y < 0f ? -c : c).normalized;
                    s.V(g[i, j], n[i, j], new Vector2(g[i, j].x, g[i, j].z));
                }
            for (int i = 0; i < A; i++)
                for (int j = 0; j < B; j++)
                {
                    int a = i * (B + 1) + j, b = a + B + 1;
                    Face(s, a, b, b + 1); Face(s, a, b + 1, a + 1);
                }
            return s;
        }

        private static void Face(LifeShape s, int a, int b, int c)
        {
            Vector3 f = Vector3.Cross(s.v[b] - s.v[a], s.v[c] - s.v[a]);
            if (f.sqrMagnitude < 1e-12f) return;
            if (f.y < 0f) { s.t.Add(a); s.t.Add(c); s.t.Add(b); }
            else { s.t.Add(a); s.t.Add(b); s.t.Add(c); }
        }

        private static Material s_oil, s_tyre, s_drag;
        private static readonly System.Collections.Generic.List<Object> s_made = new System.Collections.Generic.List<Object>();

        public static void Forget()
        {
            if (Application.isPlaying) foreach (var o in s_made) if (o != null) Object.Destroy(o);
            s_made.Clear();
            s_oil = s_tyre = s_drag = null;
        }

        private delegate float Cover(float u, float v);

        private static Material Mark(string name, Color colour, float smooth, Cover cover)
        {
            var lib = FX.LR2FxLibrary.Instance;
            var from = lib != null ? lib.blastCrater : null;
            if (from == null) return null;
            const int S = 128;
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    Color c = colour;
                    c.a = Mathf.Clamp01(cover((x + 0.5f) / S, (y + 0.5f) / S));
                    px[y * S + x] = c;
                }
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true, false) { name = name, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px); t.Apply(true, false);
            var flat = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = name + " flat" };
            var f = new Color32[16];
            for (int i = 0; i < 16; i++) f[i] = new Color32(255, 128, 255, 128);
            flat.SetPixels32(f); flat.Apply(false, false);
            var m = new Material(from) { name = "M_DesertLife_" + name };
            m.SetTexture("_BaseColorMap", t);
            if (m.HasProperty("_NormalMap")) m.SetTexture("_NormalMap", flat);
            m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (Application.isPlaying) { t.hideFlags = flat.hideFlags = m.hideFlags = HideFlags.DontSave; }
            s_made.Add(t); s_made.Add(flat); s_made.Add(m);
            return m;
        }

        private static float Noise(float u, float v) => Mathf.PerlinNoise(u * 7f + 3.1f, v * 7f + 1.7f) * 0.65f + Mathf.PerlinNoise(u * 23f, v * 23f) * 0.35f;

        public static Material Oil => s_oil != null ? s_oil : s_oil = Mark("oil", new Color(0.085f, 0.055f, 0.030f), 0.3f, (u, v) =>
        {
            float d = new Vector2(u - 0.5f, v - 0.5f).magnitude * 2f;
            float blot = (0.62f - d + (Noise(u, v) - 0.5f) * 1.5f) * 4f;
            float spot = (Mathf.PerlinNoise(u * 17f, v * 17f) - 0.72f) * 8f * (1f - d);
            return Mathf.Max(blot, spot) * 0.92f;
        });

        public static Material Tyre => s_tyre != null ? s_tyre : s_tyre = Mark("tyre", new Color(0.19f, 0.14f, 0.095f), 0.08f, (u, v) =>
        {
            float a = Mathf.Abs(u - 0.19f), b = Mathf.Abs(u - 0.81f), d = Mathf.Min(a, b);
            float band = Mathf.Clamp01((0.11f - d) * 30f);
            float tread = Mathf.Repeat(v * 14f + d * 9f, 1f) < 0.55f ? 1f : 0.55f;
            float ends = Mathf.Clamp01(Mathf.Min(v, 1f - v) * 7f);
            return band * tread * ends * Mathf.Clamp01(Noise(u, v * 2f) * 2.2f - 0.55f) * 0.75f;
        });

        public static Material Drag => s_drag != null ? s_drag : s_drag = Mark("drag", new Color(0.17f, 0.11f, 0.075f), 0.12f, (u, v) =>
        {
            float x = (u - 0.5f) * 2f + (Mathf.PerlinNoise(v * 4f, 0.3f) - 0.5f) * 0.5f;
            float band = Mathf.Clamp01((0.55f - Mathf.Abs(x)) * 2.5f);
            float streak = Mathf.PerlinNoise(u * 22f, v * 2.5f);
            return band * (streak * 1.7f - 0.45f) * Mathf.Clamp01(Mathf.Min(v, 1f - v) * 5f);
        });

        public static void Decal(Transform home, Material m, Vector3 at, float yaw, float wide, float along)
        {
            if (m == null) return;
            var go = new GameObject("Mark");
            go.SetActive(false);     // it gets its material before it wakes: HDRP writes a line for each one without
            go.transform.SetParent(home, false);
            go.transform.SetPositionAndRotation(at + Vector3.up * 0.2f, Quaternion.Euler(90f, yaw, 0f));
            var dp = go.AddComponent<DecalProjector>();
            dp.material = m;
            dp.size = new Vector3(wide, along, 0.55f);
            dp.pivot = new Vector3(0f, 0f, 0.2f);
            dp.drawDistance = 60f;
            go.SetActive(true);
        }
    }
}

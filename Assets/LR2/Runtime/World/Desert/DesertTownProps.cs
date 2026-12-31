using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>Furniture, market goods, sandbags, washing, tanks and dishes.</summary>
    public static partial class TownBuild
    {
        private static float R(System.Random r, float a, float b) => TownKit.R(r, a, b);
        private static Quaternion Yaw(float y) => Quaternion.Euler(0f, y, 0f);

        public static void Table(TownKit k, System.Random rng, Vector3 at, float yaw, float w = 1.2f, float d = 0.7f, bool over = false)
        {
            // an overturned table lies on its long edge, the top towards the room
            var q = over ? Yaw(yaw) * Quaternion.Euler(-92f, 0f, 0f) : Yaw(yaw);
            Vector3 mid = over ? at + Vector3.up * (d * 0.5f) + Yaw(yaw) * new Vector3(0f, 0f, 0.76f) : at;
            Vector3 P(float x, float y, float z) => mid + q * new Vector3(x, y, z);
            for (int i = 0; i < 4; i++) k.Box(TM.Wood, P(0f, 0.76f, -d * 0.5f + d * (i + 0.5f) / 4f), q, new Vector3(w, 0.045f, d / 4f - 0.01f));
            for (int i = 0; i < 4; i++) k.Box(TM.Wood, P((i & 1) == 0 ? -w * 0.5f + 0.07f : w * 0.5f - 0.07f, 0.37f, (i & 2) == 0 ? -d * 0.5f + 0.07f : d * 0.5f - 0.07f), q, new Vector3(0.065f, 0.74f, 0.065f));
            k.Box(TM.Wood, P(0f, 0.7f, -d * 0.5f + 0.07f), q, new Vector3(w - 0.2f, 0.08f, 0.025f));
            k.Box(TM.Wood, P(0f, 0.7f, d * 0.5f - 0.07f), q, new Vector3(w - 0.2f, 0.08f, 0.025f));
            if (over) { k.Col("TownTable", at + Vector3.up * (d * 0.5f), new Vector3(w, d, 0.12f), SurfaceType.Wood, Yaw(yaw)); return; }
            k.Col("TownTable", at + Vector3.up * 0.39f, new Vector3(w, 0.78f, d), SurfaceType.Wood, Yaw(yaw));
            bool was = k.Small; k.Small = true;
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = P(R(rng, -w * 0.4f, w * 0.4f), 0.785f, R(rng, -d * 0.35f, d * 0.35f));
                if (rng.Next(2) == 0) k.Lathe(TM.Pottery, p, Quaternion.identity, 8, 0.04f, 0f, 0.075f, 0.06f, 0.05f, 0.13f, 0.06f, 0.16f);
                else k.Lathe(TM.Iron, p, Quaternion.identity, 8, 0.07f, 0f, 0.13f, 0.03f, 0.135f, 0.035f);
            }
            k.Small = was;
        }

        public static void Stool(TownKit k, Vector3 at, float yaw, bool down = false)
        {
            var q = down ? Yaw(yaw) * Quaternion.Euler(90f, 0f, 0f) : Yaw(yaw);
            Vector3 c = down ? at + Vector3.up * 0.2f - q * Vector3.up * 0.22f : at;
            Vector3 P(float x, float y, float z) => c + q * new Vector3(x, y, z);
            k.Box(TM.Wood, P(0f, 0.43f, 0f), q, new Vector3(0.4f, 0.05f, 0.4f));
            for (int i = 0; i < 4; i++) k.Rod(TM.Wood, P((i & 1) == 0 ? -0.15f : 0.15f, 0.41f, (i & 2) == 0 ? -0.15f : 0.15f), P((i & 1) == 0 ? -0.18f : 0.18f, 0f, (i & 2) == 0 ? -0.18f : 0.18f), 0.022f, 5);
        }

        public static void Shelf(TownKit k, System.Random rng, Vector3 at, float yaw, float w = 1.3f)
        {
            var q = Yaw(yaw);
            foreach (float x in new[] { -w * 0.5f, w * 0.5f }) k.Box(TM.Wood, at + q * new Vector3(x, 0.9f, 0f), q, new Vector3(0.05f, 1.8f, 0.36f));
            k.Box(TM.Wood, at + q * new Vector3(0f, 0.9f, -0.17f), q, new Vector3(w, 1.8f, 0.02f));
            k.Col("TownShelf", at + Vector3.up * 0.9f, new Vector3(w + 0.05f, 1.8f, 0.38f), SurfaceType.Wood, q);
            bool was = k.Small;
            for (int i = 0; i < 4; i++)
            {
                float y = 0.22f + i * 0.48f;
                k.Small = was;
                k.Box(TM.Wood, at + q * new Vector3(0f, y, 0f), q, new Vector3(w, 0.035f, 0.36f));
                k.Small = true;
                for (float x = -w * 0.5f + 0.14f; x < w * 0.5f - 0.1f; x += R(rng, 0.19f, 0.3f))
                {
                    Vector3 p = at + q * new Vector3(x, y + 0.018f, R(rng, -0.05f, 0.07f));
                    int kind = rng.Next(5);
                    float s = R(rng, 0.8f, 1.2f);
                    if (kind == 0) Jar(k, p, 0.24f * s, rng.Next(2) == 0 ? TM.Pottery : TM.Straw);
                    else if (kind == 1) k.Box(TM.Sack, p + Vector3.up * 0.09f * s, q * Yaw(R(rng, -20f, 20f)), new Vector3(0.14f, 0.18f, 0.11f) * s);
                    else if (kind == 2) k.Lathe(TM.Rust, p, Quaternion.identity, 8, 0.06f, 0f, 0.06f, 0.15f * s, 0.02f, 0.16f * s);
                    else if (kind == 3) k.Lathe(TM.Iron, p, Quaternion.identity, 8, 0.05f, 0f, 0.11f, 0.05f, 0.12f, 0.06f);
                }
            }
            k.Small = was;
        }

        /// <summary>A belly jar of clay or a basket-wrapped one.</summary>
        public static void Jar(TownKit k, Vector3 at, float h, TM m)
        {
            // no two alike: wide or narrow, some of dirty clay; every fifth is broken off at the shoulder with its shards beside it
            int pick = Mathf.Abs(Mathf.RoundToInt(at.x * 37f + at.z * 53f + h * 100f));
            float w = 0.82f + (pick % 7) * 0.055f;
            if (m == TM.Pottery && pick % 3 == 1) m = TM.Dirty;
            if (pick % 5 == 2)
            {
                k.Lathe(m, at, Quaternion.identity, h > 0.5f ? 16 : 10, h * 0.18f * w, 0f, h * 0.36f * w, h * 0.22f, h * 0.4f * w, h * 0.48f, h * 0.34f * w, h * 0.62f, h * 0.3f * w, h * 0.55f);
                for (int i = 0; i < 4; i++)
                    k.Box(m, at + new Vector3(Mathf.Cos(i * 1.9f + pick) * h * 0.55f, 0.02f, Mathf.Sin(i * 1.9f + pick) * h * 0.55f), new Vector3(h * 0.22f, h * 0.03f, h * 0.14f), pick + i * 70f);
                return;
            }
            k.Lathe(m, at, Quaternion.identity, h > 0.5f ? 16 : 10, h * 0.18f * w, 0f, h * 0.36f * w, h * 0.22f, h * 0.4f * w, h * 0.48f, h * 0.3f * w, h * 0.72f, h * 0.14f, h * 0.84f, h * 0.15f, h * 0.95f, h * 0.2f, h, h * 0.12f, h * 0.99f, h * 0.1f, h * 0.86f);
        }

        public static void Sacks(TownKit k, System.Random rng, Vector3 at, int count)
        {
            bool was = k.Small; k.Small = true;
            for (int i = 0; i < count; i++)
            {
                bool up = i >= 4;
                Vector3 p = at + new Vector3((i % 2) * 0.42f - 0.2f + R(rng, -0.05f, 0.05f), up ? 0.55f : 0.2f, ((i / 2) % 2) * 0.38f - 0.18f);
                if (up) p.x = at.x + R(rng, -0.1f, 0.1f);
                var q = Yaw(R(rng, -35f, 35f)) * Quaternion.Euler(R(rng, -8f, 8f), 0f, R(rng, -8f, 8f));
                k.Blob(TM.Sack, p, q, new Vector3(0.44f, up ? 0.3f : 0.46f, 0.4f), rng, 9, 6, 0.07f, 0.7f);
                if (!up) k.Lathe(TM.Sack, p + q * new Vector3(0f, 0.2f, 0f), q, 7, 0.1f, 0f, 0.035f, 0.07f, 0.08f, 0.13f);
            }
            k.Small = was;
        }

        public static void Rug(TownKit k, Vector3 at, float yaw, float w, float d, TM main, TM edge)
        {
            var q = Yaw(yaw);
            k.Box(edge, at + Vector3.up * 0.026f, q, new Vector3(w, 0.012f, d), 1);
            k.Box(main, at + Vector3.up * 0.031f, q, new Vector3(w - 0.3f, 0.012f, d - 0.3f), 1);
            k.Box(TM.ClothCream, at + Vector3.up * 0.036f, q * Yaw(45f), new Vector3(Mathf.Min(w, d) * 0.3f, 0.012f, Mathf.Min(w, d) * 0.3f), 1);
            for (float x = -w * 0.5f + 0.05f; x < w * 0.5f; x += 0.09f)
                foreach (float z in new[] { -d * 0.5f - 0.05f, d * 0.5f + 0.05f }) k.Box(TM.ClothCream, at + q * new Vector3(x, 0.028f, z), q, new Vector3(0.018f, 0.006f, 0.1f), 1);
        }

        public static void Mattress(TownKit k, System.Random rng, Vector3 at, float yaw)
        {
            var q = Yaw(yaw);
            k.Blob(TM.Sack, at + Vector3.up * 0.1f, q, new Vector3(1.0f, 0.22f, 1.95f), rng, 12, 5, 0.03f, 0.35f);
            k.Blob(TM.ClothRed, at + q * new Vector3(0.04f, 0.2f, -0.3f), q * Yaw(R(rng, -9f, 9f)), new Vector3(1.04f, 0.1f, 1.15f), rng, 12, 4, 0.09f, 0.4f);
            k.Blob(TM.ClothCream, at + q * new Vector3(0f, 0.25f, 0.72f), q, new Vector3(0.62f, 0.14f, 0.34f), rng, 10, 5, 0.06f, 0.6f);
        }

        public static void Stove(TownKit k, Vector3 at, float yaw, float pipe)
        {
            var q = Yaw(yaw);
            for (int i = 0; i < 4; i++) k.Box(TM.Iron, at + q * new Vector3((i & 1) == 0 ? -0.22f : 0.22f, 0.09f, (i & 2) == 0 ? -0.16f : 0.16f), q, new Vector3(0.05f, 0.18f, 0.05f));
            k.Box(TM.Rust, at + Vector3.up * 0.46f, q, new Vector3(0.62f, 0.56f, 0.46f));
            k.Box(TM.Iron, at + Vector3.up * 0.76f, q, new Vector3(0.7f, 0.05f, 0.54f));
            k.Box(TM.Black, at + q * new Vector3(0f, 0.45f, 0.232f), q, new Vector3(0.3f, 0.24f, 0.015f));
            k.Rod(TM.Iron, at + q * new Vector3(-0.17f, 0.75f, -0.1f), at + q * new Vector3(-0.17f, pipe, -0.1f), 0.065f, 8);
            k.Lathe(TM.Rust, at + q * new Vector3(0.12f, 0.79f, 0.04f), Quaternion.identity, 10, 0.09f, 0f, 0.13f, 0.06f, 0.11f, 0.16f, 0.04f, 0.2f);
            k.Col("TownStove", at + Vector3.up * 0.4f, new Vector3(0.66f, 0.8f, 0.5f), SurfaceType.Metal, q);
        }

        /// <summary>A wall of filled bags as a fighting place.</summary>
        public static void Sandbags(TownKit k, System.Random rng, Vector3 at, float yaw, float length = 2.2f, int courses = 5)
        {
            var q = Yaw(yaw);
            at.y = DesertPlan.GroundY(at.x, at.z) - 0.05f;
            const float Long = 0.56f, High = 0.205f;
            for (int c = 0; c < courses; c++)
            {
                int n = Mathf.RoundToInt(length / Long) - (c & 1);
                for (int i = 0; i < n; i++)
                {
                    float x = -n * Long * 0.5f + Long * (i + 0.5f);
                    Vector3 p = at + q * new Vector3(x + R(rng, -0.04f, 0.04f), High * (c + 0.5f), R(rng, -0.035f, 0.035f));
                    k.Blob(TM.Sack, p, q * Quaternion.Euler(R(rng, -4f, 4f), R(rng, -7f, 7f), R(rng, -4f, 4f)), new Vector3(Long * 1.06f, High * 1.3f, 0.41f), rng, 10, 5, 0.09f, 0.72f);
                }
            }
            k.Col("TownSandbags", at + Vector3.up * (High * courses * 0.5f), new Vector3(length, High * courses, 0.36f), SurfaceType.Dirt, q);
        }

        public static void Basket(TownKit k, System.Random rng, Vector3 at, float r, TM fill)
        {
            k.Lathe(TM.Straw, at, Quaternion.identity, 10, r * 0.7f, 0f, r * 0.95f, r * 0.4f, r, r * 0.75f, r * 1.07f, r * 0.8f, r * 0.93f, r * 0.82f);
            for (float h = 0.18f; h < 0.7f; h += 0.2f) k.Lathe(TM.Sack, at, Quaternion.identity, 10, r * (0.84f + h * 0.22f), r * h, r * (0.9f + h * 0.2f), r * (h + 0.03f), r * (0.86f + h * 0.22f), r * (h + 0.06f));
            Heap(k, rng, at + Vector3.up * (r * 0.68f), r * 0.85f, fill, 14);
        }

        public static void Heap(TownKit k, System.Random rng, Vector3 at, float r, TM fill, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float a = R(rng, 0f, 6.3f), d = Mathf.Sqrt(R(rng, 0f, 1f));
                Vector3 p = at + new Vector3(Mathf.Cos(a) * d * r, (1f - d) * 0.09f + R(rng, 0f, 0.025f), Mathf.Sin(a) * d * r);
                k.Blob(fill, p, Yaw(R(rng, 0f, 90f)), Vector3.one * R(rng, 0.075f, 0.1f), null, 5, 3);
            }
        }

        public static void FruitCrate(TownKit k, System.Random rng, Vector3 at, Quaternion q, TM fill)
        {
            Vector3 P(float x, float y, float z) => at + q * new Vector3(x, y, z);
            k.Box(TM.Wood, P(0f, 0.015f, 0f), q, new Vector3(0.56f, 0.03f, 0.4f));
            foreach (float y in new[] { 0.07f, 0.17f })
            {
                k.Box(TM.Wood, P(0f, y, -0.19f), q, new Vector3(0.56f, 0.07f, 0.018f));
                k.Box(TM.Wood, P(0f, y, 0.19f), q, new Vector3(0.56f, 0.07f, 0.018f));
                k.Box(TM.Wood, P(-0.27f, y, 0f), q, new Vector3(0.018f, 0.07f, 0.38f));
                k.Box(TM.Wood, P(0.27f, y, 0f), q, new Vector3(0.018f, 0.07f, 0.38f));
            }
            for (int i = 0; i < 4; i++) k.Box(TM.Wood, P((i & 1) == 0 ? -0.265f : 0.265f, 0.11f, (i & 2) == 0 ? -0.185f : 0.185f), q, new Vector3(0.035f, 0.22f, 0.035f));
            for (int x = 0; x < 6; x++)
                for (int z = 0; z < 4; z++)
                    k.Blob(fill, P(-0.215f + x * 0.086f + R(rng, -0.012f, 0.012f), 0.17f + R(rng, 0f, 0.035f), -0.135f + z * 0.09f), q, Vector3.one * R(rng, 0.08f, 0.096f), null, 5, 3);
        }

        /// <summary>Cloth with a sag, a ragged lower side and tears.</summary>
        public static Mesh ClothMesh(System.Random rng, float w, float d, float sag, float tear)
        {
            const int NX = 14, NZ = 8;
            var v = new Vector3[(NX + 1) * (NZ + 1)];
            var uv = new Vector2[v.Length];
            var t = new List<int>();
            float ph = R(rng, 0f, 6f);
            for (int z = 0; z <= NZ; z++)
                for (int x = 0; x <= NX; x++)
                {
                    float fx = x / (float)NX, fz = z / (float)NZ;
                    float y = -Mathf.Sin(fx * Mathf.PI) * sag - Mathf.Sin(fz * Mathf.PI) * sag * 0.4f + Mathf.Sin(fx * 21f + ph) * 0.025f * Mathf.Sin(fz * Mathf.PI);
                    float pz = (fz - 0.5f) * d;
                    if (z == 0) pz -= (x % 2 == 0 ? 0.02f : 0.11f) + R(rng, 0f, 0.05f);
                    int i = z * (NX + 1) + x;
                    v[i] = new Vector3((fx - 0.5f) * w, y, pz);
                    uv[i] = new Vector2(0.06f + fx * 0.88f, 0.06f + fz * 0.88f);
                }
            for (int z = 0; z < NZ; z++)
                for (int x = 0; x < NX; x++)
                {
                    bool edge = z == 0 || x == 0 || x == NX - 1;
                    if (rng.NextDouble() < tear * (edge ? 2.5f : 0.6f)) continue;
                    int i0 = z * (NX + 1) + x, i1 = i0 + 1, i2 = i0 + NX + 1, i3 = i2 + 1;
                    t.Add(i0); t.Add(i2); t.Add(i1);
                    t.Add(i1); t.Add(i2); t.Add(i3);
                }
            var m = new Mesh { name = "town cloth" };
            m.vertices = v; m.uv = uv; m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>A still cloth goes into the merged meshes; a <paramref name="moving"/> one gets its own object.</summary>
        public static Transform Cloth(TownKit k, System.Random rng, Vector3 at, float yaw, float w, float d, float sag, TM m, float tear = 0.05f, float pitch = 0f, bool moving = false)
        {
            if (!moving)
            {
                var still = ClothMesh(rng, w, d, sag, tear);
                k.Mesh(m, still.vertices, still.normals, still.triangles, Matrix4x4.TRS(at, Yaw(yaw) * Quaternion.Euler(pitch, 0f, 0f), Vector3.one), still.uv);
                return null;
            }
            var go = new GameObject("TownCloth");
            go.transform.SetParent(k.Home, false);
            go.transform.SetPositionAndRotation(at, Yaw(yaw) * Quaternion.Euler(pitch, 0f, 0f));
            go.AddComponent<MeshFilter>().sharedMesh = ClothMesh(rng, w, d, sag, tear);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = TownMats.Get(m);
            r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            k.Renderers++;
            return go.transform;
        }

        /// <summary>A line with washing, both faces, in the merged meshes.</summary>
        public static void Laundry(TownKit k, System.Random rng, Vector3 a, Vector3 b)
        {
            k.Wire(TM.Iron, a, b, 0.18f, 0.006f);
            Vector3 along = (b - a); along.y = 0f; float len = along.magnitude; along /= len;
            Vector3 n = Vector3.Cross(along, Vector3.up);
            TM[] cl = { TM.ClothCream, TM.ClothRed, TM.ClothIndigo, TM.ClothOchre, TM.ClothCream };
            for (float u = 0.5f; u < len - 0.8f;)
            {
                float w = R(rng, 0.25f, 0.55f), h = R(rng, 0.3f, 0.62f), f = (u + w * 0.5f) / len;
                TM m = cl[rng.Next(cl.Length)];
                float y = Mathf.Lerp(a.y, b.y, f) - 0.18f * 4f * f * (1f - f);
                float blow = R(rng, 0.05f, 0.25f);
                // folds that grow towards the hem, the wet lower corners pulled in
                const int N = 6, M = 3;
                float phase = R(rng, 0f, 6f), deep = R(rng, 0.03f, 0.07f);
                Vector3 G(int x, int row)
                {
                    float fx = x / (float)N, fy = row / (float)M;
                    Vector3 p = a + along * (u + w * (0.5f + (fx - 0.5f) * (1f - 0.18f * fy * fy)));
                    p.y = y - h * fy * (1f + 0.07f * Mathf.Sin(fx * 7f + phase));
                    return p + n * (blow * fy * fy + Mathf.Sin(fx * 9f + phase + fy) * deep * (0.3f + fy));
                }
                for (int x = 0; x < N; x++)
                    for (int row = 0; row < M; row++)
                    {
                        Vector3 p0 = G(x, row), p1 = G(x + 1, row), p2 = G(x + 1, row + 1), p3 = G(x, row + 1);
                        Vector3 face = Vector3.Cross(p1 - p0, p3 - p0).normalized;
                        if (Vector3.Dot(face, n) < 0f) face = -face;
                        k.Quad(m, p0, p1, p2, p3, face);
                        k.Quad(m, p0 - n * 0.004f, p1 - n * 0.004f, p2 - n * 0.004f, p3 - n * 0.004f, -face);
                    }
                u += w + R(rng, 0.2f, 0.7f);
            }
        }

        public static void Dish(TownKit k, Vector3 at, float yaw, float r)
        {
            var q = Yaw(yaw) * Quaternion.Euler(58f, 0f, 0f);
            Vector3 c = at + Vector3.up * 0.55f;
            k.Rod(TM.Iron, at, c, 0.028f, 6);
            k.Lathe(TM.Tin, c, q, 14, 0.03f, 0f, r * 0.55f, r * 0.07f, r * 0.85f, r * 0.17f, r, r * 0.27f, r * 0.96f, r * 0.29f, r * 0.55f, r * 0.11f, 0.02f, r * 0.04f);
            Vector3 eye = c + q * new Vector3(0f, r * 0.9f, 0f);
            k.Rod(TM.Iron, c + q * new Vector3(r * 0.9f, r * 0.25f, 0f), eye, 0.009f, 4);
            k.Box(TM.Iron, eye, q, new Vector3(0.05f, 0.09f, 0.05f));
        }

        public static void WaterTank(TownKit k, Vector3 at, float r, float h)
        {
            for (int i = 0; i < 4; i++) k.Box(TM.Rust, at + new Vector3((i & 1) == 0 ? -r * 0.65f : r * 0.65f, 0.17f, (i & 2) == 0 ? -r * 0.65f : r * 0.65f), new Vector3(0.07f, 0.34f, 0.07f));
            Vector3 b = at + Vector3.up * 0.34f;
            k.Rod(TM.Tin, b, b + Vector3.up * h, r, 14);
            foreach (float f in new[] { 0.06f, 0.36f, 0.66f, 0.95f }) k.Lathe(TM.Rust, b, Quaternion.identity, 14, r + 0.004f, h * f - 0.03f, r + 0.025f, h * f, r + 0.004f, h * f + 0.03f);
            k.Lathe(TM.Rust, b + Vector3.up * h, Quaternion.identity, 14, r, 0f, r * 0.25f, 0.12f, r * 0.24f, 0.18f, 0.001f, 0.18f);
            k.Rod(TM.Iron, b + new Vector3(r, 0.1f, 0f), b + new Vector3(r + 0.18f, 0.1f, 0f), 0.025f, 6);
            k.Rod(TM.Iron, b + new Vector3(r + 0.16f, 0.1f, 0f), at + new Vector3(r + 0.16f, 0f, 0f), 0.022f, 6);
            k.Col("TownTank", at + Vector3.up * ((h + 0.34f) * 0.5f), new Vector3(r * 1.7f, h + 0.34f, r * 1.7f), SurfaceType.Metal);
        }
    }
}

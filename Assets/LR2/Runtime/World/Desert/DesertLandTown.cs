using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// The old quarters of the town behind the west edge of the field, shelled: mud brick houses with deep windows, broken parapets,
    /// roof beams, fallen walls and their heaps. Only seen.
    /// </summary>
    public static class DesertLandTown
    {
        private sealed class Kit
        {
            public readonly LandMesh[] wall = { new LandMesh(), new LandMesh() };
            public LandMesh dark = new LandMesh(), wood = new LandMesh(), cloth = new LandMesh(), steel = new LandMesh(), black = new LandMesh(), pale = new LandMesh(), rose = new LandMesh();
            public System.Random rng;
            public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        }

        /// <summary>Shapes the quarters (plain arithmetic, fit for a worker); what comes back makes the objects.</summary>
        public static System.Action<DesertContext, Transform> Shape(DesertContext seed)
        {
            var k = new Kit { rng = seed.Rng("land town") };
            // streets run north to south; every row stands a little further back
            for (float x = -59f; x > -122f; x -= 11.5f)
            {
                float z = -54f + k.R(0f, 4f);
                while (z < 54f)
                {
                    float w = k.R(4.6f, 8.8f), d = k.R(4.4f, 7.2f);
                    if (k.rng.NextDouble() < 0.86)
                    {
                        float high = k.rng.NextDouble() < (x < -80f ? 0.45 : 0.22) ? k.R(5.6f, 6.6f) : k.R(3f, 3.9f);
                        var at = new Vector3(x + k.R(-1.4f, 1.4f), 0f, z + w * 0.5f);
                        at.y = DesertPlan.GroundY(at.x, at.z) - 0.15f;
                        House(k, at, d, w, high, k.R(-4f, 4f), k.rng.NextDouble() < 0.34, x > -72f);
                    }
                    z += w + k.R(0.8f, 3.4f);
                }
            }
            // the broken wall of the quarter, close past the clip
            for (float z = -52f; z < 52f; z += 2.6f)
            {
                if (LandNoise.Value(z * 0.11f, 0f, 151) > 0.66f) continue;
                float x = -52.6f + LandNoise.Value(z * 0.07f, 3f, 152) * 1.6f, h = 0.7f + 2f * LandNoise.Value(z * 0.33f, 7f, 153);
                float gy = DesertPlan.GroundY(x, z);
                k.wall[0].Box(new Vector3(x, gy + h * 0.5f - 0.2f, z), new Vector3(0.46f, h, 2.64f), Quaternion.Euler(k.R(-2f, 2f), k.R(-3f, 3f), 0f), 0.2f, k.rng.Next(1, 9000), 0.07f);
                k.wall[1].Box(new Vector3(x, gy + h - 0.14f, z + k.R(-0.7f, 0.7f)), new Vector3(0.5f, k.R(0.2f, 0.5f), k.R(0.5f, 1.2f)), Quaternion.identity, 0.24f, k.rng.Next(1, 9000), 0.05f);
                if (h < 1.3f) Heap(k, new Vector3(x + 0.6f, gy, z), 1.2f, 9);
            }
            return (c, home) => Make(c, home, k);
        }

        private static void Make(DesertContext c, Transform home, Kit k)
        {
            k.wall[0].Make(c, home, "Town_Walls", DesertLandMats.Adobe(c, false), false, false);
            k.wall[1].Make(c, home, "Town_Plaster", DesertLandMats.Adobe(c, true), false, false);
            k.dark.Make(c, home, "Town_Dark", c.Mat(DesertMat.AdobeDark), false, false);
            k.black.Make(c, home, "Town_Inside", DesertLandMats.Black(c), false, false);
            k.pale.Make(c, home, "Town_Pale", DesertLandMats.AdobeTint(c, true), false, false);
            k.rose.Make(c, home, "Town_Rose", DesertLandMats.AdobeTint(c, false), false, false);
            k.wood.Make(c, home, "Town_Wood", c.Mat(DesertMat.Timber), false, false);
            k.cloth.Make(c, home, "Town_Cloth", c.Mat(DesertMat.ClothOchre), false, false);
            k.steel.Make(c, home, "Town_Steel", c.Mat(DesertMat.SteelRust), false, false);
        }

        private static void Heap(Kit k, Vector3 round, float reach, int many)
        {
            for (int i = 0; i < many; i++)
            {
                float x = round.x + k.R(-reach, reach), z = round.z + k.R(-reach, reach), s = k.R(0.1f, 0.42f);
                k.wall[i % 3 == 0 ? 1 : 0].Box(new Vector3(x, DesertPlan.GroundY(x, z) + s * 0.25f, z), new Vector3(s * 1.7f, s, s * 1.2f),
                    Quaternion.Euler(k.R(-30f, 30f), k.R(0f, 360f), k.R(-30f, 30f)), s * 0.4f, k.rng.Next(1, 9000));
            }
        }

        /// <summary>A ragged patch flat on a wall that faces <paramref name="out_"/>.</summary>
        private static void Blot(LandMesh m, Vector3 at, Vector3 out_, float size, int seed)
        {
            Vector3 right = Vector3.Cross(Vector3.up, out_).normalized;
            const int Points = 7;
            Vector3 P(int i)
            {
                float a = i * Mathf.PI * 2f / Points, r = size * (0.45f + 0.75f * LandNoise.Hash(seed, i % Points, 155));
                return at + right * (Mathf.Cos(a) * r) + Vector3.up * (Mathf.Sin(a) * r * 0.75f);
            }
            for (int i = 0; i < Points; i++)
            {
                Vector3 a = P(i), b = P(i + 1);
                if (Vector3.Dot(Vector3.Cross(a - at, b - at), out_) > 0f) m.Tri(at, a, b);
                else m.Tri(at, b, a);
            }
        }

        private static void House(Kit k, Vector3 at, float deep, float wide, float high, float yaw, bool ruined, bool near)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            int coat = k.rng.Next(5);
            var m = coat == 0 ? k.wall[0] : coat == 1 ? k.pale : coat == 2 ? k.rose : k.wall[1];
            Vector3 P(float x, float y, float z) => at + q * new Vector3(x, y, z);
            int storeys = high > 4.6f ? 2 : 1;
            const float Thick = 0.34f;
            // four walls: 0 faces east (the field), 1 north, 2 west, 3 south
            for (int side = 0; side < 4; side++)
            {
                bool across = side % 2 == 0;
                float len = across ? wide : deep - Thick * 2f, out_ = (across ? deep : wide) * 0.5f - Thick * 0.5f, s = side < 2 ? 1f : -1f;
                var turn = q * Quaternion.Euler(0f, across ? 0f : 90f, 0f);
                Vector3 M(float along, float y) => across ? P(out_ * s, y, along) : P(along, y, out_ * s);
                if (side == 2 || !near && !across)
                {
                    float up = ruined ? high * 0.45f : high;
                    m.Box(M(0f, up * 0.5f), new Vector3(Thick, up, len), turn, ruined ? 0.3f : 0.04f, k.rng.Next(1, 9000));
                    continue;
                }
                int bays = Mathf.Max(1, Mathf.FloorToInt(len / 2.4f));
                float bay = len / bays;
                float breach = ruined && (side < 2 || k.rng.NextDouble() < 0.3) ? k.R(-len * 0.3f, len * 0.3f) : 1000f;
                for (int b = 0; b < bays; b++)
                {
                    float mid = -len * 0.5f + bay * (b + 0.5f);
                    // how much of this bay still stands
                    float stands = high;
                    if (ruined) stands = Mathf.Clamp(high * (0.5f + 0.7f * LandNoise.Value(mid * 0.9f + side * 7f, at.z * 0.3f, 154)) - Mathf.Max(0f, 2.2f - Mathf.Abs(mid - breach)) * 1.1f, 0.35f, high);
                    bool door = side == 0 && b == bays / 2;
                    float win = k.R(0.75f, 1.15f), pier = (bay - win) * 0.5f;
                    for (int st = 0; st < storeys; st++)
                    {
                        float floor = st * 3.1f, ceil = st == storeys - 1 ? high : floor + 3.1f;
                        if (stands <= floor + 0.1f) break;
                        float sill = door && st == 0 ? 0f : floor + 1.05f, head = door && st == 0 ? 2.25f : floor + 2.2f;
                        bool open = k.rng.NextDouble() < 0.85 || door;
                        void Piece(float along, float y0, float y1, float span)
                        {
                            y1 = Mathf.Min(y1, stands);
                            if (y1 - y0 < 0.08f) return;
                            float rough = y1 >= stands - 0.01f && ruined ? 0.24f : 0f;
                            m.Box(M(along, (y0 + y1) * 0.5f), new Vector3(Thick, y1 - y0, span + 0.01f), turn, rough, k.rng.Next(1, 9000));
                        }
                        if (!open) { Piece(mid, floor, ceil, bay); continue; }
                        Piece(mid - bay * 0.5f + pier * 0.5f, floor, ceil, pier);
                        Piece(mid + bay * 0.5f - pier * 0.5f, floor, ceil, pier);
                        Piece(mid, floor, sill, win);
                        Piece(mid, head, ceil, win);
                        // the dark of the room a hand behind the reveal, and soot over some of them
                        if (stands > sill + 0.4f)
                        {
                            float hi = Mathf.Min(head, stands), inset = s * (Thick * 0.5f - 0.3f);
                            k.black.Box(M(mid, (sill + hi) * 0.5f) + turn * new Vector3(inset, 0f, 0f), new Vector3(0.02f, hi - sill, win + 0.02f), turn);
                            if (side != 2 && stands > head + 0.6f && k.rng.NextDouble() < 0.35)
                            {
                                Vector3 face = turn * new Vector3(s, 0f, 0f);
                                for (int i = 0; i < 4; i++)
                                    Blot(k.dark, M(mid + k.R(-0.2f, 0.2f), head + 0.12f + i * 0.2f) + turn * new Vector3(s * (Thick * 0.5f + 0.008f + i * 0.001f), 0f, 0f), face, 0.42f - i * 0.07f, k.rng.Next(1, 9000));
                            }
                        }
                        if (stands > head + 0.2f)
                        {
                            k.wood.Box(M(mid, head + 0.06f) + turn * new Vector3(s * 0.05f, 0f, 0f), new Vector3(Thick + 0.04f, 0.13f, win + 0.34f), turn);
                            // a shutter left hanging, now and then a cloth over the opening
                            if (near && k.rng.NextDouble() < 0.3)
                                k.wood.Box(M(mid - win * 0.62f * s, (sill + head) * 0.5f) + turn * new Vector3(s * (across ? 0.24f : 0.2f), 0f, 0f), new Vector3(0.05f, head - sill, win * 0.48f), turn * Quaternion.Euler(k.R(-12f, 12f), 0f, 0f));
                        }
                    }
                    if (door && k.rng.NextDouble() < 0.4 && stands > 2.7f && side == 0)
                        k.cloth.Box(P(out_ + 0.75f, 2.42f, mid), new Vector3(1.3f, 0.05f, bay * 0.9f), q * Quaternion.Euler(0f, 0f, -17f), 0.12f, k.rng.Next(1, 9000));
                    if (!ruined)
                    {
                        // the parapet, chipped
                        for (float part = -0.5f; part < 0.49f; part += 0.2f)
                            if (k.rng.NextDouble() < 0.6)
                            {
                                float up = k.R(0.06f, k.rng.NextDouble() < 0.2 ? 0.75f : 0.34f);
                                m.Box(M(mid + (part + 0.1f) * bay, high + up * 0.5f - 0.03f), new Vector3(Thick * 0.8f, up, bay * 0.2f * k.R(0.8f, 1.15f)), turn, 0.17f, k.rng.Next(1, 9000));
                            }
                        // a shell went through: a ragged black hole with broken brick round it
                        if (near && side == 0 && k.rng.NextDouble() < 0.22)
                        {
                            var o = M(mid + k.R(-0.4f, 0.4f) * bay, k.R(high - 1.1f, high - 0.5f)) + turn * new Vector3(s * (Thick * 0.5f + 0.01f), 0f, 0f);
                            Vector3 face = turn * new Vector3(s, 0f, 0f);
                            Blot(k.wall[0], o, face, 0.75f, k.rng.Next(1, 9000));
                            Blot(k.black, o + face * 0.006f, face, 0.46f, k.rng.Next(1, 9000));
                        }
                    }
                    else if (stands < high * 0.6f && side < 2)
                        Heap(k, M(mid, 0f) + turn * new Vector3(s * 0.8f, 0f, 0f), 1.1f, near ? 7 : 2);
                }
                // plaster that fell off, shot holes and the dirt splashed low, on the sides that are seen
                if (side < 2 || side == 3)
                {
                    var other = m == k.wall[0] ? k.wall[1] : k.wall[0];
                    float lift = ruined ? 0.7f : high * 0.85f;
                    for (int i = 0; i < (near ? 6 : 1); i++)
                    {
                        Vector3 o = M(k.R(-len * 0.45f, len * 0.45f), k.R(0.35f, Mathf.Max(0.5f, lift))) + turn * new Vector3(s * (Thick * 0.5f + 0.004f), 0f, 0f);
                        if (i < 2) Blot(other, o, turn * new Vector3(s, 0f, 0f), k.R(0.25f, 0.6f), k.rng.Next(1, 9000));
                        else Blot(k.dark, o, turn * new Vector3(s, 0f, 0f), k.R(0.04f, i == 2 ? 0.28f : 0.09f), k.rng.Next(1, 9000));
                    }
                    for (float along = -len * 0.5f + 0.5f; near && along < len * 0.5f; along += 1.2f)
                        Blot(k.dark, M(along, 0.16f) + turn * new Vector3(s * (Thick * 0.5f + 0.006f), 0f, 0f), turn * new Vector3(s, 0f, 0f), k.R(0.15f, 0.42f), k.rng.Next(1, 9000));
                }
                // beam ends through the wall under the roof
                if (across && !ruined && near)
                    for (float along = -len * 0.5f + 0.5f; along < len * 0.5f - 0.3f; along += 0.75f)
                        k.wood.Box(M(along, high - 0.38f) + turn * new Vector3(s * 0.34f, 0f, 0f), new Vector3(0.4f, 0.13f, 0.13f), turn, 0.02f, k.rng.Next(1, 9000));
            }
            // the dark inside, and the floors
            float inner = ruined ? 0.12f : high - 0.3f;
            k.dark.Box(P(0f, inner * 0.5f, 0f), new Vector3(deep - 1.5f, inner, wide - 1.5f), q);
            if (!ruined)
            {
                m.Box(P(0f, high - 0.22f, 0f), new Vector3(deep - 0.3f, 0.24f, wide - 0.3f), q);
                if (k.rng.NextDouble() < 0.45)
                    k.steel.Tube(new[] { P(k.R(-1f, 1f), high - 0.1f, 0.8f), P(k.R(-1f, 1f), high + 1.0f, 0.8f) }, 0.45f, 9);
                if (k.rng.NextDouble() < 0.4)
                {
                    Vector3 foot = P(k.R(-1.5f, 1.5f), high, k.R(-1.5f, 1.5f));
                    k.steel.Bar(foot, foot + new Vector3(k.R(-0.4f, 0.4f), k.R(1.8f, 3.4f), k.R(-0.4f, 0.4f)), 0.035f);
                }
            }
            else
            {
                // roof timbers that fell in
                for (int i = 0; i < 4; i++)
                    k.wood.Bar(P(k.R(-deep, deep) * 0.3f, k.R(1.4f, high * 0.8f), -wide * 0.42f + i * wide * 0.27f), P(k.R(-deep, deep) * 0.2f, 0.2f, -wide * 0.3f + i * wide * 0.2f), 0.09f, 5);
            }
            for (int i = 0; i < (near ? 3 : 1); i++) Heap(k, P(deep * 0.5f + 0.4f, 0f, k.R(-wide, wide) * 0.45f), 0.9f, near ? 8 : 2);
            // sand blown up against the front
            if (near)
                for (float z = -wide * 0.4f; z < wide * 0.4f; z += 1.6f)
                {
                    Vector3 o = P(deep * 0.5f + 0.1f, 0f, z + k.R(-0.4f, 0.4f));
                    o.y = DesertPlan.GroundY(o.x, o.z) - 0.1f;
                    k.pale.Boulder(o, new Vector3(k.R(0.4f, 0.7f), k.R(0.22f, 0.42f), k.R(0.9f, 1.5f)), q, k.rng.Next(1, 9000), 1);
                }
        }
    }
}

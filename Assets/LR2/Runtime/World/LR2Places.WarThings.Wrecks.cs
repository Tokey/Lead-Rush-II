using System.Collections.Generic;
using LR2.World.Detail;
using UnityEngine;

namespace LR2.World.Detail
{
    internal sealed partial class DetailWrecks
    {
        /// <summary>One burnt vehicle of the wreck family for the war things of the places: 0 hatch, 1 estate, 2 van, 3 truck.</summary>
        internal static void WarVehicle(DetailSink s, Matrix4x4 world, int kind, int seed)
        {
            if (kind == 3) Truck(s, world, seed);
            else Car(s, world, (CarBody)kind, seed, false);
            s.End();
        }
    }
}

namespace LR2.World
{
    public static partial class LR2Places
    {
        private sealed partial class War
        {
            private void Vehicle(string what, Vector3 ground, float yaw, float pitch, float roll, int kind, System.Action<Item> then)
            {
                int seed = rng.Next(1, 9999);
                Item made = null;
                after = () => { if (made != null) then(made); };
                beside = System.Threading.Tasks.Task.Run(() => made = Vehicle(what, ground, yaw, pitch, roll, kind, seed));
            }

            private static Item Vehicle(string what, Vector3 ground, float yaw, float pitch, float roll, int kind, int seed)
            {
                var sink = new DetailSink();
                sink.Start(new DetailHost { ToWorld = Matrix4x4.identity, Name = "war", Path = "war", Size = Vector3.one }, "war", DetailLod.Cell);
                var q = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, Vector3.forward) * Quaternion.AngleAxis(roll, Vector3.right);
                DetailWrecks.WarVehicle(sink, Matrix4x4.TRS(ground, q, Vector3.one), kind, seed);
                var it = new Item { what = what };
                foreach (var piece in sink.Pieces)
                    foreach (var part in piece.Parts)
                    {
                        M m = part.Mat == DetailMat.Rubber ? M.Rubber : part.Mat == DetailMat.Wood ? M.Wood : part.Mat == DetailMat.Concrete ? M.Concrete
                            : part.Mat == DetailMat.Sheet ? M.Rust : M.Burnt;
                        var buf = it.Of(m);
                        var index = part.Index[Mathf.Min(1, part.Index.Length - 1)];
                        var to = new Dictionary<int, int>();
                        foreach (int i in index)
                        {
                            if (!to.TryGetValue(i, out int k))
                            {
                                to[i] = k = buf.v.Count;
                                buf.v.Add(part.P[i]); buf.n.Add(part.N[i]); buf.uv.Add(part.Uv[i]); buf.loose.Add(0f);
                            }
                            buf.t.Add(k);
                        }
                    }
                return it;
            }

            /// <summary>A tyre lying or standing: the tread in ribs, the walls round.</summary>
            private void Tyre(Item it, Vector3 c, Quaternion q, float r)
            {
                float w = r * 0.55f;
                it.Turned(M.Rubber, c, q, 24,
                    new Vector2(r * 0.6f, -w * 0.3f), new Vector2(r * 0.66f, -w * 0.44f), new Vector2(r * 0.84f, -w * 0.5f), new Vector2(r * 0.95f, -w * 0.42f), new Vector2(r, -w * 0.28f),
                    new Vector2(r, -w * 0.1f), new Vector2(r * 0.965f, -w * 0.07f), new Vector2(r * 0.965f, w * 0.07f), new Vector2(r, w * 0.1f),
                    new Vector2(r, w * 0.28f), new Vector2(r * 0.95f, w * 0.42f), new Vector2(r * 0.84f, w * 0.5f), new Vector2(r * 0.66f, w * 0.44f), new Vector2(r * 0.6f, w * 0.3f), new Vector2(r * 0.6f, -w * 0.3f));
                it.Turned(M.Rust, c, q, 16, new Vector2(0f, w * 0.12f), new Vector2(r * 0.18f, w * 0.14f), new Vector2(r * 0.25f, 0f), new Vector2(r * 0.52f, 0.02f), new Vector2(r * 0.56f, w * 0.3f), new Vector2(r * 0.61f, w * 0.28f));
                it.Turned(M.Rust, c, q * Quaternion.Euler(180f, 0f, 0f), 16, new Vector2(0f, w * 0.12f), new Vector2(r * 0.18f, w * 0.14f), new Vector2(r * 0.25f, 0f), new Vector2(r * 0.52f, 0.02f), new Vector2(r * 0.56f, w * 0.3f), new Vector2(r * 0.61f, w * 0.28f));
            }

            private void TyreStack(Item it, Vector3 ground)
            {
                for (int s = 0; s < 3; s++)
                {
                    Vector3 foot = ground + Yaw(s * 115f) * new Vector3(0.55f, 0f, 0f);
                    int high = 2 + rng.Next(4);
                    for (int i = 0; i < high; i++)
                        Tyre(it, foot + new Vector3(R(-0.06f, 0.06f), 0.13f + i * 0.245f, R(-0.06f, 0.06f)), Quaternion.Euler(R(-3f, 3f), R(0f, 360f), R(-3f, 3f)), 0.46f);
                }
                Tyre(it, ground + new Vector3(1.3f, 0.42f, -0.2f), Quaternion.Euler(0f, R(0f, 180f), 0f) * Quaternion.Euler(72f, 0f, 0f), 0.46f);
            }

            /// <summary>A burnt-out armoured carrier on tracks, its turret blown off and lying beside it. Its nose is +x.</summary>
            private void Armour(Item hull, Vector3 ground, float yaw, float roll)
            {
                hull.at = Matrix4x4.TRS(ground, Yaw(yaw) * Quaternion.Euler(roll, 0f, 0f), Vector3.one);
                hull.Hull(M.Burnt, new[] { new Vector2(-2.95f, 0.62f), new Vector2(2.2f, 0.5f), new Vector2(3.15f, 1.08f), new Vector2(1.75f, 1.68f), new Vector2(-2.9f, 1.7f), new Vector2(-3.12f, 1.2f) }, 2.15f, 0.06f, 0.05f);
                for (int s = -1; s <= 1; s += 2)
                {
                    // the guard over the track, bent and part gone
                    for (int k = 0; k < 5; k++)
                    {
                        if (s > 0 && k == 3) continue;
                        hull.Box(M.Army, new Vector3(-2.4f + k * 1.2f, 1.18f + R(-0.03f, 0.03f), s * 1.36f), new Vector3(1.17f, 0.045f, 0.62f), Quaternion.Euler(s * R(-2f, 9f), R(-2f, 2f), R(-3f, 3f)), 0.012f);
                        if (k < 4 && !(s < 0 && k == 1)) hull.Box(M.Army, new Vector3(-1.9f + k * 1.2f, 0.98f, s * 1.69f), new Vector3(1.12f, 0.4f, 0.03f), Quaternion.Euler(s * R(0f, 10f), 0f, R(-4f, 4f)), 0.008f);
                    }
                    var axle = Quaternion.Euler(90f * s, 0f, 0f);
                    for (int w = 0; w < 6; w++)
                    {
                        var c = new Vector3(-2.15f + w * 0.84f, 0.43f, s * 1.36f);
                        hull.Turned(M.Rubber, c, axle, 22, new Vector2(0.27f, -0.17f), new Vector2(0.36f, -0.17f), new Vector2(0.38f, -0.14f), new Vector2(0.38f, 0.14f), new Vector2(0.36f, 0.17f), new Vector2(0.27f, 0.17f));
                        hull.Turned(M.Burnt, c, axle, 22, new Vector2(0.28f, 0.15f), new Vector2(0.24f, 0.09f), new Vector2(0.11f, 0.11f), new Vector2(0.09f, 0.21f), new Vector2(0f, 0.22f));
                        for (int b = 0; b < 6; b++) hull.Box(M.Rust, c + Quaternion.Euler(0f, 0f, b * 60f) * new Vector3(0.17f, 0f, 0f) + new Vector3(0f, 0f, s * 0.12f), new Vector3(0.035f, 0.035f, 0.035f), Quaternion.identity, 0.008f);
                    }
                    foreach (var (x, y, r) in new[] { (-2.85f, 0.7f, 0.33f), (2.78f, 0.66f, 0.3f) })
                        hull.Turned(M.Rust, new Vector3(x, y, s * 1.36f), axle, 14, new Vector2(0f, -0.14f), new Vector2(r, -0.13f), new Vector2(r, -0.07f), new Vector2(r * 0.6f, 0f), new Vector2(r, 0.07f), new Vector2(r, 0.13f), new Vector2(0f, 0.19f));
                    // the track: links round the wheels; on one side it has run off and lies out behind
                    var path = new[] { new Vector2(-2.15f, 0.035f), new Vector2(2.05f, 0.035f), new Vector2(2.85f, 0.34f), new Vector2(3.1f, 0.7f), new Vector2(2.82f, 0.99f), new Vector2(0f, 0.9f), new Vector2(-2.85f, 1.05f), new Vector2(-3.2f, 0.7f), new Vector2(-2.9f, 0.34f) };
                    bool off = s < 0;
                    float carried = 0f;
                    for (int i = 0; i < path.Length; i++)
                    {
                        Vector2 a = path[i], b = path[(i + 1) % path.Length], d = (b - a).normalized;
                        float len = (b - a).magnitude;
                        for (; carried < len; carried += 0.165f)
                        {
                            Vector2 p = a + d * carried;
                            if (off && p.y > 0.3f && p.x < 1.5f) continue;
                            var q = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                            hull.Box(M.Rust, new Vector3(p.x, p.y, s * 1.36f), new Vector3(0.14f, 0.055f, 0.46f), q, 0.012f);
                            hull.Box(M.Rust, new Vector3(p.x, p.y, s * 1.36f) + q * new Vector3(0f, -0.04f, 0f), new Vector3(0.05f, 0.04f, 0.4f), q, 0.008f);
                        }
                        carried -= len;
                    }
                    if (off)
                        for (int k = 0; k < 22; k++)
                            hull.Box(M.Rust, new Vector3(-2.4f - k * 0.165f, 0.035f, s * (1.36f + 0.02f * k + 0.05f * Mathf.Sin(k * 0.5f))), new Vector3(0.14f, 0.055f, 0.46f), Yaw(k * 1.4f), 0.012f);
                }
                // the ring the turret left, its torn edge, hatches, the engine deck's louvres, gear lashed to the hull
                hull.Turned(M.Rust, new Vector3(-0.2f, 1.69f, 0f), Quaternion.identity, 28, new Vector2(0.93f, 0f), new Vector2(0.9f, 0.09f), new Vector2(0.79f, 0.1f), new Vector2(0.76f, 0.02f));
                hull.Paint(Swatch.Black, () => hull.Turned(M.Paints, new Vector3(-0.2f, 1.71f, 0f), Quaternion.identity, 28, new Vector2(0.77f, 0f), new Vector2(0f, 0.001f)));
                for (int k = 0; k < 9; k++) hull.Box(M.Rust, new Vector3(-1.35f - k * 0.14f, 1.73f, -0.1f), new Vector3(0.05f, 0.04f, 1.5f), Quaternion.Euler(0f, 0f, 25f), 0.008f);
                hull.Turned(M.Army, new Vector3(1.35f, 1.7f, 0.55f), Quaternion.Euler(0f, 0f, 0f), 18, new Vector2(0.3f, 0f), new Vector2(0.28f, 0.07f), new Vector2(0f, 0.09f));
                hull.Box(M.Army, new Vector3(1.3f, 1.97f, -0.62f), new Vector3(0.56f, 0.06f, 0.52f), Quaternion.Euler(0f, 0f, 66f), 0.02f);
                for (int s = -1; s <= 1; s += 2)
                {
                    hull.Turned(M.Army, new Vector3(-3.25f, 1.45f, s * 0.5f), Quaternion.Euler(90f, 0f, 0f), 16, new Vector2(0f, -0.4f), new Vector2(0.19f, -0.38f), new Vector2(0.2f, -0.2f), new Vector2(0.215f, -0.18f), new Vector2(0.2f, -0.16f), new Vector2(0.2f, 0.16f), new Vector2(0.215f, 0.18f), new Vector2(0.2f, 0.2f), new Vector2(0.19f, 0.38f), new Vector2(0f, 0.4f));
                    hull.Rod(M.Rust, new Vector3(2.55f, 1.33f, s * 0.75f), new Vector3(2.75f, 1.36f, s * 0.75f), 0.09f, 10);
                    hull.Rod(M.Rust, new Vector3(-2.7f, 1.72f, s * 0.95f), new Vector3(-1.1f, 1.76f, s * 0.98f), 0.022f);
                }
                hull.Tube(M.Rubber, new[] { new Vector3(-2.5f, 1.7f, 0.8f), new Vector3(-2.6f, 2.6f, 0.85f), new Vector3(-2.95f, 3.3f, 0.9f), new Vector3(-3.5f, 3.6f, 0.95f) }, 0.014f, 0.005f, 4);

            }

            /// <summary>The turret, thrown: on its side beside the hull, the gun's muzzle in the ground.</summary>
            private void Turret(Item turret, Vector3 ground, float yaw)
            {
                Vector3 at = ground + Yaw(yaw) * new Vector3(0.9f, 0f, 3.5f);
                turret.at = Matrix4x4.TRS(at + Vector3.up * 0.5f, Yaw(yaw + R(20f, 50f)) * Quaternion.Euler(-19f, 0f, -9f), Vector3.one);
                turret.Hull(M.Burnt, new[] { new Vector2(-1.35f, 0f), new Vector2(0.75f, 0f), new Vector2(1.3f, 0.28f), new Vector2(0.55f, 0.72f), new Vector2(-0.95f, 0.76f), new Vector2(-1.5f, 0.45f) }, 1.95f, 0.28f, 0.06f);
                turret.Box(M.Army, new Vector3(1.2f, 0.33f, 0f), new Vector3(0.35f, 0.42f, 0.62f), Quaternion.identity, 0.07f);
                turret.Tube(M.Burnt, new[] { new Vector3(1.3f, 0.34f, 0f), new Vector3(3.1f, 0.2f, 0f), new Vector3(4.6f, -0.12f, 0.05f) }, 0.11f, 0.085f, 14);
                turret.Turned(M.Rust, new Vector3(3.0f, 0.21f, 0f), Quaternion.Euler(0f, 0f, -94.5f), 14, new Vector2(0.1f, -0.25f), new Vector2(0.135f, -0.2f), new Vector2(0.135f, 0.2f), new Vector2(0.1f, 0.25f));
                turret.Turned(M.Army, new Vector3(-0.3f, 0.75f, 0.4f), Quaternion.identity, 20, new Vector2(0.34f, 0f), new Vector2(0.33f, 0.14f), new Vector2(0.27f, 0.16f), new Vector2(0.26f, 0.06f));
                turret.Box(M.Army, new Vector3(-0.72f, 1.0f, 0.4f), new Vector3(0.06f, 0.55f, 0.55f), Quaternion.Euler(0f, 0f, 20f), 0.02f);
                for (int k = 0; k < 8; k++) turret.Box(M.Army, new Vector3(0.1f - (k % 4) * 0.3f, 0.45f, (k < 4 ? 1f : -1f) * 0.9f), new Vector3(0.27f, 0.2f, 0.09f), Quaternion.Euler((k < 4 ? -1f : 1f) * 14f, R(-6f, 6f), R(-5f, 5f)), 0.02f);
                turret.Turned(M.Rust, new Vector3(-0.2f, -0.14f, 0f), Quaternion.identity, 28, new Vector2(0.7f, 0f), new Vector2(0.86f, 0.02f), new Vector2(0.86f, 0.15f));
            }

            private void FieldKitchen(Item it, Vector3 ground, float yaw)
            {
                it.at = Matrix4x4.TRS(ground, Yaw(yaw), Vector3.one);
                it.Box(M.Army, new Vector3(0f, 0.62f, 0f), new Vector3(2.1f, 0.14f, 1.25f), Quaternion.identity, 0.03f);
                for (int s = -1; s <= 1; s += 2) Tyre(it, new Vector3(-0.1f, 0.44f, s * 0.78f), Quaternion.Euler(90f, 0f, 0f), 0.44f);
                it.Rod(M.Rust, new Vector3(1f, 0.6f, 0f), new Vector3(2.2f, 0.06f, 0f), 0.05f, 8);
                foreach (var (x, r, h) in new[] { (-0.55f, 0.42f, 0.7f), (0.42f, 0.33f, 0.55f) })
                {
                    it.Turned(M.Army, new Vector3(x, 0.68f, 0f), Quaternion.identity, 24, new Vector2(r, 0f), new Vector2(r, h), new Vector2(r + 0.035f, h + 0.02f), new Vector2(r + 0.03f, h + 0.07f), new Vector2(r * 0.8f, h + 0.13f), new Vector2(0f, h + 0.17f));
                    it.Rod(M.Rust, new Vector3(x - 0.12f, 0.68f + h + 0.2f, 0f), new Vector3(x + 0.12f, 0.68f + h + 0.2f, 0f), 0.018f);
                    it.Paint(Swatch.Black, () => it.Box(M.Paints, new Vector3(x, 0.84f, r + 0.005f), new Vector3(0.26f, 0.2f, 0.03f), Quaternion.identity));
                }
                it.Tube(M.Burnt, new[] { new Vector3(-0.95f, 1.2f, -0.35f), new Vector3(-1.0f, 2.1f, -0.38f), new Vector3(-1.02f, 2.55f, -0.38f) }, 0.085f, 0.085f, 12);
                it.Turned(M.Burnt, new Vector3(-1.02f, 2.58f, -0.38f), Quaternion.identity, 12, new Vector2(0.15f, 0f), new Vector2(0f, 0.09f));
                for (int k = 0; k < 6; k++)
                {
                    var p = new Vector3(R(-1.6f, 1.9f), 0f, (Chance(0.5f) ? 1f : -1f) * R(1.1f, 1.7f));
                    float r = R(0.13f, 0.26f);
                    it.Turned(M.Rust, p, Quaternion.identity, 16, new Vector2(r * 0.85f, 0.01f), new Vector2(r, 0.06f), new Vector2(r, r * 1.5f), new Vector2(r * 1.07f, r * 1.55f), new Vector2(r * 0.93f, r * 1.56f), new Vector2(r * 0.9f, 0.08f), new Vector2(0f, 0.07f));
                }
                for (int k = 0; k < 4; k++) Crate(it, new Vector3(1.55f + (k % 2) * 0.12f, 0.19f + (k / 2) * 0.37f, -0.5f + (k % 2) * 0.7f), Yaw(R(-15f, 15f)), new Vector3(0.62f, 0.36f, 0.42f));
            }

            /// <summary>A wooden crate with its frame standing proud.</summary>
            private void Crate(Item it, Vector3 c, Quaternion q, Vector3 s)
            {
                it.Box(M.Wood, c, s - Vector3.one * 0.035f, q, 0.006f);
                for (int i = 0; i < 4; i++)
                {
                    float a = (i & 1) == 0 ? -0.5f : 0.5f, b = (i & 2) == 0 ? -0.5f : 0.5f;
                    it.Box(M.Wood, c + q * new Vector3(a * (s.x - 0.04f), 0f, b * (s.z - 0.04f)), new Vector3(0.045f, s.y, 0.045f), q, 0.008f);
                    it.Box(M.Wood, c + q * new Vector3(0f, a * (s.y - 0.04f), b * (s.z - 0.04f)), new Vector3(s.x, 0.045f, 0.045f), q, 0.008f);
                    it.Box(M.Wood, c + q * new Vector3(a * (s.x - 0.04f), b * (s.y - 0.04f), 0f), new Vector3(0.045f, 0.045f, s.z), q, 0.008f);
                }
                it.Paint(Swatch.Yellow, () => it.Box(M.Paints, c + q * new Vector3(0f, 0.02f, s.z * 0.5f - 0.012f), new Vector3(s.x * 0.45f, 0.05f, 0.004f), q, 0f));
            }

            /// <summary>A heap of broken concrete and brickwork with beams and bars in it.</summary>
            private void Mound(Item it, Vector3 ground, float radius, float high)
            {
                for (int i = 0; i < 230; i++)
                {
                    float a = R(0f, 6.28f), d = Mathf.Sqrt(R(0f, 1f));
                    float top = high * (1f - d * d);
                    var p = ground + new Vector3(Mathf.Cos(a) * d * radius * 1.3f, top * R(0.6f, 1f), Mathf.Sin(a) * d * radius);
                    float s = R(0.25f, 0.9f);
                    it.Lump(Chance(0.8f) ? M.Concrete : M.Burnt, p, new Vector3(s, s * R(0.35f, 0.7f), s * R(0.6f, 1.2f)), rng);
                }
                for (int i = 0; i < 6; i++)
                {
                    float a = R(0f, 6.28f);
                    var p = ground + new Vector3(Mathf.Cos(a) * radius * 0.7f, high * 0.45f, Mathf.Sin(a) * radius * 0.7f);
                    Beam(it, i < 3 ? M.Rust : M.Wood, p, p + new Vector3(Mathf.Cos(a), R(0.2f, 0.9f), Mathf.Sin(a)) * R(1.2f, 2.4f), 0.18f);
                    Rebar(it, p, Vector3.up, 3);
                }
            }
        }
    }
}

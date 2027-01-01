using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>The spread things: at wall feet, in the open, in the riverbed, gravel, litter, marks, cables, outside the field.</summary>
    public sealed partial class DesertLife
    {
        /// <summary>Dense where a wall or a thing gives shelter from the wind: drifts, weeds, rubble, rubbish.</summary>
        private void WallFeet()
        {
            Seed("walls");
            for (float gz = -HalfZ + 0.8f; gz < HalfZ; gz += 1.7f)
                for (float gx = -HalfX + 0.8f; gx < HalfX; gx += 1.7f)
                {
                    float x = gx + R(-0.7f, 0.7f), z = gz + R(-0.7f, 0.7f);
                    if (!Ground(x, z, out var p, out _) || !Wall(p, 1.5f, out var foot, out var n)) continue;
                    var along = Vector3.Cross(Vector3.up, n);
                    float yaw = Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg;
                    Vector3 At(float out_, float side) { var q = foot + n * out_ + along * side; q.y = DesertPlan.GroundY(q.x, q.z); return q; }

                    // sand banked against it: only where the foot goes on to both sides
                    if (Chance(0.55f))
                    {
                        float len = R(1.3f, 2.8f);
                        if (Physics.Raycast(At(0.4f, len * 0.3f) + Vector3.up * 0.2f, -n, 0.6f, _mask) && Physics.Raycast(At(0.4f, -len * 0.3f) + Vector3.up * 0.2f, -n, 0.6f, _mask))
                        {
                            var drift = DesertLifeGround.Drift(_r, len, R(0.35f, 0.8f), R(0.08f, 0.22f));
                            _bins.Add(1, LifeMat.Sand, drift, At(0f, 0f) - Vector3.up * 0.02f, Quaternion.Euler(0f, yaw, 0f), Vector3.one);
                        }
                    }
                    for (int i = 0; i < 4; i++)
                    {
                        float s = R(0.025f, 0.08f);
                        Put(0, LifeMat.Pebble, Pick(_pebble), At(R(0.05f, 0.65f), R(-0.8f, 0.8f)) + Vector3.up * (s * 0.3f), Vector3.up, R(0f, 360f), s);
                    }
                    if (Chance(0.45f))
                        for (int i = 0; i < 2 + _r.Next(5); i++)
                            Put(0, LifeMat.Brick, Pick(_brick), At(R(0.12f, 0.6f), R(-0.6f, 0.6f)) - Vector3.up * R(0.005f, 0.035f), Vector3.up, R(0f, 360f), R(0.85f, 1.1f));
                    if (Chance(0.32f))
                        for (int i = 0; i < 1 + _r.Next(3); i++)
                            Put(1, LifeMat.Straw, Pick(_grass), At(R(0.08f, 0.35f), R(-0.7f, 0.7f)), Vector3.up, R(0f, 360f), R(0.75f, 1.35f));
                    float roll = (float)_r.NextDouble();
                    Vector3 w = At(R(0.3f, 0.55f), R(-0.4f, 0.4f));
                    if (!Free(w, 0.2f) || !Clear(w, 0.3f)) continue;
                    if (roll < 0.05f) Bush(w, R(0.7f, 1.05f), Chance(0.5f));
                    else if (roll < 0.19f)
                    {
                        // a board or two leaning on it
                        for (int i = 0; i < 1 + _r.Next(2); i++)
                            _bins.Add(1, LifeMat.Wood, Pick(_plank), At(0.24f, i * 0.2f) + Vector3.up * 0.42f, Quaternion.Euler(0f, yaw + 90f, 0f) * Quaternion.Euler(0f, 0f, R(52f, 66f) * (Chance(0.5f) ? 1f : -1f)), Vector3.one * R(0.65f, 0.8f));
                    }
                    else if (roll < 0.34f) Rubbish(w, 2 + _r.Next(4));
                    else if (roll < 0.39f) Put(1, LifeMat.Rubber, _tyre, w - Vector3.up * 0.04f, Vector3.up, R(0f, 360f));
                }
        }

        private void Bush(Vector3 p, float scale, bool dead)
        {
            float yaw = R(0f, 360f);
            int i = _r.Next(_bushWood.Length);
            if (dead) Put(1, LifeMat.Twig, _dead[i], p, Vector3.up, yaw, scale);
            else
            {
                Put(1, LifeMat.Twig, _bushWood[i], p, Vector3.up, yaw, scale);
                Put(1, LifeMat.Leaf, _bushLeaf[i], p, Vector3.up, yaw, scale);
            }
            _plants++;
        }

        private void Rubbish(Vector3 at, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (!Ground(at.x + R(-0.6f, 0.6f), at.z + R(-0.6f, 0.6f), out var p, out var up) || !Free(p, 0.05f)) continue;
                float k = (float)_r.NextDouble();
                if (k < 0.34f) Put(0, LifeMat.Pale, Pick(_paper), p, up, R(0f, 360f));
                else if (k < 0.62f) Put(0, Chance(0.6f) ? LifeMat.Rust : LifeMat.Metal, Chance(0.25f) ? _canUp : _can, p - up * 0.008f, up, R(0f, 360f));
                else if (k < 0.84f) Put(0, LifeMat.Glass, Chance(0.3f) ? _shard : Chance(0.15f) ? _bottleUp : _bottle, p - up * 0.01f, up, R(0f, 360f));
                else Put(0, LifeMat.Cloth, Pick(_rag), p, up, R(0f, 360f));
            }
        }

        /// <summary>The lanes stay open: low grass, cushions and stones only.</summary>
        private void OpenGround()
        {
            Seed("open");
            for (float gz = -HalfZ + 1f; gz < HalfZ; gz += 2.3f)
                for (float gx = -HalfX + 1f; gx < HalfX; gx += 2.3f)
                {
                    float x = gx + R(-1.1f, 1.1f), z = gz + R(-1.1f, 1.1f);
                    float bank = Mathf.Abs(Mathf.Abs(x - DesertPlan.WadiX(z)) - (DesertPlan.WadiHalfWidth(z) + 1.2f));
                    // grass grows in drifts of the noise, thick on the banks
                    float patch = Mathf.PerlinNoise(x * 0.11f + 5.2f, z * 0.11f + 9.1f);
                    bool onBank = bank < 2.2f;
                    if (!Ground(x, z, out var p, out var up) || !Free(p, 0.15f)) continue;
                    if (Chance(onBank ? 0.55f : patch > 0.56f ? 0.5f : 0.07f))
                    {
                        int n = onBank ? 2 + _r.Next(4) : 1 + _r.Next(3);
                        for (int i = 0; i < n; i++)
                        {
                            Vector3 q = p + new Vector3(R(-0.6f, 0.6f), 0f, R(-0.6f, 0.6f));
                            if (!Ground(q.x, q.z, out q, out var qu)) continue;
                            Put(1, LifeMat.Straw, _grass[_r.Next(onBank ? 6 : 4)], q, qu, R(0f, 360f), R(0.7f, 1.2f));
                            _plants++;
                        }
                    }
                    else if (Chance(patch < 0.44f ? 0.11f : 0.04f))
                    {
                        int i = _r.Next(3);
                        float s = R(0.6f, 1.25f), yaw = R(0f, 360f);
                        Put(1, LifeMat.Twig, _cushionWood[i], p, up, yaw, s);
                        Put(1, Chance(0.35f) ? LifeMat.Straw : LifeMat.Leaf, _cushionLeaf[i], p, up, yaw, s);
                        _plants++;
                    }
                    if (onBank && Chance(0.14f) && Clear(p, 0.5f)) Bush(p, R(0.7f, 1.05f), Chance(0.4f));
                    else if (Chance(0.012f) && Clear(p, 0.5f)) Bush(p, R(0.5f, 0.75f), true);
                }
        }

        private void Riverbed()
        {
            Seed("bed");
            for (int i = 0; i < 70; i++)
            {
                // in stands along the foot of the banks
                float z = -HalfZ + 2f + (i / 5) * 6.1f + R(-2.2f, 2.2f);
                if (z > HalfZ) break;
                float side = (i / 5) % 2 == 0 ? -1f : 1f;
                float x = DesertPlan.WadiX(z) + side * (DesertPlan.WadiHalfWidth(z) - R(0.7f, 2.1f));
                if (!Ground(x, z, out var p, out _) || !Free(p, 0.3f) || !Clear(p, 0.4f)) continue;
                Put(1, LifeMat.Straw, Pick(_reeds), p, Vector3.up, R(0f, 360f), R(0.7f, 1.05f));
                _plants++;
            }
            // water-worn stones in the bed
            for (int i = 0; i < 90; i++)
            {
                float z = R(-HalfZ, HalfZ), x = DesertPlan.WadiX(z) + R(-4f, 4f);
                if (!Ground(x, z, out var p, out var up) || !Free(p, 0.1f)) continue;
                for (int k = 0; k < 7; k++)
                {
                    if (!Ground(p.x + R(-0.8f, 0.8f), p.z + R(-1.4f, 1.4f), out var q, out var qu)) continue;
                    float s = k == 0 ? R(0.12f, 0.24f) : R(0.035f, 0.1f);
                    Put(k == 0 ? 1 : 0, LifeMat.Pebble, k == 0 ? Pick(_stone) : Pick(_pebble), q + qu * (s * 0.15f), qu, R(0f, 360f), s);
                }
            }
        }

        private void Gravel()
        {
            Seed("gravel");
            // fields of gravel
            for (int i = 0; i < 26; i++)
            {
                float cx = R(-45f, 45f), cz = R(-41f, 41f), wide = R(1.2f, 3.2f);
                for (int k = 0; k < 85; k++)
                {
                    float a = R(0f, 6.28f), d = wide * Mathf.Sqrt((float)_r.NextDouble()) * R(0.6f, 1.2f);
                    if (!Ground(cx + Mathf.Cos(a) * d, cz + Mathf.Sin(a) * d * 0.7f, out var p, out var up)) continue;
                    float s = R(0.018f, 0.06f);
                    Put(0, LifeMat.Pebble, Pick(_pebble), p + up * (s * 0.2f), up, R(0f, 360f), s);
                }
            }
            // single ones everywhere
            for (float gz = -HalfZ + 0.6f; gz < HalfZ; gz += 1.7f)
                for (float gx = -HalfX + 0.6f; gx < HalfX; gx += 1.7f)
                {
                    if (!Chance(0.6f) || !Ground(gx + R(-0.8f, 0.8f), gz + R(-0.8f, 0.8f), out var p, out var up)) continue;
                    float s = Chance(0.05f) ? R(0.09f, 0.16f) : R(0.02f, 0.055f);
                    Put(s > 0.08f ? 1 : 0, LifeMat.Pebble, s > 0.08f ? Pick(_stone) : Pick(_pebble), p + up * (s * 0.2f), up, R(0f, 360f), s);
                }
        }

        private void Litter()
        {
            Seed("litter");
            // where someone stood and fired: at the flags, the drops, the crates and behind cover
            var posts = new List<Vector3>(DesertPlan.Flags);
            posts.AddRange(DesertPlan.Duel);
            posts.AddRange(DesertPlan.Crates);
            for (int i = 0; i < 24; i++) posts.Add(new Vector3(R(-44f, 44f), 0f, R(-40f, 40f)));
            foreach (var post in posts)
            {
                Vector3 c = post + new Vector3(R(-1.6f, 1.6f), 0f, R(-1.6f, 1.6f));
                float way = R(0f, 6.28f);
                for (int i = 0, n = 10 + _r.Next(22); i < n; i++)
                {
                    // thrown to one side and close together
                    float d = (float)_r.NextDouble() * (float)_r.NextDouble() * 1.3f, a = way + R(-0.9f, 0.9f);
                    if (!Ground(c.x + Mathf.Cos(a) * d, c.z + Mathf.Sin(a) * d, out var p, out var up)) continue;
                    Put(0, LifeMat.Brass, _case, p, up, R(0f, 360f));
                }
            }
            for (int i = 0; i < 110; i++) Rubbish(new Vector3(R(-46f, 46f), 0f, R(-42f, 42f)), 1 + _r.Next(3));
            for (int i = 0; i < 46; i++)
            {
                float x = R(-45f, 45f), z = R(-41f, 41f);
                if (!Ground(x, z, out var p, out var up) || !Free(p, 0.2f)) continue;
                Put(0, i % 3 == 0 ? LifeMat.Rust : LifeMat.Wood, Pick(_plank), p - up * 0.008f, up, R(0f, 360f), i % 3 == 0 ? 0.6f : R(0.6f, 1f));
            }
            // ropes: coils and loose ends
            for (int i = 0; i < 16; i++)
            {
                if (!Ground(R(-44f, 44f), R(-40f, 40f), out var p, out _) || !Free(p, 0.3f)) continue;
                var path = new List<Vector3>(); var rad = new List<float>();
                float turns = i % 2 == 0 ? 3.3f : 1.1f, phase = R(0f, 6f);
                for (int k = 0; k <= (int)(turns * 14f); k++)
                {
                    float a = k / 14f * Mathf.PI * 2f + phase, size = 0.22f + 0.04f * Mathf.Sin(a * 1.7f) + (i % 2 == 0 ? 0f : k * 0.03f);
                    Vector3 q = p + new Vector3(Mathf.Cos(a) * size, 0f, Mathf.Sin(a) * size);
                    q.y = DesertPlan.GroundY(q.x, q.z) + 0.012f + (i % 2 == 0 ? k * 0.0011f : 0f);
                    path.Add(q); rad.Add(0.014f);
                }
                var rope = new LifeShape();
                rope.Tube(path, rad, 5, true, 9f);
                _bins.World(0, LifeMat.Cloth, rope, p);
            }
        }

        private void Marks()
        {
            Seed("marks");
            var home = DesertContext.Child(_home, "Marks");
            // oil round the field's works (none on the town's sand: there it read as a blue stain under the sky)
            for (int i = 0; i < 36; i++)
            {
                float x = R(10f, 45f), z = R(-40f, 40f);
                if (Ground(x, z, out var p, out _)) DesertLifeGround.Decal(home, DesertLifeGround.Oil, p, R(0f, 360f), R(0.7f, 2.6f), R(0.7f, 2.4f));
            }
            // tyre tracks: the road north to south, and two vehicles that turned off it
            Vector2[][] runs =
            {
                new[] { new Vector2(13f, -44f), new Vector2(15f, -22f), new Vector2(17f, -3f), new Vector2(15f, 18f), new Vector2(18f, 44f) },
                new[] { new Vector2(16f, -16f), new Vector2(24f, -11f), new Vector2(33f, -14f), new Vector2(44f, -9f) },
                new[] { new Vector2(-46f, -40f), new Vector2(-30f, -37f), new Vector2(-16f, -28f), new Vector2(-9f, -23f), new Vector2(8f, -23f), new Vector2(15f, -27f) },
                new[] { new Vector2(-46f, 39f), new Vector2(-27f, 37f), new Vector2(-12f, 27f), new Vector2(9f, 25f), new Vector2(19f, 31f) },
            };
            foreach (var run in runs)
                for (int i = 0; i + 1 < run.Length; i++)
                {
                    Vector2 d = run[i + 1] - run[i];
                    int n = Mathf.CeilToInt(d.magnitude / 3.6f);
                    for (int k = 0; k < n; k++)
                    {
                        Vector2 q = run[i] + d * ((k + 0.5f) / n);
                        if (!Ground(q.x, q.y, out var p, out _)) continue;
                        DesertLifeGround.Decal(home, DesertLifeGround.Tyre, p, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, 2.3f, d.magnitude / n * 1.12f);
                    }
                }
            for (int i = 0; i < 22; i++)
                if (Ground(R(-43f, 43f), R(-39f, 39f), out var p, out _)) DesertLifeGround.Decal(home, DesertLifeGround.Drag, p, R(0f, 360f), R(0.45f, 0.8f), R(1.6f, 3.6f));
        }

        private void Cables()
        {
            Seed("cables");
            Vector2[][] runs =
            {
                new[] { new Vector2(22f, -20f), new Vector2(28f, -12f), new Vector2(27f, 0f), new Vector2(32f, 10f) },
                new[] { new Vector2(32f, 10f), new Vector2(27f, 17f), new Vector2(22f, 26f) },
                new[] { new Vector2(15.2f, -21f), new Vector2(18f, -18f), new Vector2(22f, -20f) },
                new[] { new Vector2(-24f, -10f), new Vector2(-21f, -3f), new Vector2(-23f, 5f), new Vector2(-24f, 10f), new Vector2(-20f, 18f) },
                new[] { new Vector2(32f, 10f), new Vector2(40f, 4f), new Vector2(47f, 8f) },
            };
            foreach (var run in runs)
            {
                var path = new List<Vector3>();
                void Flush()
                {
                    if (path.Count > 2)
                    {
                        var rad = new float[path.Count];
                        for (int k = 0; k < rad.Length; k++) rad[k] = 0.024f;
                        var s = new LifeShape();
                        s.Tube(path, rad, 5, true);
                        _bins.World(1, LifeMat.Rubber, s, path[path.Count / 2]);
                    }
                    path.Clear();
                }
                for (int i = 0; i + 1 < run.Length; i++)
                {
                    Vector2 d = run[i + 1] - run[i], side = new Vector2(-d.y, d.x).normalized;
                    int n = Mathf.CeilToInt(d.magnitude / 0.7f);
                    for (int k = 0; k <= n; k++)
                    {
                        float f = k / (float)n;
                        Vector2 q = run[i] + d * f + side * (Mathf.Sin(f * 9f + i) * 0.45f * Mathf.Sin(f * Mathf.PI));
                        // where something stands the cable ends and goes on beyond it
                        if (!Ground(q.x, q.y, out var p, out _)) { Flush(); continue; }
                        path.Add(p + Vector3.up * 0.022f);
                        if (path.Count >= 24) { var last = path[path.Count - 1]; Flush(); path.Add(last); }
                    }
                }
                Flush();
            }
        }

        private void Weeds()
        {
            Seed("weeds");
            var s = new LifeShape();
            DesertLifePlants.Tumbleweed(_r, s);
            var mesh = new Mesh { name = "desert tumbleweed" };
            mesh.SetVertices(s.v); mesh.SetNormals(s.n); mesh.SetUVs(0, s.uv); mesh.SetTriangles(s.t, 0);
            mesh.RecalculateBounds();
            _c.MergedMeshes.Add(mesh);
            Vector2[] at = { new Vector2(-9f, -20f), new Vector2(13f, 3f), new Vector2(-30f, 25f), new Vector2(34f, -34f), new Vector2(0f, 24f), new Vector2(-18f, -33f) };
            for (int i = 0; i < at.Length; i++)
            {
                if (!Spot(at[i].x, at[i].y, 0.4f, false, out var p, out _)) continue;
                float scale = R(0.8f, 1.2f);
                var go = new GameObject("Tumbleweed_" + i);
                go.transform.SetParent(_home, false);
                go.transform.position = p + Vector3.up * (0.26f * scale);
                go.transform.localScale = Vector3.one * scale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = DesertLifeMaterials.Get(LifeMat.Twig);
                r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                if (_run != null) _run.Roll(go.transform, 0.3f * scale, i);
            }
        }

        /// <summary>A ring of about 40 m outside: the same country goes on, thinner, with a few palm groves.</summary>
        private void Outside()
        {
            Seed("outside");
            Vector3 Somewhere(float from, float to)
            {
                float d = R(from, to), t = (float)_r.NextDouble() * 4f;
                int side = (int)t; t -= side;
                float x = HalfX + d, z = HalfZ + d;
                return side == 0 ? new Vector3(Mathf.Lerp(-x, x, t), 0f, -z) : side == 1 ? new Vector3(x, 0f, Mathf.Lerp(-z, z, t))
                    : side == 2 ? new Vector3(Mathf.Lerp(x, -x, t), 0f, z) : new Vector3(-x, 0f, Mathf.Lerp(z, -z, t));
            }
            Vector3 Down(float x, float z) => new Vector3(x, DesertPlan.GroundY(x, z), z);
            // groves where the riverbed goes on, and behind the town
            Vector2[] groves = { new Vector2(-9f, -55f), new Vector2(7f, -60f), new Vector2(-8f, 56f), new Vector2(9f, 63f), new Vector2(-60f, 20f), new Vector2(-58f, -30f), new Vector2(62f, 30f) };
            foreach (var g in groves)
                for (int i = 0; i < 2; i++) Palm(g.x + R(-4f, 4f), g.y + R(-4f, 4f), 2);
            for (int i = 0; i < 110; i++)
            {
                var q = Somewhere(1f, 40f);
                if (!Ground(q.x, q.z, out var p, out _)) continue;
                float s = Chance(0.1f) ? R(0.8f, 1.9f) : R(0.25f, 0.7f);
                Rock("Rock", Down(p.x, p.z) + Vector3.up * (s * 0.15f), new Vector3(s * R(1f, 1.5f), s * R(0.5f, 0.8f), s), R(0f, 360f), s > 0.8f ? 2 : 1, 2);
                for (int k = 0; k < 3; k++)
                {
                    float st = R(0.08f, 0.22f);
                    var at = Down(p.x + R(-2.5f, 2.5f), p.z + R(-2.5f, 2.5f));
                    _bins.Add(2, LifeMat.Pebble, Pick(_pebble), at + Vector3.up * (st * 0.2f), R(0f, 360f), st);
                }
            }
            for (int i = 0; i < 260; i++)
            {
                var q = Somewhere(0.8f, 38f);
                float bed = Mathf.Abs(q.x - DesertPlan.WadiX(q.z));
                if (Mathf.PerlinNoise(q.x * 0.07f, q.z * 0.07f) < 0.45f && bed > 12f) continue;
                _bins.Add(2, LifeMat.Straw, Pick(_grass), Down(q.x, q.z), R(0f, 360f), R(0.9f, 1.6f));
                if (i % 7 == 0)
                {
                    int k = _r.Next(_dead.Length);
                    var at = Down(q.x + R(-1f, 1f), q.z + R(-1f, 1f));
                    _bins.Add(2, LifeMat.Twig, _dead[k], at, R(0f, 360f), R(0.9f, 1.5f));
                }
            }
        }
    }
}

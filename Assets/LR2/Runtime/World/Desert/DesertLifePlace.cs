using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>Where everything goes: stones, crates, palms and the set pieces.</summary>
    public sealed partial class DesertLife
    {
        private LifeShape[] _pebble, _stone, _rock, _grass, _bushWood, _bushLeaf, _dead, _cushionWood, _cushionLeaf, _reeds, _paper, _rag, _brick, _plank;
        private LifeShape _case, _can, _canUp, _bottle, _bottleUp, _shard, _tyre, _can20, _drum, _sack;

        private void Prototypes()
        {
            Seed("shapes");
            LifeShape Stone(int level, float rough, float flat)
            {
                var s = new LifeShape();
                s.Stone(Vector3.zero, new Vector3(1f, flat, R(0.75f, 1.15f)), level, rough, _r, Quaternion.identity);
                return s;
            }
            LifeShape[] Many(int n, System.Func<int, LifeShape> make) { var a = new LifeShape[n]; for (int i = 0; i < n; i++) a[i] = make(i); return a; }
            // a pebble is a few centimetres: ten faces (two pointed halves) do, and there are ten thousand of them
            _pebble = Many(5, i =>
            {
                var s = new LifeShape();
                float flat = R(0.45f, 0.75f), deep = R(0.75f, 1.15f), turn = R(0f, 1.2f);
                var ring = new Vector3[5];
                for (int k = 0; k < 5; k++)
                {
                    float a = turn + (k + R(-0.22f, 0.22f)) * Mathf.PI * 0.4f, out_ = R(0.75f, 1.05f);
                    ring[k] = new Vector3(Mathf.Cos(a) * out_, R(-0.18f, 0.18f) * flat, Mathf.Sin(a) * out_ * deep);
                }
                var top = new Vector3(R(-0.3f, 0.3f), R(0.6f, 0.95f) * flat, R(-0.3f, 0.3f));
                var foot = new Vector3(R(-0.3f, 0.3f), -R(0.5f, 0.8f) * flat, R(-0.3f, 0.3f));
                for (int k = 0; k < 5; k++)
                {
                    Vector3 one = ring[k], two = ring[(k + 1) % 5];
                    s.Tri(one, two, top, (one + two + top) / 3f);
                    s.Tri(one, two, foot, (one + two + foot) / 3f);
                }
                return s;
            });
            _stone = Many(6, i => Stone(1, 0.34f, R(0.5f, 0.85f)));
            _rock = Many(6, i => Stone(2, 0.3f, R(0.55f, 0.85f)));
            _grass = Many(6, i => { var s = new LifeShape(); DesertLifePlants.Grass(_r, s, 11 + i, 0.22f + i * 0.045f, 0.24f + i * 0.03f); return s; });
            _bushWood = new LifeShape[4]; _bushLeaf = new LifeShape[4];
            for (int i = 0; i < 4; i++) { _bushWood[i] = new LifeShape(); _bushLeaf[i] = new LifeShape(); DesertLifePlants.Shrub(_r, _bushWood[i], _bushLeaf[i]); }
            _dead = Many(4, i => { var s = new LifeShape(); DesertLifePlants.Shrub(_r, s, null); return s; });
            _cushionWood = new LifeShape[3]; _cushionLeaf = new LifeShape[3];
            for (int i = 0; i < 3; i++) { _cushionWood[i] = new LifeShape(); _cushionLeaf[i] = new LifeShape(); DesertLifePlants.Cushion(_r, _cushionWood[i], _cushionLeaf[i]); }
            _reeds = Many(4, i => { var s = new LifeShape(); DesertLifePlants.Reeds(_r, s); return s; });
            _paper = Many(4, i => DesertLifeThings.Sheet(_r, R(0.18f, 0.32f), R(0.22f, 0.3f), 0.025f));
            _rag = Many(3, i => DesertLifeThings.Sheet(_r, R(0.4f, 0.75f), R(0.3f, 0.55f), 0.075f));
            _brick = Many(6, i => DesertLifeThings.Brick(_r, i > 1));
            _plank = Many(4, i => DesertLifeThings.Plank(_r, R(0.9f, 2.1f)));
            _case = DesertLifeThings.Case();
            _can = DesertLifeThings.Can(_r, true); _canUp = DesertLifeThings.Can(_r, false);
            _bottle = DesertLifeThings.Bottle(true, false); _bottleUp = DesertLifeThings.Bottle(false, false); _shard = DesertLifeThings.Bottle(false, true);
            _tyre = DesertLifeThings.Tyre();
            _can20 = DesertLifeThings.Jerrycan();
            _drum = DesertLifeThings.Drum(_r);
            _sack = DesertLifeThings.Sack(_r);
        }

        // ------------------------------------------------------------------------------------------------ stones

        /// <summary>The cover rocks of the riverbed and the edges: an angular mass with smaller ones leaning on it.</summary>
        private void Boulders()
        {
            Vector2[] rocks =
            {
                new Vector2(-7f, -18f), new Vector2(4f, -16f), new Vector2(-5f, 18f), new Vector2(6f, 15f), new Vector2(-1f, -29f), new Vector2(-4f, 29f),
                new Vector2(-12f, -26f), new Vector2(11f, 26f), new Vector2(-34f, -24f), new Vector2(-38f, 22f), new Vector2(38f, -29f), new Vector2(39f, 29f),
                new Vector2(12f, -31f), new Vector2(-11f, 28f), new Vector2(-3f, -10f), new Vector2(2f, 11f),
            };
            Seed("boulders");
            for (int i = 0; i < rocks.Length; i++)
            {
                var size = new Vector3(R(1.15f, 1.7f), R(0.95f, 1.4f), R(0.95f, 1.5f));
                if (!Spot(rocks[i].x, rocks[i].y, 0.9f, true, out var p, out _)) continue;
                Rock("Boulder", p + Vector3.up * (size.y * 0.42f), size, R(0f, 360f), 3, 1);
                // a second block against it, and what broke off
                float a = R(0f, 6.28f);
                var side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 q = p + side * (size.x * 0.95f);
                if (Ground(q.x, q.z, out q, out _) && Clear(q, 0.7f) && Free(q + side * 0.3f, 0.35f))
                    Rock("Boulder", q + Vector3.up * 0.22f, new Vector3(R(0.55f, 0.85f), R(0.45f, 0.7f), R(0.5f, 0.8f)), R(0f, 360f), 2, 1);
                Rubble(p, 1.3f, 3.0f, 18);
                for (int g = 0; g < 9; g++)
                    if (Near(p, 1.2f, 2.6f, out var at, out var up)) Put(1, LifeMat.Straw, Pick(_grass), at, up, R(0f, 360f), R(0.7f, 1.25f));
            }
        }

        private bool Near(Vector3 p, float from, float to, out Vector3 at, out Vector3 up)
        {
            float a = R(0f, 6.28f), d = R(from, to);
            return Ground(p.x + Mathf.Cos(a) * d, p.z + Mathf.Sin(a) * d, out at, out up) && Free(at, 0.08f);
        }

        private void Rock(string name, Vector3 centre, Vector3 radius, float yaw, int level, int layer)
        {
            var q = Quaternion.Euler(R(-9f, 9f), yaw, R(-9f, 9f));
            int seed = _r.Next(1 << 30);
            var s = new LifeShape();
            s.Stone(Vector3.zero, radius, level, 0.3f, new System.Random(seed), Quaternion.identity);
            var set = new List<Vector3>(s.v.Count);
            foreach (var v in s.v) set.Add(centre + q * v);
            centre.y -= DesertPlan.Hang(set, centre, radius.y * 0.9f);
            _bins.Add(layer, LifeMat.Rock, s, centre, q, Vector3.one);
            _rocks++;
            if (layer == 2) return;
            // the collider is the same stone with fewer faces
            var low = new LifeShape();
            low.Stone(Vector3.zero, radius * 0.97f, 1, 0.3f, new System.Random(seed), Quaternion.identity);
            var go = new GameObject(name);
            go.transform.SetParent(_cols, false);
            go.transform.SetPositionAndRotation(centre, q);
            var mesh = new Mesh { name = "desert rock hull" };
            mesh.SetVertices(low.v); mesh.SetTriangles(low.t, 0); mesh.RecalculateBounds();
            _c.MergedMeshes.Add(mesh);
            var col = go.AddComponent<MeshCollider>();
            col.convex = true;
            col.sharedMesh = mesh;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Concrete;
        }

        /// <summary>Loose stones round a place, many small and few large.</summary>
        private void Rubble(Vector3 centre, float from, float to, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (!Near(centre, from, to, out var at, out var up)) continue;
                float k = (float)_r.NextDouble();
                if (k < 0.72f) { float s = R(0.03f, 0.08f); Put(0, LifeMat.Pebble, Pick(_pebble), at + up * (s * 0.2f), up, R(0f, 360f), s); }
                else { float s = R(0.09f, 0.22f); Put(1, LifeMat.Rock, Pick(_stone), at + up * (s * 0.15f), up, R(0f, 360f), s); _rocks++; }
            }
        }

        private void RockGroups()
        {
            Seed("rocks");
            for (int i = 0; i < 90; i++)
            {
                float x = R(-HalfX + 1f, HalfX - 1f), z = R(-HalfZ + 1f, HalfZ - 1f);
                bool bank = i < 45;
                if (bank) x = DesertPlan.WadiX(z) + (Chance(0.5f) ? 1f : -1f) * (DesertPlan.WadiHalfWidth(z) + R(-1.6f, 2.6f));
                float s = R(0.18f, 0.5f);
                if (!Ground(x, z, out var p, out var up) || !Free(p, s) || !Clear(p, s * 0.5f)) continue;
                var radius = new Vector3(s * R(0.9f, 1.4f), s * R(0.6f, 0.95f), s);
                // knee high and more is cover and stops rounds; lower ones are walked over
                if (radius.y > 0.34f) Rock("Rock", p + Vector3.up * (radius.y * 0.4f), radius, R(0f, 360f), 2, 1);
                else { _bins.Add(1, LifeMat.Rock, Pick(_rock), p + Vector3.up * (radius.y * 0.25f), Lie(up, R(0f, 360f)), Vector3.Scale(radius, new Vector3(1f, 1.35f, 1f))); _rocks++; }
                Rubble(p, s, s + 1.3f, 11);
                if (Chance(0.6f) && Near(p, s, s + 0.4f, out var g, out var gu)) Put(1, LifeMat.Straw, Pick(_grass), g, gu, R(0f, 360f), R(0.7f, 1.2f));
            }
        }

        // ------------------------------------------------------------------------------------------------ crates

        private void Crates()
        {
            Vector2[] at =
            {
                new Vector2(-24f, -19f), new Vector2(-24f, 20f), new Vector2(-10f, -5f), new Vector2(11f, -6f), new Vector2(19f, -26f),
                new Vector2(31f, 26f), new Vector2(23f, -14f), new Vector2(28.5f, 6f), new Vector2(15f, 22f),
            };
            Seed("crates");
            var wood = new Material[] { DesertLifeMaterials.Get(LifeMat.Wood), DesertLifeMaterials.Get(LifeMat.Metal) };
            var olive = new Material[] { DesertLifeMaterials.Get(LifeMat.Olive), DesertLifeMaterials.Get(LifeMat.Metal) };
            var big = new Vector3(1.25f, 1.05f, 1.1f);
            var small = new Vector3(0.95f, 0.62f, 0.66f);
            var meshes = new Mesh[4];
            int[] makes = { 0, 1, 5, 3 };
            for (int i = 0; i < 4; i++) meshes[i] = CrateMesh(i < 2 ? big : small, makes[i], 71 + i * 13);
            for (int i = 0; i < at.Length; i++)
            {
                if (!Spot(at[i].x, at[i].y, 0.7f, true, out var p, out _)) continue;
                float yaw = R(-18f, 18f);
                int a = i % 2;
                Crate(p + Vector3.up * (big.y * 0.5f - 0.08f), big, yaw, meshes[a], a == 0 ? olive : wood);
                var side = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                if (i % 3 == 0 && Ground(p.x + side.x * 1.2f, p.z + side.z * 1.2f, out var q, out _) && Free(q, 0.4f) && Clear(q, 0.4f))
                {
                    int b = 2 + i / 3 % 2;
                    Crate(q + Vector3.up * (small.y * 0.5f - 0.06f), small, yaw + R(-30f, 30f), meshes[b], b == 2 ? olive : wood);
                }
                else if (Ground(p.x + side.x * 1.05f, p.z + side.z * 1.05f, out var d, out var du) && Free(d, 0.3f) && Clear(d, 0.3f)) Drum(d, du);
                Rubble(p, 0.8f, 1.8f, 7);
                for (int k = 0; k < 2; k++) if (Near(p, 0.8f, 1.6f, out var at2, out var up2)) Put(1, LifeMat.Wood, Pick(_plank), at2, up2, R(0f, 360f), 0.7f);
            }
        }

        private Mesh CrateMesh(Vector3 size, int make, int seed)
        {
            var wood = new LifeShape();
            var iron = new LifeShape();
            DesertLifeThings.Crate(size, make, seed, wood, iron);
            var v = new List<Vector3>(wood.v); v.AddRange(iron.v);
            var n = new List<Vector3>(wood.n); n.AddRange(iron.n);
            var uv = new List<Vector2>(wood.uv); uv.AddRange(iron.uv);
            var t = new List<int>(iron.t.Count);
            foreach (int k in iron.t) t.Add(k + wood.v.Count);
            var mesh = new Mesh { name = "desert crate " + make, subMeshCount = 2 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            mesh.SetTriangles(wood.t, 0); mesh.SetTriangles(t, 1);
            for (int i = 0; i < v.Count; i++) v[i] -= Vector3.up * (size.y * 0.5f);
            mesh.SetVertices(v);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            _c.MergedMeshes.Add(mesh);
            return mesh;
        }

        /// <summary>A crate of its own, so that it breaks as crates do.</summary>
        private void Crate(Vector3 centre, Vector3 size, float yaw, Mesh mesh, Material[] mats)
        {
            var go = new GameObject("DesertCrate_" + _crates++);
            go.transform.SetParent(_cols, false);
            go.transform.SetPositionAndRotation(centre, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<BoxCollider>().size = size;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Wood;
            var look = new GameObject("Look");
            look.transform.SetParent(go.transform, false);
            look.AddComponent<MeshFilter>().sharedMesh = mesh;
            look.AddComponent<MeshRenderer>().sharedMaterials = mats;
            var prop = go.AddComponent<DestructibleProp>();
            prop.maxHealth = 110f;
            prop.surface = SurfaceType.Wood;
        }

        private void Drum(Vector3 p, Vector3 up)
        {
            float yaw = R(0f, 360f);
            Put(1, Chance(0.6f) ? LifeMat.Rust : LifeMat.Metal, _drum, p - Vector3.up * 0.04f, Vector3.up, yaw);
            Box("Drum", p + Vector3.up * 0.4f, new Vector3(0.52f, 0.86f, 0.52f), Quaternion.Euler(0f, yaw, 0f), SurfaceType.Metal);
        }

        // ------------------------------------------------------------------------------------------------ palms

        private void Palms()
        {
            Seed("palms");
            // along the banks of the riverbed
            float[] z = { -39f, -31f, -20f, -3f, 6f, 21f, 34f, 40f };
            for (int i = 0; i < z.Length; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Palm(DesertPlan.WadiX(z[i]) + side * (DesertPlan.WadiHalfWidth(z[i]) + R(1.6f, 3.4f)), z[i], 1);
            }
            // at the town and in the corners
            Vector2[] more = { new Vector2(-45.5f, -37f), new Vector2(-46f, -3f), new Vector2(-44.5f, 36f), new Vector2(-14f, -38f), new Vector2(-12.5f, 39f), new Vector2(45f, -39f), new Vector2(45.5f, 38f), new Vector2(11f, 40f), new Vector2(-30f, 40f) };
            foreach (var m in more) Palm(m.x, m.y, 1);
        }

        private void Palm(float x, float z, int layer)
        {
            float high = (_palms % 3 == 0 ? 4.1f : _palms % 3 == 1 ? 5.8f : 7.4f) + R(-0.4f, 0.4f), lean = R(0.2f, 1.1f);
            bool broken = Chance(0.13f), burnt = !broken && Chance(0.14f);
            if (broken) high = R(2.2f, 4.2f);
            bool far = layer == 2;
            Vector3 p = default;
            bool found = false;
            for (int i = 0; i < 10 && !found; i++)
                found = Spot(x + (i == 0 ? 0f : R(-2.5f, 2.5f)), z + (i == 0 ? 0f : R(-2.5f, 2.5f)), 0.45f, !far, out p, out _)
                    && (far || !Physics.CheckSphere(p + Vector3.up * Mathf.Max(3.4f, high - 0.3f), broken ? 0.6f : 2.1f, _mask));
            if (!found) return;
            var trunk = new LifeShape(); var live = new LifeShape(); var dry = new LifeShape();
            DesertLifePlants.Palm(_r, high, lean, broken, burnt, trunk, live, dry, out var top);
            float yaw = R(0f, 360f);
            _bins.Add(layer, burnt ? LifeMat.Twig : LifeMat.Bark, trunk, p, yaw);
            _bins.Add(layer, burnt ? LifeMat.Twig : LifeMat.Frond, live, p, yaw);
            _bins.Add(layer, burnt ? LifeMat.Twig : LifeMat.Straw, dry, p, yaw);
            _palms++;
            if (far) return;
            var q = Quaternion.Euler(0f, yaw, 0f);
            // the trunk in two boxes that follow its lean
            Vector3 mid = q * (new Vector3(top.x, 0f, top.z) * 0.25f) + Vector3.up * (high * 0.5f), head = q * top;
            Box("PalmTrunk", p + (Vector3.up * -0.2f + mid) * 0.5f, new Vector3(0.44f, (mid - Vector3.up * -0.2f).magnitude, 0.44f), Quaternion.FromToRotation(Vector3.up, mid - Vector3.up * -0.2f), SurfaceType.Wood);
            Box("PalmTrunk", p + (mid + head) * 0.5f, new Vector3(0.36f, (head - mid).magnitude, 0.36f), Quaternion.FromToRotation(Vector3.up, head - mid), SurfaceType.Wood);
            // what fell from it, and grass round the foot
            for (int i = 0; i < 2; i++)
                if (Near(p, 0.9f, 2.4f, out var at, out var up))
                {
                    var fallen = new LifeShape();
                    DesertLifePlants.Frond(fallen, _r, Vector3.zero, R(0f, 360f), R(2f, 8f), R(1.6f, 2.6f), 0.7f);
                    for (int k = 0; k < fallen.v.Count; k++) { var v = fallen.v[k]; v.y = Mathf.Max(0.02f, v.y * 0.15f + 0.04f); fallen.v[k] = v; }
                    Put(1, LifeMat.Straw, fallen, at, up, 0f);
                }
            for (int i = 0; i < 7; i++) if (Near(p, 0.3f, 1.3f, out var at, out var up)) Put(1, LifeMat.Straw, Pick(_grass), at, up, R(0f, 360f), R(0.8f, 1.3f));
            // undergrowth, so a palm does not stand alone like a pole
            for (int i = 0; i < 2; i++) if (Near(p, 0.8f, 1.8f, out var at, out _)) Bush(at, R(0.5f, 0.9f), Chance(0.3f));
        }

        // ------------------------------------------------------------------------------------------------ tyres, cans, sacks, remains, signs

        private void SetPieces()
        {
            Seed("pieces");
            // tyre stacks and lone tyres
            for (int i = 0; i < 26; i++)
            {
                float x = i < 16 ? R(9f, 46f) : R(-45f, 10f), z = R(-41f, 41f);
                if (!Spot(x, z, 0.45f, true, out var p, out var up)) continue;
                int n = i % 5 == 0 ? 3 : 1;
                for (int k = 0; k < n; k++) Put(1, LifeMat.Rubber, _tyre, p + Vector3.up * (k * 0.215f - 0.05f) + new Vector3(R(-0.06f, 0.06f), 0f, R(-0.06f, 0.06f)), n > 1 ? Vector3.up : up, R(0f, 360f));
                if (n > 1) Box("Tyres", p + Vector3.up * 0.29f, new Vector3(0.7f, 0.62f, 0.7f), Quaternion.identity, SurfaceType.Concrete);
                else if (Near(p, 0.55f, 0.9f, out var q, out var qu)) Put(1, LifeMat.Straw, Pick(_grass), q, qu, R(0f, 360f));
            }
            // fuel cans in twos and threes
            for (int i = 0; i < 16; i++)
            {
                float x = i < 11 ? R(9f, 46f) : R(-44f, -13f), z = R(-40f, 40f);
                if (!Spot(x, z, 0.4f, true, out var p, out var up)) continue;
                float yaw = R(0f, 360f);
                var m = Chance(0.6f) ? LifeMat.Olive : LifeMat.Rust;
                for (int k = 0; k < 1 + _r.Next(3); k++)
                {
                    Vector3 q = p + Quaternion.Euler(0f, yaw, 0f) * new Vector3(R(-0.04f, 0.04f), -0.02f, k * 0.19f);
                    if (k == 2 && Chance(0.6f)) { _bins.Add(1, m, _can20, q + Vector3.up * 0.09f + Vector3.forward * 0.3f, Quaternion.Euler(90f, yaw + 40f, 0f), Vector3.one); continue; }
                    Put(1, m, _can20, q, up, yaw + R(-8f, 8f));
                }
            }
            // drums, standing and fallen
            for (int i = 0; i < 14; i++)
            {
                if (!Spot(R(10f, 45f), R(-40f, 40f), 0.55f, true, out var p, out var up)) continue;
                if (i % 3 != 0) { Drum(p, up); continue; }
                float yaw = R(0f, 360f);
                _bins.Add(1, LifeMat.Rust, _drum, p + Vector3.up * 0.24f + Quaternion.Euler(0f, yaw, 0f) * Vector3.left * 0.43f, Quaternion.Euler(0f, yaw, -90f), Vector3.one);
                Box("Drum", p + Vector3.up * 0.24f, new Vector3(0.86f, 0.52f, 0.52f), Quaternion.Euler(0f, yaw, 0f), SurfaceType.Metal);
            }
            // sacks fallen over, in little heaps
            for (int i = 0; i < 16; i++)
            {
                float x = R(-44f, 44f), z = R(-40f, 40f);
                if (!Spot(x, z, 0.55f, true, out var p, out var up)) continue;
                float yaw = R(0f, 360f);
                Put(1, LifeMat.Cloth, _sack, p - Vector3.up * 0.02f, up, yaw);
                for (int k = 0; k < 1 + _r.Next(3); k++)
                    if (Near(p, 0.3f, 0.75f, out var q, out var qu)) Put(1, LifeMat.Cloth, _sack, q, qu, yaw + R(-60f, 60f), R(0.85f, 1f));
                if (Near(p, 0.5f, 1f, out var s, out var su)) Put(1, LifeMat.Wood, Pick(_plank), s, su, R(0f, 360f));
            }
            // remains of animals
            Vector2[] bones = { new Vector2(9f, -23f), new Vector2(-42f, 9f), new Vector2(41f, 14f), new Vector2(3f, 34f), new Vector2(-15f, -16f) };
            foreach (var b in bones)
                if (Spot(b.x, b.y, 0.9f, false, out var p, out var up)) Put(1, LifeMat.Pale, DesertLifeThings.Skeleton(_r), p - Vector3.up * 0.03f, up, R(0f, 360f));
            Signs();
        }

        /// <summary>Boards on posts: a painted plate with an arrow or stripes, no writing.</summary>
        private void Signs()
        {
            Vector3[] at = { new Vector3(-13f, -20f, 80f), new Vector3(10.5f, -13f, -95f), new Vector3(12f, 11f, 185f), new Vector3(-12.5f, 17f, 10f), new Vector3(33f, -33f, 30f), new Vector3(-28f, -38f, 100f), new Vector3(36f, 36f, -130f), new Vector3(8.6f, 33f, 160f) };
            for (int i = 0; i < at.Length; i++)
            {
                if (!Spot(at[i].x, at[i].y, 0.35f, true, out var p, out _)) continue;
                var q = Quaternion.Euler(R(-4f, 4f), at[i].z, R(-7f, 7f));
                var post = new LifeShape(); var board = new LifeShape(); var mark = new LifeShape();
                post.Block(new Vector3(0f, 0.75f, -0.05f), new Vector3(0.09f, 1.9f, 0.08f), Quaternion.identity, 0.012f, 0.008f, _r);
                if (i % 2 == 0)
                {
                    for (int k = 0; k < 3; k++) board.Block(new Vector3(R(-0.02f, 0.02f), 1.32f + k * 0.14f, 0f), new Vector3(0.92f - k * 0.04f, 0.125f, 0.028f), Quaternion.Euler(0f, 0f, R(-2f, 2f)), 0.006f, 0.008f, _r);
                    mark.Block(new Vector3(-0.08f, 1.46f, 0.018f), new Vector3(0.44f, 0.09f, 0.006f), Quaternion.identity, 0f, 0f, null);
                    var tip = new Vector3(0.34f, 1.46f, 0.022f);
                    mark.Tri(new Vector3(0.14f, 1.58f, 0.022f), new Vector3(0.14f, 1.34f, 0.022f), tip, Vector3.forward);
                }
                else
                {
                    board.Block(new Vector3(0f, 1.45f, 0f), new Vector3(0.66f, 0.66f, 0.02f), Quaternion.Euler(0f, 0f, 45f), 0.005f, 0.006f, _r);
                    for (int k = -1; k <= 1; k++) mark.Block(new Vector3(k * 0.17f, 1.45f, 0.015f), new Vector3(0.07f, 0.46f - Mathf.Abs(k) * 0.2f, 0.006f), Quaternion.Euler(0f, 0f, -35f), 0f, 0f, null);
                }
                _bins.Add(1, LifeMat.Wood, post, p, q, Vector3.one);
                _bins.Add(1, i % 2 == 0 ? LifeMat.Wood : LifeMat.Rust, board, p, q, Vector3.one);
                _bins.Add(1, i % 2 == 0 ? LifeMat.Pale : LifeMat.Metal, mark, p, q, Vector3.one);
                Box("Sign", p + q * new Vector3(0f, 0.75f, -0.05f), new Vector3(0.1f, 1.6f, 0.1f), q, SurfaceType.Wood);
                Rubble(p, 0.2f, 0.9f, 6);
            }
        }

        /// <summary>The torn wire fence where the field ends: it shows where one cannot go.</summary>
        private void Fence()
        {
            Seed("fence");
            Vector2[] corner = { new Vector2(-48.45f, -44.45f), new Vector2(48.45f, -44.45f), new Vector2(48.45f, 44.45f), new Vector2(-48.45f, 44.45f) };
            for (int side = 0; side < 4; side++)
            {
                Vector2 a = corner[side], b = corner[(side + 1) % 4];
                int n = Mathf.RoundToInt((b - a).magnitude / 2.8f);
                Vector3 last = default; bool lastUp = false;
                for (int i = 0; i < n; i++)
                {
                    Vector2 q = Vector2.Lerp(a, b, i / (float)n);
                    var p = new Vector3(q.x, DesertPlan.GroundY(q.x, q.y), q.y);
                    bool gone = Chance(0.09f) || Physics.CheckSphere(p + Vector3.up, 0.25f, _mask);
                    if (gone) { lastUp = false; continue; }
                    bool down = Chance(0.1f);
                    var lean = Quaternion.Euler(R(-9f, 9f) + (down ? 50f : 0f), R(0f, 360f), R(-9f, 9f));
                    var post = new LifeShape();
                    float high = R(1.25f, 1.6f);
                    post.Block(new Vector3(0f, high * 0.5f - 0.2f, 0f), new Vector3(0.09f, high, 0.085f), Quaternion.identity, 0.015f, 0.018f, _r);
                    _bins.Add(1, LifeMat.Twig, post, p, lean, Vector3.one);
                    if (lastUp)
                        for (int w = 0; w < 3; w++)
                        {
                            if (Chance(0.14f)) continue;
                            float h = 0.35f + w * 0.34f, sag = R(0.02f, 0.14f);
                            var wire = new LifeShape();
                            Vector3 from = last + Vector3.up * h, to = p + Vector3.up * h;
                            var path = new Vector3[6]; var rad = new float[6];
                            for (int k = 0; k < 6; k++) { float f = k / 5f; path[k] = Vector3.Lerp(from, to, f) + Vector3.down * (sag * 4f * f * (1f - f)); rad[k] = 0.0045f; }
                            wire.Tube(path, rad, 3);
                            for (int k = 1; k < 9; k++)
                            {
                                float f = k / 9f;
                                Vector3 at = Vector3.Lerp(from, to, f) + Vector3.down * (sag * 4f * f * (1f - f));
                                wire.Tri(at + Vector3.up * 0.028f, at - Vector3.up * 0.006f, at + (to - from).normalized * 0.01f, Vector3.Cross(to - from, Vector3.up));
                                wire.Tri(at - Vector3.up * 0.028f, at + Vector3.up * 0.006f, at + (to - from).normalized * 0.01f, -Vector3.Cross(to - from, Vector3.up));
                            }
                            _bins.World(1, LifeMat.Rust, wire, Vector3.Lerp(from, to, 0.5f));
                        }
                    last = p; lastUp = !down;
                }
            }
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// The map the ground fog lies on, made once when a match starts, over some fifty frames: the height of the ground floor, what stands
    /// on it, how much fog lies where, and where the sky is open. After a wall came down the cells round it are looked at again.
    /// </summary>
    public sealed partial class LR2GroundHaze
    {
        private const int MaxPlaces = 22, Batch = 2048, All = Cells * Cells;

        private sealed class Bank
        {
            public Vector3 place;
            public float radius, thick, sun;
            public bool steam, lamp;
        }

        private readonly List<Bank> _places = new List<Bank>(MaxPlaces);
        private readonly List<Light> _lamps = new List<Light>();
        private float[] _floor, _top, _much, _sky;       // m; m over the floor; 0 to about 1; 0 or 1
        private ushort[] _half;                          // the four of them as the graphics card gets them
        private Vector2 _corner;
        private float _side = 60f, _cell = 60f / Cells, _low, _high;
        private int _foggy, _solid;

        private bool Inside(Vector3 at)
        {
            float x = (at.x - _corner.x) / _cell, z = (at.z - _corner.y) / _cell;
            return x >= 0f && z >= 0f && x < Cells && z < Cells;
        }
        private int CellAt(Vector3 at) => Mathf.Clamp((int)((at.z - _corner.y) / _cell), 0, Cells - 1) * Cells + Mathf.Clamp((int)((at.x - _corner.x) / _cell), 0, Cells - 1);
        private float Floor(Vector3 at) => _floor[CellAt(at)];
        private Vector3 Middle(int i) => new Vector3(_corner.x + (i % Cells + 0.5f) * _cell, _floor[i], _corner.y + (i / Cells + 0.5f) * _cell);

        /// <summary>This point is in the fog or no more than <paramref name="above"/> over the floor of a place that has some.</summary>
        private bool InHaze(Vector3 at, float above)
        {
            if (!Inside(at)) return false;
            int i = CellAt(at);
            float y = at.y - _floor[i];
            return _much[i] > 0.04f && y > -0.6f && y < above;
        }

        /// <summary>Like <see cref="InHaze"/>, but also includes chest-height destruction smoke (<see cref="LR2GroundHaze.AddSmoke"/>) anywhere on the floor grid when active.</summary>
        private bool InHazeOrSmoke(Vector3 at, float above, bool hasSmoke)
        {
            if (!Inside(at)) return false;
            int i = CellAt(at);
            float y = at.y - _floor[i];
            return y > -0.6f && y < above && (_much[i] > 0.03f || hasSmoke);
        }

        private bool Near(Vector3 at, float above)
        {
            for (int k = 0; k < 5; k++)
                if (InHaze(at + new Vector3(k == 1 ? 2f : k == 2 ? -2f : 0f, 0f, k == 3 ? 2f : k == 4 ? -2f : 0f), above)) return true;
            return false;
        }

        // ------------------------------------------------------------------------------------------------ where it lies

        private void FindPlaces()
        {
            var rng = new System.Random(WallBreach.StableHash(gameObject.scene.name) & 0x7FFFFFFF);
            var lamps = new List<Light>();
            foreach (var l in FindObjectsByType<Light>())
            {
                if (!l.enabled || l.intensity <= 0f || (l.type != LightType.Point && l.type != LightType.Spot)) continue;
                // lights with no lamp to be seen are kept out of the fog as well (LR2FillLights)
                if (l.TryGetComponent(out HDAdditionalLightData hd) && !hd.affectsVolumetric) continue;
                if (l.GetComponentInParent<Combatant>() != null) continue;
                lamps.Add(l);
            }
            // a fixed order: the search returns them in any
            lamps.Sort((a, b) => Order(a.transform.position, b.transform.position));
            Shuffle(lamps, rng);
            foreach (var l in lamps)
            {
                if (_places.Count >= 10) break;
                Vector3 p = l.transform.position;
                Vector3 aim = l.type == LightType.Spot && l.transform.forward.y < -0.2f ? l.transform.forward : Vector3.down;
                if (Physics.Raycast(p + aim * 0.35f, aim, out var hit, 9f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    && Add(hit.point, Mathf.Lerp(3.8f, 6f, (float)rng.NextDouble()), false, true, rng)) continue;
            }
            var spots = MapAmbientFx.Instance != null ? MapAmbientFx.Instance.SteamSpots : new List<(Vector3 point, Vector3 normal)>();
            foreach (var (point, normal) in spots)
                if (Physics.Raycast(point + normal * 0.6f, Vector3.down, out var hit, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                {
                    Add(hit.point, 4.5f, true, false, rng);
                    if (_leaks.Count < 6) _leaks.Add(hit.point);
                }

            var tri = NavMesh.CalculateTriangulation();
            int count = tri.indices.Length / 3;
            for (int tries = 0; tries < 260 && count > 0 && _places.Count < MaxPlaces; tries++)
            {
                int t = rng.Next(count) * 3;
                float a = (float)rng.NextDouble(), b = (float)rng.NextDouble();
                if (a + b > 1f) { a = 1f - a; b = 1f - b; }
                Vector3 v0 = tri.vertices[tri.indices[t]], v1 = tri.vertices[tri.indices[t + 1]], v2 = tri.vertices[tri.indices[t + 2]];
                Vector3 p = v0 + (v1 - v0) * a + (v2 - v0) * b;
                if (Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, out var hit, 2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    Add(hit.point, Mathf.Lerp(4.5f, 8f, (float)rng.NextDouble()), false, false, rng);
            }
            _lamps.AddRange(lamps);
        }

        private static int Order(Vector3 a, Vector3 b)
        {
            int c = a.x.CompareTo(b.x);
            if (c == 0) c = a.z.CompareTo(b.z);
            return c != 0 ? c : a.y.CompareTo(b.y);
        }

        private static void Shuffle(List<Light> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private static readonly List<float> s_level = new List<float>(20);

        /// <summary>A bank here, if the floor is level enough and no other lies there already.</summary>
        private bool Add(Vector3 at, float radius, bool steam, bool lamp, System.Random rng)
        {
            foreach (var p in _places)
                if (Mathf.Abs(p.place.y - at.y) < 2f && new Vector2(p.place.x - at.x, p.place.z - at.z).magnitude < (p.radius + radius) * 0.72f) return false;
            s_level.Clear();
            s_level.Add(at.y);
            int asked = 0;
            for (int ring = 0; ring < 2; ring++)
                for (int k = 0; k < 8; k++)
                {
                    float ang = (k + ring * 0.5f) * Mathf.PI / 4f, r = radius * (ring == 0 ? 0.4f : 0.75f);
                    Vector3 from = at + new Vector3(Mathf.Cos(ang) * r, 0.7f, Mathf.Sin(ang) * r);
                    asked++;
                    if (Physics.Raycast(from, Vector3.down, out var hit, 1.6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) s_level.Add(hit.point.y);
                }
            s_level.Sort();
            float floor = s_level[s_level.Count / 2];
            int level = 0;
            foreach (float y in s_level) if (Mathf.Abs(y - floor) < 0.18f) level++;
            if (level < (asked + 1) * 0.6f) return false;
            _places.Add(new Bank
            {
                place = new Vector3(at.x, floor, at.z), radius = radius, steam = steam, lamp = lamp,
                thick = (steam ? 1.1f : lamp ? 1.0f : 0.72f) * (0.85f + 0.3f * (float)rng.NextDouble()),
                sun = Sun(new Vector3(at.x, floor, at.z), radius),
            });
            return true;
        }

        /// <summary>The share of a place the sun reaches when the match starts (names the pictures; the light itself comes from the shadow maps).</summary>
        private static float Sun(Vector3 place, float radius)
        {
            var weather = WeatherSystem.Instance;
            var sun = weather != null && weather.SunLight != null ? weather.SunLight : RenderSettings.sun;
            if (sun == null) return LR2Audio.IsIndoors(place + Vector3.up) ? 0f : 1f;
            Vector3 to = -sun.transform.forward;
            if (to.y <= 0.02f) return 0f;
            int free = 0;
            for (int k = 0; k < 5; k++)
            {
                float ang = k * Mathf.PI / 2f, r = k == 4 ? 0f : radius * 0.5f;
                Vector3 from = place + new Vector3(Mathf.Cos(ang) * r, 0.35f, Mathf.Sin(ang) * r);
                if (!Physics.Raycast(from, to, 120f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) free++;
            }
            return free / 5f;
        }

        // ------------------------------------------------------------------------------------------------ the survey

        private NativeArray<RaycastCommand> _rays;
        private NativeArray<RaycastHit> _rayHits;
        private NativeArray<OverlapBoxCommand> _boxes;
        private NativeArray<ColliderHit> _boxHits;

        private void DropSurvey()
        {
            if (_rays.IsCreated) _rays.Dispose();
            if (_rayHits.IsCreated) _rayHits.Dispose();
            if (_boxes.IsCreated) _boxes.Dispose();
            if (_boxHits.IsCreated) _boxHits.Dispose();
        }

        // what stands on a cell is asked at four heights: middle and half height over the floor, and how high it counts then
        private static readonly float[] s_mid = { 0.34f, 0.80f, 1.60f, 2.75f }, s_tall = { 0.13f, 0.20f, 0.30f, 0.25f }, s_as = { 0.45f, 1.0f, 2.2f, 60f };

        private IEnumerator Survey()
        {
            _floor = new float[All]; _top = new float[All]; _much = new float[All]; _sky = new float[All]; _half = new ushort[All * 4];
            var tri = NavMesh.CalculateTriangulation();
            Vector3 lo = Vector3.one * float.MaxValue, hi = Vector3.one * float.MinValue;
            foreach (var v in tri.vertices) { lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v); }
            bool walkable = tri.indices.Length >= 3;
            if (!walkable)
            {
                Vector3 eye = LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewPosition : Vector3.up;
                float y = Physics.Raycast(eye, Vector3.down, out var under, 10f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? under.point.y : eye.y - 1.65f;
                lo = new Vector3(eye.x - 26f, y, eye.z - 26f); hi = new Vector3(eye.x + 26f, y, eye.z + 26f);
            }
            _side = Mathf.Clamp(Mathf.Max(hi.x - lo.x, hi.z - lo.z) + 6f, 40f, 110f);
            _cell = _side / Cells;
            _corner = new Vector2((lo.x + hi.x - _side) * 0.5f, (lo.z + hi.z - _side) * 0.5f);

            // the lowest walkable height of every cell
            for (int i = 0; i < All; i++) _floor[i] = walkable ? float.MaxValue : lo.y;
            for (int t = 0; t + 2 < tri.indices.Length; t += 3) Walkable(tri.vertices[tri.indices[t]], tri.vertices[tri.indices[t + 1]], tri.vertices[tri.indices[t + 2]]);
            yield return null;
            // a roof or a container is walkable too: the ground floor is the height most of the map has, and up to 2 m over it
            var bins = new int[Mathf.Clamp(Mathf.CeilToInt((hi.y - lo.y) * 4f) + 2, 2, 400)];
            foreach (float y in _floor) if (y < 1e9f) bins[Mathf.Clamp((int)((y - lo.y) * 4f), 0, bins.Length - 1)]++;
            int most = 0;
            for (int i = 1; i < bins.Length; i++) if (bins[i] > bins[most]) most = i;
            float ceiling = lo.y + most * 0.25f + 2f;
            // everywhere else (walls, crates, corners) the height of the nearest walkable cell
            var queue = new int[All];
            var steps = new byte[All];
            int head = 0, tail = 0;
            for (int i = 0; i < All; i++) if (_floor[i] <= ceiling) queue[tail++] = i; else { _floor[i] = float.MaxValue; steps[i] = 255; }
            while (head < tail)
            {
                int i = queue[head++], x = i % Cells, z = i / Cells;
                byte next = (byte)Mathf.Min(254, steps[i] + 1);
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), nz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (nx < 0 || nz < 0 || nx >= Cells || nz >= Cells) continue;
                    int j = nz * Cells + nx;
                    if (steps[j] != 255) continue;
                    steps[j] = next; _floor[j] = _floor[i]; queue[tail++] = j;
                }
            }
            yield return null;

            // the real floor (the walkable mesh is some centimetres off), the sky, and what stands there
            _rays = new NativeArray<RaycastCommand>(Batch * 2, Allocator.Persistent);
            _rayHits = new NativeArray<RaycastHit>(Batch * 2, Allocator.Persistent);
            _boxes = new NativeArray<OverlapBoxCommand>(Batch, Allocator.Persistent);
            _boxHits = new NativeArray<ColliderHit>(Batch, Allocator.Persistent);
            var query = new QueryParameters(LR2Layers.EnvironmentMask, false, QueryTriggerInteraction.Ignore, false);
            var ask = new List<int>(All / 4);
            for (int start = 0; start < All; start += Batch)
            {
                int n = Mathf.Min(Batch, All - start);
                for (int k = 0; k < n; k++)
                {
                    Vector3 p = Middle(start + k);
                    _rays[k] = new RaycastCommand(p + Vector3.up * 0.9f, Vector3.down, query, 1.5f);
                    _rays[n + k] = new RaycastCommand(p + Vector3.up * 0.6f, Vector3.up, query, 40f);
                    _boxes[k] = new OverlapBoxCommand(p + Vector3.up * 1.6f, new Vector3(_cell * 0.45f, 1.38f, _cell * 0.45f), Quaternion.identity, query);
                }
                var rays = RaycastCommand.ScheduleBatch(_rays.GetSubArray(0, n * 2), _rayHits.GetSubArray(0, n * 2), 64, 1);
                var boxes = OverlapBoxCommand.ScheduleBatch(_boxes.GetSubArray(0, n), _boxHits.GetSubArray(0, n), 64, 1);
                JobHandle.CombineDependencies(rays, boxes).Complete();
                for (int k = 0; k < n; k++)
                {
                    int i = start + k;
                    var down = _rayHits[k];
                    if (down.distance > 0f && Mathf.Abs(down.point.y - _floor[i]) < 0.3f) _floor[i] = down.point.y;
                    _sky[i] = _rayHits[n + k].distance > 0f ? 0f : 1f;
                    if (Hit(_boxHits[k])) ask.Add(i);
                }
                yield return null;
            }
            for (int start = 0; start < ask.Count; start += Batch / 4)
            {
                int n = Mathf.Min(Batch / 4, ask.Count - start);
                for (int k = 0; k < n; k++)
                    for (int h = 0; h < 4; h++)
                        _boxes[k * 4 + h] = new OverlapBoxCommand(Middle(ask[start + k]) + Vector3.up * s_mid[h], new Vector3(_cell * 0.45f, s_tall[h], _cell * 0.45f), Quaternion.identity, query);
                OverlapBoxCommand.ScheduleBatch(_boxes.GetSubArray(0, n * 4), _boxHits.GetSubArray(0, n * 4), 64, 1).Complete();
                for (int k = 0; k < n; k++)
                {
                    // something that hangs (a pipe, a lintel) does not stop the air at the floor
                    float top = 0f;
                    for (int h = 0; h < 4 && Hit(_boxHits[k * 4 + h]); h++) top = s_as[h];
                    _top[ask[start + k]] = top;
                }
                if ((start / (Batch / 4)) % 3 == 2) yield return null;
            }
            DropSurvey();
            yield return null;

            yield return SpreadBanks(steps);
            yield return null;
            KeepLampsOfThisFloor();
            _low = float.MaxValue; _high = float.MinValue;
            for (int i = 0; i < All; i++)
            {
                if (_top[i] > 0.2f) _solid++;
                if (_much[i] <= 0.01f) continue;
                _foggy++;
                _low = Mathf.Min(_low, _floor[i]); _high = Mathf.Max(_high, _floor[i]);
            }
            if (_foggy == 0) { _low = lo.y; _high = lo.y; }
            for (int i = 0; i < All; i++) { Pack(i); if (i == All / 2) yield return null; }
            _ground = new Texture2D(Cells, Cells, TextureFormat.RGBAHalf, false, true) { name = "LR2 fog ground", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            _ground.SetPixelData(_half, 0);
            _ground.Apply(false, false);
            _crest = Crest();
        }

        private const int CrestCells = 32;

        /// <summary>The highest floor within four metres of a place, coarse: tells the walk through the layer how high it may have to begin.</summary>
        private Texture2D Crest()
        {
            const int Block = Cells / CrestCells;
            var high = new float[CrestCells * CrestCells];
            for (int i = 0; i < high.Length; i++) high[i] = float.MinValue;
            for (int i = 0; i < All; i++)
            {
                int j = i / Cells / Block * CrestCells + i % Cells / Block;
                high[j] = Mathf.Max(high[j], _floor[i]);
            }
            int reach = Mathf.CeilToInt(3.9f / (Block * _cell));
            var px = new ushort[high.Length];
            for (int z = 0; z < CrestCells; z++)
                for (int x = 0; x < CrestCells; x++)
                {
                    float top = float.MinValue;
                    for (int nz = Mathf.Max(0, z - reach); nz <= Mathf.Min(CrestCells - 1, z + reach); nz++)
                        for (int nx = Mathf.Max(0, x - reach); nx <= Mathf.Min(CrestCells - 1, x + reach); nx++) top = Mathf.Max(top, high[nz * CrestCells + nx]);
                    px[z * CrestCells + x] = Mathf.FloatToHalf(top);
                }
            var t = new Texture2D(CrestCells, CrestCells, TextureFormat.RHalf, false, true) { name = "LR2 fog crest", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
            t.SetPixelData(px, 0);
            t.Apply(false, true);
            return t;
        }

        internal static bool Hit(ColliderHit h) => h.collider != null;

        private void Pack(int i)
        {
            _half[i * 4] = Mathf.FloatToHalf(_floor[i]);
            _half[i * 4 + 1] = Mathf.FloatToHalf(_top[i]);
            _half[i * 4 + 2] = Mathf.FloatToHalf(_much[i]);
            _half[i * 4 + 3] = Mathf.FloatToHalf(_sky[i]);
        }

        private void Walkable(Vector3 a, Vector3 b, Vector3 c)
        {
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(d) < 1e-6f) return;
            int x0 = Mathf.Max(0, (int)((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - _corner.x) / _cell)), x1 = Mathf.Min(Cells - 1, (int)((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - _corner.x) / _cell));
            int z0 = Mathf.Max(0, (int)((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - _corner.y) / _cell)), z1 = Mathf.Min(Cells - 1, (int)((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - _corner.y) / _cell));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = _corner.x + (x + 0.5f) * _cell, pz = _corner.y + (z + 0.5f) * _cell;
                    float u = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / d, v = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / d, w = 1f - u - v;
                    if (u < -0.001f || v < -0.001f || w < -0.001f) continue;
                    int i = z * Cells + x;
                    _floor[i] = Mathf.Min(_floor[i], u * a.y + v * b.y + w * c.y);
                }
        }

        /// <summary>How much fog lies where: from each place outwards as one walks, so it ends at walls and comes out of doors.</summary>
        private IEnumerator SpreadBanks(byte[] steps)
        {
            _places.RemoveAll(b => !Inside(b.place) || Mathf.Abs(b.place.y - Floor(b.place)) > 0.6f);       // an upper storey: no fog there
            var dist = new float[All];
            var queue = new Queue<int>(4096);
            var seen = new List<int>(4096);
            int spread = 0;
            for (int i = 0; i < All; i++) dist[i] = float.MaxValue;
            foreach (var bank in _places)
            {
                float reach = bank.radius * 1.5f;
                int from = CellAt(bank.place);
                dist[from] = 0f; seen.Add(from); queue.Enqueue(from);
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue(), x = i % Cells, z = i / Cells;
                    for (int k = 0; k < 8; k++)
                    {
                        int dx = k < 3 ? k - 1 : k < 6 ? k - 4 : k == 6 ? -1 : 1, dz = k < 3 ? -1 : k < 6 ? 1 : 0;
                        int nx = x + dx, nz = z + dz;
                        if (nx < 0 || nz < 0 || nx >= Cells || nz >= Cells) continue;
                        int j = nz * Cells + nx;
                        float d = dist[i] + (dx != 0 && dz != 0 ? 1.4142f : 1f) * _cell;
                        if (d >= reach || d >= dist[j] - 1e-4f || _top[j] > 0.2f || Mathf.Abs(_floor[j] - _floor[i]) > 0.35f) continue;
                        if (dist[j] == float.MaxValue) seen.Add(j);
                        dist[j] = d;
                        queue.Enqueue(j);
                    }
                }
                foreach (int i in seen)
                {
                    // ragged: here it reaches farther, there less far
                    float far = dist[i] / (reach * (0.62f + 0.38f * Smooth(i % Cells * _cell / 2.3f, i / Cells * _cell / 2.3f, 29)));
                    _much[i] = Mathf.Max(_much[i], bank.thick * Mathf.SmoothStep(0f, 1f, (1f - far) * 1.5f));
                    dist[i] = float.MaxValue;
                }
                seen.Clear();
                if (++spread % 2 == 0) yield return null;       // about a millisecond each
            }
            yield return null;
            // thin remains between the banks, on about a third of the open floor; nothing where nobody can walk
            for (int i = 0; i < All; i++)
            {
                int x = i % Cells, z = i / Cells;
                int rim = Mathf.Min(Mathf.Min(x, z), Mathf.Min(Cells - 1 - x, Cells - 1 - z));
                if (_top[i] > 0.2f || rim < 2) { _much[i] = 0f; continue; }
                float n = 0.65f * Smooth(x * _cell / 8.5f, z * _cell / 8.5f, 5) + 0.35f * Smooth(x * _cell / 3.1f, z * _cell / 3.1f, 17);
                float thin = 0.42f * Mathf.SmoothStep(0f, 1f, (n - 0.50f) / 0.22f);
                _much[i] = Mathf.Max(_much[i], thin) * Mathf.Clamp01(1.4f - steps[i] / 6f) * Mathf.Clamp01((rim - 1) / 6f);
            }
            yield return null;
            // soft over a cell or two, not into walls
            var soft = new float[All];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int z = 1; z < Cells - 1; z++)
                    for (int x = 1; x < Cells - 1; x++)
                    {
                        int i = z * Cells + x;
                        soft[i] = _top[i] > 0.2f ? 0f : Around(i, _much);
                    }
                (soft, _much) = (_much, soft);
                yield return null;
            }
            // the faces of walls and crates have the fog of the cells beside them
            for (int pass = 0; pass < 2; pass++)
            {
                System.Array.Copy(_much, soft, All);
                for (int z = 1; z < Cells - 1; z++)
                    for (int x = 1; x < Cells - 1; x++) { int i = z * Cells + x; if (_top[i] > 0.2f && _much[i] <= 0f) soft[i] = Beside(i, _much); }
                (soft, _much) = (_much, soft);
            }
            // the sky ends softly at a roof's edge
            for (int pass = 0; pass < 3; pass++)
            {
                yield return null;
                for (int z = 1; z < Cells - 1; z++)
                    for (int x = 1; x < Cells - 1; x++) { int i = z * Cells + x; soft[i] = _top[i] > 0.2f ? _sky[i] : Around(i, _sky); }
                (soft, _sky) = (_sky, soft);
            }
        }

        /// <summary>Mean of a cell and its free neighbours.</summary>
        private float Around(int i, float[] of)
        {
            float sum = of[i] * 2f, n = 2f;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int j = i + dz * Cells + dx;
                    if (j == i || _top[j] > 0.2f) continue;
                    sum += of[j]; n += 1f;
                }
            return sum / n;
        }

        /// <summary>Mean of the neighbours of a solid cell that have something.</summary>
        private static float Beside(int i, float[] of)
        {
            float sum = 0f, n = 0f;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++) { float v = of[i + dz * Cells + dx]; if (v > 0f) { sum += v; n += 1f; } }
            return n > 0f ? sum / n : 0f;
        }

        /// <summary>Lamps of an upper storey do not shine through its floor onto the fog.</summary>
        private void KeepLampsOfThisFloor()
        {
            for (int n = _lamps.Count - 1; n >= 0; n--)
            {
                var l = _lamps[n];
                bool reaches = false;
                if (l != null && Inside(l.transform.position))
                {
                    Vector3 at = l.transform.position;
                    for (int k = 0; k < 17 && !reaches; k++)
                    {
                        float ang = k * Mathf.PI / 4f, r = k == 0 ? 0f : k <= 8 ? 1.2f : 3f;
                        Vector3 p = at + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                        if (!Inside(p)) continue;
                        p.y = Floor(p) + 0.35f;
                        Vector3 to = p - at;
                        float d = to.magnitude;
                        if (d < 0.6f) reaches = true;
                        else if (d < l.range) reaches = !Physics.Raycast(at + to / d * 0.45f, to / d, d - 0.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                    }
                }
                if (!reaches) _lamps.RemoveAt(n);
            }
        }

        // ------------------------------------------------------------------------------------------------ when something fell

        private struct Again { public Vector3 at; public float reach, when; public int next; }
        private readonly List<Again> _again = new List<Again>(24);
        private bool _changed;
        private float _nextUpload;

        /// <summary>A blast or a wall that landed: the cells there are looked at again when the pieces have come to rest.</summary>
        private void LookAgain(Vector3 at, float reach)
        {
            for (int i = 0; i < _again.Count; i++)
                if (_again[i].next == 0 && (_again[i].at - at).sqrMagnitude < 1.5f)
                {
                    var a = _again[i];
                    a.when = Time.time + 1.2f; a.reach = Mathf.Max(a.reach, Mathf.Min(reach, 4f));
                    _again[i] = a;
                    return;
                }
            if (_again.Count < 24) _again.Add(new Again { at = at, reach = Mathf.Clamp(reach, 1.5f, 4f), when = Time.time + 1.2f });
        }

        private void CheckAgain()
        {
            if (_again.Count > 0 && Time.time >= _again[0].when)
            {
                var a = _again[0];
                int wide = Mathf.CeilToInt(a.reach / _cell), across = wide * 2 + 1, mid = CellAt(a.at), cx = mid % Cells, cz = mid / Cells;
                int stop = Mathf.Min(a.next + 40, across * across);         // about 0.1 ms a frame
                for (; a.next < stop; a.next++)
                {
                    int x = cx + a.next % across - wide, z = cz + a.next / across - wide;
                    if (x < 2 || z < 2 || x >= Cells - 2 || z >= Cells - 2) continue;
                    int i = z * Cells + x;
                    float top = 0f;
                    Vector3 p = Middle(i);
                    for (int h = 0; h < 4 && Physics.CheckBox(p + Vector3.up * s_mid[h], new Vector3(_cell * 0.45f, s_tall[h], _cell * 0.45f), Quaternion.identity, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore); h++) top = s_as[h];
                    if (Mathf.Abs(top - _top[i]) < 0.01f) continue;
                    bool opened = _top[i] > 0.2f && top <= 0.2f;
                    _top[i] = top;
                    if (opened) _much[i] = Mathf.Max(0.25f, Around(i, _much));       // the fog comes through the hole
                    else if (top > 0.2f) _much[i] = Beside(i, _much);
                    Pack(i);
                    _changed = true;
                }
                if (a.next >= across * across) _again.RemoveAt(0); else _again[0] = a;
            }
            if (!_changed || Time.time < _nextUpload) return;
            _changed = false;
            _nextUpload = Time.time + 0.4f;
            _ground.SetPixelData(_half, 0);
            _ground.Apply(false, false);
        }

        // ------------------------------------------------------------------------------------------------ made once

        private void MakeMaps()
        {
            _air = Map("air a", Cells, RenderTextureFormat.ARGBHalf); _airNext = Map("air b", Cells, RenderTextureFormat.ARGBHalf);
            _press = Map("press a", Cells, RenderTextureFormat.RFloat); _pressNext = Map("press b", Cells, RenderTextureFormat.RFloat);
            _source = Map("source", Cells, RenderTextureFormat.RFloat);
            _fill = Map("fill a", Cells, RenderTextureFormat.RGHalf); _fillNext = Map("fill b", Cells, RenderTextureFormat.RGHalf);
            _shift = Map("shift a", Cells, RenderTextureFormat.ARGBHalf); _shiftNext = Map("shift b", Cells, RenderTextureFormat.ARGBHalf);
            _smoke = Map("smoke a", Cells, RenderTextureFormat.ARGBHalf); _smokeNext = Map("smoke b", Cells, RenderTextureFormat.ARGBHalf);
            _light = Map("light", LightCells, RenderTextureFormat.ARGBHalf); _lightFrom = Map("light from", LightCells, RenderTextureFormat.ARGBHalf);
        }

        private static RenderTexture Map(string name, int cells, RenderTextureFormat format)
        {
            var t = new RenderTexture(cells, cells, 0, format, RenderTextureReadWrite.Linear)
            { name = "LR2 fog " + name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, useMipMap = false, hideFlags = HideFlags.DontSave };
            t.Create();
            return t;
        }

        private static Mesh Box()
        {
            var m = new Mesh { name = "LR2 fog box", hideFlags = HideFlags.DontSave };
            const float h = 0.5f;
            m.vertices = new[]
            {
                new Vector3(-h, -h, -h), new Vector3(h, -h, -h), new Vector3(h, h, -h), new Vector3(-h, h, -h),
                new Vector3(-h, -h, h), new Vector3(h, -h, h), new Vector3(h, h, h), new Vector3(-h, h, h),
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 1, 2, 6, 1, 6, 5, 0, 4, 7, 0, 7, 3 };
            m.RecalculateBounds();
            return m;
        }

        internal const int NoiseCells = 64;

        /// <summary>The wisps, 64 x 64 x 64, repeats without a seam: red soft clumps in three sizes, green billows (round, with thin gaps). On a worker thread.</summary>
        internal static byte[] MakeNoise()
        {
            const int S = NoiseCells;
            var a = new float[S * S * S];
            var b = new float[S * S * S];
            for (int z = 0, i = 0; z < S; z++)
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++, i++)
                    {
                        float fx = (x + 0.5f) / S, fy = (y + 0.5f) / S, fz = (z + 0.5f) / S;
                        a[i] = Gradient(fx, fy, fz, 4, 3) + 0.5f * Gradient(fx, fy, fz, 8, 11) + 0.25f * Gradient(fx, fy, fz, 16, 23);
                        b[i] = -(Cellular(fx, fy, fz, 5, 31) + 0.5f * Cellular(fx, fy, fz, 11, 47));
                    }
            Spread(a);
            Spread(b);
            var px = new byte[S * S * S * 2];
            for (int i = 0; i < a.Length; i++) { px[i * 2] = (byte)(a[i] * 255f); px[i * 2 + 1] = (byte)(b[i] * 255f); }
            return px;
        }

        /// <summary>So that the lowest and the highest fiftieth end at 0 and 1.</summary>
        private static void Spread(float[] v)
        {
            var s = (float[])v.Clone();
            System.Array.Sort(s);
            float lo = s[s.Length / 50], hi = s[s.Length - 1 - s.Length / 50];
            for (int i = 0; i < v.Length; i++) v[i] = Mathf.Clamp01((v[i] - lo) / (hi - lo));
        }

        private static uint Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 1440662683 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                h = (h ^ (h >> 15)) * 2246822519u;
                return h ^ (h >> 16);
            }
        }

        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        private static float Slope(int x, int y, int z, int period, int seed, float dx, float dy, float dz)
        {
            uint h = Hash(x % period, y % period, z % period, seed) % 12u;
            // the twelve edges of a cube
            float p = h < 4 ? dx : h < 8 ? dx : dy, q = h < 4 ? dy : dz;
            return ((h & 1) == 0 ? p : -p) + ((h & 2) == 0 ? q : -q);
        }

        private static float Gradient(float x, float y, float z, int period, int seed)
        {
            x *= period; y *= period; z *= period;
            int ix = (int)x, iy = (int)y, iz = (int)z;
            float fx = x - ix, fy = y - iy, fz = z - iz, u = Fade(fx), v = Fade(fy), w = Fade(fz);
            float n00 = Mathf.Lerp(Slope(ix, iy, iz, period, seed, fx, fy, fz), Slope(ix + 1, iy, iz, period, seed, fx - 1f, fy, fz), u);
            float n10 = Mathf.Lerp(Slope(ix, iy + 1, iz, period, seed, fx, fy - 1f, fz), Slope(ix + 1, iy + 1, iz, period, seed, fx - 1f, fy - 1f, fz), u);
            float n01 = Mathf.Lerp(Slope(ix, iy, iz + 1, period, seed, fx, fy, fz - 1f), Slope(ix + 1, iy, iz + 1, period, seed, fx - 1f, fy, fz - 1f), u);
            float n11 = Mathf.Lerp(Slope(ix, iy + 1, iz + 1, period, seed, fx, fy - 1f, fz - 1f), Slope(ix + 1, iy + 1, iz + 1, period, seed, fx - 1f, fy - 1f, fz - 1f), u);
            return Mathf.Lerp(Mathf.Lerp(n00, n10, v), Mathf.Lerp(n01, n11, v), w);
        }

        /// <summary>Distance to the nearest of scattered points, one in every cell.</summary>
        private static float Cellular(float x, float y, float z, int period, int seed)
        {
            x *= period; y *= period; z *= period;
            int ix = (int)x, iy = (int)y, iz = (int)z;
            float best = 9f;
            for (int dz = -1; dz <= 1; dz++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        uint h = Hash((ix + dx + period) % period, (iy + dy + period) % period, (iz + dz + period) % period, seed);
                        float px = ix + dx + (h & 1023) / 1023f - x, py = iy + dy + ((h >> 10) & 1023) / 1023f - y, pz = iz + dz + ((h >> 20) & 1023) / 1023f - z;
                        best = Mathf.Min(best, px * px + py * py + pz * pz);
                    }
            return Mathf.Sqrt(best);
        }

        /// <summary>Plain smooth noise of the floor, 0 to 1.</summary>
        private static float Smooth(float x, float y, int seed)
        {
            int ix = (int)x, iy = (int)y;
            float u = Fade(x - ix), v = Fade(y - iy);
            static float At(int a, int b, int s) => (Hash(a, b, 0, s) & 0xFFFF) / 65535f;
            return Mathf.Lerp(Mathf.Lerp(At(ix, iy, seed), At(ix + 1, iy, seed), u), Mathf.Lerp(At(ix, iy + 1, seed), At(ix + 1, iy + 1, seed), u), v);
        }
    }
}

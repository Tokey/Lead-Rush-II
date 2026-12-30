using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using Unity.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    // Which places of the map are solid, one bit for each cube of 0.2 m: asked from the colliders while the match starts (large boxes first, only those
    // that touch something are looked at closer), and asked again round every place that broke.
    public sealed partial class LR2DustSim
    {
        private const float LevelCell = 0.2f;
        private const int Batch = 8192;

        private ComputeBuffer _level;
        private uint[] _bits;
        private Vector3Int _levelN;
        private Vector3 _levelCorner;
        private int _solid;
        private bool _lookAgain;
        private NativeArray<OverlapBoxCommand> _ask;
        private NativeArray<ColliderHit> _hits;

        private void DropSurvey()
        {
            if (_ask.IsCreated) _ask.Dispose();
            if (_hits.IsCreated) _hits.Dispose();
        }

        private static readonly QueryParameters s_query = new QueryParameters(LR2Layers.EnvironmentMask, false, QueryTriggerInteraction.Ignore, false);

        private IEnumerator SurveyAll()
        {
            var tri = NavMesh.CalculateTriangulation();
            Vector3 lo = Vector3.one * float.MaxValue, hi = Vector3.one * float.MinValue;
            foreach (var v in tri.vertices) { lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v); }
            if (tri.vertices.Length == 0)
            {
                Vector3 eye = LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewPosition : Vector3.up;
                lo = eye - new Vector3(26f, 1.65f, 26f); hi = eye + new Vector3(26f, 1f, 26f);
            }
            float wide = Mathf.Min(hi.x - lo.x + 14f, 120f), deep = Mathf.Min(hi.z - lo.z + 14f, 120f);
            _levelN = new Vector3Int(Eights(wide), Eights(Mathf.Clamp(hi.y - lo.y + 9f, 12f, 20f)), Eights(deep));
            _levelCorner = new Vector3((lo.x + hi.x - _levelN.x * LevelCell) * 0.5f, lo.y - 0.9f, (lo.z + hi.z - _levelN.z * LevelCell) * 0.5f);
            _bits = new uint[(_levelN.x * _levelN.y * _levelN.z + 31) / 32];
            _level = new ComputeBuffer(_bits.Length, 4) { name = "LR2 dust level" };
            _ask = new NativeArray<OverlapBoxCommand>(Batch, Allocator.Persistent);
            _hits = new NativeArray<ColliderHit>(Batch * 4, Allocator.Persistent);

            // the city is large: at one batch a frame this took over a minute there, and until then nothing in it had dust
            long budget = City.CityEventHost.Instance != null ? 5 : 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var now = new List<int>(32768);
            var next = new List<int>(262144);
            for (int z = 0; z < _levelN.z; z += 8) for (int y = 0; y < _levelN.y; y += 8) for (int x = 0; x < _levelN.x; x += 8) now.Add(Pack(x, y, z));
            for (int size = 8; size >= 1; size /= 2)
            {
                next.Clear();
                for (int start = 0; start < now.Count; start += Batch)
                {
                    int n = Mathf.Min(Batch, now.Count - start);
                    for (int k = 0; k < n; k++) _ask[k] = BoxOf(now[start + k], size);
                    OverlapBoxCommand.ScheduleBatch(_ask.GetSubArray(0, n), _hits.GetSubArray(0, n), 128, 1).Complete();
                    for (int k = 0; k < n; k++)
                    {
                        if (!Hit(_hits[k])) continue;
                        int p = now[start + k];
                        if (size == 1) { Set(p, true); _solid++; continue; }
                        int h = size / 2;
                        for (int c = 0; c < 8; c++) next.Add(p + Pack((c & 1) * h, ((c >> 1) & 1) * h, (c >> 2) * h));
                    }
                    if (clock.ElapsedMilliseconds >= budget) { yield return null; clock.Restart(); }
                }
                (now, next) = (next, now);
            }
            _level.SetData(_bits);
        }

        private static int Eights(float metres) => Mathf.Clamp(Mathf.CeilToInt(metres / LevelCell / 8f), 2, 80) * 8;
        private static int Pack(int x, int y, int z) => x | y << 10 | z << 20;
        private static bool Hit(ColliderHit h) => LR2GroundHaze.Hit(h);

        private OverlapBoxCommand BoxOf(int p, int size)
        {
            float half = size * LevelCell * 0.5f;
            Vector3 at = _levelCorner + new Vector3(p & 1023, (p >> 10) & 1023, p >> 20) * LevelCell + Vector3.one * half;
            // a little smaller: a wall that only touches a cell from outside does not fill it
            return new OverlapBoxCommand(at, Vector3.one * (size == 1 ? half * 0.7f : half), Quaternion.identity, s_query);
        }

        /// <summary>True when this changed something.</summary>
        private bool Set(int p, bool solid)
        {
            int i = (p & 1023) + _levelN.x * (((p >> 10) & 1023) + _levelN.y * (p >> 20));
            uint bit = 1u << (i & 31);
            if ((_bits[i >> 5] & bit) != 0 == solid) return false;
            _bits[i >> 5] ^= bit;
            return true;
        }

        // ------------------------------------------------------------------------------------------------ after a break

        private struct Region { public Bounds box; public float when; public int turn; }
        private readonly List<Region> _regions = new List<Region>(16);
        private readonly List<Bounds> _broken = new List<Bounds>(48);      // every place that ever broke in this match: a jump in a replay may close it again
        private static readonly float[] s_after = { 0.10f, 0.35f, 1.0f, 2.8f, 7f };

        /// <summary>Something solid went away or came to rest here.</summary>
        private void Broken(Bounds b)
        {
            b.Expand(0.8f);
            bool known = false;
            for (int i = 0; i < _regions.Count && !known; i++)
            {
                var r = _regions[i];
                if (!r.box.Intersects(b) || r.box.size.x + b.size.x > 16f || r.box.size.z + b.size.z > 16f) continue;
                r.box.Encapsulate(b);
                if (r.turn > 1) { r.turn = 1; r.when = Time.time + s_after[1]; }
                _regions[i] = r;
                known = true;
            }
            if (!known) _regions.Add(new Region { box = b, when = Time.time + s_after[0] });
            for (int i = 0; i < _broken.Count; i++)
                if (_broken[i].Intersects(b) && _broken[i].size.x + b.size.x < 16f && _broken[i].size.z + b.size.z < 16f) { var o = _broken[i]; o.Encapsulate(b); _broken[i] = o; return; }
            if (_broken.Count < 48) _broken.Add(b);
        }

        /// <summary>A replay set a wall to another moment without a sound: the place is looked at again, once now and once a little later.</summary>
        private void OnRedrawn(CellWall wall, bool quiet)
        {
            if (!quiet || wall == null || wall.AsBuilt == null) return;       // in play the effects of the break tell it
            var b = wall.AsBuilt.bounds;
            b.Expand(0.4f);
            _regions.Add(new Region { box = b, when = Time.time + 0.02f, turn = s_after.Length - 2 });
        }

        /// <summary>These cells of a wall are gone at this moment: the first jet goes through the hole already.</summary>
        private void Gone(List<Vector3> places, Vector3 through)
        {
            int slice = _levelN.x * _levelN.y, first = int.MaxValue, last = -1;
            foreach (var at in places)
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 q = (at + through * (k * 0.13f) - _levelCorner) / LevelCell;
                    if (q.x < 0f || q.y < 0f || q.z < 0f || q.x >= _levelN.x || q.y >= _levelN.y || q.z >= _levelN.z) continue;
                    if (!Set(Pack((int)q.x, (int)q.y, (int)q.z), false)) continue;
                    first = Mathf.Min(first, (int)q.z * slice / 32);
                    last = Mathf.Max(last, ((int)q.z + 1) * slice / 32 + 1);
                }
            if (last < 0) return;
            last = Mathf.Min(last, _bits.Length);
            _level.SetData(_bits, first, first, last - first);
            _lookAgain = true;
        }

        /// <summary>All places that broke at some time are looked at again (after a jump).</summary>
        private void AllAgain()
        {
            _regions.Clear();
            for (int i = 0; i < _broken.Count; i++) _regions.Add(new Region { box = _broken[i], when = Time.time + 0.02f + i * 0.01f, turn = s_after.Length - 2 });
        }

        private int _regionAt = -1;       // the first cell of the next part of the region that is being asked, or below 0
        private Region _regionNow;
        private bool _flipped;
        private readonly List<int> _cells = new List<int>(16384);

        /// <summary>At most two thousand small boxes a frame.</summary>
        private void Changed()
        {
            if (_regionAt < 0)
            {
                int due = -1;
                for (int i = 0; i < _regions.Count; i++) if (_regions[i].when <= Time.time && (due < 0 || _regions[i].when < _regions[due].when)) due = i;
                if (due < 0) return;
                _regionNow = _regions[due];
                var r = _regionNow;
                if (++r.turn >= s_after.Length) _regions.RemoveAt(due);
                else { r.when = Time.time + s_after[r.turn] - s_after[r.turn - 1]; _regions[due] = r; }
                _cells.Clear();
                _flipped = false;
                Vector3 lo = (_regionNow.box.min - _levelCorner) / LevelCell, hi = (_regionNow.box.max - _levelCorner) / LevelCell;
                int x0 = Mathf.Clamp(Mathf.FloorToInt(lo.x), 0, _levelN.x), x1 = Mathf.Clamp(Mathf.CeilToInt(hi.x), 0, _levelN.x), y0 = Mathf.Clamp(Mathf.FloorToInt(lo.y), 0, _levelN.y), y1 = Mathf.Clamp(Mathf.CeilToInt(hi.y), 0, _levelN.y),
                    z0 = Mathf.Clamp(Mathf.FloorToInt(lo.z), 0, _levelN.z), z1 = Mathf.Clamp(Mathf.CeilToInt(hi.z), 0, _levelN.z);
                for (int z = z0; z < z1; z++) for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) _cells.Add(Pack(x, y, z));
                if (_cells.Count == 0) return;
                _regionAt = 0;
            }
            int n = Mathf.Min(2048, _cells.Count - _regionAt);
            for (int k = 0; k < n; k++) _ask[k] = BoxOf(_cells[_regionAt + k], 1);
            OverlapBoxCommand.ScheduleBatch(_ask.GetSubArray(0, n), _hits.GetSubArray(0, n * 4), 128, 4).Complete();
            for (int k = 0; k < n; k++)
            {
                bool solid = false;
                // a brick that flies past does not count
                for (int h = 0; h < 4 && !solid; h++)
                {
                    var hit = _hits[k * 4 + h];
                    if (!Hit(hit)) break;
                    var col = hit.collider;
                    solid = col != null && col.attachedRigidbody == null;
                }
                _flipped |= Set(_cells[_regionAt + k], solid);
            }
            _regionAt += n;
            if (_regionAt < _cells.Count) return;
            _regionAt = -1;
            if (!_flipped) return;       // most of the later looks find everything as it was: nothing to send, no cloud looks at its place again
            // only the slices it lies in go to the graphics card
            int slice = _levelN.x * _levelN.y, first = (_cells[0] >> 20) * slice / 32, last = Mathf.Min(_bits.Length, ((_cells[_cells.Count - 1] >> 20) + 1) * slice / 32 + 1);
            _level.SetData(_bits, first, first, last - first);
            _lookAgain = true;
        }
    }
}

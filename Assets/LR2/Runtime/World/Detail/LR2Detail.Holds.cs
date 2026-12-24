using System.Collections.Generic;
using LR2.Core;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Detail
{
    /// <summary>
    /// Detail goes with what holds it. A wall that is drawn anew is asked how much stands behind each piece; other things are looked at a few
    /// in each frame, what lies under a large roof when its panels are released. A piece without a hold is taken out of its mesh (its
    /// triangles become points) and, in play, falls down. Nothing is remembered: a replay that jumps back shows the pieces again as soon
    /// as the wall or the roof stands again.
    /// </summary>
    public sealed partial class LR2Detail
    {
        private readonly DetailHolds _holds = new DetailHolds();
        /// <summary>Walls that open, by their transform.</summary>
        private readonly Dictionary<Transform, DetailHost> _hostAt = new Dictionary<Transform, DetailHost>();
        private readonly Dictionary<int, CellWall> _open = new Dictionary<int, CellWall>();
        private enum How { Falls, Silent, Jump }
        /// <summary>Things to look at in this frame: whether what goes falls, goes without a sound, or the replay jumped.</summary>
        private readonly Dictionary<int, How> _due = new Dictionary<int, How>();
        private readonly List<DetailHost> _watched = new List<DetailHost>();
        private readonly Dictionary<int, int> _standing = new Dictionary<int, int>();
        /// <summary>Where it stood when the map began.</summary>
        private readonly Dictionary<int, (Vector3 at, Quaternion turn)> _home = new Dictionary<int, (Vector3, Quaternion)>();
        private readonly Dictionary<int, Collider> _rest = new Dictionary<int, Collider>();
        private readonly List<(DetailHolds.Place place, bool gone)> _changed = new List<(DetailHolds.Place, bool)>();
        /// <summary>Pieces where a large roof changed.</summary>
        private readonly List<DetailHolds.Place> _underRoof = new List<DetailHolds.Place>();
        private How _roofHow;
        /// <summary>Made once: a released panel asks about some thousand pieces.</summary>
        private DetailHolds.Share _share;
        private DetailHolds.Stands _stands;
        private DetailHolds.Felled _felled;
        private int _watchAt;
        private const int WatchedPerFrame = 40;

        private void StartHolds()
        {
            CellWall.Redrawn += OnRedrawn;
            _share = ShareOf; _stands = StandsAt; _felled = Felled;
            foreach (var h in _map.Hosts)
            {
                if (!(h.Source is Transform t) || t == null) continue;
                _hostAt[t] = h;
                _home[h.Id] = (t.position, t.rotation);
                bool holds = _holds.On(h.Id).Count > 0;
                if (t.TryGetComponent(out CellWall wall)) { _open[h.Id] = wall; if (holds || _old.ContainsKey(h.Id)) _due[h.Id] = How.Silent; if (_old.ContainsKey(h.Id)) BackToItself(h, wall); }
                if (!holds) continue;
                _watched.Add(h);
                _standing[h.Id] = 1;
            }
            // what is gone when the map begins (old breaches, weathered covers) is gone without a sound
            foreach (var h in _watched) if (Standing(h) != 1) { _standing[h.Id] = Standing(h); _due[h.Id] = How.Silent; }
            // large roofs that came down before the detail was there (a late joiner, a replay seek)
            if (LR2RoofPanels.AnyGone) LookAt(new Bounds(Vector3.zero, Vector3.one * 1e6f), How.Silent);
            Holds();
        }

        private void EndHolds()
        {
            CellWall.Redrawn -= OnRedrawn;
            foreach (var l in _loose) { if (l.mesh != null) Destroy(l.mesh); if (l.go != null) Destroy(l.go); }
            _loose.Clear();
        }

        private void OnRedrawn(CellWall wall, bool quiet)
        {
            if (wall == null || !_hostAt.TryGetValue(wall.transform, out var h)) return;
            _open[h.Id] = wall;
            if (quiet || !_due.ContainsKey(h.Id)) _due[h.Id] = quiet ? How.Jump : How.Falls;
            if (_old.TryGetValue(h.Id, out _)) BackToItself(h, wall);
        }

        /// <summary>B329 stage 4: panels of a large roof were released in <paramref name="area"/>, or came back there on a rewind
        /// (<paramref name="quiet"/>: without a fall).</summary>
        internal static void RoofChanged(Bounds area, bool quiet)
        {
            var d = Instance;
            if (d == null) return;
            // before the detail is shown StartHolds looks at all roofs by itself
            if (d._state == State.Shown) d.LookAt(area, quiet ? How.Jump : How.Falls);
            if (quiet) LR2DetailModels.Jumped();
        }

        /// <summary>Notes the pieces over, on and under this area.</summary>
        private void LookAt(Bounds area, How how)
        {
            // a jump of a replay wins over a fall of the same frame
            if (_underRoof.Count == 0 || how == How.Jump) _roofHow = how;
            // the area reaches as far under and over the roof as LR2RoofPanels.Over does
            area.Expand(0.2f);
            for (int k = 0; k < _holds.Meshes.Count; k++)
            {
                var m = _holds.Meshes[k];
                var whole = new Bounds(m.Origin + (m.Min + m.Max) * 0.5f, m.Max - m.Min);
                if (!area.Intersects(whole)) continue;
                for (int i = 0; i < m.Parts.Length; i++)
                    if (area.Intersects(new Bounds(m.Origin + m.Parts[i].Centre, m.Parts[i].Size))) _underRoof.Add(new DetailHolds.Place(k, i));
            }
        }

        private static bool Felled(DetailMesh m, DetailMesh.Part p) => LR2RoofPanels.Over(new Bounds(m.Origin + p.Centre, p.Size)) >= RoofShare;
        /// <summary>A piece goes when this much of it lies over released panels: the panels that stand are drawn anew and bare.</summary>
        private const float RoofShare = 0.3f;

        /// <summary>A concrete block that was drawn by its detail opens: from now on it is drawn by its cells.</summary>
        private void BackToItself(DetailHost h, CellWall wall)
        {
            var l = _old[h.Id];
            for (int i = 0; i < l.Count; i++) { var o = l[i]; if (o.back) return; o.back = true; l[i] = o; if (o.off && o.renderer != null) o.renderer.forceRenderingOff = false; }
            wall.TakeBackLook(l.Count > 0 ? l[0].mode : ShadowCastingMode.On);
            foreach (var v in _views) if (v.host == h) { v.dropped = true; if (v.renderer != null) v.renderer.enabled = false; }
        }

        /// <summary>1 stands, 0 gone or moved, 2 a roof with a hole: what is left of it is another thing beside it.</summary>
        private int Standing(DetailHost h)
        {
            var t = h.Source as Transform;
            if (t == null || !t.gameObject.activeInHierarchy) return 0;
            // a large roof in panels hides its own box; what of it is gone is asked for each piece
            if (h.Kind == HostKind.Roof && t.TryGetComponent(out BoxCollider roof) && LR2RoofPanels.GoneOf(roof) != 0) return 1;
            if (_open.TryGetValue(h.Id, out var wall) && wall != null) return 1;
            // a lamp that was shot down, a structure on its way to the ground
            if (_home.TryGetValue(h.Id, out var home) && ((t.position - home.at).sqrMagnitude > 0.0025f || Quaternion.Angle(t.rotation, home.turn) > 4f)) return 0;
            if (!_drawnBy.TryGetValue(h.Id, out var l) || l.Count == 0) return 1;
            foreach (var r in l) if (r != null && r.enabled) return 1;
            if (h.Kind != HostKind.Roof && h.Kind != HostKind.Deck) return 0;
            if (_rest.TryGetValue(h.Id, out var rest) && rest != null) return rest.gameObject.activeInHierarchy ? 2 : 0;
            var broken = t.parent != null ? t.parent.Find(t.name + "Broken") : null;       // LR2BigThing.MakeRoof
            if (broken == null || !broken.TryGetComponent(out Collider c)) return 0;
            _rest[h.Id] = c;
            return broken.gameObject.activeInHierarchy ? 2 : 0;
        }

        /// <summary>A few things in each frame: a bent rail, a structure that fell, a roof with a hole.</summary>
        private void Watch()
        {
            int n = Mathf.Min(WatchedPerFrame, _watched.Count);
            for (int k = 0; k < n; k++)
            {
                _watchAt = (_watchAt + 1) % _watched.Count;
                var h = _watched[_watchAt];
                int now = Standing(h);
                if (_standing[h.Id] == now) continue;
                _standing[h.Id] = now;
                if (!_due.ContainsKey(h.Id)) _due[h.Id] = TelemetryMatchReplayer.IsPlaying ? How.Silent : How.Falls;
            }
        }

        private float ShareOf(DetailHost wall, Rect area)
        {
            if (_open.TryGetValue(wall.Id, out var cells) && cells != null) return cells.gameObject.activeInHierarchy ? cells.SolidShare(area) : 0f;
            return Standing(wall) != 0 ? 1f : 0f;
        }

        private bool StandsAt(DetailHost h, DetailMesh mesh, DetailMesh.Part part)
        {
            int now = Standing(h);
            if (now != 2) return now == 1;
            // is there roof over or under the middle of the piece?
            Vector3 c = mesh.Origin + part.Centre;
            return _rest[h.Id].Raycast(new Ray(c + Vector3.up * 1.2f, Vector3.down), out _, 2.4f);
        }

        private void Holds()
        {
            if (_due.Count == 0 && _underRoof.Count == 0) return;
            long mark = LR2HitchLog.Begin;
            _changed.Clear();
            int fell = 0;
            foreach (var kv in _due)
            {
                int from = _changed.Count;
                _holds.Check(kv.Key, _share, _stands, _changed, _felled);
                if (kv.Value == How.Jump) ClearLoose();
                if (kv.Value == How.Falls && _state == State.Shown && !s_hidden)
                    for (int i = from; i < _changed.Count && fell < 8; i++) if (_changed[i].gone) { Fall(_changed[i].place); fell++; }
            }
            _due.Clear();
            if (_underRoof.Count > 0)
            {
                int from = _changed.Count;
                foreach (var at in _underRoof) _holds.Check(at, _share, _stands, _changed, _felled);
                if (_roofHow == How.Jump) ClearLoose();
                // the larger pieces come down with the slab; bolts and cleats are only taken away
                if (_roofHow == How.Falls && _state == State.Shown && !s_hidden)
                    for (int i = from; i < _changed.Count && fell < 8; i++)
                    {
                        var (at, gone) = _changed[i];
                        if (!gone || _holds.Meshes[at.Mesh].Only > 0 || _holds.Meshes[at.Mesh].Parts[at.Part].Size.sqrMagnitude < 0.25f) continue;
                        Fall(at, true);
                        fell++;
                    }
                _underRoof.Clear();
            }
            foreach (var (place, gone) in _changed) Cut(place, gone);
            LR2HitchLog.Took("detail loses its hold", mark);
        }

        private static readonly ushort[] s_zero16 = new ushort[4096];
        private static readonly int[] s_zero32 = new int[4096];

        /// <summary>Reads the triangles back before the first change of a mesh.</summary>
        private static void Keep(DetailMesh d, Mesh mesh)
        {
            if (d.Index != null) return;
            d.Index = new int[d.Entries];
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                if (d.Short) { var from = data[0].GetIndexData<ushort>(); for (int i = 0; i < d.Index.Length; i++) d.Index[i] = from[i]; }
                else data[0].GetIndexData<int>().CopyTo(d.Index);
            }
        }

        /// <summary>Takes a piece out of its mesh or puts it back.</summary>
        private void Cut(DetailHolds.Place at, bool gone)
        {
            var d = _holds.Meshes[at.Mesh];
            if (!_meshOf.TryGetValue(d, out var mesh) || mesh == null) return;
            Keep(d, mesh);
            foreach (var (sub, level, start, count) in d.Parts[at.Part].Runs)
            {
                if (!gone)
                {
                    if (d.Short)
                    {
                        if (s_short == null || s_short.Length < count) s_short = new ushort[Mathf.NextPowerOfTwo(count)];
                        for (int i = 0; i < count; i++) s_short[i] = (ushort)d.Index[start + i];
                        mesh.SetIndexBufferData(s_short, 0, start, count, Quiet);
                    }
                    else mesh.SetIndexBufferData(d.Index, start, start, count, Quiet);
                    continue;
                }
                for (int i = 0; i < count; i += 4096)
                    if (d.Short) mesh.SetIndexBufferData(s_zero16, 0, start + i, Mathf.Min(4096, count - i), Quiet);
                    else mesh.SetIndexBufferData(s_zero32, 0, start + i, Mathf.Min(4096, count - i), Quiet);
            }
        }

        // ------------------------------------------------------------------------------------------------ what falls

        private struct LoosePiece { public GameObject go; public Mesh mesh; public MeshFilter filter; public MeshRenderer renderer; public BoxCollider box; public Rigidbody body; public float until; public bool on; }
        private readonly List<LoosePiece> _loose = new List<LoosePiece>();
        private int _nextLoose;
        private const int MaxLoose = 24;
        private const float Lies = 20f, Shrinks = 0.8f;

        /// <summary>The piece comes down as a body, seen as at its second level. At most 24 lie about; no soldier and no round meets them.
        /// <paramref name="down"/>: from a roof, so it drops; else it comes out of its wall.</summary>
        private void Fall(DetailHolds.Place at, bool down = false)
        {
            var d = _holds.Meshes[at.Mesh];
            var p = d.Parts[at.Part];
            if (d.Only > 0 || p.Size.magnitude < 0.06f || p.Runs.Length == 0) return;
            if (!_meshOf.TryGetValue(d, out var whole) || whole == null) return;
            Keep(d, whole);
            int level = d.Only == 0 ? 0 : Mathf.Min(1, d.Levels - 1);
            using var data = Mesh.AcquireReadOnlyMeshData(whole);
            var corners = data[0].GetVertexData<DetailVertex>();
            var v = new List<DetailVertex>();
            var to = new Dictionary<int, int>();
            var subs = new List<(int sub, int start, int count)>();
            var index = new List<ushort>();
            foreach (var (sub, l, start, count) in p.Runs)
            {
                if (l != level) continue;
                subs.Add((sub, index.Count, count));
                for (int i = 0; i < count; i++)
                {
                    int k = d.Index[start + i];
                    if (!to.TryGetValue(k, out int j)) { to[k] = j = v.Count; var c = corners[k]; c.p -= p.Centre; v.Add(c); }
                    index.Add((ushort)j);
                }
            }
            if (index.Count == 0 || v.Count > 65535) return;

            if (_loose.Count < MaxLoose)
            {
                var go = new GameObject("LR2D_loose") { layer = LR2Layers.Debris };
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                var made = new LoosePiece { go = go, filter = go.AddComponent<MeshFilter>(), renderer = go.AddComponent<MeshRenderer>(), box = go.AddComponent<BoxCollider>(), body = go.AddComponent<Rigidbody>() };
                made.box.excludeLayers = 1 << LR2Layers.Debris;       // grenades fly on this layer, and not every player has these pieces
                made.body.maxDepenetrationVelocity = 1f;
                made.body.interpolation = RigidbodyInterpolation.Interpolate;
                _nextLoose = _loose.Count;
                _loose.Add(made);
            }
            else _nextLoose = (_nextLoose + 1) % _loose.Count;
            var o = _loose[_nextLoose];
            if (o.mesh != null) Destroy(o.mesh);
            o.mesh = new Mesh { name = "LR2D loose", hideFlags = HideFlags.DontSave };
            o.mesh.SetVertexBufferParams(v.Count, s_layout);
            o.mesh.SetVertexBufferData(v, 0, 0, v.Count, 0, Quiet);
            o.mesh.SetIndexBufferParams(index.Count, IndexFormat.UInt16);
            o.mesh.SetIndexBufferData(index, 0, 0, index.Count, Quiet);
            var bounds = new Bounds(Vector3.zero, p.Size);
            o.mesh.subMeshCount = subs.Count;
            var mats = new Material[subs.Count];
            for (int s = 0; s < subs.Count; s++)
            {
                o.mesh.SetSubMesh(s, new SubMeshDescriptor(subs[s].start, subs[s].count) { bounds = bounds, firstVertex = 0, vertexCount = v.Count }, Quiet);
                mats[s] = CellWall.MovingVersionOf(MaterialNamed(d.Subs[subs[s].sub].Material));      // the picture moves with it
            }
            o.mesh.bounds = bounds;
            o.mesh.UploadMeshData(true);
            o.filter.sharedMesh = o.mesh;
            o.renderer.sharedMaterials = mats;
            Vector3 size = p.Size;
            o.box.center = Vector3.zero;
            o.box.size = new Vector3(Mathf.Max(0.03f, size.x * 0.85f), Mathf.Max(0.03f, size.y * 0.85f), Mathf.Max(0.03f, size.z * 0.85f));
            o.body.mass = Mathf.Clamp(size.x * size.y * size.z * 900f, 0.5f, 120f);
            // out of the wall, to the side it hangs on
            var host = p.Fixes.Length > 0 ? p.Fixes[0].wall : p.Host;
            Vector3 from = d.Origin + p.Centre, local = host.Local(from), side = host.WorldDir(host.LengthOnZ ? new Vector3(Mathf.Sign(local.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(local.z)));
            var rnd = new DetailRng(host.Seed, at.Part);
            if (down) side = Vector3.zero;
            o.go.transform.SetPositionAndRotation(from + side * 0.04f, Quaternion.identity);
            o.go.transform.localScale = Vector3.one;
            o.go.SetActive(true);
            o.body.linearVelocity = side * rnd.Range(0.4f, 1.1f) + Vector3.down * rnd.Range(0f, 0.5f);
            o.body.angularVelocity = Vector3.Cross(Vector3.up, side) * rnd.Range(0.5f, 2.5f) + new Vector3(rnd.Bell(), rnd.Bell(), rnd.Bell());
            o.until = Time.time + Lies * rnd.Range(0.8f, 1.2f);
            o.on = true;
            _loose[_nextLoose] = o;
        }

        /// <summary>What lies about shrinks away over its last moments.</summary>
        private void Loose()
        {
            for (int i = 0; i < _loose.Count; i++)
            {
                var o = _loose[i];
                if (!o.on) continue;
                float left = o.until - Time.time;
                if (left > Shrinks) continue;
                if (left > 0f) { o.go.transform.localScale = Vector3.one * Mathf.Max(0.02f, left / Shrinks); continue; }
                o.go.SetActive(false);
                o.on = false;
                _loose[i] = o;
            }
        }

        private void ClearLoose()
        {
            for (int i = 0; i < _loose.Count; i++) { var o = _loose[i]; if (!o.on) continue; o.go.SetActive(false); o.on = false; _loose[i] = o; }
        }
    }
}

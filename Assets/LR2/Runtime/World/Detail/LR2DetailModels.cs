using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World.Detail
{
    /// <summary>
    /// Puts the CC0 models where <see cref="DetailModelPlan"/> wants them, each with a renderer of its own, once the rest of the detail is
    /// seen. No colliders: rounds, soldiers and bots do not know of them. A model falls when less than half of the wall behind it is left
    /// and hangs there again when a replay jumps back. Follows the switches of <see cref="LR2Detail"/> (family "models").
    /// </summary>
    public sealed class LR2DetailModels : MonoBehaviour
    {
        /// <summary>All are placed, or there is nothing to place.</summary>
        public static bool Ready => s_now == null || s_now._state == State.Shown;
        public static string Last { get; private set; } = "";
        private static LR2DetailModels s_now;

        private enum State { Waiting, Planning, Making, Shown }

        private sealed class View
        {
            public DetailPlace place;
            public MeshRenderer renderer;
            public Vector3 at;
            public Quaternion turn;
            public int layer;
            /// <summary>Its hold is gone.</summary>
            public bool gone;
            /// <summary>Falls or lies until then; 0: not seen any more.</summary>
            public float until;
        }

        private State _state;
        private ResourceRequest _load;
        private LR2DetailModelSet _set;
        private DetailMap _map;
        private Task<List<DetailPlace>> _plan;
        private readonly List<View> _views = new List<View>();
        private int _next, _level = -1;
        private bool _hidden;
        private double _ms;
        private const int PerFrame = 4;
        private const float Lies = 20f, Shrinks = 0.8f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            s_now = null;
            Last = "";
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!LR2Detail.Enabled || !LR2Detail.Draws("models") || scene.name != "LR2_Saltworks" && scene.name != "LR2_Foundry" && scene.name != "LR2_Deadsector" && scene.name != "LR2_TestRange") return;
            var go = new GameObject("[LR2 Detail Models]");
            SceneManager.MoveGameObjectToScene(go, scene);
            s_now = go.AddComponent<LR2DetailModels>();
        }

        /// <summary>A replay jumped or a roof was brought into line without a fall: models go and come back at once.</summary>
        internal static void Jumped()
        {
            if (s_now == null || s_now._state != State.Shown) return;
            foreach (var v in s_now._views)
            {
                bool gone = !LR2Detail.Holds(v.place);
                if (gone == v.gone) continue;
                v.gone = gone;
                Back(v);
                s_now.See(v);
            }
        }

        private void Start() { _load = Resources.LoadAsync<LR2DetailModelSet>(LR2DetailModelSet.Path); }
        private void OnDestroy() { if (s_now == this) s_now = null; }

        private void Update()
        {
            var clock = _state == State.Shown ? null : System.Diagnostics.Stopwatch.StartNew();
            switch (_state)
            {
                case State.Waiting:
                    if (!_load.isDone) break;
                    _set = _load.asset as LR2DetailModelSet;
                    if (_set == null) { Debug.LogWarning("[LR2] Detail models: Resources/" + LR2DetailModelSet.Path + " is missing (menu LR2/Detail/Import CC0 models)"); Destroy(gameObject); return; }
                    _map = LR2Detail.MapInForce;
                    if (_map == null) { if (LR2Detail.Ready && LR2Detail.InForce == 0) Destroy(gameObject); break; }
                    var map = _map;
                    _plan = Task.Run(() => DetailModelPlan.Of(map));
                    _state = State.Planning;
                    break;
                case State.Planning:
                    if (!_plan.IsCompleted) break;
                    if (_plan.IsFaulted) { Debug.LogWarning("[LR2] Detail models: no places, " + _plan.Exception); Destroy(gameObject); return; }
                    _state = State.Making;
                    break;
                case State.Making:
                    for (int k = 0; k < PerFrame && _next < _plan.Result.Count; k++) Make(_plan.Result[_next++]);
                    if (_next < _plan.Result.Count) break;
                    // what stood on a wall that was open from the start is gone without a sound
                    foreach (var v in _views) if (!LR2Detail.Holds(v.place)) v.gone = true;
                    _next = 0;
                    _hidden = LR2Detail.Hidden;
                    foreach (var v in _views) See(v);
                    _state = State.Shown;
                    _ms += clock.Elapsed.TotalMilliseconds;
                    Report();
                    return;
                case State.Shown:
                    Watch();
                    return;
            }
            _ms += clock.Elapsed.TotalMilliseconds;
        }

        private void Make(DetailPlace p)
        {
            var e = _set.Of(p.Model.Id);
            if (e == null || e.mesh == null) { Debug.LogWarning("[LR2] Detail models: " + p.Model.Id + " is not in the set"); return; }
            var on = (p.Fixes.Count > 0 ? p.Fixes[0].wall : p.Host)?.Source as Transform;
            MeshRenderer like = null;
            if (on != null) on.TryGetComponent(out like);
            var go = new GameObject("LR2D_" + p.Model.Id) { layer = on != null ? on.gameObject.layer : LR2Layers.Default };
            go.transform.SetParent(transform, false);
            var v = new View { place = p, at = p.ToWorld.GetColumn(3), turn = p.ToWorld.rotation, layer = go.layer };
            go.transform.SetPositionAndRotation(v.at, v.turn);
            go.transform.localScale = Vector3.one * p.Scale;
            go.AddComponent<MeshFilter>().sharedMesh = e.mesh;
            var r = v.renderer = go.AddComponent<MeshRenderer>();
            r.enabled = false;
            r.shadowCastingMode = p.Shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
            if (like != null) { r.renderingLayerMask = like.renderingLayerMask; r.lightProbeUsage = like.lightProbeUsage; r.reflectionProbeUsage = like.reflectionProbeUsage; }
            var mats = new Material[e.materials.Length];
            Bounds where = r.bounds;
            for (int i = 0; i < mats.Length; i++) mats[i] = WeatherSystem.WetVersionOf(e.materials[i], where);
            r.sharedMaterials = mats;
            _views.Add(v);
            LR2Detail.Note(p);
        }

        private void See(View v) { if (v.renderer != null) v.renderer.enabled = !_hidden && (!v.gone || v.until > 0f); }

        /// <summary>A few in each frame: does the wall still stand behind it?</summary>
        private void Watch()
        {
            if (_hidden != LR2Detail.Hidden) { _hidden = LR2Detail.Hidden; foreach (var v in _views) See(v); }
            if (_level != LR2Detail.ForcedLevel)
            {
                _level = LR2Detail.ForcedLevel;
                foreach (var v in _views) if (v.renderer != null) v.renderer.forceMeshLod = (short)(_level < 0 ? -1 : Mathf.Min(_level, v.place.Model.Levels - 1));
            }
            for (int k = 0; k < PerFrame && k < _views.Count; k++)
            {
                _next = (_next + 1) % _views.Count;
                var v = _views[_next];
                bool gone = !LR2Detail.Holds(v.place);
                if (gone == v.gone) continue;
                v.gone = gone;
                if (!gone) Back(v);
                else if (!_hidden && !TelemetryMatchReplayer.IsPlaying) Fall(v);
                See(v);
            }
            foreach (var v in _views)
            {
                if (v.until <= 0f) continue;
                float left = v.until - Time.time;
                if (left > Shrinks) continue;
                if (left > 0f) { v.renderer.transform.localScale = Vector3.one * (v.place.Scale * Mathf.Max(0.02f, left / Shrinks)); continue; }
                Back(v);
                See(v);
            }
        }

        /// <summary>Comes down as a body on the layer of loose bits: it meets the floor, no soldier and no round.</summary>
        private static void Fall(View v)
        {
            var go = v.renderer.gameObject;
            Bounds b = v.renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
            go.layer = LR2Layers.Debris;
            var box = go.AddComponent<BoxCollider>();
            box.excludeLayers = 1 << LR2Layers.Debris;       // grenades fly on this layer, and not every player has these pieces
            box.center = b.center;
            box.size = new Vector3(Mathf.Max(0.03f, b.size.x * 0.85f), Mathf.Max(0.03f, b.size.y * 0.85f), Mathf.Max(0.03f, b.size.z * 0.85f));
            var body = go.AddComponent<Rigidbody>();
            body.mass = Mathf.Clamp(b.size.x * b.size.y * b.size.z * 400f, 0.5f, 400f);
            body.maxDepenetrationVelocity = 1f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var rnd = new DetailRng((v.place.Fixes.Count > 0 ? v.place.Fixes[0].wall : v.place.Host).Seed, 4400);
            if (v.place.Fixes.Count > 0 && v.place.Model.Id != "crane")
            {
                Vector3 side = v.turn * Vector3.forward;
                body.linearVelocity = side * rnd.Range(0.4f, 1.1f);
                body.angularVelocity = Vector3.Cross(Vector3.up, side) * rnd.Range(0.4f, 1.6f) + new Vector3(rnd.Bell(), rnd.Bell(), rnd.Bell()) * 0.6f;
            }
            v.until = Time.time + Lies * rnd.Range(0.8f, 1.2f);
        }

        /// <summary>To its place, without a body.</summary>
        private static void Back(View v)
        {
            v.until = 0f;
            var go = v.renderer.gameObject;
            if (go.TryGetComponent(out Rigidbody body)) Destroy(body);
            if (go.TryGetComponent(out BoxCollider box)) Destroy(box);
            go.layer = v.layer;
            go.transform.SetPositionAndRotation(v.at, v.turn);
            go.transform.localScale = Vector3.one * v.place.Scale;
        }

        private void Report()
        {
            var levels = new long[5];
            int draws = 0, casters = 0, gone = 0;
            var meshes = new HashSet<Mesh>();
            foreach (var v in _views)
            {
                var m = v.renderer.GetComponent<MeshFilter>().sharedMesh;
                meshes.Add(m);
                for (int l = 0; l < 5; l++) for (int s = 0; s < m.subMeshCount; s++) levels[l] += m.GetIndexCount(s, Mathf.Min(l, m.lodCount - 1)) / 3;
                draws += v.renderer.sharedMaterials.Length;
                if (v.place.Shadow) casters++;
                if (v.gone) gone++;
            }
            Last = FormattableString.Invariant($"{gameObject.scene.name}: {_views.Count} CC0 models of {meshes.Count} kinds, triangles {string.Join(" / ", levels)}, {draws} draws, {casters} casters, {gone} without a wall, {_ms:0.0} ms");
            Debug.Log("[LR2] Detail models: " + Last);
        }
    }

    // what the models ask of the detail
    public sealed partial class LR2Detail
    {
        /// <summary>The map when the detail is seen, else null.</summary>
        internal static DetailMap MapInForce => InForce > 0 ? Instance._map : null;

        /// <summary>False when <c>-lr2DetailOnly</c> leaves this family out.</summary>
        internal static bool Draws(string family)
        {
            string only = LR2RunFlags.Text("-lr2DetailOnly", null);
            return string.IsNullOrEmpty(only) || Array.IndexOf(only.ToLowerInvariant().Split(','), family) >= 0;
        }

        /// <summary>Whether at least half of what holds this model stands.</summary>
        internal static bool Holds(DetailPlace p)
        {
            var d = Instance;
            if (d == null || d._map == null) return true;
            if (LR2RoofPanels.AnyGone && LR2RoofPanels.Over(BoundsOf(p)) >= RoofShare) return false;     // the box only when it can matter
            if (p.Fixes.Count == 0)
            {
                int now = d.Standing(p.Host);
                if (now != 2) return now == 1;
                return d._rest[p.Host.Id].Raycast(new Ray(p.ToWorld.MultiplyPoint3x4(Vector3.zero) + Vector3.up * 1.5f, Vector3.down), out _, 3f);
            }
            float all = 0f, left = 0f;
            foreach (var (wall, area) in p.Fixes)
            {
                float a = Mathf.Max(1e-5f, area.width * area.height);
                all += a;
                left += a * d.ShareOf(wall, area);
            }
            return left >= all * 0.499f;
        }

        /// <summary>The box of a model in the world.</summary>
        private static Bounds BoundsOf(DetailPlace p)
        {
            var b = new Bounds(p.ToWorld.MultiplyPoint3x4(p.Model.Min * p.Scale), Vector3.zero);
            for (int i = 1; i < 8; i++)
                b.Encapsulate(p.ToWorld.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? p.Model.Min.x : p.Model.Max.x, (i & 2) == 0 ? p.Model.Min.y : p.Model.Max.y, (i & 4) == 0 ? p.Model.Min.z : p.Model.Max.z) * p.Scale));
            return b;
        }

        /// <summary>For the picture run.</summary>
        internal static void Note(DetailPlace p)
        {
            var host = p.Host ?? p.Fixes[0].wall;
            Vector3 lo = new Vector3(1e9f, 1e9f, 1e9f), hi = -lo;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3((i & 1) == 0 ? p.Model.Min.x : p.Model.Max.x, (i & 2) == 0 ? p.Model.Min.y : p.Model.Max.y, (i & 4) == 0 ? p.Model.Min.z : p.Model.Max.z) * p.Scale;
                c = host.Local(p.ToWorld.MultiplyPoint3x4(c));
                lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c);
            }
            Instance.Spots.Add(new Spot { family = "models", host = host, low = lo, high = hi });
        }
    }
}

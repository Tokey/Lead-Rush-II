using System;
using System.Collections.Generic;
using System.Globalization;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// User 12-22 23:43: "Metal rails also needs deformity/breakage when shot at, where shot at." The railings of the maps (hand rails,
    /// knee rails, posts, those of the stairs and of the quay; fence posts take holes only) react where a round or a blast hits.
    /// <list type="bullet">
    /// <item>A round leaves a hole with bright torn metal, a bigger one on the far side, a dent and a small bend. Further rounds within
    /// a hand's breadth bend the bar more; after three (7.62) to six (5.45) it breaks. The torn ends stay bent the way the rounds went, a
    /// part with one hold sinks, a part without a hold falls and lies there.</item>
    /// <item>A grenade bends a railing away from it by distance, tears what is within about 75 cm and leaves splinter marks.</item>
    /// <item>What happens is reckoned in <see cref="LR2BentYard"/> from the numbers that the match log has (start and end of a shot, its
    /// weapon, the place of a blast), rounded as in the log. A replay reckons the same railings from the same rows
    /// (LR2BentMetal.Replay). The kill cam shows them as they are at that time, like the walls.</item>
    /// </list>
    /// A bar that was never hit is the object of the map as it always was. With the first hit the map's box is no longer drawn and a mesh
    /// with the same material takes its place. The colliders follow once a bar is bent by more than 2 cm or broken; rails of stairs never
    /// had any. The ways of the bots stay as they are.
    /// <para>
    /// On in live play, off with <c>-lr2NoBentMetal</c>; automated runs need <c>-lr2BentMetal</c>. Off in network matches: there the
    /// server would have to send every traced round (start, end, weapon) and every blast in its order to all clients.
    /// </para>
    /// </summary>
    public sealed partial class LR2BentMetal : MonoBehaviour
    {
        /// <summary>Goes up when the same shots give other railings than before; it is in the match log's Meta (bentMetal).</summary>
        public const int ShapeVersion = 2;

        private const int MostPieces = 60;
        private const float FrameBudgetMs = 0.6f, SettleTime = 0.32f;

        public static LR2BentMetal Instance { get; private set; }
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoBentMetal") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2BentMetal"));
        private static bool? s_enabled;
        /// <summary>For the match log: the version in force in this match, 0 when railings do not bend in it.</summary>
        public static int InForce => Enabled && LR2.Net.NetGame.Instance == null ? ShapeVersion : 0;
        public static string Last { get; private set; } = "";

        private sealed class View
        {
            public Renderer source;             // the map's own box
            public MeshFilter shared;           // the quay railing is one mesh: this bar is a part of it
            public int part, partSize;
            public Collider collider;
            public Material material;
            public GameObject go;
            public Mesh mesh;
            public readonly List<BoxCollider> boxes = new List<BoxCollider>();
            public int shown;
            public float settle = 1f;
            public bool waits;
            public float tube;                  // radius of the round tube the detail draws for it, 0: none
        }

        private readonly LR2BentYard _yard = new LR2BentYard();
        private View[] _views = Array.Empty<View>();
        private readonly HashSet<Transform> _own = new HashSet<Transform>();
        private readonly List<int> _due = new List<int>(), _sinking = new List<int>();
        private readonly List<LR2BentMetalPiece> _pieces = new List<LR2BentMetalPiece>();
        private bool _ready, _round;
        private int _age;
        private static Material s_steel;
        private static readonly LR2BentMesh s_mesh = new LR2BentMesh();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            s_enabled = null;
            Instance = null;
            Last = "";
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!Enabled || !scene.name.StartsWith("LR2_", StringComparison.Ordinal) || scene.name == "LR2_MainMenu" || scene.name == "LR2_Boot" || City.LR2City.Key(scene) == "LR2_AimLab") return;       // B426: the run-time city in the Aim Lab is not the Aim Lab
            var go = new GameObject("[LR2 Bent metal]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Metal;
            Instance = go.AddComponent<LR2BentMetal>();
        }

        private void OnEnable()
        {
            GameEvents.ShotFired += OnShot;
            GameEvents.Noise += OnNoise;
        }

        private void OnDisable()
        {
            GameEvents.ShotFired -= OnShot;
            GameEvents.Noise -= OnNoise;
            if (Instance == this) Instance = null;
        }

        private void OnDestroy()
        {
            foreach (var v in _views) if (v.mesh != null) Destroy(v.mesh);
            s_quay = null;
        }

        // ------------------------------------------------------------------------------------------------ the railings of the map

        /// <summary>
        /// Bars are found by the names the map builder gives them, and only when they are as thin as a bar: RailTop, RailMid, StairRailTop,
        /// StairRailMid; Post, StairPost; FencePost (its panels hold it: holes and dents only). The quay railing of Saltworks (LR2QuayRailing)
        /// is found by its colliders.
        /// </summary>
        private void Setup()
        {
            if (_ready) return;
            _ready = true;
            float started = Time.realtimeSinceStartup;
            var bars = new List<LR2BentBar>();
            var views = new List<View>();
            var scene = gameObject.scene;
            var boxes = new List<BoxCollider>();
            int rails = 0, posts = 0, stairs = 0, fence = 0, quay = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root == gameObject) continue;
                if (root.name == "[LR2 Quay railing]") { quay = Quay(root, bars, views); continue; }
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                {
                    string n = r.name;
                    bool rail = n == "RailTop" || n == "RailMid" || n == "StairRailTop" || n == "StairRailMid", fixedBar = n.StartsWith("FencePost", StringComparison.Ordinal);
                    if (!rail && !fixedBar && n != "Post" && n != "StairPost" || !r.enabled) continue;
                    var bar = OfBox(r.transform, !rail, fixedBar);
                    if (bar == null || r.GetComponentInParent<DestructibleProp>() != null) continue;
                    bars.Add(bar);
                    views.Add(new View { source = r, material = r.sharedMaterial, collider = r.GetComponent<Collider>(), tube = Detail.DetailRails.BarKindOf(n, out var kind) ? Detail.DetailRails.Radius(kind) : 0f });
                    if (fixedBar) fence++; else if (n[0] == 'S') stairs++; else if (rail) rails++; else posts++;
                }
                root.GetComponentsInChildren(false, s_boxes);
                boxes.AddRange(s_boxes);
            }
            s_boxes.Clear();
            _yard.bars = bars.ToArray();
            _yard.Join();
            _views = views.ToArray();
            foreach (var v in _views) if (v.collider != null) _own.Add(v.collider.transform);
            if (_views.Length > 0) Shields(boxes);
            if (_views.Length > 0) LR2BentMetalSounds.Prepare();
            Last = $"{_views.Length} bars in {_yard.groups.Count} railings: {rails} rails and {posts} posts, {stairs} parts of stair railings, {quay} of the quay, {fence} fence posts; "
                 + $"{_yard.shields.Count} walls near them, {(Time.realtimeSinceStartup - started) * 1000f:0.0} ms";
            Debug.Log("[LR2] Bent metal: " + Last);
        }

        private static readonly List<BoxCollider> s_boxes = new List<BoxCollider>();

        private static LR2BentBar OfBox(Transform t, bool post, bool fixedBar)
        {
            Vector3 s = t.lossyScale;
            int l = s.x >= s.y && s.x >= s.z ? 0 : s.y >= s.z ? 1 : 2, p = (l + 1) % 3, q = (l + 2) % 3;
            if (s[l] < 0.25f || s[p] > 0.12f || s[q] > 0.12f || s[p] < 0.01f || s[q] < 0.01f) return null;
            Vector3 Axis(int k) => k == 0 ? t.right : k == 1 ? t.up : t.forward;
            return Bar(t.position, Axis(l), Axis(p), s[l], s[p] * 0.5f, s[q] * 0.5f, false, post, fixedBar);
        }

        private static LR2BentBar Bar(Vector3 centre, Vector3 dir, Vector3 u, float length, float hu, float hv, bool round, bool post, bool fixedBar)
        {
            if (post && dir.y < 0f) dir = -dir;       // a post begins at its foot
            u = (u - dir * Vector3.Dot(u, dir)).normalized;
            return new LR2BentBar
            {
                a = centre - dir * (length * 0.5f), dir = dir, u = u, v = Vector3.Cross(dir, u), length = length, hu = hu, hv = hv,
                round = round, post = post, fixedBar = fixedBar
            };
        }

        /// <summary>LR2QuayRailing draws all its tubes as one mesh: for every post the tube and its plate, then for every bay hand rail and
        /// knee rail. Its colliders come in the same order.</summary>
        private static int Quay(GameObject root, List<LR2BentBar> bars, List<View> views)
        {
            var caps = root.GetComponentsInChildren<CapsuleCollider>();
            var draw = root.GetComponentInChildren<MeshFilter>();
            var renderer = draw != null ? draw.GetComponent<MeshRenderer>() : null;
            if (renderer == null || draw.sharedMesh == null || !draw.sharedMesh.isReadable || draw.sharedMesh.indexFormat != IndexFormat.UInt32) return 0;
            int posts = 0;
            while (posts < caps.Length && Mathf.Abs(caps[posts].transform.up.y) > 0.9f) posts++;
            int parts = posts + caps.Length, all = (int)draw.sharedMesh.GetIndexCount(0);
            if (posts < 2 || caps.Length - posts != 2 * (posts - 1) || all % parts != 0) return 0;
            for (int i = 0; i < caps.Length; i++)
            {
                var t = caps[i].transform;
                bool post = i < posts;
                float length = caps[i].height - 2f * caps[i].radius + (post ? 0.012f : 0f), r = caps[i].radius;
                bars.Add(Bar(t.position + t.up * (post ? 0.006f : 0f), t.up, t.right, length, r, r, true, post, false));
                views.Add(new View
                {
                    source = renderer, shared = draw, part = post ? 2 * i : posts + i, partSize = all / parts,
                    material = renderer.sharedMaterial, collider = caps[i]
                });
            }
            return caps.Length;
        }

        /// <summary>Walls, decks and big boxes near a railing, as they stand when the map loads: a blast on their other side does not reach it.
        /// A wall that has holes by then still counts, so that a replay comes to the same result.</summary>
        private void Shields(List<BoxCollider> boxes)
        {
            var near = new Bounds[_yard.groups.Count];
            var has = new bool[near.Length];
            foreach (var b in _yard.bars)
                foreach (float s in new[] { 0f, b.length })
                    if (!has[b.group]) { has[b.group] = true; near[b.group] = new Bounds(b.Rest(s), Vector3.zero); } else near[b.group].Encapsulate(b.Rest(s));
            for (int i = 0; i < near.Length; i++) near[i].Expand(2f * LR2BentGroup.Reach);
            foreach (var box in boxes)
            {
                if (box.isTrigger || box.attachedRigidbody != null || (LR2Layers.EnvironmentMask & (1 << box.gameObject.layer)) == 0) continue;
                if (box.name.StartsWith("FencePanel", StringComparison.Ordinal)) continue;      // a grating
                var t = box.transform;
                Vector3 size = Vector3.Scale(box.size, t.lossyScale);
                size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
                if ((size.x > 0.8f ? 1 : 0) + (size.y > 0.8f ? 1 : 0) + (size.z > 0.8f ? 1 : 0) < 2) continue;
                var bounds = box.bounds;
                bool any = false;
                for (int i = 0; i < near.Length && !any; i++) any = has[i] && near[i].Intersects(bounds);
                if (any) _yard.shields.Add(new LR2BentYard.Shield { centre = t.TransformPoint(box.center), x = t.right, y = t.up, z = t.forward, half = size * 0.5f });
            }
        }

        /// <summary>Rounds leave their mark in the metal here: not in a network match, and in a replay only if its match had it. Everywhere else
        /// the railing stays whole and gets the marks of every other thing.</summary>
        private static bool Reacts => LR2.Net.NetGame.Instance == null && (TelemetryMatchReplayer.Instance == null || s_replay);

        /// <summary>True for a part of a railing: its bullet marks are in the metal, so no mark is laid over it.</summary>
        public static bool Marks(Transform struck) => Instance != null && struck != null && Reacts && (Instance._own.Contains(struck) || struck.parent == Instance.transform);

        // ------------------------------------------------------------------------------------------------ what comes from the match

        /// <summary>A number as the match log writes it, so that match and replay reckon with the same one.</summary>
        private static float Logged(float v, float places) => (float)(Math.Round((double)v * places, MidpointRounding.AwayFromZero) / places);
        private static Vector3 Logged(Vector3 v, float places) => new Vector3(Logged(v.x, places), Logged(v.y, places), Logged(v.z, places));

        private static float Written(float v) => float.Parse(v.ToString("0.00", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

        private static uint Seed(Vector3 a, Vector3 b)
        {
            uint h = 17u;
            void Add(float f) => h = LR2BentBar.Mix(h, (uint)(int)Math.Round((double)f * 1000));
            Add(a.x); Add(a.y); Add(a.z); Add(b.x); Add(b.y); Add(b.z);
            return h;
        }

        /// <summary>What a blast is worth against a hand grenade, by the word that the log has for it.</summary>
        private static float PowerOf(string tag)
        {
            switch (tag)
            {
                case "frag": return 1f;
                case "drum": return 0.9f;
                case "prop": return 0.6f;
                case "drone": return 0.25f;
                default: return 0f;             // "collapse" is masonry coming down, no blast
            }
        }

        private static bool Live => LR2.Net.NetGame.Instance == null && TelemetryMatchReplayer.Instance == null;

        private void OnShot(ShotEvent e)
        {
            if (!_ready || _views.Length == 0 || !e.hasEndPoint || !Live) return;
            if (!_yard.Near(e.origin, e.endPoint)) return;
            // the log writes the end of a shot as text with two decimals (and rounds a few numbers another way than arithmetic does)
            Vector3 end = new Vector3(Written(e.endPoint.x), Written(e.endPoint.y), Written(e.endPoint.z));
            Round(e.origin, end, e.weaponName, e.suppressed, !KillcamDirector.IsPlaying);
        }

        private void OnNoise(NoiseEvent e)
        {
            if (e.type != NoiseType.Explosion || !_ready || _views.Length == 0 || !Live) return;
            Blast(e.position, PowerOf(e.tag), true);
        }

        private void Round(Vector3 from, Vector3 to, string gun, bool suppressed, bool seen)
        {
            long clock = LR2HitchLog.Begin;
            from = Logged(from, 1000f);
            to = Logged(to, 100f);
            _yard.Shoot(from, to, gun, suppressed, LR2.Weapons.BulletPath.Enabled, Seed(from, to));
            if (_yard.hits.Count == 0) return;
            foreach (var h in _yard.hits)
                if (seen && _views[h.bar].collider == null)       // rails of stairs: the game's own ray does not know them
                    ImpactSystem.SpawnBulletImpact(h.point, h.normal, h.way, SurfaceType.Metal, false, null, false);
            After(seen);
            LR2HitchLog.Took("round on a railing", clock);
        }

        private void Blast(Vector3 at, float power, bool seen)
        {
            if (power <= 0f) return;
            long clock = LR2HitchLog.Begin;
            at = Logged(at, 1000f);
            _yard.Burst(at, power, Seed(at, at));
            After(seen);
            LR2HitchLog.Took("blast on railings", clock);
        }

        /// <summary>Shows what the last round or blast did: the bars it hit and what falls at once, the rest within the next frames.</summary>
        private void After(bool seen)
        {
            foreach (var h in _yard.hits)
            {
                if (h.broke) { Sink(_yard.bars[h.bar].group); if (seen) LR2BentMetalSounds.Snap(h.point, h.size); }
                Refresh(h.bar);
            }
            foreach (var l in _yard.loose)
            {
                Refresh(l.bar);
                Drop(l, false);
            }
            for (int i = 0; i < _views.Length; i++)
                if (_yard.bars[i].version != _views[i].shown && !_views[i].waits) { _views[i].waits = true; _due.Add(i); }
        }

        /// <summary>The broken parts of this railing sink into their new place.</summary>
        private void Sink(int group)
        {
            for (int i = 0; i < _views.Length; i++)
            {
                var b = _yard.bars[i];
                if (b.group != group || b.cuts.Count == 0 || _sinking.Count >= 8) continue;
                if (_views[i].settle >= 1f) _sinking.Add(i);
                _views[i].settle = 0f;
            }
        }

        private void Update()
        {
            if (!_ready)
            {
                if (++_age >= 3) Setup();         // the other parts of the map set themselves up first
                return;
            }
            // the detail came or went (it is there about a second after the map): bars that are bent already change their section with it
            if (_round != Detail.LR2DetailBars.Round)
            {
                _round = Detail.LR2DetailBars.Round;
                for (int i = 0; i < _views.Length; i++) if (_yard.bars[i].Touched) Refresh(i, true);
            }
            if (_due.Count == 0 && _sinking.Count == 0) return;
            float until = Time.realtimeSinceStartup + FrameBudgetMs * 0.001f;
            for (int i = _sinking.Count - 1; i >= 0; i--)
            {
                int k = _sinking[i];
                _views[k].settle = Mathf.Min(1f, _views[k].settle + Time.deltaTime / SettleTime);
                if (_views[k].settle >= 1f) _sinking.RemoveAt(i);
                if (_yard.bars[k].Sinks || _views[k].settle >= 1f) Refresh(k, true);
            }
            while (_due.Count > 0)
            {
                int k = _due[0];
                _due.RemoveAt(0);
                _views[k].waits = false;
                Refresh(k);
                if (Time.realtimeSinceStartup > until) break;
            }
        }

        // ------------------------------------------------------------------------------------------------ what is drawn

        private void Refresh(int index, bool again = false)
        {
            var b = _yard.bars[index];
            var v = _views[index];
            if (b.version == v.shown && !again) return;
            v.shown = b.version;
            if (!b.Touched)
            {
                Original(v, true);
                if (v.go != null) v.go.SetActive(false);
                foreach (var x in v.boxes) x.enabled = false;      // a replay went back: the map's own boxes are on again
                return;
            }
            if (b.nodes.Count == 0) b.Trace(_yard.bars);
            Vector3 origin = b.Rest(b.length * 0.5f);
            s_mesh.Clear();
            for (int p = 0; p <= b.cuts.Count; p++) if (!b.gone[p]) s_mesh.Add(b, p, _yard.bars, origin, Ease(v.settle), Tube(v));
            if (v.go == null) v.go = Make(b.post ? "Bent post" : "Bent rail", v, transform, out v.mesh);
            v.go.transform.position = origin;
            Fill(v.mesh);
            v.go.SetActive(s_mesh.V.Count > 0);
            Original(v, false);
            Follow(b, v);
        }

        /// <summary>Round while the detail draws the whole bars round, or the first bullet would turn a pipe into a box.</summary>
        private static float Tube(View v) => Detail.LR2DetailBars.Round ? v.tube : 0f;

        private static float Ease(float t) => t >= 1f ? 1f : 1f - (1f - t) * (1f - t) * Mathf.Cos(t * 5.5f);

        private void Original(View v, bool there)
        {
            if (v.collider != null && there) v.collider.enabled = true;
            if (v.shared == null) { if (v.source != null) v.source.enabled = there; return; }
            if (v.shared.sharedMesh == null) return;
            // one tube of the quay railing's mesh: its triangles become points, or come back
            s_quay ??= v.shared.sharedMesh.GetIndices(0);
            if (s_quay.Length < (v.part + 1) * v.partSize) return;
            if (s_none == null || s_none.Length < v.partSize) s_none = new int[v.partSize];
            v.shared.sharedMesh.SetIndexBufferData(there ? s_quay : s_none, there ? v.part * v.partSize : 0, v.part * v.partSize, v.partSize,
                MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds);
        }

        private static int[] s_quay, s_none;

        private GameObject Make(string name, View v, Transform parent, out Mesh mesh)
        {
            var go = new GameObject(name) { layer = v.source.gameObject.layer };
            go.transform.SetParent(parent, false);
            mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = new[] { v.material, Steel(v.material) };
            r.shadowCastingMode = v.source.shadowCastingMode;
            r.receiveShadows = v.source.receiveShadows;
            r.renderingLayerMask = v.source.renderingLayerMask;
            r.lightProbeUsage = v.source.lightProbeUsage;
            r.reflectionProbeUsage = v.source.reflectionProbeUsage;
            if (v.source.HasPropertyBlock())
            {
                var block = new MaterialPropertyBlock();
                v.source.GetPropertyBlock(block);
                r.SetPropertyBlock(block, 0);
            }
            return go;
        }

        private static void Fill(Mesh mesh)
        {
            mesh.Clear();
            if (s_mesh.V.Count == 0) return;
            mesh.indexFormat = s_mesh.V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(s_mesh.V);
            mesh.SetNormals(s_mesh.N);
            mesh.SetTangents(s_mesh.T);
            mesh.SetUVs(0, s_mesh.UV);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(s_mesh.Skin, 0, false);
            mesh.SetTriangles(s_mesh.Bare, 1, false);
            mesh.RecalculateBounds();
        }

        /// <summary>Bare steel: soot in the holes, bright where it is torn, a dull darker edge where the paint begins. It does not glow.</summary>
        private static Material Steel(Material fallback)
        {
            if (s_steel != null) return s_steel;
            var shader = Shader.Find("HDRP/Lit");
            if (shader == null) return fallback;
            const int w = 128, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, false) { name = "LR2 torn steel", wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(LR2BentMesh.SteelTexture(w, h));
            tex.Apply(true, true);
            s_steel = new Material(shader) { name = "M_LR2_TornSteel", hideFlags = HideFlags.DontSave };
            s_steel.SetTexture("_BaseColorMap", tex);
            s_steel.SetColor("_BaseColor", Color.white);
            s_steel.SetFloat("_Metallic", 0.8f);
            s_steel.SetFloat("_Smoothness", 0.46f);
            return s_steel;
        }

        // ------------------------------------------------------------------------------------------------ what can be touched

        /// <summary>The colliders of the map stay until a bar has left its place by 2 cm or is broken; then straight boxes along the bent line.</summary>
        private void Follow(LR2BentBar b, View v)
        {
            if (v.collider == null) return;
            bool moved = b.cuts.Count > 0;
            for (int i = 0; i < b.nodes.Count && !moved; i++) moved = (b.nodes[i].p - b.Rest(b.nodes[i].s)).sqrMagnitude > 0.0004f;
            v.collider.enabled = !moved;
            int used = 0;
            if (moved)
                for (int i = 0; i + 1 < b.nodes.Count;)
                {
                    if (b.nodes[i].piece != b.nodes[i + 1].piece) { i++; continue; }
                    int to = i + 1;
                    while (to + 1 < b.nodes.Count && b.nodes[to + 1].piece == b.nodes[i].piece && Straight(b, i, to + 1)) to++;
                    Vector3 p = b.nodes[i].p, q = b.nodes[to].p, d = q - p;
                    if (d.sqrMagnitude > 1e-4f)
                    {
                        if (used == v.boxes.Count)
                        {
                            var go = new GameObject("Bent box") { layer = v.collider.gameObject.layer };
                            go.transform.SetParent(transform, false);
                            v.boxes.Add(go.AddComponent<BoxCollider>());
                        }
                        var box = v.boxes[used++];
                        box.transform.SetPositionAndRotation((p + q) * 0.5f, Quaternion.LookRotation(d, Mathf.Abs(Vector3.Dot(d.normalized, b.v)) > 0.9f ? b.u : b.v));
                        box.size = new Vector3(b.hu * 2f, b.hv * 2f, d.magnitude);
                        box.enabled = true;
                    }
                    i = to;
                }
            for (int i = used; i < v.boxes.Count; i++) v.boxes[i].enabled = false;
        }

        private static bool Straight(LR2BentBar b, int from, int to)
        {
            Vector3 p = b.nodes[from].p, d = b.nodes[to].p - p;
            float l = d.sqrMagnitude;
            for (int i = from + 1; i < to; i++)
            {
                Vector3 w = b.nodes[i].p - p;
                if ((w - d * (Vector3.Dot(w, d) / Mathf.Max(1e-6f, l))).sqrMagnitude > 0.012f * 0.012f) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------------------------------------ what falls

        /// <summary>A piece that nothing holds: one body with one box. <paramref name="lying"/>: it fell some time ago (a replay that jumps).</summary>
        private void Drop(in LR2BentYard.Loose l, bool lying)
        {
            var b = _yard.bars[l.bar];
            var v = _views[l.bar];
            int piece = b.PieceAt((l.lo + l.hi) * 0.5f);
            uint seed = LR2BentBar.Mix((uint)l.bar, (uint)Mathf.RoundToInt(l.lo * 1000f));
            Vector3 centre = b.Rest((l.lo + l.hi) * 0.5f);
            s_mesh.Clear();
            s_mesh.Add(b, piece, _yard.bars, centre, 1f, Tube(v));
            if (s_mesh.V.Count == 0) return;
            _pieces.RemoveAll(p => p == null);
            while (_pieces.Count >= MostPieces) { Destroy(_pieces[0].gameObject); _pieces.RemoveAt(0); }
            var go = Make("Loose bar", v, null, out var mesh);
            SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            Fill(mesh);
            go.layer = LR2Layers.Debris;
            go.transform.position = centre;
            float length = l.hi - l.lo;
            Vector3 axis = b.dir;
            // the mesh has the directions of the map, so the box needs a child when the bar is not along one of them
            int k = Mathf.Abs(axis.x) > 0.999f ? 0 : Mathf.Abs(axis.y) > 0.999f ? 1 : Mathf.Abs(axis.z) > 0.999f ? 2 : -1;
            Vector3 size = new Vector3(b.hu * 2f, b.hv * 2f, Mathf.Max(0.06f, length - 0.05f));
            if (k >= 0)
            {
                float thick = Mathf.Max(b.hu, b.hv) * 2f;
                Vector3 s = Vector3.one * thick;
                s[k] = size.z;
                go.AddComponent<BoxCollider>().size = s;
            }
            else
            {
                var child = new GameObject("Box") { layer = LR2Layers.Debris };
                child.transform.SetParent(go.transform, false);
                child.transform.localRotation = Quaternion.LookRotation(axis, b.v);
                child.AddComponent<BoxCollider>().size = size;
            }
            var part = go.AddComponent<LR2BentMetalPiece>();
            part.mesh = mesh;
            part.length = length;
            _pieces.Add(part);
            if (lying) { part.Lie(axis, Mathf.Max(b.hu, b.hv), l.way, seed); return; }
            var body = go.AddComponent<Rigidbody>();
            body.mass = Mathf.Max(0.3f, length * 3.7f * (b.hu + b.hv) / 0.05f);     // square tube of 50 mm with a wall of 2.5 mm: 3.7 kg a metre
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.maxDepenetrationVelocity = 1.5f;
            body.linearVelocity = l.way * (l.speed * Mathf.Lerp(0.5f, 1f, LR2BentBar.Hash(seed, 1))) + Vector3.up * (0.2f * l.speed * LR2BentBar.Hash(seed, 2));
            body.angularVelocity = new Vector3(LR2BentBar.Hash(seed, 3) - 0.5f, LR2BentBar.Hash(seed, 4) - 0.5f, LR2BentBar.Hash(seed, 5) - 0.5f) * (2.5f * l.speed / Mathf.Max(0.4f, length));
        }

        private void ClearPieces()
        {
            foreach (var p in _pieces) if (p != null) Destroy(p.gameObject);
            _pieces.Clear();
        }

        // ------------------------------------------------------------------------------------------------ for the picture runs

        internal struct Spot { public Vector3 middle, along, normal; public float length; public bool stairs, quay; }

        /// <summary>The top rails of the map, the longest first, each in the middle of a bay.</summary>
        internal List<Spot> Spots()
        {
            Setup();
            var list = new List<Spot>();
            foreach (var b in _yard.bars)
            {
                if (b.post || b.fixedBar || b.up < 0.9f) continue;
                float s = b.length * 0.5f;
                float below = 0f, above = b.length;
                foreach (var j in b.joints) { if (j.s <= s && j.s > below) below = j.s; if (j.s > s && j.s < above) above = j.s; }
                list.Add(new Spot { middle = b.Rest(Mathf.Lerp(below, above, 0.45f)), along = b.dir, normal = b.field.normal, length = b.length, stairs = Mathf.Abs(b.dir.y) > 0.1f, quay = b.round });
            }
            list.Sort((x, y) => y.length.CompareTo(x.length));
            return list;
        }

        internal void TestRound(Vector3 from, Vector3 to, string gun)
        {
            Round(from, to, gun, false, true);
            foreach (var h in _yard.hits)
                if (_views[h.bar].collider != null) ImpactSystem.SpawnBulletImpact(h.point, h.normal, h.way, SurfaceType.Metal, false, null, false);
        }

        internal void TestBlast(Vector3 at) => Blast(at, 1f, true);

        internal string Describe()
        {
            int touched = 0, cuts = 0, holes = 0, boxes = 0;
            foreach (var b in _yard.bars)
            {
                if (b.Touched) touched++;
                cuts += b.cuts.Count;
                holes += b.wounds.Count;
            }
            foreach (var v in _views) foreach (var x in v.boxes) if (x.enabled) boxes++;
            return $"{touched} bars touched, {holes} wounds, {cuts} breaks, {_pieces.Count} pieces, {boxes} boxes in place of the map's";
        }
    }

    /// <summary>A fallen piece of a railing: rings when it lands, lies still after that.</summary>
    internal sealed class LR2BentMetalPiece : MonoBehaviour
    {
        internal Mesh mesh;
        internal float length;
        private float _born, _rang;
        private int _rings;

        private void Awake() => _born = Time.time;
        private void OnDestroy() { if (mesh != null) Destroy(mesh); }

        private void OnCollisionEnter(Collision hit)
        {
            float speed = hit.relativeVelocity.magnitude;
            if (speed < 0.7f || _rings >= 5 || Time.time - _rang < 0.09f || Time.time - _born < 0.05f) return;
            _rang = Time.time;
            _rings++;
            LR2BentMetalSounds.Clang(hit.contactCount > 0 ? hit.GetContact(0).point : transform.position, length, Mathf.Clamp01(speed / 6f));
        }

        private void FixedUpdate()
        {
            if (Time.time - _born < 1f) return;
            var body = GetComponent<Rigidbody>();
            if (body == null) { enabled = false; return; }
            if (transform.position.y < -40f) { Destroy(gameObject); return; }
            if (!body.IsSleeping() && Time.time - _born < 12f) return;
            enabled = false;             // stays a body: a blast can throw it again
        }

        /// <summary>Puts it on the floor below, level, a little beside the railing on the side it fell to.</summary>
        internal void Lie(Vector3 axis, float half, Vector3 way, uint seed)
        {
            enabled = false;
            Vector3 flat = way;
            flat.y = 0f;
            Vector3 at = transform.position + flat * Mathf.Lerp(0.15f, 0.5f, LR2BentBar.Hash(seed, 6));
            if (!Physics.Raycast(at, Vector3.down, out var floor, 30f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) { gameObject.SetActive(false); return; }
            Vector3 level = axis - floor.normal * Vector3.Dot(axis, floor.normal);
            if (level.sqrMagnitude < 0.05f) level = Vector3.Cross(floor.normal, flat.sqrMagnitude > 0.01f ? Vector3.Cross(flat, floor.normal) : Vector3.right);
            Quaternion down = Quaternion.FromToRotation(axis, level.normalized);
            transform.SetPositionAndRotation(floor.point + floor.normal * (half + 0.004f), Quaternion.AngleAxis((LR2BentBar.Hash(seed, 7) - 0.5f) * 70f, floor.normal) * down);
        }
    }
}

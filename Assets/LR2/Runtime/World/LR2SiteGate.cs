using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using LR2.Core;
using LR2.Game;
using LR2.Net;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// 12-23 (user: "Make the map bigger to accomodate"): the part of a map behind its old edge where a missile hit. The editor step
    /// (LR2MapSite) adds one object at the end of the scene: this component, and below it one child that is switched off and holds everything
    /// new. Closed, nothing of the map is touched: old walls, old nav mesh, old minimap, the same match as before 12-23. Open, the child is
    /// switched on, the pieces of the old edge that the blast tore away are switched off, and the nav mesh, the minimap and (Saltworks) the
    /// ground under the new part are exchanged.
    /// <para>Who decides: a replay shows the map its match was played on (Meta, gunplay, "blastSite"); a guest takes what the host says; else
    /// the command line: <c>-lr2OldEdge</c> closes it, scripted runs keep it closed unless <c>-lr2BlastSite</c> is given, everybody else plays
    /// with it.</para>
    /// <para>Order: this runs before every other script of the scene. The nav mesh, the ground and the points for bots change in Awake, before
    /// anybody reads them. The old walls go in Start: WallBreach rolls its holes over all walls of the edge, in order, when the scene has
    /// loaded, and a missing wall would move the holes of all the others.</para>
    /// </summary>
    [DefaultExecutionOrder(-2000)]
    [DisallowMultipleComponent]
    public sealed class LR2SiteGate : MonoBehaviour
    {
        /// <summary>Written into Meta as blastSite. Another number if a later change of the part makes old replays wrong.</summary>
        public const int Version = 1;

        [SerializeField] private GameObject part;
        [Tooltip("Pieces of the old edge that go in Start, after WallBreach has cut its holes.")]
        [SerializeField] private GameObject[] walls = Array.Empty<GameObject>();
        [Tooltip("Everything else that is in the way: floors that get a hole, clip strips, lamps, plants, buildings.")]
        [SerializeField] private GameObject[] things = Array.Empty<GameObject>();
        [Header("Nav mesh")]
        [SerializeField] private NavMeshSurface surface;
        [SerializeField] private NavMeshData navOpen;
        [Header("Minimap")]
        [SerializeField] private MinimapData map;
        [SerializeField] private Texture2D mapOpen;
        [SerializeField] private Vector2 mapMin, mapMax;
        [Header("Ground (Saltworks)")]
        [SerializeField] private Terrain ground;
        [Tooltip("x, z, width, depth of the patch in samples of the height map; then the same for the layers.")]
        [SerializeField] private RectInt heightsAt, layersAt;
        [Tooltip("Heights as 16 bits, low byte first, row by row.")]
        [SerializeField, HideInInspector] private byte[] heights = Array.Empty<byte>();
        [Tooltip("Weights of the ground layers, one byte each, row by row.")]
        [SerializeField, HideInInspector] private byte[] layers = Array.Empty<byte>();

        public static LR2SiteGate Instance { get; private set; }

        /// <summary>What the host of a network match says; set before the scene is loaded, on the host and on every guest.</summary>
        public static bool NetOpen { get; set; }

        public bool IsOpen { get; private set; }

        /// <summary>For the match log: which form of the part was in play, 0 for the old edge.</summary>
        public static int InForce => Instance != null ? (Instance.IsOpen ? Version : 0) : Time.frameCount - s_lastFrame <= 1 ? s_last : 0;
        private static int s_last, s_lastFrame = -9;       // the log of a match left early is written while its scene goes away

        /// <summary>What this PC would play with: its command line.</summary>
        public static bool OwnWish => !LR2RunFlags.HasFlag("-lr2OldEdge") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.ServesPeople || LR2RunFlags.HasFlag("-lr2BlastSite"));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            NetOpen = false;
            s_lastFrame = -9;
        }

        private readonly List<GameObject> _thingsOff = new List<GameObject>(), _wallsOff = new List<GameObject>();
        private NavMeshData _navClosed;
        private Texture2D _mapClosed;
        private Vector2 _minClosed, _maxClosed;
        private TerrainData _groundClosed, _groundOpen;
        private bool _started, _wallsDue;

        private void Awake()
        {
            Instance = this;
            string why = "";
            bool open = false;
            try { open = Wanted(out why); }
            catch (Exception e) { Debug.LogWarning("[LR2] Blast site: could not decide, stays closed: " + e); }
            Set(open);
            Debug.Log($"[LR2] Blast site of {gameObject.scene.name}: {(IsOpen ? "open" : "closed")} ({why})");
        }

        private void Start()
        {
            _started = true;
            if (_wallsDue) WallsOff();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                s_last = InForce;
                s_lastFrame = Time.frameCount;
                Instance = null;
            }
            if (_groundOpen != null) Destroy(_groundOpen);
        }

        // ------------------------------------------------------------------------------------------------ who decides

        private static bool Wanted(out string why)
        {
            if (NetGame.Instance != null) { why = "the host's word"; return NetOpen; }
            if (ReplayStudio.IsActive && ReplayStudio.PendingSpec != null)
            {
                why = "the match in the replay";
                return MetaSays(ReplayStudio.PendingSpec.metaJsonPath, ReplayStudio.PendingSpec.eventsCsvPath);
            }
            if (TuringTestRunner.IsSessionActive)
            {
                var trial = TuringTestRunner.CurrentTrial;
                if (TuringTestRunner.IsReplayTrial(trial))
                {
                    why = "the match in the replay";
                    return MetaSays(trial.metaJsonPath, trial.eventsCsvPath);
                }
                // a live round must not be told from a recording by its map
                foreach (var other in TuringTestRunner.Queue)
                    if (TuringTestRunner.IsReplayTrial(other) && !MetaSays(other.metaJsonPath, other.eventsCsvPath))
                    {
                        why = "a recording of this test has the old edge";
                        return false;
                    }
            }
            if (ExperimentSessionRunner.IsSessionActive)       // all matches of an experiment are played on one map
            {
                why = "experiment session";
                return LR2RunFlags.HasFlag("-lr2BlastSite") && !LR2RunFlags.HasFlag("-lr2OldEdge");
            }
            why = LR2RunFlags.HasFlag("-lr2OldEdge") ? "-lr2OldEdge" : LR2RunFlags.HasFlag("-lr2BlastSite") ? "-lr2BlastSite"
                : LR2RunFlags.IsAutomatedRun ? "scripted run " + LR2RunFlags.AutomationReason : "a person plays";
            return OwnWish;
        }

        /// <summary>True when the log of that match says the part was open. Matches from before 12-23 have no such key: closed.</summary>
        private static bool MetaSays(string metaJsonPath, string eventsCsvPath) => MetaHas(metaJsonPath, eventsCsvPath, "\"blastSite\"\\s*:\\s*[1-9]");

        internal static bool MetaHas(string metaJsonPath, string eventsCsvPath, string pattern)
        {
            try
            {
                if ((string.IsNullOrEmpty(metaJsonPath) || !File.Exists(metaJsonPath)) && !string.IsNullOrEmpty(eventsCsvPath))
                {
                    var found = Directory.GetFiles(Path.GetDirectoryName(eventsCsvPath) ?? ".", "Meta_*.json");
                    metaJsonPath = found.Length > 0 ? found[0] : null;
                }
                return !string.IsNullOrEmpty(metaJsonPath) && File.Exists(metaJsonPath)
                       && Regex.IsMatch(File.ReadAllText(metaJsonPath), pattern);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }
        }

        /// <summary>A replay begins to read its log. Awake has normally chosen the same already; this is for a log that is opened later.</summary>
        internal static void ReplayBegin(string metaJsonPath, string eventsCsvPath)
        {
            if (Instance == null) return;
            bool open = MetaSays(metaJsonPath, eventsCsvPath);
            if (open == Instance.IsOpen) return;
            Instance.Set(open);
            Debug.Log("[LR2] Blast site: " + (open ? "opened" : "closed") + " for the match in the replay");
        }

        // ------------------------------------------------------------------------------------------------ open and closed

        /// <summary>Opens or closes the part. Closing puts back exactly what opening took.</summary>
        public void Set(bool open)
        {
            if (open == IsOpen || part == null) return;
            if (open && navOpen == null)
            {
                Debug.LogError($"[LR2] Blast site of {gameObject.scene.name}: the nav mesh with the part is missing, so the part stays closed (run LR2MapSite again)");
                return;
            }
            IsOpen = open;
            if (open)
            {
                if (map != null) { _mapClosed = map.mapTexture; _minClosed = map.worldMin; _maxClosed = map.worldMax; }
                if (surface != null) _navClosed = surface.navMeshData;
                Off(things, _thingsOff);
                PatchGround();
                part.SetActive(true);
                UseNav(navOpen);
                if (map != null && mapOpen != null) { map.mapTexture = mapOpen; map.worldMin = mapMin; map.worldMax = mapMax; }
                _wallsDue = true;
                if (_started) WallsOff();
            }
            else
            {
                part.SetActive(false);
                On(_wallsOff);
                _wallsDue = false;
                On(_thingsOff);
                if (ground != null && _groundClosed != null) UseGround(_groundClosed);
                UseNav(_navClosed);
                if (map != null && _mapClosed != null) { map.mapTexture = _mapClosed; map.worldMin = _minClosed; map.worldMax = _maxClosed; }
            }
        }

        private void WallsOff()
        {
            _wallsDue = false;
            Off(walls, _wallsOff);
        }

        private static void Off(GameObject[] all, List<GameObject> done)
        {
            done.Clear();
            foreach (var g in all)
            {
                if (g == null || !g.activeSelf) continue;
                g.SetActive(false);
                done.Add(g);
            }
        }

        private static void On(List<GameObject> done)
        {
            foreach (var g in done) if (g != null) g.SetActive(true);
            done.Clear();
        }

        private void UseNav(NavMeshData data)
        {
            if (surface == null || data == null || surface.navMeshData == data) return;
            surface.RemoveData();
            surface.navMeshData = data;
            if (surface.isActiveAndEnabled) surface.AddData();
        }

        private void PatchGround()
        {
            if (ground == null || heights.Length == 0) return;
            if (_groundOpen == null)
            {
                // from the collider: the drawn ground can be a copy with the sea end cut back (LR2Places.CutSeaEnd)
                var solid = ground.GetComponent<TerrainCollider>();
                _groundClosed = solid != null && solid.terrainData != null ? solid.terrainData : ground.terrainData;
                _groundOpen = PatchedCopy(_groundClosed, heightsAt, heights, layersAt, layers);
            }
            UseGround(_groundOpen);
        }

        private void UseGround(TerrainData data)
        {
            ground.terrainData = data;
            var col = ground.GetComponent<TerrainCollider>();
            if (col != null) col.terrainData = data;
        }

        /// <summary>The ground of the map with the patch in it. The asset itself is never written. The editor step uses the same method for its
        /// nav mesh and its picture.</summary>
        public static TerrainData PatchedCopy(TerrainData source, RectInt heightsAt, byte[] heights, RectInt layersAt, byte[] layers)
        {
            // not Instantiate: such a copy shares the pictures of the layers with the asset, and painting it would paint the asset
            var data = new TerrainData { name = source.name + " (blast site)", heightmapResolution = source.heightmapResolution };
            data.size = source.size;      // after the resolution, which changes it
            data.alphamapResolution = source.alphamapResolution;
            data.baseMapResolution = source.baseMapResolution;
            data.terrainLayers = source.terrainLayers;
            int hr = source.heightmapResolution, ar = source.alphamapResolution;
            data.SetHeights(0, 0, source.GetHeights(0, 0, hr, hr));
            if (source.alphamapLayers > 0) data.SetAlphamaps(0, 0, source.GetAlphamaps(0, 0, ar, ar));
            if (source.treePrototypes.Length > 0) { data.treePrototypes = source.treePrototypes; data.treeInstances = source.treeInstances; }
            if (source.detailPrototypes.Length > 0)
            {
                data.SetDetailResolution(source.detailResolution, source.detailResolutionPerPatch);
                data.SetDetailScatterMode(source.detailScatterMode);
                data.detailPrototypes = source.detailPrototypes;
                for (int k = 0; k < source.detailPrototypes.Length; k++) data.SetDetailLayer(0, 0, k, source.GetDetailLayer(0, 0, source.detailWidth, source.detailHeight, k));
            }
            var h = new float[heightsAt.height, heightsAt.width];
            for (int z = 0, i = 0; z < heightsAt.height; z++)
                for (int x = 0; x < heightsAt.width; x++, i += 2) h[z, x] = (heights[i] | heights[i + 1] << 8) / 65535f;
            data.SetHeights(heightsAt.x, heightsAt.y, h);
            int n = data.alphamapLayers;
            if (layers.Length == layersAt.width * layersAt.height * n && n > 0)
            {
                var a = new float[layersAt.height, layersAt.width, n];
                for (int z = 0, i = 0; z < layersAt.height; z++)
                    for (int x = 0; x < layersAt.width; x++)
                        for (int k = 0; k < n; k++, i++) a[z, x, k] = layers[i] / 255f;
                data.SetAlphamaps(layersAt.x, layersAt.y, a);
            }
            return data;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using LR2.Core;
using LR2.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace LR2.EditorTools
{
    /// <summary>
    /// B215 (12-13): finds places where a soldier can get stuck. A real CharacterController with the soldier's capsule is
    /// walked, dropped, jumped and mantled from the spawn points over the whole map, on a 0.4 m lattice, and every move
    /// that succeeds becomes a directed edge. Findings:
    ///   TRAP      a place that can be reached but has no way back to any spawn point, even with jump and mantle
    ///   WEDGE     a place where the capsule comes to rest without the controller reporting ground (the game then treats
    ///             the soldier as falling for ever: no jump, fall speed piling up)
    ///   JUMP-OUT  a place whose way back needs a jump or mantle (people manage, bots do not)
    ///   LEAK      a move that left the world
    ///   NAV-PINCH a NavMesh corridor narrower than the capsule: bots are routed through a gap the body cannot pass
    ///
    /// Unity -batchmode -executeMethod LR2.EditorTools.LR2StuckAudit.RunBatch -lr2StuckLabel &lt;label&gt; [-lr2StuckScenes LR2_Saltworks,...]
    /// Unity -batchmode -executeMethod LR2.EditorTools.LR2StuckAudit.SelfTestBatch     (built known-bad scene; exit code 1 if the audit misses it)
    /// Output: Logs/LR2_StuckAudit/&lt;label&gt;/&lt;scene&gt;.txt and .png (top view: grey = reachable, red = trap, magenta = wedge, yellow = jump-out)
    /// </summary>
    public static class LR2StuckAudit
    {
        // The soldier's capsule and movement. Sources: LR2ContentBuilder (CharacterController 1.8 x 0.38, centre 0.92, step 0.42,
        // slope 50, skin 0.04; walking 3.5, sprinting 6.1, jump velocity 5.2, gravity 17) and SoldierMovement (mantle 0.45-1.85 m
        // within 0.85 m; "in air" after 0.12 s without ground; air control rate 2). CheckAgainstPrefab warns when they drift.
        private const float Radius = 0.38f, Height = 1.8f, Step = 0.42f, Slope = 50f, Skin = 0.04f, CenterY = 0.92f;
        private const float WalkSpeed = 3.5f, SprintSpeed = 6.1f, JumpV = 5.2f, Gravity = 17f, Dt = 1f / 60f;
        private const float MantleMin = 0.45f, MantleMax = 1.85f, MantleReach = 0.85f;
        private const float MergeRadius = 0.3f;
        private const byte KWalk = 0, KDrop = 1, KJump = 2, KMantle = 3;
        private const int RestOk = 0, Airborne = 1, LeftWorld = 2;
        private static readonly int[] Dx = { 1, 1, 0, -1, -1, -1, 0, 1 }, Dz = { 0, 1, 1, 1, 0, -1, -1, -1 };
        private static readonly string[] KindName = { "walk", "drop", "jump", "mantle" };

        private sealed class Node
        {
            public Vector3 pos;
            public bool grounded, seed;
            public readonly List<int> to = new List<int>(8);
            public readonly List<byte> kind = new List<byte>(8);
        }

        private static float _cell = 0.4f;
        private static int _maxNodes = 400000;
        private static CharacterController _cc;
        private static Transform _probe;
        private static int _mask;
        private static float _floorY;
        private static long _moves;
        private static readonly List<Node> Nodes = new List<Node>();
        private static readonly Dictionary<long, List<int>> Cells = new Dictionary<long, List<int>>();
        private static readonly Queue<int> Open = new Queue<int>();
        private static readonly List<Vector3> Leaks = new List<Vector3>();

        // ------------------------------------------------------------------------------------------------ entry points

        public static void RunBatch()
        {
            int code = 0;
            bool[] matrix = SaveMatrix();
            try
            {
                string label = Arg("-lr2StuckLabel", "audit");
                _cell = float.TryParse(Arg("-lr2StuckCell", "0.4"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float c) ? Mathf.Clamp(c, 0.2f, 1f) : 0.4f;
                var scenes = new List<string>(LR2Session.MapScenes);
                string only = Arg("-lr2StuckScenes", "");
                if (only.Length > 0) scenes = only.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "LR2_StuckAudit", label);
                Directory.CreateDirectory(outDir);
                ApplyGameMatrix();
                CheckAgainstPrefab();
                var summary = new StringBuilder();
                foreach (string scene in scenes)
                {
                    string path = $"Assets/LR2/Scenes/{scene}.unity";
                    if (!File.Exists(path)) { Debug.LogWarning($"[LR2] Stuck audit: no scene at {path}"); continue; }
                    EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    Physics.SyncTransforms();
                    var seeds = Object.FindObjectsByType<SpawnPoint>().Select(s => s.transform.position).ToList();
                    var f = Audit(scene, seeds, true);
                    File.WriteAllText(Path.Combine(outDir, scene + ".txt"), f.report);
                    File.WriteAllBytes(Path.Combine(outDir, scene + ".png"), f.png);
                    string line = $"{scene}: nodes {Nodes.Count}, traps {f.trapNodes} in {f.traps.Count} clusters, wedges {f.wedgeNodes} in {f.wedges.Count}, " +
                                  $"jump-out {f.jumpOutNodes} in {f.jumpOuts.Count}, leaks {f.leaks}, nav pinches {f.pinches.Count}";
                    summary.AppendLine(line);
                    Debug.Log("[LR2] Stuck audit " + line);
                }
                File.WriteAllText(Path.Combine(outDir, "summary.txt"), summary.ToString());
            }
            catch (Exception e) { Debug.LogError($"[LR2] Stuck audit FAILED: {e}"); code = 1; }
            finally { RestoreMatrix(matrix); DestroyProbe(); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>Protocol v3 rule 1: the audit counts only after it is shown to catch a known-bad case.</summary>
        public static void SelfTestBatch()
        {
            int code = 0;
            bool[] matrix = SaveMatrix();
            try
            {
                ApplyGameMatrix();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                BuildSelfTestScene(out Bounds pitA, out Bounds pitB, out Bounds vee);
                Physics.SyncTransforms();
                var f = Audit("SelfTest", new List<Vector3> { new Vector3(-12f, 0.1f, 0f) }, false);
                string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "LR2_StuckAudit", "selftest");
                Directory.CreateDirectory(outDir);
                File.WriteAllText(Path.Combine(outDir, "SelfTest.txt"), f.report);
                File.WriteAllBytes(Path.Combine(outDir, "SelfTest.png"), f.png);

                var facts = new StringBuilder();
                int lowVee = -1;
                for (int i = 0; i < Nodes.Count; i++)
                    if (vee.Contains(Nodes[i].pos) && (lowVee < 0 || Nodes[i].pos.y < Nodes[lowVee].pos.y)) lowVee = i;
                if (lowVee >= 0)
                {
                    int veeCount = 0, veeWalk = 0;
                    float veeTop = float.MinValue;
                    for (int i = 0; i < Nodes.Count; i++)
                    {
                        if (!vee.Contains(Nodes[i].pos)) continue;
                        veeCount++;
                        if (f.canWalkBack[i]) veeWalk++;
                        veeTop = Mathf.Max(veeTop, Nodes[i].pos.y);
                    }
                    Vector3 lp = Nodes[lowVee].pos;
                    facts.AppendLine($"[STUCK-FACT] trough: {veeCount} places, heights {lp.y:0.00} to {veeTop:0.00}, {veeWalk} can walk back");
                    facts.AppendLine($"[STUCK-FACT] trough lowest place ({lp.x:0.00}, {lp.y:0.00}, {lp.z:0.00}) any move: {PathToSeed(lowVee, _ => true)}");
                    facts.AppendLine($"[STUCK-FACT] trough lowest place walk and drop only: {PathToSeed(lowVee, k => k == KWalk || k == KDrop)}");
                }
                foreach (float deg in new[] { 40f, 55f, 60f, 75f }) facts.AppendLine(SlopeFact(deg));

                bool moved = Nodes.Count > 200;
                int inA = 0, trapA = 0, inB = 0, trapB = 0, inVee = 0, badVee = 0, trapElsewhere = 0, onPlatform = 0;
                for (int i = 0; i < Nodes.Count; i++)
                {
                    Vector3 p = Nodes[i].pos;
                    bool trap = !f.canReturn[i], wedge = !Nodes[i].grounded;
                    if (p.y > 2.8f && p.x > 3.2f && p.x < 8.8f && Mathf.Abs(p.z) < 1.4f) onPlatform++;
                    if (pitA.Contains(p)) { inA++; if (trap) trapA++; }
                    else if (pitB.Contains(p)) { inB++; if (trap) trapB++; }
                    else if (vee.Contains(p)) { inVee++; if (trap || wedge) badVee++; }
                    else if (trap) trapElsewhere++;
                }
                var checks = new (string name, bool ok)[]
                {
                    ($"the controller moves in edit mode ({Nodes.Count} places found)", moved),
                    ($"the ramp and platform are reached ({onPlatform} places on the platform)", onPlatform > 10),
                    ($"the 2.6 m pit is entered and reported as a trap ({trapA} of {inA} places)", inA > 0 && trapA == inA),
                    ($"the 1.5 m pit is entered and is not a trap: mantle gets out ({trapB} traps of {inB} places)", inB > 0 && trapB == 0),
                    // The trough was first expected to trap. Measured (SlopeFact): the controller stays grounded on 55-75 degree
                    // slopes and gains about 0.7 m per jump on them, so it climbs out; the trough is a reported fact, not a check.
                    // WEDGE detection has no known-bad case yet: no built geometry has produced an ungrounded rest.
                    ($"the 60 degree trough is reached ({inVee} places; {badVee} trap or wedge, reported only)", inVee > 0),
                    ($"no trap is reported on open ground ({trapElsewhere})", trapElsewhere == 0),
                };
                var sb = new StringBuilder();
                sb.Append(facts);
                foreach (var c in checks)
                {
                    sb.AppendLine($"[STUCK-SELFTEST] {(c.ok ? "PASS" : "FAIL")} {c.name}");
                    if (!c.ok) code = 1;
                }
                sb.AppendLine($"[STUCK-SELFTEST] {(code == 0 ? "ALL PASS" : "FAILED")}");
                Debug.Log(sb.ToString());
                File.WriteAllText(Path.Combine(outDir, "result.txt"), sb.ToString());
            }
            catch (Exception e) { Debug.LogError($"[LR2] Stuck self-test FAILED: {e}"); code = 1; }
            finally { RestoreMatrix(matrix); DestroyProbe(); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static string Arg(string name, string fallback)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }

        // ------------------------------------------------------------------------------------------------ the audit

        private sealed class Findings
        {
            public string report;
            public byte[] png;
            public bool[] canReturn, canWalkBack;
            public List<List<int>> traps = new List<List<int>>(), wedges = new List<List<int>>(), jumpOuts = new List<List<int>>();
            public List<(Vector3 pos, float gap)> pinches = new List<(Vector3, float)>();
            public int trapNodes, wedgeNodes, jumpOutNodes, leaks;
        }

        private static Findings Audit(string scene, List<Vector3> seedPoints, bool nav)
        {
            double t0 = EditorApplication.timeSinceStartup;
            Nodes.Clear(); Cells.Clear(); Open.Clear(); Leaks.Clear();
            _moves = 0;
            MakeProbe();
            _mask = 0;
            for (int i = 0; i < 32; i++) if (!Physics.GetIgnoreLayerCollision(LR2Layers.Character, i)) _mask |= 1 << i;
            _mask &= ~(1 << LR2Layers.Character);
            float lowest = float.MaxValue;
            foreach (var c in Object.FindObjectsByType<Collider>()) if (c != null && c.enabled && !c.isTrigger) lowest = Mathf.Min(lowest, c.bounds.min.y);
            _floorY = (lowest == float.MaxValue ? 0f : lowest) - 6f;

            var seedIds = new List<int>();
            foreach (var s in seedPoints)
            {
                int r = Sim(s + Vector3.up * 0.15f, Vector3.forward, 0f, 0f, 0f);
                if (r == LeftWorld) continue;
                int id = FindOrAdd(_probe.position, r == RestOk);
                if (id >= 0 && !Nodes[id].seed) { Nodes[id].seed = true; seedIds.Add(id); }
            }
            int done = 0;
            while (Open.Count > 0)
            {
                Expand(Open.Dequeue());
                if (++done % 20000 == 0) Debug.Log($"[LR2] Stuck audit {scene}: {done} places expanded, {Nodes.Count} found, {_moves} moves");
            }

            var f = new Findings();
            int n = Nodes.Count;
            f.canReturn = ReverseReach(seedIds, _ => true);
            f.canWalkBack = ReverseReach(seedIds, k => k == KWalk || k == KDrop);
            var isTrap = new bool[n]; var isWedge = new bool[n]; var isJumpOut = new bool[n];
            for (int i = 0; i < n; i++)
            {
                isTrap[i] = !f.canReturn[i];
                isWedge[i] = !Nodes[i].grounded;
                isJumpOut[i] = f.canReturn[i] && !f.canWalkBack[i] && Nodes[i].grounded;
            }
            f.traps = Clusters(isTrap);
            f.wedges = Clusters(isWedge);
            f.jumpOuts = Clusters(isJumpOut).Where(c => c.Count >= 3).ToList();
            f.trapNodes = isTrap.Count(b => b);
            f.wedgeNodes = isWedge.Count(b => b);
            f.jumpOutNodes = f.jumpOuts.Sum(c => c.Count);
            f.leaks = Leaks.Count;
            if (nav) f.pinches = NavPinches();

            int edges = Nodes.Sum(x => x.to.Count);
            var sb = new StringBuilder();
            sb.AppendLine($"# LR2 stuck audit: {scene}");
            sb.AppendLine($"capsule {Height} x r{Radius}, step {Step}, slope {Slope}, jump {JumpV} m/s, gravity {Gravity}, mantle {MantleMin}-{MantleMax} m; lattice {_cell} m");
            sb.AppendLine($"seeds {seedIds.Count} (of {seedPoints.Count} points), places {n}, edges {edges}, controller moves {_moves}, {(EditorApplication.timeSinceStartup - t0):0.0} s" + (n >= _maxNodes ? "  ** NODE CAP REACHED: results incomplete **" : ""));
            sb.AppendLine();
            sb.AppendLine($"TRAPS (reachable, no way back even with jump and mantle): {f.trapNodes} places in {f.traps.Count} clusters");
            Describe(sb, f.traps, "T", true);
            sb.AppendLine($"WEDGES (capsule at rest without ground under it): {f.wedgeNodes} places in {f.wedges.Count} clusters");
            Describe(sb, f.wedges, "W", true);
            sb.AppendLine($"JUMP-OUT (the way back needs a jump or mantle; clusters of 3 or more): {f.jumpOutNodes} places in {f.jumpOuts.Count} clusters");
            Describe(sb, f.jumpOuts, "J", false);
            sb.AppendLine($"LEAKS (a move left the world): {Leaks.Count}");
            foreach (var p in Leaks.Take(30)) sb.AppendLine($"  from ({p.x:0.00}, {p.y:0.00}, {p.z:0.00})");
            sb.AppendLine($"NAV-PINCH (NavMesh corridor narrower than the capsule with its skin, {2f * (Radius + Skin):0.00} m): {f.pinches.Count}");
            foreach (var (pos, gap) in f.pinches) sb.AppendLine($"  gap {gap:0.00} m at ({pos.x:0.00}, {pos.y:0.00}, {pos.z:0.00})  near: {Near(pos, 0.9f)}");
            f.report = sb.ToString();
            f.png = Picture(isTrap, isWedge, isJumpOut);
            return f;
        }

        private static void Expand(int id)
        {
            Node n = Nodes[id];
            Vector3 p = n.pos;
            int ix = Mathf.FloorToInt(p.x / _cell), iz = Mathf.FloorToInt(p.z / _cell);
            bool nearObstacle = !n.grounded;
            for (int d = 0; d < 8; d++)
            {
                Vector3 flat = new Vector3((ix + Dx[d] + 0.5f) * _cell - p.x, 0f, (iz + Dz[d] + 0.5f) * _cell - p.z);
                float dist = flat.magnitude;
                if (dist < 0.05f) continue;
                int r = Sim(p, flat / dist, WalkSpeed, dist / WalkSpeed, 0f);
                if (r == LeftWorld) { Leaks.Add(p); nearObstacle = true; continue; }
                Vector3 q = _probe.position;
                float moved = Flat(q - p), dy = q.y - p.y;
                if (moved < dist * 0.6f || Mathf.Abs(dy) > 0.2f) nearObstacle = true;
                if (moved < 0.1f && Mathf.Abs(dy) < 0.1f) continue;
                Link(id, FindOrAdd(q, r == RestOk), dy < -(Step + 0.05f) ? KDrop : KWalk);
            }
            if (!nearObstacle) return;   // open floor: a jump lands where walking already goes

            for (int d = 0; d < 16; d++)
            {
                float ang = d * Mathf.PI / 8f;
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                if (n.grounded && (d & 1) == 0)   // the game refuses a jump while "in air"
                {
                    for (int s = 0; s < 2; s++)
                    {
                        int r = Sim(p, dir, s == 0 ? 1.8f : SprintSpeed, 0f, JumpV);
                        if (r == LeftWorld) { Leaks.Add(p); continue; }
                        Vector3 q = _probe.position;
                        if (Flat(q - p) < 0.15f && Mathf.Abs(q.y - p.y) < 0.15f) continue;
                        Link(id, FindOrAdd(q, r == RestOk), KJump);
                    }
                }
                if (TryMantle(p, dir, out Vector3 target))
                {
                    int r = Sim(target, dir, 0f, 0f, 0f);
                    if (r != LeftWorld) Link(id, FindOrAdd(_probe.position, r == RestOk), KMantle);
                }
            }
        }

        /// <summary>Moves the probe like SoldierMovement does. A walk holds the stick for inputSeconds; a jump (jumpV above 0)
        /// holds it until landing. Ends when the capsule rests on ground with no input.</summary>
        private static int Sim(Vector3 from, Vector3 dir, float speed, float inputSeconds, float jumpV)
        {
            Teleport(from);
            Vector3 want = dir * speed, hv = want;
            bool jumping = jumpV > 0f, air = jumping;
            float vy = jumpV, airT = 0f;
            int inputSteps = Mathf.CeilToInt(inputSeconds / Dt);
            for (int i = 0; i < 480; i++)
            {
                bool input = jumping ? air : i < inputSteps;
                if (!input)
                {
                    if (i > 0 && !air && _cc.isGrounded) return RestOk;
                    want = Vector3.zero;
                }
                if (air)
                {
                    vy = Mathf.Max(vy - Gravity * Dt, -40f);
                    hv = Vector3.Lerp(hv, want, 1f - Mathf.Exp(-2f * Dt));
                    _cc.Move((hv + Vector3.up * vy) * Dt);
                    if (_cc.isGrounded && vy <= 0.01f) { air = false; airT = 0f; jumping = false; inputSteps = 0; }
                }
                else
                {
                    hv = want;
                    _cc.Move(hv * Dt + Vector3.down * (2f * Dt));
                    if (_cc.isGrounded) airT = 0f;
                    else if ((airT += Dt) > 0.12f) { air = true; vy = 0f; }
                }
                _moves++;
                if (_probe.position.y < _floorY) return LeftWorld;
            }
            return Airborne;
        }

        /// <summary>The same tests as SoldierMovement.TryStartMantle.</summary>
        private static bool TryMantle(Vector3 feet, Vector3 fwd, out Vector3 target)
        {
            target = default;
            int env = LR2Layers.EnvironmentMask;
            bool blocked = false;
            for (float h = MantleMin; h <= MantleMax; h += 0.35f)
                if (Physics.Raycast(feet + Vector3.up * h, fwd, MantleReach, env, QueryTriggerInteraction.Ignore)) { blocked = true; break; }
            if (!blocked) return false;
            Vector3 probe = feet + fwd * (MantleReach * 0.9f) + Vector3.up * (MantleMax + 0.4f);
            if (!Physics.Raycast(probe, Vector3.down, out var top, MantleMax + 0.4f, env, QueryTriggerInteraction.Ignore)) return false;
            float ledge = top.point.y - feet.y;
            if (ledge < MantleMin || ledge > MantleMax || top.normal.y < 0.7f) return false;
            target = top.point + Vector3.up * 0.05f;
            Vector3 p1 = target + Vector3.up * (Radius + 0.05f), p2 = target + Vector3.up * (Height - Radius);
            return !Physics.CheckCapsule(p1, p2, Radius * 0.9f, env | (1 << LR2Layers.PlayerClip), QueryTriggerInteraction.Ignore);
        }

        private static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

        private static long Key(int ix, int iz) => (ix + 1000000L) * 4000037L + (iz + 1000000L);

        private static int FindOrAdd(Vector3 p, bool grounded)
        {
            int ix = Mathf.FloorToInt(p.x / _cell), iz = Mathf.FloorToInt(p.z / _cell);
            int best = -1;
            float bestD = MergeRadius;
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (!Cells.TryGetValue(Key(ix + dx, iz + dz), out var list)) continue;
                foreach (int id in list)
                {
                    Vector3 q = Nodes[id].pos;
                    if (Mathf.Abs(q.y - p.y) > 0.3f) continue;
                    float d = Flat(q - p);
                    if (d < bestD && Clear(p, q)) { best = id; bestD = d; }
                }
            }
            if (best >= 0)
            {
                if (grounded && !Nodes[best].grounded && bestD < 0.05f) Nodes[best].grounded = true;
                return best;
            }
            if (Nodes.Count >= _maxNodes) return -1;
            Nodes.Add(new Node { pos = p, grounded = grounded });
            long key = Key(ix, iz);
            if (!Cells.TryGetValue(key, out var cell)) Cells[key] = cell = new List<int>(2);
            cell.Add(Nodes.Count - 1);
            Open.Enqueue(Nodes.Count - 1);
            return Nodes.Count - 1;
        }

        /// <summary>Two nearby places are the same place only if the body can pass straight from one to the other
        /// (a thin wall or railing between them makes them different).</summary>
        private static bool Clear(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float dist = d.magnitude;
            if (dist < 0.02f) return true;
            return !Physics.CapsuleCast(a + Vector3.up * (Radius + 0.3f), a + Vector3.up * (Height - Radius), Radius * 0.8f, d / dist, dist, _mask, QueryTriggerInteraction.Ignore);
        }

        private static void Link(int from, int to, byte kind)
        {
            if (to < 0 || to == from) return;
            Node n = Nodes[from];
            for (int i = 0; i < n.to.Count; i++) if (n.to[i] == to && n.kind[i] == kind) return;
            n.to.Add(to);
            n.kind.Add(kind);
        }

        private static bool[] ReverseReach(List<int> seeds, Func<byte, bool> allow)
        {
            int n = Nodes.Count;
            var rev = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                Node node = Nodes[i];
                for (int e = 0; e < node.to.Count; e++)
                {
                    if (!allow(node.kind[e])) continue;
                    (rev[node.to[e]] ?? (rev[node.to[e]] = new List<int>(4))).Add(i);
                }
            }
            var seen = new bool[n];
            var q = new Queue<int>();
            foreach (int s in seeds) { seen[s] = true; q.Enqueue(s); }
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                if (rev[i] == null) continue;
                foreach (int j in rev[i]) if (!seen[j]) { seen[j] = true; q.Enqueue(j); }
            }
            return seen;
        }

        /// <summary>Shortest way from a place back to a spawn point over the allowed kinds of move, as text (for reading a finding).</summary>
        private static string PathToSeed(int from, Func<byte, bool> allow, int maxShown = 14)
        {
            var prev = new Dictionary<int, (int node, byte kind)> { [from] = (-1, 0) };
            var q = new Queue<int>();
            q.Enqueue(from);
            int end = -1;
            while (q.Count > 0 && end < 0)
            {
                int i = q.Dequeue();
                if (Nodes[i].seed) { end = i; break; }
                Node n = Nodes[i];
                for (int e = 0; e < n.to.Count; e++)
                {
                    if (!allow(n.kind[e]) || prev.ContainsKey(n.to[e])) continue;
                    prev[n.to[e]] = (i, n.kind[e]);
                    q.Enqueue(n.to[e]);
                }
            }
            if (end < 0) return "no way back";
            var steps = new List<string>();
            for (int i = end; prev[i].node >= 0; i = prev[i].node)
            {
                Vector3 p = Nodes[i].pos;
                steps.Add($"{KindName[prev[i].kind]} to ({p.x:0.00}, {p.y:0.00}, {p.z:0.00})");
            }
            steps.Reverse();
            // long walks are not interesting: keep the non-walk moves and the first steps
            var shown = new List<string>();
            int walks = 0;
            foreach (string st in steps)
            {
                bool walk = st.StartsWith("walk");
                if (walk && shown.Count >= 4) { walks++; continue; }
                if (walks > 0) { shown.Add($"... {walks} walk steps ..."); walks = 0; }
                shown.Add(st);
                if (shown.Count >= maxShown) break;
            }
            if (walks > 0) shown.Add($"... {walks} walk steps to a spawn point");
            return $"{steps.Count} moves: " + string.Join(" > ", shown);
        }

        private static List<List<int>> Clusters(bool[] inSet)
        {
            int n = Nodes.Count;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int i = 0; i < n; i++)
            {
                if (!inSet[i]) continue;
                foreach (int j in Nodes[i].to) if (inSet[j]) parent[Find(i)] = Find(j);
            }
            var groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < n; i++)
            {
                if (!inSet[i]) continue;
                int r = Find(i);
                if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<int>();
                g.Add(i);
            }
            return groups.Values.OrderByDescending(g => g.Count).ToList();
        }

        private static void Describe(StringBuilder sb, List<List<int>> clusters, string tag, bool entries)
        {
            int k = 0;
            foreach (var c in clusters.Take(60))
            {
                k++;
                var b = new Bounds(Nodes[c[0]].pos, Vector3.zero);
                foreach (int i in c) b.Encapsulate(Nodes[i].pos);
                Vector3 m = b.center;
                sb.AppendLine($"  {tag}{k}: {c.Count} places, centre ({m.x:0.00}, {m.y:0.00}, {m.z:0.00}), size ({b.size.x:0.0}, {b.size.y:0.0}, {b.size.z:0.0})  near: {Near(m, Mathf.Max(1f, b.extents.magnitude + 0.6f))}");
                if (!entries)
                {
                    int low = c[0];
                    foreach (int i in c) if (Nodes[i].pos.y < Nodes[low].pos.y) low = i;
                    sb.AppendLine($"      way out from ({Nodes[low].pos.x:0.00}, {Nodes[low].pos.y:0.00}, {Nodes[low].pos.z:0.00}): {PathToSeed(low, _ => true)}");
                    continue;
                }
                var inSet = new HashSet<int>(c);
                int shown = 0;
                for (int i = 0; i < Nodes.Count && shown < 3; i++)
                {
                    if (inSet.Contains(i)) continue;
                    Node n = Nodes[i];
                    for (int e = 0; e < n.to.Count && shown < 3; e++)
                    {
                        if (!inSet.Contains(n.to[e])) continue;
                        Vector3 q = Nodes[n.to[e]].pos;
                        sb.AppendLine($"      entered by {KindName[n.kind[e]]} from ({n.pos.x:0.00}, {n.pos.y:0.00}, {n.pos.z:0.00}) to ({q.x:0.00}, {q.y:0.00}, {q.z:0.00})");
                        shown++;
                    }
                }
            }
            if (clusters.Count > 60) sb.AppendLine($"  ... {clusters.Count - 60} more clusters");
            sb.AppendLine();
        }

        private static string Near(Vector3 feet, float radius)
        {
            var names = new List<string>();
            foreach (var c in Physics.OverlapSphere(feet + Vector3.up * 0.9f, radius, _mask, QueryTriggerInteraction.Ignore))
            {
                var parts = new List<string>();
                for (Transform t = c.transform; t != null && parts.Count < 3; t = t.parent) parts.Add(t.name);
                parts.Reverse();
                string name = string.Join("/", parts);
                if (!names.Contains(name)) names.Add(name);
                if (names.Count >= 6) break;
            }
            return names.Count == 0 ? "(nothing)" : string.Join(" | ", names);
        }

        // ------------------------------------------------------------------------------------------------ NavMesh pinches

        /// <summary>Boundary edges of the NavMesh whose corridor is so narrow that the real gap is under the capsule width.
        /// The agent radius is read from the bake settings; each candidate is confirmed by a capsule fit test.</summary>
        private static List<(Vector3 pos, float gap)> NavPinches()
        {
            var found = new List<(Vector3, float)>();
            var tri = NavMesh.CalculateTriangulation();
            if (tri.vertices == null || tri.vertices.Length == 0) return found;
            float agentRadius = NavMesh.GetSettingsCount() > 0 ? NavMesh.GetSettingsByIndex(0).agentRadius : 0.35f;
            float need = 2f * (Radius + Skin);
            var weld = new Dictionary<Vector3Int, int>();
            var map = new int[tri.vertices.Length];
            for (int i = 0; i < tri.vertices.Length; i++)
            {
                var k = Vector3Int.RoundToInt(tri.vertices[i] * 100f);
                if (!weld.TryGetValue(k, out int w)) weld[k] = w = i;
                map[i] = w;
            }
            var edges = new Dictionary<long, (int count, int a, int b, int third)>();
            for (int t = 0; t + 2 < tri.indices.Length; t += 3)
            for (int e = 0; e < 3; e++)
            {
                int a = map[tri.indices[t + e]], b = map[tri.indices[t + (e + 1) % 3]], c = map[tri.indices[t + (e + 2) % 3]];
                long key = Math.Min(a, b) * 10000019L + Math.Max(a, b);
                edges[key] = edges.TryGetValue(key, out var v) ? (v.count + 1, v.a, v.b, v.third) : (1, a, b, c);
            }
            foreach (var kv in edges)
            {
                if (kv.Value.count != 1) continue;
                Vector3 a = tri.vertices[kv.Value.a], b = tri.vertices[kv.Value.b], c = tri.vertices[kv.Value.third];
                Vector3 mid = (a + b) * 0.5f, along = b - a;
                along.y = 0f;
                if (along.sqrMagnitude < 0.01f) continue;
                Vector3 nrm = new Vector3(-along.z, 0f, along.x).normalized;
                if (Vector3.Dot(nrm, c - mid) < 0f) nrm = -nrm;
                Vector3 start = mid + nrm * 0.02f;
                if (!NavMesh.SamplePosition(start, out var sp, 0.08f, NavMesh.AllAreas)) continue;
                if (!NavMesh.Raycast(sp.position, sp.position + nrm * 0.6f, out var hit, NavMesh.AllAreas)) continue;
                float gap = hit.distance + 0.02f + 2f * agentRadius;
                if (gap >= need) continue;
                Vector3 centre = mid + nrm * ((hit.distance + 0.02f) * 0.5f);
                // confirmed only if the body really does not fit there
                if (!Physics.CheckCapsule(centre + Vector3.up * (Radius + Step + 0.05f), centre + Vector3.up * (Height - Radius), Radius + Skin - 0.005f, _mask, QueryTriggerInteraction.Ignore)) continue;
                bool dup = false;
                foreach (var (pos, _) in found) if ((pos - centre).sqrMagnitude < 0.36f) { dup = true; break; }
                if (!dup) found.Add((centre, gap));
            }
            return found;
        }

        // ------------------------------------------------------------------------------------------------ picture

        private static byte[] Picture(bool[] trap, bool[] wedge, bool[] jumpOut)
        {
            if (Nodes.Count == 0) return new Texture2D(4, 4).EncodeToPNG();
            const int px = 4;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            foreach (var n in Nodes)
            {
                minX = Mathf.Min(minX, n.pos.x); maxX = Mathf.Max(maxX, n.pos.x);
                minZ = Mathf.Min(minZ, n.pos.z); maxZ = Mathf.Max(maxZ, n.pos.z);
                minY = Mathf.Min(minY, n.pos.y); maxY = Mathf.Max(maxY, n.pos.y);
            }
            int w = Mathf.Clamp(Mathf.CeilToInt((maxX - minX) / _cell) + 3, 8, 2048) * px, h = Mathf.Clamp(Mathf.CeilToInt((maxZ - minZ) / _cell) + 3, 8, 2048) * px;
            var pix = new Color32[w * h];
            for (int i = 0; i < pix.Length; i++) pix[i] = new Color32(12, 14, 18, 255);
            var rank = new byte[w * h];
            for (int i = 0; i < Nodes.Count; i++)
            {
                Node n = Nodes[i];
                byte r;
                Color32 c;
                if (trap[i]) { r = 5; c = new Color32(255, 40, 40, 255); }
                else if (wedge[i]) { r = 4; c = new Color32(255, 60, 255, 255); }
                else if (n.seed) { r = 3; c = new Color32(60, 230, 90, 255); }
                else if (jumpOut[i]) { r = 2; c = new Color32(240, 210, 60, 255); }
                else
                {
                    r = 1;
                    byte g = (byte)(70 + 150f * Mathf.InverseLerp(minY, Mathf.Max(maxY, minY + 0.01f), n.pos.y));
                    c = new Color32(g, g, g, 255);
                }
                int cx = (Mathf.FloorToInt((n.pos.x - minX) / _cell) + 1) * px, cz = (Mathf.FloorToInt((n.pos.z - minZ) / _cell) + 1) * px;
                for (int y = 0; y < px; y++)
                for (int x = 0; x < px; x++)
                {
                    int k = (cz + y) * w + cx + x;
                    if (k < 0 || k >= pix.Length || rank[k] > r) continue;
                    rank[k] = r;
                    pix[k] = c;
                }
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(pix);
            tex.Apply(false, false);
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            return png;
        }

        // ------------------------------------------------------------------------------------------------ probe and physics setup

        private static void MakeProbe()
        {
            DestroyProbe();
            var go = new GameObject("[LR2_StuckProbe]") { hideFlags = HideFlags.HideAndDontSave, layer = LR2Layers.Character };
            _cc = go.AddComponent<CharacterController>();
            _cc.height = Height;
            _cc.radius = Radius;
            _cc.center = new Vector3(0f, CenterY, 0f);
            _cc.stepOffset = Step;
            _cc.slopeLimit = Slope;
            _cc.skinWidth = Skin;
            _probe = go.transform;
        }

        private static void DestroyProbe()
        {
            if (_probe != null) Object.DestroyImmediate(_probe.gameObject);
            _probe = null;
            _cc = null;
        }

        private static void Teleport(Vector3 p)
        {
            _cc.enabled = false;
            _probe.position = p;
            _cc.enabled = true;
        }

        private static bool[] SaveMatrix()
        {
            var m = new bool[32 * 32];
            for (int i = 0; i < 32; i++) for (int j = 0; j < 32; j++) m[i * 32 + j] = Physics.GetIgnoreLayerCollision(i, j);
            return m;
        }

        private static void RestoreMatrix(bool[] m)
        {
            for (int i = 0; i < 32; i++) for (int j = i; j < 32; j++) Physics.IgnoreLayerCollision(i, j, m[i * 32 + j]);
        }

        /// <summary>The game sets its layer rules at run time (LR2Layers.ConfigurePhysics); the audit needs the same rules in edit mode.</summary>
        private static void ApplyGameMatrix()
        {
            var m = typeof(LR2Layers).GetMethod("ConfigurePhysics", BindingFlags.NonPublic | BindingFlags.Static);
            if (m != null) m.Invoke(null, null);
            else Debug.LogWarning("[LR2] Stuck audit: LR2Layers.ConfigurePhysics not found; using the project's layer matrix as it is");
        }

        private static void CheckAgainstPrefab()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/LR2/Prefabs/Characters/LR2_Soldier_Bot.prefab");
            var cc = prefab != null ? prefab.GetComponent<CharacterController>() : null;
            if (cc == null) { Debug.LogWarning("[LR2] Stuck audit: soldier prefab not found; capsule constants not checked"); return; }
            if (Mathf.Abs(cc.radius - Radius) > 0.001f || Mathf.Abs(cc.height - Height) > 0.001f || Mathf.Abs(cc.stepOffset - Step) > 0.001f
                || Mathf.Abs(cc.slopeLimit - Slope) > 0.01f || Mathf.Abs(cc.skinWidth - Skin) > 0.001f)
                Debug.LogWarning($"[LR2] Stuck audit: the soldier capsule changed (prefab r{cc.radius} h{cc.height} step {cc.stepOffset} slope {cc.slopeLimit} skin {cc.skinWidth}); update the constants in LR2StuckAudit");
        }

        // ------------------------------------------------------------------------------------------------ known-bad scene

        /// <summary>What the engine's controller really does on a slope of the given angle: measured, not assumed.</summary>
        private static string SlopeFact(float deg)
        {
            var go = GameObject.Find($"Slope{deg:0}");
            if (go == null) return $"[STUCK-FACT] slope {deg:0}: not built";
            Vector3 c = go.transform.position;
            Sim(new Vector3(c.x, c.y + 1.2f, c.z), Vector3.right, 0f, 0f, 0f);
            Vector3 p0 = _probe.position;
            bool g0 = _cc.isGrounded;
            for (int i = 0; i < 120; i++) _cc.Move(Vector3.down * (2f * Dt));
            Vector3 p1 = _probe.position;
            bool g1 = _cc.isGrounded;
            for (int i = 0; i < 60; i++) _cc.Move(Vector3.right * (WalkSpeed * Dt) + Vector3.down * (2f * Dt));
            Vector3 p2 = _probe.position;
            bool g2 = _cc.isGrounded;
            Teleport(p1);
            for (int i = 0; i < 60; i++) _cc.Move(new Vector3(0.7071f, 0f, 0.7071f) * (WalkSpeed * Dt) + Vector3.down * (2f * Dt));
            Vector3 p3 = _probe.position;
            int r = Sim(p1, Vector3.right, 1.8f, 0f, JumpV);
            Vector3 p4 = _probe.position;
            return $"[STUCK-FACT] slope {deg:0} deg: lands grounded {g0}; 2 s standing slides {(p0.y - p1.y):0.000} m (grounded {g1}); " +
                   $"1 s walking uphill climbs {(p2.y - p1.y):0.000} m (grounded {g2}); 1 s walking diagonally climbs {(p3.y - p1.y):0.000} m; " +
                   $"one jump uphill gains {(p4.y - p1.y):0.000} m ({(r == RestOk ? "rests" : "no rest")})";
        }

        private static void Box(string name, Vector3 centre, Vector3 size, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetPositionAndRotation(centre, rot);
            go.transform.localScale = size;
            go.layer = LR2Layers.Default;
        }

        private static void Box(string name, Vector3 centre, Vector3 size) => Box(name, centre, size, Quaternion.identity);

        private static void BuildSelfTestScene(out Bounds pitA, out Bounds pitB, out Bounds vee)
        {
            Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            Box("EdgeN", new Vector3(0f, 2.5f, 20.25f), new Vector3(41f, 5f, 0.5f));
            Box("EdgeS", new Vector3(0f, 2.5f, -20.25f), new Vector3(41f, 5f, 0.5f));
            Box("EdgeE", new Vector3(20.25f, 2.5f, 0f), new Vector3(0.5f, 5f, 41f));
            Box("EdgeW", new Vector3(-20.25f, 2.5f, 0f), new Vector3(0.5f, 5f, 41f));

            // a platform 3 m up, reached by a 25 degree ramp from the west
            Box("Platform", new Vector3(6f, 2.85f, 0f), new Vector3(6f, 0.3f, 3f));
            Box("Ramp", new Vector3(-0.173f, 1.409f, 0f), new Vector3(7.6f, 0.2f, 3f), Quaternion.Euler(0f, 0f, 25f));

            // KNOWN BAD 1: a 2 x 2 m pit with 2.6 m walls east of the platform. You can drop in; jump (0.8 m) and mantle (1.85 m) cannot get out.
            Box("PitA_W", new Vector3(9.1f, 1.3f, 0f), new Vector3(0.2f, 2.6f, 2.4f));
            Box("PitA_E", new Vector3(11.3f, 1.3f, 0f), new Vector3(0.2f, 2.6f, 2.4f));
            Box("PitA_N", new Vector3(10.2f, 1.3f, 1.1f), new Vector3(2f, 2.6f, 0.2f));
            Box("PitA_S", new Vector3(10.2f, 1.3f, -1.1f), new Vector3(2f, 2.6f, 0.2f));
            pitA = new Bounds(new Vector3(10.2f, 0.6f, 0f), new Vector3(1.9f, 1.6f, 1.9f));

            // KNOWN GOOD: the same pit with 1.5 m walls 0.6 m thick on open ground. Mantle gets in and out.
            Box("PitB_W", new Vector3(-9.3f, 0.75f, 9f), new Vector3(0.6f, 1.5f, 3.2f));
            Box("PitB_E", new Vector3(-6.7f, 0.75f, 9f), new Vector3(0.6f, 1.5f, 3.2f));
            Box("PitB_N", new Vector3(-8f, 0.75f, 10.3f), new Vector3(2f, 1.5f, 0.6f));
            Box("PitB_S", new Vector3(-8f, 0.75f, 7.7f), new Vector3(2f, 1.5f, 0.6f));
            pitB = new Bounds(new Vector3(-8f, 0.5f, 9f), new Vector3(1.9f, 1.4f, 1.9f));

            // KNOWN BAD 2: a trough of two 60 degree plates north of the platform, closed at both ends. Too steep to walk or mantle.
            Box("Vee_S", new Vector3(6f, 1.3325f, 2.038f), new Vector3(4f, 0.2f, 2.5f), Quaternion.Euler(60f, 0f, 0f));
            Box("Vee_N", new Vector3(6f, 1.3325f, 3.4616f), new Vector3(4f, 0.2f, 2.5f), Quaternion.Euler(-60f, 0f, 0f));
            Box("Vee_CapW", new Vector3(3.9f, 1.5f, 2.75f), new Vector3(0.2f, 3f, 2.9f));
            Box("Vee_CapE", new Vector3(8.1f, 1.5f, 2.75f), new Vector3(0.2f, 3f, 2.9f));
            vee = new Bounds(new Vector3(6f, 1.4f, 2.75f), new Vector3(4f, 2.6f, 2.4f));

            // measuring slopes (rise toward +x), outside the walked area's interest: used by SlopeFact only
            float z = -17f;
            int slopeIndex = 0;
            foreach (float deg in new[] { 40f, 55f, 60f, 75f })
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"Slope{deg:0}";
                go.transform.SetPositionAndRotation(new Vector3(60f + slopeIndex++ * 20f, 6f, z), Quaternion.Euler(0f, 0f, deg));
                go.transform.localScale = new Vector3(14f, 0.2f, 3f);
            }
        }
    }
}

using System.Collections.Generic;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B440: Deterministically spawns extra explosive fuel barrel pairs/groups and gas bottles
    /// at industrial fuel points on each combat map, avoiding spawns, fire hazards, and single-way chokepoints.
    /// Runs before <see cref="NetWorld.Number"/> so host, clients, and replays assign identical IDs.
    /// Off with <c>-lr2NoGreatBlast</c> or <c>-lr2NoExtraBarrels</c>.
    /// </summary>
    public static class LR2ExtraBarrels
    {
        private const int MaxExtraFuelBarrels = 10;
        private const int MaxExtraGasBottles = 3;
        private const float MinSpawnDist = 7.5f;
        private const float MinFireDist = 2.8f;
        private const float MinGroupSpacing = 7.5f;
        private const string RootName = "[LR2 Extra Barrels]";

        private static readonly HashSet<SceneHandle> s_doneScenes = new HashSet<SceneHandle>();
        private static readonly Vector3[] s_cardinals =
        {
            Vector3.forward, Vector3.right, Vector3.back, Vector3.left
        };

        public static int SpawnedCount { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            s_doneScenes.Clear();
            SpawnedCount = 0;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) s_doneScenes.Clear();
            if (!LR2GreatBlastGate.ExtraBarrelsOn) return;
            Ensure(scene);
        }

        /// <summary>For match replay: ensures extra barrels match whether the logged match had them.</summary>
        internal static void ReplayPrepare(bool wanted)
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) return;
            if (wanted)
            {
                s_doneScenes.Remove(scene.handle);
                Ensure(scene, force: true);
            }
            else
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name == RootName) Object.Destroy(root);
                }
                s_doneScenes.Add(scene.handle);
            }
        }

        /// <summary>Idempotently places extra explosive barrels in <paramref name="scene"/>.</summary>
        public static void Ensure(Scene scene, bool force = false)
        {
            if (!scene.IsValid() || !IsCombatMap(scene.name)) return;
            if (!force && !LR2GreatBlastGate.ExtraBarrelsOn) return;
            if (!s_doneScenes.Add(scene.handle)) return;
            if (HasRoot(scene)) return;

            try { Populate(scene); }
            catch (System.Exception e) { Debug.LogWarning("[LR2] B440 extra barrels failed: " + e.Message); }
        }

        private static bool IsCombatMap(string name) =>
            name == "LR2_Saltworks" || name == "LR2_Deadsector" || name == "LR2_Foundry" || name == "LR2_TestRange";

        private static bool HasRoot(Scene scene)
        {
            foreach (var r in scene.GetRootGameObjects())
                if (r.name == RootName) return true;
            return false;
        }

        private static void Populate(Scene scene)
        {
            int mapSeed = 1717;
            DestructibleProp fuelTemplate = null;
            DestructibleProp gasTemplate = null;
            var existingBarrels = new List<Transform>(24);
            var firePositions = new List<Vector3>(16);
            var spawnPositions = new List<Vector3>(24);
            var coverAnchors = new List<Transform>(64);

            foreach (var root in scene.GetRootGameObjects())
            {
                var mr = root.GetComponentInChildren<MapRoot>(true);
                if (mr != null && mr.config != null) mapSeed = mr.config.seed;

                var props = root.GetComponentsInChildren<DestructibleProp>(true);
                for (int i = 0; i < props.Length; i++)
                {
                    var p = props[i];
                    if (p == null || !p.gameObject.activeInHierarchy) continue;
                    string n = p.name;
                    if (n.StartsWith("SM_Barrel_01", System.StringComparison.OrdinalIgnoreCase))
                    {
                        existingBarrels.Add(p.transform);
                        if (fuelTemplate == null && p.explosive) fuelTemplate = p;
                    }
                    else if (n.StartsWith("SM_Gascylender", System.StringComparison.OrdinalIgnoreCase))
                    {
                        if (gasTemplate == null && p.explosive) gasTemplate = p;
                    }
                    else if (n.StartsWith("SM_Crate", System.StringComparison.OrdinalIgnoreCase) ||
                             n.StartsWith("SM_Jersey", System.StringComparison.OrdinalIgnoreCase) ||
                             n.StartsWith("SM_Woodpallet", System.StringComparison.OrdinalIgnoreCase))
                    {
                        coverAnchors.Add(p.transform);
                    }
                }

                var fires = root.GetComponentsInChildren<FireHazard>(true);
                for (int i = 0; i < fires.Length; i++)
                    if (fires[i] != null) firePositions.Add(fires[i].transform.position);

                var spawns = root.GetComponentsInChildren<SpawnPoint>(true);
                for (int i = 0; i < spawns.Length; i++)
                    if (spawns[i] != null) spawnPositions.Add(spawns[i].transform.position);
            }

            if (fuelTemplate == null && gasTemplate == null) return;
            if (LR2GreatBlastGate.Enabled) LR2GreatBlastAudio.Warm();

            uint rng = (uint)(mapSeed ^ WallBreach.StableHash(scene.name + "|B440ExtraBarrels"));
            if (rng == 0u) rng = 0xB4401717u;

            var holder = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(holder, scene);

            var placedGroups = new List<Vector3>(16);
            var placedSpots = new List<Vector3>(24);
            int fuelCount = 0;
            int gasCount = 0;

            // Priority A: pair lonely existing fuel barrels so they become natural fuel points.
            for (int i = 0; i < existingBarrels.Count && fuelCount < MaxExtraFuelBarrels; i++)
            {
                Transform b = existingBarrels[i];
                if (b == null || fuelTemplate == null) break;
                Vector3 bp = b.position;
                bool hasNeighbour = false;
                for (int j = 0; j < existingBarrels.Count; j++)
                {
                    if (i == j || existingBarrels[j] == null) continue;
                    if ((existingBarrels[j].position - bp).sqrMagnitude < 2.2f * 2.2f) { hasNeighbour = true; break; }
                }
                if (hasNeighbour) continue;

                float startAng = Next01(ref rng) * 360f;
                for (int k = 0; k < 6; k++)
                {
                    float ang = (startAng + k * 60f) * Mathf.Deg2Rad;
                    float dist = Mathf.Lerp(0.76f, 0.98f, Next01(ref rng));
                    Vector3 cand = new Vector3(bp.x + Mathf.Cos(ang) * dist, bp.y + 0.5f, bp.z + Mathf.Sin(ang) * dist);
                    if (!TryGroundAndValidate(cand, spawnPositions, firePositions, placedSpots, out Vector3 ground)) continue;
                    SpawnClone(fuelTemplate, holder.transform, "SM_Barrel_01_B440_" + fuelCount, ground, Next01(ref rng) * 360f, true);
                    placedSpots.Add(ground);
                    placedGroups.Add(bp);
                    fuelCount++;
                    // Occasionally form a trio at roomy spots
                    if (fuelCount < MaxExtraFuelBarrels && Next01(ref rng) < 0.35f)
                    {
                        float ang2 = ang + 1.08f;
                        Vector3 cand2 = new Vector3(bp.x + Mathf.Cos(ang2) * 0.86f, bp.y + 0.5f, bp.z + Mathf.Sin(ang2) * 0.86f);
                        if (TryGroundAndValidate(cand2, spawnPositions, firePositions, placedSpots, out Vector3 ground2))
                        {
                            SpawnClone(fuelTemplate, holder.transform, "SM_Barrel_01_B440_" + fuelCount, ground2, Next01(ref rng) * 360f, true);
                            placedSpots.Add(ground2);
                            fuelCount++;
                        }
                    }
                    break;
                }
            }

            // Priority B: additional pairs beside industrial cover/crates/pallets.
            Shuffle(coverAnchors, ref rng);
            for (int i = 0; i < coverAnchors.Count && (fuelCount + 2 <= MaxExtraFuelBarrels || gasCount < MaxExtraGasBottles); i++)
            {
                Transform a = coverAnchors[i];
                if (a == null) continue;
                Vector3 ap = a.position;
                if (TooClose(ap, placedGroups, MinGroupSpacing)) continue;

                float baseAng = Next01(ref rng) * 360f;
                bool placed = false;
                for (int k = 0; k < 4 && !placed; k++)
                {
                    float ang = (baseAng + k * 90f) * Mathf.Deg2Rad;
                    float dist = Mathf.Lerp(1.15f, 1.55f, Next01(ref rng));
                    Vector3 cand = new Vector3(ap.x + Mathf.Cos(ang) * dist, ap.y + 0.8f, ap.z + Mathf.Sin(ang) * dist);
                    if (!TryGroundAndValidate(cand, spawnPositions, firePositions, placedSpots, out Vector3 ground)) continue;

                    if (fuelTemplate != null && fuelCount < MaxExtraFuelBarrels)
                    {
                        SpawnClone(fuelTemplate, holder.transform, "SM_Barrel_01_B440_" + fuelCount, ground, Next01(ref rng) * 360f, true);
                        placedSpots.Add(ground);
                        fuelCount++;

                        if (fuelCount < MaxExtraFuelBarrels)
                        {
                            float sideAng = ang + 1.5708f;
                            Vector3 partner = new Vector3(ground.x + Mathf.Cos(sideAng) * 0.82f, ground.y + 0.5f, ground.z + Mathf.Sin(sideAng) * 0.82f);
                            if (TryGroundAndValidate(partner, spawnPositions, firePositions, placedSpots, out Vector3 ground2))
                            {
                                SpawnClone(fuelTemplate, holder.transform, "SM_Barrel_01_B440_" + fuelCount, ground2, Next01(ref rng) * 360f, true);
                                placedSpots.Add(ground2);
                                fuelCount++;
                            }
                        }
                        if (gasTemplate != null && gasCount < MaxExtraGasBottles && Next01(ref rng) < 0.45f)
                        {
                            float gAng = ang - 1.5708f;
                            Vector3 gCand = new Vector3(ground.x + Mathf.Cos(gAng) * 0.78f, ground.y + 0.5f, ground.z + Mathf.Sin(gAng) * 0.78f);
                            if (TryGroundAndValidate(gCand, spawnPositions, firePositions, placedSpots, out Vector3 gGround))
                            {
                                SpawnClone(gasTemplate, holder.transform, "SM_Gascylender_B440_" + gasCount, gGround, Next01(ref rng) * 360f, false);
                                placedSpots.Add(gGround);
                                gasCount++;
                            }
                        }
                        placedGroups.Add(ground);
                        placed = true;
                    }
                    else if (gasTemplate != null && gasCount < MaxExtraGasBottles)
                    {
                        SpawnClone(gasTemplate, holder.transform, "SM_Gascylender_B440_" + gasCount, ground, Next01(ref rng) * 360f, false);
                        placedSpots.Add(ground);
                        placedGroups.Add(ground);
                        gasCount++;
                        placed = true;
                    }
                }
            }

            SpawnedCount = fuelCount + gasCount;
            if (SpawnedCount == 0) Object.Destroy(holder);
            else Debug.Log($"[LR2] B440 extra barrels on {scene.name}: {fuelCount} fuel barrels, {gasCount} gas bottles");
        }

        private static bool TryGroundAndValidate(Vector3 probe, List<Vector3> spawns, List<Vector3> fires, List<Vector3> placed, out Vector3 ground)
        {
            ground = probe;
            if (!Physics.Raycast(probe + Vector3.up * 1.0f, Vector3.down, out var hit, 4.0f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                return false;
            if (hit.normal.y < 0.92f) return false;
            ground = hit.point;

            // Reject submerged locations
            if (Physics.Raycast(ground + Vector3.up * 2.5f, Vector3.down, 2.45f, 1 << LR2Layers.Water, QueryTriggerInteraction.Ignore))
                return false;

            if (TooClose(ground, spawns, MinSpawnDist)) return false;
            if (TooClose(ground, fires, MinFireDist)) return false;
            if (TooClose(ground, placed, 0.62f)) return false;

            // Barrel footprint clearance
            int blockMask = LR2Layers.EnvironmentMask | (1 << LR2Layers.PlayerClip);
            Vector3 p0 = ground + Vector3.up * 0.40f;
            Vector3 p1 = ground + Vector3.up * 0.95f;
            if (Physics.CheckCapsule(p0, p1, 0.34f, blockMask, QueryTriggerInteraction.Ignore))
                return false;

            // No-chokepoint rule: never block the only walkable way. Require at least 2 open perpendicular directions on the NavMesh.
            int openMask = 0;
            for (int c = 0; c < 4; c++)
            {
                Vector3 side = ground + s_cardinals[c] * 1.4f;
                if (!NavMesh.SamplePosition(side, out var navHit, 0.75f, NavMesh.AllAreas)) continue;
                if (Mathf.Abs(navHit.position.y - ground.y) > 0.8f) continue;
                if (Physics.CheckCapsule(navHit.position + Vector3.up * 0.45f, navHit.position + Vector3.up * 1.55f, 0.35f, blockMask, QueryTriggerInteraction.Ignore))
                    continue;
                openMask |= 1 << c;
            }
            bool hasPerpOpen = ((openMask & 1) != 0 && (openMask & 2) != 0)
                            || ((openMask & 2) != 0 && (openMask & 4) != 0)
                            || ((openMask & 4) != 0 && (openMask & 8) != 0)
                            || ((openMask & 8) != 0 && (openMask & 1) != 0);
            return hasPerpOpen;
        }

        private static bool TooClose(Vector3 p, List<Vector3> list, float minDist)
        {
            float sq = minDist * minDist;
            for (int i = 0; i < list.Count; i++)
            {
                if ((list[i] - p).sqrMagnitude < sq) return true;
            }
            return false;
        }

        private static void SpawnClone(DestructibleProp template, Transform parent, string name, Vector3 ground, float yawDeg, bool isFuelBarrel)
        {
            var go = Object.Instantiate(template.gameObject, parent, true);
            go.name = name;
            go.transform.SetPositionAndRotation(ground, Quaternion.Euler(0f, yawDeg, 0f));

            // Strip any nested hazards, cover markers, or prior modular-part runtime state.
            foreach (var fh in go.GetComponentsInChildren<FireHazard>(true)) Object.DestroyImmediate(fh);
            foreach (var cp in go.GetComponentsInChildren<CoverPoint>(true)) Object.DestroyImmediate(cp);
            foreach (var pp in go.GetComponentsInChildren<LR2PropParts>(true)) Object.DestroyImmediate(pp);
            for (int i = go.transform.childCount - 1; i >= 0; i--)
            {
                var ch = go.transform.GetChild(i);
                if (ch.name.StartsWith("LR2Part_", System.StringComparison.Ordinal) || ch.name.StartsWith("LR2PropFx_", System.StringComparison.Ordinal))
                    Object.DestroyImmediate(ch.gameObject);
            }

            // Snap bottom of renderer bounds cleanly onto the floor.
            Bounds wb = default;
            bool has = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                if (!has) { wb = r.bounds; has = true; }
                else wb.Encapsulate(r.bounds);
            }
            if (has)
            {
                float dy = ground.y - wb.min.y;
                if (Mathf.Abs(dy) > 0.005f && Mathf.Abs(dy) < 2.0f)
                    go.transform.position += new Vector3(0f, dy, 0f);
            }

            foreach (var col in go.GetComponentsInChildren<Collider>(true)) col.enabled = true;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                r.enabled = true;
            }

            var prop = go.GetComponent<DestructibleProp>();
            if (prop == null) prop = go.AddComponent<DestructibleProp>();
            prop.explosive = true;
            prop.surface = SurfaceType.Metal;
            prop.maxHealth = isFuelBarrel ? 65f : 45f;
            prop.blastRadius = isFuelBarrel ? 5.5f : 4.5f;
            prop.blastDamage = isFuelBarrel ? 85f : 70f;
            go.SetActive(true);
        }

        private static float Next01(ref uint state)
        {
            state = state * 1664525u + 1013904223u;
            return (state >> 8) * (1f / 16777216f);
        }

        private static void Shuffle<T>(List<T> list, ref uint rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = (int)(Next01(ref rng) * (i + 1));
                if (j > i) j = i;
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }
    }
}

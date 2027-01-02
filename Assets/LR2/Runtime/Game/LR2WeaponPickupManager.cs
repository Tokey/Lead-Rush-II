using System.Collections.Generic;
using LR2.AI;
using LR2.Core;
using LR2.Net;
using LR2.Weapons.Special;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace LR2.Game
{
    /// <summary>
    /// B429: places <see cref="LR2WeaponPickup"/> cases at runtime on verified existing FlagAnchor /
    /// TacticalPoint / CoverPoint anchors per map — zero invented coordinates and zero edits to existing scenes.
    /// </summary>
    public static class LR2WeaponPickupManager
    {
        private struct AnchorSpec
        {
            public string sectorName;
            public SpecialWeaponKind kind;
            public AnchorSpec(string sector, SpecialWeaponKind k) { sectorName = sector; kind = k; }
        }

        private static readonly AnchorSpec[] SaltworksSpecs =
        {
            new AnchorSpec("Harbour Centre Plaza", SpecialWeaponKind.LaserRifle),
            new AnchorSpec("East Container Alley", SpecialWeaponKind.Gatling),
            new AnchorSpec("West Workshop Yard", SpecialWeaponKind.GrenadeLauncher),
        };

        private static readonly AnchorSpec[] DeadsectorSpecs =
        {
            new AnchorSpec("Central Intersection", SpecialWeaponKind.ArcGun),
            new AnchorSpec("Northwest Plaza", SpecialWeaponKind.LaserRifle),
            new AnchorSpec("Northeast Court", SpecialWeaponKind.Gatling),
        };

        private static readonly AnchorSpec[] FoundrySpecs =
        {
            new AnchorSpec("Sunken Pipe Trench", SpecialWeaponKind.Gatling),
            new AnchorSpec("East Catwalk Overlook", SpecialWeaponKind.RailRifle),
            new AnchorSpec("North Refinery Bay", SpecialWeaponKind.ArcGun),
        };

        private static readonly AnchorSpec[] TestRangeSpecs =
        {
            new AnchorSpec("Range Centre Line", SpecialWeaponKind.LaserRifle),
            new AnchorSpec("West Overwatch Deck", SpecialWeaponKind.RailRifle),
            new AnchorSpec("North Proving Court", SpecialWeaponKind.Gatling),
            new AnchorSpec("South Proving Court", SpecialWeaponKind.GrenadeLauncher),
        };

        private static readonly SpecialWeaponKind[] FallbackKinds = { SpecialWeaponKind.LaserRifle, SpecialWeaponKind.Gatling };

        public static void SetupForScene(MatchManager mm)
        {
            if (mm == null) return;
            if (LR2Session.SpecialWeapons == SpecialWeaponMode.Off) return;
            Warmup(mm);
            if (!LR2Session.SpecialPickupsEnabled) return;
            if (MatchManager.IsAimLabActive || ReplayStudio.IsActive || LR2.World.LR2FilmStage.Active) return;

            string sceneName = SceneManager.GetActiveScene().name;
            AnchorSpec[] specs = SpecsForScene(sceneName);

            var root = new GameObject("[LR2 WeaponPickups]");
            var placed = new List<Vector3>(4);
            int idx = 0;

            if (specs != null)
            {
                for (int i = 0; i < specs.Length; i++)
                {
                    if (!TryFindFlagAnchor(specs[i].sectorName, out Vector3 anchorPos)) continue;
                    Vector3 safe = ClearOfStarts(ValidateSpot(anchorPos, placed), placed);
                    SpawnCase(root.transform, idx++, specs[i].kind, safe);
                    placed.Add(safe);
                }
            }

            if (idx == 0)
            {
                // Fallback for any future map: pick up to 2 Flag/Tactical/Cover points farthest from spawns & ammo crates
                for (int k = 0; k < FallbackKinds.Length; k++)
                {
                    if (!TryPickFallbackSpot(placed, out Vector3 pos)) break;
                    Vector3 safe = ValidateSpot(pos, placed);
                    SpawnCase(root.transform, idx++, FallbackKinds[k], safe);
                    placed.Add(safe);
                }
            }
        }

        /// <summary>Surfaces and meshes are made while the map loads, not at the first special gun of the match.</summary>
        private static void Warmup(MatchManager mm)
        {
            // the cases and the guns wear a copy of a gun's baked surface
            var prefab = mm.PlayerPrefab != null ? mm.PlayerPrefab : mm.BotPrefab;
            var soldier = prefab != null ? prefab.GetComponent<LR2.Characters.SoldierController>() : null;
            var rifles = soldier != null && soldier.Settings != null && soldier.Settings.weaponPrefabs.Count > 0 ? soldier.Settings.weaponPrefabs[0] : null;
            if (rifles != null) LR2SpecialGunGeo.UseSurfaceOf(rifles);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            LR2SpecialGunGeo.GetMaterial(0);
            for (int k = 1; k <= LR2SpecialWeapons.Count; k++) LR2SpecialGunMeshes.GetGun((SpecialWeaponKind)k);
            Debug.Log("[LR2] B429 special guns made in " + watch.ElapsedMilliseconds + " ms (map load)");
        }

        private static AnchorSpec[] SpecsForScene(string sceneName)
        {
            switch (sceneName)
            {
                case "LR2_Saltworks": return SaltworksSpecs;
                case "LR2_Deadsector": return DeadsectorSpecs;
                case "LR2_Foundry": return FoundrySpecs;
                case "LR2_TestRange": return TestRangeSpecs;
                default: return null;
            }
        }

        private static bool TryFindFlagAnchor(string sectorName, out Vector3 pos)
        {
            for (int i = 0; i < FlagAnchor.All.Count; i++)
            {
                var fa = FlagAnchor.All[i];
                if (fa != null && string.Equals(fa.sectorName, sectorName, System.StringComparison.OrdinalIgnoreCase))
                {
                    pos = fa.transform.position;
                    return true;
                }
            }
            pos = Vector3.zero;
            return false;
        }

        private static bool TryPickFallbackSpot(List<Vector3> placed, out Vector3 pos)
        {
            Vector3 best = Vector3.zero;
            float bestScore = -1f;
            bool found = false;

            void Evaluate(Vector3 p)
            {
                for (int i = 0; i < placed.Count; i++)
                    if (Vector3.Distance(p, placed[i]) < 8f) return;
                for (int i = 0; i < AmmoCrate.All.Count; i++)
                    if (AmmoCrate.All[i] != null && Vector3.Distance(p, AmmoCrate.All[i].transform.position) < 2.8f) return;

                float minSpawnDist = 999f;
                for (int i = 0; i < SpawnPoint.All.Count; i++)
                {
                    if (SpawnPoint.All[i] == null) continue;
                    minSpawnDist = Mathf.Min(minSpawnDist, Vector3.Distance(p, SpawnPoint.All[i].transform.position));
                }
                if (minSpawnDist > bestScore)
                {
                    bestScore = minSpawnDist;
                    best = p;
                    found = true;
                }
            }

            for (int i = 0; i < FlagAnchor.All.Count; i++)
                if (FlagAnchor.All[i] != null) Evaluate(FlagAnchor.All[i].transform.position);
            if (!found)
                for (int i = 0; i < TacticalPoint.All.Count; i++)
                    if (TacticalPoint.All[i] != null) Evaluate(TacticalPoint.All[i].transform.position);
            if (!found)
                for (int i = 0; i < CoverPoint.All.Count; i++)
                    if (CoverPoint.All[i] != null) Evaluate(CoverPoint.All[i].transform.position);

            pos = best;
            return found;
        }

        private static Vector3 ValidateSpot(Vector3 desired, List<Vector3> placed)
        {
            Vector3 p = desired;
            // Offset slightly if sitting directly on top of an AmmoCrate
            for (int i = 0; i < AmmoCrate.All.Count; i++)
            {
                var c = AmmoCrate.All[i];
                if (c == null) continue;
                Vector3 diff = p - c.transform.position;
                diff.y = 0f;
                if (diff.magnitude < 2.8f)
                {
                    Vector3 push = diff.sqrMagnitude > 0.01f ? diff.normalized : Vector3.right;
                    p = c.transform.position + push * 3.0f;
                }
            }

            // Use SpawnPoint clearance + NavMesh + downward raycast to rest cleanly on floor
            p = SpawnPoint.ClearPosition(p, null, "WeaponPickup");
            if (NavMesh.SamplePosition(p, out var navHit, 2.5f, NavMesh.AllAreas))
                p = navHit.position;
            if (Physics.Raycast(p + Vector3.up * 1.8f, Vector3.down, out var ground, 4.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                p.y = ground.point.y;
            return p;
        }

        /// <summary>Nearest a case may lie to a start place: a soldier who starts there must walk to it (the walk-over reach is
        /// <see cref="LR2WeaponPickup.WalkOverRadius"/>).</summary>
        private const float StartClearance = 4.5f;

        private static float NearestStart(Vector3 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < SpawnPoint.All.Count; i++)
                if (SpawnPoint.All[i] != null) best = Mathf.Min(best, Vector3.Distance(p, SpawnPoint.All[i].transform.position));
            return best;
        }

        /// <summary>
        /// Two of Foundry's anchors are start places too (the rail rifle lay 1.0 m from one, the arc gun 0.5 m). A case that is too
        /// near moves to the nearest place on the same floor that is clear of every start, reached from its anchor by a short walk.
        /// The same on every PC: only the map and its anchors go into it, no soldier.
        /// </summary>
        private static Vector3 ClearOfStarts(Vector3 from, List<Vector3> placed)
        {
            if (NearestStart(from) >= StartClearance) return from;
            var path = new NavMeshPath();
            for (float r = 1f; r <= 10f; r += 0.5f)
            {
                Vector3 best = from;
                float bestClear = 0f;
                for (int i = 0; i < 24; i++)
                {
                    Vector3 c = from + Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward * r;
                    if (!NavMesh.SamplePosition(c, out var hit, 0.6f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - from.y) > 0.5f) continue;
                    c = hit.position;
                    float clear = NearestStart(c);
                    if (clear < StartClearance || clear <= bestClear || NearCrateOrCase(c, placed)) continue;
                    // a floor to stand the case on, and nothing in the room it takes
                    if (!Physics.Raycast(c + Vector3.up * 0.9f, Vector3.down, out var ground, 1.6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    c.y = ground.point.y;
                    if (Physics.CheckCapsule(c + Vector3.up * 0.65f, c + Vector3.up * 1.4f, 0.55f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    if (!NavMesh.CalculatePath(from, c, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete || Length(path) > r * 1.6f + 1f) continue;
                    best = c;
                    bestClear = clear;
                }
                if (bestClear > 0f)
                {
                    Debug.Log($"[LR2] B429 case moved {Vector3.Distance(from, best):0.0} m off a start place: {from} -> {best}, nearest start now {bestClear:0.0} m");
                    return best;
                }
            }
            Debug.LogWarning($"[LR2] B429 case at {from} is near a start place and no clear place was found within 10 m");
            return from;
        }

        private static bool NearCrateOrCase(Vector3 p, List<Vector3> placed)
        {
            for (int i = 0; i < AmmoCrate.All.Count; i++)
                if (AmmoCrate.All[i] != null && Vector3.Distance(p, AmmoCrate.All[i].transform.position) < 2.8f) return true;
            for (int i = 0; i < placed.Count; i++)
                if (Vector3.Distance(p, placed[i]) < 8f) return true;
            return false;
        }

        private static float Length(NavMeshPath path)
        {
            var c = path.corners;
            float sum = 0f;
            for (int i = 1; i < c.Length; i++) sum += Vector3.Distance(c[i - 1], c[i]);
            return sum;
        }

        private static void SpawnCase(Transform parent, int index, SpecialWeaponKind kind, Vector3 pos)
        {
            var go = new GameObject($"LR2_WeaponPickup_{index}_{kind}");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.identity;
            var pickup = go.AddComponent<LR2WeaponPickup>();
            pickup.Initialize(index, kind);
        }

        public static LR2WeaponPickup FindByIndex(int index)
        {
            for (int i = 0; i < LR2WeaponPickup.All.Count; i++)
            {
                var p = LR2WeaponPickup.All[i];
                if (p != null && p.PickupIndex == index) return p;
            }
            return null;
        }

        public static void WriteAllStates(NetWriter w)
        {
            int n = Mathf.Min(255, LR2WeaponPickup.All.Count);
            w.Byte((byte)n);
            for (int i = 0; i < n; i++)
            {
                var p = LR2WeaponPickup.All[i];
                w.Byte((byte)(p != null ? p.PickupIndex : 255));
                w.Bool(p != null && p.IsReady);
                w.F32(p != null ? p.CooldownLeft : 0f);
            }
        }

        public static void ReadAllStates(ref NetReader r)
        {
            int n = r.Byte();
            for (int i = 0; i < n && r.Ok; i++)
            {
                int idx = r.Byte();
                bool ready = r.Bool();
                float left = r.F32();
                var p = FindByIndex(idx);
                if (p != null) p.ApplyNetState(ready, left);
            }
        }
    }
}

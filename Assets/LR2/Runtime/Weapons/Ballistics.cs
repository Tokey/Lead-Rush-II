using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.Weapons
{
    public struct ShotResult
    {
        public Vector3 endPoint;
        public bool hitCombatant;
        public bool killed;
        public bool headshot;
        public float damage;
        /// <summary>B320: the soldier whose hit box stopped the round (also when no damage was applied), and where.</summary>
        public Combatant victim;
        public HitZone zone;
    }

    /// <summary>
    /// Hitscan bullets: sorted multi-hit raycast, self filtering, CoD-style damage tiers x hit-zone multipliers,
    /// penetration through thin cover (wallbangs), blood/impact FX, tracers and near-miss (whizz/crack) feedback.
    /// B273: the line is searched in straight pieces along <see cref="BulletPath"/> (a slight bullet drop); one piece when it is straight.
    /// </summary>
    public static class Ballistics
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[48];
        /// <summary>Checks (picture runs, "zero"): where the local player's last round ended, and in which frame it was fired.</summary>
        public static Vector3 LastPlayerEnd;
        public static int LastPlayerShotFrame = -1;
        private const float NearMissRadius = 4.2f;

        // ------------------------------------------------------------------ B320: network hooks
        public delegate void TraceHook(Combatant shooter, WeaponDefinition def, Vector3 origin, ref Vector3 direction);
        /// <summary>Server: called before the trace. Time warp moves the hit boxes back here, and control assistance may
        /// bend the direction.</summary>
        public static TraceHook NetBeforeTrace;
        /// <summary>Server: called after the trace with its result. Time warp puts the hit boxes back here.</summary>
        public static System.Action<Combatant, ShotResult> NetAfterTrace;
        /// <summary>The layers a round is tested against. Time warp swaps the live hit boxes for the rewound ones.</summary>
        public static int TraceMask = LR2Layers.BulletMask;
        /// <summary>Client: true for a shooter whose blood waits for the server's word (instant hit reaction is off).</summary>
        public static System.Func<Combatant, bool> NetHoldBlood;

        /// <param name="muzzleTransform">Optional: the tracer follows this muzzle while it flies, so it stays with a moving shooter.</param>
        public static ShotResult Fire(Combatant shooter, WeaponDefinition def, Vector3 origin, Vector3 direction,
            Vector3 visualMuzzle, bool spawnTracer, GameObject source, Transform muzzleTransform = null, bool suppressed = false)
        {
            var result = new ShotResult();
            direction.Normalize();
            NetBeforeTrace?.Invoke(shooter, def, origin, ref direction);
            // B424: the flash shows through holes near it, and the shot leaves a little smoke at the muzzle
            if (!LR2.World.KillcamDirector.IsPlaying && LR2.World.LR2SheetWalls.HoleCount > 0)
            {
                LR2.World.LR2HoleLight.Flash(visualMuzzle, new Color(1f, 0.66f, 0.3f), suppressed ? 0.1f : 0.7f, 0.05f);
                LR2.World.LR2HoleLight.Smoke(visualMuzzle + direction * 0.3f, 0.3f, suppressed ? 0.04f : 0.09f, 4f);
            }
            float range = def != null ? def.maxRange : 200f;
            bool isSuppressed = suppressed || (def != null && def.suppressed);
            var path = BulletPath.For(def, isSuppressed);
            Vector3 aim = direction;
            result.endPoint = path.At(origin, aim, range);

            Physics.SyncTransforms();

            float penetrationLeft = def != null ? def.penetrationDepth : 0.2f;
            bool pierceHard = def != null && def.pierceHardCover;
            bool suppressTracer = def != null && LR2.Weapons.Special.LR2SpecialWeapons.SuppressesBulletTracer((LR2.Weapons.Special.SpecialWeaponKind)def.specialKind);
            float damageScale = 1f;
            bool penetrated = false;
            bool stopped = false;
            Health lastHealth = null;

            for (float from = 0f; from < range && !stopped;)
            {
            float to = path.Straight ? range : Mathf.Min(range, from + BulletPath.Step);
            Vector3 start = path.At(origin, aim, from);
            float length = to - from;
            if (!path.Straight)
            {
                Vector3 piece = path.At(origin, aim, to) - start;
                length = piece.magnitude;
                direction = piece / length;
            }
            int count = Physics.RaycastNonAlloc(start, direction, Hits, length, TraceMask, QueryTriggerInteraction.Ignore);
            SortByDistance(count);

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                float travelled = from + hit.distance;
                Collider col = hit.collider;
                if (col == null || !col.enabled || !col.gameObject.activeInHierarchy) continue;

                // ---------------------------------------------------------------- soldiers (bone hitboxes)
                var hitbox = col.GetComponent<Hitbox>();
                if (hitbox != null)
                {
                    if (shooter != null && hitbox.Combatant == shooter) continue;
                    if (hitbox.Owner == lastHealth) continue;
                    lastHealth = hitbox.Owner;

                    if (hitbox.Owner == null || !hitbox.Owner.IsAlive)
                    {
                        // Corpse: blood + push the ragdoll.
                        if (!LR2.World.KillcamDirector.IsPlaying) ImpactSystem.SpawnBlood(hit.point, hit.normal, direction, false);
                        var rb = col.attachedRigidbody;
                        if (rb != null && !rb.isKinematic) rb.AddForceAtPosition(direction * 45f, hit.point, ForceMode.Impulse);
                        result.endPoint = hit.point;
                        stopped = true;
                        break;
                    }

                    var info = new DamageInfo
                    {
                        amount = BaseDamage(def, travelled) * (def != null ? def.ZoneMultiplier(hitbox.Zone) : 1f) * damageScale,
                        type = DamageType.Bullet,
                        attacker = shooter,
                        source = source,
                        weaponName = def != null ? def.shortName : "Rifle",
                        point = hit.point,
                        normal = hit.normal,
                        direction = direction,
                        distance = Vector3.Distance(origin, hit.point),
                        force = 85f,
                        penetrated = penetrated
                    };
                    bool spawnBlocked = hitbox.Owner.IsInvulnerable;
                    result.victim = hitbox.Combatant;
                    result.zone = hitbox.Zone;
                    float applied = hitbox.ApplyDamage(ref info);
                    bool head = hitbox.Zone == HitZone.Head;
                    if (!LR2.World.KillcamDirector.IsPlaying && !(LR2.World.LR2FilmStage.Protects && applied <= 0f))     // a film's actor shows no spark for a stray round
                    {
                        if (spawnBlocked && applied <= 0f)
                            ImpactSystem.SpawnBulletImpact(hit.point, hit.normal, direction, SurfaceType.Metal, false);
                        else if (NetHoldBlood == null || !NetHoldBlood(shooter))
                            ImpactSystem.SpawnBlood(hit.point, hit.normal, direction, head);
                    }
                    result.hitCombatant |= applied > 0f;
                    result.damage += applied;
                    result.headshot |= head && applied > 0f;
                    result.killed |= !hitbox.Owner.IsAlive;
                    result.endPoint = hit.point;
                    if (shooter != null && applied > 0f) shooter.stats.shotsHit++;
                    if (pierceHard && penetrationLeft > 0.2f)
                    {
                        penetrationLeft -= 0.45f;
                        damageScale *= def.penetrationDamageScale;
                        penetrated = true;
                        continue;
                    }
                    stopped = true;
                    break;
                }

                // ---------------------------------------------------------------- other damageables (orb drones, destructible props)
                var damageable = col.GetComponentInParent<IDamageable>();
                if (damageable != null)
                {
                    var h = damageable as Health;
                    bool isActor = h != null;
                    if (isActor && shooter != null && h.Owner == shooter) continue;
                    var hitSurface = isActor ? SurfaceType.Metal : SurfaceDetector.Detect(col);
                    if (damageable.CanBeDamaged)
                    {
                        var info = new DamageInfo
                        {
                            amount = BaseDamage(def, travelled) * damageScale,
                            type = DamageType.Bullet,
                            zone = HitZone.Generic,
                            attacker = shooter,
                            source = source,
                            weaponName = def != null ? def.shortName : "Rifle",
                            point = hit.point,
                            normal = hit.normal,
                            direction = direction,
                            distance = Vector3.Distance(origin, hit.point),
                            force = 40f,
                            penetrated = penetrated
                        };
                        float applied = damageable.ApplyDamage(ref info);
                        if (isActor)
                        {
                            result.hitCombatant |= applied > 0f;
                            result.damage += applied;
                            result.killed |= !h.IsAlive;
                            if (shooter != null && applied > 0f) shooter.stats.shotsHit++;
                        }
                    }
                    if (!LR2.World.KillcamDirector.IsPlaying) ImpactSystem.SpawnBulletImpact(hit.point, hit.normal, direction, LR2.World.DestructibleProp.LookOf(col, hitSurface), false);
                    if (!isActor && !damageable.CanBeDamaged && penetrationLeft > 0.02f)
                    {
                        damageScale *= 0.78f;
                        penetrated = true;
                        continue; // bullet punches through freshly shattered props
                    }
                    result.endPoint = hit.point;
                    stopped = true;
                    break;
                }

                // ---------------------------------------------------------------- tin and plank walls (B424)
                if (penetrationLeft > 0f && LR2.World.LR2SheetWalls.TryPierce(col, hit, direction, shooter, LR2.World.LR2SheetWalls.RadiusFor(def), out Vector3 inAt, out Vector3 outAt, out SurfaceType sheet))
                {
                    bool shows = !LR2.World.KillcamDirector.IsPlaying;
                    LR2HitFx.ThinSheet = true;
                    if (shows) ImpactSystem.SpawnBulletImpact(inAt, hit.normal, direction, sheet, false, null, false, col.transform);
                    // B324: bursts into one place tear a larger opening, as before
                    LR2.World.WallBreach.OnBulletHit(col, hit.point, hit.normal, direction, sheet, shooter);
                    GameEvents.RaiseNoise(shooter, hit.point, 6f, NoiseType.Impact);
                    if (shows) ImpactSystem.SpawnBulletImpact(outAt, -hit.normal, direction, sheet, true, null, false, col.transform);
                    LR2HitFx.ThinSheet = false;
                    penetrationLeft -= 0.04f;
                    damageScale *= def != null ? def.penetrationDamageScale : 0.65f;
                    penetrated = true;
                    continue;
                }

                // ---------------------------------------------------------------- world
                var surface = SurfaceDetector.Detect(col);
                long lookFrom = LR2.Core.LR2HitchLog.Begin;
                if (!LR2.World.KillcamDirector.IsPlaying) ImpactSystem.SpawnBulletImpact(hit.point, hit.normal, direction, LR2.World.DestructibleProp.LookOf(col, surface), false, null, true, col.transform);
                LR2.Core.LR2HitchLog.Took("bullet impact look", lookFrom);
                // B324: shots into one place of a wall open a hole after a while
                LR2.World.WallBreach.OnBulletHit(col, hit.point, hit.normal, direction, surface, shooter);
                var body = col.attachedRigidbody;
                if (body != null && !body.isKinematic) body.AddForceAtPosition(direction * 6f, hit.point, ForceMode.Impulse);
                GameEvents.RaiseNoise(shooter, hit.point, 6f, NoiseType.Impact);

                float cost = pierceHard ? Mathf.Max(0.45f, PenetrationCost(surface)) : PenetrationCost(surface);
                if (cost > 0f && penetrationLeft > 0.001f)
                {
                    float maxThickness = penetrationLeft / cost;
                    Vector3 far = hit.point + direction * maxThickness;
                    if (col.Raycast(new Ray(far, -direction), out var exit, maxThickness))
                    {
                        float thickness = Vector3.Distance(hit.point, exit.point);
                        penetrationLeft -= thickness * cost;
                        damageScale *= def != null ? def.penetrationDamageScale : 0.6f;
                        penetrated = true;
                        if (!LR2.World.KillcamDirector.IsPlaying) ImpactSystem.SpawnBulletImpact(exit.point, exit.normal, direction, LR2.World.DestructibleProp.LookOf(col, surface), true, null, true, col.transform);
                        continue;
                    }
                }

                result.endPoint = hit.point;
                stopped = true;
                break;
            }
            from = to;
            }

            NetAfterTrace?.Invoke(shooter, result);
            // a round that flies the same with and without a suppressor (the pistol's) also passes with the same sound (12-22)
            ProcessNearMisses(shooter, origin, result.endPoint, isSuppressed && BulletPath.SlowedBySuppressor(def));
            if (shooter != null && shooter.IsLocalPlayer) { LastPlayerEnd = result.endPoint; LastPlayerShotFrame = Time.frameCount; }
            // B132: the match keeps running behind the killcam; its live rounds must not fly through the replay
            if (spawnTracer && !suppressTracer && !LR2.World.KillcamDirector.IsPlaying)
            {
                // the man whose eyes the camera has sees his rounds as the player sees his own (films, watching a match)
                bool own = shooter != null && (shooter.IsLocalPlayer || (shooter.TryGetComponent(out LR2.Characters.SoldierController eyes) && eyes.IsViewedFirstPerson));
                // Amber for the side of the player, red for the other. With no player in the match it is the side of the man who is
                // watched, else Alpha: before, everybody's rounds were the enemy's red, and red glow over a lit wall reads as pink.
                Combatant side = Combatant.FindLocalPlayer();
                if (side == null) side = LR2.Game.SpectatorCamera.Target;
                bool friendlyTracer = shooter == null || own || (side != null ? !TeamUtil.AreHostile(side, shooter) : shooter.Team == TeamId.Alpha);
                TracerSystem.Spawn(visualMuzzle, result.endPoint, friendlyTracer, muzzleTransform, path, own);
            }
            return result;
        }

        private static float BaseDamage(WeaponDefinition def, float distance) => def != null ? def.DamageAtDistance(distance) : 25f;

        private static float PenetrationCost(SurfaceType s)
        {
            switch (s)
            {
                case SurfaceType.Glass: return 0.25f;
                case SurfaceType.Fabric: return 0.5f;
                case SurfaceType.Wood: return 1f;
                case SurfaceType.Plastic: return 0.8f;
                case SurfaceType.Metal: return 2.5f;
                default: return 0f; // concrete, dirt, water: stop
            }
        }

        private static void ProcessNearMisses(Combatant shooter, Vector3 origin, Vector3 end, bool suppressed)
        {
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || c == shooter || !c.IsAlive) continue;
                Vector3 head = c.HeadPosition;
                Vector3 closest = LR2Math.ClosestPointOnSegment(origin, end, head);
                float dist = Vector3.Distance(closest, head);
                if (dist > NearMissRadius || Vector3.Distance(closest, origin) < 1.0f) continue;
                if (Vector3.Distance(end, head) < 0.35f) continue; // it hit them

                GameEvents.RaiseNearMiss(new NearMissEvent { shooter = shooter, listener = c, closestPoint = closest, distance = dist });
                if (HeardBy(c))
                {
                    float closeness = 1f - Mathf.Clamp01(dist / NearMissRadius);
                    LR2MusicDirector.Instance?.NotifyCombatEvent(Mathf.Lerp(0.16f, 0.34f, closeness), 3.2f);
                    var sounds = LR2CommonSounds.Instance;
                    if (sounds == null) continue;
                    float shooterDist = Vector3.Distance(origin, head);
                    // Open-air bullet flyby bypasses cover occlusion so passing whiz and supersonic snap stay crisp
                    LR2GunAudio.PlayBulletFlyby(sounds.bulletWhizz, sounds.bulletCrack, closest, closeness, shooterDist, dist, suppressed);
                }
            }
        }

        /// <summary>21: the fly-by of a round is heard by the own soldier, and by the one a spectator watches through his eyes.</summary>
        private static bool HeardBy(Combatant c) => c.IsLocalPlayer
            || (LR2.Core.LR2Tweaks.On("EyeViewSounds") && c.TryGetComponent(out LR2.Characters.SoldierController sc) && sc.IsHeardFirstPerson);

        private static void SortByDistance(int count)
        {
            for (int i = 1; i < count; i++)
            {
                var key = Hits[i];
                int j = i - 1;
                while (j >= 0 && Hits[j].distance > key.distance)
                {
                    Hits[j + 1] = Hits[j];
                    j--;
                }
                Hits[j + 1] = key;
            }
        }
    }
}

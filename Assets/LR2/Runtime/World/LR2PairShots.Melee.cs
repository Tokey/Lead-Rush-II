using System.Collections;
using System.IO;
using System.Linq;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>A bare cube of Unity has a material without a place in this pipeline: it, and all that is drawn over it, came out pink.</summary>
        private static void Concrete(GameObject stage)
        {
            var stone = UnityEngine.Object.FindObjectsByType<MeshRenderer>().Select(m => m.sharedMaterial).FirstOrDefault(m => m != null && m.name.IndexOf("Concrete", System.StringComparison.OrdinalIgnoreCase) >= 0);
            if (stone != null) stage.GetComponent<MeshRenderer>().sharedMaterial = stone;
        }

        /// <summary>
        /// User 12-24 ("F to melee"), <c>-lr2PairParts melee</c>: the player presses F in front of another soldier: standing, out of a sprint, in the
        /// middle of a burst, during a reload, out of reach, and with the knife already in hand. One line in the log for each: when the blade
        /// lands, what it takes, when the gun is back in the hand and when it fires again, and the heat of the barrel before and after. One sheet of
        /// pictures a case from the side (<c>melee_&lt;case&gt;.png</c>); through the own eyes: <c>-lr2PairParts state -lr2StateCases melee,melee_sprint</c>.
        /// </summary>
        private IEnumerator MeleeFilm(Vector3 outside, float yaw)
        {
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) { Debug.Log("[LR2] PAIR SHOTS melee: no live soldier"); yield break; }
            Alone(other);
            SoldierController sc = _player, victim = other.GetComponent<SoldierController>();
            victim.InputSource = new Puppet();
            Vector3 home = outside, ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            outside += Vector3.up * 60f;
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "[LR2 melee stage]";
            stage.layer = LayerMask.NameToLayer("Default");
            stage.transform.localScale = new Vector3(80f, 1f, 80f);
            stage.transform.position = outside - Vector3.up * 0.5f;
            Concrete(stage);
            Physics.SyncTransforms();
            outside += Vector3.up * 0.05f;
            var before = sc.InputSource;
            var puppet = new Puppet();
            sc.InputSource = puppet;
            var film = new TacSheet(_rt, 2);
            int bad = 0;

            // name, metres to the other one when F is pressed, does he have to die
            foreach (var (name, reach, kills) in new[] { ("stand", 1.4f, true), ("sprint", 1.9f, true), ("burst", 1.4f, true), ("reload", 1.4f, true), ("far", 3.5f, false), ("knife", 1.4f, true) })
            {
                puppet.now = StateKeys("-", yaw, out _);
                bool run = name == "sprint", knife = name == "knife";
                At(outside - ahead * (run ? 9f : 0f), yaw);
                if (victim.IsDead) victim.Respawn(outside + ahead * 6f, yaw + 180f);
                else victim.Teleport(outside + ahead * 6f, yaw + 180f);
                sc.RefillAmmo();
                yield return Frames(100);
                // the guard of a new life would stop the blade
                float waited = 0f;
                while (victim.Health.IsInvulnerable && waited < 8f) { waited += Step; yield return null; }
                var gun = sc.ActiveFirearm;
                if (gun == null) { Debug.Log("[LR2] PAIR SHOTS melee: no gun"); break; }
                if (name == "burst" || name == "reload")
                {
                    puppet.now.fire = true;
                    puppet.now.aimPitch = -20f;     // over his head
                    yield return Frames(80);
                    puppet.now.fire = name == "burst";
                    puppet.now.aimPitch = 0f;
                    if (name == "reload") { puppet.now.reload = true; yield return Frames(30); }
                }
                if (knife) { puppet.now.weaponSlot = 2; yield return Frames(150); }
                if (run) { puppet.now = StateKeys("WR", yaw, out _); yield return Frames(72); }
                victim.Teleport(new Vector3(sc.transform.position.x, outside.y, sc.transform.position.z) + ahead * reach, yaw + 180f);
                Physics.SyncTransforms();
                yield return null;

                float heat = gun.BarrelHeat, full = victim.Health.Current + victim.Health.Armor, t0 = Time.time, hitAt = -1f, backAt = -1f, readyAt = -1f, coldest = heat;
                bool reloading = gun.IsReloading, seenKnife = knife;
                puppet.now.melee = true;
                if (name != "burst") puppet.now.fire = false;
                film.Begin();
                for (int f = 0; f < 150; f++)
                {
                    Quaternion side = Quaternion.Euler(0f, yaw + 90f, 0f);
                    Vector3 middle = sc.transform.position + Vector3.up * 1.15f + ahead * 0.5f, eye = middle + side * Vector3.forward * 2.6f + Vector3.up * 0.2f;
                    _drawer.pose = new Pose(eye, Quaternion.LookRotation(middle - eye));
                    int now = f;
                    _drawer.each = () => film.Take(now, (now + 1) / 150f, false, now == 1);
                    yield return null;
                    float t = Time.time - t0;
                    if (hitAt < 0f && victim.Health.Current + victim.Health.Armor < full - 1f) hitAt = t;
                    seenKnife |= sc.ActiveSlot == 2;
                    if (seenKnife && backAt < 0f && sc.ActiveSlot == 0) backAt = t;
                    if (backAt > 0f) coldest = Mathf.Min(coldest, gun.BarrelHeat);
                    if (backAt > 0f && readyAt < 0f && gun.CanFire) readyAt = t;
                }
                _drawer.each = null;
                _drawer.pose = null;
                film.Save(Path.Combine(_folder, $"melee_{name}.png"));
                bool ok = seenKnife && victim.IsDead == kills && (hitAt > 0f) == kills && (knife ? sc.ActiveSlot == 2 : backAt > 0f && backAt < 0.8f && readyAt < 1.5f) && !sc.IsQuickMelee && (knife || !gun.IsReloading || name == "burst");
                if (!ok) bad++;
                Debug.Log(System.FormattableString.Invariant($"[LR2] PAIR SHOTS melee {name}: {(ok ? "PASS" : "FAIL")} blade lands {hitAt:0.000} s, dead {victim.IsDead} (wanted {kills}), gun in hand {backAt:0.000} s, fires again {readyAt:0.000} s, was reloading {reloading}, barrel heat {heat:0.00} -> {coldest:0.00}, slot {sc.ActiveSlot}, speed {sc.Movement.Speed:0.0} m/s"));
                puppet.now = StateKeys("-", yaw, out _);
                if (knife) puppet.now.weaponSlot = 0;
                yield return Frames(80);
            }
            film.Close();
            Debug.Log($"[LR2] PAIR SHOTS melee: {(bad == 0 ? "PASS" : "FAIL")}, {bad} cases failed");
            sc.InputSource = before;
            UnityEngine.Object.Destroy(stage);
            At(home, yaw);
        }
    }
}

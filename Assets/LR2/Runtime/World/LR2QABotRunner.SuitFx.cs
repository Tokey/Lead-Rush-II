using System.Collections;
using System.Collections.Generic;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    public partial class LR2QABotRunner
    {
        /// <summary><c>-lr2SuitCheck -lr2SuitFx</c>: what falls and flies in low gravity: cases, the dropped magazine, dust of bullets
        /// and of a grenade, blood, and how far torn parts go.</summary>
        private IEnumerator AuditSuitFx(SoldierController player, Vector3 at, float yaw, List<SoldierController> others)
        {
            Vector3 f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, r = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            SoldierController target = others[0], torn = others[1];
            for (int i = 2; i < others.Count; i++) others[i].gameObject.SetActive(false);
            torn.gameObject.SetActive(false);
            target.Health.MaxHealth = 1e7f; target.Health.Heal(1e7f);
            target.Teleport(at + f * 3.5f, yaw + 180f);
            yield return new WaitForSeconds(2f);
            Vector3 side = at - r * 2.4f + f * 1.2f + Vector3.up * 1.3f;

            // fire at the man: blood and cases
            _cmd.aimPitch = 3f;
            yield return new WaitForSeconds(0.6f);
            _cmd.fire = true;
            yield return new WaitForSeconds(0.35f);
            yield return Snap("fx_fire_own");
            yield return Studio("fx_blood", side, at + f * 3.0f + Vector3.up * 1.0f, 55f, 0.05f);
            yield return Studio("fx_cases", at - r * 1.7f + f * 0.4f + Vector3.up * 1.4f, at + f * 0.4f + Vector3.up * 0.9f, 60f, 0.05f);
            _cmd.fire = false;
            yield return Studio("fx_cases_later", at - r * 2.2f + f * 0.4f + Vector3.up * 1.5f, at + Vector3.up * 0.6f, 62f, 0.6f);
            target.gameObject.SetActive(false);

            // fire into the ground: dust in no air
            _cmd.aimPitch = 17f;
            yield return new WaitForSeconds(0.4f);
            _cmd.fire = true;
            yield return new WaitForSeconds(0.25f);
            yield return Snap("fx_dust0");
            _cmd.fire = false;
            yield return new WaitForSeconds(0.45f);
            yield return Snap("fx_dust1");
            yield return new WaitForSeconds(1.2f);
            yield return Snap("fx_dust2");

            // the old magazine falls
            _cmd.aimPitch = 30f;
            yield return new WaitForSeconds(0.3f);
            _cmd.reload = true;
            yield return null;
            _cmd.reload = false;
            yield return new WaitForSeconds(0.9f);
            yield return Snap("fx_mag0");
            yield return Studio("fx_mag1", at - r * 1.6f + f * 1.0f + Vector3.up * 1.0f, at + Vector3.up * 0.5f, 60f, 0.25f);
            yield return new WaitForSeconds(2.5f);
            _cmd.aimPitch = 50f;
            yield return new WaitForSeconds(0.6f);
            yield return Snap("fx_floor");

            // a grenade's dust
            _cmd.aimPitch = 8f; _cmd.aimYaw = yaw - 35f;
            yield return new WaitForSeconds(0.4f);
            _cmd.grenade = true;
            yield return null;
            _cmd.grenade = false;
            float thrown = Time.time;
            LR2.Weapons.LR2Grenade live = null;
            while (Time.time - thrown < 2.5f && live == null) { live = FindAnyObjectByType<LR2.Weapons.LR2Grenade>(); yield return null; }
            Vector3 where = at + f * 10f;
            while (live != null && live.gameObject.activeInHierarchy && Time.time - thrown < 9f) { where = live.transform.position; yield return null; }
            Vector3 toWhere = Vector3.ProjectOnPlane(where - at, Vector3.up);
            _cmd.aimYaw = Mathf.Atan2(toWhere.x, toWhere.z) * Mathf.Rad2Deg;
            Debug.Log($"[LR2] SUITFX: grenade burst at {toWhere.magnitude:0.0} m after {Time.time - thrown:0.0} s");
            Vector3 cam = where - toWhere.normalized * 7f + Vector3.up * 2.2f;
            yield return Studio("fx_blast0", cam, where + Vector3.up * 1f, 62f, 0.12f);
            yield return Studio("fx_blast1", cam, where + Vector3.up * 1f, 62f, 0.8f);
            yield return Studio("fx_blast2", cam, where + Vector3.up * 1f, 62f, 1.8f);
            _cmd.aimYaw = yaw; _cmd.aimPitch = 0f;

            // torn apart: how far the parts go
            torn.gameObject.SetActive(true);
            torn.Teleport(at + f * 5f, yaw + 180f);
            yield return new WaitForSeconds(1.5f);
            Vector3 origin = torn.transform.position;
            var blow = Blow(player.GetComponent<Combatant>(), torn.transform, DamageType.Explosion, 999f, origin - f * 1.2f + r * 0.4f);
            torn.Health.ApplyDamage(ref blow);
            yield return Studio("fx_torn0", at - r * 4f + f * 2f + Vector3.up * 2f, origin + f * 2f + Vector3.up * 0.8f, 70f, 0.35f);
            yield return Studio("fx_torn1", at - r * 5f + f * 2f + Vector3.up * 2.5f, origin + f * 2f + Vector3.up * 0.8f, 75f, 1.1f);
            float far = 0f, high = 0f;
            var seen = new Dictionary<Transform, Vector3>();
            for (float t = 0f; t < 8f; t += Time.deltaTime)
            {
                foreach (var tr in FindObjectsByType<Transform>())
                    if (tr.parent == null && (tr.name.StartsWith("[LR2 severed") || tr.name.StartsWith("[LR2 torn") || tr.name.StartsWith("[LR2 head")))
                    {
                        seen[tr] = tr.position;
                        high = Mathf.Max(high, tr.position.y - origin.y);
                        far = Mathf.Max(far, Vector3.ProjectOnPlane(tr.position - origin, Vector3.up).magnitude);
                    }
                yield return new WaitForSeconds(0.1f);
                t += 0.1f;
            }
            Vector3 middle = Vector3.zero;
            int count = seen.Count;
            foreach (var p in seen.Values) middle += p;
            Debug.Log($"[LR2] SUITFX: {count} torn pieces, farthest {far:0.0} m, highest {high:0.0} m, gravity {LR2World.Gravity:0.00}");
            Vector3 rest = count > 0 ? middle / count : origin;
            yield return Studio("fx_torn2", rest - f * 3f + Vector3.up * 2.4f, rest, 70f, 0.3f);
        }
    }
}

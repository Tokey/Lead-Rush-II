using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    public partial class LR2QABotRunner
    {
        private Camera _studio;
        private string _suitOut;

        private IEnumerator Snap(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_suitOut, name + ".png"));
            yield return null;
            yield return null;
        }

        // a third-person camera of its own, looking at a point
        private IEnumerator Studio(string name, Vector3 from, Vector3 at, float fov, float wait = 0.5f)
        {
            var main = LR2Math.CachedMainCamera();
            if (main == null) yield break;
            if (_studio == null)
            {
                var go = new GameObject("[LR2 suit studio]");
                _studio = go.AddComponent<Camera>();
                _studio.CopyFrom(main);
                var hd = go.AddComponent<HDAdditionalCameraData>();
                if (main.TryGetComponent<HDAdditionalCameraData>(out var from_)) from_.CopyTo(hd);
                _studio.depth = main.depth + 10f;
            }
            _studio.enabled = true;
            _studio.fieldOfView = fov;
            _studio.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            yield return new WaitForSeconds(wait);
            yield return Snap(name);
            _studio.enabled = false;
        }

        private static DamageInfo Blow(Combatant by, Transform victim, DamageType type, float amount, Vector3 from)
        {
            Vector3 at = victim.position + Vector3.up * 1.1f;
            return new DamageInfo
            {
                amount = amount, type = type, zone = HitZone.UpperTorso, attacker = by, weaponName = type == DamageType.Explosion ? "Frag Grenade" : "Rifle",
                point = at, normal = (from - at).normalized, direction = (at - from).normalized, distance = Vector3.Distance(from, at), force = 60f
            };
        }

        /// <summary><c>-lr2SuitCheck -lr2SuitAt x,y,z,yaw</c>: the suit posed and seen from all sides, the own arms, torn and fallen
        /// soldiers, the killcam.</summary>
        private IEnumerator AuditSuit(SoldierController player, string outDir)
        {
            _suitOut = outDir;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var spot = LR2RunFlags.Text("-lr2SuitAt", "0,0.3,-20,0").Split(',');
            var at = new Vector3(float.Parse(spot[0], inv), float.Parse(spot[1], inv), float.Parse(spot[2], inv));
            float yaw = float.Parse(spot[3], inv);
            if (player.Health != null) { player.Health.MaxHealth = 1e7f; player.Health.Heal(1e7f); }
            foreach (var drone in FindObjectsByType<OrbDrone>()) drone.gameObject.SetActive(false);
            yield return new WaitForSeconds(3f);
            player.Teleport(at, yaw);
            _cmd = new SoldierInput { absoluteLook = true, aimYaw = yaw, aimPitch = 0f };
            var me = player.GetComponent<Combatant>();
            var friends = new List<SoldierController>(); var foes = new List<SoldierController>();
            foreach (var c in Combatant.All)
            {
                if (c == null || c == me || !c.TryGetComponent<SoldierController>(out var s)) continue;
                (TeamUtil.AreHostile(me, c) ? foes : friends).Add(s);
            }
            Vector3 f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, r = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            var line = new List<SoldierController>();
            var places = new[] { (-1.55f, 3.2f, 180f), (-0.45f, 3.0f, 160f), (0.65f, 3.2f, 0f), (1.75f, 3.1f, 250f) };
            for (int i = 0; i < 4; i++)
            {
                var pool = i < 2 ? friends : foes;
                if (pool.Count == 0) pool = i < 2 ? foes : friends;
                var s = pool[0]; pool.RemoveAt(0);
                s.Teleport(at + r * places[i].Item1 + f * places[i].Item2, yaw + places[i].Item3);
                line.Add(s);
            }
            if (LR2RunFlags.HasFlag("-lr2SuitFx"))
            {
                foreach (var s in friends) line.Add(s);
                foreach (var s in foes) line.Add(s);
                foreach (var s in line) s.gameObject.SetActive(true);
                line.Reverse(0, 4);      // the enemies first: one is shot, one is torn
                yield return AuditSuitFx(player, at, yaw, line);
                yield break;
            }
            // one more enemy, further off and left alive: the killcam is his
            SoldierController shooter = foes.Count > 0 ? foes[0] : null;
            if (shooter != null) { shooter.Teleport(at + r * 3.2f + f * 8f, yaw + 180f); foes.RemoveAt(0); }
            foreach (var s in friends) s.gameObject.SetActive(false);
            foreach (var s in foes) s.gameObject.SetActive(false);
            yield return new WaitForSeconds(2.5f);
            Vector3 eye = at + Vector3.up * 1.55f;
            Vector3 P(int i) => line[i].transform.position;
            yield return Studio("line", at + f * 0.3f + Vector3.up * 1.5f, at + f * 3.1f + Vector3.up * 0.95f, 55f);
            yield return Studio("front", P(1) - f * 1.55f + Vector3.up * 1.45f, P(1) + Vector3.up * 1.15f, 50f);
            yield return Studio("back", P(2) - f * 1.55f + Vector3.up * 1.55f, P(2) + Vector3.up * 1.15f, 50f);
            yield return Studio("head", line[1].EyeTransform.position - f * 0.75f + r * 0.25f, line[1].EyeTransform.position - Vector3.up * 0.08f, 42f);
            yield return Studio("side", P(3) - f * 1.7f + Vector3.up * 1.2f, P(3) + Vector3.up * 0.95f, 55f);
            line[1].GetComponent<LR2SpaceSuit>()?.QaCrack();
            yield return Studio("crack", line[1].EyeTransform.position - f * 0.6f - r * 0.1f, line[1].EyeTransform.position, 40f);
            yield return Snap("own");
            var eyes = LR2Math.CachedMainCamera();
            if (eyes != null) Debug.Log($"[LR2] SUIT: eye seen from the forearms: {player.GetComponent<LR2SpaceSuit>()?.QaArms(eyes.transform.position)}");
            yield return Studio("arm", line[1].transform.position - f * 0.75f - r * 0.55f + Vector3.up * 1.55f, line[1].transform.position - f * 0.1f + Vector3.up * 1.3f, 40f);
            // frame time of this view with the suit parts drawn and not drawn, in turns (other programs on the PC even out)
            var parts = new System.Collections.Generic.List<MeshRenderer>();
            foreach (var mr in FindObjectsByType<MeshRenderer>())
                if (mr.name.StartsWith("Suit ", System.StringComparison.Ordinal) && mr.enabled) parts.Add(mr);
            int vsync = QualitySettings.vSyncCount, cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            var with = new System.Collections.Generic.List<float>();
            var without = new System.Collections.Generic.List<float>();
            for (int turn = 0; turn < 30; turn++)
            {
                bool on = turn % 2 == 0;
                foreach (var mr in parts) if (mr != null) mr.enabled = on;
                yield return new WaitForSeconds(0.1f);
                for (int i = 0; i < 24; i++) { yield return null; (on ? with : without).Add(Time.unscaledDeltaTime * 1000f); }
            }
            foreach (var mr in parts) if (mr != null) mr.enabled = true;
            QualitySettings.vSyncCount = vsync; Application.targetFrameRate = cap;
            with.Sort(); without.Sort();
            Debug.Log($"[LR2] SUIT: frame at {Screen.width}x{Screen.height}, {parts.Count} parts: median {with[with.Count / 2]:0.00} ms drawn, {without[without.Count / 2]:0.00} ms hidden");
            _cmd.aim = true;
            yield return new WaitForSeconds(1.5f);
            yield return Snap("ads");
            _cmd.aim = false;
            _cmd.aimPitch = 55f;
            yield return new WaitForSeconds(1.5f);
            yield return Snap("down");
            _cmd.aimPitch = 0f;
            yield return new WaitForSeconds(1f);
            // a rifle kill (ragdoll) and a blast kill (torn: -lr2ForceCuts)
            var info = Blow(me, line[2].transform, DamageType.Bullet, 999f, eye);
            line[2].Health.ApplyDamage(ref info);
            info = Blow(me, line[3].transform, DamageType.Explosion, 999f, line[3].transform.position - f * 1.2f + r * 0.5f);
            line[3].Health.ApplyDamage(ref info);
            Vector3 Hips(SoldierController s)
            {
                foreach (var smr in s.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (smr.name == "Soldier_body" && smr.bones.Length > 0 && smr.bones[0] != null) return smr.bones[0].position;
                return s.transform.position;
            }
            yield return new WaitForSeconds(0.4f);
            yield return Studio("torn0", at + f * 0.6f + Vector3.up * 1.6f, Vector3.Lerp(Hips(line[2]), Hips(line[3]), 0.5f), 65f);
            yield return new WaitForSeconds(0.6f);
            Vector3 fallen = Hips(line[2]), torn = Hips(line[3]);
            Debug.Log($"[LR2] SUIT: fallen at {fallen.ToString("F1")}, torn at {torn.ToString("F1")}");
            // how deep the helmet lies: its lowest point against the ground under it
            foreach (var mr in line[2].GetComponentsInChildren<MeshRenderer>(true))
                if (mr.name == "Suit Shell")
                {
                    var b = mr.bounds;
                    if (Physics.Raycast(b.center + Vector3.up * 1f, Vector3.down, out var floor, 4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        Debug.Log($"[LR2] SUIT: lying helmet at {b.center.ToString("F2")}, hips {Hips(line[2]).ToString("F2")}, middle {(b.center.y - floor.point.y) * 100f:0} cm above the ground");
                    yield return Studio("lie", b.center - r * 0.9f + f * 0.7f + Vector3.up * 0.6f, b.center, 55f, 0.08f);
                    yield return Studio("lie2", b.center + f * 1.1f + Vector3.up * 1.1f, b.center, 55f, 0.08f);
                }
            yield return Studio("dead", fallen - f * 1.3f + Vector3.up * 1.2f, fallen, 55f);
            yield return Studio("torn", torn - f * 1.5f + Vector3.up * 1.3f, torn, 60f);
            // where the helmets ended up
            foreach (var mr in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
                if (mr.name == "Suit Shell")
                {
                    var path = "";
                    for (var t = mr.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                    Debug.Log($"[LR2] SUIT: shell at {mr.bounds.center.ToString("F2")} on={mr.enabled && mr.gameObject.activeInHierarchy} scale {mr.transform.parent.lossyScale.x:0.000} under {path}");
                }
            // the fallen man from low down: helmet and pack on the ground, not in it
            Rigidbody piece = null;
            foreach (var body in FindObjectsByType<Rigidbody>())
                if (body.name.StartsWith("[LR2 severed"))
                {
                    var names = "";
                    foreach (var part in body.GetComponentsInChildren<MeshRenderer>()) names += part.name + ",";
                    Debug.Log($"[LR2] SUIT: piece at {body.position.ToString("F1")}: {names}");
                    if (piece == null || names.Contains("Shell")) piece = body;
                }
            if (piece != null)
            {
                Vector3 to = piece.position;
                yield return Studio("piece", to - f * 0.9f + Vector3.up * 0.7f, to, 55f);
            }
            Vector3 lying = Hips(line[2]);
            yield return Studio("heads", lying + f * 1.4f + Vector3.up * 1.3f, lying, 60f);
            info = Blow(null, line[0].transform, DamageType.Bullet, 30f, eye);
            line[0].Health.ApplyDamage(ref info);
            yield return Studio("jet", P(0) - f * 1.3f + r * 0.8f + Vector3.up * 1.4f, P(0) + Vector3.up * 1.1f, 50f, 0.25f);
            // the killcam: the second man in line shoots the player
            if (player.Health != null)
            {
                player.Health.MaxHealth = 100f; player.Health.Heal(100f);
                var shot = Blow(shooter != null ? shooter.GetComponent<Combatant>() : null, player.transform, DamageType.Bullet, 9999f, at + r * 3.2f + f * 8f + Vector3.up * 1.5f);
                player.Health.ApplyDamage(ref shot);
                for (int i = 0; i < 3; i++)
                {
                    yield return new WaitForSeconds(1.2f);
                    yield return Snap("killcam" + i);
                }
            }
            Debug.Log($"[LR2] SUIT: check done, killcam playing {KillcamDirector.IsPlaying}");
        }
    }
}

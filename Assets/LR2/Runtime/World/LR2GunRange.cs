using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// A shooting range without people (-lr2GunRange, with -lr2OutDir; research edition): every regular gun at the back of a standing soldier at
    /// 5, 15, 25 and 40 m, aimed at his upper chest all the time, until 150 damage are done; then ten aimed rounds that nobody pulls
    /// down. Every round goes to gun_range.csv, with a fixed time step, so two builds can be compared round by round (add
    /// -lr2FixedFeel). An automated run keeps the old recoil and no bullet drop: for the recoil of
    /// play add -lr2RecoilV2 -lr2BodyMotion -lr2BodyAnim -lr2BulletDrop -lr2Organic -lr2HandShift -lr2Riser. -lr2GunKinds 0,1,..,10,23 picks guns (23 = MK23), -lr2RangeMetres 5,15 the distances, -lr2RangeHz the time step.
    /// </summary>
    [DefaultExecutionOrder(-5000)]
    public sealed class LR2GunRange : MonoBehaviour, ISoldierInputSource
    {
        private const string Flag = "-lr2GunRange";
        private const float Full = 150f;
        private SoldierController _me, _other;
        private SoldierInput _cmd = SoldierInput.Empty;
        private Collider _chest;
        private bool _track, _press;
        private readonly StringBuilder _csv = new StringBuilder("gun,test,metres,round,t_ms,pitch,yaw,damage,zone,health_done,pellets_hit,dist_m,spread_deg,off_up_deg,off_side_deg,weapon\n");
        private string _gun, _test;
        private float _metres, _t0, _done, _dist, _roundDamage, _spread;
        private int _round, _pellets, _seed;
        private string _zone;
        private float _killAt;
        private int _killRound;

        public static void Ask()
        {
            if (!LR2Edition.Research || !LR2RunFlags.HasFlag(Flag) || FindAnyObjectByType<LR2GunRange>() != null) return;
            var go = new GameObject("[LR2 GunRange]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2GunRange>();
        }

        public void GetInput(SoldierController soldier, ref SoldierInput input)
        {
            if (soldier != _me)
            {
                input = new SoldierInput { weaponSlot = -1, attachmentSlot = -1, absoluteLook = true, aimYaw = 0f };
                return;
            }
            if (_track && _chest != null)
            {
                Vector3 to = _chest.bounds.center - _me.AimOrigin;
                _cmd.aimYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                _cmd.aimPitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            }
            _cmd.absoluteLook = _cmd.snapLook = _track;
            var gun = _me.ActiveFirearm;
            bool single = gun != null && gun.Definition != null && !gun.Definition.allowAuto;
            _cmd.fire = _press && (!single || !_cmd.fire);      // one round for each pull: the finger comes off every second frame
            input = _cmd;
            _cmd.weaponSlot = -1;
        }

        private void Update() => UnityEngine.Random.InitState(1000 + _seed++);      // the same scatter in every run

        private void OnHit(HitEvent e)
        {
            if (e.attacker == null || _me == null || e.attacker != _me.Combatant || e.type != DamageType.Bullet || e.victim == _me.Combatant) return;     // his own body, hit by a first round, does not count
            _roundDamage += e.damage; _pellets++; _dist = e.distance;
            _zone = _zone == null || _zone == e.zone.ToString() ? e.zone.ToString() : "several";
        }

        private void OnShot(ShotEvent e)
        {
            if (_test == null || _me == null || e.shooter != _me.Combatant) return;
            if (_round == 0) _t0 = Time.time;
            _round++;
            _done += _roundDamage;
            _spread = e.spreadDeg;
            // where the round went, against the line from the muzzle's side to the middle of the chest
            Vector3 want = _chest.bounds.center - e.origin, went = e.direction;
            float offUp = (Mathf.Atan2(went.y, new Vector2(went.x, went.z).magnitude) - Mathf.Atan2(want.y, new Vector2(want.x, want.z).magnitude)) * Mathf.Rad2Deg;
            float offSide = Mathf.DeltaAngle(Mathf.Atan2(want.x, want.z) * Mathf.Rad2Deg, Mathf.Atan2(went.x, went.z) * Mathf.Rad2Deg);
            _csv.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2:0},{3},{4:0.00},{5:0.0000},{6:0.0000},{7:0.###},{8},{9:0.###},{10},{11:0.00},{12:0.000},{13:0.000},{14:0.000},{15}\n",
                _gun, _test, _metres, _round, (Time.time - _t0) * 1000f, _me.Pitch, Mathf.DeltaAngle(0f, _me.Yaw), _roundDamage, _zone ?? "-", _done, _pellets, _dist, _spread, offUp, offSide, e.weaponName);
            _roundDamage = 0f; _pellets = 0; _zone = null;
            if (_done >= Full - 0.001f && _killRound == 0) { _killRound = _round; _killAt = Time.time - _t0; }
        }

        private void Begin(string test)
        {
            _test = test; _round = 0; _done = _roundDamage = 0f; _pellets = 0; _zone = null; _killRound = 0; _killAt = 0f; _seed = 0;
        }

        private IEnumerator Start()
        {
            string dir = Path.GetFullPath(LR2RunFlags.Text("-lr2OutDir", "gunrange"));
            Directory.CreateDirectory(dir);
            string map = LR2RunFlags.Text("-lr2Scene", "LR2_Deadsector");
            yield return new WaitForSecondsRealtime(2f);
            if (SceneManager.GetActiveScene().name != map) yield return SceneManager.LoadSceneAsync(map);
            float until = Time.realtimeSinceStartup + 60f;
            while (_me == null && Time.realtimeSinceStartup < until)
            {
                var local = Combatant.FindLocalPlayer();
                _me = local != null ? local.GetComponent<SoldierController>() : null;
                yield return null;
            }
            yield return new WaitForSeconds(4f);
            foreach (var c in Combatant.All)
            {
                var sc = c != null ? c.GetComponent<SoldierController>() : null;
                if (sc == null || sc == _me) continue;
                var bot = sc.GetComponent<BotController>();
                if (bot != null) bot.enabled = false;
                sc.ControlsEnabled = false;
                if (_other == null && _me != null && TeamUtil.AreHostile(_me.Combatant, c) && sc.Health != null && sc.Health.IsAlive) _other = sc;
            }
            if (_me == null || _other == null) { Debug.Log("[LR2] GUN RANGE no player or no soldier to shoot at"); Application.Quit(1); yield break; }

            // a floor of its own, high above the map: nothing stands between the two
            Vector3 home = new Vector3(0f, 400f, 0f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = LayerMask.NameToLayer("Default");
            floor.transform.position = home + new Vector3(0f, -0.5f, 30f);
            floor.transform.localScale = new Vector3(12f, 1f, 100f);
            var own = _me.GetComponent<PlayerInputSource>();
            if (own != null) own.enabled = false;
            _me.InputSource = _other.InputSource = this;
            _other.ControlsEnabled = true;
            _me.Health.Regenerate = _other.Health.Regenerate = false;
            foreach (var box in _other.GetComponentsInChildren<Hitbox>(true))
                if (box.Zone == HitZone.UpperTorso && _chest == null) _chest = box.GetComponent<Collider>();
            GameEvents.Hit += OnHit;
            GameEvents.ShotFired += OnShot;
            Time.captureDeltaTime = 1f / LR2RunFlags.Number("-lr2RangeHz", 120f);

            foreach (string part in LR2RunFlags.Text("-lr2GunKinds", "0,1,2,3,4,5,6,7,8,9,10,23").Split(','))
            {
                int number = int.Parse(part);
                _me.Teleport(home, 0f);
                _me.CheckGiveGun(number == 23 ? 0 : number);
                _cmd = SoldierInput.Empty;
                yield return new WaitForSeconds(0.6f);
                if (number == 23) _me.ReplayEquip(1);
                yield return new WaitForSeconds(1.4f);
                var gun = _me.ActiveFirearm;
                if (gun == null) { Debug.Log($"[LR2] GUN RANGE {number}: no gun"); continue; }
                _gun = gun.Definition.shortName;
                var summary = new StringBuilder();
                foreach (string m in LR2RunFlags.Text("-lr2RangeMetres", "5,15,25,40").Split(','))
                {
                    _metres = float.Parse(m, CultureInfo.InvariantCulture);
                    _me.Teleport(home, 0f);
                    _other.Teleport(home + Vector3.forward * _metres, 0f);      // his back: no arm lies before the chest
                    _me.Health.Revive();
                    _other.Health.Revive();
                    _other.Health.MaxHealth = 100000f;          // he takes the damage and stands; 150 is counted here
                    _other.Health.Revive();
                    _other.Health.CancelSpawnProtection();
                    if (number == 23 && _me.ActiveSlot != 1) { _me.ReplayEquip(1); gun = _me.ActiveFirearm; }
                    _track = true;
                    _cmd.aim = true;
                    if (gun.AmmoInMagazine < gun.MagazineSize) gun.NetSetAmmo(gun.MagazineSize, 200);
                    yield return new WaitForSeconds(0.9f);
                    Begin("kill");
                    _press = true;
                    float stop = Time.time + 7f;
                    while (_killRound == 0 && _round < gun.MagazineSize && Time.time < stop) yield return null;
                    _press = false;
                    summary.Append(CultureInfo.InvariantCulture, $" | {_metres:0} m: {_killRound} rounds {_killAt * 1000f:0} ms");
                    _test = null;
                    yield return new WaitForSeconds(0.7f);
                }
                // ten rounds without a hand on the mouse
                _metres = 25f;
                _track = false;
                _other.Teleport(home + new Vector3(0f, 0f, 70f), 0f);
                gun.NetSetAmmo(gun.MagazineSize, 200);
                _cmd.look = Vector2.zero;
                yield return new WaitForSeconds(0.9f);
                Begin("climb");
                float pitch = _me.Pitch, yaw = _me.Yaw, side = 0f, high = 0f, endAt = Time.time + 16f, last = 0f;
                int rounds = Mathf.Min(10, gun.MagazineSize);
                _press = true;
                while (_round < rounds && Time.time < endAt) { side = Mathf.Max(side, Mathf.Abs(Mathf.DeltaAngle(yaw, _me.Yaw))); high = Mathf.Min(high, _me.Pitch - pitch); yield return null; }
                _press = false;
                for (last = Time.time + 0.09f; Time.time < last;) { side = Mathf.Max(side, Mathf.Abs(Mathf.DeltaAngle(yaw, _me.Yaw))); high = Mathf.Min(high, _me.Pitch - pitch); yield return null; }
                Debug.Log(FormattableString.Invariant($"[LR2] GUN RANGE {_gun} {gun.Definition.rpm:0}{summary} | {rounds} rounds climb {-high:0.00} deg, side {side:0.00} deg"));
                _test = null;
                _cmd.aim = false;
                File.WriteAllText(Path.Combine(dir, "gun_range.csv"), _csv.ToString());
            }
            Debug.Log("[LR2] GUN RANGE done");
            Application.Quit(0);
        }

        private void OnDestroy() { GameEvents.Hit -= OnHit; GameEvents.ShotFired -= OnShot; }
    }
}

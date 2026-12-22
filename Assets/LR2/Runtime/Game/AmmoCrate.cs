using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LR2.Game
{
    /// <summary>
    /// Mid-map strategic resupply station: walk-over or press [F] nearby to refill reserve ammo and armour plates,
    /// tracked on minimap (B39 ammo, B74 armour). One shared cooldown per station, so holding it is worth a fight.
    /// Kind Grenade (B331): the one grenade recharge station per map, which tops frags up to the soldier's cap and
    /// gives no ammo or armour; its cooldown is longer so the spot is contested.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class AmmoCrate : MonoBehaviour
    {
        public static readonly List<AmmoCrate> All = new List<AmmoCrate>(8);

        public enum Kind { Ammo = 0, Grenade = 1 }

        [SerializeField] private Kind kind = Kind.Ammo;

        [SerializeField] private int rounds = 120;
        [Tooltip("Armour restored per use (soldiers carry 50 max).")]
        [SerializeField] private float armor = 50f;
        [SerializeField] private float cooldown = 20f;
        [SerializeField] private Light indicator;
        [SerializeField] private Renderer indicatorRenderer;

        private float _readyAt;
        private Combat.Combatant _cachedLp;
        private SoldierController _cachedLpSoldier;
        private int _lastLocalGrenades = -1; // last grenade count seen on a network client; -1 until the first look this life
        private float _lastGrenadeDropAt = -99f; // network client: when the local count last fell (a throw)
        private int _pendingRiseFrom = -1;        // network client: count before a rise seen soon after a throw, not yet confirmed
        private float _pendingRiseAt;
        private const float ClientStaleWindow = 2f; // a snapshot older than the throw can undo it for about one round trip
        /// <summary>A network client: the server owns grenade counts, so the client only shows what the server gave.</summary>
        private static bool IsNetClient => LR2.Net.NetGame.Instance != null && !LR2.Net.NetGame.Instance.IsServer;
        public bool IsReady => Time.time >= _readyAt;
        public Kind StationKind => kind;
        public bool IsGrenadeStation => kind == Kind.Grenade;
        public float Cooldown => cooldown;
        /// <summary>0 when ready, else the fraction of the cooldown still to run (for map marks).</summary>
        public float CooldownLeft01 => cooldown > 0f ? Mathf.Clamp01((_readyAt - Time.time) / cooldown) : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();

        private void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        private void OnDisable() => All.Remove(this);

        private void Reset()
        {
            var c = GetComponent<Collider>();
            c.isTrigger = true;
        }

        private void Update()
        {
            bool ready = Time.time >= _readyAt;
            if (indicator != null && indicator.enabled != ready) indicator.enabled = ready;
            if (indicatorRenderer != null && indicatorRenderer.enabled != ready) indicatorRenderer.enabled = ready;

            if (kind == Kind.Grenade && IsNetClient) { WatchServerRefill(); return; }

            if (ready)
            {
                RefreshLocalPlayer();
                var soldier = _cachedLpSoldier;
                bool pressed = (soldier != null && soldier.InteractTriggeredFrame)
                    || (soldier != null && soldier.InputSource == null && Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame);
                if (pressed && soldier != null && !soldier.IsDead && Vector3.Distance(soldier.transform.position, transform.position) <= 3.0f)
                    TryResupply(soldier);
            }
        }

        private void OnTriggerStay(Collider other)
        {
            if (Time.time < _readyAt) return;
            var soldier = other.GetComponentInParent<SoldierController>();
            if (soldier == null || soldier.IsDead) return;
            TryResupply(soldier);
        }

        private void TryResupply(SoldierController soldier)
        {
            if (kind == Kind.Grenade) { TryRechargeGrenades(soldier); return; }
            int ammo = soldier.AddReserveAmmo(rounds);
            float plates = soldier.Health != null ? soldier.Health.AddArmor(armor) : 0f;
            if (ammo <= 0 && plates <= 0f) return;
            _readyAt = Time.time + cooldown;
            GameEvents.RaiseAmmoResupplied(new AmmoResupplyEvent
            {
                actor = soldier.GetComponent<Combat.Combatant>(),
                isGrenadeStation = false,
                amount = ammo,
                position = transform.position
            });
            var s = LR2CommonSounds.Instance;
            if (s != null)
            {
                LR2Audio.PlayAt(s.ammoPickup, transform.position);
                if (plates > 0f && s.hitmarkerArmor.IsValid) LR2Audio.PlayAt(s.hitmarkerArmor, transform.position, 0.7f);
            }

            var local = Combat.Combatant.FindLocalPlayer();
            if (local != null && local.gameObject == soldier.gameObject)
            {
                string msg = ammo > 0 && plates > 0f ? $"+{ammo} AMMO   +{Mathf.CeilToInt(plates)} ARMOR"
                           : plates > 0f ? $"+{Mathf.CeilToInt(plates)} ARMOR" : $"+{ammo} AMMO";
                UI.HUDController.Notify(msg);
            }
        }

        private void RefreshLocalPlayer()
        {
            var lp = Combat.Combatant.FindLocalPlayer();
            if (lp == _cachedLp) return;
            _cachedLp = lp;
            _cachedLpSoldier = lp != null ? lp.GetComponent<SoldierController>() : null;
        }

        private void TryRechargeGrenades(SoldierController soldier)
        {
            // On a network client the server's copy of the soldier walks into the server's station and the snapshot
            // brings the new count; a local top-up would be overwritten (NetGame.Client SetGrenadesLeft) and could
            // show a refill the server never gave. WatchServerRefill shows the server's refill instead.
            if (IsNetClient) return;
            int added = soldier.TopUpGrenades();
            if (added <= 0) return;
            MarkGrenadeRefill(soldier, added);
        }

        private void MarkGrenadeRefill(SoldierController soldier, int added)
        {
            _readyAt = Time.time + cooldown;
            GameEvents.RaiseAmmoResupplied(new AmmoResupplyEvent
            {
                actor = soldier.GetComponent<Combat.Combatant>(),
                isGrenadeStation = true,
                amount = added,
                position = transform.position
            });
            var s = LR2CommonSounds.Instance;
            if (s != null) LR2Audio.PlayAt(s.ammoPickup, transform.position);
            var local = Combat.Combatant.FindLocalPlayer();
            if (local != null && local.gameObject == soldier.gameObject)
                UI.HUDController.Notify(added == 1 ? "+1 FRAG" : $"+{added} FRAGS");
        }

        /// <summary>
        /// Network client only: when the server raises the local player's grenade count while the player stands at
        /// this station, show the refill and start the local cooldown so the map mark goes grey. Refills by other
        /// players are not seen here (the server still refuses them during its own cooldown).
        /// A rise within <see cref="ClientStaleWindow"/> of a throw may be a snapshot sent before the server saw the
        /// throw (the client only skips snapshots during the throw animation); it counts only if it still stands when
        /// that window has passed (B331 review).
        /// </summary>
        private void WatchServerRefill()
        {
            RefreshLocalPlayer();
            var soldier = _cachedLpSoldier;
            if (soldier == null || soldier.IsDead) { _lastLocalGrenades = -1; _pendingRiseFrom = -1; return; }
            int now = soldier.GrenadesLeft;
            int before = _lastLocalGrenades;
            _lastLocalGrenades = now;
            if (before >= 0 && now < before) { _lastGrenadeDropAt = Time.time; _pendingRiseFrom = -1; return; }
            if (before >= 0 && now > before && Vector3.Distance(soldier.transform.position, transform.position) <= 3.2f)
            {
                if (Time.time - _lastGrenadeDropAt >= ClientStaleWindow) { MarkGrenadeRefill(soldier, now - before); return; }
                if (_pendingRiseFrom < 0) _pendingRiseFrom = before;
                _pendingRiseAt = Time.time;
                return;
            }
            if (_pendingRiseFrom >= 0 && Time.time - _pendingRiseAt >= ClientStaleWindow)
            {
                int added = now - _pendingRiseFrom;
                _pendingRiseFrom = -1;
                if (added > 0) MarkGrenadeRefill(soldier, added);
            }
        }
    }
}

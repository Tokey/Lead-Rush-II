using System;
using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.UI;
using LR2.Weapons.Special;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Game
{
    /// <summary>
    /// B429: world-placed special weapon case with hinged lid, live display model, limited ammo,
    /// respawn timer, bot walk-over pickup, and host-authoritative network sync hooks.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class LR2WeaponPickup : MonoBehaviour
    {
        public static readonly List<LR2WeaponPickup> All = new List<LR2WeaponPickup>(8);

        public const float InteractRadius = 2.8f;
        public const float WalkOverRadius = 1.25f;
        public const float DefaultRespawnSeconds = 45f;

        /// <summary>Client hook: asks the host to grant this pickup index.</summary>
        public static Action<int> NetRequestTake;
        /// <summary>Server hook: broadcast after granting (pickupIndex, soldierCombatant, respawnSeconds).</summary>
        public static Action<int, Combatant, float> NetServerGranted;

        public int PickupIndex { get; private set; }
        public SpecialWeaponKind WeaponKind { get; private set; }
        public int PickupAmmo { get; private set; }
        public float RespawnSeconds { get; private set; } = DefaultRespawnSeconds;
        public bool IsReady => Time.time >= _readyAt;
        public float CooldownLeft => Mathf.Max(0f, _readyAt - Time.time);
        public float CooldownLeft01 => RespawnSeconds > 0.01f ? Mathf.Clamp01(CooldownLeft / RespawnSeconds) : 0f;

        private Transform _lidPivot;
        private GameObject _displayGun;
        private Light _statusLight;
        private Renderer _ledRenderer;
        private MaterialPropertyBlock _mpb;
        private float _readyAt;
        private float _lidOpenAngle; // 0 closed, 95 open

        private static readonly int EmissiveColorId = Shader.PropertyToID("_EmissiveColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private static bool IsNetClient => LR2.Net.NetGame.Instance != null && !LR2.Net.NetGame.Instance.IsServer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            All.Clear();
            NetRequestTake = null;
            NetServerGranted = null;
        }

        private void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        private void OnDisable() => All.Remove(this);

        public void Initialize(int index, SpecialWeaponKind kind, float respawnSeconds = DefaultRespawnSeconds)
        {
            PickupIndex = index;
            WeaponKind = kind;
            PickupAmmo = LR2SpecialWeapons.PickupAmmo(kind);
            RespawnSeconds = Mathf.Max(5f, respawnSeconds);
            _readyAt = 0f;
            _lidOpenAngle = 95f;
            _mpb = new MaterialPropertyBlock();

            var col = GetComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, 0.45f, 0f);
            col.size = new Vector3(1.5f, 1.1f, 1.2f);

            BuildVisuals();
            gameObject.layer = 2;       // Ignore Raycast: the walk-over trigger stops no sight line and no bullet
        }

        private void BuildVisuals()
        {
            var data = LR2SpecialGunMeshes.GetPickupCase();
            if (data == null) return;
            int layer = gameObject.layer;

            LR2SpecialGunBuilder.AddMeshChild(transform, "CaseBase", data.baseMesh, data.baseMatSlots, layer);

            var lidGo = new GameObject("CaseLidPivot");
            lidGo.layer = layer;
            lidGo.transform.SetParent(transform, false);
            lidGo.transform.localPosition = data.lidPivot;
            lidGo.transform.localRotation = Quaternion.Euler(95f, 0f, 0f);   // hinged at the back, the lid reaches forward when shut
            LR2SpecialGunBuilder.AddMeshChild(lidGo.transform, "CaseLid", data.lidMesh, data.lidMatSlots, layer);
            _lidPivot = lidGo.transform;

            var mount = new GameObject("DisplayGunMount");
            mount.layer = layer;
            mount.transform.SetParent(transform, false);
            mount.transform.localPosition = data.gunMountPos;
            mount.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            _displayGun = LR2SpecialGunBuilder.BuildDisplayModel(WeaponKind, mount.transform);

            var led = GameObject.CreatePrimitive(PrimitiveType.Cube);
            led.name = "StatusLED";
            var lc = led.GetComponent<Collider>();
            if (lc != null) Destroy(lc);
            led.layer = layer;
            led.transform.SetParent(transform, false);
            led.transform.localPosition = data.ledPos;
            led.transform.localScale = new Vector3(0.24f, 0.025f, 0.015f);
            _ledRenderer = led.GetComponent<Renderer>();
            if (_ledRenderer != null)
            {
                _ledRenderer.sharedMaterial = LR2SpecialGunGeo.GetMaterial(LR2SpecialGunGeo.MatEmissiveAmber);
                _ledRenderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            var lgo = new GameObject("PickupLight");
            lgo.transform.SetParent(transform, false);
            lgo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            _statusLight = lgo.AddComponent<Light>();
            _statusLight.type = LightType.Point;
            _statusLight.shadows = LightShadows.None;
            _statusLight.lightUnit = LightUnit.Lumen;
            _statusLight.range = 4.2f;
            _statusLight.color = new Color(1f, 0.68f, 0.22f);
            _statusLight.intensity = 180f;
            lgo.AddComponent<HDAdditionalLightData>();
        }

        // tests: -lr2SpecGive <seconds> hands the next soldier a case's weapon that often (bots rarely pass a case in a short match)
        private static readonly float s_give = LR2RunFlags.Number("-lr2SpecGive", 0f);
        private static float s_nextGive = 8f;
        private static int s_given;

        private void Give()
        {
            if (s_give <= 0f || IsNetClient || All.Count == 0 || All[0] != this || Time.timeSinceLevelLoad < s_nextGive || Combatant.All.Count == 0) return;
            s_nextGive += s_give;
            int n = s_given++;
            var soldier = Combatant.All[n % Combatant.All.Count].GetComponent<SoldierController>();
            var pickup = All[n % All.Count];
            pickup._readyAt = 0f;
            if (soldier != null) pickup.TryTake(soldier);
        }

        private void Update()
        {
            Give();
            bool ready = IsReady;
            float targetLid = ready ? 95f : 0f;
            _lidOpenAngle = Mathf.MoveTowards(_lidOpenAngle, targetLid, 160f * Time.deltaTime);
            if (_lidPivot != null) _lidPivot.localRotation = Quaternion.Euler(_lidOpenAngle, 0f, 0f);

            if (_displayGun != null)
            {
                bool showGun = ready || _lidOpenAngle > 20f;
                if (_displayGun.activeSelf != showGun) _displayGun.SetActive(showGun);
                if (ready)
                {
                    var t = _displayGun.transform;
                    t.localPosition = new Vector3(0f, 0.08f + Mathf.Sin(Time.time * 2.1f) * 0.025f, 0f);
                    t.localRotation = Quaternion.Euler(0f, Mathf.Repeat(Time.time * 22f, 360f), 0f);
                }
            }

            if (_statusLight != null)
            {
                _statusLight.enabled = ready;
                if (ready) _statusLight.intensity = 150f + Mathf.Sin(Time.time * 3.5f) * 35f;
            }

            if (_ledRenderer != null && _mpb != null)
            {
                Color c = ready ? new Color(1f, 0.68f, 0.20f) : new Color(0.55f, 0.14f, 0.08f);
                float e = ready ? 6f : 1.8f;
                _mpb.SetColor(BaseColorId, c);
                _mpb.SetColor(EmissiveColorId, c * e);
                _ledRenderer.SetPropertyBlock(_mpb);
            }
        }

        private void OnTriggerStay(Collider other)
        {
            if (!IsReady) return;
            var soldier = other.GetComponentInParent<SoldierController>();
            if (soldier == null || soldier.IsDead) return;

            float d = Vector3.Distance(soldier.transform.position, transform.position);
            if (soldier.Combatant != null && soldier.Combatant.IsAiPiloted)
            {
                if (!IsNetClient && d <= InteractRadius && soldier.SpecialPickupItem == null)
                    TryTake(soldier);
                return;
            }

            // Local player walk-over if Slot 3 is empty and close enough
            if (soldier.IsLocalPlayer && d <= WalkOverRadius && soldier.SpecialPickupItem == null)
                TryTake(soldier);
        }

        /// <summary>Called when the player presses [F] — returns true and consumes the press (suppressing quick-knife).</summary>
        public static bool TryConsumeInteract(SoldierController soldier)
        {
            if (soldier == null || soldier.IsDead) return false;
            var best = FindPromptFor(soldier);
            if (best == null) return false;
            // over the network the key travels in the command and the host takes the case
            if (!IsNetClient) best.TryTake(soldier);
            return true;
        }

        /// <summary>Nearest ready pickup case within interact range for HUD prompt display.</summary>
        public static LR2WeaponPickup FindPromptFor(SoldierController soldier)
        {
            if (soldier == null || soldier.IsDead) return null;
            LR2WeaponPickup best = null;
            float bestDist = InteractRadius;
            Vector3 p = soldier.transform.position;
            for (int i = 0; i < All.Count; i++)
            {
                var c = All[i];
                if (c == null || !c.isActiveAndEnabled || !c.IsReady) continue;
                float d = Vector3.Distance(p, c.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }
            return best;
        }

        public bool TryTake(SoldierController soldier)
        {
            if (soldier == null || soldier.IsDead || !IsReady) return false;
            if (IsNetClient)
            {
                NetRequestTake?.Invoke(PickupIndex);
                return true;
            }
            bool granted = soldier.GrantPickupWeapon(WeaponKind, PickupAmmo);
            if (!granted) return false;
            _readyAt = Time.time + RespawnSeconds;
            Debug.Log($"[LR2] B429 case {PickupIndex}: {soldier.name} takes {WeaponKind}, t {Time.time:F1}");
            PlayPickupFeedback(soldier);
            NetServerGranted?.Invoke(PickupIndex, soldier.Combatant, RespawnSeconds);
            return true;
        }

        /// <summary>Network client: server sent the authoritative cooldown state of this case.</summary>
        public void ApplyNetState(bool ready, float cooldownLeft)
        {
            _readyAt = ready ? 0f : Time.time + Mathf.Max(0f, cooldownLeft);
        }

        /// <summary>Network client: server announced someone took this case.</summary>
        public void ApplyNetTaken(float cooldown)
        {
            _readyAt = Time.time + Mathf.Max(0f, cooldown);
        }

        public void PlayPickupFeedback(SoldierController soldier)
        {
            LR2Audio.PlayClip(LR2SpecialAudio.GetPickupChimeClip(), transform.position, 0.85f, 1f, 4f, 24f, 0.5f, AudioCategory.Sfx, 40);
            if (soldier != null && soldier.IsLocalPlayer)
                HUDController.Notify($"PICKED UP  {LR2SpecialWeapons.DisplayName(WeaponKind)}  ({PickupAmmo})");
        }
    }
}

using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Characters
{
    /// <summary>
    /// B430: the pressure suit every soldier wears where the air cannot be breathed (<see cref="LR2World.Breathable"/> false):
    /// painted fabric in place of the camouflage, a helmet with a mirror visor over the head, a life-support pack, hoses and joint
    /// rings. All shapes are made at run time and hung on the drawn rig's bones, so they follow every pose, the ragdoll and a torn-off
    /// limb. Drawn only: no colliders. SoldierVisuals dresses the man after his uniform. Off with <c>-lr2NoSpaceSuit</c>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class LR2SpaceSuit : MonoBehaviour
    {
        public static bool Wanted => !LR2World.Breathable && !LR2RunFlags.HasFlag("-lr2NoSpaceSuit");

        private SoldierController _soldier;
        private Combatant _combatant;
        private Health _health;
        private Transform _visual;
        private SkinnedMeshRenderer _body, _head;
        private readonly List<MeshRenderer> _parts = new List<MeshRenderer>(32);
        private readonly List<(MeshRenderer r, int kind)> _kinds = new List<(MeshRenderer, int)>(32);
        private readonly List<MeshRenderer> _own = new List<MeshRenderer>(16);    // out of the way of his own eyes
        private MeshRenderer _visor;
        private Material _source;
        private int _side = -1;
        private bool _built, _hidden, _cracked, _wasDead, _waiting;
        private float _nextJet;

        private const int KindHard = 0, KindDark = 1, KindMetal = 2, KindRubber = 3, KindVisor = 4, KindLamp = 5, KindScreen = 6, KindCard = 7;

        private static int s_dressed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_dressed = 0; s_made.Clear(); s_templates.Clear(); s_merged.Clear(); ResetLook(); }

        // every mesh, material and picture made for the suits; they belong to no scene, so nothing else frees them
        private static readonly List<Object> s_made = new List<Object>(160);
        private static T Made<T>(T thing) where T : Object { s_made.Add(thing); return thing; }

        /// <summary>The map with the suits is left: everything made for them goes with it.</summary>
        public static void Forget()
        {
            int n = 0;
            foreach (var o in s_made) if (o != null && Application.isPlaying) { Destroy(o); n++; }
            if (n > 0) Debug.Log($"[LR2] SUIT: {n} meshes, materials and pictures freed");
            ResetStatics();
        }

        /// <summary>Dresses the soldier in his side's suit; safe to call again after every change of uniform.</summary>
        public static void Dress(GameObject soldier, TeamId team)
        {
            if (!Wanted || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var suit = soldier.GetComponent<LR2SpaceSuit>();
            if (suit == null) suit = soldier.AddComponent<LR2SpaceSuit>();
            suit.Wear(team == TeamId.Bravo ? 1 : team == TeamId.Charlie ? 2 : team == TeamId.Delta ? 3 : 0);
        }

        private void Awake()
        {
            _soldier = GetComponent<SoldierController>();
            _combatant = GetComponent<Combatant>();
            _health = GetComponent<Health>();
            if (_health != null) _health.Damaged += OnHurt;
        }

        private void OnDestroy()
        {
            if (_health != null) _health.Damaged -= OnHurt;
        }

        private void Wear(int side)
        {
            if (!FindBody()) return;
            if (_source == null)
                foreach (var m in _body.sharedMaterials)
                    if (m != null && m.shader != null && m.shader.name.EndsWith("/Lit")) { _source = m; break; }
            if (_source == null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool first = !_built;
            if (first) { _side = side; Build(); }
            _side = side;
            Put(side);
            if (first && s_dressed == 0) Debug.Log(System.FormattableString.Invariant($"[LR2] SUIT: world {LR2World.Name}, gravity {Physics.gravity.y:0.00}, air {LR2World.AirDensity:0.000}"));
            if (first && s_dressed++ < 12) Debug.Log($"[LR2] SUIT: {name} dressed, {_parts.Count} renderers, {Triangles()} triangles, {clock.Elapsed.TotalMilliseconds:0} ms");
        }

        private bool FindBody()
        {
            if (_body != null) return true;
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null || smr.GetComponentInParent<LR2.Weapons.LR2Item>(true) != null) continue;
                if (smr.name == "Soldier_body") _body = smr;
                else if (smr.name == "Soldier_head") _head = smr;
            }
            return _body != null;
        }

        private long Triangles()
        {
            long n = 0;
            foreach (var r in _parts)
                if (r != null && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null)
                    for (int i = 0; i < f.sharedMesh.subMeshCount; i++) n += (long)f.sharedMesh.GetIndexCount(i) / 3;
            return n;
        }

        private void Put(int side)
        {
            var mats = MaterialsFor(side, _source);
            var cloth = ClothFor(side, mats);
            var slots = _body.sharedMaterials;
            for (int i = 0; i < slots.Length; i++) slots[i] = cloth;
            _body.sharedMaterials = slots;
            if (_head != null)
            {
                slots = _head.sharedMaterials;
                for (int i = 0; i < slots.Length; i++) slots[i] = mats.hard;
                _head.sharedMaterials = slots;
                _head.enabled = false;      // the helmet is the head now
            }
            ScreenAndCard(_source);
            foreach (var (r, kind) in _kinds)
            {
                if (r == null) continue;
                if (kind == KindScreen || kind == KindCard) { r.sharedMaterial = kind == KindScreen ? s_screen : s_card; continue; }
                r.sharedMaterial = kind == KindHard ? mats.hard : kind == KindDark ? mats.dark : kind == KindMetal ? mats.metal
                    : kind == KindRubber ? mats.rubber : kind == KindLamp ? mats.lamp : _cracked ? mats.cracked : mats.visor;
            }
        }

        private void LateUpdate()
        {
            if (!_built || _soldier == null) return;
            if (_waiting && !LR2Dismember.IsSoaked(_soldier) && Pictures(_body.sharedMesh, _side) != null) Put(_side);
            Lie(_soldier.IsDead);
            // a new life: whole glass again
            if (_wasDead && !_soldier.IsDead && _cracked) Glass(false);
            _wasDead = _soldier.IsDead;
            if (_soldier.IsHeadHidden != _hidden) HeadHidden(_soldier.IsHeadHidden);
        }

        /// <summary>His own eyes are used: helmet, pack and chest gear stay out of them (their shadows stay).</summary>
        public void HeadHidden(bool hide)
        {
            _hidden = hide;
            foreach (var r in _own) if (r != null) r.shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
        }

        // a hit in the helmet stars the glass; elsewhere air bursts out of the hole for a moment
        private void OnHurt(DamageInfo info)
        {
            if (!_built || info.amount <= 6f || info.type == DamageType.Fall || info.type == DamageType.Environment) return;
            if (info.zone == HitZone.Head && !_cracked && _visor != null) Glass(true);
            if (Time.time < _nextJet || _soldier == null || _soldier.IsDead || _soldier.IsViewedFirstPerson) return;
            if (info.type == DamageType.Explosion) return;
            _nextJet = Time.time + 1.4f;
            Vector3 n = info.normal.sqrMagnitude > 0.1f ? info.normal : -info.direction;
            if (n.sqrMagnitude < 0.1f) return;
            var leak = LR2SteamLeak.Create(Resources.Load<LR2FxLibrary>("LR2/FXLibrary"), _body.rootBone != null ? _body.rootBone : transform,
                info.point, n.normalized, (int)(Time.time * 100f), 0.6f);
            if (leak == null) return;
            // suit gas, not boiler steam: no mist cloud, only a small faint spray at the hole
            foreach (var ps in leak.GetComponentsInChildren<ParticleSystem>())
            {
                if (ps.name == "Mist") { ps.gameObject.SetActive(false); continue; }
                var main = ps.main;
                main.startColor = new Color(1f, 1f, 1f, 0.09f);
                main.startSizeMultiplier *= 0.45f;
                main.startLifetimeMultiplier *= 0.55f;
            }
            Destroy(leak.gameObject, 0.7f);
        }

        /// <summary>QA: a cracked visor on demand.</summary>
        public void QaCrack() => Glass(true);

        // only the visor: dressing him anew would take the soaked cloth off a stabbed or torn man (B444)
        private void Glass(bool cracked)
        {
            _cracked = cracked;
            if (_visor == null || _source == null) return;
            var mats = MaterialsFor(_side, _source);
            _visor.sharedMaterial = cracked ? mats.cracked : mats.visor;
        }
    }
}

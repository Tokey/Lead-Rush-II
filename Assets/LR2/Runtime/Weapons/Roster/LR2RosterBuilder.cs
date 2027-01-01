using KINEMATION.FPSAnimationFramework.Runtime.Core;
using Demo.Scripts.Runtime.AttachmentSystem;
using LR2.FX;
using LR2.Weapons.Special;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Weapons.Roster
{
    /// <summary>
    /// A roster gun is a copy of its donor's prefab (its hands, clips, recoil and sights to choose from) with the donor's shapes
    /// taken away and the new model put in their place; the magazine hangs on the donor's magazine bone, so the reload carries it.
    /// </summary>
    public static class LR2RosterBuilder
    {
        /// <summary>The sight a roster gun is given: the bolt rifle always carries a magnifying one, the revolver none.</summary>
        public static int ScopeFor(RosterGun gun, int chosen)
        {
            if (gun == RosterGun.BoltRifle) return chosen >= 3 ? chosen : 5;
            if (gun == RosterGun.Revolver) return 0;
            // the sight a player has when he chose none (HOLO is what the menu starts with) is the gun's own: the little open
            // dot on the PDW, the bead and ghost ring on the shotgun
            if (chosen == 1 && gun == RosterGun.Smg) return 2;
            if (chosen == 1 && gun == RosterGun.Shotgun) return 0;
            return chosen;
        }

        public static LR2Firearm BuildRuntimeGun(RosterGun gun, GameObject donorPrefab, Transform parent)
        {
            if (gun == RosterGun.None || donorPrefab == null || parent == null) return null;
            var go = Object.Instantiate(donorPrefab, parent, false);
            go.name = "LR2_Roster_" + gun;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            var firearm = go.GetComponent<LR2Firearm>();
            if (firearm == null) { Object.Destroy(go); return null; }
            bool keepOptics = gun != RosterGun.Revolver;

            LR2SpecialGunGeo.UseSurfaceOf(go);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer || r.GetComponentInParent<MuzzleFlash>(true) != null) continue;
                if (keepOptics && r.GetComponentInParent<ScopeAttachment>(true) != null) continue;
                r.forceRenderingOff = true;
                if (r is SkinnedMeshRenderer skin) skin.sharedMesh = null;
                else if (r.TryGetComponent(out MeshFilter filter)) filter.sharedMesh = null;
            }
            foreach (var c in go.GetComponentsInChildren<Camera>(true))
                if (c != null && c.GetComponentInParent<ScopeAttachment>(true) == null) c.enabled = false;

            var def = LR2RosterGuns.GetDefinition(gun, firearm.Definition);
            var model = LR2RosterMeshes.Get(gun);
            // sights raised onto a higher rail (their eye points go with them); the donor's own rail and riser do not show
            if (keepOptics && model.sightLift != 0f)
                foreach (var sightAtt in go.GetComponentsInChildren<ScopeAttachment>(true))
                {
                    sightAtt.transform.position += go.transform.up * model.sightLift;
                    foreach (var r in sightAtt.GetComponentsInChildren<Renderer>(true))
                        if (r.name.Contains("RailBridge") || r.name.Contains("Riser")) r.enabled = false;
                }
            if (gun == RosterGun.BoltRifle) DressSniperScope(go, firearm, model);
            var root = Child(go.transform, "RosterModel", go.layer);
            Part(root, "Body", model.body, go.layer);
            var irons = model.irons != null ? Part(root, "Irons", model.irons, go.layer).gameObject : null;

            Transform magazine = null, moving = null, cover = null, belt = null, rounds = null;
            if (model.magazine != null)
            {
                magazine = Part(root, "Magazine", model.magazine, go.layer);
                var bone = Find(go.transform, "Mag");
                if (bone != null && gun != RosterGun.Revolver) magazine.SetParent(bone, true);
            }
            if (model.moving != null)
            {
                moving = Part(root, "Moving", model.moving, go.layer);
                moving.localPosition = model.movingPivot;
                if (model.rounds != null) rounds = Part(moving, "Rounds", model.rounds, go.layer);
            }
            if (model.cover != null) cover = Part(root, "Cover", model.cover, go.layer);
            if (model.belt != null) belt = Part(root, "Belt", model.belt, go.layer);

            var muzzle = Child(root, "Muzzle", go.layer);
            muzzle.localPosition = model.muzzle;
            var sight = Child(root, "SightPoint", go.layer);
            sight.localPosition = model.sight;
            var port = Child(root, "EjectionPort", go.layer);
            port.localPosition = model.port;
            var ejector = port.gameObject.AddComponent<ShellEjector>();

            var entity = go.GetComponent<FPSAnimatorEntity>();
            if (entity != null && !keepOptics) entity.defaultAimPoint = sight;
            // a revolver keeps its cases
            firearm.AdoptRosterModel(def, muzzle, sight, irons, gun == RosterGun.Revolver ? null : ejector, keepOptics);
            firearm.SetReloadPace(firearm.ReloadPace * model.reloadPace);
            go.AddComponent<LR2RosterMotion>().Initialize(firearm, gun,
                new LR2RosterMotion.Parts { moving = moving, magazine = magazine, cover = cover, belt = belt, rounds = rounds }, model);
            def.icon = LR2RosterMeshes.Icon(gun);
            LR2.UI.HudIcons.Register(def.displayName, def.icon);
            go.SetActive(false);
            return firearm;
        }

        /// <summary>The pack's eight-sided scope body gives way to a round one around the same lens and sight line, with its own
        /// eyepiece overlay while aiming. The other sights a player may choose are left as they are.</summary>
        private static void DressSniperScope(GameObject go, LR2Firearm firearm, LR2RosterMeshes.Model model)
        {
            foreach (var att in go.GetComponentsInChildren<ScopeAttachment>(true))
            {
                Renderer body = null, lens = null;
                foreach (var r in att.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.name == "LongRangeScope") body = r;
                    else if (r.name == "Reticle") lens = r;
                }
                if (body == null) continue;
                body.forceRenderingOff = true;
                var mine = Part(att.transform, "HarrowScope", LR2RosterMeshes.SniperScope(), body.gameObject.layer);
                mine.SetPositionAndRotation(go.transform.TransformPoint(new Vector3(0f, model.sightLift, 0f)), go.transform.rotation);
                var camera = att.GetComponentInChildren<Camera>(true);
                if (lens != null && camera != null)
                    go.AddComponent<LR2RosterScope>().Initialize(firearm, att.transform, lens, camera);
            }
        }

        /// <summary>The model alone, for a picture or a case.</summary>
        public static GameObject BuildDisplayModel(RosterGun gun, Transform parent)
        {
            var model = LR2RosterMeshes.Get(gun);
            var root = Child(parent, "Display_" + gun, parent.gameObject.layer);
            foreach (var m in new[] { model.body, model.irons, model.magazine, model.cover, model.belt })
                if (m != null) Part(root, m.mesh.name, m, root.gameObject.layer);
            if (model.moving != null)
            {
                var moving = Part(root, "Moving", model.moving, root.gameObject.layer);
                moving.localPosition = model.movingPivot;
                if (model.rounds != null) Part(moving, "Rounds", model.rounds, root.gameObject.layer);
            }
            return root.gameObject;
        }

        private static Transform Child(Transform parent, string name, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static Transform Part(Transform parent, string name, LR2RosterMeshes.Piece piece, int layer)
        {
            var t = Child(parent, name, layer);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = piece.mesh;
            var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterials = piece.materials;
            r.shadowCastingMode = ShadowCastingMode.On;
            return t;
        }

        private static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = Find(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }
    }
}

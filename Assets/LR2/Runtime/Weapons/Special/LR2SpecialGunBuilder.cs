using KINEMATION.FPSAnimationFramework.Runtime.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Weapons.Special
{
    /// <summary>
    /// B429: builds a playable special <see cref="LR2Firearm"/> at runtime by cloning an existing donor gun prefab
    /// (keeping its Kinemation profile, overrideController, equip/unequip motions, and recoil setup), hiding donor
    /// meshes, and mounting the procedural <see cref="LR2SpecialGunMeshes"/> geometry with named grip, trigger,
    /// fore-end, sight, muzzle, and moving-part transforms.
    /// </summary>
    public static class LR2SpecialGunBuilder
    {
        public static LR2Firearm BuildRuntimeGun(SpecialWeaponKind kind, GameObject donorPrefab, Transform parent, bool isPickup)
        {
            if (kind == SpecialWeaponKind.None || donorPrefab == null || parent == null) return null;
            var built = LR2SpecialGunMeshes.GetGun(kind);
            var def = LR2SpecialWeapons.GetDefinition(kind, isPickup);
            if (built == null || def == null) return null;

            var go = Object.Instantiate(donorPrefab, parent, false);
            go.name = $"LR2_Special_{kind}";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            // our surfaces are copies of the donor's baked gun material, so they take the same grain and worn edges
            LR2SpecialGunGeo.UseSurfaceOf(go);
            // the donor keeps its bones, points and animations, but none of its shapes: its meshes are taken away, so that nothing
            // that dresses guns (worn edges, sight mirrors, sight changes) can bring one back. The flash of its muzzle stays.
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer || r.GetComponentInParent<MuzzleFlash>(true) != null) continue;
                r.forceRenderingOff = true;
                if (r is SkinnedMeshRenderer skin) skin.sharedMesh = null;
                else if (r.TryGetComponent(out MeshFilter filter)) filter.sharedMesh = null;
            }
            foreach (var c in go.GetComponentsInChildren<Camera>(true))
            {
                if (c != null) c.enabled = false;
            }

            // Build procedural visual rig under WeaponRoot
            var visRoot = new GameObject($"SpecModel_{kind}");
            visRoot.layer = go.layer;
            visRoot.transform.SetParent(go.transform, false);
            // the two bulkiest are drawn slimmer in the hands, so they take less of the view (points and sight go with the shapes)
            if (kind == SpecialWeaponKind.GrenadeLauncher) visRoot.transform.localScale = new Vector3(0.82f, 0.84f, 0.92f);
            else if (kind == SpecialWeaponKind.RailRifle) visRoot.transform.localScale = new Vector3(0.84f, 0.88f, 1f);

            AddMeshChild(visRoot.transform, "Body", built.bodyMesh, built.bodyMatSlots, go.layer);

            // on the donor's magazine bone: the reload takes it out, drops it and brings a new one
            if (built.magMesh != null)
            {
                var mag = AddMeshChild(visRoot.transform, "Magazine", built.magMesh, built.magMatSlots, go.layer).transform;
                var bone = FindBone(go.transform, "Mag");
                if (bone != null) mag.SetParent(bone, true);
            }

            Transform movingTf = null;
            if (built.movingMesh != null)
            {
                var mov = AddMeshChild(visRoot.transform, kind == SpecialWeaponKind.Gatling ? "RotatingBarrels" : "DrumCylinder",
                                       built.movingMesh, built.movingMatSlots, go.layer);
                mov.transform.localPosition = built.movingOffset;
                movingTf = mov.transform;
            }

            // what else the written reload moves; spare pieces are drawn only while it runs
            var spares = new System.Collections.Generic.List<Renderer>(10);
            foreach (var p in built.pieces)
            {
                var piece = AddMeshChild(p.onDrum && movingTf != null ? movingTf : visRoot.transform, p.name, p.mesh, p.slots, go.layer);
                piece.transform.localPosition = p.at;
                if (!p.spare || !piece.TryGetComponent(out Renderer r)) continue;
                r.enabled = false;
                spares.Add(r);
            }
            // the barrels turned by hand: an empty point, so that motor and hand can both turn them
            Transform crank = kind == SpecialWeaponKind.Gatling ? MakePoint(visRoot.transform, "Crank", built.movingOffset, Quaternion.identity) : null;

            Renderer emissiveRenderer = null;
            if (built.emissiveMesh != null)
            {
                var emGo = AddMeshChild(visRoot.transform, "EmissiveCoils", built.emissiveMesh, built.emissiveMatSlots, go.layer);
                if (kind == SpecialWeaponKind.Gatling && movingTf != null)
                {
                    emGo.transform.SetParent(movingTf, false);
                    emGo.transform.localPosition = Vector3.zero;
                }
                emissiveRenderer = emGo.GetComponent<Renderer>();
            }

            // Named pose/rig anchor transforms so existing hand poses and sight alignment can inspect them
            MakePoint(visRoot.transform, "GripPoint", built.gripPoint, Quaternion.identity);
            MakePoint(visRoot.transform, "TriggerPoint", built.triggerPoint, Quaternion.identity);
            MakePoint(visRoot.transform, "ForeEndPoint", built.foreEndPoint, Quaternion.identity);
            Transform sightTf = MakePoint(visRoot.transform, "SightPoint", built.sightPoint, Quaternion.identity);
            Transform muzzleTf = MakePoint(visRoot.transform, "Muzzle", built.muzzle, Quaternion.identity);
            Transform portTf = MakePoint(visRoot.transform, "EjectionPort", built.ejectionPort, Quaternion.identity);
            MakePoint(visRoot.transform, "LaserEmitter", built.laserEmitter, Quaternion.identity);

            var entity = go.GetComponent<FPSAnimatorEntity>();
            if (entity != null && kind != SpecialWeaponKind.Gatling)
                entity.defaultAimPoint = sightTf;

            var firearm = go.GetComponent<LR2Firearm>();
            if (firearm == null)
            {
                Object.Destroy(go);
                return null;
            }

            var ctrl = go.AddComponent<LR2SpecialWeaponController>();
            ctrl.Initialize(firearm, kind, isPickup, movingTf, emissiveRenderer);
            ctrl.AdoptReloadParts(spares.ToArray(), crank, FindBone(go.transform, "Magazine"));

            var ejector = portTf.gameObject.AddComponent<ShellEjector>();
            // only the gatling and the drum launcher burn powder: they keep the donor's muzzle flash, moved to their own muzzle
            bool powder = kind == SpecialWeaponKind.Gatling || kind == SpecialWeaponKind.GrenadeLauncher;
            firearm.AdoptSpecialModel(muzzleTf, sightTf, powder, kind == SpecialWeaponKind.Gatling ? ejector : null);
            firearm.SetSpecialDefinition(def, ctrl);

            go.SetActive(false);
            return firearm;
        }

        /// <summary>Builds a pure visual gun model (no scripts or colliders) for display inside pickup cases.</summary>
        public static GameObject BuildDisplayModel(SpecialWeaponKind kind, Transform parent)
        {
            var built = LR2SpecialGunMeshes.GetGun(kind);
            if (built == null || parent == null) return null;

            var root = new GameObject($"Display_{kind}");
            root.transform.SetParent(parent, false);
            int layer = parent.gameObject.layer;

            AddMeshChild(root.transform, "Body", built.bodyMesh, built.bodyMatSlots, layer);
            if (built.magMesh != null) AddMeshChild(root.transform, "Magazine", built.magMesh, built.magMatSlots, layer);
            if (built.movingMesh != null)
            {
                var mov = AddMeshChild(root.transform, "Moving", built.movingMesh, built.movingMatSlots, layer);
                mov.transform.localPosition = built.movingOffset;
            }
            foreach (var p in built.pieces)
                if (!p.spare) AddMeshChild(root.transform, p.name, p.mesh, p.slots, layer).transform.localPosition = p.at + (p.onDrum ? built.movingOffset : Vector3.zero);
            if (built.emissiveMesh != null)
            {
                var em = AddMeshChild(root.transform, "Emissive", built.emissiveMesh, built.emissiveMatSlots, layer);
                if (kind == SpecialWeaponKind.Gatling) em.transform.localPosition = built.movingOffset;
            }
            return root;
        }

        private static Transform FindBone(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindBone(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        public static GameObject AddMeshChild(Transform parent, string name, Mesh mesh, int[] matSlots, int layer)
        {
            var go = new GameObject(name);
            go.layer = layer;
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mats = new Material[matSlots.Length];
            for (int i = 0; i < matSlots.Length; i++)
                mats[i] = LR2SpecialGunGeo.GetMaterial(matSlots[i]);
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            return go;
        }

        private static Transform MakePoint(Transform parent, string name, Vector3 pos, Quaternion rot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.localRotation = rot;
            return t;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LR2.World.Detail
{
    public sealed partial class LR2Detail
    {
        /// <summary>
        /// Some large buildings behind the maps are single parts of a modular set (<c>SM_MainBuilding*</c>). One that has nothing under it, like
        /// the canopy east of Deadsector, hung in the sky. <c>SM_Silo</c> is no silo at all: it is the label of the asset pack's overview, the
        /// word "Silo" in letters two metres high, and it stood on three maps. Neither is drawn while the detail is seen; the scene is not changed.
        /// A thing hangs when its lowest drawn point is well above the ground under its pivot: the terrain where the map has one (the hills
        /// behind Saltworks rise more than 10 m and carry buildings), else 0.
        /// </summary>
        private void HideFloatingBackdrop()
        {
            var parts = new List<Old>();
            string names = "";
            Terrain land = null;
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (land == null) land = root.GetComponentInChildren<Terrain>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>())
                {
                    bool label = t.name == "SM_Silo" && (t.parent == null || t.parent.name != "SM_Silo");
                    if (!label && (t.parent == null || t.parent.name != "Background" || !t.name.StartsWith("SM_MainBuilding", StringComparison.Ordinal))) continue;
                    var drawn = t.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToList();
                    float ground = land != null ? land.SampleHeight(t.position) + land.transform.position.y : 0f;
                    // 6 has a bit on the ground and its roof 30 m above it, with nothing between them
                    if (drawn.Count == 0 || !label && t.name != "SM_MainBuilding6" && drawn.Min(r => r.bounds.min.y) - ground < 1.5f) continue;
                    names += " " + t.name;
                    foreach (var r in drawn) parts.Add(new Old { renderer = r, mode = r.shadowCastingMode, off = true });
                }
            if (parts.Count == 0) return;
            _old[-1] = parts;      // no host has a number below zero
            Debug.Log("[LR2] Detail: not drawn (hangs in the air, or a label):" + names);
        }
    }
}

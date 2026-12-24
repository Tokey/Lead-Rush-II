using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Detail
{
    public sealed partial class LR2Detail
    {
        /// <summary>
        /// The skyline of the wrecks family takes the place of the tidy boxes of the scene (<c>SkyTower_*</c>): their renderers are off
        /// while the detail is seen. The scene is not changed, and without the family they stay.
        /// </summary>
        private void HideOldSkyline()
        {
            bool drawn = false;
            foreach (var d in _plan) drawn |= d.Family.Id == "wrecks" && !d.Empty;
            if (!drawn) return;
            var boxes = new List<Old>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.name.StartsWith("SkyTower_", StringComparison.Ordinal) && r.GetComponent<Collider>() == null)
                        boxes.Add(new Old { renderer = r, mode = r.shadowCastingMode, off = true });
            // no host has a number below zero
            if (boxes.Count > 0) _old[-1] = boxes;
        }
    }
}

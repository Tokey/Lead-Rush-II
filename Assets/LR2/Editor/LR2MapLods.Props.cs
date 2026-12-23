using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// Props of the packs (12-23). Each brings its own levels, made by halving, with limits that somebody set by eye: a drum falls to half its triangles at
    /// 3.4 m, a drum with 25,892 triangles keeps them to 9 m. Here the distance follows from the shape: the largest gap between the first level and
    /// the others is measured, and a level begins where that gap is between one pixel and half a pixel.
    /// </summary>
    internal static partial class LR2MapLods
    {
        private const float MostLater = 3f;      // times the old distance: one lost bolt must not keep a whole prop at its first level

        private static List<PropJob> Props(List<LODGroup> groups)
        {
            var byKey = new Dictionary<string, PropJob>();
            var result = new List<PropJob>();
            foreach (var g in groups)
            {
                var lods = g.GetLODs();
                if (lods.Length < 2 || !g.enabled || g.name.StartsWith("SM_Trashcan", StringComparison.OrdinalIgnoreCase) || IsOwnGroup(lods)) continue;
                if (!lods[0].renderers.Any(r => r != null && r.enabled && r.gameObject.activeInHierarchy)) continue;     // the old look of a prop that has a new one
                if (!Hard(lods)) continue;       // leaves and grass: the shape of a card says nothing about the picture
                var key = new System.Text.StringBuilder();
                Vector3 s = Scale(g.transform);
                key.Append(Vector3Int.RoundToInt(s * 50f));
                foreach (var l in lods)
                {
                    key.Append('|').Append(l.screenRelativeTransitionHeight.ToString("0.000", CultureInfo.InvariantCulture));
                    foreach (var r in l.renderers) if (r != null && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null)
                        key.Append(',').Append(AssetDatabase.GetAssetPath(f.sharedMesh)).Append(':').Append(f.sharedMesh.name);
                }
                string k = key.ToString();
                if (byKey.TryGetValue(k, out var job)) { job.Groups.Add(g); continue; }
                job = new PropJob { Name = g.name, Size = g.size * Mathf.Max(s.x, Mathf.Max(s.y, s.z)) };
                job.Groups.Add(g);
                bool good = true;
                foreach (var l in lods)
                {
                    var p = new List<Vector3>();
                    var t = new List<int>();
                    foreach (var r in l.renderers)
                    {
                        if (r == null || !r.TryGetComponent<MeshFilter>(out var f) || f.sharedMesh == null) continue;
                        var m = LR2LodMesh.Read(f.sharedMesh);
                        if (m == null) { good = false; break; }
                        // relative to the prop, in metres of the world
                        var to = Matrix4x4.TRS(g.transform.position, g.transform.rotation, Vector3.one).inverse * r.transform.localToWorldMatrix;
                        int from = p.Count;
                        foreach (var v in m.P) p.Add(to.MultiplyPoint3x4(v));
                        foreach (var list in m.Tris) foreach (int i in list) t.Add(from + i);
                    }
                    job.Levels.Add((p.ToArray(), t.ToArray()));
                }
                byKey[k] = job;
                if (good && job.Levels[0].t.Length > 0) result.Add(job);
            }
            return result;
        }

        private static bool IsOwnGroup(LOD[] lods)
        {
            foreach (var r in lods[0].renderers) if (r != null && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null && Ours(f.sharedMesh)) return true;
            return false;
        }

        private static bool Hard(LOD[] lods)
        {
            bool any = false;
            foreach (var l in lods)
                foreach (var r in l.renderers)
                {
                    if (r == null) continue;
                    if (!(r is MeshRenderer)) return false;
                    foreach (var m in r.sharedMaterials)
                    {
                        if (m == null || m.shader == null || m.shader.name != "HDRP/Lit") return false;
                        if (m.GetFloat("_AlphaCutoffEnable") > 0.5f || m.GetFloat("_SurfaceType") > 0.5f) return false;
                        any = true;
                    }
                }
            return any;
        }

        private static void Differences(PropJob p)
        {
            p.Error = new float[p.Levels.Count];
            for (int l = 1; l < p.Error.Length; l++)
                p.Error[l] = p.Levels[l].t.Length == 0 ? 0f : LR2MeshReduce.Distance(p.Levels[0].p, p.Levels[0].t, p.Levels[l].p, p.Levels[l].t);
        }

        /// <summary>How far away a group covers this share of the height of the picture (60 degrees), and the other way round.</summary>
        private static float Far(LODGroup g, float share) => WorldSize(g) / (2f * Tan30 * Mathf.Max(1e-4f, share));
        private static float Share(LODGroup g, float far) => Mathf.Clamp(WorldSize(g) / (2f * Tan30 * far), 0.0001f, 0.99f);
        private static float WorldSize(LODGroup g) { Vector3 s = Scale(g.transform); return g.size * Mathf.Max(s.x, Mathf.Max(s.y, s.z)); }

        private static void Distances(PropJob p, Report report)
        {
            var lods = p.Groups[0].GetLODs();
            float radius = p.Size * 0.5f;
            var before = new float[lods.Length];
            var after = new float[lods.Length];
            bool seen = false;       // a change that can be seen: it needs the fade
            for (int l = 0; l < lods.Length; l++) after[l] = before[l] = Far(p.Groups[0], lods[l].screenRelativeTransitionHeight);
            for (int l = 0; l + 1 < lods.Length; l++)
            {
                if (p.Levels[l + 1].t.Length == 0) continue;     // nothing follows: an end, not a change
                float pixel = p.Error[l + 1] * LR2LodMesh.PixelsPerMetre + radius, half = pixel + p.Error[l + 1] * LR2LodMesh.PixelsPerMetre;
                after[l] = Mathf.Clamp(before[l], Mathf.Min(pixel, before[l] * MostLater), Mathf.Max(half, Nearest));
                if (pixel > after[l]) seen = true;
            }
            // rising, and never past the end of the prop
            float end = before[^1];
            for (int l = 1; l < after.Length; l++) after[l] = Mathf.Max(after[l], after[l - 1] * 1.05f);
            if (after[^1] > end)
            {
                after[^1] = end;
                for (int l = after.Length - 2; l >= 0; l--) after[l] = Mathf.Min(after[l], after[l + 1] * 0.95f);
            }
            float[] shares = after.Select(d => Share(p.Groups[0], d)).ToArray();
            foreach (var g in p.Groups)
            {
                var own = g.GetLODs();
                for (int l = 0; l < own.Length; l++)
                {
                    if (l + 1 < own.Length) own[l].screenRelativeTransitionHeight = shares[l];
                    own[l].fadeTransitionWidth = Fade;
                }
                g.fadeMode = LODFadeMode.CrossFade;
                g.animateCrossFading = false;
                g.SetLODs(own);
            }
            string M(float[] a) => string.Join(" ", a.Select(d => d.ToString("0.0", CultureInfo.InvariantCulture)));
            report.Props.Add(new Row
            {
                Name = p.Name, Objects = p.Groups.Count, Before = p.Levels[0].t.Length / 3, Triangles = p.Levels.Select(x => x.t.Length / 3).ToList(), Error = p.Error.ToList(),
                Note = $"{M(before)} m to {M(after)} m{(seen ? ", over a pixel: fade" : "")}"
            });
        }
    }
}

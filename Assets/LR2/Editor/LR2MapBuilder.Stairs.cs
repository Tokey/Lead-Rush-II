using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using LR2.Core;

namespace LR2.EditorTools
{
    public static partial class LR2MapBuilder
    {
        /// <summary>
        /// User 12-18 06:40 ("under the stair of this map is sky, fix this", "all the stair handles needs a proper fix"): the steps of a
        /// flight were boxes in the air. Under a ramp down into a cut (the Foundry's trench) the eye went past them into the void under
        /// the map and saw the sky, and the hand rails were two bare bars 95 cm over the steps with nothing holding them.
        /// <para>Now each flight gets, from its own steps:
        /// a low flight (up to 1.7 m) a solid body under every step, down past its foot, so it reads as concrete;
        /// a higher one two side stringers under the step ends; and where it has rails, posts at most 1.1 m apart standing on the
        /// stringers, a top rail 92 cm over the nosings and a middle rail, as on a steel stair.</para>
        /// Only drawn parts: no colliders are added (the ramp collider stays what the players and the bots walk on).
        /// </summary>
        private const float StairFillMaxRise = 1.7f, RailHeight = 0.92f, PostEvery = 1.1f;

        private static void StairDetails(Transform root, Material stepMat, Material railMat, bool railings)
        {
            var steps = root.Cast<Transform>().Where(t => t.name.StartsWith("Step") && !t.name.StartsWith("StepFill") && t.GetComponent<Renderer>() != null)
                .OrderBy(t => t.GetComponent<Renderer>().bounds.center.y).ToList();
            if (steps.Count < 2) return;
            foreach (var old in root.Cast<Transform>().Where(t => t.name == "Rail" || t.name.StartsWith("StepFill") || t.name.StartsWith("Stringer")
                || t.name.StartsWith("StairPost") || t.name.StartsWith("StairRail")).ToList())
                Object.DestroyImmediate(old.gameObject);

            Bounds first = steps[0].GetComponent<Renderer>().bounds, last = steps[steps.Count - 1].GetComponent<Renderer>().bounds;
            Vector3 flat = last.center - first.center;
            flat.y = 0f;
            if (flat.sqrMagnitude < 1e-4f) return;
            Vector3 dir = flat.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            float AlongExt(Bounds b, Vector3 axis) => Mathf.Abs(axis.x) * b.extents.x + Mathf.Abs(axis.z) * b.extents.z;
            float stepRun = AlongExt(first, dir) * 2f / 1.02f, width = AlongExt(first, side) * 2f, stepRise = first.size.y;
            float bottomY = first.min.y, topY = last.max.y, rise = topY - bottomY;
            Vector3 start = new Vector3(first.center.x, bottomY, first.center.z) - dir * (stepRun * 0.5f);
            Vector3 end = new Vector3(last.center.x, topY, last.center.z) + dir * (stepRun * 0.5f);
            float run = Vector3.ProjectOnPlane(end - start, Vector3.up).magnitude;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            int layer = steps[0].gameObject.layer;
            Material fillMat = steps[0].GetComponent<Renderer>().sharedMaterial ?? stepMat;
            // the line of the nosings: the top of the first step at its front, the top of the last at its back
            // (the last nosing is one step run before the end of the flight)
            float noseRun = Mathf.Max(0.01f, run - stepRun);
            float NoseY(float d) => bottomY + stepRise + (rise - stepRise) * Mathf.Clamp01(d / noseRun);

            GameObject Part(string name, Vector3 worldCenter, Vector3 size, Quaternion worldRot, Material mat)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.name = name;
                go.layer = layer;
                go.transform.SetParent(root, true);
                go.transform.SetPositionAndRotation(worldCenter, worldRot);
                Vector3 ls = root.lossyScale;
                go.transform.localScale = new Vector3(size.x / Mathf.Max(1e-4f, ls.x), size.y / Mathf.Max(1e-4f, ls.y), size.z / Mathf.Max(1e-4f, ls.z));
                go.GetComponent<Renderer>().sharedMaterial = mat;
                go.isStatic = steps[0].gameObject.isStatic;
                return go;
            }

            Quaternion flatRot = Quaternion.Euler(0f, yaw, 0f);
            float slopeAngle = Mathf.Atan2(rise - stepRise, noseRun) * Mathf.Rad2Deg;
            Quaternion slopeRot = Quaternion.Euler(-slopeAngle, yaw, 0f);
            float slopeLen = Mathf.Sqrt(noseRun * noseRun + (rise - stepRise) * (rise - stepRise));
            Vector3 mid = (start + end) * 0.5f;
            mid = start + dir * (noseRun * 0.5f);
            mid.y = NoseY(noseRun * 0.5f);

            if (rise <= StairFillMaxRise)
            {
                // a solid body: from under each step to below its foot
                float floorY = bottomY - 0.3f;
                for (int i = 0; i < steps.Count; i++)
                {
                    Bounds b = steps[i].GetComponent<Renderer>().bounds;
                    float h = b.min.y - floorY;
                    if (h < 0.01f) continue;
                    // 3 mm in from the step's sides and no longer than one run, so no face of a fill lies on a face of a step or of
                    // the next fill (user 12-18 07:12: "saltworks indoor stairs flicker": they fought over the same plane)
                    Part("StepFill" + i, new Vector3(b.center.x, floorY + h * 0.5f, b.center.z), new Vector3(width - 0.006f, h, stepRun - 0.004f), flatRot, fillMat);
                }
            }
            else
            {
                // two stringers under the step ends, their top along the nosings
                const float Depth = 0.26f, Thick = 0.05f;
                foreach (float sgn in new[] { -1f, 1f })
                    Part("Stringer", mid + side * sgn * (width * 0.5f + Thick * 0.5f + 0.003f) - Vector3.up * (Depth * 0.5f - 0.02f) / Mathf.Cos(slopeAngle * Mathf.Deg2Rad),
                        new Vector3(Thick, Depth, slopeLen + stepRun), slopeRot, railMat ?? fillMat);
            }

            if (!railings) return;
            float railEnd = Mathf.Min(run - 0.08f, noseRun + 0.04f);   // the rail follows the nosings up to the last one
            int posts = Mathf.Max(2, Mathf.CeilToInt((railEnd - 0.08f) / PostEvery) + 1);
            foreach (float sgn in new[] { -1f, 1f })
            {
                Vector3 off = side * sgn * (width * 0.5f + 0.03f);
                for (int i = 0; i < posts; i++)
                {
                    float d = Mathf.Lerp(0.08f, railEnd, i / (float)(posts - 1));
                    float y0 = NoseY(d) - 0.05f;
                    Vector3 at = start + dir * d + off;
                    Part("StairPost", new Vector3(at.x, y0 + (RailHeight + 0.05f) * 0.5f, at.z), new Vector3(0.04f, RailHeight + 0.05f, 0.04f), flatRot, railMat);
                }
                float d0 = 0.08f, d1 = railEnd;
                Vector3 a = start + dir * d0 + off, b2 = start + dir * d1 + off;
                float ya = NoseY(d0), yb = NoseY(d1);
                float len = Mathf.Sqrt((d1 - d0) * (d1 - d0) + (yb - ya) * (yb - ya)) + 0.06f;
                Vector3 c = (a + b2) * 0.5f;
                Part("StairRailTop", new Vector3(c.x, (ya + yb) * 0.5f + RailHeight, c.z), new Vector3(0.045f, 0.045f, len), slopeRot, railMat);
                Part("StairRailMid", new Vector3(c.x, (ya + yb) * 0.5f + RailHeight * 0.5f, c.z), new Vector3(0.03f, 0.03f, len), slopeRot, railMat);
            }
        }

        /// <summary>Batch: gives the flights of the built maps their new details, without building the maps again.</summary>
        public static void FixStairsBatch()
        {
            int flights = 0;
            foreach (string path in new[] { FoundryScenePath, "Assets/LR2/Scenes/LR2_Saltworks.unity", TestRangeScenePath })
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                int here = 0;
                foreach (var go in scene.GetRootGameObjects())
                    foreach (var t in go.GetComponentsInChildren<Transform>(true).Where(t => t.name == "RampCollider").Select(t => t.parent).Distinct().ToList())
                    {
                        if (t == null) continue;
                        var oldRail = t.Cast<Transform>().FirstOrDefault(x => x.name == "Rail" || x.name.StartsWith("StairRail"));
                        bool railings = oldRail != null;
                        Material railMat = railings ? oldRail.GetComponent<Renderer>()?.sharedMaterial : null;
                        if (railMat == null) railMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/LR2/Materials/Environment/M_LR2_DarkMetal.mat");
                        StairDetails(t, null, railMat, railings);
                        here++;
                        Debug.Log($"[LR2] Stairs: {path} {t.name}: railings {railings}, rail material {(railMat != null ? railMat.name : "none")}");
                    }
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                flights += here;
            }
            Debug.Log($"[LR2] Stairs: {flights} flights given stringers, posts and rails or a solid body");
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// 12-23, <c>-lr2PairParts bigroof</c> (with <c>-lr2Breach -lr2Collapse -lr2Bricks -lr2Look</c>): the two large roofs that can be
        /// seen best from 12 to 16 m, with blasts along the foot of the long side that faces the camera until panels fall or 40 blasts:
        /// <c>bigroof_N_before</c>, <c>_sag</c>, four after the release and one from inside looking up. The log gives the blasts, the panels
        /// gone, the slowest frame and how long the roof took to change.
        /// </summary>
        private IEnumerator BigRoofFilm(Vector3 outside, float outsideYaw)
        {
            Alone(null);
            At(outside, outsideYaw);
            LR2RoofPanels.Ensure(SceneManager.GetActiveScene());
            Physics.SyncTransforms();
            var views = new List<(float score, BoxCollider roof, Vector3 eye, Vector3 n)>();
            foreach (var roof in LR2RoofPanels.Boxes)
            {
                var t = roof.transform;
                Vector3 mid = t.TransformPoint(roof.center), size = Vector3.Scale(roof.size, t.lossyScale);
                bool longX = size.x >= size.z;
                Vector3 along = longX ? t.right : t.forward, across = longX ? t.forward : t.right;
                float half = (longX ? size.x : size.z) * 0.5f, deep = (longX ? size.z : size.x) * 0.5f;
                if (half * deep < 10f) continue;      // the narrow strips beside the Warehouse hole
                (float score, BoxCollider roof, Vector3 eye, Vector3 n) best = default;
                foreach (float side in new[] { 1f, -1f })
                    foreach (float far in new[] { 14f, 12f, 16f })
                        foreach (float shift in new[] { 0f, -0.6f, 0.6f })
                        {
                            Vector3 n = across * side, eye = mid + n * far + along * (half * shift);
                            if (!Physics.Raycast(new Vector3(eye.x, mid.y + 1f, eye.z), Vector3.down, out var ground, 30f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                            eye.y = ground.point.y + 2.4f;
                            if (Physics.CheckSphere(eye, 0.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                            int seen = 0;
                            for (int k = -2; k <= 2; k++)
                            {
                                Vector3 edge = mid + n * (deep + 0.4f) + along * (half * 0.45f * k);
                                if (!Physics.Linecast(eye, edge, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) seen++;
                                edge.y = eye.y;
                                if (!Physics.Linecast(eye, edge, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) seen++;
                            }
                            float score = seen * 1000f + half * deep;
                            if (score > best.score) best = (score, roof, eye, n);
                        }
                if (best.roof != null) views.Add(best);
            }
            views.Sort((a, b) => b.score.CompareTo(a.score));
            Debug.Log($"[LR2] PAIR SHOTS bigroof: {LR2RoofPanels.Boxes.Count} large roofs on this map, {views.Count} with a view");
            var houses = new List<Transform>();
            foreach (var (_, roof, eye, n) in views)
            {
                if (houses.Count == 2) break;
                if (houses.Contains(roof.transform.parent)) continue;
                houses.Add(roof.transform.parent);
                string id = "bigroof_" + (houses.Count - 1);
                var t = roof.transform;
                Vector3 mid = t.TransformPoint(roof.center), size = Vector3.Scale(roof.size, t.lossyScale);
                bool longX = size.x >= size.z;
                Vector3 along = longX ? t.right : t.forward;
                float half = (longX ? size.x : size.z) * 0.5f, deep = (longX ? size.z : size.x) * 0.5f;
                Vector3 foot = mid + n * (deep + 0.35f);
                float floor = Physics.Raycast(foot + n * 0.3f, Vector3.down, out var under, 30f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? under.point.y : 0f;
                var view = Toward(eye, foot + Vector3.down * 2f);
                _drawer.pose = view;
                yield return Frames(50);
                yield return Shot(id + "_before", 0f);

                float slowest = 0f, fell = -1f;
                IEnumerator Until(float to)
                {
                    while (Time.time < to)
                    {
                        float from = Time.realtimeSinceStartup;
                        yield return null;
                        slowest = Mathf.Max(slowest, Time.realtimeSinceStartup - from);
                        if (fell < 0f && LR2RoofPanels.GoneOf(roof) != 0) fell = Time.time;
                    }
                }
                int blasts = 0;
                for (int pass = 0; pass < 6 && blasts < 40 && fell < 0f; pass++)
                    for (float x = -half + 0.8f; x < half && blasts < 40 && fell < 0f; x += 1.6f)
                    {
                        Vector3 at = foot + along * x;
                        at.y = floor + 0.8f + 1.1f * (pass % 3);
                        WallBreach.OnBlast(at, 1f);
                        LR2Blast.Frag(at);
                        blasts++;
                        yield return Until(Time.time + 0.4f);
                    }
                for (float to = Time.time + 4f; fell < 0f && Time.time < to;) yield return Until(Time.time + 0.1f);
                if (fell >= 0f)
                {
                    yield return Until(fell + 0.9f);
                    yield return Shot(id + "_sag", 0f);
                    float release = fell + 1.2f;
                    foreach (var (when, name) in new[] { (0.4f, "04"), (1f, "10"), (2f, "20"), (5f, "50") })
                    {
                        yield return Until(release + when);
                        yield return Shot($"{id}_after_{name}", 0f);
                    }
                    // from the floor inside, up at what is missing
                    Vector3 hole = LR2RoofPanels.LogRow(roof, LR2RoofPanels.GoneOf(roof), null).position, from = hole - n * 3.5f;
                    from.y = mid.y - 0.4f;
                    from.y = Physics.Raycast(from, Vector3.down, out var inside, 30f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? inside.point.y + 1.6f : floor + 1.6f;
                    _drawer.pose = Toward(from, hole);
                    for (int f = 0; f < 30; f++) yield return null;
                    yield return Shot(id + "_inside", 0f);
                }
                int gone = 0;
                for (ulong m = LR2RoofPanels.GoneOf(roof); m != 0; m &= m - 1) gone++;
                Debug.Log(System.FormattableString.Invariant($"[LR2] PAIR SHOTS {id}: {WallBreach.PathOf(t, false)} at {mid}, seen from {eye}, {blasts} blasts, {gone} panels gone, slowest frame {slowest * 1000f:0} ms, last change of the roof {LR2RoofPanels.SetMs:0.0} ms"));
            }
            _drawer.pose = null;
        }
    }
}

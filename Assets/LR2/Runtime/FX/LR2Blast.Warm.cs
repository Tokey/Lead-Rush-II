using System.Collections;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.FX
{
    /// <summary>
    /// What a blast needs is made while a match starts, a piece a frame, not by the first grenade: the baked pictures go on the card,
    /// the particle systems, meshes and materials are built, and each of them is drawn once in front of the eye, too small to be seen,
    /// so that the card builds its pipeline for it. <c>-lr2NoBlastWarm</c> leaves all of it to the first blast.
    /// </summary>
    public static partial class LR2Blast
    {
        private static void ArmWarm()
        {
            SceneManager.sceneLoaded -= WarmScene;
            SceneManager.sceneLoaded += WarmScene;
        }

        private static void WarmScene(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single || !Enabled || LR2RunFlags.HasFlag("-lr2NoBlastWarm") || Application.isBatchMode
                || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var go = new GameObject("LR2 blast warm") { hideFlags = HideFlags.HideInHierarchy };
            go.AddComponent<Warmer>();
        }

        private sealed class Warmer : MonoBehaviour
        {
            private IEnumerator Start()
            {
                // a map with a match, seen by a camera; the menu has none
                float until = Time.realtimeSinceStartup + 60f;
                while (LR2.Game.MatchManager.Instance == null || Camera.main == null)
                {
                    if (Time.realtimeSinceStartup > until) { Destroy(gameObject); yield break; }
                    yield return null;
                }
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double longest = 0, from = 0;
                string worst = "";
                void Step(string what)
                {
                    double took = clock.Elapsed.TotalMilliseconds - from;
                    if (took > longest) { longest = took; worst = what; }
                }
                yield return null;
                from = clock.Elapsed.TotalMilliseconds;
                bool there = Ensure();
                Step("particles");
                if (!there) { Destroy(gameObject); yield break; }
                if (Grit)
                {
                    yield return null;
                    from = clock.Elapsed.TotalMilliseconds;
                    var show = TheShow();
                    Step("particle show");
                    LR2BlastTex.Begin();
                    while (LR2BlastTex.Baking) yield return null;
                    do
                    {
                        yield return null;
                        from = clock.Elapsed.TotalMilliseconds;
                        bool more = LR2BlastTex.UploadOne();
                        Step("picture upload");
                        if (!more) break;
                    } while (true);
                    yield return null;
                    from = clock.Elapsed.TotalMilliseconds;
                    show.Ready();
                    Step("show materials");
                }
                while (LR2BlastScorch.Baking) yield return null;
                yield return null;
                from = clock.Elapsed.TotalMilliseconds;
                LR2BlastScorch.Warm(Ahead());
                Step("burn marks");
                _ = LR2WallDust.Enabled;      // makes it, unless switched off
                // the sounds of a broken vest are computed: the first grenade that breaks one would pay for them
                var sounds = LR2.UI.HitFeedbackHUD.WarmClips();
                bool making;
                do
                {
                    yield return null;
                    from = clock.Elapsed.TotalMilliseconds;
                    making = sounds.MoveNext();
                    Step("hit sounds");
                } while (making);
                // the first draws, one kind a frame
                yield return null;
                if (Grit)
                {
                    from = clock.Elapsed.TotalMilliseconds;
                    TheShow().Draw(Ahead());
                    Step("first draw");
                }
                if (Grit && Sim)
                {
                    while (!LR2BlastSheets.Ready && Time.realtimeSinceStartup < until) yield return null;
                    var cards = LR2BlastSheets.Ready ? TheCards() : null;
                    if (cards != null)
                    {
                        do
                        {
                            yield return null;
                            from = clock.Elapsed.TotalMilliseconds;
                            bool more = cards.Prepare(6);
                            Step("sheet cards");
                            if (!more) break;
                        } while (true);
                        yield return null;
                        from = clock.Elapsed.TotalMilliseconds;
                        cards.Draw(Ahead());
                        Step("first card draw");
                    }
                }
                Debug.Log($"[LR2] blast warm: ready after {clock.ElapsedMilliseconds} ms, longest step {longest:0.0} ms ({worst})");
                Destroy(gameObject);
            }

            private static Vector3 Ahead()
            {
                var cam = Camera.main;
                if (cam == null) return LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewPosition : Vector3.zero;
                var t = cam.transform;
                return t.position + t.forward * 3f;
            }
        }
    }
}

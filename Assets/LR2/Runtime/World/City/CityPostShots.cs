using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.AI;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.City
{
    /// <summary><c>-lr2CityPostShots 8</c>: pictures of bots on their jobs, two of each: over the shoulder, and from the place they watch, into
    /// <c>&lt;-lr2OutDir&gt;/posts</c>. Every job once before one comes again.</summary>
    public sealed class CityPostShots : MonoBehaviour
    {
        private IEnumerator Start()
        {
            int left = (int)LR2RunFlags.Number("-lr2CityPostShots", 0f);
            if (left <= 0) yield break;
            string dir = Path.Combine(LR2RunFlags.Text("-lr2OutDir", "."), "posts");
            Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            var cam = new GameObject("CityPostCam").AddComponent<Camera>();
            cam.gameObject.AddComponent<HDAdditionalCameraData>().antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.targetTexture = rt;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 3000f;
            cam.enabled = false;
            var had = new HashSet<string>();
            float since = Time.time;
            for (int n = 0; n < left;)
            {
                yield return new WaitForSeconds(0.5f);
                BotController who = null;
                string post = "";
                bool holds = false;
                foreach (var b in FindObjectsByType<BotController>())
                {
                    if (!(b.Brain is TacticalBotBrain t) || b.Combatant == null || !b.Combatant.IsAlive || !t.HasPost) continue;
                    bool at = t.PostName.StartsWith("at "), up = b.transform.position.y > 4f || b.transform.position.y < -3f;
                    if (!at && !(t.PostName.StartsWith("way ") && up) || had.Contains(t.PostName) && Time.time - since < 40f) continue;
                    if (who != null && holds && !at) continue;
                    who = b; post = t.PostName; holds = at;
                }
                if (who == null) continue;
                had.Add(post);
                since = Time.time;
                n++;
                for (int k = 0; k < 2 && who.Combatant.IsAlive; k++)
                {
                    cam.enabled = true;
                    float until = Time.time + 2.2f;       // the exposure follows
                    while (Time.time < until && who != null)
                    {
                        Vector3 eye = who.transform.position + Vector3.up * 1.7f, view = who.Combatant.ViewDirection;
                        if (k == 0)
                        {
                            Vector3 flat = new Vector3(view.x, 0f, view.z).normalized, at = eye - flat * 1.9f + Vector3.Cross(Vector3.up, flat) * 0.55f + Vector3.up * 0.25f;
                            if (Physics.Linecast(eye, at, out var hit, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) at = Vector3.Lerp(eye, hit.point, 0.85f);
                            cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(view + Vector3.down * 0.08f));
                            cam.fieldOfView = 70f;
                        }
                        else
                        {
                            Vector3 from = eye + view * 14f;
                            if (Physics.Raycast(eye, view, out var hit, 16f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) from = hit.point - view * 0.4f;
                            from.y = Mathf.Max(from.y, who.transform.position.y > 4f ? 1.7f : from.y);
                            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(eye - Vector3.up * 0.3f - from));
                            cam.fieldOfView = 34f;
                        }
                        yield return null;
                    }
                    yield return new WaitForEndOfFrame();
                    var was = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    tex.Apply();
                    RenderTexture.active = was;
                    File.WriteAllBytes(Path.Combine(dir, $"{n:00}{(k == 0 ? "a" : "b")}_{post.Replace(' ', '_').Replace(",", "")}.png"), tex.EncodeToPNG());
                    Destroy(tex);
                    cam.enabled = false;
                }
            }
            Debug.Log("[LR2] CITY POST SHOTS done");
            if (LR2RunFlags.HasFlag("-lr2CityQuit")) Application.Quit(0);
        }
    }
}

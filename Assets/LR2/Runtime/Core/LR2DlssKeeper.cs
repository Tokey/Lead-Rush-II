using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Core
{
    /// <summary>
    /// B413 (12-25): hands the DLSS instance of a camera that is gone to the camera that takes its place. HDRP makes one for every new
    /// camera and asks NVIDIA's plugin to free the old one 400 frames later, but about 40 MB of the graphics card and 40 to 50 MB of the
    /// process stay behind (measured at 1280x720: a new camera every 7 s in a map that stays loaded, ray traced or not; none with the
    /// hand-over). Every match makes a new player camera, so the memory grew with every match: 56 MB, with this 21 MB over nine matches.
    /// The new camera starts with an empty history as before (HDRP resets it), and an instance of another size is made anew by HDRP.
    /// The fields are private in HDRP, so they are read by name; when one is missing, everything stays as HDRP does it.
    /// Old way: <c>-lr2NoDlssKeep</c>.
    /// </summary>
    internal static class LR2DlssKeeper
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly bool s_off = LR2RunFlags.HasFlag("-lr2NoDlssKeep");
        private static bool s_warned;

        private static bool s_hooked;
        private static readonly HashSet<EntityId> s_seen = new HashSet<EntityId>();

        /// <summary>From now on every camera is looked at just before its first picture with DLSS.</summary>
        public static void Hook()
        {
            if (s_hooked || s_off) return;
            s_hooked = true;
            RenderPipelineManager.beginCameraRendering += (context, cam) =>
            {
                if (cam == null || cam.cameraType != CameraType.Game || s_seen.Contains(cam.GetEntityId())) return;
                if (!cam.TryGetComponent<HDAdditionalCameraData>(out var hd) || !hd.allowDynamicResolution || !hd.allowDeepLearningSuperSampling) return;
                if (s_seen.Count > 64) s_seen.Clear();
                s_seen.Add(cam.GetEntityId());
                TakeOver(cam);
            };
        }

        private static void TakeOver(Camera cam)
        {
            if (s_off || cam == null || !(RenderPipelineManager.currentPipeline is HDRenderPipeline pipe)) return;
            try
            {
                object pass = typeof(HDRenderPipeline).GetField("m_DLSSPass", Any)?.GetValue(pipe);
                if (pass == null) return;                                       // no DLSS on this card
                object holder = pass.GetType().GetField("m_CameraStates", Any)?.GetValue(pass);
                var states = holder?.GetType().GetField("m_CameraStates", Any)?.GetValue(holder) as IDictionary;
                if (states == null) { Missing("the list of cameras"); return; }
                if (states.Count == 0 || states.Contains(cam.GetEntityId())) { if (LR2MemoryCensus.Wanted) Debug.Log($"[LR2] DLSS: {cam.name} takes nothing over, {states.Count} instances, own {states.Contains(cam.GetEntityId())}"); return; }

                object oldKey = null, state = null;
                foreach (DictionaryEntry e in states)
                {
                    var owner = e.Value.GetType().GetField("m_CamReference", Any)?.GetValue(e.Value) as WeakReference<Camera>;
                    if (owner == null) { Missing("the camera of an instance"); return; }
                    if (owner.TryGetTarget(out var was) && was != null) continue;     // that camera still lives
                    if (e.Value.GetType().GetField("data", Any)?.GetValue(e.Value) == null) continue;
                    oldKey = e.Key; state = e.Value;
                    break;
                }
                if (state == null) { if (LR2MemoryCensus.Wanted) Debug.Log($"[LR2] DLSS: {cam.name} takes nothing over, all {states.Count} cameras live"); return; }
                var init = state.GetType().GetMethod("Init", Any, null, new[] { typeof(Camera) }, null);
                if (init == null) { Missing("Init of an instance"); return; }
                states.Remove(oldKey);
                init.Invoke(state, new object[] { cam });
                states.Add(cam.GetEntityId(), state);
                // its age would count from the old camera's last picture: the pipeline must not free it before the new one has drawn
                var age = state.GetType().GetProperty("lastFrameId", Any);
                var now = holder.GetType().GetField("m_FrameId", Any)?.GetValue(holder);
                if (age != null && now != null) age.SetValue(state, now);
                Debug.Log("[LR2] DLSS: " + cam.name + " took over the instance of the last camera");
            }
            catch (Exception e) { Missing(e.Message); }
        }

        private static void Missing(string what)
        {
            if (s_warned) return;
            s_warned = true;
            Debug.LogWarning("[LR2] DLSS instances cannot be handed on in this HDRP (" + what + "): every match keeps about 40 MB");
        }
    }
}

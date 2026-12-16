using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Core
{
    /// <summary>
    /// B258: gives back graphics memory the game never uses. HDRP makes the four path tracing pictures as soon as ray tracing is
    /// possible, although this game has no path tracing: 183 MB at 3440x1440. On a 10 GB card that is shared with other programs the
    /// rest of the game then went to system memory, and single frames took more than half a second.
    /// Player builds only; HDRP makes the pictures again with every new pipeline (a new quality level), so it looks once a second.
    /// It also keeps the game inside the memory that Windows grants it. Other programs (an editor, a second game, a browser) take their
    /// share, and when the game is over its own, Windows moves textures back and forth for every frame. Then textures of half the size
    /// are the better picture. A new match starts with full textures again when there is room.
    /// </summary>
    public sealed class LR2GraphicsMemory : MonoBehaviour
    {
        private static readonly string[] PathTracingPictures = { "m_FrameTextureRT", "m_SkyBGTextureRT", "m_SkyCDFTextureRT", "m_SkyMarginalTextureRT" };

#if !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var go = new GameObject("[LR2 GraphicsMemory]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2GraphicsMemory>();
        }
#endif

        private int _over, _lowered;
        private double _leastElsewhere = double.MaxValue;
        private bool _wasInMatch;

        private void Guard()
        {
            if (LR2RunFlags.IsAutomatedRun || LR2PerformanceGovernor.StudySessionActive || !LR2PresentNative.Ready) return;
            var match = LR2.Game.MatchManager.Instance;
            bool inMatch = match != null && match.State == MatchState.Playing;
            if (LR2PresentNative.LR2P_VideoMemory(out double budget, out double used, out double elsewhere) == 0 || budget < 500) return;
            if (!inMatch)
            {
                if (_wasInMatch && _lowered > 0 && used < budget * 0.6)
                {
                    QualitySettings.globalTextureMipmapLimit = Mathf.Max(0, QualitySettings.globalTextureMipmapLimit - _lowered);
                    _lowered = 0;
                    Debug.Log("[LR2] Graphics memory: full textures again");
                }
                _wasInMatch = false; _over = 0; _leastElsewhere = double.MaxValue;
                return;
            }
            _wasInMatch = true;
            _leastElsewhere = System.Math.Min(_leastElsewhere, elsewhere);
            // over the grant, or pushed out: what had a place on the card suddenly lies in the main memory
            _over = used > budget * 0.98 || elsewhere > _leastElsewhere + 700 ? _over + 1 : 0;
            if (_over < 4 || _lowered >= 2) return;
            _over = -20;    // seconds, until the smaller textures are in
            _leastElsewhere = double.MaxValue;
            _lowered++;
            QualitySettings.globalTextureMipmapLimit++;
            Debug.LogWarning(System.FormattableString.Invariant($"[LR2] Graphics memory: {used:0} of {budget:0} MB in use, {elsewhere:0} MB outside the card; textures go to half size (step {_lowered}). Closing other programs helps."));
        }

        private IEnumerator Start()
        {
            RenderPipeline done = null;
            var wait = new WaitForSecondsRealtime(1f);
            while (true)
            {
                var now = RenderPipelineManager.currentPipeline;
                if (now != null && !ReferenceEquals(now, done))
                {
                    done = now;
                    if (now is HDRenderPipeline hdrp) ReleasePathTracing(hdrp);
                }
                Guard();
                yield return wait;
            }
        }

        private static void ReleasePathTracing(HDRenderPipeline hdrp)
        {
            long bytes = 0;
            foreach (string name in PathTracingPictures)
            {
                var field = typeof(HDRenderPipeline).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                if (!(field?.GetValue(hdrp) is RTHandle handle) || handle.rt == null) continue;
                bytes += Profiler.GetRuntimeMemorySizeLong(handle.rt);
                handle.Release();   // HDRP releases it again when the pipeline ends, which does nothing then
            }
            if (bytes > 0) Debug.Log($"[LR2] Graphics memory: {bytes / 1048576} MB of unused path tracing pictures released");
        }
    }
}

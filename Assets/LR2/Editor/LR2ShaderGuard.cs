using System.Collections.Generic;
using System.Linq;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B263: a player build may not contain an empty shader of this project. Build steps (Unity's and HDRP's) drop shader programs
    /// they think nobody needs. When they drop all programs of a pass, the editor still shows the right picture and the built game
    /// shows magenta squares. The guard counts the programs of every LR2 shader before the first and after the last of these steps;
    /// <see cref="LR2BuildPipeline.BuildWindowsPlayer"/> fails the build when a pass went in with programs and came out with none.
    /// </summary>
    internal static class LR2ShaderGuard
    {
        private static readonly Dictionary<string, int> s_before = new Dictionary<string, int>();
        private static readonly Dictionary<string, int> s_after = new Dictionary<string, int>();

        // Passes for ways of drawing this game does not use (deferred, 2D, headsets, the scene view, decals on meshes). The shaders ported from the
        // asset packs carry them because Shader Graph writes them; URP is right to drop them.
        private static readonly HashSet<string> s_unused = new HashSet<string>
        {
            "GBuffer", "XRMotionVectors", "Universal 2D", "SceneSelectionPass", "ScenePickingPass", "DBufferMesh", "DecalMeshForwardEmissive",
            "DecalScreenSpaceProjector", "DecalScreenSpaceMesh", "DecalGBufferProjector", "DecalGBufferMesh"
        };

        internal static void Begin() { s_before.Clear(); s_after.Clear(); }

        /// <summary>Passes of LR2 shaders that lost every program in this build.</summary>
        internal static List<string> Lost() =>
            s_before.Where(k => k.Value > 0 && (!s_after.TryGetValue(k.Key, out int n) || n == 0)).Select(k => k.Key).OrderBy(k => k).ToList();

        private static bool Ours(Shader s) => s != null && (s.name.StartsWith("LR2/", System.StringComparison.Ordinal) || s.name.StartsWith("Hidden/LR2/", System.StringComparison.Ordinal));

        private static void Count(Dictionary<string, int> into, Shader s, ShaderSnippetData d, int n)
        {
            if (s_unused.Contains(d.passName)) return;
            string key = $"{s.name}, pass {d.passName}, {d.shaderType}";
            into.TryGetValue(key, out int have);
            into[key] = have + n;
        }

        private sealed class Before : IPreprocessShaders
        {
            public int callbackOrder => int.MinValue + 1;
            public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
            {
                if (Ours(shader)) Count(s_before, shader, snippet, data.Count);
            }
        }

        private sealed class After : IPreprocessShaders
        {
            public int callbackOrder => int.MaxValue - 1;
            public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
            {
                if (Ours(shader)) Count(s_after, shader, snippet, data.Count);
            }
        }
    }
}

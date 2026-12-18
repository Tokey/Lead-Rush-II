using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Core
{
    /// <summary>
    /// B264: the baked gun textures are 8K (about 256 MB a gun when fully loaded). They are flagged for mipmap streaming:
    /// the engine loads only the levels a camera needs, so the gun in the player's hands is sharp and the guns of others
    /// cost little. No other texture of the game is flagged; they load as before.
    /// The budget counts all textures, so it is set to what the other textures take plus room for the guns.
    /// </summary>
    public static class LR2TextureStreaming
    {
        /// <summary>Megabytes the streamed textures may take on top of everything else.</summary>
        public const int RoomMb = 1024;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            // -lr2NoTexStreaming: every texture loads whole, as before B264 (to tell a streaming fault from another one)
            if (LR2RunFlags.HasFlag("-lr2NoTexStreaming")) { QualitySettings.streamingMipmapsActive = false; return; }
            QualitySettings.streamingMipmapsActive = true;
            QualitySettings.streamingMipmapsAddAllCameras = true;
            QualitySettings.streamingMipmapsMaxLevelReduction = 4;
            QualitySettings.streamingMipmapsMemoryBudget = 8192f;
            SceneManager.sceneLoaded -= OnScene;
            SceneManager.sceneLoaded += OnScene;
        }

        private static void OnScene(Scene scene, LoadSceneMode mode) => Fit();

        public static void Fit()
        {
            float other = Texture.nonStreamingTextureMemory / (1024f * 1024f);
            QualitySettings.streamingMipmapsMemoryBudget = other + RoomMb;
        }

        /// <summary>One line for logs: what the textures take.</summary>
        public static string Report()
        {
            const float mb = 1024f * 1024f;
            return $"textures: {Texture.currentTextureMemory / mb:0} MB loaded, {Texture.desiredTextureMemory / mb:0} MB wanted, {Texture.nonStreamingTextureMemory / mb:0} MB not streamed, " +
                   $"{Texture.streamingTextureCount} streamed textures, budget {QualitySettings.streamingMipmapsMemoryBudget:0} MB";
        }
    }
}

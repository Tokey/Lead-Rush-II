using UnityEngine;

namespace LR2.World
{
    /// <summary>Places the film stage's camera after everything else has moved. A file of its own on purpose: Unity reads the
    /// execution order only from a class that has its own script, and before the spectator camera (580) the shot's view and field of
    /// view would be written over.</summary>
    [DefaultExecutionOrder(20000)]
    internal sealed class LR2FilmLens : MonoBehaviour
    {
        public LR2FilmStage stage;
        private void LateUpdate() { if (stage != null) stage.Shoot(); }
    }
}

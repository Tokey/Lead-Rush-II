using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B274: takes the turn of <see cref="LR2BodyMotion"/> out of the skeleton again. It has an own place in the order of a frame:
    /// behind all soldiers (-50), so that everybody aims at and from the pose that was drawn, and in front of Kinemation (0), which
    /// reads the rig for its sights and hands.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    [DisallowMultipleComponent]
    public sealed class LR2BodyRest : MonoBehaviour
    {
        public LR2BodyMotion Body { get; set; }
        /// <summary>B354: the legs. They are posed before the body, so they are taken out after it.</summary>
        public LR2Legs Legs { get; set; }
        /// <summary>Falls and landings, posed between the legs and the body.</summary>
        public LR2Falls Falls { get; set; }
        /// <summary>The upper body of a slide, posed after the falls.</summary>
        public LR2SlidePose Slide { get; set; }

        private void Update()
        {
            if (Body != null) Body.PutBack();
            if (Slide != null) Slide.PutBack();
            if (Falls != null) Falls.PutBack();
            if (Legs != null) Legs.PutBack();
        }
    }
}

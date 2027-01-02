using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>Runs the ripples and the foam downstream.</summary>
    public sealed class JungleLandFlow : MonoBehaviour
    {
        public Material water, foam;
        private Material _far;
        private void Start() => _far = JungleLandMaterials.FarWater;
        private static readonly int Map = Shader.PropertyToID("_BaseColorMap");

        private void Update()
        {
            float t = Time.time;
            if (water != null) water.SetTextureOffset(Map, new Vector2(Mathf.Sin(t * 0.23f) * 0.02f, Mathf.Repeat(t * 0.09f, 1f)));
            if (_far != null) _far.SetTextureOffset(Map, new Vector2(Mathf.Sin(t * 0.17f) * 0.03f, Mathf.Repeat(t * 0.09f, 1f)));
            if (foam != null) foam.SetTextureOffset(Map, new Vector2(0f, Mathf.Repeat(t * 0.22f, 1f)));
        }
    }
}

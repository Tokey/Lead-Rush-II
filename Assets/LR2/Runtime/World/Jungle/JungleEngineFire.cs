using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Jungle
{
    /// <summary>Saved MonoBehaviour matching its filename: burning nacelle fire & smoke column via LR2FireKit & LR2SmokeColumns.</summary>
    public sealed class JungleEngineFire : MonoBehaviour
    {
        public Vector3 at;
        private LR2FireShow _show;

        private void Start()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (LR2FireKit.Ready())
            {
                _show = new LR2FireShow(transform, 4310);
                Vector3 local = transform.InverseTransformPoint(at);
                _show.Tall(local, 1.8f, 1.1f, 0.85f, true, 0);
                _show.Lamp(local + Vector3.up * 0.9f, 1.2f, 22000f, 14f, false);
                _show.Build(new Bounds(local + Vector3.up * 1.5f, new Vector3(6f, 6f, 6f)), new Bounds(local + Vector3.up * 6f, new Vector3(14f, 16f, 14f)), 160f, false);
            }
            if (LR2SmokeColumns.Enabled)
                LR2SmokeColumns.Add(transform, at + Vector3.up * 0.6f, 26f, false, 0.80f, 0.85f, 4311);
        }

        private void Update()
        {
            if (_show != null) _show.Tick();
        }

        private void OnDestroy()
        {
            if (_show != null) _show.Drop();
        }
    }
}

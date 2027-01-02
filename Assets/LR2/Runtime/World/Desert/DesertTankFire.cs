using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Desert
{
    /// <summary>Saved MonoBehaviour matching its filename: burning oil tank fire &amp; tall black smoke plume.</summary>
    public sealed class DesertTankFire : MonoBehaviour
    {
        public Vector3 at;
        private LR2FireShow _show;

        private void Start()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (LR2FireKit.Ready())
            {
                _show = new LR2FireShow(transform, 4320);
                Vector3 local = transform.InverseTransformPoint(at);
                _show.Tall(local, 3.2f, 2.2f, 1.0f, true, 0);
                _show.Lamp(local + Vector3.up * 1.4f, 2.0f, 48000f, 22f, false);
                _show.Build(new Bounds(local + Vector3.up * 2f, new Vector3(8f, 9f, 8f)), new Bounds(local + Vector3.up * 10f, new Vector3(20f, 24f, 20f)), 260f, false);
            }
            if (LR2SmokeColumns.Enabled)
                LR2SmokeColumns.Add(transform, at + Vector3.up * 0.8f, 46f, false, 0.94f, 1.0f, 4321);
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

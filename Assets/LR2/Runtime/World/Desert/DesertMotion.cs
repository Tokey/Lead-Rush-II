using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// Saved MonoBehaviour matching its filename: animates nodding-donkey pumpjack walking beams, wind-driven billowing of
    /// market street cloth roofs (stronger during sandstorm), and the radio mast red aviation beacon pulse. Zero allocations.
    /// </summary>
    public sealed class DesertMotion : MonoBehaviour
    {
        public static Light BeaconLight;
        public Transform[] beams;
        public Transform[] cloths;
        private Quaternion[] _clothBase;

        private void Awake()
        {
            if (beams == null || beams.Length == 0) beams = DesertOilField.PumpBeams.ToArray();
            if (cloths == null || cloths.Length == 0) cloths = DesertTown.MarketCloths.ToArray();
            if (cloths != null)
            {
                _clothBase = new Quaternion[cloths.Length];
                for (int i = 0; i < cloths.Length; i++)
                    if (cloths[i] != null) _clothBase[i] = cloths[i].localRotation;
            }
        }

        private void Update()
        {
            float t = Time.time;
            if (beams != null)
            {
                for (int i = 0; i < beams.Length; i++)
                    if (beams[i] != null)
                    {
                        float pitch = Mathf.Sin(t * 0.85f + i * 2.1f) * 14f;
                        Vector3 e = beams[i].localEulerAngles;
                        beams[i].localRotation = Quaternion.Euler(pitch, e.y, 0f);
                    }
            }

            float wind = Mathf.Max(WeatherSystem.Wind, DesertSandstorm.WindBoost);
            if (cloths != null && _clothBase != null)
            {
                float amp = 1.5f + wind * 7.5f;
                for (int i = 0; i < cloths.Length; i++)
                    if (cloths[i] != null)
                    {
                        float flutter = Mathf.Sin(t * (2.6f + wind * 4.5f) + i * 1.4f) * amp;
                        cloths[i].localRotation = _clothBase[i] * Quaternion.Euler(flutter, 0f, flutter * 0.45f);
                    }
            }

            if (BeaconLight != null)
            {
                float pulse = Mathf.Repeat(t, 2.2f);
                BeaconLight.intensity = pulse < 0.35f ? 9500f : 400f;
            }
        }
    }
}

using System.Diagnostics;
using UnityEngine;

namespace LR2.FX
{
    public static partial class LR2Blast
    {
        /// <summary>Checks (<c>-lr2BlastPerf</c>): the real time of every frame and the particles in the air, one log line for each 30 frames.</summary>
        private sealed class Gauge : MonoBehaviour
        {
            private readonly Stopwatch _clock = Stopwatch.StartNew();
            private readonly float[] _ms = new float[30];
            private int _n;

            private void Update()
            {
                _ms[_n++] = (float)_clock.Elapsed.TotalMilliseconds;
                _clock.Restart();
                if (_n < _ms.Length) return;
                System.Array.Sort(_ms);
                _n = 0;
                int alive = 0;
                foreach (var ps in GetComponentsInChildren<ParticleSystem>()) alive += ps.particleCount;
                UnityEngine.Debug.Log($"[LR2] BLASTPERF t {Time.time:0.00} median {_ms[15]:0.00} ms, high {_ms[27]:0.00} ms, particles {alive}");
            }
        }
    }
}

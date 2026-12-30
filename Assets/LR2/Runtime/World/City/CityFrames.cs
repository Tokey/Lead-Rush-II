using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary><c>-lr2CityFrames</c>: starts the crane and then the tower in a match that plays on, and logs what the frames cost before, during and after:
    /// middle, 99th of a hundred, the longest and when it was. <c>-lr2CityFramesStill</c>: only the match, for the same time, to compare.</summary>
    internal sealed class CityFrames : MonoBehaviour
    {
        private readonly List<(float t, float ms)> _all = new List<(float, float)>(16384);

        private void Update() => _all.Add((Time.realtimeSinceStartup, Time.unscaledDeltaTime * 1000f));

        private IEnumerator Start()
        {
            while (LR2.Game.MatchManager.Instance == null || LR2.Game.MatchManager.Instance.State != MatchState.Playing) yield return null;
            var host = CityEventHost.Instance;
            bool still = LR2RunFlags.HasFlag("-lr2CityFramesStill");
            yield return new WaitForSeconds(25f);
            _all.Clear();
            yield return new WaitForSeconds(12f);
            Say("before", 0f);
            if (!still) host.Begin(2, 4202, 0f, false);
            yield return new WaitForSeconds(18f);
            Say("crane", 0f);
            float began = Time.realtimeSinceStartup;
            if (!still) host.Tower.Begin(0, 4242, null, false, true);
            foreach (var (name, until) in new[] { ("tower leans", 13.8f), ("tower falls", 22.5f), ("tower lands", 27f), ("dust front", 36f), ("haze", 55f) })
            {
                while (Time.realtimeSinceStartup - began < until) yield return null;
                Say(name, began);
            }
            Debug.Log("[LR2] CITY FRAMES " + LR2DustSim.DescribeCity());
            if (LR2RunFlags.HasFlag("-lr2CityQuit")) Application.Quit(0);
        }

        private void Say(string name, float began)
        {
            if (_all.Count == 0) return;
            float worst = 0f, at = 0f, sum = 0f; int over = 0;
            foreach (var (t, ms) in _all) { sum += ms; if (ms > 33f) over++; if (ms > worst) { worst = ms; at = t - began; } }
            var s = _all.ConvertAll(a => a.ms); s.Sort();
            Debug.Log(System.FormattableString.Invariant($"[LR2] CITY FRAMES {name}: {_all.Count} frames, middle {s[s.Count / 2]:0.0} ms, mean {sum / s.Count:0.0}, 99 of 100 {s[(int)(s.Count * 0.99f)]:0.0}, longest {worst:0.0} at {at:0.0} s, {over} over 33 ms"));
            _all.Clear();
        }
    }
}

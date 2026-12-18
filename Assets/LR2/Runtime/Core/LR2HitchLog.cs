using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B290, part 0.1: which event stands behind a frame that takes too long. On 12-17 (B283) about one frame a second took 20 to
    /// 28 ms in place of 12, in the wait for the animation jobs; the suspects (weapon animators bound anew at a reload, a respawn
    /// that rebuilds its animation graph, a far soldier whose animator is switched on again) all happen at an event, not on a
    /// clock. With <c>-lr2HitchLog</c> (or <c>-lr2HitchLog 18</c> for the limit in ms) those places leave a mark, and every frame
    /// over the limit is logged with the marks of its own frame and of the frame before. Every 10 s a summary line counts the long
    /// frames per cause. Without the flag a mark costs one test of a bool.
    /// </summary>
    public static class LR2HitchLog
    {
        public static readonly bool On = LR2RunFlags.HasFlag("-lr2HitchLog");

        private static readonly StringBuilder s_now = new StringBuilder(256);
        private static string s_before = "";
        private static readonly Dictionary<string, int> s_marked = new Dictionary<string, int>(), s_inLong = new Dictionary<string, int>();
        private static readonly List<string> s_nowList = new List<string>(8);

        /// <summary>Something happened in this frame that may cost time. <paramref name="what"/> must be a constant text.</summary>
        public static void Mark(string what)
        {
            if (!On) return;
            if (!s_nowList.Contains(what)) s_nowList.Add(what);
            if (s_now.Length < 240) s_now.Append(what).Append("; ");
            s_marked.TryGetValue(what, out int n);
            s_marked[what] = n + 1;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!On) return;
            var go = new GameObject("[LR2 Hitch Log]") { hideFlags = HideFlags.DontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Watch>();
        }

        [DefaultExecutionOrder(-32000)]
        private sealed class Watch : MonoBehaviour
        {
            private float _limit, _nextLine, _worst;
            private int _frames, _long, _longMarked, _collections;
            private double _sum;

            private void Awake()
            {
                _limit = Mathf.Clamp(LR2RunFlags.Number("-lr2HitchLog", 18f), 4f, 500f) * 0.001f;
                _collections = GC.CollectionCount(0);
                _nextLine = Time.unscaledTime + 10f;
                Debug.Log(FormattableString.Invariant($"[LR2] HITCH log on: frames over {_limit * 1000f:0.#} ms are listed with what happened in them"));
            }

            // first in the frame: the time that has passed belongs to the frame before, and so do the marks collected until now
            private void Update()
            {
                float took = Time.unscaledDeltaTime;
                int collections = GC.CollectionCount(0);
                if (Time.frameCount > 30)
                {
                    _frames++;
                    _sum += took;
                    if (took > _limit)
                    {
                        _long++;
                        _worst = Mathf.Max(_worst, took);
                        bool gc = collections != _collections;
                        if (s_nowList.Count > 0 || gc) _longMarked++;
                        for (int i = 0; i < s_nowList.Count; i++)
                        {
                            s_inLong.TryGetValue(s_nowList[i], out int n);
                            s_inLong[s_nowList[i]] = n + 1;
                        }
                        Debug.Log(FormattableString.Invariant($"[LR2] HITCH frame {Time.frameCount - 1}: {took * 1000f:0.0} ms at {Time.unscaledTime:0.00} s; in it: {(s_now.Length > 0 ? s_now.ToString() : "nothing marked")}{(gc ? " garbage collection;" : "")} the frame before: {(s_before.Length > 0 ? s_before : "nothing marked")}"));
                    }
                }
                _collections = collections;
                s_before = s_now.Length > 0 ? s_now.ToString() : "";
                s_now.Clear();
                s_nowList.Clear();
                if (Time.unscaledTime >= _nextLine) Line();
            }

            private void Line()
            {
                _nextLine = Time.unscaledTime + 10f;
                if (_frames == 0) return;
                var text = new StringBuilder(256);
                foreach (var pair in s_marked)
                {
                    s_inLong.TryGetValue(pair.Key, out int n);
                    text.Append(pair.Key).Append(' ').Append(n).Append(" of ").Append(pair.Value).Append("; ");
                }
                Debug.Log(FormattableString.Invariant($"[LR2] HITCH summary: {_frames} frames, average {_sum / _frames * 1000.0:0.00} ms, {_long} over {_limit * 1000f:0.#} ms (worst {_worst * 1000f:0.0} ms), {_longMarked} of them with a marked event. Long frames per event, of all its frames: {(text.Length > 0 ? text.ToString() : "no event yet")}"));
            }

            private void OnApplicationQuit() => Line();
        }
    }
}

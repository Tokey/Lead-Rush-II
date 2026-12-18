using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Rendering
{
    /// <summary>
    /// A reflection probe that is photographed while the game runs: when the map has its sky, when the light around it has changed (the sky of the
    /// first pictures is still dark, a storm takes most of the light away), and when somebody asks for it (new quality level).
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(ReflectionProbe)), AddComponentMenu("LR2/Reflection Data")]
    public sealed class LR2ReflectionData : MonoBehaviour
    {
        internal static readonly List<LR2ReflectionData> All = new List<LR2ReflectionData>();

        private ReflectionProbe _probe;
        private int _wait = -1;
        private float _taken = -1f;     // light around it in the last pictures
        private double _next;

        public ReflectionProbe Probe => _probe != null || TryGetComponent(out _probe) ? _probe : null;

        private void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            if (Probe == null) return;
            _probe.mode = ReflectionProbeMode.Realtime;
            _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _taken = -1f;
            RequestRenderNextUpdate();
        }

        private void OnDisable() { All.Remove(this); }

        /// <summary>Takes new pictures two frames from now, when the sky of this frame has reached the ambient light.</summary>
        public void RequestRenderNextUpdate() => _wait = 2;

        private static float Around()
        {
            var sky = RenderSettings.ambientProbe;
            var sun = RenderSettings.sun;
            return 0.2126f * sky[0, 0] + 0.7152f * sky[1, 0] + 0.0722f * sky[2, 0] + (sun != null && sun.isActiveAndEnabled ? 0.05f * sun.intensity : 0f);
        }

        private void LateUpdate()
        {
            if (_wait > 0) { _wait--; return; }
            float around = Around();
            bool changed = Time.timeAsDouble >= _next && Mathf.Abs(around - _taken) > 0.12f * Mathf.Max(_taken, 1f);
            if (_wait < 0 && !changed) return;
            _wait = -1;
            _next = Time.timeAsDouble + 1.0;
            if (Probe == null || !_probe.isActiveAndEnabled) return;
            // later pictures come one side per frame, so that a storm costs no hitch
            _probe.timeSlicingMode = _taken < 0f ? ReflectionProbeTimeSlicingMode.AllFacesAtOnce : ReflectionProbeTimeSlicingMode.IndividualFaces;
            _taken = around;
            _probe.RenderProbe();
        }
    }
}

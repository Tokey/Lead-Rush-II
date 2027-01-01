using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// Grenade cam (user 12-18: "add a grenade killcam too ... grenade killcam should hshow if killed by grenade, and it should follow
    /// the grenade... similarly to the headshot bullet"). A kill by a frag replays from just before the throw in the killer's view;
    /// 0.15 s after the throw the camera leaves the killer and rides behind the grenade (the path it took, recorded by
    /// <see cref="LR2GrenadeTrack"/>), pulls back to a wide shot of the grenade and the victim when it first hits the ground, slows to 0.5x for the last 0.4 s, shows the
    /// blast again (look and sound only) and turns to the victim. Letterboxed like the bullet cam. <c>-lr2NoGrenadeCam</c> off.
    /// </summary>
    public partial class KillcamDirector
    {
        private const float GcAfterThrow = 0.15f, GcLeadIn = 0.6f, GcSlowSpan = 0.4f, GcFlightRate = 1.3f, GcSlowRate = 0.5f, GcAfterRate = 0.4f;
        private static bool? s_grenadeCamOn;
        private static bool GrenadeCamOn => s_grenadeCamOn ??= !LR2RunFlags.HasFlag("-lr2NoGrenadeCam");

        private LR2GrenadeTrack _gcTrack;
        private bool _gcPending, _gcActive, _gcBlastDone, _gcHaveCam;
        private float _gcStartReal, _gcFrom, _gcReal, _gcLandAt, _gcSide;
        private Vector3 _gcCamPos, _gcDir = Vector3.forward;
        private GameObject _gcPuppet;
        private Transform _gcHead;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetGrenadeStatics() => s_grenadeCamOn = null;

        // the replay's own frame times, to find where it lags (user 12-18: "currently the fgame lags there")
        private float _kcBeginMs, _kcSumMs, _kcWorstMs;
        private int _kcFrames, _kcSlow;

        private void KillcamFrameTime()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            if (_kcFrames++ == 0) return;   // the first frame carries the cost of Begin, logged on its own
            _kcSumMs += ms;
            if (ms > _kcWorstMs) _kcWorstMs = ms;
            if (ms > 50f) _kcSlow++;
        }

        private void LogKillcamFrames()
        {
            if (_kcFrames < 2) return;
            Debug.Log(System.FormattableString.Invariant(
                $"[LR2] Killcam frames: {_kcFrames} frames, mean {_kcSumMs / (_kcFrames - 1):0.0} ms, worst {_kcWorstMs:0.0} ms, {_kcSlow} over 50 ms, start {_kcBeginMs:0.0} ms, grenade cam {(_gcTrack != null)}, extras {_extras.Count}") + ReadyReport());
            _kcFrames = 0;
        }

        /// <summary>A kill by a frag whose flight was recorded.</summary>
        private bool GrenadeKill(in KillEvent e, out LR2GrenadeTrack track)
        {
            track = null;
            if (!GrenadeCamOn || e.killer == null || e.type != DamageType.Explosion) return false;
            track = LR2GrenadeTrack.Find(e.killer, Time.time, e.victimPosition);
            return track != null;
        }

        /// <summary>Recorded seconds of the three parts (flight at 1.3x, the last 0.4 s at 0.5x, after the blast at 0.4x).</summary>
        private static float GcRealSeconds(LR2GrenadeTrack tr, float from, float end)
        {
            float slowFrom = Mathf.Max(from, tr.explodeAt - GcSlowSpan);
            float flight = Mathf.Max(0f, slowFrom - from), slow = Mathf.Max(0f, tr.explodeAt - slowFrom), after = Mathf.Max(0f, end - tr.explodeAt);
            return flight / GcFlightRate + slow / GcSlowRate + after / GcAfterRate;
        }

        /// <summary>Extra respawn time for the grenade cam: the lead-in plus the cam, minus the normal replay.</summary>
        private float GrenadeExtra(LR2GrenadeTrack tr)
        {
            float end = Time.time + postKillWindow;
            float start = Mathf.Max(Time.time - 5.2f, Mathf.Min(Time.time - preKillWindow, tr.thrownAt - GcLeadIn));
            float from = Mathf.Max(start, tr.thrownAt + GcAfterThrow);
            float rate = (end - start) / Mathf.Max(0.5f, duration);
            float real = (from - start) / Mathf.Max(0.1f, rate) + GcRealSeconds(tr, from, end);
            return Mathf.Max(0f, real - duration);
        }

        private void SetUpGrenadeCam(in KillEvent e)
        {
            EndGrenadeCam();
            _gcTrack = null;
            if (!GrenadeKill(e, out var tr)) return;
            _gcTrack = tr;
            // the replay starts just before the throw (the history holds 5.5 s)
            _replayStartTime = Mathf.Max(_killTime - 5.2f, Mathf.Min(_replayStartTime, tr.thrownAt - GcLeadIn));
            _gcFrom = Mathf.Max(_replayStartTime, tr.thrownAt + GcAfterThrow);
            _gcPending = true;
            _hsPending = false;
            Debug.Log(System.FormattableString.Invariant(
                $"[LR2] Grenade cam: kill by {e.killer.name}'s frag, thrown {_killTime - tr.thrownAt:0.00} s before the kill, {tr.t.Count} points, replay from {_killTime - _replayStartTime:0.00} s before"));
        }

        /// <summary>Takes over the replay clock once the grenade has left the hand; true while the grenade cam runs.</summary>
        private bool UpdateGrenadeClock(ref float sampleTime)
        {
            if (_gcTrack == null) return false;
            if (_gcPending && sampleTime >= _gcFrom)
            {
                _gcPending = false;
                _gcActive = true;
                _gcBlastDone = _gcHaveCam = false;
                _gcSide = 0f;
                _gcLandAt = Mathf.Min(FirstContact(_gcTrack), _gcTrack.explodeAt - 0.3f);
                _gcStartReal = Time.time;
                _gcReal = GcRealSeconds(_gcTrack, _gcFrom, _replayEndTime);
                _endAt = Time.time + _gcReal + 0.02f;
                _gcHead = FindHead(_puppets && _victimPuppet != null ? _victimPuppet.transform : _victim != null ? _victim.transform : null);
                EnsureGrenadePuppet();
                // the camera leaves the killer's eyes: the head the first-person view hid is shown again on the copy
                if (_killerPuppet != null)
                    foreach (var r in _killerPuppet.GetComponentsInChildren<Renderer>(true))
                        if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            if (!_gcActive) return false;
            float real = Time.time - _gcStartReal;
            float slowFrom = Mathf.Max(_gcFrom, _gcTrack.explodeAt - GcSlowSpan);
            float flightReal = (slowFrom - _gcFrom) / GcFlightRate, slowReal = (_gcTrack.explodeAt - slowFrom) / GcSlowRate;
            if (real < flightReal) sampleTime = _gcFrom + real * GcFlightRate;
            else if (real < flightReal + slowReal) sampleTime = slowFrom + (real - flightReal) * GcSlowRate;
            else sampleTime = _gcTrack.explodeAt + (real - flightReal - slowReal) * GcAfterRate;
            sampleTime = Mathf.Min(sampleTime, _replayEndTime);
            return true;
        }

        private void ApplyGrenadeCam(Camera cam, float sampleTime)
        {
            if (cam == null || _gcTrack == null) return;
            var tr = _gcTrack;
            bool blown = sampleTime >= tr.explodeAt;
            tr.Sample(sampleTime, out var g, out var rot);
            if (_gcPuppet != null)
            {
                _gcPuppet.SetActive(!blown);
                if (!blown) _gcPuppet.transform.SetPositionAndRotation(g, rot);
            }
            Vector3 v = tr.Velocity(sampleTime);
            float speed = v.magnitude;
            Vector3 flat = new Vector3(v.x, 0f, v.z);
            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            if (flat.sqrMagnitude > 0.25f) _gcDir = Vector3.Slerp(_gcDir, flat.normalized, 1f - Mathf.Exp(-8f * dt));
            Vector3 d = _gcDir;
            Vector3 side = Vector3.Cross(Vector3.up, d).normalized;
            Vector3 V = _gcHead != null ? _gcHead.position : (_victim != null ? _victim.transform.position + Vector3.up * 1.4f : g + d * 4f);

            // 1) in flight: close behind and a little above the grenade, looking along its way with the victim in the frame
            // 12-25: closer than it was (1.25 m, 0.5 m up): the grenade was a dark speck in the picture
            Vector3 chasePos = g - d * 0.72f + Vector3.up * 0.26f + side * 0.14f;
            Vector3 ahead = g + (speed > 0.5f ? v / speed : d) * 1.6f;
            Vector3 chaseLook = Vector3.Lerp(ahead, V, 0.35f);

            // 2) from the first time it hits the ground: a wide shot that holds the grenade and the victim, (user 12-18 18:2x: "the
            //    grenade should also keep the player in view, so zoom out and do a slomo rotate as it is exploding, zoom out a bit
            //    before the explosion, maybe when it hits the ground"); 3) from just before the blast it goes slowly round them
            Vector3 G = blown ? tr.blastPos : g;
            Vector3 gv = V - G;
            gv.y = 0f;
            float s = gv.magnitude;
            Vector3 axis = s > 0.3f ? gv / s : d;
            if (_gcSide == 0f && sampleTime >= _gcLandAt) _gcSide = PickGrenadeCamSide(G, V, axis);
            float sign = _gcSide == 0f ? 1f : _gcSide;
            Vector3 mid = Vector3.Lerp(G, V, 0.5f);
            mid.y = Mathf.Lerp(G.y, V.y, 0.4f);
            float dist = Mathf.Clamp(2.8f + s * 0.75f, 3.4f, 12f);
            float turn = Smooth01(Mathf.InverseLerp(tr.explodeAt - 0.3f, Mathf.Max(tr.explodeAt + 0.1f, _replayEndTime), sampleTime)) * 70f;
            Vector3 wideDir = Quaternion.AngleAxis(turn * sign, Vector3.up) * (Vector3.Cross(Vector3.up, axis) * sign * 0.85f - axis * 0.55f).normalized;
            Vector3 widePos = mid + wideDir * dist + Vector3.up * (1.2f + dist * 0.2f);
            Vector3 wideLook = mid + Vector3.up * 0.25f;
            float w = Smooth01((sampleTime - _gcLandAt) / 0.45f);

            Vector3 pos = Vector3.Lerp(chasePos, widePos, w);
            Vector3 look = Vector3.Lerp(chaseLook, wideLook, w);
            float fov = Mathf.Lerp(58f, 54f, w);
            if (blown && !_gcBlastDone)
            {
                _gcBlastDone = true;
                LR2Grenade.ReplayBlast(tr.blastPos);
            }

            // never inside a wall: from the subject out to the wanted place
            Vector3 from = Vector3.Lerp(G + Vector3.up * 0.2f, mid + Vector3.up * 0.25f, w);
            if (Physics.Linecast(from, pos, out var block, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                pos = block.point + (from - block.point).normalized * 0.2f;
            _gcCamPos = _gcHaveCam ? Vector3.Lerp(_gcCamPos, pos, 1f - Mathf.Exp(-10f * dt)) : pos;
            _gcHaveCam = true;

            Vector3 shake = Vector3.zero;
            if (blown)
            {
                float since = sampleTime - tr.explodeAt;
                float amp = 0.06f * Mathf.Exp(-since * 5f);
                shake = new Vector3(Mathf.PerlinNoise(Time.time * 30f, 0.3f) - 0.5f, Mathf.PerlinNoise(2.7f, Time.time * 30f) - 0.5f, 0f) * 2f * amp;
            }
            Vector3 camPos = _gcCamPos + side * shake.x + Vector3.up * shake.y;
            Vector3 fwd = look - camPos;
            if (fwd.sqrMagnitude < 1e-6f) fwd = d;
            cam.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(fwd, Vector3.up));
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
        }

        /// <summary>The side of the grenade-victim line the wide shot stands on: the one with no wall in the way along the turn.</summary>
        private float PickGrenadeCamSide(Vector3 G, Vector3 V, Vector3 axis)
        {
            Vector3 mid = Vector3.Lerp(G, V, 0.5f) + Vector3.up * 0.25f;
            float dist = Mathf.Clamp(2.8f + Vector3.Distance(new Vector3(G.x, 0f, G.z), new Vector3(V.x, 0f, V.z)) * 0.75f, 3.4f, 12f);
            float preferred = Vector3.Dot(_gcCamPos - mid, Vector3.Cross(Vector3.up, axis)) >= 0f ? 1f : -1f;
            float best = preferred;
            int bestClear = -1;
            foreach (float sg in new[] { preferred, -preferred })
            {
                int clear = 0;
                foreach (float turn in new[] { 0f, 35f, 70f })
                {
                    Vector3 dir = Quaternion.AngleAxis(turn * sg, Vector3.up) * (Vector3.Cross(Vector3.up, axis) * sg * 0.85f - axis * 0.55f).normalized;
                    Vector3 p = mid + dir * dist + Vector3.up * (1.2f + dist * 0.2f);
                    if (!Physics.Linecast(mid, p, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) clear++;
                }
                if (clear > bestClear) { bestClear = clear; best = sg; }
            }
            return best;
        }

        /// <summary>When the grenade first hits something after the throw: a jump in its speed that gravity cannot make.</summary>
        private static float FirstContact(LR2GrenadeTrack tr)
        {
            var g = new Vector3(0f, -LR2.Core.LR2World.Gravity, 0f);
            for (int i = 2; i < tr.t.Count; i++)
            {
                float d1 = tr.t[i - 1] - tr.t[i - 2], d2 = tr.t[i] - tr.t[i - 1];
                if (d1 < 1e-4f || d2 < 1e-4f || tr.t[i] < tr.thrownAt + 0.1f) continue;
                Vector3 v1 = (tr.p[i - 1] - tr.p[i - 2]) / d1, v2 = (tr.p[i] - tr.p[i - 1]) / d2;
                if (((v2 - v1) / (0.5f * (d1 + d2)) - g).magnitude > 40f) return tr.t[i - 1];
            }
            return tr.explodeAt - 0.7f;
        }

        /// <summary>A copy of the grenade with only its looks: made under an inactive parent so none of its scripts wake.</summary>
        private void EnsureGrenadePuppet()
        {
            if (_gcPuppet != null) return;
            var holder = new GameObject("[Killcam Grenade]");
            holder.SetActive(false);
            GameObject copy;
            if (_gcTrack != null && _gcTrack.prefab != null) copy = Instantiate(_gcTrack.prefab, holder.transform);
            else
            {
                copy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                copy.transform.SetParent(holder.transform, false);
                copy.transform.localScale = new Vector3(0.065f, 0.05f, 0.065f);
            }
            foreach (var c in copy.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform || c is MeshFilter || c is Renderer) continue;
                if (c is Rigidbody) continue;   // after the colliders and joints that need it
                DestroyImmediate(c);
            }
            foreach (var rb in copy.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            copy.transform.SetParent(null, false);
            copy.name = "[Killcam Grenade]";
            Destroy(holder);
            _gcPuppet = copy;
            _gcPuppet.SetActive(false);
        }

        private void EndGrenadeCam()
        {
            _gcActive = _gcPending = false;
            _gcTrack = null;
            if (_gcPuppet != null) { Destroy(_gcPuppet); _gcPuppet = null; }
        }
    }
}

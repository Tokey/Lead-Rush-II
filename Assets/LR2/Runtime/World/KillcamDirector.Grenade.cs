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
    /// <see cref="LR2GrenadeTrack"/>), settles beside it where it rolls to a stop, slows to 0.6x for the last half second, shows the
    /// blast again (look and sound only) and turns to the victim. Letterboxed like the bullet cam. <c>-lr2NoGrenadeCam</c> off.
    /// </summary>
    public partial class KillcamDirector
    {
        private const float GcAfterThrow = 0.15f, GcLeadIn = 0.6f, GcSlowSpan = 0.5f, GcFlightRate = 1.5f, GcSlowRate = 0.6f, GcAfterRate = 0.6f;
        private static bool? s_grenadeCamOn;
        private static bool GrenadeCamOn => s_grenadeCamOn ??= !LR2RunFlags.HasFlag("-lr2NoGrenadeCam");

        private LR2GrenadeTrack _gcTrack;
        private bool _gcPending, _gcActive, _gcBlastDone, _gcHaveCam;
        private float _gcStartReal, _gcFrom, _gcReal, _gcRestW, _gcOrbit;
        private Vector3 _gcCamPos, _gcDir = Vector3.forward, _gcBlastCam;
        private GameObject _gcPuppet;
        private Transform _gcHead;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetGrenadeStatics() => s_grenadeCamOn = null;

        /// <summary>A kill by a frag whose flight was recorded.</summary>
        private bool GrenadeKill(in KillEvent e, out LR2GrenadeTrack track)
        {
            track = null;
            if (!GrenadeCamOn || e.killer == null || e.type != DamageType.Explosion) return false;
            track = LR2GrenadeTrack.Find(e.killer, Time.time, e.victimPosition);
            return track != null;
        }

        /// <summary>Recorded seconds of the three parts (flight at 1.5x, the last half second at 0.6x, after the blast at 0.6x).</summary>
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
                _gcRestW = 0f;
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
            if (flat.sqrMagnitude > 0.25f) _gcDir = Vector3.Slerp(_gcDir, flat.normalized, 1f - Mathf.Exp(-8f * Time.deltaTime));
            Vector3 d = _gcDir;
            Vector3 side = Vector3.Cross(Vector3.up, d).normalized;
            float dt = Mathf.Max(0.0001f, Time.deltaTime);

            // in flight: close behind and a little above; once it rolls to a stop: beside it, going round slowly
            _gcRestW = Mathf.MoveTowards(_gcRestW, speed < 1.8f ? 1f : 0f, dt * 1.6f);
            float rest = _gcRestW * _gcRestW * (3f - 2f * _gcRestW);
            _gcOrbit += dt * 14f * rest;
            Vector3 chasePos = g - d * 1.25f + Vector3.up * 0.5f + side * 0.22f;
            Vector3 chaseLook = g + (speed > 0.5f ? v / speed : d) * 1.6f;
            Vector3 around = Quaternion.AngleAxis(35f + _gcOrbit, Vector3.up) * (-d);
            Vector3 restPos = g + around * 2.1f + Vector3.up * 1.0f;
            Vector3 victimAt = _gcHead != null ? _gcHead.position : (_victim != null ? _victim.transform.position + Vector3.up * 1.4f : g);
            float nearBlast = Mathf.Clamp01(1f - (tr.explodeAt - sampleTime) / 0.6f);
            Vector3 restLook = Vector3.Lerp(g + Vector3.up * 0.15f, Vector3.Lerp(g, victimAt, 0.35f), nearBlast * 0.6f);
            Vector3 pos = Vector3.Lerp(chasePos, restPos, rest);
            Vector3 look = Vector3.Lerp(chaseLook, restLook, rest);
            float fov = Mathf.Lerp(58f, 50f, rest);

            if (blown)
            {
                // the blast: back off and up, and turn from the fireball to the victim
                if (!_gcBlastDone)
                {
                    _gcBlastDone = true;
                    _gcBlastCam = _gcHaveCam ? _gcCamPos : pos;
                    LR2Grenade.ReplayBlast(tr.blastPos);
                }
                float k = Mathf.Clamp01((sampleTime - tr.explodeAt) / 0.5f);
                float ks = k * k * (3f - 2f * k);
                Vector3 away = _gcBlastCam - tr.blastPos;
                away.y = 0f;
                away = away.sqrMagnitude > 1e-4f ? away.normalized : -d;
                pos = _gcBlastCam + away * (1.8f * ks) + Vector3.up * (0.6f * ks);
                look = Vector3.Lerp(tr.blastPos + Vector3.up * 0.6f, victimAt, ks * 0.8f);
                fov = Mathf.Lerp(50f, 56f, ks);
            }

            // never inside a wall: from the grenade out to the wanted place
            Vector3 from = (blown ? tr.blastPos : g) + Vector3.up * 0.2f;
            if (Physics.Linecast(from, pos, out var block, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                pos = block.point + block.normal * 0.15f;
            _gcCamPos = _gcHaveCam ? Vector3.Lerp(_gcCamPos, pos, 1f - Mathf.Exp(-14f * dt)) : pos;
            _gcHaveCam = true;

            Vector3 shake = Vector3.zero;
            if (blown)
            {
                float since = sampleTime - tr.explodeAt;
                float amp = 0.05f * Mathf.Exp(-since * 6f);
                shake = new Vector3(Mathf.PerlinNoise(Time.time * 38f, 0.3f) - 0.5f, Mathf.PerlinNoise(2.7f, Time.time * 38f) - 0.5f, 0f) * 2f * amp;
            }
            Vector3 camPos = _gcCamPos + side * shake.x + Vector3.up * shake.y;
            Vector3 fwd = look - camPos;
            if (fwd.sqrMagnitude < 1e-6f) fwd = d;
            cam.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(fwd, Vector3.up));
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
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

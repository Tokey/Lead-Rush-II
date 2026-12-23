using LR2.Audio;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>12-23: the soft flashes after the bolt on the large thing of a map (<see cref="LR2LevoFlicker"/> says when). They come from the
    /// side where the storm stands, behind the thing: the cloud there lights up, and the bolt's own lamp shines from there on the place of the
    /// fall, with 25 to 45 % of the bolt's light. The sun and the sky get their share as with every flash (<see cref="Flash"/>).</summary>
    internal sealed partial class LR2StormFx
    {
        // what the bolt's lamp gives the ground under it, in lux: 3.2e8 candela from about 65 m
        private const float BoltLux = 7.6e4f;
        private const float BoltAngle = 150f, BoltInner = 120f;

        private readonly Transform[] _softT = new Transform[2];
        private readonly Material[] _softM = new Material[2];
        private readonly Renderer[] _softR = new Renderer[2];
        private bool _softLamp;

        /// <summary>The lamp of the bolt and of these flashes, for what HDRP does not light by itself (dust).</summary>
        internal static Light Lamp { get; private set; }

        private void BuildFlicker(Shader shader)
        {
            Lamp = _light;
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Soft Flash " + i);
                go.transform.SetParent(_root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = _quad;
                var r = go.AddComponent<MeshRenderer>();
                _softM[i] = Additive(shader, _glowTex, 2901);
                r.sharedMaterial = _softM[i];
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.enabled = false;
                _softT[i] = go.transform;
                _softR[i] = r;
            }
        }

        private void BoltLamp()
        {
            _softLamp = false;
            _light.spotAngle = BoltAngle;
            _light.innerSpotAngle = BoltInner;
        }

        private float DrawFlicker(Camera cam)
        {
            float k = LR2LevoFlicker.Now(out int which);
            if (_soft) k *= 0.5f;
            int heard = LR2LevoFlicker.Thunders();
            if (heard >= 0) SoftThunder(LR2LevoFlicker.All[heard], heard);
            bool on = k > 0.004f && cam != null;
            for (int i = 0; i < 2; i++) if (_softR[i].enabled != on) _softR[i].enabled = on;
            if (!on)
            {
                if (_softLamp) { _softLamp = false; if (!_boltOn) _light.enabled = false; }
                return 0f;
            }
            var f = LR2LevoFlicker.All[which];
            Vector3 eye = cam.transform.position, storm = Quaternion.Euler(0f, f.turn, 0f) * LR2LevoFlicker.Storm, to = storm - eye;
            to.y = 0f;
            to.Normalize();
            float d = Mathf.Min(cam.farClipPlane * 0.8f, 1400f);
            for (int i = 0; i < 2; i++)
            {
                // a wide one low behind the thing and a smaller one in it
                float high = i == 0 ? 0.30f : 0.42f, wide = i == 0 ? 0.46f : 0.22f;
                Vector3 dir = (Quaternion.Euler(0f, i == 0 ? 0f : LR2ShellMesh.Rnd(which, 3, 41) * 18f - 9f, 0f) * to + Vector3.up * high).normalized;
                _softT[i].position = eye + dir * d;
                _softT[i].rotation = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(0f, 0f, LR2ShellMesh.Rnd(which, i, 43) * 40f - 20f + (which % 2) * 180f);
                float w = 2f * d * wide;
                _softT[i].localScale = new Vector3(w * 1.55f, w, 1f);
                _softM[i].SetFloat("_Intensity", (i == 0 ? 1.7f : 2.6f) * k * _glowGain);
            }
            if (!_boltOn)
            {
                // from high up on the storm's side: what stands before it is dark against it, the dust lets it through
                Vector3 flat = storm.normalized, lamp = LR2LevoFlicker.Lands + flat * 85f + Vector3.up * 80f, at = LR2LevoFlicker.Lands + Vector3.up * 3f;
                _light.transform.SetPositionAndRotation(lamp, Quaternion.LookRotation(at - lamp, Vector3.up));
                _light.spotAngle = 74f;
                _light.innerSpotAngle = 58f;
                _light.intensity = BoltLux * (at - lamp).sqrMagnitude * k * _lightGain;
                _light.enabled = true;
                _softLamp = true;
            }
            return k;
        }

        /// <summary>Later, softer and duller than the crack of the bolt: this one stayed in the cloud, one or two kilometres off.</summary>
        private void SoftThunder(in LR2LevoFlicker.Flash f, int n)
        {
            var clips = _weather.thunderClips;
            if (clips == null || clips.Length == 0) return;
            var clip = clips[n % clips.Length];
            if (clip == null) return;
            Vector3 l = LR2Audio.ListenerPosition, to = Quaternion.Euler(0f, f.turn, 0f) * LR2LevoFlicker.Storm.normalized;
            float far = Mathf.InverseLerp(1000f, 2300f, f.metres);
            var src = LR2Audio.PlayClip(clip, l + to * 60f + Vector3.up * 30f, Mathf.Lerp(0.5f, 0.32f, far) * (0.6f + f.strength), Mathf.Lerp(0.92f, 0.74f, far), 30f, 400f, 0.6f,
                AudioCategory.Weapons, 40, f.metres / SoundSpeed);
            LR2Audio.LimitCutoff(src, Mathf.Lerp(3400f, 1500f, far));
        }
    }
}

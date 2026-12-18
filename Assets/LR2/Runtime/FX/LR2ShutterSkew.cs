using System;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>
    /// B290 (user 12-18: "body cam skew, implement it, let me see it too"): the rolling shutter of a body camera. Its sensor reads
    /// the rows of a picture one after the other, top first, within <see cref="Readout"/> seconds. While the camera turns, each
    /// row sees the world a little later than the one above it:
    /// <list type="bullet">
    /// <item>a turn to a side makes upright things lean (the top goes the way of the turn);</item>
    /// <item>a turn up or down makes the picture a little shorter or taller;</item>
    /// <item>a shaking camera bends upright things into a shallow wave ("jello").</item>
    /// </list>
    /// <para>The view camera is not touched: the finished picture is read once more at shifted places
    /// (<c>Hidden/LR2/ShutterSkew</c>), after everything else, the sight and the upscaler included. The middle of the picture
    /// stays where it is at every size of the effect, so the place the bullets go to does not move on the screen, and the whole
    /// effect fades out while aiming. When nothing turns the pass does not run at all.</para>
    /// <para><see cref="LR2.Characters.CameraShake"/> measures the turn of the picture that is about to be drawn and hands it over
    /// (<see cref="Measure"/>). Off in scripted runs unless <c>-lr2Skew</c>; <c>-lr2NoSkew</c> switches it off everywhere;
    /// <c>-lr2SkewSize 3</c> draws it three times as large (to look at it). It follows the BODYCAM MOTION setting.</para>
    /// </summary>
    [Serializable, VolumeComponentMenu("Post-processing/Custom/LR2 Shutter Skew")]
    public sealed class LR2ShutterSkew : CustomPostProcessVolumeComponent, IPostProcessComponent
    {
        /// <summary>Seconds between the top and the bottom row. Body cameras read a frame in 10 to 30 ms; the low end, because a
        /// player turns far faster than a walking officer.</summary>
        public const float Readout = 0.010f;
        /// <summary>Degrees between the top and the bottom row at most (reached softly).</summary>
        public const float MaxLean = 2.2f;
        private const float MaxBend = 0.45f;      // degrees the bend of a shake reaches at most
        private const float RateSeconds = 0.020f; // the turn is averaged over this long: one frame's jitter of the mouse does not lean the picture
        private const float BendHz = 31f;         // how fast the bend runs through the rows

        private static readonly int SourceId = Shader.PropertyToID("_SourceTexture"), SrcSizeId = Shader.PropertyToID("_SrcSize"),
            SrcScaleId = Shader.PropertyToID("_SrcScale"), SkewId = Shader.PropertyToID("_Skew"), FitId = Shader.PropertyToID("_Fit"),
            TopId = Shader.PropertyToID("_TopIsZero");

        private Material _material;
        private MaterialPropertyBlock _prop;

        // what the picture of this frame gets (set by Measure)
        private static Camera s_camera;
        private static int s_frame = -1, s_measured = -1;
        private static Vector4 s_skew;
        private static float s_fit = 1f;
        // the turn of the view camera
        private static Quaternion s_lastLook;
        private static Camera s_lastCamera;
        private static Vector2 s_rate;            // degrees per second: x to the right, y down
        private static float s_shake, s_phase;
        private static bool? s_enabled;
        private static float s_size = -1f;

        /// <summary>Degrees between the top and the bottom row in the last picture: x lean, y squash; z the bend (checks).</summary>
        public static Vector3 Last { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_camera = s_lastCamera = null;
            s_frame = s_measured = -1;
            s_rate = Vector2.zero;
            s_shake = s_phase = 0f;
            s_enabled = null;
            s_size = -1f;
            Last = Vector3.zero;
        }

        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoSkew") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Skew"));

        private static float Size => s_size >= 0f ? s_size : s_size = Mathf.Clamp(LR2RunFlags.Number("-lr2SkewSize", 1f), 0f, 8f);

        /// <summary>
        /// Called once for the view camera when its picture is about to be drawn, with the camera where it will be drawn from.
        /// <paramref name="aim"/>: 0 from the hip, 1 in the sight. <paramref name="shake"/>: 0..1, how hard the camera is shaken
        /// (a blast, a hit, thunder); a turn of the mouse is no shake.
        /// </summary>
        public static void Measure(Camera cam, float aim, float shake)
        {
            if (cam == null || !Enabled) return;
            int frame = Time.frameCount;
            Quaternion look = cam.transform.rotation;
            float dt = Time.deltaTime;
            if (frame != s_measured)
            {
                // after frames in which this camera was not the view (a killcam, a replay) the old look is no turn of one frame
                bool next = frame - s_measured == 1;
                s_measured = frame;
                if (s_lastCamera == cam && next && dt > 1e-4f)
                {
                    Quaternion d = Quaternion.Inverse(s_lastLook) * look;
                    if (d.w < 0f) d = new Quaternion(-d.x, -d.y, -d.z, -d.w);
                    Vector3 turned = new Vector3(d.x, d.y, d.z) * (2f * Mathf.Rad2Deg);   // degrees about the camera's own axes
                    if (turned.sqrMagnitude > 30f * 30f)
                    {
                        // a cut, a respawn, a new camera place: no turn of the camera
                        s_rate = Vector2.zero;
                        s_shake = 0f;
                    }
                    else
                    {
                        Vector2 now = new Vector2(turned.y, turned.x) / dt;
                        s_rate += (now - s_rate) * (1f - Mathf.Exp(-dt / RateSeconds));
                        s_shake += (Mathf.Clamp01(shake) - s_shake) * (1f - Mathf.Exp(-dt / 0.03f));
                    }
                    s_phase = Mathf.Repeat(s_phase + dt * BendHz * 2f * Mathf.PI, 2f * Mathf.PI);
                }
                else { s_rate = Vector2.zero; s_shake = 0f; }
                s_lastLook = look;
                s_lastCamera = cam;
            }

            float k = Size * Mathf.Clamp(LR2Settings.BodycamMotion, 0f, 1.5f) * (1f - Mathf.Clamp01(aim));
            float Soft(float degrees, float most) => most * (float)Math.Tanh(degrees / most);
            float lean = Soft(s_rate.x * Readout, MaxLean) * k, squash = Soft(s_rate.y * Readout, MaxLean) * k;
            float bend = MaxBend * s_shake * k;
            Last = new Vector3(lean, squash, bend);
            if (Mathf.Abs(lean) < 0.02f && Mathf.Abs(squash) < 0.02f && bend < 0.02f) { s_frame = -1; return; }

            // degrees to shares of the picture: half the width is 1 / m00 in tangent, and a small angle is its tangent
            Matrix4x4 p = cam.projectionMatrix;
            float perWidth = 0.5f * Mathf.Abs(p.m00) * Mathf.Deg2Rad, perHeight = 0.5f * Mathf.Abs(p.m11) * Mathf.Deg2Rad;
            s_skew = new Vector4(lean * perWidth, squash * perHeight, bend * perWidth, s_phase);
            // the top row is shifted by half the lean and all of the bend at most: draw the picture that much larger
            float reach = Mathf.Abs(s_skew.x) + 4f * Mathf.Abs(s_skew.z);
            s_fit = 1f / (1f + Mathf.Max(reach, Mathf.Max(0f, s_skew.y)));
            s_camera = cam;
            s_frame = frame;
        }

        public bool IsActive() => _material != null && Enabled && s_frame == Time.frameCount && s_camera != null;

        public override CustomPostProcessInjectionPoint injectionPoint => CustomPostProcessInjectionPoint.AfterPostProcess;
        public override bool visibleInSceneView => false;

        public override void Setup()
        {
            var shader = Shader.Find("Hidden/LR2/ShutterSkew");
            if (shader != null) _material = CoreUtils.CreateEngineMaterial(shader);
            else Debug.LogWarning("[LR2] Shutter skew: shader Hidden/LR2/ShutterSkew is missing");
            _prop = new MaterialPropertyBlock();
        }

        public override void Render(CommandBuffer cmd, HDCamera camera, RTHandle source, RTHandle destination)
        {
            // only the view camera's picture leans; scope lenses, the menu's cameras and probes keep theirs
            if (_material == null || camera.camera != s_camera || s_frame != Time.frameCount)
            {
                HDUtils.BlitCameraTexture(cmd, source, destination);
                return;
            }
            Vector2Int size = source.rtHandleProperties.currentViewportSize;
            if (size.x < 8 || size.y < 8) size = new Vector2Int(camera.actualWidth, camera.actualHeight);
            _material.SetVector(SrcSizeId, new Vector4(size.x, size.y, 1f / size.x, 1f / size.y));
            _material.SetVector(SrcScaleId, new Vector4((float)size.x / Mathf.Max(1, source.rt.width), (float)size.y / Mathf.Max(1, source.rt.height), 0f, 0f));
            _material.SetVector(SkewId, s_skew);
            _material.SetFloat(FitId, s_fit);
            _material.SetFloat(TopId, SystemInfo.graphicsUVStartsAtTop ? 1f : 0f);
            _material.SetTexture(SourceId, source);
            HDUtils.DrawFullScreen(cmd, _material, destination, _prop, 0);
        }

        public override void Cleanup() => CoreUtils.Destroy(_material);
    }
}

using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>
    /// 12-23 (owner: "a different visual effect for it"): how it looks and sounds to burn a little. For the one who burns: air that shimmers from
    /// below, the light of flames at the lower edge and the sides of the picture, embers that pass (one pass on the picture, Hidden/LR2/BurnView),
    /// glowing spots on sleeves, gloves and trousers with thin smoke that go on for 2.6 s, a low roar. For the others: small flames and smoke on
    /// his clothes for the same time. It is orange and moves, being shot is red and stands; the middle of the picture stays clear.
    /// <para>Costs nothing while nobody burns: no pass, no draw. Off with <c>-lr2NoBurnView</c> (only the picture effect); <c>-lr2BurnView</c>
    /// forces it on for pictures.</para>
    /// </summary>
    public sealed class LR2BurnFx : MonoBehaviour
    {
        private const int Bones = 8, Most = 4;

        public static LR2BurnFx Instance { get; private set; }
        /// <summary>How strong the effect is for the one who looks, 0 to 1 (the sign beside the health bar).</summary>
        public static float Own => Instance != null ? Instance._own : 0f;
        /// <summary>For pictures: 0 to 1 as if the viewer burnt; under 0 = as it is.</summary>
        internal static float Forced = -1f;
        /// <summary>For pictures: with <see cref="Forced"/>, he has just left the fire.</summary>
        internal static bool ForcedOut;
        private static bool ViewOn => s_view ??= !LR2RunFlags.HasFlag("-lr2NoBurnView");
        private static bool? s_view;

        private Material _view, _spots;
        private Mesh _outside, _outsideSmoke, _outsideSparks, _ownSmoke, _ownSparks, _box;
        private CustomPassVolume _volume;
        private RenderTexture _copy;
        private float _own, _flame, _warm, _damp;
        private LR2FireSounds.Loop _roar;

        /// <summary>One who smoulders, with the numbers of his bones for the shaders.</summary>
        private sealed class Body
        {
            public Combatant who;
            public Transform[] at;      // elbow and wrist left and right, chest, hips, knee and ankle left and right
            public readonly Vector4[] bones = new Vector4[Bones];
            public readonly Vector4[] roof = new Vector4[LR2FireShow.MostFires];      // [0].x = 1: he stands under a roof
            public float nextRoof;
            public readonly MaterialPropertyBlock cards = new MaterialPropertyBlock();
            public readonly MaterialPropertyBlock[] spots = { new MaterialPropertyBlock(), new MaterialPropertyBlock(), new MaterialPropertyBlock(), new MaterialPropertyBlock(), new MaterialPropertyBlock() };
        }
        private readonly List<Body> _bodies = new List<Body>();

        private static readonly int IdBones = Shader.PropertyToID("_LR2Bones"), IdPop = Shader.PropertyToID("_LR2Pop"), IdLamp = Shader.PropertyToID("_LR2FireLamp"),
            IdIn = Shader.PropertyToID("_LR2SpotIn"), IdOut = Shader.PropertyToID("_LR2SpotOut"), IdSpot = Shader.PropertyToID("_LR2Spot"),
            IdSource = Shader.PropertyToID("_LR2BurnSource"), IdCopy = Shader.PropertyToID("_LR2BurnCopy"), IdSize = Shader.PropertyToID("_LR2BurnSize"),
            IdBurn = Shader.PropertyToID("_LR2Burn"), IdLow = Shader.PropertyToID("_LowTex");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_forced = null; Instance = null; s_view = null; Forced = -1f; ForcedOut = false; }

        public static void Ensure()
        {
            if (Instance != null || !LR2FireKit.Ready()) return;
            Shader view = Shader.Find("Hidden/LR2/BurnView"), spots = Shader.Find("LR2/BurnSpots");
            if (view == null || spots == null) { Debug.LogWarning("[LR2] Burning: a shader is missing, only the health changes"); return; }
            var go = new GameObject("[LR2 Burn Fx]");
            Instance = go.AddComponent<LR2BurnFx>();
            Instance.Make(view, spots);
        }

        private sealed class Pass : CustomPass
        {
            protected override void Execute(CustomPassContext ctx) { if (Instance != null) Instance.Draw(ctx); }
        }

        private void Make(Shader view, Shader spots)
        {
            _view = new Material(view) { hideFlags = HideFlags.HideAndDontSave };
            _spots = new Material(spots) { hideFlags = HideFlags.HideAndDontSave };
            // before the post effects: the light of the flames is light of the scene, so exposure, glow and an HDR screen treat it like any other
            _volume = gameObject.AddComponent<CustomPassVolume>();
            _volume.isGlobal = true;
            _volume.injectionPoint = CustomPassInjectionPoint.BeforePostProcess;
            _volume.customPasses.Add(new Pass { name = "LR2 burn view", targetColorBuffer = CustomPass.TargetBuffer.None, targetDepthBuffer = CustomPass.TargetBuffer.None, clearFlags = ClearFlag.None });
            _volume.enabled = false;
            Cards();
            LR2FireSounds.Warm();
            _roar = new LR2FireSounds.Loop(transform, Vector3.zero, 1f, 500f, 0f);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var o in new Object[] { _view, _spots, _outside, _outsideSmoke, _outsideSparks, _ownSmoke, _ownSparks, _box }) if (o != null) Destroy(o);
            if (_copy != null) { _copy.Release(); Destroy(_copy); }
        }

        // bones: 0 and 1 the forearms, 2 the chest, 3 the hips, 4 and 5 the shins, 6 and 7 the hands
        private void Cards()
        {
            float R(int i, int k) => LR2FireKit.Rnd(1223, i, k);
            var flames = new LR2FireKit.Cards();
            var smoke = new LR2FireKit.Cards();
            var sparks = new LR2FireKit.Cards();
            var own = new LR2FireKit.Cards();
            var ownSparks = new LR2FireKit.Cards();
            void Lick(int bone, float high, float side, int id)
            {
                float a = R(id, 1) * 6.28f, h = high / LR2FireKit.LowShown;
                flames.Flame(new Vector3(Mathf.Cos(a) * side, -0.05f, Mathf.Sin(a) * side), R(id, 2), 3, LR2FireKit.LowWide * h * 0.42f, LR2FireKit.LowHigh * h, 64f * R(id, 3), 1f, new Vector2(Mathf.Cos(a), Mathf.Sin(a)), bone, 0.7f);
            }
            Lick(4, 0.30f, 0.05f, 1); Lick(5, 0.27f, 0.05f, 2); Lick(4, 0.18f, 0.06f, 3); Lick(5, 0.20f, 0.06f, 4);
            Lick(3, 0.24f, 0.13f, 5); Lick(3, 0.20f, 0.13f, 6); Lick(2, 0.20f, 0.14f, 7); Lick(2, 0.16f, 0.14f, 8); Lick(0, 0.14f, 0.04f, 9); Lick(1, 0.15f, 0.04f, 10);
            foreach (int b in new[] { 2, 3, 4, 5 }) smoke.Stream(Vector3.up * 0.06f, 4, 0.07f, 1.7f, 0.9f, 0.30f, R(b, 5), 1, b);
            for (int i = 0; i < 14; i++) sparks.Spark(Vector3.zero, R(i, 7), 2, 0.12f, Mathf.Lerp(0.5f, 1.3f, R(i, 8)), 0.9f, 0.003f, 2 + i % 4);
            // through his own eyes: threads of smoke from sleeves and gloves, small enough to see past
            foreach (int b in new[] { 0, 1, 6, 7 }) own.Stream(Vector3.up * 0.03f, 4, 0.012f, 1.1f, 0.42f, b < 2 ? 0.16f : 0.10f, R(b, 11), 1, b);
            for (int i = 0; i < 12; i++) ownSparks.Spark(Vector3.zero, R(i, 13), 2, 0.05f, Mathf.Lerp(0.4f, 1.0f, R(i, 14)), 0.7f, 0.0011f, new[] { 0, 1, 6, 7, 4, 5 }[i % 6], 0.8f);
            var anywhere = new Bounds(Vector3.zero, Vector3.one * 4f);
            _outside = flames.Mesh("LR2 burning clothes", anywhere);
            _outsideSmoke = smoke.Mesh("LR2 smoke of clothes", anywhere);
            _outsideSparks = sparks.Mesh("LR2 sparks of clothes", anywhere);
            _ownSmoke = own.Mesh("LR2 smoke of sleeves", anywhere);
            _ownSparks = ownSparks.Mesh("LR2 sparks of sleeves", anywhere);
            var p = new Vector3[8];
            for (int i = 0; i < 8; i++) p[i] = new Vector3((i & 1) - 0.5f, ((i >> 1) & 1) - 0.5f, (i >> 2) - 0.5f);
            _box = new Mesh { name = "LR2 burn box", hideFlags = HideFlags.DontSave, vertices = p, triangles = new[] { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5 } };
        }

        // ------------------------------------------------------------------------------------------------ every frame
        private static bool? s_forced;       // -lr2BurnView, read once

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            bool killcam = KillcamDirector.IsPlaying, two = LR2.Game.SideBySideView.Instance != null;
            var hot = LR2Burning.Hot;
            float heat = 0f, inside = 0f;
            Combatant eye = null;
            if (Forced >= 0f || (s_forced ??= LR2RunFlags.HasFlag("-lr2BurnView"))) { heat = Forced >= 0f ? Forced : 1f; inside = ForcedOut ? 0f : heat; }
            if (killcam)
            {
                // the killcam shows an earlier moment: whoever is looked through stands where the camera is
                float deep = LR2Burning.Depth(LR2ParticleLightSync.ViewPosition - Vector3.up * 1.55f);
                if (deep >= 0f) heat = inside = 0.65f + 0.35f * deep;
            }
            else
                for (int i = 0; i < Combatant.All.Count; i++)
                {
                    var c = Combatant.All[i];
                    if (c == null || !c.TryGetComponent<SoldierController>(out var s) || !s.IsViewedFirstPerson) continue;
                    eye = c;
                    var w = LR2Burning.Of(c);
                    if (w != null) { heat = Mathf.Max(heat, w.heat); if (w.inside) inside = Mathf.Max(inside, w.heat); }
                    break;
                }
            // flames at the edge leave within a second, the rest smoulders on
            _own = two ? 0f : heat;
            _flame = two ? 0f : Mathf.MoveTowards(_flame, inside > 0f ? inside : 0f, dt * (inside > _flame ? 2.6f : 1.25f));
            bool ready = ViewOn && !two && LR2Burning.Near(LR2ParticleLightSync.ViewPosition, 14f);     // a first empty pass, so nothing is made in the fire
            if (ready) _warm = Time.unscaledTime + 1f;
            bool pass = ViewOn && (_flame > 0.003f || ready || Time.unscaledTime < _warm && _copy == null);
            if (_volume.enabled != pass) _volume.enabled = pass;
            _roar.Tick(LR2FireSounds.NearLoop, dt > 0f ? 0.42f * _flame : 0f, 0.95f, false);

            if (ready && _empty > 0) Empty();
            if (hot.Count == 0 && heat <= 0f || killcam) { if (_bodies.Count > 0) _bodies.Clear(); return; }
            LR2FireKit.Tick();
            for (int i = _bodies.Count - 1; i >= 0; i--) if (_bodies[i].who == null || LR2Burning.HeatOf(_bodies[i].who) <= 0f && _bodies[i].who != eye) _bodies.RemoveAt(i);
            if (eye != null && heat > 0.01f) Show(eye, heat, true, two);
            Vector3 view = LR2ParticleLightSync.ViewPosition;
            foreach (var w in hot)
                if (w.body != null && w.body != eye && w.heat > 0.01f && (w.body.transform.position - view).sqrMagnitude < 60f * 60f) Show(w.body, w.heat, false, two);
        }

        private int _empty = 3;

        /// <summary>The first time a fire is near: everything drawn a few times with nothing to see, so that the graphics card has made its programs
        /// before somebody steps into it.</summary>
        private void Empty()
        {
            _empty--;
            LR2FireKit.Tick();
            var block = new MaterialPropertyBlock();
            Vector3 eye = LR2ParticleLightSync.ViewPosition;
            block.SetVectorArray(IdBones, new Vector4[Bones]);
            block.SetVectorArray(LR2FireShow.RoofId, new Vector4[LR2FireShow.MostFires]);
            block.SetVector(IdPop, new Vector4(0f, -50f, 0f, -1f));
            block.SetMatrix(IdIn, Matrix4x4.Translate(-eye));
            block.SetMatrix(IdOut, Matrix4x4.TRS(eye, Quaternion.identity, Vector3.one * 0.01f));
            block.SetVector(IdSpot, new Vector4(0f, 0f, 0.01f, 0.01f));
            var where = new Bounds(eye, Vector3.one * 6f);
            Draw(LR2FireKit.Flames, _outside, block, where);
            Draw(LR2FireKit.Smoke, _outsideSmoke, block, where);
            Draw(LR2FireKit.Sparks, _outsideSparks, block, where);
            Draw(_spots, _box, block, where);
        }

        private Body Find(Combatant c)
        {
            foreach (var b in _bodies) if (b.who == c) return b;
            if (_bodies.Count >= Most) return null;
            var mirror = c.GetComponentInChildren<GenericBoneMirror>();
            if (mirror == null) return null;
            Transform B(HumanBodyBones bone) => mirror.GetVisualBone(bone);
            var n = new Body
            {
                who = c,
                at = new[] { B(HumanBodyBones.LeftLowerArm), B(HumanBodyBones.LeftHand), B(HumanBodyBones.RightLowerArm), B(HumanBodyBones.RightHand), B(HumanBodyBones.Chest) ?? B(HumanBodyBones.Spine), B(HumanBodyBones.Hips),
                    B(HumanBodyBones.LeftLowerLeg), B(HumanBodyBones.LeftFoot), B(HumanBodyBones.RightLowerLeg), B(HumanBodyBones.RightFoot) }
            };
            foreach (var t in n.at) if (t == null) return null;
            _bodies.Add(n);
            return n;
        }

        private void Show(Combatant c, float heat, bool own, bool two)
        {
            var b = Find(c);
            if (b == null) return;
            foreach (var t in b.at) if (t == null) { _bodies.Remove(b); return; }
            Vector3 le = b.at[0].position, lw = b.at[1].position, re = b.at[2].position, rw = b.at[3].position, chest = b.at[4].position, hips = b.at[5].position,
                lk = b.at[6].position, la = b.at[7].position, rk = b.at[8].position, ra = b.at[9].position;
            // clothes stop burning before they stop smoking
            float flame = Mathf.Clamp01(heat * 1.35f - 0.2f);
            Vector4 At(Vector3 p, float k) => new Vector4(p.x, p.y, p.z, k);
            Vector3 lh = lw + (lw - le).normalized * 0.07f, rh = rw + (rw - re).normalized * 0.07f;
            b.bones[0] = At(Vector3.Lerp(le, lw, 0.55f), heat);
            b.bones[1] = At(Vector3.Lerp(re, rw, 0.55f), heat);
            b.bones[2] = At(chest, heat);
            b.bones[3] = At(hips, heat);
            b.bones[4] = At(Vector3.Lerp(lk, la, 0.5f), heat);
            b.bones[5] = At(Vector3.Lerp(rk, ra, 0.5f), heat);
            b.bones[6] = At(lh, heat);
            b.bones[7] = At(rh, heat);
            var where = new Bounds(hips, Vector3.one * 5f);
            // rain: the flames on somebody in the open are smaller, under a roof as ever
            if (Time.unscaledTime >= b.nextRoof)
            {
                b.nextRoof = Time.unscaledTime + 0.5f;
                b.roof[0].x = LR2FireKit.Roofed(hips + Vector3.up * 1.1f) ? 1f : 0f;
            }
            float soak = LR2FireKit.Soak.x * (1f - b.roof[0].x), wet = soak * soak * (3f - 2f * soak);
            if (own) _damp = wet;
            b.cards.SetVectorArray(LR2FireShow.RoofId, b.roof);
            b.cards.SetVectorArray(IdBones, b.bones);
            b.cards.SetVector(IdPop, new Vector4(0f, -50f, 0f, -1f));
            b.cards.SetVector(IdLamp, new Vector4(own ? 0f : 18f * flame * (1f - 0.5f * wet), 0f, 0f, 0f));
            if (own && !two)
            {
                Draw(LR2FireKit.Smoke, _ownSmoke, b.cards, where);
                Draw(LR2FireKit.Sparks, _ownSparks, b.cards, where);
            }
            else
            {
                if (flame > 0.02f)
                {
                    for (int i = 0; i < Bones; i++) b.bones[i].w = flame;
                    b.cards.SetVectorArray(IdBones, b.bones);
                    Draw(LR2FireKit.Flames, _outside, b.cards, where);
                    Draw(LR2FireKit.Sparks, _outsideSparks, b.cards, where);
                }
                var again = b.spots[4];
                for (int i = 0; i < Bones; i++) b.bones[i].w = heat;
                again.SetVectorArray(IdBones, b.bones);
                again.SetVectorArray(LR2FireShow.RoofId, b.roof);
                again.SetVector(IdLamp, new Vector4(18f * flame * (1f - 0.5f * wet), 0f, 0f, 0f));
                Draw(LR2FireKit.Smoke, _outsideSmoke, again, where);
            }
            if (!own && (LR2ParticleLightSync.ViewPosition - hips).sqrMagnitude > 20f * 20f) return;
            Spots(b, 0, le, lh + (lw - le).normalized * 0.08f, 0.085f, heat, 0.13f);
            Spots(b, 1, re, rh + (rw - re).normalized * 0.08f, 0.085f, heat, 0.71f);
            Spots(b, 2, lk, la, 0.115f, heat, 0.37f);
            Spots(b, 3, rk, ra, 0.115f, heat, 0.53f);
        }

        private static void Draw(Material m, Mesh mesh, MaterialPropertyBlock block, Bounds where)
        {
            var rp = new RenderParams(m) { matProps = block, worldBounds = where, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off };
            Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.identity);
        }

        // a box round the limb: its y runs along the bone
        private void Spots(Body b, int k, Vector3 from, Vector3 to, float radius, float heat, float seed)
        {
            Vector3 along = to - from;
            float length = along.magnitude;
            if (length < 0.02f) return;
            // the cross of the box turns with the limb, not with the world
            var bone = b.at[k == 0 ? 0 : k == 1 ? 2 : k == 2 ? 6 : 8];
            Vector3 y = along / length, x = Vector3.Cross(y, Mathf.Abs(Vector3.Dot(bone.forward, y)) < 0.85f ? bone.forward : bone.right).normalized;
            var frame = Matrix4x4.TRS((from + to) * 0.5f, Quaternion.LookRotation(Vector3.Cross(x, y), y), Vector3.one);
            var block = b.spots[k];
            block.SetVectorArray(LR2FireShow.RoofId, b.roof);
            block.SetMatrix(IdIn, frame.inverse);
            block.SetMatrix(IdOut, frame * Matrix4x4.Scale(new Vector3(radius * 2f, length, radius * 2f)));
            block.SetVector(IdSpot, new Vector4(heat, seed, radius, length));
            Draw(_spots, _box, block, new Bounds((from + to) * 0.5f, Vector3.one * (length + 0.4f)));
        }

        // ------------------------------------------------------------------------------------------------ the picture
        private void Draw(CustomPassContext ctx)
        {
            if (_view == null) return;
            var cam = ctx.hdCamera.camera;
            if (cam == null || cam.cameraType != CameraType.Game || cam != Camera.main) return;
            var from = ctx.cameraColorBuffer;
            if (from == null || from.rt == null) return;
            int w = ctx.hdCamera.actualWidth, h = ctx.hdCamera.actualHeight, tw = from.rt.width, th = from.rt.height;
            if (w < 16 || h < 16) return;
            if (_copy == null || _copy.width != tw || _copy.height != th)
            {
                if (_copy != null) { _copy.Release(); Destroy(_copy); }
                _copy = new RenderTexture(tw, th, 0, from.rt.graphicsFormat) { name = "LR2 burn view copy", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, useMipMap = false };
                _copy.Create();
            }
            var cmd = ctx.cmd;
            var full = new Rect(0, 0, w, h);
            cmd.SetGlobalTexture(IdSource, from);
            cmd.SetRenderTarget(_copy);
            // nothing burns yet: a few pixels, so that shader and picture are there when it does
            bool dry = _flame <= 0.003f;
            var some = dry ? new Rect(0, 0, 8, 8) : full;
            cmd.SetViewport(full);
            cmd.EnableScissorRect(some);
            cmd.DrawProcedural(Matrix4x4.identity, _view, 0, MeshTopology.Triangles, 3);
            cmd.SetGlobalTexture(IdCopy, _copy);
            cmd.SetGlobalTexture(IdLow, LR2FireKit.LowPicture);
            cmd.SetGlobalVector(IdSize, new Vector4(w, h, 1f / tw, 1f / th));
            cmd.SetGlobalVector(IdBurn, new Vector4(dry ? 0f : _flame * (1f - 0.3f * _damp), 1f, Mathf.Repeat(LR2FireKit.Now, 1024f), 0f));
            CoreUtils.SetRenderTarget(cmd, from, ClearFlag.None);
            cmd.SetViewport(full);
            cmd.EnableScissorRect(some);
            cmd.DrawProcedural(Matrix4x4.identity, _view, 1, MeshTopology.Triangles, 3);
            cmd.DisableScissorRect();
        }
    }
}

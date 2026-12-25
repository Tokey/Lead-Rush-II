using System;
using System.Collections;
using System.IO;
using System.Text;
using LR2.Characters;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// B354 follow-on, <c>-lr2PairParts slide</c>: the player slides out of a sprint and out of a double tap, into a crouch and a
        /// walk, down a ramp and into a wall, on an empty stage. Pictures from his eye and, in a second pass, from the side (every sixth
        /// frame, <c>-lr2SlideEvery n</c>). <c>slide.tsv</c> has one row a frame; Tools/anim/slide_report.py reads it. Run it with
        /// <c>-lr2BodyAnim</c>, with and without <c>-lr2NoSmoothSlide</c>.
        /// </summary>
        private IEnumerator SlideFilm(Vector3 outside, float outsideYaw)
        {
            var stone = StageMaterial();
            var root = new GameObject("[LR2 slide stage]");
            GameObject Block(string name, Vector3 at, Quaternion turn, Vector3 size, int layer)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = name;
                g.layer = layer;
                g.transform.SetParent(root.transform, false);
                g.transform.SetPositionAndRotation(at, turn);
                g.transform.localScale = size;
                if (stone != null) g.GetComponent<MeshRenderer>().sharedMaterial = stone;
                return g;
            }
            Vector3 feet = outside + Vector3.up * 60f;
            Quaternion ahead = Quaternion.Euler(0f, outsideYaw, 0f);
            Vector3 fwd = ahead * Vector3.forward;
            Block("floor", feet - Vector3.up * 0.5f, ahead, new Vector3(60f, 1f, 60f), 0);
            // a ramp of 15 degrees going down, beside the floor, from a platform 4 m above it
            Vector3 aside = ahead * Vector3.right * 36f, top = feet + aside + Vector3.up * 4f;
            const float Slope = 15f;
            float run = 4f / Mathf.Tan(Slope * Mathf.Deg2Rad);
            Block("platform", top - fwd * 9f - Vector3.up * 0.5f, ahead, new Vector3(6f, 1f, 18f), 0);
            Block("ramp", top + fwd * (run * 0.5f) - Vector3.up * 2f - ahead * Quaternion.Euler(Slope, 0f, 0f) * Vector3.up * 0.25f,
                ahead * Quaternion.Euler(Slope, 0f, 0f), new Vector3(6f, 0.5f, Mathf.Sqrt(run * run + 16f)), 0);
            Block("foot", top + fwd * (run + 6f) - Vector3.up * 4.5f, ahead, new Vector3(6f, 1f, 12f), 0);
            var wall = Block("wall", feet, ahead, new Vector3(6f, 3f, 0.3f), 0);
            wall.SetActive(false);
            feet += Vector3.up * 0.05f;
            top += Vector3.up * 0.05f;
            Physics.SyncTransforms();

            var before = _player.InputSource;
            var puppet = new Puppet();
            int every = Mathf.Max(1, (int)LR2RunFlags.Number("-lr2SlideEvery", 6f));
            var table = new StringBuilder("case\tframe\tstate\tsliding\tspeed\tx\ty\tz\tyaw\tex\tey\tez\troll\tgx\tgy\tgz\tqx\tqy\tqz\tqw\n");
            string doing = "";
            int frame = 0, shot = 0;
            bool side = false;
            _drawer.each = () =>
            {
                if (doing.Length == 0 || side) return;
                var eye = _drawer.view.transform;
                var gun = _player.ActiveFirearm;
                Quaternion inv = Quaternion.Inverse(eye.rotation);
                Vector3 p = _player.transform.position, e = eye.position, g = gun != null ? inv * (gun.transform.position - e) : default;
                Quaternion q = gun != null ? inv * gun.transform.rotation : Quaternion.identity;
                float roll = Mathf.DeltaAngle(0f, eye.eulerAngles.z);
                table.Append(FormattableString.Invariant($"{doing}\t{frame}\t{_player.Movement.State}\t{(_player.Movement.State == SoldierMoveState.Sliding ? 1 : 0)}\t{_player.Movement.Speed:0.000}\t{p.x:0.0000}\t{p.y:0.0000}\t{p.z:0.0000}\t{_player.Yaw:0.00}\t{e.x:0.0000}\t{e.y:0.0000}\t{e.z:0.0000}\t{roll:0.00}\t{g.x:0.0000}\t{g.y:0.0000}\t{g.z:0.0000}\t{q.x:0.00000}\t{q.y:0.00000}\t{q.z:0.00000}\t{q.w:0.00000}\n"));
            };

            // name, where (0 floor, 1 ramp, 2 wall), how the slide is started, what is held after it
            var cases = new (string name, int where, bool tap, bool crouch, bool sprintOn)[]
            {
                ("sprint", 0, false, false, true), ("double_tap", 0, true, false, true), ("to_walk", 0, false, false, false),
                ("to_crouch", 0, false, true, false), ("down_ramp", 1, false, false, true), ("into_wall", 2, false, false, true),
            };
            foreach (bool fromSide in new[] { false, true })
            {
                side = fromSide;
                foreach (var c in cases)
                {
                    doing = "";
                    wall.SetActive(c.where == 2);
                    wall.transform.position = feet + fwd * 8.5f + Vector3.up * 1.5f;
                    Physics.SyncTransforms();
                    Vector3 start = c.where == 1 ? top - fwd * 11f : feet - (c.where == 0 ? fwd * 12f : Vector3.zero);
                    puppet.now = SoldierInput.Empty;
                    puppet.now.absoluteLook = true;
                    puppet.now.aimYaw = outsideYaw;
                    At(start, outsideYaw);
                    _player.InputSource = puppet;
                    yield return Frames(60);
                    // 1.6 s of sprint (on the ramp: until he is at its head), then the slide
                    int slideAt = Mathf.RoundToInt((c.where == 2 ? 0.9f : 1.6f) / Step), end = slideAt + Mathf.RoundToInt(2.2f / Step);
                    for (int f = 0; f < end; f++, frame++)
                    {
                        doing = c.name;
                        puppet.now.absoluteLook = true;
                        puppet.now.aimYaw = outsideYaw;
                        puppet.now.aimPitch = 0f;
                        puppet.now.move = new Vector2(0f, 1f);
                        puppet.now.sprint = f < slideAt + (c.tap ? 0 : 3) ||       // let go in the frame of the crouch key there was no slide at all
                             c.sprintOn && !(c.tap && f < slideAt + 12);
                        if (c.tap)
                        {
                            // tap, let go, press again: the second press is the slide
                            puppet.now.crouchHold = f >= slideAt && f < slideAt + 6 || f >= slideAt + 9 && f < slideAt + 20;
                            if (f == slideAt + 9) puppet.now.slide = true;
                        }
                        else
                        {
                            if (f == slideAt) puppet.now.crouch = true;
                            puppet.now.crouchHold = c.crouch && f > slideAt + 6;
                        }
                        if (f % every == 0 && f >= slideAt - every)
                        {
                            if (side)
                            {
                                Vector3 middle = _player.transform.position + Vector3.up * 0.8f, from = middle + ahead * new Vector3(3.2f, 0.4f, 0f);
                                _drawer.pose = new Pose(from, Quaternion.LookRotation(middle - from));
                            }
                            _drawer.path = Path.Combine(_folder, $"slide_{shot++:000}_{c.name}_{(side ? "side" : "own")}_{f:000}.png");
                        }
                        yield return null;
                        _drawer.pose = null;
                    }
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS slide {c.name} ({(side ? "side" : "own")}): ended {_player.Movement.State}, {_player.Movement.Speed:0.00} m/s, {Vector3.Dot(_player.transform.position - start, fwd):0.00} m from the start"));
                }
            }
            doing = "";
            _drawer.each = null;
            _player.InputSource = before;
            File.WriteAllText(Path.Combine(_folder, "slide.tsv"), table.ToString());
            Debug.Log($"[LR2] PAIR SHOTS slide: {(LR2MoveRules.SmoothSlide ? "smooth" : "old")}, {frame} frames, {shot} pictures");
            UnityEngine.Object.Destroy(root);
            At(outside, outsideYaw);
        }

        /// <summary>A concrete of the map for the blocks of a film's stage, or null.</summary>
        private static Material StageMaterial()
        {
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
                if (r.sharedMaterial != null && r.sharedMaterial.name.IndexOf("Concrete", StringComparison.OrdinalIgnoreCase) >= 0) return r.sharedMaterial;
            return null;
        }
    }
}

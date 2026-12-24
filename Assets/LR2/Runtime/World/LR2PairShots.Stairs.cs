using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// B354 follow-on, <c>-lr2PairParts stairs</c>: the player walks and sprints up and down flights of the loaded map (one of each
        /// slope, at most <c>-lr2StairsMax n</c>), then onto a low crate on an empty stage. Pictures from his eye and, in a second pass,
        /// of the feet from the side (every eighth frame, <c>-lr2StairsEvery n</c>). <c>stairs.tsv</c> has one row a frame;
        /// Tools/anim/stairs_report.py reads it. Run it with <c>-lr2BodyAnim</c>, with and without <c>-lr2NoStairs</c>.
        /// </summary>
        private IEnumerator StairsFilm(Vector3 outside, float outsideYaw)
        {
            var before = _player.InputSource;
            var puppet = new Puppet();
            int every = Mathf.Max(1, (int)LR2RunFlags.Number("-lr2StairsEvery", 8f));
            int max = (int)LR2RunFlags.Number("-lr2StairsMax", 4f);
            var table = new StringBuilder("case\tframe\tstate\tlanded\tslope\tbx\tby\tbz\tdx\tdz\trise\trun\tx\ty\tz\tex\tey\tez\tlx\tly\tlz\trx\try\trz\tltop\trtop\tnailedL\tnailedR\n");
            var animator = _player.Animator;
            var toes = new[] { LR2Bones.Get(animator, HumanBodyBones.LeftToes), LR2Bones.Get(animator, HumanBodyBones.RightToes) };
            string doing = "", flight = "";
            int frame = 0, shot = 0, landed = 0;
            float slope = 0f;
            Vector3 bottom = default, dir = Vector3.forward;
            float rise = 0f, run = 0f;
            bool side = false;
            Action<float> onLanded = _ => landed++;
            _player.Movement.Landed += onLanded;
            _drawer.each = () =>
            {
                if (doing.Length == 0 || side) return;
                Vector3 p = _player.transform.position, e = _drawer.view.transform.position, l = toes[0].position, r = toes[1].position;
                string Top(Vector3 at) => LR2Stairs.TryTread(at, out float top, out _, out _, out _, out _) ? FormattableString.Invariant($"{top:0.0000}") : "nan";
                var legs = _player.Legs;
                table.Append(FormattableString.Invariant($"{doing}\t{frame}\t{_player.Movement.State}\t{landed}\t{slope:0.0}\t{bottom.x:0.0000}\t{bottom.y:0.0000}\t{bottom.z:0.0000}\t{dir.x:0.0000}\t{dir.z:0.0000}\t{rise:0.000}\t{run:0.000}\t{p.x:0.0000}\t{p.y:0.0000}\t{p.z:0.0000}\t{e.x:0.0000}\t{e.y:0.0000}\t{e.z:0.0000}\t{l.x:0.0000}\t{l.y:0.0000}\t{l.z:0.0000}\t{r.x:0.0000}\t{r.y:0.0000}\t{r.z:0.0000}\t{Top(l)}\t{Top(r)}\t{(legs != null && legs.Nailed(0) ? 1 : 0)}\t{(legs != null && legs.Nailed(1) ? 1 : 0)}\n"));
            };

            // one flight of each slope, the steepest first
            var picked = new List<(Vector3 bottom, Vector3 dir, float rise, float run, string name)>();
            int count = LR2Stairs.Count;
            var slopes = new HashSet<int>();
            var order = new List<(float angle, int i)>();
            for (int i = 0; i < count; i++)
                if (LR2Stairs.TryGetFlight(i, out _, out _, out float h, out float len, out _, out _, out _)) order.Add((Mathf.Atan2(h, len), i));
            order.Sort((a, b) => b.angle.CompareTo(a.angle));
            foreach (var (angle, i) in order)
            {
                if (picked.Count >= max || !slopes.Add(Mathf.RoundToInt(angle * Mathf.Rad2Deg / 3f))) continue;
                LR2Stairs.TryGetFlight(i, out var b, out var d, out float h, out float len, out _, out _, out string name);
                picked.Add((b, d, h, len, name));
            }
            Debug.Log($"[LR2] PAIR SHOTS stairs: {count} flights in the map, {picked.Count} walked");

            // a crate of 30 cm on an empty stage, for the eye on a kerb
            var root = new GameObject("[LR2 stairs stage]");
            var stone = StageMaterial();
            Vector3 stage = outside + Vector3.up * 60f;
            Quaternion ahead = Quaternion.Euler(0f, outsideYaw, 0f);
            void Block(Vector3 at, Vector3 size)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.transform.SetParent(root.transform, false);
                g.transform.SetPositionAndRotation(at, ahead);
                g.transform.localScale = size;
                if (stone != null) g.GetComponent<MeshRenderer>().sharedMaterial = stone;
            }
            Block(stage - Vector3.up * 0.5f, new Vector3(20f, 1f, 20f));
            Block(stage + ahead * new Vector3(0f, 0.125f, 3f), new Vector3(4f, 0.25f, 3f));
            Physics.SyncTransforms();

            var runs = new List<(string name, Vector3 start, float yaw, float seconds, bool sprint, int of)>();
            for (int i = 0; i < picked.Count; i++)
            {
                var f = picked[i];
                float yawUp = Mathf.Atan2(f.dir.x, f.dir.z) * Mathf.Rad2Deg;
                Vector3 low = f.bottom - f.dir * 1.2f + Vector3.up * 0.05f, high = f.bottom + f.dir * (f.run + 0.6f) + Vector3.up * (f.rise + 0.05f);
                foreach (bool sprint in new[] { false, true })
                {
                    float seconds = (f.run + 1.6f) / (sprint ? 6.1f : 3.5f), pace = sprint ? 0.2f : 0.15f;
                    runs.Add(($"{f.name}_{i}_up_{(sprint ? "sprint" : "walk")}", low, yawUp, seconds + pace, sprint, i));
                    runs.Add(($"{f.name}_{i}_down_{(sprint ? "sprint" : "walk")}", high, yawUp + 180f, seconds + pace, sprint, i));
                }
            }
            runs.Add(("kerb_walk", stage + Vector3.up * 0.05f - ahead * Vector3.forward * 0.5f, outsideYaw, 1.4f, false, -1));

            foreach (bool fromSide in new[] { false, true })
            {
                side = fromSide;
                foreach (var m in runs)
                {
                    doing = "";
                    if (m.of >= 0)
                    {
                        var f = picked[m.of];
                        bottom = f.bottom; dir = f.dir; rise = f.rise; run = f.run;
                        slope = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
                    }
                    else { bottom = m.start; dir = ahead * Vector3.forward; rise = run = slope = 0f; }
                    puppet.now = SoldierInput.Empty;
                    puppet.now.absoluteLook = true;
                    puppet.now.aimYaw = m.yaw;
                    At(m.start, m.yaw);
                    _player.InputSource = puppet;
                    yield return Frames(60);
                    landed = 0;
                    flight = m.name;
                    int n = Mathf.RoundToInt(m.seconds / Step);
                    for (int f = 0; f < n; f++, frame++)
                    {
                        doing = flight;
                        puppet.now.absoluteLook = true;
                        puppet.now.aimYaw = m.yaw;
                        puppet.now.aimPitch = 0f;
                        puppet.now.move = new Vector2(0f, 1f);
                        puppet.now.sprint = m.sprint;
                        if (f % every == 0)
                        {
                            if (side)
                            {
                                Vector3 at = _player.transform.position + Vector3.up * 0.5f;
                                Vector3 from = at + Quaternion.Euler(0f, m.yaw + 90f, 0f) * Vector3.forward * 2.4f + Vector3.up * 0.2f;
                                _drawer.pose = new Pose(from, Quaternion.LookRotation(at - from));
                            }
                            _drawer.path = Path.Combine(_folder, $"stairs_{shot++:000}_{m.name}_{(side ? "side" : "own")}_{f:000}.png");
                        }
                        yield return null;
                        _drawer.pose = null;
                    }
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS stairs {m.name} ({(side ? "side" : "own")}): {landed} landings, ended {_player.Movement.State} at height {_player.transform.position.y - bottom.y:0.00} of {rise:0.00}"));
                }
            }
            doing = "";
            _drawer.each = null;
            _player.Movement.Landed -= onLanded;
            _player.InputSource = before;
            File.WriteAllText(Path.Combine(_folder, "stairs.tsv"), table.ToString());
            Debug.Log($"[LR2] PAIR SHOTS stairs: {(LR2MoveRules.StairHold ? "new" : "old")}, {frame} frames, {shot} pictures");
            UnityEngine.Object.Destroy(root);
            At(outside, outsideYaw);
        }
    }
}

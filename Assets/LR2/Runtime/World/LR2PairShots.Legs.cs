using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// B354, <c>-lr2PairParts legs</c>: walks a soldier through starts, stops, side steps, turns and changes of direction. Every sixth
        /// frame is a picture (<c>-lr2LegsEvery n</c>); <c>legs.tsv</c> holds feet and joints of every frame. Run it with and without
        /// <c>-lr2NoLegs</c> and compare the tables with Tools/anim/legs_report.py.
        /// </summary>
        private IEnumerator LegsFilm(Vector3 outside, float outsideYaw)
        {
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            if (other == null) { Debug.Log("[LR2] PAIR SHOTS legs: no live soldier"); yield break; }
            var sc = other.GetComponent<SoldierController>();
            Alone(other);
            var bot = other.GetComponent<BotController>();
            if (bot != null) bot.enabled = false;
            var puppet = new Puppet();
            sc.InputSource = puppet;
            At(outside - Quaternion.Euler(0f, outsideYaw, 0f) * Vector3.forward * 6f, outsideYaw);
            int every = Mathf.Max(1, (int)LR2RunFlags.Number("-lr2LegsEvery", 6f));
            var animator = sc.Animator;
            Transform B(HumanBodyBones b) => LR2Bones.Get(animator, b);
            var toes = new[] { B(HumanBodyBones.LeftToes), B(HumanBodyBones.RightToes) };
            var joints = new[] { B(HumanBodyBones.LeftUpperLeg), B(HumanBodyBones.RightUpperLeg), B(HumanBodyBones.LeftLowerLeg), B(HumanBodyBones.RightLowerLeg), B(HumanBodyBones.LeftFoot), B(HumanBodyBones.RightFoot), B(HumanBodyBones.Hips) };
            var chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest);
            var table = new StringBuilder("move\tframe\tx\ty\tz\tyaw\tspeed\tlx\tly\tlz\trx\try\trz\tweight\tnailedL\tnailedR\tjumps\tplaying\tcx\tcy\tcz\tqx\tqy\tqz\tqw");
            for (int j = 0; j < joints.Length; j++) table.Append($"\tj{j}x\tj{j}y\tj{j}z\tj{j}w");
            table.Append('\n');

            // name, move, sprint, aim, crouched, seconds, camera (degrees round the soldier, seen from his look), turn (degrees a second)
            var moves = new (string name, Vector2 move, bool sprint, bool aim, bool low, float seconds, float from, float turn)[]
            {
                ("start_ahead", new Vector2(0, 1), false, false, false, 1.6f, 90f, 0f), ("stop_ahead", default, false, false, false, 1.4f, 90f, 0f),
                ("left", new Vector2(-1, 0), false, false, false, 1.6f, 20f, 0f), ("right_after_left", new Vector2(1, 0), false, false, false, 1.6f, 20f, 0f),
                ("stop_right", default, false, false, false, 1.2f, 20f, 0f), ("back", new Vector2(0, -1), false, false, false, 1.6f, 90f, 0f),
                ("ahead_left", new Vector2(-0.707f, 0.707f), false, false, false, 1.6f, 40f, 0f), ("ahead_right", new Vector2(0.707f, 0.707f), false, false, false, 1.6f, 40f, 0f),
                ("back_left", new Vector2(-0.707f, -0.707f), false, false, false, 1.4f, 40f, 0f), ("sprint", new Vector2(0, 1), true, false, false, 1.8f, 90f, 0f),
                ("stop_sprint", default, false, false, false, 1.4f, 90f, 0f), ("turn_180", default, false, false, false, 1.6f, 90f, 360f),
                ("turn_slow", default, false, false, false, 2.4f, 90f, -45f), ("walk_and_turn", new Vector2(0, 1), false, false, false, 2.4f, 90f, 75f),
                ("aim_ahead", new Vector2(0, 1), false, true, false, 1.6f, 90f, 0f), ("aim_left", new Vector2(-1, 0), false, true, false, 1.6f, 20f, 0f),
                ("low_stand", default, false, false, true, 1.2f, 60f, 0f), ("low_ahead", new Vector2(0, 1), false, false, true, 1.6f, 90f, 0f),
                ("low_left", new Vector2(-1, 0), false, false, true, 1.6f, 20f, 0f), ("stand_up", default, false, false, false, 1.2f, 60f, 0f),
                // the name says which key is pressed in the first frame
                ("jump_still", default, false, false, false, 1.4f, 90f, 0f), ("run_up", new Vector2(0, 1), false, false, false, 0.8f, 90f, 0f),
                ("jump_run", new Vector2(0, 1), false, false, false, 1.4f, 90f, 0f), ("run_up2", new Vector2(0, 1), true, false, false, 1.2f, 90f, 0f),
                ("slide_sprint", new Vector2(0, 1), true, false, false, 1.6f, 90f, 0f), ("after_slide", new Vector2(0, 1), false, false, false, 1.0f, 90f, 0f),
                ("prone_down", default, false, false, false, 1.6f, 90f, 0f), ("prone_crawl", new Vector2(0, 1), false, false, false, 1.4f, 90f, 0f),
                ("prone_up", default, false, false, false, 1.6f, 90f, 0f),
                // B354 follow-on: cuts, reversals, two keys tapped in turn and a way that goes round from ahead to back
                ("run_ahead", new Vector2(0, 1), false, false, false, 1.2f, 40f, 0f), ("cut_ahead_right", new Vector2(1, 0), false, false, false, 1.2f, 40f, 0f),
                ("strafe_fast_left", new Vector2(-1, 0), false, false, false, 1.6f, 20f, 0f), ("strafe_fast_right", new Vector2(1, 0), false, false, false, 1.6f, 20f, 0f),
                ("tap_ad", new Vector2(1, 0), false, false, false, 2.4f, 20f, 0f), ("sweep", new Vector2(0, 1), false, false, false, 2.5f, 40f, 0f),
                ("stop_after_sweep", default, false, false, false, 1.2f, 90f, 0f),
            };
            // an empty stage above the map: nothing to run into and nothing in front of the lens
            var stage = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stage.name = "[LR2 legs stage]";
            stage.layer = LayerMask.NameToLayer("Default");
            stage.transform.localScale = new Vector3(60f, 1f, 60f);
            outside += Vector3.up * 60f;
            stage.transform.position = outside - Vector3.up * 0.5f;
            var ground = UnityEngine.Object.FindObjectsByType<MeshRenderer>().Where(r => r.sharedMaterial != null && r.sharedMaterial.name.IndexOf("Concrete", StringComparison.OrdinalIgnoreCase) >= 0).FirstOrDefault();
            if (ground != null) stage.GetComponent<MeshRenderer>().sharedMaterial = ground.sharedMaterial;
            Physics.SyncTransforms();
            outside += Vector3.up * 0.05f;
            sc.Teleport(outside, outsideYaw);
            float yaw = outsideYaw;
            bool low = false;
            int frame = 0, shot = 0;
            puppet.now.absoluteLook = true;
            puppet.now.aimYaw = yaw;
            yield return Frames(90);
            string doing = "";
            _drawer.each = () =>
            {
                if (doing.Length == 0) return;
                var legs = sc.Legs;
                Vector3 at = sc.transform.position, l = toes[0].position, r = toes[1].position, c = chest != null ? chest.position : at;
                Quaternion q = chest != null ? chest.rotation : Quaternion.identity;
                table.Append(FormattableString.Invariant($"{doing}\t{Time.frameCount}\t{at.x:0.0000}\t{at.y:0.0000}\t{at.z:0.0000}\t{sc.Yaw:0.00}\t{sc.Movement.Speed:0.000}\t{l.x:0.0000}\t{l.y:0.0000}\t{l.z:0.0000}\t{r.x:0.0000}\t{r.y:0.0000}\t{r.z:0.0000}\t{(legs != null ? legs.Weight : 0f):0.00}\t{(legs != null && legs.Nailed(0) ? 1 : 0)}\t{(legs != null && legs.Nailed(1) ? 1 : 0)}\t{(legs != null ? legs.Jumps : 0)}\t{(legs != null ? legs.PlayingFrame : 0f):0.0}\t{c.x:0.0000}\t{c.y:0.0000}\t{c.z:0.0000}\t{q.x:0.00000}\t{q.y:0.00000}\t{q.z:0.00000}\t{q.w:0.00000}"));
                foreach (var j in joints) { Quaternion t = j.localRotation; table.Append(FormattableString.Invariant($"\t{t.x:0.00000}\t{t.y:0.00000}\t{t.z:0.00000}\t{t.w:0.00000}")); }
                table.Append('\n');
            };
            foreach (var m in moves)
            {
                doing = "";
                // room for the next one: back to the middle when he is far off, in the same pose
                if ((sc.transform.position - outside).magnitude > 20f)
                {
                    sc.Teleport(outside, yaw);
                    puppet.now.move = default; puppet.now.sprint = false;
                    yield return Frames(60);
                }
                int n = Mathf.RoundToInt(m.seconds / Step);
                float turned = 0f;
                doing = m.name;
                for (int f = 0; f < n; f++, frame++)
                {
                    float by = m.turn * Step;
                    if (m.name == "turn_180" && Mathf.Abs(turned + by) > 180f) by = 0f;
                    turned += by;
                    yaw += by;
                    puppet.now.absoluteLook = true;
                    puppet.now.aimYaw = yaw;
                    puppet.now.aimPitch = 0f;
                    puppet.now.move = m.move;
                    if (m.name == "tap_ad" && (int)(f * Step / 0.3f) % 2 == 1) puppet.now.move = -m.move;
                    else if (m.name == "sweep")
                    {
                        float round = Mathf.Min(180f, f * Step * 90f) * Mathf.Deg2Rad;      // 90 degrees a second, over the right
                        puppet.now.move = new Vector2(Mathf.Sin(round), Mathf.Cos(round));
                    }
                    puppet.now.sprint = m.sprint;
                    puppet.now.aim = m.aim;
                    if (f == 0)
                    {
                        puppet.now.jump = m.name.StartsWith("jump", StringComparison.Ordinal);
                        puppet.now.slide = m.name.StartsWith("slide", StringComparison.Ordinal);
                        puppet.now.prone = m.name == "prone_down" || m.name == "prone_up";
                    }
                    if (f == 0 && low != m.low) { puppet.now.crouch = true; low = m.low; }
                    Quaternion side = Quaternion.Euler(0f, yaw + m.from, 0f);
                    Vector3 middle = sc.transform.position + Vector3.up * 0.8f, eye = middle + side * Vector3.forward * 3.1f + Vector3.up * 0.35f;
                    _drawer.pose = new Pose(eye, Quaternion.LookRotation(middle - eye));
                    if (f % every == 0) _drawer.path = Path.Combine(_folder, $"legs_{shot++:000}_{m.name}_{f:000}.png");
                    yield return null;
                }
            }
            _drawer.each = null;
            File.WriteAllText(Path.Combine(_folder, "legs.tsv"), table.ToString());
            Debug.Log($"[LR2] PAIR SHOTS legs: {frame} frames, {shot} pictures, legs {(sc.Legs != null ? $"on, {sc.Legs.Jumps} changes of motion, {LR2Legs.MeanMicroseconds:0} us a frame" : "off")}");
            _drawer.pose = null;
            UnityEngine.Object.Destroy(stage);
            Alone(null);
            At(outside - Vector3.up * 60f, outsideYaw);
        }
    }
}

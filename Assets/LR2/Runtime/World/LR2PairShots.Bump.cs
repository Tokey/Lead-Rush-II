using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Weapons;
using UnityEngine;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>An empty floor high above the map with things to run into; everything is given in metres of its own frame (z ahead).</summary>
        private sealed class MoveStage
        {
            public readonly GameObject root = new GameObject("[LR2 move stage]");
            private readonly Material _stone;

            public MoveStage(Vector3 feet, float yaw)
            {
                _stone = UnityEngine.Object.FindObjectsByType<MeshRenderer>().Select(r => r.sharedMaterial).FirstOrDefault(m => m != null && m.name.IndexOf("Concrete", StringComparison.OrdinalIgnoreCase) >= 0);
                root.transform.SetPositionAndRotation(feet, Quaternion.Euler(0f, yaw, 0f));
                Block(root.transform, new Vector3(0f, -0.5f, 15f), new Vector3(80f, 1f, 80f));
            }

            public GameObject Block(Transform under, Vector3 at, Vector3 size, float turn = 0f)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.layer = LayerMask.NameToLayer("Default");
                g.transform.SetParent(under, false);
                g.transform.localPosition = at;
                g.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
                g.transform.localScale = size;
                if (_stone != null) g.GetComponent<MeshRenderer>().sharedMaterial = _stone;
                return g;
            }

            public Transform Group(string name)
            {
                var t = new GameObject(name).transform;
                t.SetParent(root.transform, false);
                return t;
            }

            public Vector3 World(Vector3 local) => root.transform.TransformPoint(local);
            public Vector3 Local(Vector3 world) => root.transform.InverseTransformPoint(world);
        }

        /// <summary>A live soldier who is not the player, for the films of movement.</summary>
        private SoldierController Somebody()
        {
            var other = _others.Concat(Combatant.All).FirstOrDefault(c => c != null && c.IsAlive && !c.IsLocalPlayer && c.GetComponent<SoldierController>() != null);
            return other != null ? other.GetComponent<SoldierController>() : null;
        }

        /// <summary>
        /// B354 follow-on, <c>-lr2PairParts bump</c>: walks and sprints into a wall, a crate at the waist, a post at the shoulder and a
        /// standing soldier, stops in the open and short of a wall. First the player (his own view), then another soldier (from the
        /// side). <c>bump.tsv</c> has one row a frame (Tools/anim/bump_report.py); every sixth frame is a picture (<c>-lr2BumpEvery n</c>,
        /// 0 none). Needs <c>-lr2BodyAnim</c> and <c>-lr2BodyMotion</c>.
        /// </summary>
        private IEnumerator BumpFilm(Vector3 outside, float outsideYaw)
        {
            var second = Somebody();
            if (second == null) { Debug.Log("[LR2] PAIR SHOTS bump: no live soldier"); yield break; }
            Alone(second.Combatant);
            second.Health.SetInvulnerable(600f);
            Vector3 feet = outside + Vector3.up * 60f;
            var stage = new MoveStage(feet, outsideYaw);
            Physics.SyncTransforms();
            feet += Vector3.up * 0.05f;
            var mine = new Puppet();
            var his = new Puppet();
            var playerBefore = _player.InputSource;
            var secondBefore = second.InputSource;
            _player.InputSource = mine;
            second.InputSource = his;
            int every = (int)LR2RunFlags.Number("-lr2BumpEvery", 6f), shot = 0;

            var table = new StringBuilder("who\tcase\tframe\tx\tz\tspeed\tcount\tvn\tside\ttx\tty\ttz\tviewx\tviewy\tviewz\tsteps\tnoise\trounds\toff\tblocked\n");
            SoldierController walker = null;
            string doing = "", who = "own";
            Vector3 last = default;
            int frame = 0, counted = 0, steps = 0, noise = 0, rounds = 0;
            float off = 0f;
            void Stepped(float speed) => steps++;
            void Heard(NoiseEvent e) { if (walker != null && e.source == walker.Combatant && e.type == NoiseType.Footstep) noise++; }
            void Fired()
            {
                rounds++;
                off = Mathf.Max(off, Vector3.Angle(walker.AimDirection, Quaternion.Euler(walker.Pitch, walker.Yaw, 0f) * Vector3.forward));
            }
            void Measure()
            {
                if (doing.Length == 0) return;
                Vector3 at = stage.Local(walker.transform.position);
                float speed = Vector3.ProjectOnPlane(at - last, Vector3.up).magnitude / Step;
                last = at;
                var body = walker.Body;
                var contact = walker.Contact;
                Vector3 torso = body != null ? body.Torso : Vector3.zero, view = body != null ? body.ViewTurn : Vector3.zero;
                table.Append(FormattableString.Invariant($"{who}\t{doing}\t{frame}\t{at.x:0.000}\t{at.z:0.000}\t{speed:0.000}\t{(contact != null ? contact.Count - counted : 0)}\t{(contact != null ? contact.LastSpeed : 0f):0.00}\t{(contact != null ? contact.LastSide : 0)}\t{torso.x:0.000}\t{torso.y:0.000}\t{torso.z:0.000}\t{view.x:0.000}\t{view.y:0.000}\t{view.z:0.000}\t{steps}\t{noise}\t{rounds}\t{off:0.000}\t{(walker.WallBlocked ? 1 : 0)}\n"));
            }
            GameEvents.Noise += Heard;

            // name, what stands there, where he starts, which way he looks (from the stage's ahead), where the other soldier stands (z 0: away)
            var cases = new (string name, string thing, float yaw, float target, Vector2 move, bool sprint, bool aim, float go, float wait, float stopAt)[]
            {
                ("open_stop", "", 0f, 0f, new Vector2(0f, 1f), false, false, 1.2f, 1.5f, 0f),
                // the wall's face at 3 m: the key is let go so far before it that he comes to rest 40 cm short
                ("stop_short", "wall_3", 0f, 0f, new Vector2(0f, 1f), false, false, 2.0f, 1.5f, 3f - 0.42f - 0.40f - 0.54f),
                ("walk_wall", "wall_2", 0f, 0f, new Vector2(0f, 1f), false, false, 3.8f, 1.5f, 0f),
                ("sprint_wall", "wall_5", 0f, 0f, new Vector2(0f, 1f), true, false, 2.0f, 1.5f, 0f),
                ("angle_wall", "angle", 0f, 0f, new Vector2(0f, 1f), false, false, 1.4f, 1.5f, 0f),
                ("back_wall", "wall_2", 180f, 0f, new Vector2(0f, -1f), false, false, 1.6f, 1.5f, 0f),
                ("walk_crate", "crate", 0f, 0f, new Vector2(0f, 1f), false, false, 1.6f, 1.5f, 0f),
                ("sprint_crate", "crate_far", 0f, 0f, new Vector2(0f, 1f), true, false, 1.6f, 1.5f, 0f),
                ("walk_post", "post", 0f, 0f, new Vector2(0f, 1f), false, false, 1.4f, 1.5f, 0f),
                ("sprint_post", "post_far", 0f, 0f, new Vector2(0f, 1f), true, false, 1.3f, 1.5f, 0f),
                ("walk_soldier", "", 0f, 2.2f, new Vector2(0f, 1f), false, false, 1.6f, 1.5f, 0f),
                ("sprint_soldier", "", 0f, 4.5f, new Vector2(0f, 1f), true, false, 1.6f, 1.5f, 0f),
                ("open_aim", "", 0f, 0f, default, false, true, 0.6f, 0.6f, 0f),
                ("crate_aim", "crate", 0f, 0f, new Vector2(0f, 1f), false, true, 1.6f, 1.6f, 0f),
            };

            for (int pass = 0; pass < 2; pass++)
            {
                walker = pass == 0 ? _player : second;
                var target = pass == 0 ? second : _player;
                var puppet = pass == 0 ? mine : his;
                var still = pass == 0 ? his : mine;
                who = pass == 0 ? "own" : "other";
                void Place(SoldierController sc, Vector3 local, float yaw)
                {
                    if (sc == _player) At(stage.World(local), outsideYaw + yaw);
                    else sc.Teleport(stage.World(local), outsideYaw + yaw);
                }
                walker.Movement.Footstep += Stepped;
                foreach (var c in cases)
                {
                    doing = "";
                    var things = stage.Group(c.name);
                    switch (c.thing)
                    {
                        case "wall_2": stage.Block(things, new Vector3(0f, 1.5f, 2.15f), new Vector3(5f, 3f, 0.3f)); break;
                        case "wall_3": stage.Block(things, new Vector3(0f, 1.5f, 3.15f), new Vector3(5f, 3f, 0.3f)); break;
                        case "wall_5": stage.Block(things, new Vector3(0f, 1.5f, 5.15f), new Vector3(5f, 3f, 0.3f)); break;
                        case "angle": stage.Block(things, new Vector3(0f, 1.5f, 2.4f), new Vector3(6f, 3f, 0.3f), 45f); break;
                        case "crate": stage.Block(things, new Vector3(0f, 0.5f, 2.2f), new Vector3(0.9f, 1f, 0.6f)); break;
                        case "crate_far": stage.Block(things, new Vector3(0f, 0.5f, 4.5f), new Vector3(0.9f, 1f, 0.6f)); break;
                        case "post": stage.Block(things, new Vector3(0.31f, 1f, 2.2f), new Vector3(0.1f, 2f, 0.1f)); break;
                        case "post_far": stage.Block(things, new Vector3(0.31f, 1f, 4.5f), new Vector3(0.1f, 2f, 0.1f)); break;
                    }
                    Physics.SyncTransforms();
                    puppet.now = SoldierInput.Empty;
                    still.now = SoldierInput.Empty;
                    puppet.now.absoluteLook = still.now.absoluteLook = true;
                    puppet.now.aimYaw = outsideYaw + c.yaw;
                    still.now.aimYaw = outsideYaw + 180f;
                    Place(target, c.target > 0f ? new Vector3(0f, 0f, c.target) : new Vector3(12f, 0f, -8f), 180f);
                    Place(walker, Vector3.zero, c.yaw);
                    yield return Frames(120);
                    var gun = walker.ActiveFirearm;
                    if (gun != null) gun.Fired += Fired;
                    counted = walker.Contact != null ? walker.Contact.Count : 0;
                    int hisCount = target.Contact != null ? target.Contact.Count : 0;
                    steps = noise = rounds = 0;
                    off = 0f;
                    last = stage.Local(walker.transform.position);
                    _drawer.each = Measure;
                    doing = c.name;
                    bool released = false;
                    float since = -1f;
                    int n = Mathf.RoundToInt((c.go + c.wait) / Step);
                    for (int f = 0; f < n; f++, frame++)
                    {
                        float t = f * Step;
                        if (c.stopAt > 0f && stage.Local(walker.transform.position).z >= c.stopAt) released = true;
                        bool going = t < c.go && !released;
                        puppet.now.absoluteLook = true;
                        puppet.now.aimYaw = outsideYaw + c.yaw;
                        puppet.now.move = going ? c.move : default;
                        puppet.now.sprint = going && c.sprint;
                        puppet.now.aim = c.aim;
                        if (walker.Contact != null && walker.Contact.Count > counted && since < 0f) since = t;
                        // aimed rounds 0.8 s after the bump, or in the open for comparison
                        puppet.now.fire = c.aim && (c.name == "open_aim" ? t > 0.8f && t < 1.0f : since >= 0f && t > since + 0.8f && t < since + 1.0f);
                        Vector3 middle = walker.transform.position + Vector3.up * 1f, eye = middle + stage.root.transform.right * 2.8f + Vector3.up * 0.2f;
                        _drawer.pose = pass == 0 ? null : new Pose(eye, Quaternion.LookRotation(middle - eye));
                        if (every > 0 && f % every == 0) _drawer.path = Path.Combine(_folder, $"bump_{shot++:0000}_{who}_{c.name}_{f:000}.png");
                        yield return null;
                    }
                    doing = "";
                    if (gun != null) gun.Fired -= Fired;
                    var contact = walker.Contact;
                    Debug.Log(FormattableString.Invariant($"[LR2] PAIR SHOTS bump {who} {c.name}: {(contact != null ? contact.Count - counted : 0)} knocks, the last {(contact != null ? contact.LastSpeed : 0f):0.00} m/s side {(contact != null ? contact.LastSide : 0)}, the other one {(target.Contact != null ? target.Contact.Count - hisCount : 0)}, at rest {stage.Local(walker.transform.position).z:0.00} m ahead, {rounds} rounds up to {off:0.000} deg off the look; the physics finds the other one: {Physics.CheckSphere(target.transform.position + Vector3.up, 0.5f, LR2Layers.CharacterMask, QueryTriggerInteraction.Ignore)}"));
                    things.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(things.gameObject);
                }
                walker.Movement.Footstep -= Stepped;
            }
            GameEvents.Noise -= Heard;
            _drawer.each = null;
            _drawer.pose = null;
            File.WriteAllText(Path.Combine(_folder, "bump.tsv"), table.ToString());
            Debug.Log($"[LR2] PAIR SHOTS bump: {frame} frames, {shot} pictures, bumps {(_player.Contact != null ? FormattableString.Invariant($"on, {LR2Contact.MeanMicroseconds:0.0} us a soldier's frame") : "off")}, body {(_player.Body != null ? "on" : "off")}");
            _player.InputSource = playerBefore;
            second.InputSource = secondBefore;
            UnityEngine.Object.Destroy(stage.root);
            Alone(null);
            At(outside, outsideYaw);
        }
    }
}

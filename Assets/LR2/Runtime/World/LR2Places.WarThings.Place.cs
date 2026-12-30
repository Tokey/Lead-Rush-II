using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>Where the things go: on the outer walls, at their feet, on roofs, on poles behind the walls, on the ground
        /// outside where a soldier can see it, and on the skyline. Each map has its own mix.</summary>
        private sealed partial class War
        {
            private sealed class Wall
            {
                public Vector3 centre, along, inward;
                public float length, thick, top, foot;
                public Vector3 Face(float x, float y, float off) => centre + along * x + inward * (thick * 0.5f + off) + Vector3.up * (y - centre.y);
                public Vector3 Top(float x, float over = 0f) => new Vector3(centre.x, top + over, centre.z) + along * x;
            }

            /// <summary>What a map is made of: shares of the outer walls and of the rest.</summary>
            private struct Story
            {
                public float bags, wire, net, tarp, iron;      // shares along the walls (their sum is the whole)
                public float aid, firing, camp;                // litter groups
                public int cars, poles, columns, washing;
                public bool armour, truck, kitchen;
            }

            private readonly List<Wall> walls = new List<Wall>();
            private readonly List<Vector2> ring = new List<Vector2>();       // the outline of the play area
            private Vector3 middle;
            private Story story;

            private void Survey()
            {
                // the maps have more than one object of this name, some of them empty: all of them count
                var parts = new List<Transform>();
                foreach (var root in map.scene.GetRootGameObjects())
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Boundary" && t.parent != null && t.parent.name == "Structures")
                            foreach (Transform c in t) parts.Add(c);
                if (parts.Count == 0) return;
                var centres = new List<Vector3>();
                var boxes = new List<BoxCollider>();
                foreach (var c in parts)
                {
                    var box = c.GetComponent<BoxCollider>();
                    if (box == null) continue;
                    centres.Add(c.TransformPoint(box.center));
                    if (c.name.StartsWith("Wall", System.StringComparison.Ordinal)) boxes.Add(box);
                }
                foreach (var c in centres) middle += c / centres.Count;
                middle.y = 0f;
                centres.Sort((a, b) => Mathf.Atan2(a.z - middle.z, a.x - middle.x).CompareTo(Mathf.Atan2(b.z - middle.z, b.x - middle.x)));
                foreach (var c in centres) ring.Add(new Vector2(c.x, c.z));
                boxes.Sort((a, b) => Angle(a.transform.position).CompareTo(Angle(b.transform.position)));
                foreach (var box in boxes)
                {
                    var t = box.transform;
                    Vector3 s = Vector3.Scale(box.size, t.lossyScale), c = t.TransformPoint(box.center);
                    if (Vector3.Dot(t.up, Vector3.up) < 0.95f) continue;
                    bool onZ = Mathf.Abs(s.z) > Mathf.Abs(s.x);
                    var w = new Wall { centre = c, along = (onZ ? t.forward : t.right), length = Mathf.Abs(onZ ? s.z : s.x), thick = Mathf.Abs(onZ ? s.x : s.z),
                        top = c.y + Mathf.Abs(s.y) * 0.5f, foot = c.y - Mathf.Abs(s.y) * 0.5f };
                    w.along.y = 0f; w.along.Normalize();
                    w.inward = Vector3.Cross(w.along, Vector3.up);
                    if (Vector3.Dot(w.inward, middle - c) < 0f) w.inward = -w.inward;
                    if (w.length > 1.5f && w.thick < 2.5f) walls.Add(w);
                }
            }

            private float Angle(Vector3 p) => Mathf.Atan2(p.z - middle.z, p.x - middle.x);

            private bool Inside(Vector3 p)
            {
                bool inside = false;
                for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                    if ((ring[i].y > p.z) != (ring[j].y > p.z) && p.x < (ring[j].x - ring[i].x) * (p.z - ring[i].y) / (ring[j].y - ring[i].y) + ring[i].x) inside = !inside;
                return inside;
            }

            private static float GroundAt(Vector3 p, float from = 1.5f) =>
                Physics.Raycast(new Vector3(p.x, from, p.z), Vector3.down, out var hit, from + 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.point.y : 0f;

            public void Plan()
            {
                switch (map.name)
                {
                    case "LR2_Saltworks":       // the harbour held against a landing: nets, tarps, the cooks by the quay
                        story = new Story { bags = 0.3f, wire = 0.2f, net = 0.24f, tarp = 0.18f, iron = 0.08f, aid = 1f, firing = 2f, camp = 3f, cars = 2, poles = 9, columns = 5, washing = 3, truck = true, kitchen = true };
                        break;
                    case "LR2_Foundry":         // the ironworks fought over floor by floor: iron, tin, wire, fires
                        story = new Story { bags = 0.22f, wire = 0.28f, net = 0.08f, tarp = 0.14f, iron = 0.28f, aid = 1f, firing = 4f, camp = 1f, cars = 2, poles = 9, columns = 7, washing = 1, truck = true, armour = true };
                        break;
                    case "LR2_Deadsector":      // a quarter people lived in until it was bombed: washing, curtains, cars, an aid post
                        story = new Story { bags = 0.2f, wire = 0.2f, net = 0.08f, tarp = 0.3f, iron = 0.22f, aid = 3f, firing = 2f, camp = 2f, cars = 4, poles = 11, columns = 7, washing = 7, truck = true, armour = true };
                        break;
                    default:                    // the proving ground turned front line: sandbags, netting, wrecked armour, ammunition
                        story = new Story { bags = 0.36f, wire = 0.26f, net = 0.24f, tarp = 0.06f, iron = 0.08f, aid = 2f, firing = 4f, camp = 1f, cars = 1, poles = 7, columns = 5, washing = 0, armour = true, kitchen = true };
                        break;
                }
                Job(MakeSkins);
                Job(() =>
                {
                    if (lit == null || walls.Count == 0) { jobs.Clear(); return; }
                    Walls();
                    Character();
                    Litter();
                    Lines();
                    Roofs();
                    Job(Outside);
                });
            }

            // ------------------------------------------------------------------------------------------- the outer walls

            private void Walls()
            {
                // the shares dealt out evenly and then shuffled, so that no map gets all of one kind by chance
                var deck = new List<int>();
                float[] share = { story.bags, story.wire, story.net, story.tarp, story.iron };
                for (int k = 0; k < share.Length; k++)
                    for (int i = Mathf.CeilToInt(share[k] * walls.Count) - 1; i >= 0; i--) deck.Add(k);
                for (int i = deck.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (deck[i], deck[j]) = (deck[j], deck[i]); }
                for (int n = 0; n < walls.Count; n++)
                {
                    var w = walls[n];
                    int kind = deck[n % deck.Count];
                    // (the ground is asked for in the wall's own frame: all of them at once was a long frame)
                    Job(() => Dress(w, kind, w.top - GroundAt(w.Face(0f, w.top, 0.4f)) > 2.55f));
                }
            }

            private void Dress(Wall w, int kind, bool high)
            {
                float half = w.length * 0.5f - 0.15f;
                switch (kind)
                {
                    case 0:     // a parapet of sandbags on top, a second row of bags sunk at the foot
                        if (high)
                        {
                            float len = R(0.55f, 1f) * half * 2f, from = R(-half, half - len);
                            int courses = 2 + rng.Next(2);
                            // in lengths of four bags, one length a frame
                            int parts = Mathf.CeilToInt(len / 2.2f);
                            for (int k = 0; k < parts; k++)
                            {
                                float u = from + len * k / parts, l = len / parts;
                                Job(() =>
                                {
                                    var row = new Item { what = "sandbags on walls" };
                                    BagRow(row, w.Top(u - 0.1f, -0.03f), w.along, l + 0.25f, courses);
                                    if (Chance(0.25f)) Bag(row, w.Top(u + R(0f, l), -0.12f) + w.inward * (w.thick * 0.5f + 0.02f), Quaternion.LookRotation(w.inward) * Quaternion.Euler(70f, 0f, R(-20f, 20f)), 0.13f);
                                    Put(row);
                                });
                            }
                        }
                        Job(() => FootBags(w, half));
                        break;
                    case 1:     // wire on stakes
                        if (high)
                        {
                            var it = new Item { what = "razor wire" };
                            float r = R(0.24f, 0.32f);
                            Concertina(it, w.Top(-half, r * 0.85f), w.Top(half, r * 0.85f), r);
                            for (float x = -half + 0.2f; x < half; x += 1.5f) Picket(it, w.Top(x, -0.05f), R(0.55f, 0.75f));
                            Put(it);
                        }
                        Job(() => Patch(w, half));
                        break;
                    case 2:     // a camouflage net over the top, hanging torn down the inner face
                    {
                        if (!high) { Patch(w, half); break; }
                        var it = new Item { what = "camouflage nets", shadow = false };
                        float len = Mathf.Min(half * 2f, R(2.6f, 4.2f)), x0 = R(-half, half - len);
                        float drop = Mathf.Max(0.6f, w.top - GroundAt(w.Face(0f, w.top, 0.4f)) - 2.3f);
                        float phase = R(0f, 6f);
                        float one = R(0.25f, 0.75f), two = R(0.25f, 0.75f), tail = R(0.15f, 0.85f);
                        bool ragged = Part("-lr2NoPlain");
                        System.Func<float, float, Vector3> hang = (u, v) =>
                        {
                            // over the top (v 0 to 0.3), then down
                            float x = x0 + u * len;
                            if (v < 0.3f) return w.Top(x, 0.04f + Mathf.Sin(v / 0.3f * 3.1f) * (0.1f + 0.08f * Mathf.Sin(x * 4f + phase))) + w.inward * Mathf.Lerp(-w.thick * 0.4f, w.thick * 0.5f + 0.06f, v / 0.3f);
                            float d = (v - 0.3f) / 0.7f;
                            // caught up on the poles (both ends and the middle), slack between: it sags and folds
                            float slack = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 2f));
                            if (!ragged)
                            {
                                float was = drop * (0.55f + 0.45f * slack + 0.2f * Mathf.Sin(u * 7f + phase));
                                return w.Face(x, w.top - d * was, 0.07f + (0.24f * Mathf.Abs(Mathf.Sin(x * 3.3f + phase + d * 2f)) + 0.08f * Mathf.Sin(x * 11f + d * 7f)) * Mathf.Sqrt(d) * (0.4f + 0.6f * slack));
                            }
                            float torn = Mathf.PerlinNoise(u * len * 2.6f + phase, phase) - 0.5f, frayed = Mathf.PerlinNoise(u * len * 9f, phase + 4f) - 0.5f;
                            float deep = drop * Mathf.Max(0.18f, 0.3f + slack * (u < 0.5f ? one : two) + 0.55f * torn + 0.28f * frayed
                                + 0.5f * Mathf.Max(0f, 1f - Mathf.Abs(u - tail) * len * 2.2f));
                            // gathered into upright folds that lean as they fall
                            float fold = Mathf.Abs(Mathf.Sin(x * 4.2f + phase + d * 2.6f + Mathf.Sin(x * 1.7f) * 2f));
                            return w.Face(x + (torn * 0.3f + Mathf.Sin(d * 5f + x * 3f) * 0.07f) * d, w.top - d * deep,
                                0.06f + (0.3f * fold * fold + 0.09f * Mathf.Sin(x * 13f + d * 9f)) * Mathf.Sqrt(d) * (0.45f + 0.55f * slack));
                        };
                        System.Func<float, float, float> free = (u, v) => Mathf.Max(0f, v - 0.35f) * 0.8f;
                        it.Sheet(M.Net, Mathf.CeilToInt(len * 9f), 16, hang, new Vector2(len / 1.6f, (drop + w.thick) / 1.6f), free);
                        Leaves(it, hang, free, Mathf.CeilToInt(len * 70f));
                        Put(it);
                        var poles = new Item { what = "net poles" };
                        for (int k = 0; k <= 2; k++) poles.Rod(M.Wood, w.Top(x0 + len * k * 0.5f, -0.05f), w.Top(x0 + len * k * 0.5f, R(0.3f, 0.55f)) + w.inward * R(-0.1f, 0.1f), 0.035f, 7);
                        Put(poles);
                        break;
                    }
                    case 3:     // a tarpaulin thrown over and weighted with bags
                    {
                        if (high)
                        {
                            var it = new Item { what = "tarpaulins", shadow = false };
                            float len = Mathf.Min(half * 2f, R(1.7f, 2.9f)), x0 = R(-half, half - len);
                            float drop = Mathf.Min(R(0.8f, 1.5f), w.top - GroundAt(w.Face(0f, w.top, 0.4f)) - 2.3f);
                            if (drop > 0.35f)
                            {
                                bool blue = Chance(0.5f);
                                Hung(it, M.Canvas, w.Face(x0, w.top + 0.02f, 0.03f), w.Face(x0 + len, w.top + R(-0.1f, 0.02f), 0.03f), drop, w.inward, new Rect(blue ? 0.01f : 0.51f, 0f, 0.48f, 1f));
                                Put(it);
                                var ties = new Item { what = "tarpaulins", shadow = false };
                                for (int k = 0; k < 2; k++) Wire(ties, w.Face(x0 + len * k, w.top - drop * 0.9f, 0.09f), w.Face(x0 + len * k + (k == 0 ? -0.35f : 0.35f), w.top + 0.02f, 0.05f), 0.03f, 0.007f);
                                Put(ties);
                                var bags = new Item { what = "sandbags on walls" };
                                for (int k = 0; k < 3; k++) Bag(bags, w.Top(x0 + 0.3f + k * (len - 0.6f) * 0.5f, 0.06f), Quaternion.LookRotation(w.inward) * Quaternion.Euler(0f, R(-20f, 20f), 0f));
                                Put(bags);
                            }
                        }
                        Job(() => Sheets(w, half));
                        break;
                    }
                    default:    // broken concrete, bars, a fallen girder resting on the top
                    {
                        if (high)
                        {
                            var it = new Item { what = "bars and girders" };
                            for (int k = 0; k < 3; k++)
                            {
                                float x = R(-half, half);
                                Rebar(it, w.Top(x, -0.02f), Vector3.up + w.inward * R(-0.3f, 0.5f), 4);
                                it.Lump(M.Concrete, w.Top(x + R(-0.3f, 0.3f), 0.05f), new Vector3(R(0.3f, 0.6f), R(0.18f, 0.3f), R(0.3f, 0.5f)), rng);
                                // a piece hanging by its bars down the face, above head height
                                if (k == 0 && w.top - w.foot > 3.1f)
                                {
                                    Vector3 hang = w.Face(x, w.top - R(0.4f, 0.65f), 0.16f);
                                    for (int b = -1; b <= 1; b += 2) it.Tube(M.Rust, new[] { w.Top(x + b * 0.12f), w.Face(x + b * 0.12f, w.top + 0.02f, 0.1f), hang + w.along * (b * 0.1f) }, 0.008f, 0.008f, 4);
                                    it.Lump(M.Concrete, hang, new Vector3(0.45f, 0.3f, 0.28f), rng);
                                }
                            }
                            Vector3 a = w.Top(R(-half, 0f), 0.14f) + w.inward * (w.thick * 0.7f), b2 = w.Top(R(0.2f, half), R(0.4f, 1.1f)) - w.inward * R(0.6f, 1.4f);
                            Beam(it, Chance(0.6f) ? M.Rust : M.Wood, a, b2, 0.2f);
                            Put(it);
                        }
                        Job(() => Sheets(w, half));
                        break;
                    }
                }
            }

            private void FootBags(Wall w, float half)
            {
                var it = new Item { what = "sandbags at wall feet" };
                float len = R(1.2f, 2.6f), x = R(-half, Mathf.Max(-half, half - len));
                for (float u = 0f; u < len && x + u < half; u += 0.54f)
                {
                    Vector3 p = w.Face(x + u, 0f, R(0.13f, 0.17f));
                    // high enough to stand out of the dirt drifted against the walls, low enough to be no cover and no step
                    p.y = GroundAt(p) + 0.085f;
                    Bag(it, p, Quaternion.LookRotation(w.inward) * Quaternion.Euler(0f, R(-10f, 10f), 0f), 0.135f);
                    if (Chance(0.35f)) { var s = p + w.inward * R(0.25f, 0.5f) + w.along * R(-0.2f, 0.2f); s.y -= 0.025f; Bag(it, s, Yaw(R(0f, 360f)), 0.1f); }
                }
                Put(it);
            }

            /// <summary>Boards nailed over a breach, warning tape strung along.</summary>
            private void Patch(Wall w, float half)
            {
                float foot = GroundAt(w.Face(0f, w.top, 0.4f));
                if (Chance(0.75f))
                {
                    var it = new Item { what = "boarded patches" };
                    float x = R(-half + 0.7f, half - 0.7f), y = foot + R(1.2f, 1.75f);
                    var face = Quaternion.LookRotation(-w.inward);
                    for (int k = 0; k < 5; k++)
                        Plank(it, w.Face(x + R(-0.12f, 0.12f), y + (k - 2) * 0.17f, k == 2 ? 0.055f : 0.025f), face * Quaternion.Euler(0f, 0f, R(-7f, 7f) + (k == 2 ? 33f : 0f)), R(0.85f, 1.35f));
                    Put(it);
                }
                if (Chance(0.5f))
                {
                    var it = new Item { what = "warning tape", shadow = false };
                    float x0 = -half, x1 = half, y = foot + R(1.0f, 1.3f);
                    Vector3 P(float t, float dy) => w.Face(Mathf.Lerp(x0, x1, t), y - 0.2f * Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2f)) + dy, 0.045f);
                    int n = Mathf.CeilToInt((x1 - x0) / 0.14f);
                    for (int i = 0; i < n; i++)
                        it.Paint(i % 2 == 0 ? Swatch.Red : Swatch.White, () =>
                        {
                            float a = i / (float)n, b = (i + 1f) / n;
                            it.Quad(M.Paints, P(a, -0.035f), P(a, 0.035f), P(b, 0.035f), P(b, -0.035f));
                            it.Quad(M.Paints, P(a, -0.035f), P(b, -0.035f), P(b, 0.035f), P(a, 0.035f));
                        });
                    Put(it);
                }
            }

            /// <summary>Sheets of rusted tin stood against the foot of the wall.</summary>
            private void Sheets(Wall w, float half)
            {
                var it = new Item { what = "tin sheets" };
                float x = R(-half + 0.6f, half - 0.6f);
                for (int k = 0; k < 2; k++)
                {
                    float wide = R(0.75f, 1.05f), tall = R(1.3f, 2.1f);
                    Vector3 p = w.Face(x + k * R(0.7f, 0.95f) - 0.4f, 0f, 0.04f + k * 0.015f);
                    float lean = R(-9f, 9f), foot = GroundAt(p);
                    if (LR2Places.Part("-lr2NoWreckBeds"))
                    {
                        // where rubble is banked against the wall the sheet stood on top of it and rose over the wall like a post
                        tall = Mathf.Min(tall, w.top - 0.35f - foot);
                        if (foot > 0.5f || tall < 0.9f) { Tin(new Item(), p, Quaternion.identity, wide, 1f, -0.04f); continue; }      // the same draws of chance
                    }
                    p.y = foot + tall * 0.5f - 0.02f;
                    Tin(it, p, Quaternion.LookRotation(-w.inward) * Quaternion.Euler(1.5f, 0f, lean), wide, tall, -0.04f);
                }
                Put(it);
                if (Chance(0.5f)) Patch(w, half);
            }

            // ------------------------------------------------------------------------------------------- litter at the feet of the walls

            private void Litter()
            {
                var order = new List<int>();
                for (int i = 0; i < walls.Count; i++) order.Add(i);
                for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
                int next = 0;
                void Group(float count, System.Action<Wall, Vector3> make)
                {
                    for (int i = 0; i < count * 2f && next < order.Count; i++)
                    {
                        var w = walls[order[next++]];
                        Job(() =>
                        {
                            Vector3 p = w.Face(R(-0.3f, 0.3f) * w.length, 0f, R(0.7f, 1f));
                            p.y = GroundAt(p);
                            // on the floor only: on a block or a kerb the small things would hang in the air round it
                            if (p.y > 0.12f) return;
                            make(w, p);
                        });
                    }
                }
                Group(story.aid, (w, p) =>
                {
                    var it = new Item { what = "aid post litter", shadow = false };
                    var q = Quaternion.LookRotation(w.inward);
                    Stretcher(it, p, q * Yaw(R(-15f, 15f)));
                    if (Chance(0.7f)) Stretcher(it, p + w.along * 0.95f, q * Yaw(R(-25f, 25f)));
                    Bandages(it, p + w.along * R(-0.8f, 0.8f) + w.inward * 0.4f, 11);
                    Blanket(it, p - w.along * 1.5f, R(0f, 360f), 1.1f, 0.7f);
                    Stain(it, p + w.inward * 0.5f + Vector3.up * 0.006f, 0.35f);
                    Helmet(it, p - w.along * 0.8f + w.inward * 0.45f, R(0f, 360f));
                    Boot(it, p + w.along * 1.6f, R(0f, 360f));
                    Job(() => Put(it));
                    // a second stretcher stood against the wall
                    var up = new Item { what = "stretcher against wall" };
                    Vector3 foot = w.Face(w.length * 0.3f, 0f, 0.06f);
                    foot.y = GroundAt(foot + w.inward * 0.3f) + 1.16f;
                    Stretcher(up, foot, Quaternion.LookRotation(Vector3.up, w.inward) * Yaw(90f));
                    Put(up);
                });
                Group(story.firing, (w, p) =>
                {
                    var it = new Item { what = "firing position litter", shadow = false };
                    Casings(it, p, 70, 0.6f);
                    Casings(it, p + w.along * R(-1.2f, 1.2f), 25, 0.3f);
                    for (int k = 0; k < 3; k++) AmmoTin(it, p + w.along * R(-1.4f, 1.4f) - w.inward * R(0.1f, 0.4f), R(0f, 360f));
                    Helmet(it, p + w.along * R(-1f, 1f), R(0f, 360f));
                    // water cans thrown down by the wall
                    for (int k = 0; k < 3; k++) Jerrycan(it, p + w.along * (1.55f + 0.5f * k) - w.inward * R(0.1f, 0.4f), R(0f, 360f));
                    Papers(it, p, 4);
                    Put(it);
                });
                Group(story.camp, (w, p) =>
                {
                    var it = new Item { what = "camp litter", shadow = false };
                    for (int k = 0; k < 2; k++) Blanket(it, p + w.along * (k * 1.2f - 0.6f), R(0f, 360f), 1.7f, 0.65f);
                    Boot(it, p + w.along * R(-1f, 1f) + w.inward * 0.4f, R(0f, 360f));
                    Boot(it, p + w.along * R(-1f, 1f) + w.inward * 0.3f, R(0f, 360f));
                    Jerrycan(it, p + w.along * 1.7f - w.inward * 0.25f, R(0f, 360f));
                    Jerrycan(it, p + w.along * 2.3f, R(0f, 360f), M.Rust);
                    Papers(it, p, 12);
                    for (int k = 0; k < 9; k++)
                    {
                        Vector3 can = p + w.along * R(-1.3f, 1.3f) + w.inward * R(-0.3f, 0.7f) + Vector3.up * 0.036f, d = Yaw(R(0f, 360f)) * Vector3.right * 0.11f;
                        it.Rod(M.Rust, can, can + d, 0.036f, 10);
                    }
                    for (int k = 0; k < 4; k++) Plank(it, p + w.along * R(-1.4f, 1.4f) + w.inward * R(-0.2f, 0.8f) + Vector3.up * 0.02f, Yaw(R(0f, 360f)) * Quaternion.Euler(90f, 0f, 0f), R(0.6f, 1.4f));
                    Put(it);
                });
            }

            // ------------------------------------------------------------------------------------------- poles and lines

            private void Lines()
            {
                var tops = new List<(Vector3 a, Vector3 b, Vector3 foot)>();
                int step = Mathf.Max(1, walls.Count / story.poles);
                for (int n = rng.Next(step); n < walls.Count; n += step)
                {
                    var w = walls[n];
                    Job(() =>
                    {
                        Vector3 foot = w.centre - w.inward * (w.thick * 0.5f + R(0.8f, 1.6f)) + w.along * R(-1f, 1f);
                        foot.y = GroundAt(foot, 2f);
                        var it = new Item { what = "poles and lines" };
                        var ends = Pole(it, foot, R(6.6f, 8.6f), Chance(0.3f) ? R(12f, 22f) : R(1f, 7f), R(0f, 360f));
                        if (tops.Count > 0 && (tops[tops.Count - 1].foot - foot).magnitude < 28f)
                        {
                            var last = tops[tops.Count - 1];
                            Wire(it, last.a, ends.Item1, R(0.5f, 1.3f));
                            if (Chance(0.6f)) Wire(it, last.b, ends.Item2, R(0.5f, 1.2f));
                            else { TornWire(it, last.b, R(2.8f, 4f), -w.inward * 0.8f); TornWire(it, ends.Item2, R(3f, 4.5f), -w.inward * 0.5f); }
                        }
                        Put(it);
                        tops.Add((ends.Item1, ends.Item2, foot));
                    });
                }
                Job(() =>
                {
                    int made = 0;
                    for (int i = 0; i < tops.Count && made < 4; i++)
                    {
                        Vector3 a = tops[i].a, b = tops[(i + tops.Count / 2 - (i % 2)) % tops.Count].b;
                        float sag = R(0.7f, 1.2f);
                        bool free = Mathf.Min(a.y, b.y) - sag > 4f;
                        Vector3 last = a;
                        for (int k = 1; k <= 8 && free; k++)
                        {
                            float t = k / 8f;
                            Vector3 p = Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t));
                            free = !Physics.Linecast(last, p, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                            last = p;
                        }
                        if (!free) continue;
                        var it = new Item { what = "lines across", shadow = false };
                        Wire(it, a, b, sag);
                        float at = R(0.25f, 0.75f);
                        TornWire(it, Vector3.Lerp(a, b, at) + Vector3.down * (sag * 4f * at * (1f - at)), R(3.1f, 3.8f), new Vector3(R(-0.6f, 0.6f), 0f, R(-0.6f, 0.6f)));
                        Put(it);
                        made++;
                    }
                });
            }

            // ------------------------------------------------------------------------------------------- roofs

            private void Roofs()
            {
                float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
                foreach (var p in ring) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.y); z1 = Mathf.Max(z1, p.y); }
                var edges = new List<(Vector3 p, Vector3 way)>();
                float RoofAt(float x, float z, out bool solid)
                {
                    solid = false;
                    if (!Physics.Raycast(new Vector3(x, 14f, z), Vector3.down, out var hit, 14f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return 0f;
                    var t = hit.collider.transform;
                    solid = hit.normal.y > 0.9f && hit.point.y > 2.8f && hit.point.y < 8f && (t.parent == null || t.parent.name != "Boundary") && !hit.collider.name.StartsWith("Wall", System.StringComparison.Ordinal);
                    return hit.point.y;
                }
                for (float x = x0; x < x1; x += 2f)
                {
                    float column = x;
                    Job(() =>
                    {
                        for (float z = z0; z < z1; z += 1f)
                        {
                            float y = RoofAt(column, z, out bool solid);
                            if (!solid || !Inside(new Vector3(column, 0f, z))) continue;
                            if (NavMesh.SamplePosition(new Vector3(column, y, z), out var near, 0.5f, NavMesh.AllAreas) && reach.Walked(near.position)) continue;
                            foreach (var way in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                            {
                                if (RoofAt(column + way.x, z + way.z, out _) > y - 1.2f) continue;
                                float lo = 0f, hi = 1f;
                                for (int k = 0; k < 5; k++) { float mid = (lo + hi) * 0.5f; if (RoofAt(column + way.x * mid, z + way.z * mid, out _) > y - 1.2f) lo = mid; else hi = mid; }
                                edges.Add((new Vector3(column + way.x * lo, y, z + way.z * lo), way));
                                break;
                            }
                        }
                    });
                }
                Job(() =>
                {
                    for (int i = edges.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (edges[i], edges[j]) = (edges[j], edges[i]); }
                    var used = new List<(Vector3 p, Vector3 way)>();
                    foreach (var e in edges)
                    {
                        if (used.Count >= 30) break;
                        bool near = false;
                        foreach (var u in used) if ((u.p - e.p).sqrMagnitude < 9f) near = true;
                        if (!near) used.Add(e);
                    }
                    for (int n = 0; n < used.Count; n++)
                    {
                        var e = used[n];
                        int kind = n % 6;
                        Job(() => OnRoof(e.p, e.way, kind));
                    }
                    int lines = 0;
                    for (int i = 0; i < used.Count && lines < story.washing; i++)
                        for (int j = i + 1; j < used.Count && lines < story.washing; j++)
                        {
                            Vector3 a = used[i].p, b = used[j].p;
                            float d = (a - b).magnitude;
                            if (d < 2.6f || d > 9f || Mathf.Abs(a.y - b.y) > 1f) continue;
                            a += used[i].way * 0.04f + Vector3.down * 0.08f; b += used[j].way * 0.04f + Vector3.down * 0.08f;
                            if (Mathf.Min(a.y, b.y) < 3.15f || Physics.Linecast(a + (b - a).normalized * 0.3f, b - (b - a).normalized * 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                            lines++;
                            Job(() =>
                            {
                                var line = new Item { what = "washing lines" };
                                var cloth = new Item { what = "washing", shadow = false };
                                Washing(line, cloth, a, b);
                                Put(line);
                                Put(cloth);
                            });
                        }
                    map.log.Append($" {edges.Count} roof edge points;");
                });
            }

            private void OnRoof(Vector3 p, Vector3 way, int kind)
            {
                Vector3 side = Vector3.Cross(way, Vector3.up);
                Vector3 back = p - way * R(0.5f, 1.1f);
                switch (kind)
                {
                    case 0:
                    {
                        float drop = Mathf.Min(R(0.9f, 1.6f), p.y - 2.45f);
                        if (drop < 0.35f) goto case 1;
                        var it = new Item { what = "cloth from roofs", shadow = false };
                        float len = R(1f, 2.2f);
                        bool wash = map.name == "LR2_Deadsector" && Chance(0.5f);
                        Vector3 a = p - side * (len * 0.5f) + way * 0.05f + Vector3.up * 0.03f, b = a + side * len;
                        if (wash) Hung(it, M.Wash, a, b, drop, way, new Rect(rng.Next(6) / 6f + 0.005f, 0.15f, 1f / 6f - 0.01f, 0.85f));
                        else Hung(it, M.Canvas, a, b, drop, way, new Rect(Chance(0.5f) ? 0.01f : 0.51f, 0f, 0.48f, 1f));
                        Put(it);
                        break;
                    }
                    case 1:
                    {
                        var it = new Item { what = "broken roof edges" };
                        Rebar(it, p + way * 0.02f + Vector3.down * 0.06f, way, 6);
                        it.Lump(M.Concrete, p - way * 0.15f + Vector3.up * 0.06f, new Vector3(0.6f, 0.25f, 0.5f), rng);
                        if (p.y > 3.2f)
                        {
                            Vector3 hang = p + way * 0.18f + Vector3.down * R(0.35f, 0.55f);
                            for (int b = -1; b <= 1; b += 2) it.Tube(M.Rust, new[] { p - way * 0.1f + side * (b * 0.15f), p + way * 0.12f + side * (b * 0.14f), hang + side * (b * 0.12f) }, 0.009f, 0.009f, 4);
                            it.Lump(M.Concrete, hang, new Vector3(0.55f, 0.3f, 0.3f), rng);
                        }
                        Put(it);
                        break;
                    }
                    case 2:
                    {
                        var it = new Item { what = "roof beams" };
                        Beam(it, M.Wood, back - way * 0.5f + Vector3.up * 0.1f, p + way * R(0.4f, 0.9f) + side * R(-0.5f, 0.5f) + Vector3.up * R(-0.1f, 0.3f), 0.17f);
                        Beam(it, M.Wood, back + side * 0.6f + Vector3.up * 0.08f, p + side * R(0.3f, 0.9f) + way * R(0.1f, 0.5f) + Vector3.up * R(0.05f, 0.5f), 0.14f);
                        for (int k = 0; k < 4; k++) Plank(it, back + side * R(-1f, 1f) + Vector3.up * R(0.03f, 0.12f), Yaw(R(0f, 360f)) * Quaternion.Euler(90f + R(-8f, 8f), 0f, 0f), R(0.6f, 1.5f));
                        Put(it);
                        break;
                    }
                    case 3:
                    {
                        var it = new Item { what = "antennas" };
                        Antenna(it, back, R(1.6f, 3f));
                        Put(it);
                        break;
                    }
                    case 4:
                    {
                        var it = new Item { what = "dishes" };
                        Dish(it, back, R(0.35f, 0.55f));
                        Put(it);
                        break;
                    }
                    default:
                    {
                        var it = new Item { what = "roof tin and bags" };
                        Tin(it, back + Vector3.up * 0.05f, Yaw(R(0f, 360f)) * Quaternion.Euler(90f, 0f, 0f), R(0.9f, 1.3f), R(1.4f, 2.2f), R(-0.35f, -0.1f));
                        BagRow(it, p - way * 0.22f - side * 0.9f, side, 1.9f, 2);
                        Put(it);
                        break;
                    }
                }
            }

            // ------------------------------------------------------------------------------------------- outside the walls

            private void Outside()
            {
                // where soldiers look from
                var eyes = new List<Vector3>();
                var tri = NavMesh.CalculateTriangulation();
                for (int n = 0; n < 3000 && eyes.Count < 90 && tri.indices.Length > 2; n++)
                {
                    int t = rng.Next(tri.indices.Length / 3) * 3;
                    Vector3 p = (tri.vertices[tri.indices[t]] + tri.vertices[tri.indices[t + 1]] + tri.vertices[tri.indices[t + 2]]) / 3f;
                    if (Inside(p) && reach.Walked(p)) eyes.Add(p + Vector3.up * 1.6f);
                }
                Renderer sea = null;
                foreach (var r in map.renderers) if (r != null && r.name == "Water") sea = r;
                int Seen(Vector3 p)
                {
                    int n = 0;
                    foreach (var e in eyes) if (!Physics.Linecast(e, p, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) n++;
                    return n;
                }
                var spots = new List<(Vector3 p, float yaw, float raise, int seen, Wall w)>();
                for (int k = 0; k < walls.Count; k++)
                {
                    var w = walls[k];
                    Job(() =>
                    {
                        foreach (float off in new[] { 3.6f, 7f })
                        {
                            Vector3 p = w.centre - w.inward * off;
                            if (Inside(p)) continue;
                            if (sea != null && p.x > sea.bounds.min.x && p.x < sea.bounds.max.x && p.z > sea.bounds.min.z && p.z < sea.bounds.max.z) continue;
                            p.y = GroundAt(p);
                            // room for a vehicle, and nothing walked there
                            if (p.y > 1f || Physics.CheckBox(p + Vector3.up * 1.6f, new Vector3(2.4f, 1.3f, 1.7f), Quaternion.LookRotation(w.inward), LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                            int low = Seen(p + Vector3.up * 1.8f);
                            if (low >= 4) spots.Add((p, YawTo(w.along), 0f, low, w));
                            else
                            {
                                // a wreck nobody can see is not built
                                int high = Seen(p + Vector3.up * 3.9f);
                                if (high >= 2) spots.Add((p, YawTo(w.along), 2.3f, high, w));
                            }
                        }
                    });
                }
                Job(() => Job(() =>
                {
                    // the most seen first, and apart from each other
                    spots.Sort((a, b) => (b.seen - (b.raise > 0f ? 3 : 0)).CompareTo(a.seen - (a.raise > 0f ? 3 : 0)));
                    var chosen = new List<(Vector3 p, float yaw, float raise, int seen, Wall w)>();
                    foreach (var s in spots)
                    {
                        bool near = false;
                        foreach (var c in chosen) if ((c.p - s.p).sqrMagnitude < 90f) near = true;
                        if (!near) chosen.Add(s);
                    }
                    var what = new List<int>();     // 0 armour, 1 truck, 2 kitchen, 3 car, 4 tyres, 5 the map's own: a boat or a gun
                    if (story.armour) what.Add(0);
                    if (story.truck) what.Add(1);
                    if (map.name == "LR2_Saltworks" || map.name == "LR2_TestRange") what.Add(5);
                    for (int i = 0; i < story.cars; i++) what.Add(3);
                    if (story.kitchen) what.Add(2);
                    what.Add(4); what.Add(4);
                    var log = new System.Text.StringBuilder($"[LR2] War things ({map.name}) outside, {eyes.Count} eyes:");
                    for (int i = 0; i < what.Count && i < chosen.Count; i++)
                    {
                        var c = chosen[i];
                        Stand(what[i], c.p, c.yaw, c.raise, c.w);
                        log.Append($" {new[] { "armour", "truck", "kitchen", "car", "tyres", "own" }[what[i]]} at {c.p.x:F1},{c.p.z:F1} {(c.raise > 0f ? "leaning" : "sunk")} seen by {c.seen};");
                    }
                    Debug.Log(log.ToString());
                    Job(Sky);
                    Job(Finish);
                }));
            }

            /// <summary>One wreck: where it is seen from the floor it lies sunk and tilted in the burnt ground; where only the top of
            /// the wall is seen it leans on the wall from outside, its end over the top.</summary>
            private void Stand(int what, Vector3 p, float yaw, float raise, Wall w)
            {
                bool lean = raise > 0f && what != 4;
                float inYaw = YawTo(w.inward);
                Vector3 behind = p;
                behind.y = GroundAt(p);
                Job(() =>
                {
                    switch (what)
                    {
                        case 0:
                        {
                            var hull = new Item { what = "armoured wreck" };
                            var turret = new Item { what = "armoured wreck turret" };
                            if (lean)
                            {
                                Armour(hull, behind, inYaw, R(-7f, 7f));
                                hull.Move(behind, NoseUp(inYaw, R(27f, 33f)), Vector3.zero);
                                Job(() => Thrown(hull, w, behind, true, 1.6f));
                                Job(() =>
                                {
                                    Turret(turret, behind, inYaw);
                                    Rest(turret, w, behind.y, 0.2f);
                                    Put(turret);
                                });
                                return;
                            }
                            Vector3 on = behind + Vector3.down * 0.32f;
                            float turn0 = yaw + R(-25f, 25f);
                            Armour(hull, on, turn0, R(-9f, 9f));
                            hull.Move(on, NoseUp(yaw, R(-7f, 7f)), Vector3.zero);
                            Put(hull);
                            Job(() => { Turret(turret, on, turn0); Put(turret); });
                            Scorch(behind, 4.6f);
                            Job(() => Column(behind + new Vector3(0f, 1.8f, 0f), 1.7f, 0.055f, true));
                            Job(() => Flames(behind + Yaw(yaw) * new Vector3(-0.9f, 0.8f, 0f), 1.5f));
                            Embers(on);
                            break;
                        }
                        case 1:
                        case 3:
                        {
                            bool big = what == 1;
                            int kind = big ? 3 : rng.Next(3);
                            string name = big ? "burnt truck" : "burnt cars";
                            if (lean)
                            {
                                Vehicle(name, behind, inYaw + R(-12f, 12f), big ? R(33f, 40f) : R(50f, 62f), R(-14f, 14f), kind,
                                    it => Thrown(it, w, behind, big || Chance(0.4f), big ? 1.3f : 0.9f));
                                break;
                            }
                            bool over = !big && Chance(0.3f);
                            float turn = yaw + R(-50f, 50f);
                            Vehicle(name, behind, turn, big ? R(-4f, 4f) : R(-8f, 8f), over ? R(75f, 100f) : (Chance(0.5f) ? 1f : -1f) * R(7f, big ? 12f : 18f), kind, v =>
                            {
                                // settled into the ground: the tyres gone, the sills in the dirt
                                var box = v.Box();
                                v.Move(Vector3.zero, Quaternion.identity, Vector3.up * (behind.y - R(0.22f, 0.38f) - box.min.y));
                                Put(v);      // measuring it is a job of its own
                                Scorch(behind, big ? 4.8f : 3.3f);
                                if (big || Chance(0.4f))
                                {
                                    Job(() => Column(behind + Vector3.up * (big ? 2f : 1.2f), big ? 1.3f : 0.9f, 0.08f, true));
                                    Job(() => Flames(behind + Yaw(turn) * new Vector3(big ? 1.6f : 0f, big ? 1f : 0.6f, 0f), big ? 1.2f : 0.8f));
                                    Embers(behind);
                                }
                            });
                            break;
                        }
                        case 2:
                        {
                            // a cooker does not lean on walls: only where it is seen on its own feet
                            if (lean) break;
                            var it = new Item { what = "field kitchen" };
                            FieldKitchen(it, behind + Vector3.down * 0.05f, yaw);
                            Put(it);
                            Job(() => Column(behind + Yaw(yaw) * new Vector3(-1.02f, 2.6f, -0.38f), 0.35f, 0.5f, false));
                            break;
                        }
                        case 5:
                        {
                            bool boat = map.name == "LR2_Saltworks";
                            var it = new Item { what = boat ? "beached boat" : "field gun" };
                            float turn = lean ? inYaw + R(-14f, 14f) : yaw + R(-30f, 30f);
                            if (boat) Boat(it, behind, turn); else Gun(it, behind, turn);
                            if (lean)
                            {
                                it.Move(behind, NoseUp(inYaw, boat ? R(36f, 44f) : R(24f, 30f)), Vector3.zero);
                                Job(() => Thrown(it, w, behind, boat, 0.8f));
                                break;
                            }
                            it.Move(behind, Quaternion.Euler(R(-9f, 9f), 0f, R(-9f, 9f)), Vector3.down * 0.15f);
                            Put(it);
                            Scorch(behind, 3.6f);
                            break;
                        }
                        default:
                        {
                            var it = new Item { what = "tyre stacks" };
                            TyreStack(it, behind);
                            Put(it);
                            break;
                        }
                    }
                });
            }

            private void Sky()
            {
                float spread = R(0f, 360f), reachOut = 0f;
                foreach (var p in ring) reachOut = Mathf.Max(reachOut, (p - new Vector2(middle.x, middle.z)).magnitude);
                for (int i = 0; i < story.columns; i++)
                {
                    float a = spread + i * 360f / story.columns + R(-18f, 18f);
                    float far = reachOut + (i % 3 == 0 ? R(22f, 34f) : i % 3 == 1 ? R(55f, 80f) : R(110f, 150f));
                    float wide = i % 3 == 0 ? R(3.5f, 5f) : i % 3 == 1 ? R(6f, 8f) : R(10f, 14f);
                    Vector3 foot = middle + Yaw(a) * new Vector3(far, 0f, 0f) + Vector3.up * R(1f, 3f);
                    Column(foot, wide, i % 4 == 2 ? R(0.3f, 0.42f) : R(0.035f, 0.1f), i % 4 != 2);
                    // the near ones burn: their lamp lights the underside of the smoke at night
                    if (i % 3 == 0 && i % 4 != 2) Flames(new Vector3(foot.x, Mathf.Min(1f, GroundAt(foot)), foot.z), 1.6f);
                }
                Birds(middle + new Vector3(R(-30f, 30f), R(32f, 40f), R(20f, 45f)));
                Birds(middle + new Vector3(R(-45f, 45f), R(42f, 55f), R(-60f, -30f)));
            }
        }
    }
}

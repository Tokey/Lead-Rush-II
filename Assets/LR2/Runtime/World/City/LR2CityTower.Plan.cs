using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World.City
{
    // Lane D: what happens when in the fall of the tower, and the dust and glass of it.
    internal sealed partial class LR2CityTower
    {
        private bool _planned;
        private static float FrameLands => Track.Lands[2] + 0.6f;
        private static float RampLands => Track.Lands[2] + 0.95f;

        /// <summary>A point of the top, in the frame of a section, at a moment.</summary>
        private static Vector3 On(int part, float t, Vector3 p) { Track.At(part, t, out Vector3 at, out Quaternion q, out _); return at + q * p; }

        /// <summary>The place where it gives way, on the side of the street.</summary>
        private static readonly Vector3 Hinge = new Vector3(-27f, 105f, 34f);

        private void Plan()
        {
            if (_planned) return;
            _planned = true;
            // two kinds of things: what the world is afterwards (always), and what is heard and felt (only when it happens now)
            for (int i = 0; i < Jerks.Length; i++)
            {
                int n = i;
                _line.At(Jerks[i], live =>
                {
                    if (!live) return;
                    if (n % 2 == 0) LR2LevoSounds.Groan(Near(Hinge, 34f), 0.62f + 0.05f * n); else LR2StackSounds.Groan(Near(Hinge, 30f));
                    LR2StackSounds.Crash(Near(Hinge, 45f), 0.25f + 0.05f * n, 0.62f);
                    Sparks(On(0, Jerks[n], new Vector3(HalfX, -6f, -HalfZ)), 7f);
                    Rumble(new Vector3(0f, 0f, 10f), 0.06f + 0.015f * n, 110f);
                    DustJerk(n, 0f);
                });
            }
            for (int i = 0; i < 9; i++) { float at = 1f + i * 2.5f; if (at < Track.Lands[0] - 1f) _line.At(at, live => { if (live) CityEventHost.Siren(); }); }
            for (int i = 0; i < 6; i++) { int n = i; _line.At(2.8f + i * 2.05f, live => { if (live) LR2StackSounds.Creak(LR2.Audio.LR2Audio.ListenerPosition + new Vector3(-6f, 9f, 8f + n % 3)); }); }
            _line.At(LetsGo, live =>
            {
                if (!live) return;
                LR2LevoSounds.Snap(Near(Hinge, 26f), 0.5f);
                LR2LevoSounds.Groan(Near(Hinge, 24f), 0.5f);
                LR2StackSounds.Groan(Near(Hinge, 24f));
                Rumble(new Vector3(0f, 0f, 10f), 0.3f, 130f);
                DustTips(0f);
            });
            _line.At(LetsGo, live => _stump.SetActive(true));
            _line.At(Track.Free, live => Dark(true));        // its cables are gone
            for (int i = 0; i < 8; i++)
            {
                int n = i;
                float at = LetsGo + 0.5f + i * 0.5f;
                _line.At(at, live =>
                {
                    if (!live) return;
                    LR2StackSounds.Crash(Near(Hinge, 40f), 0.45f + 0.06f * n, 0.72f - 0.03f * n);
                    if (n % 2 == 0) LR2LevoSounds.Snap(Near(Hinge, 32f), 0.65f + 0.05f * n);
                    if (n == 3) LR2LevoSounds.Groan(Near(Hinge, 22f), 0.42f);
                    Sparks(Hinge + new Vector3(n % 3, 0f, -n % 2), 8f);
                    Rumble(new Vector3(0f, 0f, 10f), 0.10f + 0.03f * n, 130f);
                });
            }
            _line.At(Track.Free + 0.1f, live => { if (live) { LR2LevoSounds.Snap(Near(Hinge, 24f), 0.4f); LR2LevoSounds.Gust(Near(new Vector3(-10f, 60f, 20f), 12f), 1f); DustTrail(0f); } });
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                _line.At(Track.Free + s_tears[i], live =>
                {
                    if (!live) return;
                    LR2LevoSounds.Snap(Near(On(2 - n, Track.Free + s_tears[n], Vector3.zero), 22f), 0.42f - 0.03f * n);
                    LR2StackSounds.Crash(Near(On(2 - n, Track.Free + s_tears[n], Vector3.zero), 30f), 0.9f, 0.5f);
                    Rumble(new Vector3(0f, 0f, 10f), 0.22f, 130f);
                    DustTears(n, 0f);
                });
            }
            _line.At(Track.Lands[0] - 1.3f, live => { if (live) LR2LevoSounds.Gust(LR2.Audio.LR2Audio.ListenerPosition + Vector3.up * 8f, 1f); });
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                _line.At(Track.Lands[i], live => Lands(n, live));
            }
            _line.At(FrameLands, live =>
            {
                foreach (var go in _solid[4]) go.SetActive(true);
                _links[1].SetActive(true);
                if (!live) return;
                LR2LevoSounds.Crash(new Vector3(0f, 5f, 1f), 1f, 0.7f);
                Sparks(Span[0], 3f); Sparks(Span[3], 3f);
                Rumble(new Vector3(0f, 0f, 4f), 0.35f, 70f);
            });
            _line.At(RampLands, live =>
            {
                CityEventHost.Clear(RampPlace, 3.5f, !_replay && live, _by, 1f);
                foreach (var go in _solid[3]) go.SetActive(true);
                _links[0].SetActive(true);
                if (!live) return;
                LR2StackSounds.Crash(RampFoot, 0.9f, 0.8f);
                LR2Fallout.Drop(new LR2Fallout.Blow { at = new Vector3(RampFoot.x, 0.1f, 8f), along = Vector3.forward * 2f, push = Vector3.forward, kind = LR2Fallout.Kind.Concrete, power = 0.4f, wide = 1f, seed = _seed * 4 + 3, ownDust = true }, 0f, false, _by);
                Rumble(RampFoot, 0.25f, 40f);
            });
            _line.At(Track.Lands[2] + 2.2f, live => { if (live) { LR2LevoSounds.Groan(new Vector3(-2f, 3f, 18f), 0.8f); LR2BreakSounds.Crumble(new Vector3(-2f, 2f, 5f), 6f, SurfaceType.Concrete); } });
            _line.At(Track.Lands[2] + 4.5f, live => { if (live) { LR2LevoSounds.Groan(new Vector3(-6f, 5f, 0f), 1.05f); LR2BreakSounds.Crumble(new Vector3(0f, 2f, 18f), 4f, SurfaceType.Concrete); } });
        }

        /// <summary>A sound 100 m up would be lost: it is played on the way there, so far from the ear.</summary>
        private static Vector3 Near(Vector3 at, float metres)
        {
            Vector3 ear = LR2.Audio.LR2Audio.ListenerPosition, d = at - ear;
            return d.magnitude <= metres ? at : ear + d.normalized * metres;
        }

        private static void Sparks(Vector3 at, float size)
        {
            var lib = LR2FxLibrary.Instance;
            if (lib != null && lib.packSparks != null) PackFx.Spawn(lib.packSparks, at, Quaternion.LookRotation(Vector3.down + Vector3.forward * 0.2f), size, 2.5f);
        }

        private void Lands(int n, bool live)
        {
            var f = CityPlan.Event("A" + (n + 1));
            bool kills = live && !_replay;
            CityEventHost.Clear(f, 5.5f, kills, _by, 1.5f);
            _heaps[n].SetActive(true);
            foreach (var go in _solid[n]) go.SetActive(true);
            if (n == 0) CityEventHost.Power(Mathf.Max(0f, _began + Track.Lands[0]));      // below zero would switch it on again
            if (n == 2)
            {
                CityEventHost.CrossingFlag(true);
                LR2RainImpacts.Invalidate(new Bounds(new Vector3(-2f, 4f, 19f), new Vector3(20f, 14f, 50f)));
            }
            if (!live) return;
            Vector3 at = f.Centre;
            LR2LevoSounds.Crash(at + Vector3.up, 1f, 0.62f - 0.06f * n);
            LR2StackSounds.Crash(at + Vector3.up, 1f, 0.55f);
            LR2StackSounds.Crash(Near(at, 14f), 1f, 0.42f);
            for (int i = 0; i < 4; i++) Sparks(at + new Vector3(-4f + 2.6f * i, 3f, (i % 2) * 4f - 2f), 4f);
            Rumble(at, 1f, 150f);
            LR2Fallout.Drop(new LR2Fallout.Blow { at = new Vector3(at.x, 0.05f, at.z), along = Vector3.back * (f.Size.y * 0.42f), push = Vector3.back, kind = LR2Fallout.Kind.Concrete, power = 0.95f, wide = f.Size.x * 0.45f, seed = _seed * 4 + n, ownDust = true }, 0f, false, _by);
            DustLands(n, 0f);
            if (!_replay) GameEvents.RaiseNoise(_by, at + Vector3.up, 90f, NoiseType.Explosion, "collapse");
        }

        // ------------------------------------------------------------------------------------------------ dust: planned from the seed, so many seconds ago

        /// <summary>Everything of it that still hangs in the air so many seconds after the bolt.</summary>
        private void Dust(float since)
        {
            for (int i = 0; i < Jerks.Length; i++) if (since > Jerks[i]) DustJerk(i, since - Jerks[i]);
            if (since > LetsGo) DustTips(since - LetsGo);
            if (since > Track.Free + 0.1f) DustTrail(since - Track.Free - 0.1f);
            for (int i = 0; i < 3; i++) if (since > Track.Free + s_tears[i]) DustTears(i, since - Track.Free - s_tears[i]);
            for (int i = 0; i < 3; i++) if (since > Track.Lands[i]) DustLands(i, since - Track.Lands[i]);
        }

        private float R(int k, float a, float b) => Mathf.Lerp(a, b, LR2ShellMesh.Rnd(_seed, k, 4261));

        private void DustJerk(int n, float ago)
        {
            float born = Time.time - ago;
            for (int i = 0; i < 9; i++)
            {
                int k = n * 40 + i;
                // out of the joint between the storeys, along both faces that look at the street
                Vector3 p = i % 2 == 0 ? new Vector3(HalfX, R(k, -8f, -2f), R(k + 9, -HalfZ, HalfZ)) : new Vector3(R(k + 9, -HalfX, HalfX), R(k, -8f, -2f), -HalfZ), out_ = i % 2 == 0 ? new Vector3(1f, 0f, -0.2f) : new Vector3(0.2f, 0f, -1f);
                LR2CityDust.Add(new LR2CityDust.Puff
                {
                    from = On(0, Jerks[n], p), speed = out_ * R(k + 20, 4f, 9f), slows = 0.8f, born = born, life = 9f, small = 1.4f, big = R(k + 5, 6f, 10f), grows = 1.6f, rise = 0f, sinks = R(k + 6, 1.2f, 2.8f),
                    alpha = 0.62f, hold = 1.2f, thins = 2.6f, shade = R(k + 7, 0.8f, 1.05f), colour = LR2CityDust.Dirt, look = (uint)(k * 7919 + _seed)
                });
            }
            for (int i = 0; i < 34 + 5 * n; i++) Shard(n * 200 + i, i % 3, Jerks[n], born, 1f);
        }

        private void Shard(int k, int part, float at, float born, float force)
        {
            bool east = LR2ShellMesh.Rnd(_seed, k, 71) < 0.5f;
            Vector3 p = east ? new Vector3(HalfX + 0.3f, R(k + 1000, -7f, 7f), R(k + 1100, -HalfZ, HalfZ)) : new Vector3(R(k + 1100, -HalfX, HalfX), R(k + 1000, -7f, 7f), -HalfZ - 0.3f);
            Vector3 out_ = east ? Vector3.right : Vector3.back;
            LR2CityDust.Add(new LR2CityDust.Shard
            {
                from = On(part, at, p), speed = out_ * R(k + 1200, 0.5f, 6f) * force + new Vector3(R(k + 1300, -1f, 1f), R(k + 1400, -1f, 2f), R(k + 1500, -1f, 1f)), born = born + R(k + 1600, 0f, 0.7f), size = R(k + 1700, 0.14f, 0.5f),
                floor = 0.1f, turns = R(k + 1800, 4f, 13f)
            });
        }

        private void DustTips(float ago)
        {
            float born = Time.time - ago;
            // the edge is ground up: storey after storey bursts out of the side it leans to
            for (int i = 0; i < 46; i++)
            {
                float t = 4.1f * i / 46f;
                int k = 3000 + i;
                Vector3 out_ = Quaternion.Euler(0f, R(k, 60f, 190f), 0f) * Vector3.forward;
                Vector3 at = Hinge + new Vector3(R(k + 60, -6f, 3f), -0.7f * t + R(k + 70, -3f, 3f), R(k + 80, -3f, 5f));
                LR2CityDust.Add(new LR2CityDust.Puff
                {
                    from = at, speed = out_ * R(k + 90, 5f, 14f) + Vector3.down * 2f, slows = 1.1f, born = born + t, life = 15f, small = 2f, big = R(k + 100, 10f, 18f), grows = 2f, rise = 1.5f, sinks = R(k + 110, 1f, 4f),
                    alpha = 0.85f, hold = 3f, thins = 4f, shade = R(k + 120, 0.72f, 1.05f), colour = i % 5 == 0 ? LR2CityDust.Dark : LR2CityDust.Dirt, look = (uint)(k * 7919 + _seed)
                });
            }
            for (int i = 0; i < 260; i++) { float t = 4.4f * i / 260f; Shard(2000 + i, i % 3, LetsGo + t, born + t, 1.5f); }
        }

        /// <summary>Where it breaks on its way: the joint of a section bursts, floors spill out.</summary>
        private void DustTears(int n, float ago)
        {
            float born = Time.time - ago, t = Track.Free + s_tears[n];
            int part = 2 - n;
            Track.At(part, t + 0.05f, out Vector3 a, out Quaternion q, out _);
            Track.At(part, t, out Vector3 b, out _, out _);
            Vector3 way = (a - b) / 0.05f;
            for (int i = 0; i < 28; i++)
            {
                int k = 12000 + n * 100 + i;
                Vector3 out_ = q * new Vector3(R(k, -1f, 1f), 0f, R(k + 20, -1f, 1f)).normalized;
                LR2CityDust.Add(new LR2CityDust.Puff
                {
                    from = b + q * new Vector3(R(k + 40, -6f, 6f), -7.4f, R(k + 60, -5f, 5f)), speed = way * R(k + 80, 0.35f, 0.75f) + out_ * R(k + 100, 4f, 13f), slows = 0.9f, born = born + R(k + 120, 0f, 0.25f), life = 12f,
                    small = 3.5f, big = R(k + 140, 9f, 16f), grows = 1f, sinks = R(k + 160, 1f, 3f), alpha = 0.85f, hold = 2f, thins = 3f, shade = R(k + 180, 0.75f, 1.05f), colour = i % 3 == 0 ? LR2CityDust.Dark : LR2CityDust.Dirt, look = (uint)(k * 7919 + _seed)
                });
            }
            for (int i = 0; i < 70; i++)
            {
                int k = 13000 + n * 100 + i;
                LR2CityDust.Add(new LR2CityDust.Shard
                {
                    from = b + q * new Vector3(R(k, -6f, 6f), -7f, R(k + 211, -5f, 5f)), speed = way * R(k + 311, 0.5f, 0.9f) + new Vector3(R(k + 411, -9f, 9f), R(k + 511, -3f, 7f), R(k + 611, -9f, 9f)), born = born, size = R(k + 711, 0.2f, 0.75f), floor = 0.1f, turns = R(k + 811, 3f, 10f)
                });
            }
        }
        private static readonly float[] s_tears = { 0.7f, 1.5f, 2.1f };

        /// <summary>What it draws behind it through the air.</summary>
        private void DustTrail(float ago)
        {
            float born = Time.time - ago, all = Track.Lands[2] - Track.Free - 0.3f;
            for (int i = 0; i < 190; i++)
            {
                float t = all * i / 190f;
                int k = 5000 + i, part = i % 3;
                if (Track.Free + 0.1f + t > Track.Lands[part] - 0.1f) continue;
                float end = part == 0 ? -1f : i % 2 == 0 ? 1f : -1f;
                LR2CityDust.Add(new LR2CityDust.Puff
                {
                    from = On(part, Track.Free + 0.1f + t, new Vector3(R(k, -6f, 6f), end * 7f, R(k + 100, -5f, 5f))), speed = new Vector3(R(k + 200, -3f, 5f), -9f, R(k + 300, -5f, 2f)), slows = 1.0f, born = born + t,
                    life = 13f, small = 4.5f, big = R(k + 400, 10f, 17f), grows = 0.9f, rise = 0f, sinks = R(k + 500, 0.6f, 2f), alpha = 0.62f, hold = 1.6f, thins = 2.8f, shade = R(k + 600, 0.75f, 1.05f),
                    colour = i % 13 == 0 ? LR2CityDust.Dark : LR2CityDust.Dirt, look = (uint)(k * 7919 + _seed)
                });
            }
        }

        private void DustLands(int n, float ago)
        {
            float born = Time.time - ago;
            var f = CityPlan.Event("A" + (n + 1));
            Vector3 c = f.Centre;
            int key = 7000 + n * 700;
            if (n == 0) LR2CityDust.Front(born);
            // up, over the blow
            for (int i = 0; i < (LR2DustSim.HasCity ? 0 : 20); i++)
            {
                float h = i / 19f;
                LR2CityDust.Add(new LR2CityDust.Puff
                {
                    from = c + new Vector3(R(key + i, f.x0 - c.x, f.x1 - c.x), 1.5f, R(key + i + 30, f.z0 - c.z, f.z1 - c.z)), speed = new Vector3(R(key + i + 60, -4f, 4f), Mathf.Lerp(3f, 24f, h), R(key + i + 90, -4f, 4f)), slows = 1.5f,
                    born = born + 0.05f * h, life = Mathf.Lerp(20f, 32f, h), small = 4f, big = R(key + i + 120, 13f, 20f), grows = 1.7f, rise = 2f, sinks = R(key + i + 150, 0.15f, 0.5f), alpha = 0.92f, hold = 7f, thins = 8f,
                    shade = R(key + i + 180, 0.78f, 1.06f), colour = LR2CityDust.Dirt, look = (uint)((key + i) * 7919 + _seed)
                });
            }
            // the front: a wall as high as a house, down the avenue both ways, and from the crossing down the street
            void Run(int id, Vector3 from, Vector3 way, Vector3 beside, float half, float reach)
            {
                int m = key + 200 + id * 60, q = id % 30;
                float lane = (q % 3 - 1) * 0.62f, up = (q / 3) % 2, back = (q / 6) / 4f;       // four ranks, the first the fastest
                float speed = reach / 2.7f * Mathf.Lerp(1f, 0.35f, back) * R(m, 0.85f, 1.08f);
                LR2CityDust.Add(new LR2CityDust.Puff
                {
                    from = from + beside * (lane * half + R(m + 1, -1.5f, 1.5f)) + Vector3.up * (up > 0.5f ? R(m + 2, 5f, 8f) : 2f), speed = way * speed, slows = 2.7f, born = born + 0.25f * back, life = Mathf.Lerp(26f, 40f, R(m + 3, 0f, 1f)),
                    small = 4.5f, big = R(m + 4, 11f, 16f), grows = 1.5f, rise = up > 0.5f ? 3.5f : 0.6f, sinks = 0.10f, alpha = 0.95f, hold = 9f, thins = 9f, shade = R(m + 5, 0.80f, 1.08f), colour = LR2CityDust.Dirt, look = (uint)(m * 7919 + _seed)
                });
            }
            if (LR2DustSim.HasCity) return;        // the simulation has the front
            if (n == 0) for (int q = 0; q < 24; q++) Run(q, new Vector3(0f, 0f, f.z1 - 2f), Vector3.forward, Vector3.right, 14f, 55f);
            if (n == 1) for (int q = 0; q < 12; q++) Run(q + 30, new Vector3(0f, 0f, f.z0), Vector3.back, Vector3.right, 14f, 18f);
            if (n == 2)
            {
                for (int q = 0; q < 24; q++) Run(q + 60, new Vector3(0f, 0f, f.z0 + 1f), Vector3.back, Vector3.right, 14f, 58f);
                for (int q = 0; q < 24; q++) Run(q + 90, new Vector3(f.x1 + 2f, 0f, 1f), Vector3.right, Vector3.forward, 8f, 52f);
                for (int q = 0; q < 24; q++) Run(q + 120, new Vector3(f.x0 - 1f, 0f, 1f), Vector3.left, Vector3.forward, 8f, 50f);
            }
        }
    }
}

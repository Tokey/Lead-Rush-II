using System.Collections;
using System.Collections.Generic;
using LR2.World.City;
using Unity.Collections;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    // B426 (round 2, lane d): the dust front of the city's tower is the same simulation in a box over the whole map: 154 x 77 x 154 m on cells of
    // 1.6 m, the dust on 0.8 m. It rolls down the streets between the house fronts, throws lobes and is lit by sun, sky, fires and flashes. A cloud and
    // a set of working textures of its own; made only where the city's events are. Everything in it follows from the moment the tower began to go
    // (LR2CityTower.Airs), so a replay or a late guest gets the same front, run through again in long steps.
    public sealed partial class LR2DustSim
    {
        private const float CityCell = 0.8f;
        private static readonly Vector4 CitySky = new Vector4(2.3f, 2.0f, 1.86f, 1f);         // much of the light in such a wall has gone through it many times
        private static readonly Vector3 CityMiddle = new Vector3(0f, 0f, 12f);

        private LR2DustCloud _city;
        private LR2DustCloud.Tools _cityTools;
        private ComputeBuffer _cityLevel;
        private Vector3 _cityCorner;
        private CommandBuffer _cityCmd;
        private readonly List<LR2DustPlan.Puff> _cityPuffs = new List<LR2DustPlan.Puff>(256);
        private int _cityNext;
        private float _cityBegan = City.CityEvent.Never, _cityWas, _cityLit;
        private bool _cityMade;
        private Seen _citySeen;
        private readonly Vector4[] _cityLampPos = new Vector4[LR2DustCloud.Lamps], _cityLampColor = new Vector4[LR2DustCloud.Lamps];
        private double _citySpent;
        private float _cityLampMost, _cityNight;
        private bool _citySaid;
        private const float CityLamp = 0.10f;

        /// <summary>The simulation draws the front: the city's own fog and puffs keep to what is left over.</summary>
        internal static bool HasCity => Instance != null && Instance._cityTools != null && !Away;

        /// <summary>The tower began to go at this <see cref="Time.time"/>; <see cref="City.CityEvent.Never"/>: it stands.</summary>
        internal static void CityFall(float began)
        {
            var s = Instance;
            if (s == null) { s_cityEarly = began; return; }
            s._cityBegan = began;
            s._cityPuffs.Clear();
            s._cityNext = 0;
            if (began != City.CityEvent.Never) { LR2CityTower.Airs(began, s._cityPuffs); s._cityPuffs.Sort((a, b) => a.from.CompareTo(b.from)); }
            if (s._city != null && s._city.Alive) s._city.End();
            if (s._citySeen != null) s._citySeen.on = false;
        }
        private static float s_cityEarly = City.CityEvent.Never;

        internal static string DescribeCity()
        {
            var s = Instance;
            if (s == null || s._city == null) return "no simulated front";
            var c = s._city;
            return System.FormattableString.Invariant($"front: {(c.Alive ? "in the air" : "none")}, {c.Steps} steps, {c.Worked / 1000} thousand cells, thickest {c.Thickest:0.00} 1/m, dust {c.All:0} m2, {s._citySpent:0.00} ms of the main thread");
        }

        private IEnumerator CityMake()
        {
            var n = _tools.n;
            var levelN = new Vector3Int(n.x * 2, n.y * 2, n.z * 2);
            float cell = CityCell * 96f / n.x;       // the lower quality has fewer cells for the same box
            _cityCorner = new Vector3(CityMiddle.x - levelN.x * cell * 0.5f, -6f * cell, CityMiddle.z - levelN.z * cell * 0.5f);
            var bits = new uint[(levelN.x * levelN.y * levelN.z + 31) / 32];
            var boxes = new NativeArray<OverlapBoxCommand>(Batch, Allocator.Persistent);
            var hits = new NativeArray<ColliderHit>(Batch, Allocator.Persistent);
            var now = new List<int>(16384); var next = new List<int>(65536);
            var clock = System.Diagnostics.Stopwatch.StartNew();     // so much of a frame, more when nobody plays yet
            float low = 13.5f;       // above it nothing has a collider: there the house fronts are where the plan says
            void Put(int x, int y, int z) { int i = x + levelN.x * (y + levelN.y * z); bits[i >> 5] |= 1u << (i & 31); }
            for (int z = 0; z < levelN.z; z++)
            {
                for (int y = 0; y < levelN.y; y++)
                    for (int x = 0; x < levelN.x; x++)
                    {
                        Vector3 p = _cityCorner + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * cell;
                        if (Outside(p)) Put(x, y, z);
                    }
                if (clock.ElapsedMilliseconds >= 3) { yield return null; clock.Restart(); }
            }
            for (int z = 0; z < levelN.z; z += 8) for (int y = 0; y < levelN.y; y += 8) for (int x = 0; x < levelN.x; x += 8) if (_cityCorner.y + y * cell < low) now.Add(Pack(x, y, z));
            for (int size = 8; size >= 1; size /= 2)
            {
                next.Clear();
                for (int start = 0; start < now.Count; start += Batch)
                {
                    int m = Mathf.Min(Batch, now.Count - start);
                    float half = size * cell * 0.5f;
                    for (int k = 0; k < m; k++)
                    {
                        int p = now[start + k];
                        boxes[k] = new OverlapBoxCommand(_cityCorner + new Vector3(p & 1023, (p >> 10) & 1023, p >> 20) * cell + Vector3.one * half, Vector3.one * (size == 1 ? half * 0.55f : half), Quaternion.identity, s_query);
                    }
                    OverlapBoxCommand.ScheduleBatch(boxes.GetSubArray(0, m), hits.GetSubArray(0, m), 128, 1).Complete();
                    for (int k = 0; k < m; k++)
                    {
                        if (!Hit(hits[k])) continue;
                        int p = now[start + k];
                        if (size == 1) { Put(p & 1023, (p >> 10) & 1023, p >> 20); continue; }
                        int h = size / 2;
                        for (int c = 0; c < 8; c++) next.Add(p + Pack((c & 1) * h, ((c >> 1) & 1) * h, (c >> 2) * h));
                    }
                    if (clock.ElapsedMilliseconds >= 3) { yield return null; clock.Restart(); }
                }
                (now, next) = (next, now);
            }
            boxes.Dispose(); hits.Dispose();
            _cityLevel = new ComputeBuffer(bits.Length, 4) { name = "LR2 city dust level" };
            _cityLevel.SetData(bits);
            var tools = new LR2DustCloud.Tools(_compute, n) { level = _cityLevel, levelN = levelN, levelCorner = _cityCorner, levelCell = cell, noise = _noise };
            yield return null;
            _city = new LR2DustCloud(tools) { Heavy = 0.55f };
            _citySeen = new Seen { mean = new uint[_city.sums.count], got = new uint[_city.sums.count], answer = CityAnswered };
            _cityCmd = new CommandBuffer { name = "LR2 city dust front" };
            yield return null;
            _cityTools = tools;
            if (s_cityEarly != City.CityEvent.Never) { CityFall(s_cityEarly); s_cityEarly = City.CityEvent.Never; }
            Debug.Log(System.FormattableString.Invariant($"[LR2] CITY dust front: {n.x} x {n.y} x {n.z} cells of {cell * 2f:0.0} m made, {Time.timeSinceLevelLoad:0.0} s after the map"));
        }


        /// <summary>Inside a house or under the street, by the plan: for what has no collider.</summary>
        private static bool Outside(Vector3 p)
        {
            float x = Mathf.Abs(p.x), z = Mathf.Abs(p.z);
            bool play = x < 44f && z < 48f;
            if (!play && p.y < 0f) return true;
            if (x < CityPlan.AvenueFront || z < CityPlan.StreetFront) return false;
            if (!play) return true;
            if (p.y < 13.5f) return false;
            // the diner is low and the steel frame open: the air over them is free
            return !(p.x > 13f && p.x < 44f && p.z > -48f && p.z < -14f);
        }

        /// <summary>Its step of this frame. True while it is in the air.</summary>
        private bool CityTick()
        {
            if (!_cityMade)
            {
                if (CityEventHost.Instance == null) return false;
                _cityMade = true;
                StartCoroutine(CityMake());
            }
            if (_cityTools == null || _cityBegan == City.CityEvent.Never || Away) return false;
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
            float now = Now, birth = _cityBegan + LR2CityTower.LetsGo + 1f;
            if (now < birth || now > birth + 78f) { if (_city.Alive) _city.End(); if (!Killcam) _citySeen.on = false; return false; }
            var cmd = _cityCmd;
            cmd.Clear();
            Vector4 sun = Shader.GetGlobalVector(IdWorldSunDir);
            sun.w = _cityTools.levelCell;
            bool jumped = now < _cityWas - 0.05f || now > _cityWas + 1.5f;
            _cityWas = now;
            if (!_city.Alive || jumped)
            {
                if (_city.Alive) _city.End();
                _cityNext = 0;
                _city.Begin(cmd, new Vector3(CityMiddle.x, 0f, CityMiddle.z), _cityCorner.y + 6f * _cityTools.levelCell, 2, birth, sun, LR2CityTower.DustColour);
                if (now - birth > 0.6f)
                {
                    float land = _cityBegan + LR2CityTower.Track.Lands[0];
                    var b = new Bounds();
                    if (now > land) { b.SetMinMax(new Vector3(-62f, -2f, -58f), new Vector3(62f, 34f, 84f)); _city.Room(b); }
                    b.SetMinMax(new Vector3(-28f, 0f, -8f), new Vector3(16f, 70f, 46f)); _city.Room(b);
                    _city.Past(birth);
                }
            }
            while (_cityNext < _cityPuffs.Count && _cityPuffs[_cityNext].from <= now + 0.02f)
            {
                var p = _cityPuffs[_cityNext++];
                p.radius = Mathf.Max(p.radius, _city.Cell * 0.85f);
                _city.Give(p);
            }
            float age = now - (_cityBegan + LR2CityTower.Track.Lands[2]);
            _city.Fades = LR2CityTower.Fading(age);
            Vector3 wind = AirSpeed() * 0.6f;
            int lamps = CityLamps();
            bool ask = false;
            if (_city.Behind)
            {
                _city.CatchUp(cmd, now, 10, wind, sun, lamps, _cityLampPos, _cityLampColor);
                ask = !_city.Behind;
            }
            else
            {
                float lag = now - _city.Clock;
                if (lag > 2f) { _city.Skip(now - 1f); lag = 1f; }
                int every = age < 5f ? 1 : age < 14f ? 2 : 4;
                bool film = FixedStep > 0f;
                if (film ? lag > every * FixedStep * 0.98f : (_frame + Time.frameCount) % every == 0 && lag > 0.0005f || lag > 0.12f)
                {
                    float most = every * Mathf.Max(FixedStep, 0.001f);
                    int steps = film ? Mathf.Max(1, (int)(lag / most + 0.02f)) : lag > 0.12f ? 2 : 1;
                    float dt = film ? most : Mathf.Min(lag / steps, 0.15f);
                    for (int k = 0; k < steps; k++)
                    {
                        bool last = k == steps - 1;
                        ask = last && (_city.Steps % 3 == 0 || _city.Steps < 6);
                        _city.Step(cmd, dt, wind, sun, lamps, _cityLampPos, _cityLampColor, last, ask);
                    }
                }
                else if (lamps > 0 && Time.time - _cityLit < 0.1f) _city.Flash(cmd, lamps, _cityLampPos, _cityLampColor);
            }
            Graphics.ExecuteCommandBuffer(cmd);
            if (ask) { _citySeen.asked.Enqueue(_city.Turn); AsyncGPUReadback.Request(_city.sums, _citySeen.answer); if (FixedStep > 0f) AsyncGPUReadback.WaitAllRequests(); }
            _citySpent = Spent(from);
            return true;
        }

        private void CityAnswered(AsyncGPUReadbackRequest r)
        {
            var s = _citySeen;
            if (Instance != this || s == null) return;
            int turn = s.asked.Count > 0 ? s.asked.Dequeue() : -1;
            if (r.hasError || !_city.Alive || _city.Turn != turn) return;
            r.GetData<uint>().CopyTo(s.got);
            _city.Answer(s.got);
            if (Killcam) return;
            (s.mean, s.got) = (s.got, s.mean);
            s.on = true;
            s.corner = _city.Corner;
            s.block = _city.Cell * 4f;
            s.at = Time.time;
        }

        /// <summary>The fires, lamps and flashes near the eye: those are the ones it sees through the dust.</summary>
        private int CityLamps()
        {
            _cityNight = 1f - Mathf.SmoothStep(0f, 1f, (((Vector4)Shader.GetGlobalVector(IdWorldSky)).y - 500f) / 3000f);      // under a storm the sky gives little: the air round it is as bright as this makes it
            int n = 0;
            Vector4 blast = Shader.GetGlobalVector(IdFlashPos);
            if (blast.w > 0f) { _cityLampPos[n] = blast; _cityLampColor[n++] = Shader.GetGlobalVector(IdFlashColor); _cityLit = Time.time; }
            Vector3 eye = LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewPosition : Vector3.zero;
            if (_alive == 0) LR2DustLights.Tick(new Vector3(Mathf.Clamp(eye.x, -30f, 30f), 0.5f, Mathf.Clamp(eye.z, -40f, 45f)));
            int all = LR2DustLights.Copy(_cityLampPos, _cityLampColor, n);
            // cells of this size smear a fire over a whole house: it may glow in the dust, not burn there
            for (int i = n; i < all; i++) { Vector4 c = _cityLampColor[i]; float most = Mathf.Max(c.x, Mathf.Max(c.y, c.z)); _cityLampMost = Mathf.Max(_cityLampMost, most); _cityLampColor[i] = c * (Mathf.Lerp(CityLamp, 3f * CityLamp, _cityNight) * Mathf.Min(1f, 150000f / Mathf.Max(most, 1f))); }
            return all;
        }

        private void CityPaint(Vector4 light, Vector4 sun, Vector4 sky)
        {
            if (Away || _city == null || !_city.Alive || _city.Behind || _city.Steps == 0 || _city.Worked == 0 || _cityBegan == City.CityEvent.Never) return;
            int slot = -1;
            for (int i = 0; i < Clouds && slot < 0; i++) if (_frontBox[i].w <= 0f) slot = i;
            PaintOne(_city, Clouds, slot, light, sun, Vector4.Scale(Vector4.Scale(sky, CitySky), Vector4.Lerp(Vector4.one, new Vector4(4.4f, 4.6f, 4.4f, 1f), _cityNight)));
            if (!_citySaid) { _citySaid = true; Debug.Log(System.FormattableString.Invariant($"[LR2] CITY dust front in the air: sky {sky.x:0}, {sky.y:0}, {sky.z:0}, sun {light.x:0}, brightest lamp {_cityLampMost:0}, night {_cityNight:0.00}")); }
        }

        private float CityDeep(Vector3 a, Vector3 b)
        {
            var s = _citySeen;
            if (s == null || !s.on || Time.time - s.at > 12f) return 0f;
            return Along(s, _city.Cells, a, b) * Mathf.Exp(-(Time.time - s.at) * 0.08f);
        }

        private void CityRelease()
        {
            _city?.Release();
            _cityTools?.Release();
            _cityLevel?.Release();
            _cityCmd?.Release();
            _city = null; _cityTools = null; _cityLevel = null;
        }
    }
}

// B354 follow-on: the legs of the game on a made-up skeleton, outside Unity. See legsim.csproj.
//   off      the switches of the follow-on are off (the legs of before)
//   noclips  without the own takes (the public build)
//   trace    a few scenes printed every third frame
//   bias=x   -lr2HipBias
// Exit code 1 when a limit of the table is not met.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using LR2.Characters;
using LR2.Core;
using LR2.World;
using UnityEngine;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
bool off = args.Contains("off"), traced = args.Contains("trace");
LR2Anim.MoveFlow = !off;
LR2Anim.Stairs = !off;
if (args.Contains("noflow")) LR2Anim.MoveFlow = false;
foreach (var a in args) if (a.StartsWith("bias=")) LR2RunFlags.HipBias = float.Parse(a.Substring(5));

// the data: the open takes from this checkout, the own takes (licensed, not in git) from this or an outer one
static string Up(string relative)
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        if (File.Exists(Path.Combine(d.FullName, relative))) return Path.Combine(d.FullName, relative);
    for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null; d = d.Parent)
        if (File.Exists(Path.Combine(d.FullName, relative))) return Path.Combine(d.FullName, relative);
    return null;
}
Resources.Dir1 = Up("Assets/LR2/Resources/LR2/lr2_legs.bytes");
Resources.Dir2 = args.Contains("noclips") ? null : Up("Assets/LR2/Data/KinemationDerived/Resources/LR2/lr2_legs_clips.bytes");
if (Resources.Dir1 == null) { Console.WriteLine("no leg data: run from inside the repository"); return 2; }
while (LR2LegData.Get() == null) System.Threading.Thread.Sleep(20);
var data = LR2LegData.Get();
Console.WriteLine($"{(off ? "OFF (before)" : "ON")}{(Resources.Dir2 == null ? ", no own takes" : ", own takes")}; top ahead/aside/back stand {data.TopAhead[0]:0.00}/{data.TopAside[0]:0.00}/{data.TopBack[0]:0.00} crouch {data.TopAhead[1]:0.00}/{data.TopAside[1]:0.00}/{data.TopBack[1]:0.00}");

var BF = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
const float dt = 1f / 60f;
var fails = new List<string>();

Vector2 Dir(float deg) => new Vector2(MathF.Sin(deg * MathF.PI / 180), MathF.Cos(deg * MathF.PI / 180));
Vector2 Z = default;

Result Run(string name, Func<float, Cmd> script, float dur, float from, bool print = false, float mark = -1f)
{
    var sc = new SoldierController();
    Transform T(Transform p, Vector3 l) => new Transform { parent = p, localPosition = l };
    var hips = T(null, new Vector3(0, 0.95f, 0));
    var spine = T(hips, new Vector3(0, 0.1f, 0));
    var chest = T(spine, new Vector3(0, 0.15f, 0));
    var upper = T(chest, new Vector3(0, 0.15f, 0));
    var head = T(upper, new Vector3(0, 0.3f, 0));
    var b = sc.Animator.b;
    b[HumanBodyBones.Hips] = hips; b[HumanBodyBones.Spine] = spine; b[HumanBodyBones.Chest] = chest; b[HumanBodyBones.UpperChest] = upper; b[HumanBodyBones.Head] = head;
    var bones = new List<Transform> { hips };
    var bindPos = new List<Vector3> { new Vector3(0, 0.95f, 0) };
    for (int s = 0; s < 2; s++)
    {
        float side = s == 0 ? -0.1f : 0.1f;
        var th = T(hips, new Vector3(side, -0.04f, 0)); var sh = T(th, new Vector3(0, -0.42f, 0.005f)); var ft = T(sh, new Vector3(0, -0.40f, -0.005f)); var to = T(ft, new Vector3(0, -0.08f, 0.13f));
        b[s == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg] = th; b[s == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg] = sh;
        b[s == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot] = ft; b[s == 0 ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes] = to;
        foreach (var x in new[] { th, sh, ft, to }) { bones.Add(x); bindPos.Add(x.position); }
    }
    var binds = new List<Matrix4x4>();
    for (int i = 0; i < bones.Count; i++) { var m = new Matrix4x4 { p = bindPos[i], rotation = Quaternion.identity }; binds.Add(m.inverse); }
    sc.skins.Add(new SkinnedMeshRenderer { bones = bones.ToArray(), sharedMesh = new Mesh { bindposes = binds.ToArray() } });

    var mv = sc.Movement;
    var legs = new LR2Legs { gameObject = new GameObject(), transform = new Transform() };
    legs.Configure(sc);
    var feet = (Array)typeof(LR2Legs).GetField("_feet", BF).GetValue(legs);
    object F(string n) => typeof(LR2Legs).GetField(n, BF)?.GetValue(legs);
    object FF(int s, string n) => feet.GetValue(s).GetType().GetField(n).GetValue(feet.GetValue(s));
    var late = typeof(LR2Legs).GetMethod("LateUpdate", BF);

    var r = new Result { name = name };
    Vector3 vel = default, pos = default;
    var first = script(0f);
    pos.z = first.startZ;
    float prog = 0.5f, cachedV = 0, desiredV = 0, smoothing = 6.5f;
    bool wasIdle = true, wasSprint = false;
    int n = 0, plants0 = 0, both = 0, over5 = 0, downN = 0, contactN = 0, onTread = 0, inTread = 0, matchN = 0;
    double downWay = 0, matchSum = 0, hipSum = 0;
    float prevYaw = float.NaN, prevFrame = -1f;
    var prevToe = new Vector3[2]; var prevLow = new bool[2]; var wasNail = new bool[2];
    Vector3 prevHips = default, prevPos = default; bool havePrev = false;
    var prevJoint = new Quaternion[7]; bool haveJoint = false;

    for (int fr = 0; fr * dt < dur - 1e-4f; fr++)
    {
        float t = fr * dt;
        var c = script(t);
        sc.Yaw = c.yaw; Time.frameCount = fr;
        bool moving = c.input.sqrMagnitude > 0.01f;
        bool sprint = c.sprint && c.input.y > 0.35f && !c.crouch && !c.ads;
        var gait = c.crouch ? (v: 2.0f, s: 16f) : sprint ? (v: 6.1f, s: 12f) : moving ? (v: 3.5f, s: 16f) : (v: 0f, s: 6.5f);
        if (gait.v != desiredV)
        {
            if (sprint && !wasSprint) { prog = 0; cachedV = desiredV; }
            else if (wasIdle && moving && !c.crouch) { prog = 0; cachedV = desiredV; }
            desiredV = gait.v; smoothing = gait.s;
        }
        wasIdle = !moving; wasSprint = sprint;
        prog = MathF.Min(prog + dt, 0.5f);
        float u = prog / 0.5f, m1 = 0.21636686f * 0.5f, curve = (-2 * u * u * u + 3 * u * u) + (u * u * u - u * u) * m1;
        float scale = (c.ads ? 0.58f : 1f) * (c.input.y < -0.1f ? 0.82f : 1f);
        float speed = (cachedV + (desiredV - cachedV) * curve) * scale;
        var q = Quaternion.Euler(0, c.yaw, 0);
        var target = (q * new Vector3(c.input.x, 0, c.input.y)) * speed;
        vel = Vector3.Lerp(vel, target, 1 - MathF.Exp(-smoothing * dt));
        pos += vel * dt;
        pos.y = LR2Stairs.Ride(pos.z);
        mv.Velocity = vel; mv.IsMoving = moving; mv.IsAimingSlowdown = c.ads;
        mv.Stance = c.crouch ? SoldierStance.Crouching : SoldierStance.Standing; sc.IsCrouching = c.crouch;
        mv.State = sprint ? SoldierMoveState.Sprinting : moving ? SoldierMoveState.Walking : SoldierMoveState.Idle;
        legs.transform.localPosition = pos;
        hips.localPosition = pos + new Vector3(0, 0.95f, 0); hips.localRotation = q;
        spine.localPosition = new Vector3(0, 0.1f, 0); spine.localRotation = Quaternion.identity;
        chest.localPosition = new Vector3(0, 0.15f, 0); chest.localRotation = Quaternion.identity;
        upper.localPosition = new Vector3(0, 0.15f, 0); upper.localRotation = Quaternion.identity;
        upper.GetPositionAndRotation(out Vector3 upAt, out Quaternion upTurn);
        Vector3 clipHips = hips.position;
        Time.deltaTime = dt;
        late.Invoke(legs, null);

        upper.GetPositionAndRotation(out Vector3 upNow, out Quaternion upNowTurn);
        float upErr = Vector3.Distance(upAt, upNow) + Quaternion.Angle(upTurn, upNowTurn) * 0f;
        float upAngle = 1f - MathF.Min(1f, MathF.Abs(upTurn.x * upNowTurn.x + upTurn.y * upNowTurn.y + upTurn.z * upNowTurn.z + upTurn.w * upNowTurn.w));
        r.upper = MathF.Max(r.upper, MathF.Max(upErr, upAngle));

        var yawF = hips.rotation * Vector3.forward;
        float hipYaw = Mathf.DeltaAngle(c.yaw, MathF.Atan2(yawF.x, yawF.z) * 180 / MathF.PI);
        var toes = new[] { b[HumanBodyBones.LeftToes].position, b[HumanBodyBones.RightToes].position };
        bool nl = (bool)FF(0, "nailed"), nr = (bool)FF(1, "nailed");
        if (t >= from)
        {
            if (n == 0) plants0 = legs.Plants;
            n++;
            r.pelvis = MathF.Max(r.pelvis, MathF.Abs(hipYaw));
            hipSum += hipYaw;
            if (!float.IsNaN(prevYaw)) r.yawStep = MathF.Max(r.yawStep, MathF.Abs(Mathf.DeltaAngle(prevYaw, hipYaw)));
            if (havePrev) r.hipStep = MathF.Max(r.hipStep, Vector3.Distance(hips.position - pos, prevHips - prevPos));
            r.shift = MathF.Max(r.shift, Vector3.Distance(hips.position, clipHips));
            if (!nl && !nr) both++;
            r.low = MathF.Max(r.low, clipHips.y - hips.position.y);
            for (int s = 0; s < 2; s++)
            {
                var ball = (Vector3)FF(s, "ball");
                if (Vector3.Distance(toes[s], ball) > 0.05f) over5++;
                float ground = pos.y;
                if (LR2Stairs.TryTread(new Vector3(toes[s].x, pos.y, toes[s].z), out float top, out _, out _, out _, out _)) ground = top;
                float h = toes[s].y - ground;
                bool low = h < 0.026f + 0.015f;
                if (low && prevLow[s]) { downWay += new Vector2(toes[s].x - prevToe[s].x, toes[s].z - prevToe[s].z).magnitude; downN++; }
                prevLow[s] = low; prevToe[s] = toes[s];
                bool onFlight = !LR2Stairs.Present || toes[s].z > LR2Stairs.Z0 && toes[s].z < LR2Stairs.Z0 + LR2Stairs.Run;
                if (onFlight && (bool)FF(s, "nailed")) { contactN++; if (MathF.Abs(h - 0.026f) < 0.03f) onTread++; }
                if (onFlight && h - 0.026f < -0.04f) inTread++;
                if (onFlight) r.deep = MathF.Max(r.deep, 0.026f - h);
                if (LR2Stairs.Present && onFlight)
                {
                    var kneeAt = b[s == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg].position; var foot = b[s == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot].position;
                    float lies = MathF.Acos(Math.Clamp((kneeAt.y - foot.y) / Vector3.Distance(kneeAt, foot), -1f, 1f)) * 180f / MathF.PI;
                    if ((bool)FF(s, "nailed")) r.shin = MathF.Max(r.shin, lies); else r.shinAir = MathF.Max(r.shinAir, lies);
                }
                // the heel of a foot that stands: under the ankle, 10 cm below it
                var ankle = b[s == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot].position;
                if (LR2Stairs.Present && (bool)FF(s, "nailed") && ankle.z > LR2Stairs.Z0 && ankle.z < LR2Stairs.Z0 + LR2Stairs.Run &&
                    LR2Stairs.TryTread(new Vector3(ankle.x, pos.y, ankle.z), out float under, out _, out _, out _, out _))
                    r.heel = MathF.Max(r.heel, under - (ankle.y - 0.106f));
            }
            float frame = legs.PlayingFrame;
            if (!legs.Standing && frame >= 0 && prevFrame >= 0 && frame > prevFrame && frame - prevFrame < 1.4f && vel.magnitude > 1f)
            {
                int i = (int)frame;
                float own = MathF.Max(0.35f, new Vector2(data.WayX[i], data.WayZ[i]).magnitude);
                float beat = (frame - prevFrame) / (dt * data.Rate);
                matchSum += own * beat * (float)F("_stride") / vel.magnitude; matchN++;
            }
        }
        if (mark >= 0f && t >= mark && r.firstNail < 0f && (nl && !wasNail[0] || nr && !wasNail[1])) r.firstNail = t - mark;
        wasNail[0] = nl; wasNail[1] = nr;

        // the share of the twist between pelvis and upper chest that one joint carries
        {
            Quaternion D(Transform x) => x.rotation * Quaternion.Inverse(q);
            var chain = new[] { D(hips), D(spine), D(chest), D(upper) };
            float total = Quaternion.Angle(chain[0], chain[3]);
            if (t >= from && total > 8f)
            {
                float most = 0f;
                for (int k = 0; k < 3; k++) most = MathF.Max(most, Quaternion.Angle(chain[k], chain[k + 1]));
                r.share = MathF.Max(r.share, most / total);
            }
        }
        // the fastest joint turn, seen from the soldier
        {
            var joints = new[] { hips, b[HumanBodyBones.LeftUpperLeg], b[HumanBodyBones.RightUpperLeg], b[HumanBodyBones.LeftLowerLeg], b[HumanBodyBones.RightLowerLeg], b[HumanBodyBones.LeftFoot], b[HumanBodyBones.RightFoot] };
            for (int j = 0; j < joints.Length; j++)
            {
                var lq = joints[j].localRotation;
                if (j == 0) lq = Quaternion.Inverse(q) * lq;
                if (haveJoint && t >= from)
                {
                    float turned = Quaternion.Angle(prevJoint[j], lq);
                    r.joint = MathF.Max(r.joint, turned);
                    if (print && turned > 40f) Console.WriteLine($"  >> t {t:0.00} joint {new[] { "hips", "thighL", "thighR", "shinL", "shinR", "footL", "footR" }[j]} {turned:0}");
                }
                prevJoint[j] = lq;
            }
            haveJoint = true;
        }
        if (print && LR2Stairs.Present)
        {
            string Toe(int k) { var x = toes[k]; LR2Stairs.TryTread(new Vector3(x.x, pos.y, x.z), out float top, out _, out _, out _, out _); var ball = (Vector3)FF(k, "ball"); return $"{((bool)FF(k, "nailed") ? "N" : "-")} z {x.z - pos.z,5:0.00} toe-tread {x.y - 0.026f - top,5:0.00} ball-tread {ball.y - 0.026f - top,5:0.00} knee {b[k == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg].localRotation.x,5:0.00}"; }
            Console.WriteLine($"  t {t:0.00} z {pos.z:0.00} y {pos.y:0.00} pelvis {hips.position.y - pos.y - 0.95f,6:0.000} | {Toe(0)} | {Toe(1)}");
        }
        if (print && !LR2Stairs.Present && fr % 2 == 0)
        {
            var i = Quaternion.Inverse(q);
            var L = i * ((Vector3)FF(0, "ball") - pos); var R = i * ((Vector3)FF(1, "ball") - pos);
            Console.WriteLine($"  t {t:0.00} v {vel.magnitude:0.00} y {pos.y:0.00} hipYaw {hipYaw,6:0.0} frame {legs.PlayingFrame,7:0.0} nail {(nl ? 1 : 0)}{(nr ? 1 : 0)} L {L.x,5:0.00} {L.y,5:0.00} {L.z,5:0.00}  R {R.x,5:0.00} {R.y,5:0.00} {R.z,5:0.00} pelvis {hips.position.y - pos.y - 0.95f:0.000}");
        }
        prevYaw = hipYaw; prevFrame = legs.PlayingFrame; prevHips = hips.position; prevPos = pos; havePrev = true;
        legs.PutBack();
    }
    float seconds = n * dt;
    r.speed = vel.magnitude;
    r.plants = (legs.Plants - plants0) / seconds;
    r.none = both / (float)n;
    r.slide = downN > 0 ? (float)(downWay / (downN * dt)) : -1f;
    r.reach = over5 / (2f * n);
    r.match = matchN > 0 ? (float)(matchSum / matchN) : -1f;
    r.meanYaw = (float)(hipSum / n);
    r.onTread = contactN > 0 ? onTread / (float)contactN : -1f;
    r.inTread = inTread;
    return r;
}

void Head() => Console.WriteLine($"{"",-22} {"v",4} {"match",5} {"plants/s",8} {"noNail",6} {"slide",5} {"reach",5} {"hipMean",7} {"hipMax",6} {"yaw/fr",6} {"joint/fr",8} {"pelv/fr",7} {"shift",5} {"twist",5}");
void Row(Result r) => Console.WriteLine($"{r.name,-22} {r.speed,4:0.00} {(r.match < 0 ? "-" : r.match.ToString("0.00")),5} {r.plants,8:0.00} {r.none * 100,5:0}% {(r.slide < 0 ? "-" : r.slide.ToString("0.00")),5} {r.reach * 100,4:0}% {r.meanYaw,7:0.0} {r.pelvis,6:0} {r.yawStep,6:0.0} {r.joint,8:0.0} {r.hipStep * 100,7:0.0} {r.shift * 100,5:0.0} {r.share * 100,4:0}%");
var all = new Dictionary<string, Result>();
void Do(string name, Func<float, Cmd> script, float dur, float from, float mark = -1f) { var r = Run(name, script, dur, from, false, mark); all[name] = r; Row(r); }

Head();
foreach (var (label, crouch, sprint, ads) in new[] { ("walk", false, false, false), ("aim", false, false, true), ("crouch", true, false, false), ("sprint", false, true, false) })
    foreach (int a in new[] { 0, 45, 90, 135, 180, -135, -90, -45 })
    {
        if (sprint && Math.Abs(a) > 45) continue;
        Do($"{label} {a}", t => new Cmd(Dir(a), 0, sprint, crouch, ads), 8f, 2f);
    }
Console.WriteLine("-- changes");
Do("sweep 0..180 90/s", t => new Cmd(Dir(MathF.Min(180f, MathF.Max(0f, t - 1f) * 90f)), 0), 4f, 1f);
Do("sweep 0..-180 90/s", t => new Cmd(Dir(-MathF.Min(180f, MathF.Max(0f, t - 1f) * 90f)), 0), 4f, 1f);
Do("reverse L-R", t => new Cmd(Dir(t < 2 ? -90 : 90), 0), 2.8f, 1.9f, 2f);
Do("reverse R-L", t => new Cmd(Dir(t < 2 ? 90 : -90), 0), 2.8f, 1.9f, 2f);
Do("reverse F-B", t => new Cmd(Dir(t < 2 ? 0 : 180), 0), 2.8f, 1.9f, 2f);
Do("cut F->R", t => new Cmd(Dir(t < 2 ? 0 : 90), 0), 2.8f, 1.9f, 2f);
Do("cut F->L", t => new Cmd(Dir(t < 2 ? 0 : -90), 0), 2.8f, 1.9f, 2f);
Do("turn F->FR", t => new Cmd(Dir(t < 2 ? 0 : 45), 0), 2.8f, 1.9f, 2f);
Do("strafe AD 0.30s", t => new Cmd(t < 1 ? Z : Dir(((int)((t - 1) / 0.30f) % 2 == 0) ? 90 : -90), 0), 7f, 1.5f);
Do("strafe AD 0.60s", t => new Cmd(t < 1 ? Z : Dir(((int)((t - 1) / 0.60f) % 2 == 0) ? 90 : -90), 0), 7f, 1.5f);
Do("start ahead", t => new Cmd(t < 1 ? Z : Dir(0), 0), 2.2f, 1f, 1f);
Do("start right", t => new Cmd(t < 1 ? Z : Dir(90), 0), 2.2f, 1f, 1f);
Do("stop walk ahead", t => new Cmd(t < 2 ? Dir(0) : Z, 0), 3.4f, 2f);
Do("stop walk right", t => new Cmd(t < 2 ? Dir(90) : Z, 0), 3.4f, 2f);
Do("stop sprint", t => new Cmd(t < 2 ? Dir(0) : Z, 0, t < 2), 3.6f, 2f);
Do("turn in walk 90/s", t => new Cmd(Dir(0), t * 90), 6f, 1.5f);
Do("circle strafe", t => new Cmd(Dir(90), -t * 70), 6f, 1.5f);
Do("run + look sweep", t => new Cmd(Dir(0), 45 * MathF.Sin(t * 4)), 6f, 1.5f);
Do("turn on spot 90/s", t => new Cmd(Z, t * 90), 6f, 1f);

Console.WriteLine("-- stairs (the maps' flights, capsule as high as in the game; planted = nailed frames on the flight with the ball within 3 cm of the tread, deepest = furthest a ball is inside a tread)");
var flights = new (string name, float rise, float run)[] { ("cat", 3.02f, 4.5f), ("trenchE", 1.5f, 3.0f), ("trenchN", 1.5f, 4.5f), ("stairsA", 5.18f, 7.0f), ("house", 3.6f, 7.3f) };
void Flight(string name, float rise, float run) { LR2Stairs.Present = true; LR2Stairs.Z0 = 0f; LR2Stairs.Rise = rise; LR2Stairs.Run = run; LR2Stairs.Steps = Math.Max(2, (int)MathF.Round(rise / 0.18f)); }
foreach (var (label, rise, run) in flights)
    foreach (var (way, sprint) in new[] { ("up walk", false), ("down walk", false), ("up sprint", true), ("down sprint", true) })
    {
        Flight(label, rise, run);
        bool down = way.StartsWith("down");
        float pace = sprint ? 6.1f : 3.5f, lead = 1.2f;
        float from = lead / pace, dur = (lead + run) / pace + 0.05f;
        var r = Run($"stairs {label} {way}", t => new Cmd(Dir(0), down ? 180 : 0, sprint) { startZ = down ? run + lead : -lead }, dur, from);
        all[r.name] = r;
        Console.WriteLine($"{r.name,-28} plants/s {r.plants:0.0} planted {(r.onTread < 0 ? "-" : (r.onTread * 100).ToString("0"))}% deepest {r.deep * 100:0.0}cm inTread {r.inTread} reach>5cm {r.reach * 100:0}% heel {r.heel * 100:0.0}cm noNail {r.none * 100:0}% pelvis/fr {r.hipStep * 100:0.0}cm down {r.low * 100:0.0}cm joint/fr {r.joint:0.0} shin stands {r.shin:0} air {r.shinAir:0} deg");
        LR2Stairs.Present = false;
    }

Console.WriteLine("-- on the flight: stopping half way, turning back, on a slant, across");
foreach (var (title, script, dur, from) in new (string, Func<float, Cmd>, float, float)[]
{
    ("stop going up", t => new Cmd(t < 0.9f ? Dir(0) : Z, 0) { startZ = 0f }, 2.6f, 0.3f),
    ("stop going down", t => new Cmd(t < 0.9f ? Dir(0) : Z, 180) { startZ = 4.5f }, 2.6f, 0.3f),
    ("up then back", t => new Cmd(Dir(t < 0.8f ? 0 : 180), 0) { startZ = 0f }, 1.7f, 0.3f),
    ("slant 30 up", t => new Cmd(Dir(30), -15) { startZ = 0f }, 1.3f, 0.2f),
    ("backwards up", t => new Cmd(Dir(180), 180) { startZ = -0.6f }, 2.0f, 0.3f),
    ("aim up", t => new Cmd(Dir(0), 0, false, false, true) { startZ = -0.6f }, 2.8f, 0.3f),
    ("crouch down", t => new Cmd(Dir(0), 180, false, true) { startZ = 5.1f }, 2.8f, 0.3f),
})
{
    Flight("cat", 3.02f, 4.5f);
    var r = Run(title, script, dur, from);
    Console.WriteLine($"{title,-18} planted {(r.onTread < 0 ? "-" : (r.onTread * 100).ToString("0"))}% deepest {r.deep * 100:0.0}cm heel {r.heel * 100:0.0}cm reach>5cm {r.reach * 100:0}% pelvis/fr {r.hipStep * 100:0.0}cm down {r.low * 100:0.0}cm joint/fr {r.joint:0.0}");
    LR2Stairs.Present = false;
}

string stair = args.FirstOrDefault(a => a.StartsWith("stair="));
if (stair != null)
{
    var w = stair.Substring(6).Split(',');
    var fl = flights.First(x => x.name == w[0]); bool down = w[1] == "down", sprint = w[2] == "sprint";
    Flight(fl.name, fl.rise, fl.run);
    float length = LR2Stairs.Run, lead = 1.6f, pace = sprint ? 6.1f : 3.5f;
    Run("stair", t => new Cmd(Dir(0), down ? 180 : 0, sprint) { startZ = down ? length + lead : -lead }, (lead + 1.8f) / pace, lead / pace, true);
    LR2Stairs.Present = false;
}
if (traced)
{
    foreach (var (title, script, dur, show) in new (string, Func<float, Cmd>, float, float)[]
    {
        ("cut F->R", t => new Cmd(Dir(t < 2 ? 0 : 90), 0), 2.6f, 1.9f),
        ("reverse L-R", t => new Cmd(Dir(t < 2 ? -90 : 90), 0), 2.6f, 1.9f),
        ("stop", t => new Cmd(t < 2 ? Dir(0) : Z, 0), 3.2f, 1.9f),
    })
    {
        Console.WriteLine("== " + title);
        Run(title, script, dur, show, true);
    }
}

// the limits of the design, A.5
Console.WriteLine("-- limits");
void Check(string what, bool ok, string value)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}: {value}");
    if (!ok) fails.Add(what);
}
var s0 = all["walk 0"]; var right = all["walk 90"]; var left = all["walk -90"];
Check("pelvis mean turn running straight < 6 deg", MathF.Abs(s0.meanYaw) < 6f, $"{s0.meanYaw:0.0}");
float sweep = MathF.Max(all["sweep 0..180 90/s"].yawStep, all["sweep 0..-180 90/s"].yawStep);
Check("sweep of the travel: pelvis yaw change in a frame < 4 deg", sweep < 4f, $"{sweep:0.0}");
Check("strafe 3.5: plants/s 2.4-3.6 each, within 15 %", right.plants >= 2.4f && right.plants <= 3.6f && left.plants >= 2.4f && left.plants <= 3.6f && MathF.Abs(right.plants - left.plants) <= 0.15f * MathF.Max(right.plants, left.plants), $"right {right.plants:0.00} left {left.plants:0.00}");
Check("strafe 3.5: no foot nailed < 40 %", right.none < 0.4f && left.none < 0.4f, $"right {right.none * 100:0}% left {left.none * 100:0}%");
var rv = all["reverse L-R"]; var rv2 = all["reverse R-L"];
Check("after a left-right reversal: first nailed foot within 0.15 s", rv.firstNail >= 0 && rv.firstNail <= 0.151f && rv2.firstNail >= 0 && rv2.firstNail <= 0.151f, $"{rv.firstNail:0.000} / {rv2.firstNail:0.000} s");
Check("sprint 6.1: ankle out of reach by 5 cm < 8 %", all["sprint 0"].reach < 0.08f, $"{all["sprint 0"].reach * 100:0}%");
Check("aimed walk ahead: foot slide < 0.05 m/s", all["aim 0"].slide < 0.05f && all["aim 0"].slide >= 0, $"{all["aim 0"].slide:0.000}");
float share = all.Values.Max(r => r.share);
Check("largest share of the pelvis-chest twist in one joint < 40 %", share < 0.4f, $"{share * 100:0}%");
float upErrAll = all.Values.Max(r => r.upper);
Check("upper chest world pose unchanged (< 1e-4)", upErrAll < 1e-4f, $"{upErrAll:0.00000}");
Console.WriteLine($"{fails.Count} limit(s) not met; {LR2Legs.MeanMicroseconds:0.0} us a soldier a frame here (not in Unity)");
return fails.Count > 0 ? 1 : 0;

struct Cmd
{
    public Vector2 input; public float yaw, startZ; public bool sprint, crouch, ads;
    public Cmd(Vector2 input, float yaw, bool sprint = false, bool crouch = false, bool ads = false) { this.input = input; this.yaw = yaw; this.sprint = sprint; this.crouch = crouch; this.ads = ads; startZ = 0f; }
}

sealed class Result
{
    public string name;
    public float shin, shinAir, speed, match, plants, none, slide, reach, meanYaw, pelvis, yawStep, joint, hipStep, shift, share, upper, onTread, deep, low, heel, firstNail = -1f;
    public int inTread;
}

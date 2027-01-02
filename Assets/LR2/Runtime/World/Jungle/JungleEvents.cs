using LR2.Combat;
using LR2.Core;
using LR2.Game;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Deterministic match events for Jungle:
    /// (0) Temple East Lintel Drop (~45% match, 10 s rumble/dust warning -> becomes 1.1 m crouch cover with NavMeshObstacle).
    /// (1) Bridge Hanging Girder Slip (~65% match, 10 s creak warning -> settles onto north bank, enables NavMeshLink flank).
    /// Override times with <c>-lr2JungleEventAt 0=20</c> or <c>1=35</c>.
    /// </summary>
    public sealed class JungleEvents : MonoBehaviour
    {
        public Transform lintel, bridgeSpan;
        public NavMeshObstacle lintelObstacle;
        public NavMeshLink spanLink;

        private Vector3 _lintelStart, _lintelEnd, _spanStartPos;
        private Quaternion _spanStartRot, _spanEndRot;
        private float _t0 = -1f, _t1 = -1f;
        private bool _warn0, _done0, _warn1, _done1;

        public static void Build(JungleContext c)
        {
            var home = JungleContext.Child(c.Structures, "Events");
            var host = home.gameObject.AddComponent<JungleEvents>();

            // Temple east archway lintel slab (own renderer so it moves cleanly)
            var lCol = c.Solid(home, "Event_TempleLintel", JunglePlan.TempleLintelStart, new Vector3(1.1f, 1.05f, 3.8f), Quaternion.identity, SurfaceType.Concrete, JungleMat.CarvedStone, true);
            host.lintel = lCol.transform;
            var obs = lCol.gameObject.AddComponent<NavMeshObstacle>();
            obs.carving = true;
            obs.size = Vector3.one;
            obs.enabled = false;
            host.lintelObstacle = obs;

            // Bridge hanging north steel girder walkway
            var sCol = c.Solid(home, "Event_BridgeSpan", JunglePlan.BridgeSpanPivot + new Vector3(-2.6f, -0.35f, 0f), new Vector3(5.6f, 0.28f, 1.8f), Quaternion.Euler(0f, 0f, -38f), SurfaceType.Metal, JungleMat.TinRust, true);
            host.bridgeSpan = sCol.transform;
            var linkGo = JungleContext.Child(home, "Event_SpanLink").gameObject;
            var link = linkGo.AddComponent<NavMeshLink>();
            link.startPoint = new Vector3(6.8f, JunglePlan.BridgeY, 2.2f);
            link.endPoint = new Vector3(1.2f, JunglePlan.GroundY(1.2f, 3.8f), 3.8f);
            link.width = 1.6f;
            link.bidirectional = true;
            link.enabled = false;
            host.spanLink = link;
        }

        private void Awake()
        {
            _lintelStart = JunglePlan.TempleLintelStart;
            _lintelEnd = JunglePlan.TempleLintelEnd;
            if (bridgeSpan != null)
            {
                _spanStartPos = bridgeSpan.position;
                _spanStartRot = bridgeSpan.rotation;
            }
            _spanEndRot = Quaternion.Euler(0f, -18f, -24f);

            string arg = LR2RunFlags.Text("-lr2JungleEventAt", "");
            if (arg.Length > 0)
            {
                foreach (var part in arg.Split(','))
                {
                    var kv = part.Split('=');
                    if (kv.Length != 2) continue;
                    if (!float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sec)) continue;
                    if (kv[0] == "0") _t0 = sec;
                    if (kv[0] == "1") _t1 = sec;
                }
            }
        }

        private void Update()
        {
            var m = MatchManager.Instance;
            float elapsed = m != null ? m.ElapsedPlayingSeconds : Time.timeSinceLevelLoad;
            float total = m != null && m.Settings != null && m.Settings.timeLimitSeconds > 10f ? m.Settings.timeLimitSeconds : 600f;
            float at0 = _t0 >= 0f ? _t0 : total * 0.45f;
            float at1 = _t1 >= 0f ? _t1 : total * 0.65f;

            if (lintel != null && !_done0)
            {
                if (!_warn0 && elapsed >= at0 - 10f)
                {
                    _warn0 = true;
                    LR2GroundHaze.AddSmoke(_lintelEnd, 2.2f, 0.45f, new Color(0.55f, 0.50f, 0.40f), 4f);
                }
                if (elapsed >= at0 - 10f && elapsed < at0)
                {
                    float shake = Mathf.Sin(Time.time * 28f) * 0.04f;
                    lintel.position = _lintelStart + new Vector3(shake, 0f, shake * 0.5f);
                }
                else if (elapsed >= at0)
                {
                    float u = Mathf.Clamp01((elapsed - at0) / 1.1f);
                    lintel.position = Vector3.Lerp(_lintelStart, _lintelEnd, u * u);
                    if (u >= 1f)
                    {
                        _done0 = true;
                        if (lintelObstacle != null) lintelObstacle.enabled = true;
                        LR2GroundHaze.Blast(_lintelEnd, 4.5f, 0.65f);
                    }
                }
            }

            if (bridgeSpan != null && !_done1)
            {
                if (!_warn1 && elapsed >= at1 - 10f) _warn1 = true;
                if (elapsed >= at1 - 10f && elapsed < at1)
                {
                    bridgeSpan.rotation = _spanStartRot * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 16f) * 2.2f);
                }
                else if (elapsed >= at1)
                {
                    float u = Mathf.Clamp01((elapsed - at1) / 1.4f);
                    float e = u * u * (3f - 2f * u);
                    Vector3 endPos = new Vector3(4.0f, (JunglePlan.BridgeY + JunglePlan.GroundY(1.2f, 3.8f)) * 0.5f, 3.0f);
                    bridgeSpan.position = Vector3.Lerp(_spanStartPos, endPos, e);
                    bridgeSpan.rotation = Quaternion.Slerp(_spanStartRot, _spanEndRot, e);
                    if (u >= 1f)
                    {
                        _done1 = true;
                        if (spanLink != null) spanLink.enabled = true;
                        LR2GroundHaze.AddSmoke(endPos, 2.5f, 0.35f, new Color(0.45f, 0.44f, 0.40f), 3f);
                    }
                }
            }
        }
    }
}

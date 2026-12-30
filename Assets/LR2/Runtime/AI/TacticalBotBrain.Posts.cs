using LR2.Combat;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.AI
{
    /// <summary>
    /// B426: a bot on a job of <see cref="BotPosts"/>. He goes there without running after every shot he hears, fights whoever he sees, stays
    /// at a window 10 to 25 s (shorter when nothing happens there), looks over its places in turns, steps from the window to the wall beside it
    /// and back, and leaves when somebody comes up behind him, when he is badly hurt or when his time is over.
    /// </summary>
    public partial class TacticalBotBrain
    {
        private BotPosts.Stand _post;
        private BotPosts.Way _way;
        private int _wayAt;
        private float _postUntil, _postNext, _postSawAt = -99f, _postStepAt, _postLookAt, _postPauseUntil, _postArrived;
        private bool _postHolds, _postAside, _postPaused;
        private Vector3 _postSide, _postLook;
        private int _postWatch;
        private NavMeshPath _postPath;

        public bool HasPost => _post != null || _way != null;
        /// <summary>For the checks: "" without a job, "to C1 crossing", "at C1 crossing", "way station".</summary>
        public string PostName => _way != null ? "way " + _way.name : _post == null ? "" : (_postHolds ? "at " : "to ") + _post.group;

        private void LeavePost(float now, float restMin, float restMax)
        {
            if (_post != null) { if (_post.holder == _bot) _post.holder = null; if (_postHolds) _post.freeAt = now + 6f; }
            if (_way != null) { if (_way.walker == _bot) _way.walker = null; _way.freeAt = now + 5f; }
            _post = null;
            _way = null;
            _postHolds = _postAside = _postPaused = false;
            _postNext = now + Random.Range(restMin, restMax);
            _patrolDest = Vector3.zero;
        }

        /// <summary>A new life: nothing held, and a decision at the first thought.</summary>
        private void ForgetPost()
        {
            if (_post != null && _post.holder == _bot) _post.holder = null;
            if (_way != null && _way.walker == _bot) _way.walker = null;
            _post = null;
            _way = null;
            _postHolds = _postAside = _postPaused = false;
            _postNext = 0f;
            _postSawAt = -99f;
        }

        /// <summary>True when the job says what to do now. False: the usual thinking goes on (a fight, a hunt nearby, no job).</summary>
        private bool ThinkPost(BotBlackboard bb, ref BotIntent intent, HumanBehaviorProfile fit, float now)
        {
            if (_bot == null || _bot.Combatant == null || _bot.Archetype == BotArchetype.DumbRobotic) return false;
            if (bb.targetVisible) _postSawAt = now;
            if (bb.squadLeader != null && bb.squadLeader.IsAlive) { if (HasPost) LeavePost(now, 2f, 4f); return false; }      // he goes with his leader

            if (!HasPost)
            {
                if (now < _postNext) return false;
                _postNext = now + Random.Range(1.2f, 2.4f);
                if (bb.targetVisible || now - _postSawAt < 1.5f || bb.recentlyDamaged || bb.lowAmmo || bb.health01 < 0.5f || !PickPost(bb, now)) return false;
                BotPosts.Taken++;
            }

            // somebody he remembers is on his floor and near: that comes first
            bool near = bb.target != null && bb.TimeSinceInfo < 4f && Mathf.Abs(bb.targetLastKnown.y - bb.position.y) < 2f && bb.targetDistance < (_way != null ? 20f : _postHolds ? 8f : 14f);

            if (_postHolds)
            {
                Vector3 off = bb.position - _post.at;
                float away = new Vector2(off.x, off.z).magnitude;
                if (Mathf.Abs(off.y) > 1.8f || away > 9f) { LeavePost(now, 3f, 7f); return false; }
                // nobody to be seen from here: on to something else, not on and on at an empty window
                if (now > _postUntil || (now - _postArrived > 7f && now - _postSawAt > 7f)) { LeavePost(now, 4f, 11f); return false; }
                if (near && !bb.targetVisible) return false;
                return Hold(bb, ref intent, fit, now, away);
            }

            if (bb.targetVisible || now - _postSawAt < 1.1f || now < _bot.LostSightNoFwdUntil) return false;     // a fight on the way is a fight
            if (near && now - _postSawAt < 6f) return false;
            if (now > _postUntil) { LeavePost(now, 3f, 6f); return false; }                                  // no way there

            Vector3 goal;
            if (_way != null)
            {
                goal = _way.at[_wayAt];
                Vector3 d = goal - bb.position;
                if (Mathf.Abs(d.y) < 1.6f && new Vector2(d.x, d.z).sqrMagnitude < 4f)
                {
                    // half way he stands behind something for a moment and listens
                    if (!_postPaused && _wayAt > 0 && _wayAt < _way.at.Length - 1 && _postPauseUntil <= 0f && Random.value < 0.35f)
                    {
                        _postPaused = true;
                        _postPauseUntil = now + Random.Range(1f, 2.6f);
                    }
                    if (now >= _postPauseUntil)
                    {
                        if (++_wayAt >= _way.at.Length) { LeavePost(now, 6f, 14f); return false; }
                        goal = _way.at[_wayAt];
                    }
                }
            }
            else
            {
                goal = _post.at;
                Vector3 d = goal - bb.position;
                if (Mathf.Abs(d.y) < 1.2f && new Vector2(d.x, d.z).sqrMagnitude < 1.4f)
                {
                    _postHolds = true;
                    _postArrived = now;
                    _postUntil = now + Random.Range(11f, 25f);
                    _postStepAt = now + Random.Range(2f, 4.5f);
                    _postLookAt = 0f;
                    _postWatch = Random.Range(0, _post.watch.Length);
                    _postSide = Aside(_post);
                    BotPosts.Held++;
                    return Hold(bb, ref intent, fit, now, 0f);
                }
            }

            SetGoal(BotGoal.Flank, now);
            CurrentReason = _way != null ? "Way round: " + _way.name : "To the post: " + _post.group;
            intent.goal = BotGoal.Flank;
            intent.hasDestination = now >= _postPauseUntil;
            intent.destination = goal;
            intent.allowSprint = true;
            intent.crouch = false;
            intent.target = null;
            if (now < _postPauseUntil)
            {
                intent.hasLookPoint = true;
                intent.lookPoint = _way.at[Mathf.Min(_wayAt + 1, _way.at.Length - 1)] + Vector3.up * 1.4f;
            }
            return true;
        }

        private bool Hold(BotBlackboard bb, ref BotIntent intent, HumanBehaviorProfile fit, float now, float away)
        {
            if (bb.targetVisible || now - _postSawAt < 0.7f || now < _bot.LostSightNoFwdUntil)
            {
                // he fights from here: the strafe is that of every fight, only the run at the enemy is not made
                intent = Engage(bb, intent, now, false);
                CurrentReason = "Fights from the post: " + _post.group;
                intent.hasDestination = away > 1.5f;
                intent.destination = _post.at;
                if (away <= 2.5f && OpenAbove(bb)) TryQueueProactiveGrenade(bb, ref intent, fit, now);
                if (now > _postUntil - 3f) _postUntil = now + 3f;
                return true;
            }
            SetGoal(BotGoal.HoldPosition, now);
            CurrentReason = "Holds the post: " + _post.group;
            intent.goal = BotGoal.HoldPosition;
            if (now >= _postStepAt)
            {
                _postAside = !_postAside;       // to the wall beside the window and back to it, longer at the window
                _postStepAt = now + (_postAside ? Random.Range(0.9f, 2f) : Random.Range(2f, 4.5f));
            }
            Vector3 stand = _postAside || bb.isReloading ? _postSide : _post.at;
            Vector3 d = stand - bb.position;
            intent.destination = stand;
            intent.hasDestination = new Vector2(d.x, d.z).magnitude > 0.75f;
            intent.allowSprint = false;
            intent.crouch = false;
            intent.target = bb.target;
            if (bb.ammo01 < 0.45f && !bb.isReloading) intent.forceReload = true;

            Vector3 eye = bb.position + Vector3.up * 1.55f;
            Vector3 know = bb.targetLastKnown + Vector3.up * 1.4f;
            bool known = bb.target != null && bb.TimeSinceInfo < 5f && !Physics.Linecast(eye, know, LR2.Core.LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
            if (now >= _postLookAt)
            {
                _postLookAt = now + Random.Range(1.6f, 3.6f);
                // to the side the shots come from when he has just heard some, else over his places in turns
                bool heard = bb.target != null && bb.TimeSinceInfo < 4f && Random.value < 0.7f;
                float least = float.MaxValue;
                int next = _postWatch;
                for (int i = 0; i < _post.watch.Length; i++)
                {
                    int k = (_postWatch + i + Random.Range(1, 3)) % _post.watch.Length;
                    if (heard) k = i;
                    Vector3 p = _post.watch[k] + Vector3.up * 1.3f;
                    if (Physics.Linecast(eye, p, LR2.Core.LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) continue;
                    float off = heard ? Vector3.Angle(p - eye, know - eye) : i;
                    if (off < least) { least = off; next = k; }
                    if (!heard) break;
                }
                _postWatch = next;
                _postLook = _post.watch[next] + Vector3.up * 1.3f;
            }
            intent.hasLookPoint = true;
            intent.lookPoint = known ? know : _postLook;
            if (known && OpenAbove(bb)) TryQueueProactiveGrenade(bb, ref intent, fit, now);
            return true;
        }

        /// <summary>From a room the arc of a grenade ends at the lintel and comes back (12-30: four of ten deaths upstairs were one's own frag).</summary>
        private static bool OpenAbove(BotBlackboard bb) => !Physics.Raycast(bb.position + Vector3.up * 1.6f, Vector3.up, 5f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);

        private static Vector3 Aside(BotPosts.Stand s)
        {
            Vector3 look = Vector3.zero;
            foreach (var w in s.watch) look += (w - s.at).normalized;
            look.y = 0f;
            if (look.sqrMagnitude < 0.01f) look = Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, look.normalized) * (Random.value < 0.5f ? 1.5f : -1.5f);
            for (int i = 0; i < 2; i++, side = -side)
                if (NavMesh.SamplePosition(s.at + side - look.normalized * 0.3f, out var hit, 0.7f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - s.at.y) < 0.6f
                    && !NavMesh.Raycast(s.at, hit.position, out _, NavMesh.AllAreas)) return hit.position;
            return s.at;
        }

        private bool PickPost(BotBlackboard bb, float now)
        {
            var flag = LR2.Game.FlagZoneController.Instance;
            // with a zone to win most stay for it; who holds a window then holds one near it
            if (!BotPosts.Room(_bot, flag != null ? BotPosts.Share * 0.5f : BotPosts.Share, out bool wayFirst)) return false;
            _postPath ??= new NavMeshPath();
            TeamId team = _bot.Combatant.Team;
            for (int turn = 0; turn < 2; turn++, wayFirst = !wayFirst)
            {
                // the three best by the straight line are tried on the nav mesh
                for (int tries = 0; tries < 3; tries++)
                {
                    float best = float.MinValue;
                    BotPosts.Stand stand = null;
                    BotPosts.Way way = null;
                    if (wayFirst)
                    {
                        foreach (var w in BotPosts.Ways)
                        {
                            if (now < w.freeAt || BotPosts.Busy(w.walker) || _triedAt == now && _tried.Contains(w)) continue;
                            float d = Far(bb.position, w.at[0]);
                            if (d > 40f) continue;
                            float s = w.weight * 12f - d * 0.8f + Random.value * 14f;
                            if (flag != null) s -= Vector3.Distance(w.at[w.at.Length - 1], flag.ActiveFlagPosition) * 0.5f;
                            if (s > best) { best = s; way = w; }
                        }
                    }
                    else
                    {
                        foreach (var p in BotPosts.Stands)
                        {
                            if (now < p.freeAt || BotPosts.Busy(p.holder) || _triedAt == now && _tried.Contains(p)) continue;
                            float d = Far(bb.position, p.at);
                            if (d > 42f || flag != null && Vector3.Distance(p.at, flag.ActiveFlagPosition) > 32f) continue;
                            float s = p.weight * 12f - d * 0.8f + Random.value * 10f + BotPosts.Heat(p) * 14f;
                            foreach (var q in BotPosts.Stands)
                                if (q != p && q.group == p.group && BotPosts.Busy(q.holder))
                                    s += team != TeamId.None && q.holder.Combatant.Team == team ? 14f : -30f;      // the second of a pair; not beside an enemy
                            if (s > best) { best = s; stand = p; }
                        }
                    }
                    if (stand == null && way == null) break;
                    if (_triedAt != now) { _tried.Clear(); _triedAt = now; }
                    _tried.Add((object)stand ?? way);
                    Vector3 to = stand != null ? stand.at : way.at[0];
                    if (!NavMesh.SamplePosition(to, out var hit, 1f, NavMesh.AllAreas) || !NavMesh.CalculatePath(bb.position, hit.position, NavMesh.AllAreas, _postPath)
                        || _postPath.status != NavMeshPathStatus.PathComplete) continue;
                    float length = 0f;
                    var c = _postPath.corners;
                    for (int i = 1; i < c.Length; i++) length += Vector3.Distance(c[i - 1], c[i]);
                    if (length > 62f) continue;
                    _post = stand;
                    _way = way;
                    if (stand != null) stand.holder = _bot; else way.walker = _bot;
                    _wayAt = 0;
                    _postHolds = _postAside = _postPaused = false;
                    _postPauseUntil = 0f;
                    _postUntil = now + 8f + length / 3f + (way != null ? 25f : 0f);
                    return true;
                }
            }
            return false;
        }

        private bool PickOpening(BotBlackboard bb)
        {
            var m = LR2.Game.MatchManager.Instance;
            if (BotPosts.Opening.Length == 0 || m == null || m.ElapsedPlayingSeconds > BotPosts.OpeningSeconds || _bot == null || _bot.Combatant == null || _bot.Combatant.Team == TeamId.None) return false;
            Vector3 best = Vector3.zero;
            float cost = float.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = BotPosts.Opening[Random.Range(0, BotPosts.Opening.Length)];
                float d = Far(bb.position, p);
                if (d < cost && d > 3f) { cost = d; best = p; }
            }
            if (cost == float.MaxValue || !NavMesh.SamplePosition(best, out var hit, 1.5f, NavMesh.AllAreas)) return false;
            _patrolPoint = null;
            _patrolDest = hit.position;
            return true;
        }

        private Combatant _storeyOf;
        private float _storeyUntil;
        private bool _storeyGoes;

        /// <summary>Somebody he has only heard or been told of is on another floor. Mostly he does not run up the stairs after a sound (12-30: with
        /// people in the windows half of the street ran after them and the street was empty); one time in four he does.</summary>
        private bool StaysOnStorey(BotBlackboard bb, float now)
        {
            if (bb.target == null || bb.targetVisible || now - _postSawAt < 2.5f || bb.underFire || Mathf.Abs(bb.targetLastKnown.y - bb.position.y) < BotPosts.Storey) return false;
            if (_storeyOf != bb.target || now > _storeyUntil)
            {
                _storeyOf = bb.target;
                _storeyUntil = now + 10f;
                _storeyGoes = Random.value < BotPosts.StoreyShare;
            }
            return !_storeyGoes;
        }

        private float _triedAt = -1f;
        private readonly System.Collections.Generic.List<object> _tried = new System.Collections.Generic.List<object>();

        /// <summary>A storey counts as 9 m more: that is about the stair.</summary>
        private static float Far(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude + Mathf.Abs(a.y - b.y) * 1.8f;
    }
}

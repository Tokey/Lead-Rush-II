using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.AI
{
    /// <summary>
    /// Default bot brain: utility-style goal selection with hysteresis, re-evaluated ~4 times per second.
    /// Retreat-to-regen > directives > engage > take cover > hunt last-known > investigate noise > follow leader > patrol.
    /// </summary>
    public partial class TacticalBotBrain : IBotBrain
    {
        private BotController _bot;
        private BotGoal _goal;
        private float _goalSince;

        private CoverPoint _cover;
        private bool _retreating;
        private float _retreatUntil;

        private TacticalPoint _patrolPoint;
        private Vector3 _patrolDest;
        private float _patrolRepickAt;
        private int _patrolQuadrant;

        private Vector3 _flankDest;
        private float _flankUntil;
        private float _nextFlankAllowed;
        private Vector3 _targetAnchor;
        private float _targetAnchorTime;

        private Vector3 _followOffset;
        private float _followRepickAt;
        private float _lastUtilityDirectiveUntil = -1f;
        private float _holdPhaseUntil;
        private bool _holdShuffling;
        private Vector3 _holdShufflePos;
        private Vector3 _watchPoint;
        private float _watchHoldUntil;
        private bool _hasWatchPoint;
        private float _nextProactiveGrenadeAt = 4f;
        private float _grenadeFollowupAt = -1f;   // v3i16: a second frag queued right after the first

        public BotGoal CurrentGoal => _goal;
        public string CurrentReason { get; private set; } = "";
        public float GoalSinceTime => _goalSince;
        public bool IsRetreating => _retreating;
        public float RetreatUntilTime => _retreatUntil;
        public float FlankUntilTime => _flankUntil;
        public float NextFlankAllowedTime => _nextFlankAllowed;
        public float PatrolRepickAtTime => _patrolRepickAt;
        public float FollowRepickAtTime => _followRepickAt;
        public Vector3 FlankDestination => _flankDest;
        public CoverPoint CurrentCover => _cover;

        public void Initialize(BotController bot)
        {
            _bot = bot;
            Reset();
        }

        public void Reset()
        {
            _goal = BotGoal.Idle;
            ReleaseCover();
            _retreating = false;
            _patrolPoint = null;
            _patrolRepickAt = 0f;
            _patrolQuadrant = Random.Range(0, 4);
            _flankUntil = 0f;
            _followRepickAt = 0f;
            _holdPhaseUntil = 0f;
            _holdShuffling = false;
            _holdShufflePos = Vector3.zero;
            _watchPoint = Vector3.zero;
            _watchHoldUntil = 0f;
            _hasWatchPoint = false;
            _nextProactiveGrenadeAt = 4f;
            _grenadeFollowupAt = -1f;
            ForgetPost();
        }

        public BotIntent Think(BotBlackboard bb, float deltaTime)
        {
            var d = bb.difficulty;
            float aggression = d != null ? d.aggression : 0.55f;
            var intent = new BotIntent { allowFire = true, desiredRange = bb.effectiveRange * Mathf.Lerp(0.8f, 0.35f, aggression) };
            float now = bb.time;

            if (LR2.Game.MatchManager.IsAimLabActive)
            {
                bool hasTgt = bb.target != null && bb.targetVisible;
                SetGoal(hasTgt ? BotGoal.Engage : BotGoal.HoldPosition, now);
                CurrentReason = hasTgt ? "AimLab: track drone" : "AimLab: scan target plane";
                intent.goal = hasTgt ? BotGoal.Engage : BotGoal.HoldPosition;
                intent.hasDestination = false;
                intent.allowSprint = false;
                intent.crouch = false;
                intent.prone = false;
                intent.throwGrenade = false;
                intent.allowFire = hasTgt;
                intent.target = bb.target;
                intent.hasLookPoint = true;
                intent.lookPoint = hasTgt ? bb.targetLastKnown : LR2.Game.MatchManager.AimLabTargetBounds.center;
                return intent;
            }

            if (_bot != null && _bot.Archetype == BotArchetype.DumbRobotic)
                return ThinkDumb(bb, intent, now);

            var fit = _bot != null ? _bot.ActiveProfile : HumanBehaviorProfileLoader.Current;
            float prefRange = fit != null ? Mathf.Clamp(fit.preferredRangeMeters, 8f, 35f) : 20f;
            intent.desiredRange = prefRange * Mathf.Lerp(1.08f, 0.85f, aggression);
            // B429: the arc gun reaches 14 m, so its holder closes in (no other gun changes how bots move)
            if (_bot != null && _bot.HoldsShortRangeSpecial) intent.desiredRange = Mathf.Min(intent.desiredRange, 9f);

            // An LLM bot with a mind of its own (mode Person) carries out its plan in TacticalBotBrain.Person.cs; an order of its squad leader goes on below.
            var mind = _bot != null ? _bot.Mind : null;
            if (mind != null && mind.core != null && !(bb.hasDirective && now < bb.directiveUntil && bb.directive.order != BotOrder.FreeRoam))
                return ThinkPerson(mind, bb, intent, fit, now);

            // ---------------------------------------------------------- 1. retreat only at critical HP (B183 P2.9: keep fighting at low HP)
            float retreatAt = Mathf.Min(d != null ? d.retreatHealth : 0.38f, bb.targetVisible ? 0.22f : 0.32f);
            if (!_retreating && bb.health01 < retreatAt && (bb.recentlyDamaged || bb.underFire) && bb.target != null)
            {
                _retreating = true;
                _retreatUntil = now + 5.5f;
                PickCover(bb, bb.targetLastKnown, 20f);
            }
            if (_retreating)
            {
                if (bb.health01 > 0.72f || now > _retreatUntil) _retreating = false;
                else
                {
                    SetGoal(BotGoal.Retreat, now);
                    CurrentReason = "Critical HP retreat";
                    intent.goal = BotGoal.Retreat;
                    intent.hasDestination = true;
                    intent.destination = _cover != null ? _cover.transform.position : AwayFrom(bb.position, bb.targetLastKnown, 12f);
                    intent.allowSprint = !bb.targetVisible;
                    intent.crouch = false;
                    intent.target = bb.target;
                    intent.allowFire = bb.targetVisible && bb.targetDistance < 28f; // keep shooting back while repositioning
                    LookAtThreat(ref intent, bb);
                    return intent;
                }
            }

            // ---------------------------------------------------------- 2. directives (squad commands / B151 Tactical Micro & Avatar Pilot)
            if (bb.hasDirective && now < bb.directiveUntil && bb.directive.order != BotOrder.FreeRoam)
            {
                var dir = bb.directive;
                intent.peekStyle = dir.peek;
                intent.burstStyle = dir.burst;
                // B183 P2.8: never carry LLM Crouch orders into MoveTo / Flank (eliminates 63-69% crouch-walking).
                if (dir.stance == BotStanceOrder.Crouch && dir.order == BotOrder.HoldPosition) intent.crouch = true;
                else if (dir.stance == BotStanceOrder.Prone && dir.order == BotOrder.HoldPosition) intent.prone = true;

                if (dir.utility == BotUtilityAction.ThrowFrag && !Mathf.Approximately(_lastUtilityDirectiveUntil, bb.directiveUntil))
                {
                    if (bb.target != null && (bb.targetVisible || bb.TimeSinceInfo < 12f) && bb.targetDistance >= 7f && bb.targetDistance <= 28f)
                    {
                        _lastUtilityDirectiveUntil = bb.directiveUntil;
                        intent.throwGrenade = true;
                    }
                }
                else if (dir.utility == BotUtilityAction.SafeReload && bb.ammo01 < 0.78f && !bb.isReloading && !bb.targetVisible)
                {
                    intent.forceReload = true;
                }

                bool holdFire = dir.utility == BotUtilityAction.HoldFire && (!bb.targetVisible || bb.targetDistance > 9f) && !bb.underFire;
                switch (dir.order)
                {
                    case BotOrder.HoldPosition:
                        if (bb.targetVisible)
                        {
                            var eng = Engage(bb, intent, now, false);
                            if (holdFire) eng.allowFire = false;
                            else TryQueueProactiveGrenade(bb, ref eng, fit, now);
                            return eng;
                        }
                        SetGoal(BotGoal.HoldPosition, now);
                        CurrentReason = "Directive: HoldPosition (shuffle/re-peek)";
                        intent.goal = BotGoal.HoldPosition;
                        // B183 P2.8: cap idle/freeze bouts (<= 3 s, median ~0.64 s) with small shuffles & angle re-peeks.
                        if (now >= _holdPhaseUntil)
                        {
                            _holdShuffling = !_holdShuffling;
                            if (_holdShuffling)
                            {
                                Vector2 off = Random.insideUnitCircle.normalized * Random.Range(1.4f, 3.0f);
                                Vector3 cand = dir.position + new Vector3(off.x, 0f, off.y);
                                _holdShufflePos = NavMesh.SamplePosition(cand, out var nh, 2.5f, NavMesh.AllAreas) ? nh.position : dir.position;
                                _holdPhaseUntil = now + Random.Range(0.7f, 1.5f);
                            }
                            else
                            {
                                float med = fit != null ? Mathf.Max(0.25f, fit.idleBoutMedianSec) : 0.64f;
                                float cap = fit != null ? Mathf.Max(0.8f, fit.idleBoutMaxSec) : 3.0f;
                                float holdDur = Mathf.Clamp(med * Mathf.Exp(0.65f * SampleGauss()), 0.35f, cap);
                                _holdPhaseUntil = now + holdDur;
                            }
                        }
                        if (_holdShuffling)
                        {
                            intent.hasDestination = Vector3.Distance(bb.position, _holdShufflePos) > 0.6f;
                            intent.destination = _holdShufflePos;
                        }
                        else
                        {
                            intent.hasDestination = Vector3.Distance(bb.position, dir.position) > 3.2f;
                            intent.destination = dir.position;
                        }
                        intent.forceAds = false;
                        TrySetWatchLookPoint(ref intent, bb, bb.target != null ? bb.targetLastKnown : (dir.watch != Vector3.zero ? dir.watch : dir.position), now);
                        TryQueueProactiveGrenade(bb, ref intent, fit, now);
                        return intent;
                    case BotOrder.MoveTo:
                        if (bb.targetVisible && (bb.targetDistance < 25f || dir.aggression > 0.2f))
                        {
                            var eng = Engage(bb, intent, now, true);
                            if (holdFire) eng.allowFire = false;
                            else TryQueueProactiveGrenade(bb, ref eng, fit, now);
                            return eng;
                        }
                        SetGoal(BotGoal.MoveTo, now);
                        CurrentReason = "Directive: MoveTo";
                        intent.goal = BotGoal.MoveTo;
                        intent.hasDestination = true;
                        intent.destination = dir.position;
                        intent.allowSprint = dir.aggression >= -0.3f;
                        TryQueueProactiveGrenade(bb, ref intent, fit, now);
                        return intent;
                    case BotOrder.Attack:
                        if (dir.target != null && dir.target.IsAlive)
                        {
                            if (bb.target == dir.target && bb.targetVisible)
                            {
                                var eng = Engage(bb, intent, now, true);
                                if (holdFire) eng.allowFire = false;
                                else TryQueueProactiveGrenade(bb, ref eng, fit, now);
                                return eng;
                            }
                            SetGoal(BotGoal.Hunt, now);
                            CurrentReason = "Directive: Attack";
                            intent.goal = BotGoal.Hunt;
                            intent.hasDestination = true;
                            intent.destination = dir.target.Position;
                            intent.allowSprint = true;
                            intent.target = dir.target;
                            TryQueueProactiveGrenade(bb, ref intent, fit, now);
                            return intent;
                        }
                        break;
                    case BotOrder.Retreat:
                        SetGoal(BotGoal.Retreat, now);
                        CurrentReason = "Directive: Retreat";
                        intent.goal = BotGoal.Retreat;
                        intent.hasDestination = true;
                        intent.destination = dir.position != Vector3.zero ? dir.position : AwayFrom(bb.position, bb.targetLastKnown, 15f);
                        intent.allowSprint = true;
                        return intent;
                    case BotOrder.Flank:
                        _flankDest = dir.position;
                        _flankUntil = now + 8f;
                        break;
                    case BotOrder.FollowLeader:
                        if (!bb.targetVisible && bb.squadLeader != null) return Follow(bb, intent, now);
                        break;
                }
            }

            // ---------------------------------------------------------- 2.5 urgent CTF flag contest (stop hostile near-capture before distant hunting)
            var flag = LR2.Game.FlagZoneController.Instance;
            var selfCombatant = _bot != null ? _bot.Combatant : null;
            float urgentAt = 0.35f;
            if (flag != null && CloseMatch.On && _bot != null)      // 12-23: points of an adaptive match come from the zone too
            {
                if (CloseMatch.StaysOffZone(_bot, flag.ActiveFlagPosition)) flag = null;
                else urgentAt = CloseMatch.ZoneAlarm(_bot, urgentAt);
            }
            if (flag != null && flag.IsHostileCapturingOrContesting(selfCombatant, out float flagUrgency)
                && flagUrgency >= urgentAt && (!bb.targetVisible || bb.targetDistance > 14f))
            {
                return ObjectiveFlag(bb, intent, flag, selfCombatant, now, urgent: true);
            }

            // ---------------------------------------------------------- 2.7 a job away from the street (only on a map that names such places)
            if (BotPosts.Any && ThinkPost(bb, ref intent, fit, now)) return intent;

            bool otherStorey = BotPosts.Any && StaysOnStorey(bb, now);

            // ---------------------------------------------------------- 3. engage visible / just-lost target
            // 12-14: a lost-sight settle (BotController.BeginLostSightSettle) keeps the fight goal, so the strafe runs instead of the hunt's run-in
            if (bb.target != null && !otherStorey && (bb.targetVisible || bb.TimeSinceSeen < 0.7f || (_bot != null && now < _bot.LostSightNoFwdUntil)))
            {
                // Reloading in the open: break line of sight if cover is close.
                if (bb.isReloading && d != null && Random.value < d.useCoverChance
                    && ((_goal == BotGoal.TakeCover && _cover != null && _cover.gameObject.activeInHierarchy) || PickCover(bb, bb.targetLastKnown, 10f)))
                {
                    SetGoal(BotGoal.TakeCover, now);
                    CurrentReason = "Reloading -> take cover";
                    intent.goal = BotGoal.TakeCover;
                    intent.hasDestination = true;
                    intent.destination = _cover.transform.position;
                    intent.allowSprint = true;
                    intent.target = bb.target;
                    intent.allowFire = false;
                    LookAtThreat(ref intent, bb);
                    return intent;
                }

                // Target camping in one spot -> occasionally flank instead of trading head-on.
                if (Vector3.Distance(_targetAnchor, bb.targetLastKnown) > 3f)
                {
                    _targetAnchor = bb.targetLastKnown;
                    _targetAnchorTime = now;
                }
                float antiCampFlankWindow = fit != null && fit.fittedPlaystyle
                    ? 3.2f
                    : (_bot != null && _bot.IsAdaptiveMode
                        ? Mathf.Lerp(4.0f, 7.2f, AdaptiveDifficultyTracker.PlayerRushTendency01)
                        : 6f);
                if (d != null && now - _targetAnchorTime > antiCampFlankWindow && now > _nextFlankAllowed && Random.value < (fit != null && fit.fittedPlaystyle ? Mathf.Max(0.45f, d.flankChance) : d.flankChance)
                    && !(CloseMatch.On && CloseMatch.GoesEasyOn(_bot, bb.target)) && TryPickFlank(bb, out var flank))
                {
                    _flankDest = flank;
                    _flankUntil = now + 9f;
                    _nextFlankAllowed = now + (fit != null && fit.fittedPlaystyle ? 9.0f : 18f);
                    _targetAnchorTime = now;
                }

                if (now < _flankUntil && !bb.targetVisible) return Flank(bb, intent, now);
                var engOut = Engage(bb, intent, now, true);
                TryQueueProactiveGrenade(bb, ref engOut, fit, now);
                return engOut;
            }

            ReleaseCover();

            // ---------------------------------------------------------- 4. flank in progress
            if (now < _flankUntil) return Flank(bb, intent, now);

            // ---------------------------------------------------------- 5. hunt last known position (with tactical corner slicing & peek discipline)
            if (bb.target != null && bb.TimeSinceInfo < 10f && !otherStorey)
            {
                SetGoal(BotGoal.Hunt, now);
                intent.goal = BotGoal.Hunt;
                intent.target = bb.target;
                float huntDist = Vector3.Distance(bb.position, bb.targetLastKnown);
                // D65: an aggressive bot hunting a reloading or hurt target rushes it instead of slicing the corner slowly
                bool pressing = aggression >= 0.68f && TargetIsVulnerable(bb);
                bool slicingCorner = !pressing && huntDist < 8f && huntDist > 2.5f && aggression < 0.65f && bb.TimeSinceSeen > 0.9f && bb.TimeSinceSeen < 3.5f;
                CurrentReason = pressing ? "Hunt (press vulnerable)" : (slicingCorner ? "Hunt (slice corner)" : "Hunt last known");
                intent.hasDestination = !slicingCorner || (huntDist > 4.2f);
                intent.destination = bb.targetLastKnown;
                intent.allowSprint = (huntDist > 8.5f && aggression >= 0.45f) || (pressing && huntDist > 6.5f);
                intent.crouch = false;
                intent.hasLookPoint = true;
                intent.lookPoint = bb.targetLastKnown + Vector3.up * 1.42f; // pre-aim angle while slicing corner
                TryQueueProactiveGrenade(bb, ref intent, fit, now);
                return intent;
            }

            // ---------------------------------------------------------- 6. investigate noise
            if (bb.hasNoise && now - bb.noiseTime < 8f && !(BotPosts.Any && Mathf.Abs(bb.noisePosition.y - bb.position.y) > BotPosts.Storey))
            {
                SetGoal(BotGoal.Investigate, now);
                CurrentReason = "Investigate noise";
                intent.goal = BotGoal.Investigate;
                intent.hasDestination = true;
                intent.destination = bb.noisePosition;
                intent.allowSprint = Vector3.Distance(bb.position, bb.noisePosition) > 10f;
                intent.hasLookPoint = true;
                intent.lookPoint = bb.noisePosition + Vector3.up * 1.4f;
                return intent;
            }

            // ---------------------------------------------------------- 6.5 active rotating Flag Zone (Smart Objective AI)
            if (flag != null)
            {
                Vector3 fPos = flag.ActiveFlagPosition;
                float distToFlag = Vector3.Distance(bb.position, fPos);
                if (!bb.targetVisible && (bb.target == null || bb.TimeSinceInfo > 3.2f || distToFlag > flag.ActiveRadius * 0.7f))
                    return ObjectiveFlag(bb, intent, flag, selfCombatant, now, urgent: false);
            }

            // ---------------------------------------------------------- 7. support the squad leader (TDM)
            if (bb.squadLeader != null && bb.squadLeader.IsAlive) return Follow(bb, intent, now);

            // ---------------------------------------------------------- 8. patrol
            return Patrol(bb, intent, now);
        }

        private BotIntent ObjectiveFlag(BotBlackboard bb, BotIntent intent, LR2.Game.FlagZoneController flag, Combatant self, float now, bool urgent)
        {
            SetGoal(BotGoal.MoveTo, now);
            CurrentReason = urgent ? "Urgent flag contest" : "Flag objective";
            intent.goal = BotGoal.MoveTo;
            Vector3 fPos = flag.ActiveFlagPosition;
            float distToFlag = Vector3.Distance(bb.position, fPos);
            flag.CountZoneOccupants(self, out int alliesInZone, out int alliesInCore, out int hostilesInZone, out Combatant closestHostile);

            int angleSlot = (self != null ? self.DisplayName.GetHashCode() : 0) & 7;
            Vector3 offsetDir = Quaternion.Euler(0f, angleSlot * 45f, 0f) * Vector3.forward;
            float aggression = bb.difficulty != null ? bb.difficulty.aggression : 0.55f;

            Vector3 desired;
            if (hostilesInZone > 0 || flag.State == LR2.Game.FlagZoneController.ZoneState.Contested)
            {
                // Contested Breach vs Tactical Ring Hold: aggressive bots crash closest hostile inside core; others pre-aim cross-pole cover
                if (aggression >= 0.55f && closestHostile != null)
                    desired = Vector3.Lerp(fPos, closestHostile.Position, 0.45f) + offsetDir * 0.9f;
                else
                    desired = fPos + offsetDir * Mathf.Min(flag.CoreRadius + 1.6f, flag.ActiveRadius * 0.5f);

                intent.hasLookPoint = true;
                Vector3 watchTarget = closestHostile != null ? closestHostile.Position : (bb.target != null ? bb.targetLastKnown : fPos);
                intent.lookPoint = watchTarget + Vector3.up * 1.38f;
            }
            else if (alliesInCore < 2)
            {
                // Core Anchor: claim inner 2.25x proximity core slot (<= 2.6m)
                desired = fPos + offsetDir * Mathf.Max(0.95f, flag.CoreRadius * 0.62f);
                if (bb.target != null)
                {
                    intent.hasLookPoint = true;
                    intent.lookPoint = bb.targetLastKnown + Vector3.up * 1.4f;
                }
            }
            else
            {
                // Perimeter Overwatch: allies already saturate 2.25x core -> fan out to outer ring and cover approach lanes
                float watchRad = Mathf.Clamp(flag.ActiveRadius * 0.58f, flag.CoreRadius + 1.8f, 7.2f);
                desired = fPos + offsetDir * watchRad;
                intent.hasLookPoint = true;
                intent.lookPoint = fPos + offsetDir * (watchRad + 10f) + Vector3.up * 1.4f;
            }

            if (NavMesh.SamplePosition(desired, out var nh, 3f, NavMesh.AllAreas)) desired = nh.position;
            intent.hasDestination = Vector3.Distance(bb.position, desired) > 1.3f;
            intent.destination = desired;
            intent.allowSprint = urgent ? (distToFlag > flag.CoreRadius + 1.5f) : (distToFlag > flag.ActiveRadius + 1.5f);
            intent.crouch = false;
            intent.target = bb.target;
            intent.allowFire = true;
            return intent;
        }

        private BotIntent Engage(BotBlackboard bb, BotIntent intent, float now, bool allowMove)
        {
            SetGoal(BotGoal.Engage, now);
            CurrentReason = "Engage target";
            intent.goal = BotGoal.Engage;
            intent.target = bb.target;
            intent.allowFire = true;
            float dist = bb.targetDistance;
            if (allowMove)
            {
                bool press = dist > 6.5f && bb.target != null && bb.difficulty != null && bb.difficulty.aggression >= 0.72f && TargetIsVulnerable(bb);
                if (press)
                {
                    CurrentReason = "Engage (press vulnerable)";
                    intent.hasDestination = true;
                    intent.destination = bb.targetLastKnown;
                    intent.allowSprint = !bb.targetVisible && dist > 8.5f;
                }
                else if (dist > intent.desiredRange * 1.15f || !bb.targetVisible)
                {
                    intent.hasDestination = true;
                    intent.destination = bb.targetLastKnown;
                    intent.allowSprint = !bb.targetVisible && dist > 10f;
                }
                else if (dist < 4.5f && bb.difficulty != null && bb.difficulty.aggression < 0.5f)
                {
                    intent.hasDestination = true;
                    intent.destination = AwayFrom(bb.position, bb.targetLastKnown, 4f);
                }

                // Objective discipline: if fighting inside an active flag zone, stay anchored inside the zone instead of chasing out
                var flag = LR2.Game.FlagZoneController.Instance;
                if (intent.hasDestination && flag != null && Vector3.Distance(bb.position, flag.ActiveFlagPosition) <= flag.ActiveRadius + 1f)
                {
                    Vector3 fromFlag = intent.destination - flag.ActiveFlagPosition;
                    fromFlag.y = 0f;
                    float maxKeep = Mathf.Max(2f, flag.ActiveRadius * 0.85f);
                    if (fromFlag.magnitude > maxKeep)
                    {
                        Vector3 clamped = flag.ActiveFlagPosition + fromFlag.normalized * maxKeep;
                        if (NavMesh.SamplePosition(clamped, out var nh, 2.5f, NavMesh.AllAreas)) clamped = nh.position;
                        intent.destination = clamped;
                    }
                }
            }
            intent.crouch = false;
            return intent;
        }

        private void TryQueueProactiveGrenade(BotBlackboard bb, ref BotIntent intent, HumanBehaviorProfile fit, float now)
        {
            if (intent.throwGrenade || fit == null || fit.grenadeRatePerMin <= 0.1f || _bot == null) return;
            if (_bot.Archetype == BotArchetype.DumbRobotic || LR2.Game.MatchManager.IsAimLabActive) return;
            if (_bot.Soldier == null || _bot.Soldier.GrenadesLeft <= 0 || _bot.Soldier.IsThrowingGrenade) return;
            if (bb.target == null || (bb.underFire && bb.health01 < 0.30f)) return;
            if (BotPosts.Any && bb.position.y > BotPosts.Storey && !OpenAbove(bb)) return;
            if (CloseMatch.On && CloseMatch.GoesEasyOn(_bot, bb.target)) return;
            if (bb.targetVisible && _bot.TimeSinceLastTargetAcquire < 1.10f && bb.targetDistance < 16f) return;

            float d = Vector3.Distance(bb.position, bb.targetLastKnown);
            float maxD = fit.grenadeMaxDistM > 0f ? fit.grenadeMaxDistM : 30f;
            if (!LR2World.IsEarthDefault) maxD *= Mathf.Min(1.6f, 1f / Mathf.Sqrt(Mathf.Max(0.15f, LR2World.GravityScale)));
            if (d < 5.2f || d > maxD) return;
            // v3i16: the player often throws two in a row (a quarter of throw gaps under 0.8 s)
            if (_grenadeFollowupAt > 0f && now >= _grenadeFollowupAt)
            {
                float due = _grenadeFollowupAt;
                _grenadeFollowupAt = -1f;
                // L: no second throw while still shooting at an enemy in view (the player's follow-ups come out of fights)
                bool midFight = bb.targetVisible && _bot.TimeSinceLastShot < 0.5f && fit.grenadeFiringScale < 1f;
                if (!midFight && now - due < 2.5f && (bb.targetVisible || bb.TimeSinceSeen <= 7.5f))
                {
                    QueueFrag(bb, ref intent, d, "Frag: follow-up");
                    return;
                }
            }
            // Throw to flush covered/recently-lost targets or open multi-lane skirmishes cleanly at profile rate
            bool flushCover = !bb.targetVisible && bb.TimeSinceSeen >= 0.20f && bb.TimeSinceSeen <= 7.5f;
            bool openEngageThrow = bb.targetVisible && d >= 6.8f;
            if (!flushCover && !openEngageThrow) return;
            if (now < _nextProactiveGrenadeAt) return;

            float tier = _bot.ContinuousTier;
            float tierMult = Mathf.Lerp(0.35f, 1.45f, Mathf.Clamp01(tier / 4.0f));
            if (_bot.IsAdaptiveMode && AdaptiveDifficultyTracker.PlayerRushTendency01 < 0.35f) tierMult *= 1.25f;
            if (tier < 0f) tierMult *= Mathf.Max(0.2f, 1f + tier);      // 12-23: an easy Recruit throws rarely
            float effPerMin = Mathf.Clamp(fit.grenadeRatePerMin * tierMult, 0.2f, 11.5f);
            float meanInterval = 60f / effPerMin;
            const float checkDt = 0.45f;
            float pCheck = Mathf.Clamp01((checkDt * 2.85f) / Mathf.Max(2.1f, meanInterval));
            pCheck = Mathf.Clamp01(pCheck * (openEngageThrow ? fit.grenadeVisibleThrowScale : fit.grenadeHiddenThrowScale));
            // 12-14: the player seldom throws while still shooting at an enemy in view; the throws come 0.5-1.5 s after the last
            // shot and in the first 3 s after the enemy leaves view (rates in HumanBehaviorProfile)
            float sinceShot = _bot.TimeSinceLastShot;
            float stateScale = 1f;
            if (bb.targetVisible) stateScale = sinceShot < 0.5f ? fit.grenadeFiringScale : (sinceShot < 1.5f ? fit.grenadeAfterShotScale : 1f);
            else if (bb.TimeSinceSeen < 1f) stateScale = fit.grenadeLostFreshScale;
            else if (bb.TimeSinceSeen < 3f) stateScale = fit.grenadeLostScale;
            if (_bot.Soldier.IsSprinting) stateScale *= fit.grenadeSprintScale;   // K: the player seldom decides a throw at a sprint
            pCheck = Mathf.Clamp01(pCheck * stateScale);
            if (Random.value < pCheck)
            {
                QueueFrag(bb, ref intent, d, flushCover ? "Frag: flush cover" : "Frag: pressure lane");
                _nextProactiveGrenadeAt = now + Mathf.Max(2.1f, meanInterval * Random.Range(0.20f, 0.42f));
                if (tier >= 0f && fit.grenadeFollowupProb > 0f && Random.value < fit.grenadeFollowupProb)
                    _grenadeFollowupAt = now + Random.Range(0.6f, 1.1f);
            }
            else
            {
                _nextProactiveGrenadeAt = now + checkDt;
            }
        }

        private void QueueFrag(BotBlackboard bb, ref BotIntent intent, float d, string reason)
        {
            intent.throwGrenade = true;
            intent.allowFire = false;
            intent.hasLookPoint = true;
            intent.lookPoint = bb.targetLastKnown + Vector3.up * (1.2f + d * 0.08f);
            CurrentReason = reason;
        }

        private static bool TargetIsVulnerable(BotBlackboard bb)
        {
            var target = bb.target;
            if (target == null) return false;
            float hp = target.Health != null ? target.Health.Normalized : 1f;
            var soldier = target.GetComponent<LR2.Characters.SoldierController>();
            bool reloading = soldier != null && soldier.IsReloading;
            return reloading || hp < 0.45f || bb.health01 > hp + 0.35f;
        }

        private BotIntent Flank(BotBlackboard bb, BotIntent intent, float now)
        {
            SetGoal(BotGoal.Flank, now);
            CurrentReason = "Flank in progress";
            intent.goal = BotGoal.Flank;
            intent.target = bb.target;
            intent.hasDestination = true;
            intent.destination = _flankDest;
            intent.allowSprint = !bb.targetVisible;
            if (Vector3.Distance(bb.position, _flankDest) < 2f) _flankUntil = 0f;
            intent.hasLookPoint = bb.target != null;
            intent.lookPoint = bb.targetLastKnown + Vector3.up * 1.4f;
            return intent;
        }

        private BotIntent Follow(BotBlackboard bb, BotIntent intent, float now)
        {
            var leader = bb.squadLeader;
            SetGoal(BotGoal.FollowLeader, now);
            CurrentReason = "Follow squad leader";
            intent.goal = BotGoal.FollowLeader;
            if (now >= _followRepickAt || _followOffset == Vector3.zero)
            {
                _followRepickAt = now + Random.Range(3f, 6f);
                float side = Random.value < 0.5f ? -1f : 1f;
                _followOffset = new Vector3(side * Random.Range(2.5f, 5f), 0f, -Random.Range(4f, 8f));
            }
            Vector3 leaderFwd = leader.ViewDirection;
            leaderFwd.y = 0f;
            if (leaderFwd.sqrMagnitude < 0.01f) leaderFwd = leader.transform.forward;
            Quaternion basis = Quaternion.LookRotation(leaderFwd.normalized);
            Vector3 slot = leader.Position + basis * _followOffset;
            if (NavMesh.SamplePosition(slot, out var hit, 3f, NavMesh.AllAreas)) slot = hit.position;

            float distToSlot = Vector3.Distance(bb.position, slot);
            intent.hasDestination = distToSlot > 2.5f;
            intent.destination = slot;
            intent.allowSprint = distToSlot > 8.5f;
            // Watch the angle the leader is NOT watching (rear/flank security).
            intent.hasLookPoint = true;
            Vector3 watch = Quaternion.AngleAxis(Mathf.Sign(_followOffset.x) * 75f, Vector3.up) * leaderFwd.normalized;
            intent.lookPoint = bb.position + watch * 10f + Vector3.up * 1.5f;
            return intent;
        }

        private BotIntent Patrol(BotBlackboard bb, BotIntent intent, float now, bool allowWatch = true)
        {
            SetGoal(BotGoal.Patrol, now);
            CurrentReason = "Patrol";
            intent.goal = BotGoal.Patrol;
            var fit = _bot != null ? _bot.ActiveProfile : null;
            bool wideRoam = allowWatch && fit != null && fit.fittedPlaystyle;
            bool arrived = Vector3.Distance(bb.position, _patrolDest) < 2f;
            if (_patrolDest == Vector3.zero || arrived || now > _patrolRepickAt)
            {
                if (_patrolPoint != null) _patrolPoint.lastVisitTime = now;
                PickPatrol(bb);
                _patrolRepickAt = now + (wideRoam ? 10f : 25f);
            }
            if (_patrolIsSearch) CurrentReason = "Search spawn";
            intent.hasDestination = true;
            intent.destination = _patrolDest;
            intent.allowSprint = Vector3.Distance(bb.position, _patrolDest) > (wideRoam ? 4.2f : 7.5f);
            if (allowWatch) TrySetWatchLookPoint(ref intent, bb, _patrolDest, now);
            return intent;
        }

        private static float SampleGauss()
        {
            float u1 = Mathf.Max(1e-6f, Random.value), u2 = Random.value;
            return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Cos(2f * Mathf.PI * u2);
        }

        /// <summary>B195: Watch likely entry sightlines with dwell hysteresis (2.2-4.2 s) and a tight forward cone when sprinting so bots look where they rush.</summary>
        private void TrySetWatchLookPoint(ref BotIntent intent, BotBlackboard bb, Vector3 moveTarget, float now)
        {
            Vector3 moveDir = moveTarget - bb.position;
            moveDir.y = 0f;
            if (moveDir.sqrMagnitude < 0.25f) moveDir = Vector3.forward;
            else moveDir.Normalize();

            if (bb.target != null && bb.TimeSinceInfo < 10f)
            {
                Vector3 toLkp = bb.targetLastKnown - bb.position;
                toLkp.y = 0f;
                if (toLkp.sqrMagnitude > 9f && toLkp.sqrMagnitude < 1600f)
                {
                    if (!intent.allowSprint || Vector3.Angle(moveDir, toLkp) <= 50f)
                    {
                        intent.hasLookPoint = true;
                        intent.lookPoint = bb.targetLastKnown + Vector3.up * 1.35f;
                        return;
                    }
                }
            }

            float maxAng = intent.allowSprint ? 42f : 65f;
            if (_hasWatchPoint && now < _watchHoldUntil)
            {
                Vector3 toCur = _watchPoint - bb.position;
                toCur.y = 0f;
                float curD = toCur.magnitude;
                if (curD >= 4.5f && curD <= 38f && Vector3.Angle(moveDir, toCur) <= maxAng + 18f)
                {
                    intent.hasLookPoint = true;
                    intent.lookPoint = _watchPoint;
                    return;
                }
            }

            TacticalPoint bestPt = null;
            float bestScore = float.MinValue;
            Vector3 eye = bb.position + Vector3.up * 1.55f;
            for (int i = 0; i < TacticalPoint.All.Count; i++)
            {
                var tp = TacticalPoint.All[i];
                if (tp == null) continue;
                Vector3 toTp = tp.transform.position - bb.position;
                toTp.y = 0f;
                float d = toTp.magnitude;
                if (d < 8f || d > 36f) continue;
                float ang = Vector3.Angle(moveDir, toTp);
                if (ang > maxAng) continue;
                Vector3 aimPt = tp.transform.position + Vector3.up * 1.35f;
                if (Physics.Linecast(eye, aimPt, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) continue;
                float score = tp.weight * 8f - ang * 0.20f - Mathf.Abs(d - 20f) * 0.2f;
                if (score > bestScore) { bestScore = score; bestPt = tp; }
            }
            if (bestPt != null)
            {
                _watchPoint = bestPt.transform.position + Vector3.up * 1.35f;
                _hasWatchPoint = true;
                _watchHoldUntil = now + Random.Range(2.2f, 4.2f);
                intent.hasLookPoint = true;
                intent.lookPoint = _watchPoint;
            }
            else
            {
                _hasWatchPoint = false;
            }
        }

        // B320 (t24, 12-18): in a network match a person may stand still at a spawn behind its walls, where no patrol looks. After
        // 20 s without contact a bot goes to search the spawn areas, the one it checked longest ago first. Network matches only, so
        // single player and the HLI benches stay the same.
        private float _contactAt = -1f;
        private readonly System.Collections.Generic.Dictionary<LR2.Game.SpawnPoint, float> _searchedAt = new System.Collections.Generic.Dictionary<LR2.Game.SpawnPoint, float>();
        public const float NetSearchAfter = 20f;
        private bool _patrolIsSearch;

        private bool TryPickNetSearch(BotBlackboard bb)
        {
            if (LR2.Net.NetGame.Instance == null || _bot == null) return false;
            if (_contactAt < 0f) _contactAt = bb.time;
            if (bb.target != null) _contactAt = Mathf.Max(_contactAt, bb.time - bb.TimeSinceInfo);
            if (bb.time - _contactAt < NetSearchAfter) return false;
            var self = _bot.Combatant;
            TeamId own = self != null ? self.Team : TeamId.None;
            LR2.Game.SpawnPoint best = null;
            float bestScore = float.MinValue;
            var spawns = LR2.Game.SpawnPoint.All;
            for (int i = 0; i < spawns.Count; i++)
            {
                var sp = spawns[i];
                if (sp == null) continue;
                if (own != TeamId.None && sp.team == own) continue;
                float dist = Vector3.Distance(bb.position, sp.transform.position);
                if (dist < 8f) continue;
                float since = _searchedAt.TryGetValue(sp, out float t) ? bb.time - t : 120f;
                if (since < 45f) continue;
                float score = Mathf.Min(since, 120f) - dist * 0.15f + Random.value * 12f;
                if (score > bestScore) { bestScore = score; best = sp; }
            }
            if (best == null || !NavMesh.SamplePosition(best.transform.position, out var hit, 3f, NavMesh.AllAreas)) return false;
            _searchedAt[best] = bb.time;
            _patrolPoint = null;
            _patrolDest = hit.position;
            return true;
        }

        private void PickPatrol(BotBlackboard bb)
        {
            _patrolIsSearch = false;
            if (TryPickNetSearch(bb)) { _patrolIsSearch = true; return; }
            if (BotPosts.Any && PickOpening(bb)) return;
            var fit = _bot != null ? _bot.ActiveProfile : null;
            bool wideRoam = _bot != null && _bot.Archetype != BotArchetype.DumbRobotic && fit != null && fit.fittedPlaystyle;
            var tacticalPoints = TacticalPoint.All;
            var spawnPoints = LR2.Game.SpawnPoint.All;
            if (wideRoam)
            {
                Vector2 centerXZ = Vector2.zero;
                int cnt = 0;
                for (int i = 0; i < tacticalPoints.Count; i++)
                {
                    var p = tacticalPoints[i];
                    if (p == null) continue;
                    centerXZ += new Vector2(p.transform.position.x, p.transform.position.z);
                    cnt++;
                }
                for (int i = 0; i < spawnPoints.Count; i++)
                {
                    var sp = spawnPoints[i];
                    if (sp == null) continue;
                    centerXZ += new Vector2(sp.transform.position.x, sp.transform.position.z);
                    cnt++;
                }
                if (cnt > 0) centerXZ /= cnt;
                float mapRad = 24f;
                for (int i = 0; i < tacticalPoints.Count; i++)
                {
                    var p = tacticalPoints[i];
                    if (p == null) continue;
                    mapRad = Mathf.Max(mapRad, Vector2.Distance(new Vector2(p.transform.position.x, p.transform.position.z), centerXZ));
                }
                for (int i = 0; i < spawnPoints.Count; i++)
                {
                    var sp = spawnPoints[i];
                    if (sp == null) continue;
                    mapRad = Mathf.Max(mapRad, Vector2.Distance(new Vector2(sp.transform.position.x, sp.transform.position.z), centerXZ));
                }
                _patrolQuadrant = (_patrolQuadrant + 2 + Random.Range(-1, 2) + 4) % 4;
                float qx = (_patrolQuadrant == 0 || _patrolQuadrant == 1) ? 1f : -1f;
                float qz = (_patrolQuadrant == 0 || _patrolQuadrant == 2) ? 1f : -1f;

                float bestWide = float.MinValue;
                Vector3 bestPos = Vector3.zero;
                TacticalPoint bestTp = null;

                void Consider(Vector3 rawPos, TacticalPoint tp, float weight, float sinceVisit)
                {
                    float distCur = Vector3.Distance(bb.position, rawPos);
                    if (distCur < 14f) return;
                    Vector2 off = new Vector2(rawPos.x, rawPos.z) - centerXZ;
                    float radial = off.magnitude;
                    bool inQuad = off.x * qx >= -2f && off.y * qz >= -2f;
                    float sc = (inQuad ? 34f : 0f) + (radial / Mathf.Max(8f, mapRad)) * 68f + sinceVisit * 1.1f + weight * 1.5f + Random.value * 16f;
                    if (BotPosts.Any) sc += BotPosts.Near(rawPos, bb.position) * 2f;
                    if (sc > bestWide)
                    {
                        bestWide = sc;
                        bestPos = rawPos;
                        bestTp = tp;
                    }
                }

                for (int i = 0; i < tacticalPoints.Count; i++)
                {
                    var p = tacticalPoints[i];
                    if (p == null || p == _patrolPoint || !BotPosts.ForPatrol(p.transform.position)) continue;
                    Consider(p.transform.position, p, p.weight, Mathf.Min(60f, bb.time - p.lastVisitTime));
                }
                for (int i = 0; i < spawnPoints.Count; i++)
                {
                    var sp = spawnPoints[i];
                    if (sp == null || !BotPosts.ForPatrol(sp.transform.position)) continue;
                    Consider(sp.transform.position, null, 0.5f, Mathf.Min(60f, bb.time - sp.lastUsedTime));
                }
                for (int k = 0; k < 8; k++)
                {
                    float ang = Mathf.Atan2(qz, qx) + Random.Range(-0.72f, 0.72f);
                    float rRing = Random.Range(0.84f, 1.32f) * mapRad;
                    Vector3 sample = new Vector3(centerXZ.x + Mathf.Cos(ang) * rRing, bb.position.y, centerXZ.y + Mathf.Sin(ang) * rRing);
                    if (NavMesh.SamplePosition(sample, out var outerHit, 5.5f, NavMesh.AllAreas))
                        Consider(outerHit.position, null, 0.9f, 40f);
                }
                if (bestWide > float.MinValue && NavMesh.SamplePosition(bestPos, out var navHit, 3.5f, NavMesh.AllAreas))
                {
                    _patrolPoint = bestTp;
                    _patrolDest = navHit.position;
                    return;
                }
            }

            float best = float.MinValue;
            TacticalPoint choice = null;
            for (int i = 0; i < tacticalPoints.Count; i++)
            {
                var p = tacticalPoints[i];
                if (p == null || p == _patrolPoint || !BotPosts.ForPatrol(p.transform.position)) continue;
                float sinceVisit = Mathf.Min(60f, bb.time - p.lastVisitTime);
                float dist = Vector3.Distance(bb.position, p.transform.position);
                float latSpan = Mathf.Abs(p.transform.position.z - bb.position.z);
                float score = p.weight * 20f + sinceVisit * 0.5f + latSpan * 0.45f - Mathf.Abs(dist - 18f) * 0.2f + Random.value * 14f;
                if (BotPosts.Any) score += BotPosts.Near(p.transform.position, bb.position);
                if (score > best)
                {
                    best = score;
                    choice = p;
                }
            }
            _patrolPoint = choice;
            if (choice != null)
            {
                _patrolDest = choice.transform.position;
                return;
            }
            // No tactical points: random reachable point.
            for (int i = 0; i < 8; i++)
            {
                Vector3 rnd = bb.position + new Vector3(Random.Range(-22f, 22f), 0f, Random.Range(-22f, 22f));
                if (NavMesh.SamplePosition(rnd, out var hit, 4f, NavMesh.AllAreas))
                {
                    _patrolDest = hit.position;
                    return;
                }
            }
            _patrolDest = bb.position;
        }

        private bool TryPickFlank(BotBlackboard bb, out Vector3 flank)
        {
            flank = Vector3.zero;
            Vector3 toTarget = bb.targetLastKnown - bb.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 25f) return false;
            float best = float.MinValue;
            var tacticalPoints = TacticalPoint.All;
            for (int i = 0; i < tacticalPoints.Count; i++)
            {
                var p = tacticalPoints[i];
                if (p == null) continue;
                Vector3 fromTarget = p.transform.position - bb.targetLastKnown;
                fromTarget.y = 0f;
                float d = fromTarget.magnitude;
                if (d < 6f || d > 30f) continue;
                // Prefer points that attack the target from ~90 degrees off the current line.
                float angle = Vector3.Angle(-toTarget, fromTarget);
                float score = -Mathf.Abs(angle - 90f) + p.weight * 10f + Random.value * 15f;
                if (score > best)
                {
                    best = score;
                    flank = p.transform.position;
                }
            }
            for (int k = 0; k < 4; k++)
            {
                Vector3 perp = Vector3.Cross(Vector3.up, toTarget.normalized);
                float side = (k % 2 == 0) ? 1f : -1f;
                Vector3 probe = bb.targetLastKnown + perp * (side * Random.Range(14f, 26f)) + (-toTarget.normalized * Random.Range(4f, 12f));
                if (NavMesh.SamplePosition(probe, out var navFlank, 4.5f, NavMesh.AllAreas))
                {
                    float sc = 8f + Random.value * 14f;
                    if (sc > best)
                    {
                        best = sc;
                        flank = navFlank.position;
                    }
                }
            }
            return best > float.MinValue;
        }

        private bool PickCover(BotBlackboard bb, Vector3 threat, float maxDistance)
        {
            ReleaseCover();
            CoverPoint best = null;
            float bestScore = float.MinValue;
            Vector3 threatEye = threat + Vector3.up * 1.5f;
            var coverPoints = CoverPoint.All;
            for (int i = 0; i < coverPoints.Count; i++)
            {
                var c = coverPoints[i];
                if (c == null || (c.occupant != null && c.occupant != _bot)) continue;
                Vector3 p = c.transform.position;
                float dist = Vector3.Distance(bb.position, p);
                if (dist > maxDistance) continue;
                if (BotPosts.Any && Mathf.Abs(p.y - bb.position.y) > 2.2f) continue;       // under his feet is near only in a straight line
                float h = c.crouchCover ? 0.9f : 1.5f;
                bool hidden = Physics.Linecast(threatEye, p + Vector3.up * h, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
                if (!hidden) continue;
                float score = -dist - (Vector3.Distance(p, threat) < 6f ? 30f : 0f) + Random.value * 3f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            if (best == null) return false;
            _cover = best;
            _cover.occupant = _bot;
            return true;
        }

        private void ReleaseCover()
        {
            if (_cover != null && _cover.occupant == _bot) _cover.occupant = null;
            _cover = null;
        }

        private static Vector3 AwayFrom(Vector3 from, Vector3 threat, float distance)
        {
            Vector3 dir = from - threat;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = Random.insideUnitSphere;
            dir.y = 0f;
            Vector3 p = from + dir.normalized * distance;
            return NavMesh.SamplePosition(p, out var hit, 5f, NavMesh.AllAreas) ? hit.position : from;
        }

        private static void LookAtThreat(ref BotIntent intent, BotBlackboard bb)
        {
            if (bb.target == null) return;
            intent.hasLookPoint = true;
            intent.lookPoint = bb.targetLastKnown + Vector3.up * 1.4f;
        }

        private void SetGoal(BotGoal goal, float now)
        {
            if (_goal == goal) return;
            _goal = goal;
            _goalSince = now;
        }

        private BotIntent ThinkDumb(BotBlackboard bb, BotIntent intent, float now)
        {
            if (bb.target != null && bb.targetVisible)
            {
                SetGoal(BotGoal.Engage, now);
                CurrentReason = "Dumb: engage";
                intent.goal = BotGoal.Engage;
                intent.target = bb.target;
                intent.allowFire = true;
                intent.hasDestination = bb.targetDistance > intent.desiredRange * 0.95f;
                intent.destination = bb.targetLastKnown;
                intent.allowSprint = false;
                LookAtThreat(ref intent, bb);
                return intent;
            }
            if (bb.target != null && bb.TimeSinceInfo < 8f)
            {
                SetGoal(BotGoal.Hunt, now);
                CurrentReason = "Dumb: hunt";
                intent.goal = BotGoal.Hunt;
                intent.target = bb.target;
                intent.hasDestination = true;
                intent.destination = bb.targetLastKnown;
                intent.allowSprint = false;
                return intent;
            }
            var flag = LR2.Game.FlagZoneController.Instance;
            if (flag != null)
            {
                SetGoal(BotGoal.MoveTo, now);
                CurrentReason = "Dumb: flag";
                intent.goal = BotGoal.MoveTo;
                intent.hasDestination = Vector3.Distance(bb.position, flag.ActiveFlagPosition) > 2f;
                intent.destination = flag.ActiveFlagPosition;
                intent.allowSprint = false;
                return intent;
            }
            var pat = Patrol(bb, intent, now, allowWatch: false);
            CurrentReason = _patrolIsSearch ? "Dumb: search spawn" : "Dumb: patrol";
            pat.allowSprint = false;
            return pat;
        }
    }
}

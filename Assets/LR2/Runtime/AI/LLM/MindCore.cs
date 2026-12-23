using System;

namespace LR2.AI.LLM
{
    /// <summary>What the bot notices at one moment. Filled by the game side, plain numbers only.</summary>
    public struct MindSense
    {
        public float now;
        /// <summary>0 to 1.</summary>
        public float health, ammo;
        public bool reloading;
        /// <summary>An enemy is in view, how far he is, and how many he has seen in the last seconds.</summary>
        public bool sees;
        public float distance;
        public int seenLately;
        /// <summary>He knows of somebody (seen or heard). The times are seconds since then, a big number means never.</summary>
        public bool knowsOne;
        public float sinceSeen, sinceHit, sinceMiss, sinceHeard;
        public float heardDistance;
        /// <summary>Way (m) to the place the mind has named last (<see cref="MindCore.Place"/>).</summary>
        public float placeDistance;
        /// <summary>Way (m) to where the sound came from.</summary>
        public float noiseDistance;
        public MindSituation situation;
    }

    /// <summary>How he moves while he fights.</summary>
    public enum MindFight { None, Push, Strafe, Back, Hold, Peek, Close, Leave, Cover }

    /// <summary>
    /// The head of one LLM bot: it takes in what happens, waits as long as this person needs for it, and then decides by his plan.
    /// Nothing here knows Unity, positions or other bots, so the test in Tools/llmtest runs the real thing.
    /// <list type="bullet">
    /// <item>Every situation (somebody in view, hurt, shot at from nowhere, short of rounds, out of sight, a sound, quiet) is felt only
    /// after a time drawn for this one event. A situation that is over before that never changes anything.</item>
    /// <item>What he then does is the word of his plan, or, now and then, what lies in his nature.</item>
    /// <item>A new plan waits for a pause: a respawn, the end of a fight, a quiet moment. Never while he sees somebody.</item>
    /// <item>Without any plan from outside he makes his own, of the same shape, so nobody can tell the two apart by watching.</item>
    /// </list>
    /// </summary>
    public sealed class MindCore
    {
        private struct Episode
        {
            public bool raw, on;
            public float due, since;
            public int serial;
        }

        private const float Never = 1e6f;

        public readonly LlmPerson person;
        public readonly MindMap map;
        private readonly MindRandom _r;

        // ------------------------------------------------------------------ plans
        public LlmPlan Plan { get; private set; }
        /// <summary>A plan that has come but is not in use yet.</summary>
        public LlmPlan Waiting { get; private set; }
        public int PlansReceived { get; private set; }
        public int PlansUsed { get; private set; }
        public int OwnPlans { get; private set; }
        public float PlanSince { get; private set; }
        private float _keepFor = 30f, _takeAt, _ownAt, _behindAgainAt;
        private bool _wantNew;
        private float _urge;

        // ------------------------------------------------------------------ what he has made up his mind to
        /// <summary>None while nobody is in view or he has not taken it in yet.</summary>
        public MindFight Fight { get; private set; }
        public int FightSerial { get; private set; }
        /// <summary>Somebody is in view, but his head has not got there yet: hands and eyes may act, his feet go on.</summary>
        public bool Noticing => _contact.raw && !_contact.on;
        /// <summary>Somebody is in view and he has not seen him yet, or lets him go: one in ten who come into view by surprise. He takes him in
        /// later, or at once when he is hit or the other one is very close.</summary>
        public bool Overlooks => _overlooks && Noticing;
        private bool _overlooks;
        /// <summary>The enemy has just gone out of view and he has not decided what to do about it.</summary>
        public bool Settling => _lost.raw && !_lost.on && !_lostDone;

        public bool Hurt => _hurt.on && !_hurtDone;
        public PlanHurt HurtWay { get; private set; }
        public int HurtSerial => _hurt.serial;
        public bool Unseen => _unseen.on && !_unseenDone;
        public PlanUnseen UnseenWay { get; private set; }
        public int UnseenSerial => _unseen.serial;
        public bool LowAmmo => _ammo.on;
        public PlanAmmo AmmoWay { get; private set; }
        public int AmmoSerial => _ammo.serial;
        public bool Lost => _lost.on && !_lostDone;
        public PlanLost LostWay { get; private set; }
        public int LostSerial => _lost.serial;
        public float LostSince => _lost.since;
        public bool Heard => _heard.on && !_heardDone;
        public PlanHeard HeardWay { get; private set; }
        public int HeardSerial => _heard.serial;
        public bool Quiet { get; private set; }
        public PlanQuiet QuietWay { get; private set; }

        /// <summary>The place he is on his way to or stands at (index of the map, -1 = none).</summary>
        public int Place { get; private set; } = -1;
        public int PlaceSerial { get; private set; }
        public bool Staying { get; private set; }

        /// <summary>Decisions so far and how long they took on average (s), for the log.</summary>
        public int Decisions { get; private set; }
        public float MeanDecisionSec => Decisions > 0 ? _delaySum / Decisions : 0f;
        private float _delaySum;

        private Episode _contact, _class, _hurt, _unseen, _ammo, _lost, _heard;
        private int _rawClass = -1, _feltClass = -1;
        private float _rethinkAt;
        private float _hurtUntil, _hurtAgainAt, _unseenUntil, _unseenAgainAt, _lostUntil, _heardUntil, _heardAgainAt;
        private bool _hurtDone, _unseenDone, _lostDone = true, _heardDone;
        private float _quietFrom, _quietNeed, _quietUntil;
        private int _step = -1;
        private float _stayUntil, _tripSpent, _last;
        private bool _detour;
        private readonly float[] _visited;
        private int _deathsInRow;
        private float _aliveSince;

        public MindCore(LlmPerson person, MindMap map, int seed)
        {
            this.person = person;
            this.map = map ?? new MindMap();
            _r = new MindRandom(MindRandom.Combine(seed, 77));
            _visited = new float[this.map.Count];
            for (int i = 0; i < _visited.Length; i++) _visited[i] = -Never;
            _quietNeed = person.quietSec * _r.Range(0.7f, 1.4f);
            Plan = MakeOwn(new MindSituation { here = -1 });
            OwnPlans = 1;
        }

        public int DeathsInRow => _deathsInRow;
        /// <summary>How often he does what his plan says.</summary>
        public float Faith => 0.65f + 0.27f * person.consistency;

        // ------------------------------------------------------------------ time
        /// <summary>One wait between an event and the changed decision.</summary>
        private float Wait(float scale)
        {
            float d = _r.LogNormal(person.decideSec * scale, person.decideSigma, 0.12f, 2.6f);
            Decisions++;
            _delaySum += d;
            return d;
        }

        /// <summary>Follows a condition with this person's delay. True in the step in which it is felt for the first time.</summary>
        private bool Feel(ref Episode e, bool raw, float now, float scale, float letGo)
        {
            if (raw != e.raw)
            {
                e.raw = raw;
                e.due = now + (raw ? (e.on ? 0f : Wait(scale)) : letGo);
            }
            if (e.on == e.raw || now < e.due) return false;
            e.on = e.raw;
            if (!e.on) return false;
            e.since = now;
            e.serial++;
            return true;
        }

        // ------------------------------------------------------------------ one look at the situation
        public void Step(in MindSense s)
        {
            float now = s.now;
            float dt = _last > 0f ? Math.Min(1f, Math.Max(0f, now - _last)) : 0f;
            _last = now;

            // ---- somebody in view
            bool expecting = _lost.on || _heard.on || _unseen.on;
            bool wasInView = _contact.raw;
            bool contactNew = Feel(ref _contact, s.sees || (_contact.on && s.sinceSeen < 0.6f), now, expecting ? 0.45f : 0.7f, 0.1f);
            if (_contact.raw && !wasInView && !_contact.on)
            {
                _overlooks = !expecting && s.sinceHit > 3f && s.distance > 0.7f * person.nearM && _r.Chance(0.10f * (float)Math.Exp(-1.1f * (person.awareness - 0.5f)));
                if (_overlooks) _contact.due += _r.LogNormal(1.1f, 0.4f, 0.5f, 2.6f);
            }
            else if (_overlooks && (s.sinceHit < 0.5f || s.sinceMiss < 0.5f || s.distance < 0.6f * person.nearM))
            {
                _overlooks = false;
                _contact.due = Math.Min(_contact.due, now + Wait(0.6f));
            }
            if (!_contact.raw || _contact.on) _overlooks = false;
            if (contactNew)
            {
                _rawClass = _feltClass = ClassOf(s, -1);
                ChooseFight(s, now);
                _lostDone = true;                                    // the old loss is over
            }
            if (!_contact.on) { Fight = MindFight.None; _feltClass = _rawClass = -1; _class = default; }
            else
            {
                int c = ClassOf(s, _feltClass);
                if (c != _rawClass) { _rawClass = c; _class.raw = false; }
                _class.on = false;
                if (Feel(ref _class, c != _feltClass, now, 0.8f, 0f)) { _feltClass = c; ChooseFight(s, now); }
                else if (now >= _rethinkAt) ChooseFight(s, now);     // nobody fights the same way for ten seconds
            }

            // ---- hurt
            bool hurtRaw = s.health < Plan.hurtAt && (s.sinceHit < 3f || s.sees || s.sinceSeen < 4f);
            bool hurtNew = Feel(ref _hurt, hurtRaw || Hurt, now, 0.9f, 0.4f);
            if (!hurtNew && _hurt.on && _hurtDone && now >= _hurtAgainAt && s.sinceHit < 1f)
            {
                _hurt.serial++;                                      // hurt once more: the body picks a new place, not the one of the last time
                hurtNew = true;
            }
            if (hurtNew)
            {
                HurtWay = Take(Plan.hurt, p => p.hurt);
                _hurtDone = false;                                   // once begun it lasts its time, also when the shooting has stopped
                _hurtUntil = now + (HurtWay == PlanHurt.Cover ? _r.LogNormal(4f + 3.5f * person.patience, 0.3f, 3f, 11f) : _r.LogNormal(4.5f, 0.3f, 2.5f, 8f));
            }
            if (_hurt.on && !_hurtDone && (now >= _hurtUntil || s.health > Math.Max(0.7f, Plan.hurtAt + 0.25f)))
            {
                _hurtDone = true;
                _hurtAgainAt = now + _r.Range(2.5f, 5f);
            }

            // ---- shot at by somebody he does not see
            bool unseenRaw = (s.sinceHit < 1.4f || s.sinceMiss < 1f) && !s.sees && s.sinceSeen > 2.2f;
            bool unseenNew = Feel(ref _unseen, unseenRaw || Unseen, now, 0.9f, 0.3f);
            if (!unseenNew && _unseen.on && _unseenDone && unseenRaw && now >= _unseenAgainAt)
            {
                _unseen.serial++;
                unseenNew = true;
            }
            if (unseenNew)
            {
                UnseenWay = Take(Plan.unseen, p => p.unseen);
                _unseenDone = false;
                _unseenUntil = now + _r.LogNormal(2.4f, 0.35f, 1.2f, 5f);
            }
            if (!_unseenDone && _unseen.serial > 0 && (now >= _unseenUntil || s.sees))
            {
                _unseenDone = true;
                _unseenAgainAt = now + _r.Range(1.5f, 4f);
            }

            // ---- short of rounds
            if (Feel(ref _ammo, s.ammo < person.lowAmmoAt && !s.reloading && (s.sees || s.sinceSeen < 5f), now, 1.2f, 0f))
                AmmoWay = Take(Plan.ammo, p => p.ammo);

            // ---- out of sight (only somebody he had really taken in)
            bool lostRaw = s.knowsOne && !s.sees && !_contact.on && s.sinceSeen < 12f && _contact.serial > 0 && s.sinceSeen < now - _aliveSince;
            if (lostRaw && !_lost.raw) _lostDone = false;
            if (Feel(ref _lost, lostRaw, now, 0.8f, 0f))
            {
                LostWay = Take(Plan.lost, p => p.lost);
                switch (LostWay)
                {
                    case PlanLost.Chase: _lostUntil = now + _r.LogNormal(person.chaseSec, 0.35f, 1f, 14f); break;
                    case PlanLost.Wait: _lostUntil = now + _r.LogNormal(1.5f + 5f * person.patience, 0.35f, 1f, 10f); break;
                    case PlanLost.Flank: _lostUntil = now + _r.Range(7f, 10f); break;
                    case PlanLost.Watch: _lostUntil = now + _r.LogNormal(2.3f + 1.6f * person.patience, 0.4f, 1.2f, 8f); break;
                    default: _lostUntil = now; break;
                }
            }
            if (_lost.on && !_lostDone && now >= _lostUntil) _lostDone = true;
            if (!lostRaw && s.sinceSeen >= 12f) _lostDone = true;

            // ---- a sound
            bool heardRaw = s.sinceHeard < 3.5f && !s.sees && s.sinceSeen > 3f && s.heardDistance < 48f && now >= _heardAgainAt && !Lost && !Unseen;
            if (Feel(ref _heard, heardRaw || Heard, now, 1.2f, 0.5f))
            {
                HeardWay = Take(Plan.heard, p => p.heard);
                _heardDone = false;
                _heardUntil = now + (HeardWay == PlanHeard.Go ? _r.LogNormal(6.5f, 0.3f, 3f, 11f)
                                   : HeardWay == PlanHeard.Wait ? _r.LogNormal(1.2f + 4f * person.patience, 0.35f, 0.8f, 8f)
                                   : _r.Range(0.7f, 1.6f));
            }
            if (!_heardDone && _heard.serial > 0 &&
                (now >= _heardUntil || s.sees || Unseen || (HeardWay == PlanHeard.Go && _heard.on && s.noiseDistance < 2.5f && now - _heard.since > 0.5f)))
            {
                _heardDone = true;
                _heardAgainAt = now + _r.Range(3.5f, 9f);
                _heard.on = _heard.raw = false;                      // the next sound is a new one
            }

            // ---- nobody for a long time
            if (s.sees || s.sinceSeen < 3f || s.sinceHit < 3f || (Heard && HeardWay != PlanHeard.Pass)) { _quietFrom = now; Quiet = false; }
            if (!Quiet && now - Math.Max(_quietFrom, _aliveSince) > _quietNeed)
            {
                Quiet = true;
                QuietWay = Take(Plan.quiet, p => p.quiet);
                _quietNeed = person.quietSec * _r.Range(0.7f, 1.4f);
                _quietUntil = now + _r.Range(12f, 22f);
                _urge += 0.3f;
                if ((Plan.change & PlanChange.Quiet) != 0) WantNew(now);
                GoQuiet(s, now);
            }
            if (Quiet && now >= _quietUntil) { Quiet = false; _quietFrom = now; }

            StepPlaces(s, now, dt);
            StepPlans(s, now);
        }

        // ------------------------------------------------------------------ deciding
        /// <summary>The word of the plan, or now and then what he would do by nature.</summary>
        private T Take<T>(T word, Func<LlmPlan, T> pick) =>
            _r.Chance(Faith) ? word : pick(LlmPlan.Own(person, map, new MindSituation { here = -1 }, _r));

        private int ClassOf(in MindSense s, int before)
        {
            if (s.seenLately >= 2) return 3;
            float near = person.nearM * (before == 0 ? 1.25f : 1f), far = person.farM * (before == 2 ? 0.85f : 1f);
            return s.distance < near ? 0 : s.distance > far ? 2 : 1;
        }

        private void ChooseFight(in MindSense s, float now)
        {
            float c = person.courage;
            MindFight way;
            switch (_feltClass)
            {
                case 0:
                    var near = Take(Plan.near, p => p.near);
                    way = near == PlanNear.Push ? MindFight.Push : near == PlanNear.Back ? MindFight.Back : MindFight.Strafe;
                    break;
                case 2:
                    var far = Take(Plan.far, p => p.far);
                    way = far == PlanFar.Close ? MindFight.Close : far == PlanFar.Leave ? MindFight.Leave : far == PlanFar.Peek ? MindFight.Peek : MindFight.Hold;
                    break;
                case 3:
                    var many = Take(Plan.many, p => p.many);
                    way = many == PlanMany.Fight ? MindFight.Strafe : many == PlanMany.Leave ? MindFight.Leave : MindFight.Cover;
                    break;
                default:
                    // between near and far the plan says nothing of its own: the word for near counts half
                    if (_r.Chance(0.45f)) way = Plan.near == PlanNear.Push ? MindFight.Push : Plan.near == PlanNear.Back ? MindFight.Cover : MindFight.Strafe;
                    else way = _r.Pick(0.37f * (float)Math.Exp(1.1f * (c - 0.5f)), 0.48f, 0.06f * (float)Math.Exp(1.3f * (0.5f - c)), 0.09f) switch
                    {
                        0 => MindFight.Push,
                        1 => MindFight.Strafe,
                        2 => MindFight.Cover,
                        _ => MindFight.Peek
                    };
                    break;
            }
            Fight = way;
            FightSerial++;
            _rethinkAt = now + _r.LogNormal(4.2f, 0.35f, 2.2f, 9f);
        }

        // ------------------------------------------------------------------ places
        private void StepPlaces(in MindSense s, float now, float dt)
        {
            if (map.Count == 0) { Place = -1; Staying = false; return; }
            if (Place < 0 || Place >= map.Count) NextPlace(now);
            bool busy = _contact.raw || Hurt || Unseen || Lost || Settling || (Heard && HeardWay != PlanHeard.Pass);
            if (busy) { Staying = false; return; }
            if (s.placeDistance < 2.6f)
            {
                if (!Staying)
                {
                    Staying = true;
                    _visited[Place] = now;
                    float stay = Plan.stay * _r.LogNormal(1f, 0.4f, 0.4f, 2.2f);
                    if (Plan.pace == PlanPace.Fast) stay *= 0.6f;
                    if (Quiet) stay = QuietWay == PlanQuiet.Listen ? _r.Range(4f, 9f) : stay * 0.35f;
                    _stayUntil = now + stay;
                }
                if (now >= _stayUntil) NextPlace(now);
                return;
            }
            if (Staying && s.placeDistance > 7f) Staying = false;
            if (Staying && now >= _stayUntil) { NextPlace(now); return; }
            if (!Staying && (_tripSpent += dt) > 32f) NextPlace(now);             // no way there
        }

        private void NextPlace(float now)
        {
            int before = Place;
            Staying = false;
            _tripSpent = 0f;
            if (Plan.go.Length == 0) { SetPlace(Freshest(before, now)); return; }
            _step++;
            // after a full round somebody who is not very steady looks in somewhere else
            if (!_detour && _step >= Plan.go.Length && _step % Plan.go.Length == 0 && _r.Chance(0.55f - 0.3f * person.consistency))
            {
                _detour = true;
                _step--;
                SetPlace(Freshest(before, now));
                return;
            }
            _detour = false;
            int next = Plan.go[_step % Plan.go.Length];
            if (next == before && Plan.go.Length > 1) next = Plan.go[++_step % Plan.go.Length];
            SetPlace(next == before ? Freshest(before, now) : next);
        }

        private void SetPlace(int i)
        {
            Place = i;
            PlaceSerial++;
        }

        /// <summary>A place he has not been to for long, with some chance in it.</summary>
        private int Freshest(int not, float now)
        {
            int best = 0;
            float bestScore = float.MinValue;
            for (int i = 0; i < map.Count; i++)
            {
                if (i == not && map.Count > 1) continue;
                float score = Math.Min(90f, now - _visited[i]) + _r.Range(0f, 45f) + map.places[i].weight * 12f
                              - (not >= 0 ? map.Distance(not, i) * (0.9f - 0.8f * person.roaming) : 0f);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        private void GoQuiet(in MindSense s, float now)
        {
            if (map.Count == 0) return;
            int target = -1;
            float best = float.MaxValue;
            switch (QuietWay)
            {
                case PlanQuiet.Centre:
                    for (int i = 0; i < map.Count; i++) if (map.places[i].ring + _r.Range(0f, 0.2f) is float c && c < best) { best = c; target = i; }
                    break;
                case PlanQuiet.Edge:
                    for (int i = 0; i < map.Count; i++) if (-map.places[i].ring + _r.Range(0f, 0.35f) is float e && e < best && i != Place) { best = e; target = i; }
                    break;
                case PlanQuiet.Seek:
                    if (s.situation.knowsEnemy)
                        for (int i = 0; i < map.Count; i++) { float d = map.Distance(i, s.situation.enemyX, s.situation.enemyZ); if (d < best && i != Place) { best = d; target = i; } }
                    else target = Freshest(Place, now);
                    break;
                case PlanQuiet.Roam:
                    target = Freshest(Place, now);
                    break;
                default:                                             // listen: stay where he is, or at the next place
                    return;
            }
            if (target < 0 || target == Place) return;
            _tripSpent = 0f;
            Staying = false;
            SetPlace(target);
        }

        // ------------------------------------------------------------------ plans
        /// <summary>A plan has come from outside. He keeps it in mind and changes over when it suits him.</summary>
        public void Offer(LlmPlan plan, float now)
        {
            if (plan == null) return;
            PlansReceived++;
            Waiting = plan;
            _takeAt = now + _r.LogNormal(3.5f, 0.5f, 1f, 12f);
        }

        /// <summary>How much he would like to have a new plan since the last question; reading it sets it back.</summary>
        public float TakeUrge()
        {
            float u = _urge;
            _urge = 0f;
            return u;
        }

        private void WantNew(float now)
        {
            if (_wantNew) return;
            _wantNew = true;
            _ownAt = now + _r.LogNormal(2.2f, 0.4f, 0.8f, 7f);
        }

        /// <summary>True in a natural pause, the only time in which he changes his plan.</summary>
        private bool Calm(in MindSense s) =>
            !_contact.raw && !Hurt && !Unseen && !Lost && !Settling && s.sinceHit > 3f && s.sinceSeen > 2.5f;

        private void StepPlans(in MindSense s, float now)
        {
            float age = now - PlanSince;
            if (!_wantNew && age > (Plan.fromModel ? 150f : 80f)) WantNew(now);
            if (!_wantNew && s.situation.behind >= 4 && age > 40f && now >= _behindAgainAt && (Plan.change & PlanChange.Losing) != 0)
            {
                _behindAgainAt = now + 75f;
                _urge += 0.25f;
                WantNew(now);
            }
            if (!Calm(s)) return;
            if (Waiting != null && now >= _takeAt && (age >= _keepFor || _wantNew))
            {
                Change(Waiting, now);
                PlansUsed++;
                Waiting = null;
                return;
            }
            if (_wantNew && Waiting == null && now >= _ownAt && age > 12f)
            {
                Change(MakeOwn(s.situation), now);
                OwnPlans++;
            }
        }

        private LlmPlan MakeOwn(MindSituation s)
        {
            s.deathsInRow = _deathsInRow;
            return LlmPlan.Own(person, map, s, _r);
        }

        private void Change(LlmPlan plan, float now)
        {
            Plan = plan;
            PlanSince = now;
            _wantNew = false;
            _keepFor = _r.LogNormal(26f + 14f * person.patience, 0.3f, 14f, 75f);
            _step = -1;
            _detour = false;
            if (map.Count > 0) NextPlace(now);
        }

        /// <summary>The words he would use for himself now: his own plan in this situation, to fill the gaps of an answer.</summary>
        public LlmPlan OwnNow(MindSituation s) => MakeOwn(s);

        // ------------------------------------------------------------------ life
        public void OnDeath(float now)
        {
            _deathsInRow++;
            _urge += 0.34f;
            bool planSays = (Plan.change & PlanChange.Death) != 0;
            if (_r.Chance(planSays ? 0.85f : 0.2f + 0.3f * (1f - person.calm))) WantNew(now);
            Clear();
        }

        public void OnKill(float now)
        {
            _deathsInRow = 0;
            if ((Plan.change & PlanChange.Kill) != 0 && _r.Chance(0.6f)) WantNew(now);
        }

        public void OnRespawn(float now)
        {
            Clear();
            _aliveSince = now;
            _quietFrom = now;
            _last = now;
            if (Waiting != null) _takeAt = Math.Min(_takeAt, now + _r.Range(0.3f, 1.8f));     // the moment in which people make up their mind anew
            _ownAt = Math.Min(_ownAt, now + _r.Range(0.3f, 1.8f));
            _step = Math.Max(-1, _step - 1);                         // on to the place he had wanted to go to
            _detour = false;
            if (map.Count > 0) NextPlace(now);
        }

        private void Clear()
        {
            int c = _contact.serial, h = _hurt.serial, u = _unseen.serial, a = _ammo.serial, l = _lost.serial, n = _heard.serial;
            _contact = new Episode { serial = 0 };
            _class = default;
            _hurt = new Episode { serial = h };
            _unseen = new Episode { serial = u };
            _ammo = new Episode { serial = a };
            _lost = new Episode { serial = l };
            _heard = new Episode { serial = n };
            _hurtDone = _unseenDone = _heardDone = _lostDone = true;
            _hurtAgainAt = _unseenAgainAt = _heardAgainAt = 0f;
            _feltClass = _rawClass = -1;
            Fight = MindFight.None;
            FightSerial += c > 0 ? 1 : 0;
            Quiet = false;
        }

        // ------------------------------------------------------------------ what the body asks
        public PlanPace Pace => Plan.pace;

        /// <summary>He runs when the way is longer than this (m).</summary>
        public float RunBeyond => Plan.pace == PlanPace.Slow ? 16f : Plan.pace == PlanPace.Fast ? 3f : 6.5f;

        /// <summary>For a body with its own share of sprinting: how much more or less he runs with this plan.</summary>
        public float SprintScale => Plan.pace == PlanPace.Slow ? 0.45f : Plan.pace == PlanPace.Fast ? 1.4f : 1f;

        /// <summary>Grenades a minute for this kind of chance. <paramref name="usual"/> is the rate of his body. His own plan leaves it as it is (the
        /// word in it only says what he is like); a word of the model pulls it half the way.</summary>
        public float NadeRate(float usual, PlanNadeFor chance)
        {
            float rate = usual;
            if (Plan.fromModel)
            {
                float word = Plan.nade == PlanNades.None ? 0.5f : Plan.nade == PlanNades.Rare ? 1.6f : Plan.nade == PlanNades.Some ? 4f : 7.5f;
                rate = (float)Math.Sqrt(Math.Max(0f, usual) * word);
            }
            return rate * ((Plan.nadeFor & chance) != 0 ? 1.3f : 0.6f) * (chance == PlanNadeFor.Corner ? 0.25f : 1f);   // for a sound alone few throw
        }

        /// <summary>One draw of this person's own dice, for the game side.</summary>
        public MindRandom Dice => _r;
    }
}

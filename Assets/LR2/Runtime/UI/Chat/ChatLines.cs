using System;
using System.Collections.Generic;

namespace LR2.UI.Chat
{
    /// <summary>What just happened to the writer, or what he answers to.</summary>
    public enum ChatSit
    {
        None,
        Killed, KilledHead, KilledNade, KilledWall, KilledSpawn, KilledAgain, KilledFar, KilledKnife, KilledClose, StreakLost, KilledDrum, OwnFault,
        Kill, KillHead, KillNade, KillWall, KillAgain, Revenge, Streak, KillKnife, FirstBlood, StoppedStreak,
        TeamBlame, TeamCall, Watch, Cheat, Camp, Idle, Fall, WallGone,
        LastSeconds, Close, Behind, Ahead,
        Lobby, LobbyAgain, EndWin, EndLose, EndTeamWin, EndTeamLose, EndTight, EndLast, After,
        ReInsult, ReInsultOther, ReBrag, ReBragOther, ReComplain, ReCheat, ReCheatOther, ReCamp, ReCampOther, ReLag, ReLaugh, RePraise,
        ReBlame, ReGreet, ReGG, ReEz, ReQuestion, ReChallenge, ReChallengeOther, ReIdle, ReAfter, ReHelp, ReSorry, ReTalk, ReBye, Plan
    }

    /// <summary>What a line does, so that others know what they answer to.</summary>
    public enum ChatKind { Talk, Insult, Brag, Complain, Cheat, Camp, Lag, Laugh, Praise, Blame, Greet, GG, Ez, Question, Challenge, Idle, After, Help, Sorry, Bye }

    /// <summary>Facts a line needs. The engine sets only what really is so at the moment of writing.</summary>
    [Flags]
    public enum ChatFact
    {
        None = 0,
        Head = 1 << 0, Nade = 1 << 1, Wall = 1 << 2, Far = 1 << 3, Close = 1 << 4, Spawn = 1 << 5, Knife = 1 << 6,
        Team = 1 << 7, Ffa = 1 << 8,
        /// <summary>The other one killed at least three times from the same corner in this life.</summary>
        Camper = 1 << 9,
        /// <summary>The other one is on a streak of four or more.</summary>
        Hot = 1 << 10,
        /// <summary>Nobody else carries the gun of the other one.</summary>
        OwnGun = 1 << 11,
        Rain = 1 << 12, Night = 1 << 13,
        /// <summary>The other one blamed the lag, called somebody a cheater, or wrote "ez" earlier in this match.</summary>
        SaidLag = 1 << 14, SaidCheat = 1 << 15, SaidEz = 1 << 16,
        /// <summary>The other one leads the match; the writer leads it; the writer is last.</summary>
        OtherFirst = 1 << 17, SelfFirst = 1 << 18, SelfLast = 1 << 19,
        /// <summary>The other one died more often than he killed, by three or more; the writer killed him more often than the other way round, by three or more.</summary>
        OtherNegative = 1 << 20, OnTop = 1 << 21,
        /// <summary>The writer hit the other one three times or more in the life that just ended.</summary>
        Hits = 1 << 22,
        SameMap = 1 << 23, SeenBefore = 1 << 24,
        /// <summary>The other one won the last match.</summary>
        WonLast = 1 << 25,
        /// <summary>The same player killed the writer three times or more.</summary>
        Many = 1 << 26,
        Quick = 1 << 27,
        /// <summary>The writer fired in the seconds before he died; he did and hit nothing; he did not fire at all.</summary>
        Shot = 1 << 28, Missed = 1 << 29, Unaware = 1 << 30
    }

    public sealed class ChatLine
    {
        public string text;
        public ChatFact need;
        public ChatKind kind;
        public bool rude, swears, nick;
        public int id;
    }

    /// <summary>
    /// The lines. "[a|b|]" is a choice, {nick} the short name of the other one, {ref} "this guy" or something true about him, {bro} and {lol}
    /// the writer's own words, {gun} {n} {d} {m} {hits} {s} numbers of what happened. In front of the bar: r = an insult (not in the tone CLEAN),
    /// the facts the line needs, and what it does when that differs from the others of its list. Swear words carry their * here.
    /// Rules for new lines: nothing about who somebody is (origin, faith, gender, body, health, age), no family, nothing sexual, no wish
    /// that somebody comes to harm, no "he" or "she" about a player. Tools/chattest reads every line and every result against its list.
    /// </summary>
    public static class ChatLines
    {
        private static List<ChatLine>[] _lines;

        public static List<ChatLine> Of(ChatSit s)
        {
            if (_lines == null) Read();
            return _lines[(int)s];
        }

        /// <summary>Reads the lists once; called while the match loads.</summary>
        public static int Read()
        {
            if (_lines != null) return _lines.Length;
            var all = new List<ChatLine>[Enum.GetValues(typeof(ChatSit)).Length];
            for (int i = 0; i < all.Length; i++) all[i] = new List<ChatLine>();
            int id = 0;
            foreach (var (sit, kind, text) in Text)
                foreach (string raw in text.Split('\n'))
                {
                    string row = raw.Trim();
                    if (row.Length == 0) continue;
                    var line = new ChatLine { kind = kind, id = ++id };
                    int bar = row.IndexOf(": ", StringComparison.Ordinal);
                    if (bar >= 0)
                    {
                        foreach (string word in row.Substring(0, bar).Split(' '))
                            if (word == "r") line.rude = true;
                            else if (Enum.TryParse(word, out ChatFact f)) line.need |= f;
                            else if (word.Length > 1 && word[0] == '=' && Enum.TryParse(word.Substring(1), out ChatKind k)) line.kind = k;
                            else throw new FormatException("chat line: " + row);
                        row = row.Substring(bar + 2);
                    }
                    line.text = row;
                    line.swears = row.IndexOf('*') >= 0 || row.Contains("wtf") || row.Contains("stfu");
                    line.nick = Always(row);
                    all[(int)sit].Add(line);
                }
            _lines = all;
            return id;
        }

        /// <summary>A name outside of a choice: the line cannot be written without one.</summary>
        private static bool Always(string s)
        {
            int depth = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '[') depth++;
                else if (s[i] == ']') depth--;
                else if (depth == 0 && s[i] == '{' && string.CompareOrdinal(s, i, "{nick}", 0, 6) == 0) return true;
            }
            return false;
        }

        private static readonly (ChatSit, ChatKind, string)[] Text =
        {
            // ================================================================== I was killed
            (ChatSit.Killed, ChatKind.Complain, @"
                wtf {bro}
                wtf man
                wtf was that
                what the f*ck was that
                how the f*ck
                f*ck me
                f*ck this
                holy sh*t
                r: bullsh*t
                sh*t
                f*cking lag
                this f*cking gun
                r: lucky f*ck
                r: f*ck you
                r: f*cking sweat
                are you f*cking kidding
                no f*cking way
                well sh*t
                b*tch please
                r: get off my d*mn screen
                bro
                bruh
                how
                what
                wtf
                nah
                no way
                ???
                ?
                come on
                cmon {bro}
                r: f*ck off
                f*ck
                sh*t
                bullsh*t
                what the h*ll
                what the f*ck
                are you serious
                omg
                =Lag: lag
                =Lag: [the |]lag {lol}
                =Lag: desync
                =Lag: nice servers
                =Lag: this ping {bro}
                =Laugh: {lol}
                =Laugh: ok {lol}
                r: lucky
                r: so lucky
                r: lucky a*s
                r: luckiest player alive
                =Praise: ns
                =Praise: nice shot
                =Praise: good one
                =Praise: ok that was clean
                =Praise: fair enough
                Shot: i shot first
                Shot: i shot first {lol}
                Hits: {hits} hits
                Hits: i hit you {hits} times
                Hits: {hits} hitmarkers {bro}
                Hits: {hits} shots and nothing
                Hits: how much hp do you have
                Hits: my gun does nothing
                this gun is trash
                hitreg {lol}
                hitreg??
                my aim is gone
                =Sorry Missed: i whiffed so hard
                =Sorry: i cant aim today
                Unaware: couldnt even turn
                every time
                every single time
                r: you got nothing without that gun
                r: you are so bad
                r: tryhard
                r: sweat
                r: sweaty a*s
                r: such a sweat {bro}
                r: relax its a game
                Hot: can someone kill {ref}
                Hot: somebody stop {ref}
                =Question OtherFirst: how are you this good
                =Question OwnGun: is the {gun} broken or what
                OwnGun: that {gun} is so broken
                r OwnGun: {gun} crutch
                r OwnGun: take the {gun} away and you are nothing
                Rain: cant see sh*t in this rain
                Rain: cant see anything in this rain
                Night: too dark man
                r SaidLag: thought you were lagging
                r SaidLag: so much for your lag {lol}
                r SaidEz: ok one kill relax"),
            (ChatSit.KilledHead, ChatKind.Complain, @"
                r: f*cking headshots
                r: lucky f*cking headshot
                wtf that headshot
                r: aimbot a*s
                headshot ofc
                always the head
                of course a headshot
                =Praise: nice hs
                =Praise: clean shot
                =Praise: ok that was nice
                r: lucky headshot
                r: lucky hs
                r: head magnet {lol}
                r: spray and pray
                r =Cheat: aimbot
                r =Cheat: nice aimbot
                r =Cheat: aimlock {lol}
                r =Cheat: that snap was not human
                straight to the head {lol}
                how is that a headshot
                Quick: one tap really
                head again
                r Far: from {m} meters to the head sure"),
            (ChatSit.KilledNade, ChatKind.Complain, @"
                f*cking nade
                sh*t a nade
                wtf that nade
                r: nade b*tch
                r: f*ck your nades
                nades {bro}
                nice nade
                nade spam
                these nades
                r: nade spammer
                r: learn to shoot
                r: use your gun
                r: no aim just nades
                r: noob tube without the tube
                r: cant shoot so you throw
                r: get a real kill
                r: f*cking nades
                where did that come from
                random nade {lol}
                r: lucky nade
                Unaware: didnt even hear it
                =Praise: ok good nade
                r: hide and throw nice tactic
                its raining nades
                r: skill nade right there"),
            (ChatSit.KilledWall, ChatKind.Complain, @"
                wtf through the wall
                r: f*cking walls
                how the f*ck
                r: walls {nick}?
                through the wall??
                through a wall
                r =Cheat: walls
                r =Cheat: nice walls
                r =Cheat: wallhack
                r =Cheat: how did you see me
                r =Cheat: turn the walls off
                r =Cheat: reported {lol}
                paper walls
                why even hide
                r: lucky prefire
                r: shooting walls all day
                cover does nothing here
                =Praise: ok nice wallbang"),
            (ChatSit.KilledSpawn, ChatKind.Complain, @"
                f*cking spawns
                wtf is this spawn
                wtf just spawned
                r: spawn camping a*s
                spawn is f*cked
                bullsh*t spawn
                spawn kill
                nice spawn
                these spawns
                great spawn thx
                i just spawned
                just spawned {bro}
                spawned {s} sec ago
                {s} seconds {lol}
                r: spawn camper
                r: spawn killer
                r: spawn kills wow so good
                r: leave the spawn
                Team r: get out of our spawn
                f*ck these spawns
                sh*t spawns
                worst spawns ever
                who made these spawns
                game put me right in front of you
                r: wow real skill
                r: farming spawns
                let me load in first
                can i play too
                r: only kills you get"),
            (ChatSit.KilledAgain, ChatKind.Complain, @"
                wtf again
                f*ck you again
                r: f*ck off {nick}
                r: this f*cking guy
                again wtf
                r: sick of this guy
                r: {nick} stop
                omg {nick} again
                r: get a hobby {nick}
                you again
                again??
                again
                always you
                you are everywhere
                stop following me
                leave me alone {lol}
                go bother someone else
                r Many: thats {d} times
                r Many: {d} times already {bro}
                r: obsessed
                r: are you hunting me
                r: rent free
                every spawn {ref}
                {ref} again
                pick someone else
                there are other players you know
                r: f*ck off already
                r: get off me
                r: find a new target
                i swear its always you
                why me
                r: i will get you
                =Challenge r: 1v1 me then
                =Challenge r: 1v1 after this
                =Question: how do you always find me
                ok next time
                im coming for you"),
            (ChatSit.KilledFar, ChatKind.Complain, @"
                from where wtf
                wtf {m}m
                from where
                from {m}m??
                {m}m {lol}
                where even
                Unaware: didnt even see you
                r: get closer
                r: scared to come closer
                r: come closer
                r: long range hero
                sniper lobby
                {m} meters ok
                =Praise: ok nice range
                r: sit back there all day
                who shot that"),
            (ChatSit.KilledKnife, ChatKind.Complain, @"
                a knife??
                knifed {lol}
                r: knife only huh
                r: f*cking knife
                seriously a knife
                how did i not hear you
                =Praise: ok that was good
                =Laugh: {lol} the knife"),
            (ChatSit.KilledClose, ChatKind.Complain, @"
                point blank
                how do i lose that
                i was right there
                scared me
                behind the corner ofc
                r: corner camper
                r: hugging corners
                =Sorry Missed: missed everything {lol}
                =Sorry Missed: how did i miss that
                in my face
                jumpscare"),
            (ChatSit.StreakLost, ChatKind.Complain, @"
                there goes my streak
                my streak
                noo my streak
                {n} streak gone
                was on {n}
                was on a {n} streak {bro}
                f*ck my streak
                had to end sometime
                still {n} in a row
                r: worth it
                r: took you long enough
                r: only took {n} of you
                sh*t was going so well"),
            (ChatSit.KilledDrum, ChatKind.Complain, @"
                the barrel
                barrel got me
                who shot the barrel
                f*cking barrels
                why are these everywhere
                exploded {lol}
                blew up ok"),
            (ChatSit.OwnFault, ChatKind.Sorry, @"
                killed myself {lol}
                oops
                {lol} im so bad
                my own nade
                that was me
                dont look at the killfeed
                nobody saw that
                f*ck my own nade
                genius play by me"),

            // ================================================================== I killed somebody
            (ChatSit.Kill, ChatKind.Brag, @"
                r: get f*cked
                r: sit b*tch
                r: f*ck off
                r: eat that
                r: easy a*s kill
                r: cry
                r: trash a*s
                r: bot a*s
                r: {nick} is free
                r: bot {nick}
                r: too easy {nick}
                r: you suck
                r: f*cking free
                r: shoot back maybe
                =Ez r: ez
                =Ez r: ez
                =Ez r: ezz
                =Ez r: ezzz
                =Ez r: 2 ez
                =Ez r: easy
                =Ez r: ez clap
                =Laugh: {lol}
                r: sit
                r: sit down
                r: sit [kid|down {nick}|{nick}]
                r: bye
                r: bye {nick}
                r: next
                r: bot
                r: trash
                r: too slow
                r: too easy
                r: get good
                r: get rekt
                r: clapped
                r: cooked
                r: outplayed
                r: free
                r: free kill
                r: free kills today
                r: nice try
                r: almost
                r: L
                r: where were you aiming
                r: were you even looking
                r: back to spawn
                r: go next
                r: ty for the kill
                r: thx {nick}
                r: stay down
                r: sleep
                r: see you next spawn
                r: try harder
                r: is that all
                r: you are so free
                r: skill issue
                r: big skill issue
                r: aim diff
                r: ran right into it
                r: walked right into me {lol}
                r: my dog aims better
                r: uninstall
                r: sh*t aim
                r: trash a*s aim
                r: f*cking bot
                r: sit your a*s down
                r: get the f*ck out
                =Praise: close one
                =Praise: nt
                =Praise: unlucky
                r OtherFirst: top of the board btw {lol}
                r OtherFirst: number 1 {bro}??
                r OtherNegative: you good {bro}?
                r OtherNegative: check your score
                r SaidLag: lag again?
                r SaidLag: hows the lag
                r SaidLag: blame the lag now
                r SaidCheat: still cheating?
                r SaidCheat: my cheats say hi
                r SaidCheat: must be hacks right
                r SaidEz: ez right?
                r SaidEz: what happened to ez
                r SaidEz: say ez again
                r Close: hi
                r Close: boo
                r Far: {m}m btw
                r Quick: didnt even need to aim"),
            (ChatSit.KillHead, ChatKind.Brag, @"
                r: f*cking clean
                r: head gone b*tch
                r: headshot
                r: right in the head
                r: dome
                r: domed
                r: one tap
                r: nice helmet
                r: hs machine
                =Ez r: ez hs
                r: your head is huge
                r: big head
                r: mind the head
                r: head stays down now
                r: dinked
                r Far: {m}m headshot btw
                r: did you see that"),
            (ChatSit.KillNade, ChatKind.Brag, @"
                r: eat that b*tch
                r: boom b*tch
                holy sh*t that hit
                r: boom
                r: catch
                r: kaboom
                =Laugh: {lol} that nade
                =Laugh: that actually hit
                r: special delivery
                r: you dropped this
                r: air mail
                =Laugh: random nade {lol}
                r: calculated
                r: 200 iq
                r: you missed the big red light"),
            (ChatSit.KillWall, ChatKind.Brag, @"
                r: walls dont help
                r: nice cover
                r: i heard you
                r: you are loud
                r: loud a*s footsteps
                r: hiding huh
                r: knock knock
                r: found you
                =Laugh: didnt even see you {lol}
                r: that wall is paper
                r: cant hide"),
            (ChatSit.KillAgain, ChatKind.Brag, @"
                r: f*cking farm
                r: {nick} {lol} again
                r: sit again b*tch
                r: how many times {nick}
                r: again
                r: and again
                r: again {lol}
                r: {d} now
                r: thats {d}
                r: thats {d} times {bro}
                r: {d}-0 [maybe |]stop
                r: {nick} again
                r: hi again
                r: still you
                r: come back for more
                r: you never learn
                r: this is sad
                r: im sorry {lol}
                r: do you ever aim
                r: try another way
                r: same spot same result
                r: stop feeding
                r: keep feeding
                r: take a break
                r: own you
                r: i own you {nick}
                r: free farm
                r: its {nick} again {lol}
                r: my favorite customer
                r: daily reminder"),
            (ChatSit.Revenge, ChatKind.Brag, @"
                got you
                got you back
                finally
                payback
                r: remember me
                r: thats for before
                r: who is laughing now
                r: say something now
                we are even
                r: karma
                r: talk now
                r: not so tough now
                r: finally got {nick}
                about time
                r: sit the f*ck down
                r: f*ck yes
                r: how does that feel
                r: gotcha b*tch
                r: quiet now?"),
            (ChatSit.Streak, ChatKind.Brag, @"
                {n} in a row
                {n} streak
                r: {n} and counting
                r: who is next
                r: next please
                im on fire
                cant miss
                r: too easy today
                r: anyone else
                r: is this a bot lobby
                r: bot lobby
                r: easy lobby
                r: you all suck
                r: whole lobby is free
                r: someone stop me
                locked in
                r: thats {n} you know
                r: {n} kills no deaths go cry
                r: built different
                r: f*cking unstoppable"),
            (ChatSit.KillKnife, ChatKind.Brag, @"
                r: knife
                r: knifed {lol}
                r: stab
                r: didnt hear me huh
                r: behind you
                r: humiliated
                r: that one hurts
                r: knife diff"),
            (ChatSit.FirstBlood, ChatKind.Brag, @"
                first blood
                first
                fb
                r: that was fast
                r: good start {nick}
                r: warm up is over
                =Ez r: ez start
                r: wake up
                1-0"),
            (ChatSit.StoppedStreak, ChatKind.Brag, @"
                r: streak over
                r: ended
                you are welcome everyone
                r: party is over
                r: not today
                someone had to
                r: there goes the streak
                r: so much for that streak
                r: shut you down"),

            // ================================================================== team
            (ChatSit.TeamBlame, ChatKind.Blame, @"
                r: team??
                r: where is my team
                r: nice team
                r: help maybe
                r: anyone else playing
                r: am i alone here
                r: do something
                r: wtf is my team doing
                r: alone against all of them again
                r: my team is trash
                r: trash team
                r: f*cking bots on my team
                r: carrying again
                r: shoot back
                r: wake up team
                r: stop dying
                r: stop feeding
                r: watch my back at least
                r: nobody trades
                r: sh*t team
                r: can we play together for once
                r: is this team afk
                r: solo it is"),
            (ChatSit.TeamCall, ChatKind.Help, @"
                {ref} is camping [there|that corner]
                Camper: careful {ref} is camping
                Camper: nade {ref} out
                Many: focus {ref}
                Hot: get {ref} first
                Hot: {ref} is on a streak watch out
                Hits: {ref} is weak
                Hits: hit {ref} {hits} times
                Hits: {ref} is low
                stay together
                play together
                stop running in alone
                group up
                lets go
                need help
                on my way
                slow down guys
                dont push alone
                Nade: nades incoming
                Spawn: they are in our spawn"),
            (ChatSit.Watch, ChatKind.Laugh, @"
                {lol} {nick}
                {lol} rip {nick}
                rip {nick}
                poor {nick}
                r: {nick} {lol}
                r: {nick} got destroyed
                r: {nick} is having a rough day
                =Praise: nice one {nick}
                =Praise: {nick} is cracked
                =Praise: {nick} is locked in
                =Praise Hot: {nick} is on fire
                r =Cheat Hot: {nick} is so cheating
                r =Cheat Hot: check {nick} please"),

            // ================================================================== accusations
            (ChatSit.Cheat, ChatKind.Cheat, @"
                r: cheating f*ck
                r: wtf is this aimbot
                r: {nick} is cheating
                r: {nick} hacks
                r: bullsh*t aim
                r: sus {nick}
                r: cheater
                r: hacker
                r: hacks
                r: aimbot
                r: nice aimbot
                r: reported
                r: reported {lol}
                r: report {ref}
                r: walls
                r: ok hacker
                r: cheating a*s
                r: legit btw
                r: totally legit
                r: sus
                r: so sus
                r: no way thats legit
                r: check the killcam
                r: that killcam {lol}
                r: watch the killcam
                r: how much was the cheat
                r: turn it off
                r: xim
                r: soft aim
                r: triggerbot
                r: record {ref}
                r: enjoy the ban
                r: see you in the ban wave
                r: new account huh
                r: anticheat asleep
                r Hot: {n} streak sure
                r Head: always head ok
                r SaidEz: ez with cheats yeah
                r: f*cking cheater"),
            (ChatSit.Camp, ChatKind.Camp, @"
                r: camping b*tch
                r: f*cking camping
                r: move your a*s
                r: camping a*s
                r: camper {nick}
                r: camper
                r: f*cking camper
                r: move
                r: move {bro}
                r: same corner again
                r: leave the corner
                r: camping trash
                r: camp more
                r: camping again
                r: bring a tent
                r: nice tent
                r: do you live there
                r: get up
                r: hows the campfire
                r: you can move you know
                r: the map is bigger
                r: comfy there?
                r: {nick} camping {lol}
                r: rent in that corner must be cheap
                r: scared to move
                r: walk a little"),

            // ================================================================== nothing special
            (ChatSit.Idle, ChatKind.Idle, @"
                this map {lol}
                r: this map is trash
                =Lag: is it me or is it laggy
                =Lag: anyone else lagging
                my mouse is dying
                my hands are cold
                Night: turn on the lights
                Night: so dark
                SelfLast: im last {lol}
                SelfLast: im so bad today
                SelfLast: worst match of my life
                SelfFirst r: first place btw
                SelfFirst r: look at the scoreboard
                r: this lobby {lol}
                r: sweaty lobby
                =Question: why is everyone so good today
                r: everyone here is a sweat
                its just a game guys
                Rain: cant hear steps in this rain
                Rain: this rain is so loud"),
            (ChatSit.Fall, ChatKind.Talk, @"
                holy sh*t
                holy
                the {what}
                there goes the {what}
                wow
                did you see that
                what was that
                {lol} the {what}
                rip {what}
                the {what} is gone
                who dropped the {what}
                there goes half the map
                what the f*ck was that
                who did that
                that was loud
                wtf was that
                ok that was cool"),
            (ChatSit.WallGone, ChatKind.Talk, @"
                nice wall
                rip wall
                no cover left
                who keeps breaking the walls
                everything is broken
                half the map is gone
                nothing left to hide behind"),

            // ================================================================== score
            (ChatSit.LastSeconds, ChatKind.Talk, @"
                last seconds
                hurry
                one more kill
                almost over
                go go
                r: its over
                need one more minute"),
            (ChatSit.Close, ChatKind.Talk, @"
                so close
                close game
                this is close
                Team: we can win this
                dont throw
                dont throw this
                r: dont f*cking throw
                sweating rn"),
            (ChatSit.Behind, ChatKind.Complain, @"
                gg
                its over
                Team: we lost
                Team: ff
                comeback time
                not over yet
                Team: we still got this
                f*ck this match
                cant win this
                r: this lobby is rigged
                =Blame Team r: unwinnable with this team
                Ffa: im out
                im getting destroyed"),
            (ChatSit.Ahead, ChatKind.Brag, @"
                r: gg
                =Ez r: ez game
                r: its over
                r: just leave
                r: ff
                Team: we got this
                r: so free
                r: give up
                r: too easy"),

            // ================================================================== before the start
            (ChatSit.Lobby, ChatKind.Greet, @"
                hi
                hey
                yo
                sup
                hello
                hi all
                yo whats up
                gl
                glhf
                gl hf
                gl all
                have fun
                r =Brag: ez lobby
                r =Brag: easy win
                r =Brag: dont cry later
                r =Brag: hope you warmed up
                r =Brag: get ready to lose
                =Talk: this map again
                =Talk: love this map
                =Talk: hate this map
                =Talk: first game today
                =Talk: last game then sleep
                =Talk: lets go
                =Talk: lets gooo
                =Talk: no snipers ok?
                r =Talk: no campers pls
                =Talk: no camping today
                =Talk: play nice"),
            (ChatSit.LobbyAgain, ChatKind.Greet, @"
                SameMap: same map {lol}
                SameMap: this map again
                SeenBefore: you again
                SeenBefore: hi again
                SeenBefore r: oh no {nick} again
                SeenBefore: {nick} is here too
                SeenBefore: not {nick} again
                SeenBefore: same people nice
                WonLast: {nick} won the last one
                WonLast r: {nick} wont win this one
                WonLast: stop {nick} this time
                round two
                rematch
                ok serious now
                r: this time you lose
                again lets go
                revenge time"),

            // ================================================================== after the end
            (ChatSit.EndWin, ChatKind.GG, @"
                r =Brag: get f*cked all of you
                r =Brag: sit down b*tches
                gg
                gg
                ggs
                gg all
                gg wp
                ggwp
                =Ez r: gg ez
                =Ez r: ez
                =Ez r: ez win
                =Ez r: ezzz
                =Brag r: too easy
                =Brag r: free win
                =Brag r: thanks for the free win
                =Brag r: anyone want lessons
                =Brag r: get good all of you
                =Brag r: who said i was bad
                =Brag r: stay mad
                =Brag r: cry about it
                =Brag: lets goooo
                =Brag: first place finally
                =Brag r: no competition
                =Brag r: whole lobby got clapped
                =Brag r: you all got cooked by one guy {lol}
                =Brag r: sit down everyone
                gg that was fun
                gg good fights"),
            (ChatSit.EndLose, ChatKind.GG, @"
                r =Complain: f*cking sweats
                =Complain: what a sh*t game
                =Complain: f*ck this lobby im out
                gg
                gg
                ggs
                gg wp
                good game
                gg {nick}
                gg {nick} well played
                wp {nick}
                gg i guess
                =Complain r: trash lobby
                =Complain r: worst lobby ever
                =Complain r: sweatfest
                =Complain r: bunch of sweats
                =Complain r: get a life {lol}
                =Complain r: enjoy your win sweat
                =Complain r: lucky a*s win
                =Complain: f*ck this game
                =Complain: uninstalling
                =Complain: im uninstalling this sh*t
                =Lag: the lag was so bad
                =Lag: unplayable with this lag
                =Complain: worst spawns i have ever seen
                =Complain: those spawns were a joke
                =Complain: didnt hit a single shot today
                =Complain SelfLast: im so washed
                =Complain SelfLast: dont look at my score
                =Complain SelfLast: last place again {lol}
                =Cheat r: {nick} was cheating for sure
                =Cheat r: gg cheater
                =Cheat r: reported {nick} gg
                =Cheat r: nobody plays like that without cheats
                =Praise: {nick} was too good
                =Praise: {nick} is actually cracked
                =Laugh: {lol} what a match
                =Laugh: that was chaos {lol}
                gg my aim was trash
                =Camp r: next time try moving {nick}
                =Challenge r: 1v1 me {nick} right now
                =Challenge r: 1v1 {nick} no nades lets see"),
            (ChatSit.EndTeamWin, ChatKind.GG, @"
                gg
                gg
                ggs
                gg team
                gg wp
                wp team
                nice team
                good team
                we did it
                =Ez r: ez
                =Ez r: gg ez
                =Ez r: ez win
                =Brag r: too easy
                =Brag r: go home
                =Brag r: thanks for the free win
                =Brag r: team diff
                =Brag r: get clapped
                =Brag r: cry about it
                =Brag SelfFirst r: my back hurts from carrying
                =Brag SelfFirst r: carried all of you
                =Brag SelfFirst r: you are welcome team
                =Brag r: that was not even close {lol}
                SelfLast: thanks for the carry {lol}
                gg good match"),
            (ChatSit.EndTeamLose, ChatKind.GG, @"
                gg
                gg
                ggs
                gg wp
                good game
                gg i guess
                =Blame r: trash team
                =Blame r: my team man
                =Blame r: worst team ever
                =Blame r: what a sh*t team
                =Blame r: gg to the enemy only
                =Blame r: thanks for nothing team
                =Blame r: did you guys even play
                =Blame r: how do we lose that
                =Blame SelfFirst r: top score and still lose sure
                =Blame SelfFirst r: cant carry all of you
                =Complain r: sweatfest
                =Complain: f*ck this
                =Complain: never playing this map again
                =Lag: lagged the whole match
                =Complain: those spawns killed us
                =Sorry SelfLast: my bad guys i was trash
                =Sorry: sorry team
                =Cheat r: {nick} was cheating
                =Praise: {nick} was carrying hard"),
            (ChatSit.EndTight, ChatKind.GG, @"
                gg close one
                so close
                one more kill man
                gg that was close
                f*ck so close
                that was way too close
                gg my heart
                one more minute and i had it
                gg good one"),
            (ChatSit.EndLast, ChatKind.Complain, @"
                im so bad {lol}
                worst game of my life
                i need sleep
                i suck today
                my k/d is crying
                who let me play
                never mind me
                dont look at my score
                gg i was carried by nobody"),
            (ChatSit.After, ChatKind.After, @"
                one more?
                rematch
                rematch?
                =Talk: go next
                =Bye: im out
                =Bye: gtg
                =Bye: gn
                =Bye: gn all
                =Bye: last one for me
                =Bye: bye
                =Bye: cya
                who is staying
                same again?
                =Talk: new map pls
                =Talk: anything but this map
                one more then sleep
                r: run it back if you dare
                =Talk: im staying"),

            // ================================================================== answers
            (ChatSit.ReInsult, ChatKind.Insult, @"
                r: f*ck off {bro}
                r: shut your a*s up
                r: suck less
                r: f*ck off kid
                r: b*tch please
                r: trash talk from a bot
                r: ok sweaty a*s
                r: funny {nick}
                r: {nick} mad
                r: aww {nick} mad
                r: cry
                r: ok bot
                r: ok
                r: k
                =Laugh: {lol}
                r: L
                r: ?
                r: ok and
                r: who asked
                r: who are you
                r: says you
                r: talk with your gun
                r: stfu
                r: shut up
                r: shut the f*ck up
                r: f*ck you
                r: f*ck off
                r: cope
                r: nah
                r: sure buddy
                r: sure {lol}
                r: mad?
                r: u mad
                r: stay mad
                r: so mad {lol}
                r: ok {nick}
                r: keep talking
                r: less typing more aiming
                r: type less
                r: look at your score
                r OtherNegative: check your k/d first
                r OtherNegative: you are negative {lol}
                r OtherNegative: talking with that score
                r OnTop: i own you
                r OnTop: still killed you more
                =Challenge r: 1v1
                =Challenge r: 1v1 then
                =Challenge r: 1v1 me
                r: big words
                r: lucky and loud
                r: wow so toxic
                r: one kill and you talk
                r: wait for it
                r: we will see
                r: you type like you aim
                r: ratio
                r: funny
                r: not funny didnt laugh
                r: you wish
                r: whatever {bro}
                r: bla bla
                r: go cry somewhere else
                r: eat sh*t"),
            (ChatSit.ReInsultOther, ChatKind.Laugh, @"
                {lol}
                d*mn
                oof
                rekt
                r: burned
                r: true
                r: thats true you know
                r: facts
                chill
                chill guys
                relax
                popcorn time
                r: get a room
                here we go
                kids are fighting again
                r: both trash
                r: you two are cute
                just play
                less chat more shooting"),
            (ChatSit.ReBrag, ChatKind.Insult, @"
                r: f*ck you {lol}
                r: lucky f*ck
                r: shut the f*ck up
                r: wait for it b*tch
                r: ok
                r: cool
                r: lucky
                r: congrats
                r: want a medal
                r: one kill {bro}
                r: relax
                r: calm down
                r: wow
                r: so proud
                r: ur still bad
                r: shut up
                r: stfu
                r: f*ck off
                r: lets see next time
                r: enjoy it while it lasts
                r: gg you won one fight
                r: nobody cares
                r: who cares
                r: clip it
                r: first kill today?
                r OtherNegative: and still negative
                r OtherNegative: thats your first
                r OnTop: finally one
                =Lag: i lagged
                =Laugh: {lol} ok
                =Praise: yeah yeah gj
                r: sweat"),
            (ChatSit.ReBragOther, ChatKind.Talk, @"
                {lol}
                gj
                r: nobody asked
                r: calm down
                r: ok {nick}
                r: we saw it relax
                r: wow so good
                =Insult r: lucky
                r: clip it or it didnt happen
                r: dont get used to it
                =Praise: ok that was good
                =Insult r: still bad"),
            (ChatSit.ReComplain, ChatKind.Insult, @"
                r: cry b*tch
                r: f*cking cry
                r: stop f*cking crying
                r: cry harder
                r: {nick} mad
                r: {nick} crying again
                r: cry
                r: cry more
                r: cry about it
                r: skill issue
                r: get good
                r: excuses
                r: always an excuse
                r: {lol}
                =Laugh: {lol}
                =Laugh: {lol} mad
                r: mad?
                r: mad {lol}
                r: L
                r: cope
                r: just aim
                r: try aiming
                r: git gud
                r: sounds like a you problem
                r: unlucky
                r: rip
                r: aww
                r: need a tissue
                r: its not the game its you
                =Praise: unlucky man
                r: quit then
                r: alt f4
                r: uninstall
                r: try playing better
                r: hahaha listen to that
                r: whine whine
                r: wah"),
            (ChatSit.ReCheat, ChatKind.Insult, @"
                r: f*ck off {lol}
                r: you f*cking wish
                r: cry
                r: {lol} ok
                =Laugh: {lol}
                =Laugh: {lol} what
                r: im just better
                r: just better
                r: its called aim
                r: its called skill
                r: skill issue
                r: thanks
                r: ty for the compliment
                r: thx
                r: ill take that
                r: get good
                r: cope
                r: sure hacks
                r: everyone better cheats right
                r: report me then
                r: watch the killcam
                r: check the killcam
                r: you are just bad
                r: or you just suck
                nah
                i wish
                r: 100% legit {bro}
                r: mad cuz bad
                r: keep crying
                r: stfu
                no cheats just coffee"),
            (ChatSit.ReCheatOther, ChatKind.Talk, @"
                {lol}
                fr
                r: true
                r: yeah sus
                r: i saw it too
                r: 100%
                r: reported too
                r: not cheating you just suck
                nah
                nah that was legit
                r: every match someone says that
                =Insult r: cry more
                looked legit to me
                r: here we go again
                =Insult r: skill issue
                =Insult r: cope"),
            (ChatSit.ReCamp, ChatKind.Insult, @"
                r: f*ck you {lol}
                r: cry b*tch
                r: cry
                r: stop running at me then
                r: its called holding an angle
                r: its called tactics
                r: works
                r: and it works
                r: come get me
                r: yes and?
                r: then use a nade
                r: nice spot right
                r: you keep coming
                r: free kills here
                r: make me
                =Laugh: {lol}
                no
                r: comfy here
                r: skill issue
                r: check your corners
                r: im waiting"),
            (ChatSit.ReCampOther, ChatKind.Talk, @"
                r: nade the corner
                r: true
                r: every time
                r: so annoying
                {lol}
                r: just nade it
                r: thank you
                r: finally someone says it
                just dont go there
                fr"),
            (ChatSit.ReLag, ChatKind.Insult, @"
                r: lag sure
                r: ofc lag
                r: always the lag
                r: works for me
                r: my ping is fine
                r: buy a cable
                r: brain lag
                r: skill lag
                r: excuses
                r: cry
                r: turn off the microwave
                r: pay your internet
                r: skill issue
                =Laugh: {lol}
                =Talk: same
                =Talk: same here
                =Talk: yeah servers are bad today
                =Talk: me too
                r: heard that one before"),
            (ChatSit.ReLaugh, ChatKind.Talk, @"
                {lol}
                whats funny
                ?
                r: whats so funny
                r: laugh while you can
                r: shut up
                :)
                r: you wont laugh long
                =Insult r: ok clown"),
            (ChatSit.RePraise, ChatKind.Talk, @"
                ty
                thx
                thanks
                ty {bro}
                :)
                was lucky
                lucky {lol}
                r: i know
                r: ikr"),
            (ChatSit.ReBlame, ChatKind.Insult, @"
                r: look at your own score
                r: play better then
                r: you are not better
                r: shut up and play
                r: stfu and play
                r: im trying
                r: says the one feeding
                r: do it yourself
                r: carry us then
                =Sorry: sorry
                =Sorry: mb
                =Sorry: my bad
                r: ok captain
                r: cry
                r: you first
                r: dont blame us
                r: stop typing and play
                r: then leave"),
            (ChatSit.ReGreet, ChatKind.Greet, @"
                hi
                hey
                yo
                sup
                hey {nick}
                yo {nick}
                hello there
                gl
                gl you need it
                hf"),
            (ChatSit.ReGG, ChatKind.GG, @"
                gg
                ggs
                wp
                gg wp
                gg man
                ty gg
                yeah gg
                gg {nick}
                gg everyone"),
            (ChatSit.ReEz, ChatKind.Insult, @"
                r: ez my a*s
                r: f*ck you
                r: lucky a*s
                r: ez?
                r: ez {lol}
                r: ez sure
                r: ok sweat
                r: that was not ez
                r: ez they say
                r: lucky
                r: shut up
                r: stfu
                r: you got carried
                r: f*ck off with your ez
                r: wow so cool
                r: relax its one win
                r: ez with that gun
                r: sweating for an ez
                r: say that next time
                =Laugh: {lol}
                r: tryhard"),
            (ChatSit.ReQuestion, ChatKind.Talk, @"
                idk
                maybe
                no idea
                r: who knows
                google it
                dont ask me
                r: skill
                r: talent
                r: magic"),
            (ChatSit.ReChallenge, ChatKind.Insult, @"
                r: 1v1 {lol}
                sure
                ok
                after this
                r: you would lose
                r: you cant even win here
                anytime
                add me
                r: no time for bots
                r: no thx
                r: we are in a match
                r: i already killed you
                r: you scared?
                nah
                r: come then
                r: name the map
                r: pass
                no nades
                bet"),
            (ChatSit.ReChallengeOther, ChatKind.Talk, @"
                {lol} 1v1
                my money is on {nick}
                do it
                r: nobody does the 1v1 ever
                r: 1v1 me instead
                r: 1v1 kids again
                i want to see that
                r: like its 2009"),
            (ChatSit.ReIdle, ChatKind.Talk, @"
                same
                true
                yeah
                {lol}
                fr
                r: nobody asked
                r: focus
                r: just play
                r: thats why you lose"),
            (ChatSit.ReAfter, ChatKind.After, @"
                sure
                ok
                im in
                yep
                nah gtg
                nah im done
                yeah why not
                last one then
                lets go
                r: only if you stop camping"),
            (ChatSit.ReHelp, ChatKind.Talk, @"
                omw
                coming
                ok
                k
                sec
                1 sec
                im dead {lol}
                on it"),
            (ChatSit.ReSorry, ChatKind.Talk, @"
                np
                all good
                its ok
                happens
                {lol}
                r: you better be
                r: yeah we saw
                no worries
                r: sorry does not help"),
            (ChatSit.ReBye, ChatKind.Bye, @"
                gn
                cya
                bye
                bye {nick}
                gn {nick}
                later
                gg gn"),
            (ChatSit.ReTalk, ChatKind.Talk, @"
                {lol}
                ok
                ?
                yeah
                true
                fr
                nah
                r: who asked
                r: ok and
                r: less typing
                :)")
        };
    }
}

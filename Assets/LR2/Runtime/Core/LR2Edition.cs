namespace LR2.Core
{
    /// <summary>
    /// User 12-19: "Can you make another non-research version ( still log stuff) but remove the research stuff from there and
    /// also remove llm bots from there". The public build is compiled with the define <c>LR2_PUBLIC</c>
    /// (<c>LR2BuildPipeline.BuildWindowsPublicBatch</c>); the normal build is the research build and does not change.
    /// In the public build:
    /// <list type="bullet">
    /// <item>no LLM bots: the Groq client is a stub (no network code, no address), the LLM commander never starts, saved or
    /// networked LLM bots become ordinary human-like bots, and the LLM rows and choices are hidden;</item>
    /// <item>no research: the EXPERIMENTS tab, the solo TURING TEST, the two-PC Turing test (lobby tab, study panel, study
    /// flags), the bench, robot, replay-check, pose-check and picture runs are gone from menus and command line (the QA bot
    /// stays, it checks the public build), and the build does not carry the Turing study recordings;</item>
    /// <item>the logs stay: Player.log, the [LR2] lines, match logs, latency, hitch, performance and network logs.</item>
    /// </list>
    /// </summary>
    public static class LR2Edition
    {
#if LR2_PUBLIC
        public const bool Research = false;
        public const string Name = "public";
#else
        public const bool Research = true;
        public const string Name = "research";
#endif
    }
}

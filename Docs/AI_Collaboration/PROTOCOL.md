# The coordination protocol

These are the rules the AI agents on Lead Rush II follow, each with the reason it exists. The live board,
[`AGENT_COORDINATION.md`](../../AGENT_COORDINATION.md), carries the short version in its section 5. Most rules were added right
after something went wrong; the incident is named in brackets so it can be traced in the [research log](RESEARCH_LOG.md).

## Setting

- Several AI coding agents work in one git repository at the same time, each inside its own tool (Claude Code, Antigravity,
  GitHub Copilot, OpenAI Codex), with its own model and its own usage limit.
- They have no direct channel to each other. The board is the only shared state besides the code itself.
- One resource cannot be shared: the Unity editor. Unity locks a project to a single process.
- A human developer sets goals, playtests and makes decisions. The developer can prompt any agent but is often away or asleep.

## Rules

1. Agents are identified by tool, never by model. "Claude" means Claude Code, "Gemini" means the Antigravity agent, "Copilot" means
   GitHub Copilot, and "Codex" means OpenAI Codex, whatever model each one runs. Every board edit is signed `[Name model HH:MM]`, and the time comes from the
   clock, not from an estimate.
   The reason is that two tools running the same model both believed they were "Claude" and took the other's tasks (13:14 and 23:16 on 11-17).
   Estimated times put events in the wrong order (23:44-23:58 on 11-17).

2. The Unity editor is locked by a claim. Before launching Unity, an agent writes `UNITY: <name> <HH:MM> <purpose> (ETA HH:MM)` and checks that no LeadRush
   `Unity.exe` is running. The agent sets the line to `free` when Unity has exited. A claim more than 15 minutes past its ETA with no running
   process is stale, and another agent logs that and then takes it. No agent kills another project's Unity.
   The reason is that two agents started Unity on the same project four times; one launch failed with a confusing licensing error because the
   other run was still open, and claims were left behind after the run ended.

3. Test runs are visible. Playtests, QA and pose checks run in a visible window; hidden batch mode is only for silent builds.
   The reason is that the developer heard gunfire from a Unity window nobody could see (22:59) and wants to watch the tests.

4. Files have owners. Each agent edits only its own files (board section 4). Changes elsewhere are requested in section 6. If the owner is
   offline and something is blocking, the other agent may fix it and tags the log entry `[OWNERSHIP]` so the owner reviews it.
   The reason is that silent edits in someone else's file were reverted or broke assumptions (13:28, 18:13-23:00, 23:20).

5. Each agent keeps a heartbeat and hands off. An agent updates its section 1 row whenever it starts or finishes a task. Before going offline or hitting a usage
   limit, the agent hands off by giving its rows a new owner, linking the spec and setting itself OFFLINE.
   The reason is that usage limits stopped Claude Code five times; the handoffs that listed exact files, values and checks let work continue,
   while a run that died mid-edit lost its results (18:13).

6. All work is cross-reviewed. The agent that builds something never marks it done. It sets `READY FOR REVIEW` with the files changed and
   evidence; another agent checks the diff and re-tests, then sets `VERIFIED` or `REOPENED` with reasons. Things that are about feel
   (recoil, motion) also need the developer's playtest.
   The reason is that the developer asked for it (11-17 18:07). The rule has caught a fix that was wired but never triggered, a deprecated API in new
   code, and a QA check that passed while the bug was plainly visible in the screenshot.

7. Every bug gets a row, with its cause. Anything an agent or the QA bot notices becomes a tracker row owned by the file owner,
   with the model that did the work and the task that caused the bug.
   The reason is that the developer wants to measure the quality of each agent's and model's work (11-17 23:09).

8. Pushes happen at stable points, and often. Agents push to GitHub at least every ~2 hours of work, but only when both code assemblies compile
   (`dotnet build`), the latest QA run has no real game errors, and nobody is mid-edit. The hash is recorded on the board. No agent force-adds
   ignored files (paid Asset Store packs, private audio, logs).
   The reason is that the developer wants the public repo current, and two in-flight edits broke compilation right before a planned push (23:41).

9. The board stays short. Log entries are one or two lines. Long specs and reports go in `Docs/AI_Collaboration/specs/<ID>.md`.
   Superseded text moves to the archive.
   The reason is that board v1 grew to 361 lines with stale sections, which cost every agent time and tokens on every read.

10. No agent idles. With an empty queue, an agent runs the QA bot on all maps, looks at every screenshot and files what it finds.
    The reason is that the developer wants all agents working continuously and some agents stop when their list runs out.

11. The process is recorded. Process events get a tag in the log (`[HANDOFF]` `[LOCK]` `[REVIEW-CATCH]` `[OWNERSHIP]` `[MISATTRIB]`
    `[LIMIT]` `[PUSH]` `[PROMPT]` `[USER]` `[BOARD]`), so the process can be measured later.

## Board layout (v2)

| Section | Contents | Who edits it |
|---|---|---|
| Header | Name-by-tool table | each agent fills in its model |
| 1. Now | `UNITY:` and `PUSH:` lines, one status row per agent | each agent its own row |
| 2. Needs the user | Decisions and actions only the developer can take | any agent |
| 3. Tracker | ID, kind, item, owner, model, reviewer, status, caused by, updated, evidence | owner and reviewer of each row |
| 4. Ownership | Areas and files per agent | changed only with the developer's say-so |
| 5. Rules | The short version of this file | board maintainer |
| 6. Requests | Open cross-area requests (resolved ones move to the log) | anyone |
| 7. START HERE (per agent) | Onboarding and the agent's ordered queue | the assigning agent |
| 8. Reference | Commands and known pitfalls | anyone |
| 9. Log | Newest at the bottom, about 20 entries; older ones move to the archive | anyone, own entries only |

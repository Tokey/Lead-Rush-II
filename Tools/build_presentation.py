#!/usr/bin/env python3
"""Build the editable PowerPoint and animated HTML presentation from local media."""

from __future__ import annotations

import html
import io
from pathlib import Path

from PIL import Image
from pptx import Presentation
from pptx.dml.color import RGBColor
from pptx.enum.shapes import MSO_SHAPE
from pptx.enum.text import PP_ALIGN, MSO_ANCHOR
from pptx.util import Inches, Pt


ROOT = Path(__file__).resolve().parents[1]
MEDIA = ROOT / "Docs" / "Media"
OUTPUT = ROOT / "Docs" / "Presentation"
CHANNEL_URL = "https://www.youtube.com/@Tokey35"
LEAD_RUSH_PLAYLIST_URL = "https://www.youtube.com/playlist?list=PLtpt5YhiZA6Y78EEUW9GwofBl-VorqMm2"
LAST_STAND_URL = "https://www.youtube.com/watch?v=5AMLja4qZkI"
INVASION_SCROLL_URL = "https://www.youtube.com/watch?v=Me2-iMSVmd4"
LEAD_RUSH_GAMEPLAY_URL = "https://www.youtube.com/watch?v=YOxMcQbLEcI"
LEAD_RUSH_STUDY_URL = "https://www.youtube.com/watch?v=Lakj7qhED1c"
LR2_PRE_ALPHA_URL = "https://www.youtube.com/watch?v=L2CwgJmReIo"
REPO_URL = "https://github.com/Tokey/Lead-Rush-II"
SLIDE_BG_RGB = (13, 19, 28)


SLIDES = [
    {
        "title": "Why I Started This",
        "subtitle": "I wanted a bot that acts like a human",
        "body": [
            "Lead Rush grew into Lead Rush II",
            "Built to build and test human-like bots",
        ],
        "tag": "WHY I BUILT IT",
        "notes": "I wanted to build a bot that acts like a human instead of a spinning turret. I kept improving Lead Rush across earlier prototypes until that project grew into Lead Rush II. Now I use Lead Rush II as a playable lab where I can test bot aim, movement, LLM control, and logs side by side.",
    },
    {
        "title": "The Earlier Games",
        "subtitle": "Last Stand • Lead Rush • Framerate Study • HDRP",
        "video_grid": [
            {
                "title": "Last Stand",
                "media": "presentation/yt_5AMLja4qZkI.jpg",
                "url": LAST_STAND_URL,
                "label": "YouTube: Last Stand - Game Demo",
            },
            {
                "title": "Lead Rush",
                "media": "presentation/yt_YOxMcQbLEcI.jpg",
                "url": LEAD_RUSH_GAMEPLAY_URL,
                "label": "YouTube: Lead Rush - Gameplay Video",
            },
            {
                "title": "Lead Rush (Framerate Study)",
                "media": "presentation/yt_Lakj7qhED1c.jpg",
                "url": LEAD_RUSH_STUDY_URL,
                "label": "YouTube: Framerate User Study Demo",
            },
            {
                "title": "Lead Rush HDRP",
                "media": "legacy/lead_rush_hdrp.png",
                "url": INVASION_SCROLL_URL,
                "label": "Earlier HDRP build • Invasion clip on YouTube",
            },
        ],
        "link": CHANNEL_URL,
        "link_url": LEAD_RUSH_PLAYLIST_URL,
        "link_label": "Full Lead Rush YouTube playlist & Invasion clip",
        "tag": "BEFORE LR2",
        "notes": "These are the earlier prototypes I built before Lead Rush II: Last Stand, Invasion, Lead Rush, our user-study framerate build (FDG '24, QoMEX '25, NOSSDAV '25, i3D '26), and Lead Rush HDRP. Every YouTube card links to a verified @Tokey35 upload, plus I kept the local Lead Rush HDRP screenshot.",
    },
    {
        "title": "Lead Rush II: Gameplay",
        "subtitle": "A match in progress",
        "media": "gameplay_combat.gif",
        "full_bleed": False,
        "video_placeholder": "Watch Pre-Alpha 1 (17.11.26) on YouTube • [VIDEO PLACEHOLDER: Uncut Live Match]",
        "video_link_url": LR2_PRE_ALPHA_URL,
        "tag": "GAMEPLAY",
        "notes": "Let this combat loop run for a moment before I talk over it. I want you to feel the movement, shooting, and pace of the game first. The Pre-Alpha 1 upload on @Tokey35 is linked directly here, and I kept one optional slot if I drop in an uncut 2-minute live human match recording later.",
    },
    {
        "title": "Quick Clips: Movement and a Fight",
        "subtitle": "A few seconds from a match",
        "media_pair": [
            {"media": "gifs/sprint.gif", "caption": "Sprint"},
            {"media": "gifs/gunfight.gif", "caption": "Gunfight"},
        ],
        "tag": "GAMEPLAY",
        "notes": "These short clips were captured straight from the Dec 2 build: weapon raise/sprint on the left, live firefight with tracers and recoil on the right.",
    },
    {
        "title": "Quick Clips: Reload and Killcam",
        "subtitle": "More short gameplay clips",
        "media_pair": [
            {"media": "gifs/reload.gif", "caption": "Reload"},
            {"media": "gifs/death_and_killcam.gif", "caption": "Death and killcam"},
        ],
        "tag": "GAMEPLAY",
        "notes": "Reload motion and first-person death + killcam replay, also captured live on Dec 2. That wraps up the player gameplay preview before I get into how the AIs built the repo and the bots.",
    },
    {
        "title": "What's in Lead Rush II?",
        "subtitle": "Maps • guns • modes • bots",
        "media": "gameplay_saltworks.png",
        "full_bleed": False,
        "tag": "LR2",
        "notes": "There is a lot packed into one repo: four playable maps, five guns with six sight options, full-body IK animations, procedural rain and focus music, Skirmish / Experiments / Spectate modes, Human bots, Dumb bots, and LLM squad bots.",
    },
    {
        "title": "The prompts",
        "divider": True,
        "notes": "Now I want to step back from the gameplay and talk about how AI agents actually built this project with me.",
    },
    {
        "title": "What I Asked the AIs to Do",
        "subtitle": "I set the goals; they wrote the code",
        "media": "bot/ai-4agent-workflow.gif",
        "media_split": True,
        "body": [
            "Make Human bots feel real",
            "Split Spectate & 3-folder logs",
            "Keep builds & scenes green",
        ],
        "tag": "HOW I BUILT IT",
        "notes": "These are the kinds of goals I wrote on the board: make the bots move and aim like people, split Spectate cleanly without breaking Skirmish setup, and keep logs structured by mode. I set what mattered and playtested every build; the four coding agents did the implementation and cross-reviews through one shared board.",
    },
    {
        "title": "What Came From My Prompts",
        "subtitle": "The goal and the design are different choices",
        "media": "../AI_Collaboration/figures/prov_growth.gif",
        "media_split": True,
        "media_split_width": 8.0,
        "body": ["You set the goal: 239 / 287 (83.3%)", "AI chose the design: 191 / 287 (66.6%)"],
        "tag": "WHO DECIDED WHAT",
        "notes": "Out of 287 traced features in our provenance study, I set the goal on 239 (83.3%), while an AI chose the technical design on 191 (66.6%). So I stayed in charge of what the game does, while letting agents propose architecture and trade-offs.",
    },
    {
        "title": "The AI Work So Far",
        "subtitle": "From prompts to changes in the game",
        "media": "../AI_Collaboration/figures/antigravity_tokens_by_family_dark.png",
        "media_split": True,
        "media_split_width": 6.9,
        "body": [
            "351 prompts (361 sections)",
            "280 task rows (279 counted)",
            "158 logged bugs (D1–D158)",
            "287 traced features",
            "179+ commits on main",
        ],
        "tag": "PROJECT NUMBERS",
        "notes": "Through December 2, the archive holds 351 developer prompts across 361 sections, 280 task rows (all difficulty-rated, 279 counted completed/reviewed plus one historical in-progress row), 158 logged defects, 287 provenance features, and 179+ commits on main.",
    },
    {
        "title": "Token Usage Across Agents",
        "subtitle": "Exact API transcripts vs client estimates",
        "media": "../AI_Collaboration/figures/token_usage_ranking_by_model_dark.png",
        "media_split": True,
        "media_split_width": 7.3,
        "body": [
            "1.44B Antigravity exact (15 logs)",
            "Neon family: 594.5M exact",
            "Carbon: 102.5M exact",
            "Copilot Dec 2 SDK: 80.7M exact",
        ],
        "tag": "TOKEN ACCOUNTING",
        "notes": "Re-parsing all 15 local Antigravity transcripts gave 1,435,149,912 exact API tokens: 495.0M on gemini-4-neon-xhigh, 99.6M on orchestrator-neon, 102.5M on Carbon, plus Hydrogen and Argon. Copilot's Dec 2 sprint added an exact 80.7M VS Code SDK snapshot across 653 requests; earlier Nov Claude, Copilot, and Codex totals remain estimates.",
    },
    {
        "title": "How Each AI Performed",
        "subtitle": "Work • bugs • score",
        "media": "../AI_Collaboration/figures/contribution_score_dark.png",
        "tag": "AI WORK AND BUGS",
        "media_split": True,
        "body": [
            "Project score, not model quality",
            "Claude: 130 rows (195.9 pts)",
            "Copilot: 42 rows (34.8 pts)",
            "Codex: 19 • Neon: 36 rows",
        ],
        "notes": "This project contribution chart gives points for catching another agent's bugs, proposing adopted ideas, and finishing verified work. It is a role-weighted project metric, not a benchmark of raw coding IQ.",
    },
    {
        "title": "Why Claude's Score Is Higher",
        "subtitle": "Bug catches and ideas add up",
        "media": "../AI_Collaboration/figures/score_breakdown_by_component_dark.png",
        "tag": "WHY THE SCORES DIFFER",
        "media_split": True,
        "body": [
            "+182.0 from bug catches",
            "+32.0 suggestions • +45.0 tasks",
            "-63.1 defect penalties",
        ],
        "notes": "Claude hit 195.9 net points because bug finds pay +3 each (+182.0 total) and adopted suggestions pay +3 (+32.0 total), on top of +45.0 task credit minus 63.1 penalties. Claude coordinated and reviewed the early core rounds, so it naturally collected more review catches.",
    },
    {
        "title": "Why Neon Has Fewer Points",
        "subtitle": "The score counts ledger events, not runtime",
        "media": "../AI_Collaboration/figures/work_by_model_family_dark.png",
        "media_split": True,
        "media_split_width": 7.1,
        "body": [
            "Neon family: 594.5M tokens • 36 rows",
            "157 board items (4.36x per row)",
            "Multi-part sprints share one row",
        ],
        "tag": "READING THE NUMBERS",
        "notes": "Here is why Antigravity Neon has fewer ledger points despite using 594.5 million exact tokens: its 36 task rows reference 157 board items (4.36 items per row vs 1.38x for Claude). Because the ledger awards fixed weights per row and ignores tokens, runtime hours, or Unity captures, heavy bundled sprints earn modest row totals.",
    },
    {
        "title": "One Score Correction",
        "subtitle": "Two compile errors • zero false credit retained",
        "media": "../AI_Collaboration/figures/integrity_d28_d29_dark.png",
        "media_split": True,
        "media_split_width": 7.2,
        "body": [
            "D28 & D29 restored as user-found",
            "Max hypothetical swing: 6 points",
            "Zero false credit kept",
        ],
        "tag": "LEDGER CHECK",
        "notes": "During an audit we noticed two compile errors I had found (D28 and D29) were temporarily refiled as an agent's own pre-push catches. We restored both as user-found escaped defects, so zero false credit remained and the maximum hypothetical swing would have been 6 points.",
    },
    {
        "title": "The bots",
        "divider": True,
        "notes": "Now let's look at the actual research core: what makes a Human bot feel different from a Dumb bot, and how I measured it.",
    },
    {
        "title": "Kills and Deaths Aren't Likeness",
        "subtitle": "Still-hands, movement speed, crouch spam & burst size",
        "media": "experiments/bqnq_player_vs_all_bots_summary.png",
        "full_bleed": False,
        "tag": "BOT DESIGN",
        "notes": "A Dumb bot can match a Human bot's K/D and still feel completely fake. Look at the behavioral tells from session 2_bqnq: as a real player I kept my mouse still on 35.2% of alive ticks and slowed to 0.59 m/s when shooting, whereas earlier bots tracked every tick and glided while firing.",
    },
    {
        "title": "Human Bot: The Aim",
        "subtitle": "Misses should look human too",
        "media": "bot/human-miss-pattern.gif",
        "tag": "STAGE 1",
        "notes": "Stage 1 (B53) shaped how a bot misses: velocity lag on strafing targets, directional flick scatter, and late-spray weave instead of uniform random noise around the head.",
    },
    {
        "title": "Human Bot: How It Moves",
        "subtitle": "Measured movement, not a linear snap",
        "media": "bot/fitts-minimum-jerk.gif",
        "tag": "STAGE 2",
        "notes": "Stage 2 (B118) replaced linear aim lerps with Fitts/minimum-jerk mouse velocity profiles so bots accelerate, peak early, and settle onto targets like human wrist/arm flicks.",
    },
    {
        "title": "Human Bot: How It Acts",
        "subtitle": "Movement • reactions • mistakes",
        "media": "bot/adaptive-skill.gif",
        "tag": "STAGE 3",
        "notes": "Stage 3 layered perception buildup, tactical utility, movement decisions, and tier difficulty scaling so skill doesn't collapse into a single accuracy percentage slider.",
    },
    {
        "title": "Human Bot: Using My Match Data",
        "subtitle": "Fit to my 20 Hz gameplay telemetry",
        "media": "experiments/bqnq_heatmap_aim_and_flicks.png",
        "full_bleed": False,
        "tag": "STAGE 4",
        "notes": "Stage 4 (B183) fit `HumanBehaviorProfile` directly against my 20 Hz gameplay data from session 2_bqnq, matching flick velocity peaks, off-combat mouse rest pauses, and spray windows without cloning exact scripted paths.",
    },
    {
        "title": "Human Bot vs Dumb Bot: FP View",
        "subtitle": "Side-by-side live Eye View from Dec 2",
        "media_pair": [
            {"media": "presentation/human_bot_fp_hud.gif", "caption": "Human Bot (Eye View)"},
            {"media": "presentation/dumb_bot_fp_hud.gif", "caption": "Dumb Bot (Eye View)"},
        ],
        "tag": "SIDE-BY-SIDE FP VIEW",
        "notes": "Here are two freshly recorded Eye View clips from December 2. On the left, the Human bot (ALPHA HUMAN/REG) peeks, tracks, pulls ADS, and lands a human-paced headshot; on the right, the Dumb bot locks cleanly and fires with robotic steadiness.",
    },
    {
        "title": "B186: First-Person Camera Parity",
        "subtitle": "Bots share the player's camera, recoil, and shakes",
        "media": "bot_hud_eye.png",
        "full_bleed": False,
        "tag": "EYE VIEW PARITY",
        "notes": "In B186 I moved bot Spectator Eye View, replays, and killcams onto the same view camera, near plane, weapon recoil, and screen shake pipeline as the live human player without touching bot ballistics (`LR2BotHudAudit` verified 0.0000 position and FOV error).",
    },
    {
        "title": "Why Did the Bot Do That?",
        "subtitle": "Followed HUD: status, 15 keycaps, perception & pathing",
        "media": "bot_hud_followed.png",
        "full_bleed": False,
        "tag": "BOT BEHAVIOR",
        "notes": "When I want to debug a single bot's choice live, I flip on the F3 Bot Debug HUD in Followed mode (`v8` default). It renders state timers, perception meter, 15 live virtual keycaps + LOOK indicator, LLM wire exchange log, and NavMesh paths (~0.20 ms avg cost, 0 bytes / 0.000 ms when Off).",
    },
    {
        "title": "Bots in a Fight",
        "subtitle": "Spotting a target and moving while firing",
        "media_pair": [
            {"media": "bot/lab-1-spot-and-duel.gif", "caption": "Spot and duel"},
            {"media": "bot/lab-2-counter-strafe.gif", "caption": "Counter-strafe"},
        ],
        "tag": "BOT BEHAVIOR",
        "notes": "Notice the perception ramp before the first shot and how bots counter-strafe instead of standing turret-still.",
    },
    {
        "title": "Bots Use the Map",
        "subtitle": "Leave a bad angle and try another route",
        "media_pair": [
            {"media": "bot/lab-3-break-line-of-sight.gif", "caption": "Break line of sight"},
            {"media": "bot/lab-4-flank-a-camper.gif", "caption": "Flank a camper"},
        ],
        "tag": "BOT BEHAVIOR",
        "notes": "When pinned, bots can break line of sight using tactical NavMesh costs or flank around an exposed lane.",
    },
    {
        "title": "Bots Recover and Resupply",
        "subtitle": "Back off, recover, and get ready again",
        "media_pair": [
            {"media": "bot/lab-5-retreat-and-heal.gif", "caption": "Retreat and heal"},
            {"media": "bot/lab-6-armour-break-and-resupply.gif", "caption": "Armour break and resupply"},
        ],
        "tag": "BOT BEHAVIOR",
        "notes": "Low HP or broken armor triggers disengage/resupply gating instead of suicide rushing at 10 health.",
    },
    {
        "title": "Bots Investigate and Contest",
        "subtitle": "React to a shot and move on the objective",
        "media_pair": [
            {"media": "bot/lab-7-investigate-a-shot.gif", "caption": "Investigate a shot"},
            {"media": "bot/lab-8-contest-the-flag.gif", "caption": "Contest the flag"},
        ],
        "tag": "BOT BEHAVIOR",
        "notes": "Bots react to gunshot audio events and score Capture the Flag urgency when a flag zone goes active.",
    },
    {
        "title": "The LLM",
        "divider": True,
        "notes": "Next up is the LLM integration: how an online language model plugs into the tactical loop without freezing a 60+ Hz shooter.",
    },
    {
        "title": "The LLM Bot",
        "subtitle": "It gives high-level orders; Unity executes at frame rate",
        "media": "llm/llm_hierarchy_loop.gif",
        "tag": "LLM",
        "notes": "An LLM cannot run at 60 Hz directly on a free cloud tier, so Unity runs the local motor loop while Groq (`openai/gpt-oss-20b`) sends validated JSON orders asynchronously. Any bad or rate-limited packet drops cleanly without stuttering gameplay.",
    },
    {
        "title": "Three Ways to Use the LLM Bot",
        "subtitle": "Commander • TacticalMicro • AvatarPilot",
        "media": "llm/llm_3modes_commands_response.gif",
        "tag": "LLM MODES",
        "notes": "This animated breakdown shows what `BuildState()` actually sends to Groq across all three modes: squad zone directives in Commander, posture/peek/utility hints in TacticalMicro, and short 60 Hz motor chunks in AvatarPilot — compared directly against the Non-LLM local baseline.",
    },
    {
        "title": "The LLM Bot in a Match",
        "subtitle": "A format error is not a bad bot strategy",
        "media": "llm/llm_match_replay.gif",
        "media_split": True,
        "media_split_width": 7.0,
        "body": [
            "HTTP 400: reply failed JSON check",
            "No new order; score still 0-0",
            "Format failure ≠ strategy flaw",
        ],
        "tag": "LLM GAMEPLAY",
        "notes": "Here is M6 at 4.3 seconds: Groq call #1 took 1,020 ms and came back HTTP 400 on JSON validation. Notice the game keeps fighting smoothly on existing MoveTo/Engage orders, and telemetry marks 0 reported completion tokens so we separate API format errors from AI decision quality.",
    },
    {
        "title": "Menus and match data",
        "divider": True,
        "notes": "Finally, let's look at how I run clean tests in the lobby, spectate AI vs AI matches, and store every match in versioned telemetry logs.",
    },
    {
        "title": "Experiments",
        "subtitle": "Set up a controlled A/B comparison",
        "media": "lobby_experiments_tab.png",
        "full_bleed": False,
        "tag": "UI",
        "notes": "The Experiments tab is where I run repeatable blocks (`SessionState.csv`, draft tracking, Play or Spectate) to test one change against a baseline.",
    },
    {
        "title": "Skirmish",
        "subtitle": "Set up a casual match and play",
        "media": "lobby_skirmish_tab.png",
        "full_bleed": False,
        "tag": "UI",
        "notes": "Skirmish stays fast and simple: pick a map, team sizes, gun, sight, and jump right in without creating an experiment block.",
    },
    {
        "title": "Logs: Schema v4 and 3-Folder Routing",
        "subtitle": "68 Ticks cols • 31 Summary cols • automated validator",
        "media": "presentation/logs_schema_v4_dark.png",
        "media_split": True,
        "media_split_width": 7.5,
        "body": [
            "Skirmish: adhoc solo runs",
            "Experiments: labeled sessions",
            "AIvsAI: spectate benchmarks",
        ],
        "tag": "RESEARCH",
        "notes": "Wait until you look at how clean Data/Logs is now: B188 and B190 split logs cleanly into Skirmish, Experiments, and AIvsAI (`schemaVersion: 4`), fixed main-thread snapshot bugs during background saves (D157), and pass `validate_telemetry_schema.py --all` across all three folders.",
    },
    {
        "title": "Spectate",
        "subtitle": "Dedicated Spectate tab sharing Skirmish setup",
        "media": "lobby_spectate_tab.png",
        "full_bleed": False,
        "tag": "NEW SECTION",
        "notes": "Spectate now has its own clean top-level lobby tab (verified zero UI overlaps in `C22`), shares Skirmish match setup cleanly (`MainMenuController` saves setup before scene load), and writes every AI vs AI run under `Data/Logs/AIvsAI/`.",
    },
    {
        "title": "AI vs AI Live Capture",
        "subtitle": "Chase combat HUD + All-Bots overhead debug view",
        "media_pair": [
            {"media": "presentation/aivsai_chase_hud.gif", "caption": "Live AI vs AI Chase HUD"},
            {"media": "presentation/aivsai_all_bots.png", "caption": "All-Bots overhead paths & LOS"},
        ],
        "tag": "AI vs AI",
        "notes": "Both captures came straight out of Saltworks on December 2 in a live 4v4 HumanLike vs DumbRobotic bench: HumanLike hit 90.2% HLI at 34.3% accuracy (0.62 K/D) while DumbRobotic hit 54.2% HLI at 32.1% accuracy (1.60 K/D, 179 recoil shots logged).",
    },
    {
        "title": "What I Change Next",
        "subtitle": "Watch • change one thing • compare",
        "media": "bot/ctf-and-chat.gif",
        "tag": "THE LOOP",
        "notes": "This is my whole iteration loop in one loop: watch what the bots do in AI vs AI or Eye View, change one behavior knob or prompt, and check the numbers in the next log.",
    },
    {
        "title": "Extra details",
        "divider": True,
        "notes": "That wraps up the main presentation. Here are appendix slides I can jump to if anyone asks about specific metrics, LLM tables, or gun specs.",
    },
    {
        "title": "Appendix: Human Bot vs All Archetypes",
        "subtitle": "6x6 C2ST separability across 2_bqnq",
        "media": "experiments/bqnq_pairwise_divergence_matrix.png",
        "full_bleed": False,
        "tag": "APPENDIX",
        "notes": "This 6x6 C2ST matrix shows how easy a classifier found separating my play from pre-fix bots (AUC 0.997-0.999) and why DumbRobotic scored 0 on human-likeness sub-metrics despite matching K/D.",
    },
    {
        "title": "Appendix: Bot Fit Stages",
        "subtitle": "How the human bot changed",
        "media": "bot/recoil-pulldown.gif",
        "media_split": True,
        "media_split_width": 6.6,
        "body": [
            "B53: human miss shape",
            "B118: mouse motion",
            "B152–157: HLI & C2ST",
            "B183 R35: verified 90.2% HLI",
        ],
        "tag": "APPENDIX",
        "notes": "B53 added the miss model, B118 added Fitts/minimum-jerk mouse motion, B152-157 added the 5-pillar HLI and C2ST evaluation, and B183 R35 passed live Saltworks AI vs AI verification on Dec 2 with HumanLike reaching 90.2% HLI vs DumbRobotic 54.2%.",
    },
    {
        "title": "Appendix: Similar K/D, Different Behavior",
        "subtitle": "K/D does not tell the whole story",
        "media": "experiments/bqnq_human_likeness_scorecard.png",
        "media_split": True,
        "media_split_width": 7.6,
        "body": [
            "C2_DumbVet K/D: 0.96 vs 1.04",
            "Dumb HLI: 47.6% (AUC 0.797)",
            "HumanLike HLI: 93.0% (AUC 0.402)",
        ],
        "tag": "APPENDIX",
        "notes": "In C2_DumbVet, DumbRobotic (24-25, K/D 0.96) and HumanLike (25-24, K/D 1.04) had nearly identical scoreboards, yet HLI separated them cleanly: 47.6% vs 93.0% (and scorecard in 2_bqnq similarly separated Human 96.4% from DumbRobotic 46.7%).",
    },
    {
        "title": "Appendix: LLM Bot",
        "subtitle": "3-mode depth comparison on equal Regular 4v4 TDM",
        "media": "llm/llm_modes_comparison.png",
        "full_bleed": False,
        "tag": "APPENDIX",
        "notes": "I keep each LLM study tied to its exact build and match config: equal-tier TDM showed Commander (macro orders every 8s), TacticalMicro (posture/peek/utility interrupts), and AvatarPilot (60 Hz motor chunks) trading control volume for latency and rate limits.",
    },
    {
        "title": "Appendix: M1–M8",
        "subtitle": "The earlier 11.23.26.1 LLM runs",
        "media": "llm/llm_latency_and_tokens.png",
        "media_split": True,
        "media_split_width": 7.5,
        "body": [
            "32 / 92 requests OK",
            "35,440 tok • ~894 ms RTT",
            "14 HTTP 429s in M7–M8",
        ],
        "tag": "APPENDIX",
        "notes": "Eight historical 75-second Saltworks matches on build 11.23.26.1 before low reasoning effort was enabled. M2 paired Regular+LLM against Recruit bots, so these numbers are kept strictly separate from 2_bqnq.",
    },
    {
        "title": "Appendix: 2_bqnq",
        "subtitle": "Later 192-request live Groq study",
        "media": "llm/llm_2bqnq_groq_modes_breakdown.png",
        "media_split": True,
        "media_split_width": 7.5,
        "body": [
            "141 / 192 requests OK",
            "95,125 tok • 48 HTTP 429s",
            "92 issued • 24 rejected orders",
        ],
        "tag": "APPENDIX",
        "notes": "November 29 study combining 5 human FFA matches and 9 local JSONL wire files across Commander, TacticalMicro, and AvatarPilot: 141 OK replies, 48 HTTP 429 limits, 3 other errors, and 95,125 total Groq tokens.",
    },
    {
        "title": "Appendix: Guns and Sights",
        "subtitle": "5 weapons (MK18, MK23, AK-12, AK-74N, FAL) • 6 sight options",
        "media_pair": [
            {"media": "mk18_ironsight_ads.png", "caption": "MK18 Iron Sights ADS (700 RPM • 28m)"},
            {"media": "mk18_overheat_smoke.png", "caption": "MK18 Hipfire, Tracers & Overheat Smoke"},
        ],
        "tag": "APPENDIX",
        "notes": "The five weapons are MK18 (700 RPM, 28m), MK23 (300 RPM, 18m), AK-12 (600 RPM, 32m), AK-74N (550 RPM, 32m), and FAL (500 RPM, 45m). The six sight choices in LR2ScopeBuilder are Iron sights, HoloSight (0.72x FOV), RedDot (0.82x), and three PiP scopes: Trijicon (0.50x), 1P29 (0.50x), and SniperScope (0.30x). Full table sits in APPENDIX_DATA.md.",
    },
    {
        "title": "Appendix: Numbers and Limits",
        "subtitle": "Where these numbers came from",
        "body": [
            "AI score ≠ model quality",
            "K/D ≠ human likeness",
            "Build numbers stay tied to their build",
        ],
        "tag": "APPENDIX",
        "notes": "My guardrail slide for Q&A: AI ledger scores depend on role and bundling, K/D hides movement/aim robotics, and older M1-M8 results stay clearly separated from later 2_bqnq and Dec 2 B183 R35 verified benches.",
    },
    {
        "title": "Artifacts and links",
        "subtitle": "Open the repo, studies, interactive labs, and videos",
        "artifact_links": [
            {"label": "Lead Rush II on GitHub", "url": REPO_URL},
            {"label": "How AI agents built LR2 (README)", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/README.md"},
            {"label": "Prompt archive (P001–P361)", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/PROMPTS.md"},
            {"label": "Decision provenance (287 features)", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/DECISION_PROVENANCE.md"},
            {"label": "Logging & telemetry schema v4", "url": f"{REPO_URL}/blob/main/Docs/LOGGING_AND_TELEMETRY.md"},
            {"label": "Author voice & style guide", "url": f"{REPO_URL}/blob/main/Docs/AUTHOR_VOICE_AND_STYLE_GUIDE.md"},
            {"label": "Human-likeness evaluation", "url": f"{REPO_URL}/blob/main/Docs/Research/HUMAN_LIKENESS_EVALUATION.md"},
            {"label": "LLM bot study (M1–M8 & 2_bqnq)", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/LLM_BOT_STUDY.md"},
            {"label": "Presentation pacing guide (README)", "url": f"{REPO_URL}/blob/main/Docs/Presentation/README.md"},
            {"label": "Interactive LR2 Bot Lab", "url": f"https://htmlpreview.github.io/?{REPO_URL}/blob/main/Docs/Bot/bot-lab.html"},
            {"label": "Interactive LLM & HLI Lab", "url": f"https://htmlpreview.github.io/?{REPO_URL}/blob/main/Docs/Bot/llm-architecture.html"},
            {"label": "Weapon IK report", "url": f"https://htmlpreview.github.io/?{REPO_URL}/blob/main/Docs/Animation/weapon-ik-report.standalone.html"},
            {"label": "Claude artifact: LR2 Bot Lab", "url": "https://claude.ai/artifact/N4m8D7u9hSv2Zjmvd1YkHs"},
            {"label": "Claude artifact: LLM Bots Audit", "url": "https://claude.ai/artifact/HhDwuywk5baY69hsUqXs9P"},
            {"label": "@Tokey35 YouTube channel & Pre-Alpha 1", "url": LR2_PRE_ALPHA_URL},
        ],
        "tag": "LINKS",
        "notes": "Every clickable link here resolves to the live Lead-Rush-II repo, rendered htmlpreview labs, Claude artifacts, and verified @Tokey35 YouTube uploads.",
    },
]


def set_background(slide) -> None:
    fill = slide.background.fill
    fill.solid()
    fill.fore_color.rgb = RGBColor(13, 19, 28)


def add_text(slide, text: str, x, y, w, h, size: int, color, bold=False, align=PP_ALIGN.LEFT) -> None:
    box = slide.shapes.add_textbox(x, y, w, h)
    frame = box.text_frame
    frame.clear()
    frame.word_wrap = True
    frame.vertical_anchor = MSO_ANCHOR.MIDDLE
    frame.margin_left = 0
    frame.margin_right = 0
    frame.margin_top = 0
    frame.margin_bottom = 0
    paragraph = frame.paragraphs[0]
    paragraph.text = text
    paragraph.alignment = align
    paragraph.font.name = "Aptos"
    paragraph.font.size = Pt(size)
    paragraph.font.bold = bold
    paragraph.font.color.rgb = color


def prepared_image_source(path: Path):
    """Return raw path for animated GIFs or small rasters; downscale heavy static PNGs to JPEG in memory."""
    if path.suffix.lower() == ".gif":
        return str(path)
    with Image.open(path) as img:
        w, h = img.size
        if path.stat().st_size <= 450_000 and w <= 1600 and h <= 1000:
            return str(path)
        if img.mode in ("RGBA", "LA") or (img.mode == "P" and "transparency" in img.info):
            rgba = img.convert("RGBA")
            canvas = Image.new("RGBA", rgba.size, (*SLIDE_BG_RGB, 255))
            rgb = Image.alpha_composite(canvas, rgba).convert("RGB")
        else:
            rgb = img.convert("RGB")
        rgb.thumbnail((1600, 960), Image.Resampling.LANCZOS)
        buf = io.BytesIO()
        rgb.save(buf, format="JPEG", quality=88, optimize=True)
        buf.seek(0)
        return buf


def fit_picture(slide, path: Path, x, y, max_w, max_h) -> None:
    picture = slide.shapes.add_picture(prepared_image_source(path), x, y)
    scale = min(max_w / picture.width, max_h / picture.height)
    picture.width = int(picture.width * scale)
    picture.height = int(picture.height * scale)
    picture.left = int(x + (max_w - picture.width) / 2)
    picture.top = int(y + (max_h - picture.height) / 2)


def image_aspect(path: Path) -> float:
    with Image.open(path) as image:
        return image.width / image.height


def is_full_bleed(item) -> bool:
    if not item.get("media") or item.get("media_split") or item.get("full_bleed") is False:
        return False
    path = MEDIA / item["media"]
    return path.exists() and 1.65 <= image_aspect(path) <= 2.03


def cover_picture(slide, path: Path) -> None:
    slide_width, slide_height = Inches(13.333), Inches(7.5)
    picture = slide.shapes.add_picture(prepared_image_source(path), 0, 0, width=slide_width, height=slide_height)
    source_aspect = image_aspect(path)
    target_aspect = 13.333 / 7.5
    if source_aspect > target_aspect:
        crop = (1 - target_aspect / source_aspect) / 2
        picture.crop_left = crop
        picture.crop_right = crop
    else:
        crop = (1 - source_aspect / target_aspect) / 2
        picture.crop_top = crop
        picture.crop_bottom = crop


def add_placeholder(slide, text: str, x, y, w, h, font_size=26):
    shape = slide.shapes.add_shape(MSO_SHAPE.ROUNDED_RECTANGLE, x, y, w, h)
    shape.fill.solid()
    shape.fill.fore_color.rgb = RGBColor(24, 34, 48)
    shape.line.color.rgb = RGBColor(236, 178, 70)
    shape.line.width = Pt(2)
    tf = shape.text_frame
    tf.clear()
    tf.word_wrap = True
    tf.vertical_anchor = MSO_ANCHOR.MIDDLE
    p = tf.paragraphs[0]
    p.text = text
    p.alignment = PP_ALIGN.CENTER
    p.font.name = "Aptos"
    p.font.size = Pt(font_size)
    p.font.bold = True
    p.font.color.rgb = RGBColor(244, 211, 142)
    return shape


def add_caption(slide, text: str, x, y, w, h):
    shape = slide.shapes.add_shape(MSO_SHAPE.ROUNDED_RECTANGLE, x, y, w, h)
    shape.fill.solid()
    shape.fill.fore_color.rgb = RGBColor(13, 19, 28)
    shape.line.color.rgb = RGBColor(236, 178, 70)
    shape.line.width = Pt(1)
    frame = shape.text_frame
    frame.clear()
    frame.word_wrap = True
    frame.vertical_anchor = MSO_ANCHOR.MIDDLE
    frame.margin_left = Inches(0.12)
    frame.margin_right = Inches(0.12)
    frame.margin_top = 0
    frame.margin_bottom = 0
    paragraph = frame.paragraphs[0]
    paragraph.text = text
    paragraph.alignment = PP_ALIGN.CENTER
    paragraph.font.name = "Aptos"
    paragraph.font.size = Pt(15)
    paragraph.font.bold = True
    paragraph.font.color.rgb = RGBColor(244, 211, 142)
    return shape


def build_pptx() -> Path:
    OUTPUT.mkdir(parents=True, exist_ok=True)
    prs = Presentation()
    prs.slide_width = Inches(13.333)
    prs.slide_height = Inches(7.5)
    prs.core_properties.title = "Lead Rush II: Development and AI Behavior"
    blank = prs.slide_layouts[6]
    white = RGBColor(242, 245, 249)
    muted = RGBColor(166, 181, 198)
    accent = RGBColor(236, 178, 70)

    for index, item in enumerate(SLIDES, 1):
        slide = prs.slides.add_slide(blank)
        set_background(slide)
        if item.get("divider"):
            add_text(slide, item["title"], Inches(0.7), Inches(3.0), Inches(11.9), Inches(1.0), 48, white, True, PP_ALIGN.CENTER)
            add_text(slide, f"{index:02} / {len(SLIDES):02}", Inches(11.7), Inches(7.17), Inches(1.15), Inches(0.2), 11, muted)
            slide.notes_slide.notes_text_frame.text = item.get("notes", "")
            continue
        media_path = MEDIA / item["media"] if item.get("media") else None
        has_media = media_path is not None and media_path.exists()
        full_bleed = has_media and is_full_bleed(item)
        if full_bleed:
            cover_picture(slide, media_path)
        elif has_media:
            image_x = Inches(0.3)
            image_y = Inches(1.62)
            image_w = Inches(12.73)
            image_h = Inches(5.56)
            if item.get("media_split"):
                image_w = Inches(item.get("media_split_width", 6.2))
                image_h = Inches(5.38)
                image_y = Inches(1.78)
            fit_picture(slide, media_path, image_x, image_y, image_w, image_h)
        elif media_path:
            add_placeholder(slide, f"Missing media: {media_path.name}", Inches(0.35), Inches(1.72), Inches(12.63), Inches(5.35))

        if item.get("media_pair"):
            positions = ((Inches(0.35), Inches(1.8)), (Inches(6.88), Inches(1.8)))
            for pair, (x, y) in zip(item["media_pair"], positions):
                pair_path = MEDIA / pair["media"]
                fit_picture(slide, pair_path, x, y, Inches(6.08), Inches(4.65))
                add_text(slide, pair["caption"], x, Inches(6.47), Inches(6.08), Inches(0.42), 22, white, True)

        if full_bleed:
            banner = slide.shapes.add_shape(MSO_SHAPE.RECTANGLE, 0, 0, Inches(13.333), Inches(1.58))
            banner.fill.solid()
            banner.fill.fore_color.rgb = RGBColor(13, 19, 28)
            banner.line.color.rgb = RGBColor(13, 19, 28)

        add_text(slide, item.get("tag", "LEAD RUSH II"), Inches(0.36), Inches(0.16), Inches(8.5), Inches(0.28), 13, accent, True)
        add_text(slide, item["title"], Inches(0.36), Inches(0.48), Inches(12.6), Inches(0.68), 35, white, True)
        add_text(slide, item.get("subtitle", ""), Inches(0.38), Inches(1.18), Inches(12.4), Inches(0.36), 20, muted)

        if item.get("placeholder") and not has_media:
            add_placeholder(slide, item["placeholder"], Inches(0.35), Inches(1.72), Inches(12.63), Inches(5.35))
        elif item.get("placeholder") and has_media:
            add_caption(slide, item["placeholder"], Inches(2.4), Inches(6.56), Inches(8.6), Inches(0.48))

        if item.get("video_placeholder"):
            caption = add_caption(slide, item["video_placeholder"], Inches(1.1), Inches(6.62), Inches(11.1), Inches(0.48))
            caption.text_frame.paragraphs[0].runs[0].hyperlink.address = item["video_link_url"]

        if item.get("video_grid"):
            card_w, card_h = Inches(6.08), Inches(2.44)
            x_positions = (Inches(0.4), Inches(6.85))
            y_positions = (Inches(1.66), Inches(4.24))
            video_links = item.get("video_links", [])
            video_labels = item.get("video_link_labels", [])
            for n, entry in enumerate(item["video_grid"]):
                if isinstance(entry, dict):
                    card_title = entry["title"]
                    card_media = MEDIA / entry["media"] if entry.get("media") else None
                    video_url = entry.get("url")
                    video_label = entry.get("label", "")
                else:
                    card_title = entry
                    card_media = None
                    video_url = video_links[n] if n < len(video_links) else None
                    video_label = video_labels[n] if n < len(video_labels) else ""
                cx, cy = x_positions[n % 2], y_positions[n // 2]
                card = slide.shapes.add_shape(MSO_SHAPE.ROUNDED_RECTANGLE, cx, cy, card_w, card_h)
                card.fill.solid()
                card.fill.fore_color.rgb = RGBColor(24, 34, 48)
                card.line.color.rgb = RGBColor(236, 178, 70)
                card.line.width = Pt(1.5)
                if card_media and card_media.exists():
                    fit_picture(slide, card_media, cx + Inches(0.14), cy + Inches(0.1), Inches(2.85), card_h - Inches(0.2))
                    tx = cx + Inches(3.12)
                    tw = card_w - Inches(3.26)
                else:
                    tx = cx + Inches(0.22)
                    tw = card_w - Inches(0.44)
                add_text(slide, card_title, tx, cy + Inches(0.36), tw, Inches(0.76), 20, white, True)
                if video_url:
                    lbox = slide.shapes.add_textbox(tx, cy + Inches(1.22), tw, Inches(0.86))
                    lbox.text_frame.word_wrap = True
                    lbox.text_frame.vertical_anchor = MSO_ANCHOR.TOP
                    lp = lbox.text_frame.paragraphs[0]
                    lp.text = video_label or video_url
                    lp.font.name = "Aptos"
                    lp.font.size = Pt(13)
                    lp.font.bold = True
                    lp.font.color.rgb = accent
                    lp.runs[0].hyperlink.address = video_url

        if item.get("body"):
            body_x = Inches(0.85)
            body_y = Inches(1.82)
            body_w = Inches(11.6)
            body_h = Inches(5.15)
            font_size = 39 if len(item["body"]) < 4 else 32
            if item.get("media_split"):
                body_x = Inches(0.3) + Inches(item.get("media_split_width", 6.2)) + Inches(0.35)
                body_w = Inches(13.333) - body_x - Inches(0.35)
                body_h = Inches(5.2)
                font_size = 30
            box = slide.shapes.add_textbox(body_x, body_y, body_w, body_h)
            frame = box.text_frame
            frame.clear()
            frame.word_wrap = True
            frame.vertical_anchor = MSO_ANCHOR.MIDDLE
            frame.margin_left = Inches(0.08)
            frame.margin_right = Inches(0.08)
            frame.margin_top = 0
            frame.margin_bottom = 0
            for n, line in enumerate(item["body"]):
                paragraph = frame.paragraphs[0] if n == 0 else frame.add_paragraph()
                paragraph.text = line
                paragraph.font.name = "Aptos"
                paragraph.font.size = Pt(font_size)
                paragraph.font.color.rgb = white
                paragraph.space_after = Pt(24)
                paragraph.alignment = PP_ALIGN.CENTER

        if item.get("artifact_links"):
            columns = 2
            rows = (len(item["artifact_links"]) + columns - 1) // columns
            start_x = Inches(0.48)
            start_y = Inches(1.62)
            cell_w = Inches(6.18)
            cell_h = Inches(5.25 / rows)
            for n, artifact in enumerate(item["artifact_links"]):
                column, row = n % columns, n // columns
                box = slide.shapes.add_textbox(
                    start_x + column * Inches(6.35),
                    start_y + row * cell_h,
                    cell_w,
                    cell_h,
                )
                box.text_frame.vertical_anchor = MSO_ANCHOR.MIDDLE
                box.text_frame.word_wrap = True
                paragraph = box.text_frame.paragraphs[0]
                paragraph.text = artifact["label"]
                paragraph.font.name = "Aptos"
                paragraph.font.size = Pt(15)
                paragraph.font.color.rgb = accent
                paragraph.runs[0].hyperlink.address = artifact["url"]

        if item.get("link"):
            link_url = item.get("link_url", CHANNEL_URL)
            link_box = slide.shapes.add_textbox(Inches(0.85), Inches(6.74), Inches(11.6), Inches(0.35))
            p = link_box.text_frame.paragraphs[0]
            p.text = item.get("link_label", f"Channel: {CHANNEL_URL}")
            p.font.name = "Aptos"
            p.font.size = Pt(16)
            p.font.color.rgb = accent
            p.runs[0].hyperlink.address = link_url

        add_text(slide, f"{index:02} / {len(SLIDES):02}", Inches(11.7), Inches(7.17), Inches(1.15), Inches(0.2), 11, muted)
        slide.notes_slide.notes_text_frame.text = item.get("notes", "")

    target = OUTPUT / "Lead_Rush_II_Presentation.pptx"
    prs.save(target)
    return target


def build_html() -> Path:
    OUTPUT.mkdir(parents=True, exist_ok=True)
    cards = []
    total_slides = len(SLIDES)
    for index, item in enumerate(SLIDES, 1):
        if item.get("divider"):
            cards.append(
                f'<section class="slide divider" id="s{index}" data-title="{html.escape(item["title"], quote=True)}">'
                f'<small>{index:02} / {total_slides:02}</small>'
                f'<h1>{html.escape(item["title"])}</h1>'
                f'<details><summary>Speaker notes</summary><p>{html.escape(item.get("notes", ""))}</p></details></section>'
            )
            continue
        media = ""
        if item.get("media"):
            media_path = MEDIA / item["media"]
            if media_path.exists():
                relative = Path("..") / "Media" / Path(item["media"])
                image_class = ' class="full-bleed-image"' if is_full_bleed(item) else ""
                media = f'<img{image_class} src="{html.escape(relative.as_posix())}" alt="{html.escape(item["title"])}">'
        media_pair = ""
        if item.get("media_pair"):
            figures = []
            for pair in item["media_pair"]:
                relative = Path("..") / "Media" / Path(pair["media"])
                figures.append(
                    f'<figure><img src="{html.escape(relative.as_posix())}" alt="{html.escape(pair["caption"])}">'
                    f'<figcaption>{html.escape(pair["caption"])}</figcaption></figure>'
                )
            media_pair = f'<div class="media-pair">{"".join(figures)}</div>'
        placeholder = ""
        if item.get("placeholder"):
            if item.get("media"):
                placeholder = f'<div class="media-note">{html.escape(item["placeholder"])}</div>'
            else:
                placeholder = f'<div class="placeholder">{html.escape(item["placeholder"])}</div>'
        video_placeholder = ""
        if item.get("video_placeholder"):
            video_placeholder = (
                f'<a class="video-placeholder" href="{html.escape(item["video_link_url"], quote=True)}" target="_blank" rel="noopener">'
                f'{html.escape(item["video_placeholder"])}</a>'
            )
        video_grid = ""
        if item.get("video_grid"):
            video_links = item.get("video_links", [])
            video_labels = item.get("video_link_labels", [])
            tiles = []
            for n, entry in enumerate(item["video_grid"]):
                if isinstance(entry, dict):
                    card_title = entry["title"]
                    thumb = entry.get("media")
                    v_url = entry.get("url")
                    v_label = entry.get("label", "")
                else:
                    card_title = entry
                    thumb = None
                    v_url = video_links[n] if n < len(video_links) else None
                    v_label = video_labels[n] if n < len(video_labels) else ""
                img_tag = ""
                if thumb and (MEDIA / thumb).exists():
                    rel = (Path("..") / "Media" / Path(thumb)).as_posix()
                    img_tag = f'<img class="video-thumb" src="{html.escape(rel)}" alt="{html.escape(card_title)}">'
                inner = f'{img_tag}<div class="video-meta"><strong>{html.escape(card_title)}</strong><span>{html.escape(v_label or "Playlist")}</span></div>'
                if v_url:
                    tiles.append(f'<a class="video-card" href="{html.escape(v_url, quote=True)}" target="_blank" rel="noopener">{inner}</a>')
                else:
                    tiles.append(f'<div class="video-card">{inner}</div>')
            video_grid = '<div class="video-grid">' + "".join(tiles) + "</div>"
        body = "".join(f"<li>{html.escape(line)}</li>" for line in item.get("body", []))
        body_list = f"<ul>{body}</ul>" if body else ""
        split_media = f'<div class="media-split">{media}{body_list}</div>' if item.get("media_split") else ""
        if item.get("media_split"):
            media = ""
            body_list = ""
        link = ""
        if item.get("link"):
            link_url = html.escape(item.get("link_url", CHANNEL_URL), quote=True)
            link_label = html.escape(item.get("link_label", "Tokey35 YouTube channel"))
            link = f'<a class="channel" href="{link_url}" target="_blank" rel="noopener">{link_label}</a>'
        artifact_links = ""
        if item.get("artifact_links"):
            links = "".join(
                f'<a href="{html.escape(artifact["url"], quote=True)}" target="_blank" rel="noopener">{html.escape(artifact["label"])}</a>'
                for artifact in item["artifact_links"]
            )
            artifact_links = f'<div class="artifact-links">{links}</div>'
        cards.append(
            f'<section class="slide{" full-bleed" if is_full_bleed(item) else ""}{" split" if item.get("media_split") else ""}" id="s{index}" data-title="{html.escape(item["title"], quote=True)}">'
            f'<small>{index:02} / {total_slides:02} · {html.escape(item.get("tag", "LEAD RUSH II"))}</small>'
            f'<h1>{html.escape(item["title"])}</h1><p class="subtitle">{html.escape(item.get("subtitle", ""))}</p>'
            f'{media}{split_media}{media_pair}{placeholder}{video_placeholder}{video_grid}{body_list}{link}{artifact_links}'
            f'<details><summary>Speaker notes</summary><p>{html.escape(item.get("notes", ""))}</p></details></section>'
        )
    document = """<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Lead Rush II — Development and AI Behavior</title>
<style>
*{box-sizing:border-box}html{scroll-behavior:smooth}body{margin:0;background:#0d131c;color:#f2f5f9;font:18px/1.5 Aptos,Segoe UI,sans-serif;padding-bottom:3.5rem}
.slide{min-height:100vh;padding:2vh 3vw 5vh;display:flex;flex-direction:column;justify-content:center;border-bottom:1px solid #293546;position:relative;isolation:isolate;overflow:hidden}
small{color:#ecb246;letter-spacing:.12em;text-transform:uppercase;font-size:1.05rem}h1{font-size:clamp(2.3rem,4.5vw,4.3rem);line-height:1.04;margin:.12em 0}
.subtitle{color:#a6b5c6;font-size:1.35rem;margin:.08em 0 .45em}.slide img{max-width:100%;max-height:74vh;object-fit:contain;align-self:center;border-radius:10px}
.full-bleed .full-bleed-image{position:absolute;inset:0;width:100%;height:100%;max-width:none;max-height:none;object-fit:cover;align-self:stretch;z-index:-1;border-radius:0}
.full-bleed:before{content:"";position:absolute;z-index:0;inset:0 0 auto;height:23vh;background:rgba(13,19,28,.94)}
.full-bleed>*{position:relative;z-index:1}
.placeholder{min-height:48vh;border:2px dashed #ecb246;border-radius:16px;background:#182230;color:#f4d38e;display:flex;flex-direction:column;gap:1em;justify-content:center;align-items:center;text-align:center;padding:1.5em;font-size:1.8rem}
.media-note,.video-placeholder{align-self:center;margin-top:.55rem;border:1px solid #ecb246;border-radius:12px;background:#141e2c;color:#f4d38e;text-decoration:none;padding:.5em 1em;text-align:center;font-size:1.08rem;font-weight:bold}
.video-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:.85rem;margin-top:.3rem}
.video-card{display:grid;grid-template-columns:13rem minmax(0,1fr);align-items:center;gap:.9rem;border:1.5px solid #ecb246;border-radius:14px;background:#182230;color:#f4d38e;text-decoration:none;padding:.65rem;transition:transform .14s ease,border-color .14s ease}
.video-card:hover{transform:translateY(-2px);border-color:#ffd479}
.video-thumb{width:100%;aspect-ratio:16/9;object-fit:cover;border-radius:8px;max-height:none!important}
.video-meta{display:flex;flex-direction:column;gap:.25rem;text-align:left}.video-meta strong{font-size:1.18rem;color:#f2f5f9}.video-meta span{font-size:.9rem;color:#ecb246}
.artifact-links{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:.5rem 1rem;margin-top:.4rem}
.artifact-links a{border:1px solid #49566a;border-radius:10px;padding:.45em .7em;text-decoration:none;font-size:1rem}
a{color:#ecb246}.channel{margin-top:.55em;font-weight:bold}ul{font-size:clamp(1.4rem,2.1vw,2.15rem);line-height:1.28}details{margin-top:.6em;color:#a6b5c6}summary{cursor:pointer;color:#ecb246}
details p{max-width:75ch;color:#f2f5f9}.slide:nth-child(1){text-align:center}.slide:nth-child(1) ul{list-style:none;padding:0}
.divider{align-items:center;text-align:center;background:radial-gradient(ellipse at center,#1d2b3c 0,#0d131c 70%)}
.divider h1{font-size:clamp(3.3rem,7.5vw,6.6rem);margin:.15em 0}
.media-pair{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:2vw;align-items:center}.media-pair figure{margin:0;min-width:0;text-align:center}
.media-pair img{width:100%;max-height:66vh}.media-pair figcaption{font-size:1.45rem;font-weight:bold;color:#f2f5f9;margin-top:.3em}
.media-split{display:grid;grid-template-columns:minmax(0,1.1fr) minmax(17rem,.9fr);gap:2vw;align-items:center}
.media-split img{width:100%;max-height:70vh}.media-split ul{margin:0}
.deck-bar{position:fixed;right:1rem;bottom:1rem;z-index:99;display:flex;align-items:center;gap:.4rem;background:rgba(13,19,28,.92);border:1px solid #49566a;border-radius:999px;padding:.35rem .7rem;backdrop-filter:blur(8px);font-size:.9rem}
.deck-bar button{background:#182230;color:#f2f5f9;border:1px solid #49566a;border-radius:999px;padding:.25rem .6rem;cursor:pointer;font:inherit}.deck-bar button:hover{border-color:#ecb246;color:#ecb246}
body.overview{display:grid;grid-template-columns:repeat(auto-fill,minmax(20rem,1fr));gap:.8rem;padding:1rem 1rem 4.5rem}
body.overview .slide{min-height:13rem;height:auto;padding:1rem;border:1px solid #3c4d63;border-radius:12px;cursor:pointer;justify-content:flex-start}
body.overview .slide h1{font-size:1.3rem}body.overview .slide .subtitle{font-size:.92rem}body.overview .slide img{max-height:7.5rem}body.overview .slide ul,body.overview .slide details,body.overview .slide .artifact-links{display:none}
@media(max-width:860px){.media-pair,.media-split,.artifact-links,.video-grid,.video-card{grid-template-columns:1fr}.slide{min-height:auto;overflow:visible}.full-bleed .full-bleed-image{position:relative;height:auto}.full-bleed:before{display:none}}
</style></head><body>""" + "".join(cards) + """
<nav class="deck-bar" aria-label="Slide navigation">
  <button type="button" id="prevBtn" title="Previous (Left Arrow)">&larr;</button>
  <span id="counter">01 / """ + f"{total_slides:02}" + """</span>
  <button type="button" id="nextBtn" title="Next (Right Arrow / Space)">&rarr;</button>
  <button type="button" id="notesBtn" title="Toggle speaker notes (N)">Notes (N)</button>
  <button type="button" id="gridBtn" title="Toggle overview grid (O)">Grid (O)</button>
</nav>
<script>
(() => {
  const slides = Array.from(document.querySelectorAll('section.slide'));
  const counter = document.getElementById('counter');
  let current = 0;
  const go = (idx) => {
    current = Math.max(0, Math.min(slides.length - 1, idx));
    slides[current].scrollIntoView({ behavior: 'smooth', block: 'start' });
    counter.textContent = String(current + 1).padStart(2, '0') + ' / ' + String(slides.length).padStart(2, '0');
  };
  const toggleNotes = () => {
    const details = Array.from(document.querySelectorAll('section.slide details'));
    const open = details.some((d) => !d.open);
    details.forEach((d) => { d.open = open; });
  };
  const toggleOverview = () => { document.body.classList.toggle('overview'); };
  document.getElementById('prevBtn').addEventListener('click', () => go(current - 1));
  document.getElementById('nextBtn').addEventListener('click', () => go(current + 1));
  document.getElementById('notesBtn').addEventListener('click', toggleNotes);
  document.getElementById('gridBtn').addEventListener('click', toggleOverview);
  slides.forEach((s, i) => s.addEventListener('click', (e) => {
    if (!document.body.classList.contains('overview') || e.target.closest('a,button,summary')) return;
    document.body.classList.remove('overview');
    go(i);
  }));
  const obs = new IntersectionObserver((entries) => {
    if (document.body.classList.contains('overview')) return;
    entries.forEach((e) => {
      if (e.isIntersecting) {
        const i = slides.indexOf(e.target);
        if (i >= 0) {
          current = i;
          counter.textContent = String(i + 1).padStart(2, '0') + ' / ' + String(slides.length).padStart(2, '0');
        }
      }
    });
  }, { threshold: 0.5 });
  slides.forEach((s) => obs.observe(s));
  document.addEventListener('keydown', (e) => {
    if (['INPUT', 'TEXTAREA'].includes(e.target.tagName)) return;
    if (e.key === 'ArrowRight' || e.key === 'PageDown' || (e.key === ' ' && e.target === document.body)) { e.preventDefault(); go(current + 1); }
    else if (e.key === 'ArrowLeft' || e.key === 'PageUp') { e.preventDefault(); go(current - 1); }
    else if (e.key === 'n' || e.key === 'N') { e.preventDefault(); toggleNotes(); }
    else if (e.key === 'o' || e.key === 'O') { e.preventDefault(); toggleOverview(); }
    else if (e.key === 'Escape' && document.body.classList.contains('overview')) { document.body.classList.remove('overview'); }
    else if (e.key === 'Home') { e.preventDefault(); go(0); }
    else if (e.key === 'End') { e.preventDefault(); go(slides.length - 1); }
  });
})();
</script></body></html>"""
    target = OUTPUT / "index.html"
    target.write_text(document, encoding="utf-8")
    return target


if __name__ == "__main__":
    print(f"Built {build_pptx()}")
    print(f"Built {build_html()}")

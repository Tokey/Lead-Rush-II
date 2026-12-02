#!/usr/bin/env python3
"""Build the clean white 55-slide PowerPoint deck and responsive HTML presentation."""

from __future__ import annotations

import html
import io
from pathlib import Path

from lxml import etree
from PIL import Image, ImageChops
from pptx import Presentation
from pptx.dml.color import RGBColor
from pptx.enum.shapes import MSO_SHAPE
from pptx.enum.text import PP_ALIGN, MSO_ANCHOR
from pptx.util import Inches, Pt


ROOT = Path(__file__).resolve().parents[1]
MEDIA = ROOT / "Docs" / "Media"
OUTPUT = ROOT / "Docs" / "Presentation"

CHANNEL_URL = "https://www.youtube.com/@Tokey35"
LR2_PRE_ALPHA_URL = "https://www.youtube.com/watch?v=L2CwgJmReIo"
REPO_URL = "https://github.com/Tokey/Lead-Rush-II"

SLIDE_W_IN = 13.333
SLIDE_H_IN = 7.5
SLIDE_BG_RGB = (255, 255, 255)

INK_DARK = RGBColor(17, 24, 39)
INK_BODY = RGBColor(31, 41, 55)
INK_SUB = RGBColor(75, 85, 99)
INK_MUTED = RGBColor(107, 114, 128)
ACCENT_RGB = RGBColor(180, 83, 9)
LINK_FOL_HEX = "92400E"
LINK_HEX = "B45309"
SURFACE_RGB = RGBColor(248, 250, 252)
BORDER_RGB = RGBColor(203, 213, 225)
RULE_RGB = RGBColor(226, 232, 240)
PILL_BG_RGB = RGBColor(255, 251, 235)
PILL_TEXT_RGB = RGBColor(146, 64, 14)

CARD_BLUE = (37, 99, 235)
CARD_RED = (220, 38, 38)
CARD_GREEN = (22, 163, 74)
CARD_AMBER = (180, 83, 9)
CARD_PURPLE = (124, 58, 237)
CARD_CYAN = (2, 132, 199)

CHART_DIRS = {"figures", "experiments", "llm", "bot"}

A_NS = "http://schemas.openxmlformats.org/drawingml/2006/main"
P_NS = "http://schemas.openxmlformats.org/presentationml/2006/main"
R_NS = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"


SLIDES = [
    # ── Block 1: Intro, Earlier Games & Live Gameplay (01–06) ───────────────────────────
    {
        "title": "Lead Rush II",
        "subtitle": "Making FPS bots play like people",
        "cover": True,
        "media": "main_menu_hero.png",
        "body": [
            "A playable FPS lab for human-like and LLM bots",
            "Built with four AI coding assistants over 16 days",
            "Tested with automated QA checks and match logs",
        ],
        "cover_stats": [
            {"value": "4 Maps · 5 Guns", "label": "Plus 6 sight options & killcams"},
            {"value": "3 Kinds of Bots", "label": "Dumb, Human-like, and LLM squad"},
            {"value": "351 Prompts", "label": "158 bugs logged · 179+ commits"},
        ],
        "tag": "LEAD RUSH II",
        "notes": "I wanted to build a bot that acts like a real person instead of an aimbot turret. Over 16 days I kept improving Lead Rush until it became Lead Rush II: a Unity 6 HDRP FPS lab built alongside four AI coding agents.",
    },
    {
        "title": "Earlier Lead Rush Games",
        "subtitle": "Original builds that led into Lead Rush II",
        "video_grid": [
            {
                "title": "Lead Rush — Gameplay Video",
                "subtitle": "Original playable shooter build",
                "youtube_id": "YOxMcQbLEcI",
                "media": "presentation/yt_YOxMcQbLEcI.jpg",
            },
            {
                "title": "Lead Rush — Framerate Study",
                "subtitle": "WPI & NVIDIA study build",
                "youtube_id": "Lakj7qhED1c",
                "media": "presentation/yt_Lakj7qhED1c.jpg",
            },
            {
                "title": "Lead Rush HDRP",
                "subtitle": "Earlier Unity HDRP prototype that grew into Lead Rush II",
                "media": "legacy/lead_rush_hdrp.png",
            },
        ],
        "tag": "BEFORE LR2",
        "notes": "Before Lead Rush II, I built three earlier versions shown right here: the original Lead Rush gameplay build, the Framerate User Study build behind our published WPI and NVIDIA papers (FDG '24, QoMEX '25, NOSSDAV '25, i3D '26), and the earlier Lead Rush HDRP prototype. Both YouTube videos are embedded directly in this slide.",
    },
    {
        "title": "Lead Rush II: Live Gameplay",
        "subtitle": "Full 5m 50s live gameplay capture (Dec 2 build)",
        "video_file": "presentation/gameplay_live_match.mp4",
        "poster": "presentation/gameplay_live_match_poster.jpg",
        "video_placeholder": "Also on YouTube: Watch Pre-Alpha 1 (17.11.26) on @Tokey35",
        "video_link_url": LR2_PRE_ALPHA_URL,
        "tag": "GAMEPLAY",
        "notes": "Here is the uncut December 2 gameplay capture (5m 50s) running the live build: weapon combat on Foundry, the Spectate tab, Bot Debug HUD in Eye View, and live Groq LLM orders in Deadsector rain. Your earlier Pre-Alpha 1 upload on @Tokey35 is linked right underneath.",
    },
    {
        "title": "Sprint and Gunfight",
        "subtitle": "Captured live from the December 2 build",
        "media_pair": [
            {"media": "gifs/sprint.gif", "caption": "Sprint and weapon raise"},
            {"media": "gifs/gunfight.gif", "caption": "Firefight, tracers & recoil"},
        ],
        "tag": "GAMEPLAY",
        "notes": "Short clips captured straight from the Dec 2 build: weapon sprint motion on the left, live firefight with tracers and recoil on the right.",
    },
    {
        "title": "Reload and Killcam",
        "subtitle": "First-person weapon animations and instant replay",
        "media_pair": [
            {"media": "gifs/reload.gif", "caption": "Reload animation"},
            {"media": "gifs/death_and_killcam.gif", "caption": "Death and killcam replay"},
        ],
        "tag": "GAMEPLAY",
        "notes": "Tactical/empty reload motion and first-person death + killcam replay, also captured live on Dec 2.",
    },
    {
        "title": "What's in Lead Rush II?",
        "subtitle": "Everything built into one playable FPS sandbox",
        "game_overview": [
            {
                "title": "4 Playable Maps",
                "desc": "Saltworks, Foundry, Deadsector, and Test Range with weather, fire & fog.",
                "accent": CARD_AMBER,
            },
            {
                "title": "5 Guns & 6 Sights",
                "desc": "MK18, AK-12, AK-74N, FAL, MK23; iron sights, red dot, holo & 3 zoomed scopes.",
                "accent": CARD_BLUE,
            },
            {
                "title": "Modes & Lobby",
                "desc": "TDM, Free-for-All, Capture the Flag; Skirmish, Experiments & Spectate tabs.",
                "accent": CARD_GREEN,
            },
            {
                "title": "3 Kinds of Bots",
                "desc": "Dumb bots, Human-like bots, and LLM squad bots across 4 skill levels.",
                "accent": CARD_RED,
            },
            {
                "title": "Combat & Feel",
                "desc": "Full-body gun animations, recoil, barrel smoke, armour, grenades & killcams.",
                "accent": CARD_PURPLE,
            },
            {
                "title": "Logs & Debug Tools",
                "desc": "Match recordings at 20–60 Hz, F3 Bot Debug HUD, first-person bot view & QA checks.",
                "accent": CARD_CYAN,
            },
        ],
        "overview_images": ["gameplay_saltworks.png", "ak12_pip_scope_ads.png"],
        "tag": "GAME FEATURES",
        "notes": "All core game features fit on this one overview slide: four maps, five weapons (MK18, MK23, AK-12, AK-74N, FAL), six sight choices (including three picture-in-picture scopes), three game modes, three lobby workflows, three bot types across four tiers, procedural/full-body weapons with killcams, and structured match logging + QA tools.",
    },
    # ── Block 2: How the AIs Built It & Tokens (07–16) ───────────────────────────────────
    {
        "title": "How the AIs Built It",
        "subtitle": "351 prompts · 4 coding assistants · 16 days",
        "divider": True,
        "notes": "Now I want to step back from the game itself and show how four coding assistants built this project with me.",
    },
    {
        "title": "What I Asked the AIs to Do",
        "subtitle": "I set the goals; the four assistants wrote, tested & reviewed code",
        "media": "bot/ai-4agent-workflow.gif",
        "media_split": True,
        "media_split_width": 7.6,
        "body": [
            "Make Human bots move & miss naturally",
            "Split Spectate & 3-folder match logs cleanly",
            "Cross-check every change on one shared board",
        ],
        "tag": "WORKFLOW",
        "notes": "These are the kinds of goals I wrote on the board: make bots move and miss like real players, split Spectate cleanly without breaking Skirmish, and organize match logs by mode. I playtested and chose what mattered; Claude, Gemini, Copilot, and Codex built and reviewed each other through AGENT_COORDINATION.md.",
    },
    {
        "title": "Who Chose What",
        "subtitle": "Share of all 287 tracked features: what came from me vs purely from AI",
        "prov_split": True,
        "media": "../AI_Collaboration/figures/prov_growth.gif",
        "media_right": "../AI_Collaboration/figures/prov_by_area_light.png",
        "stat_cards": [
            {
                "value": "83.3%",
                "title": "From Me (239 / 287)",
                "sub": "33.4% direct prompt · 28.9% my goal · 20.9% my bug reports",
                "accent": CARD_BLUE,
            },
            {
                "value": "16.7%",
                "title": "From AI (48 / 287)",
                "sub": "12.2% AI ideas · 4.5% AI QA test finds",
                "accent": CARD_GREEN,
            },
        ],
        "tag": "DECISIONS",
        "notes": "Clean 100% split across all 287 features: 83.3% (239) came from me (33.4% direct from my prompts, 28.9% AI-designed for my goals, 20.9% from my bug reports) and 16.7% (48) came purely from AI (12.2% AI-initiated ideas + 4.5% AI QA finds). Right chart breaks that split down by game area.",
    },
    {
        "title": "By the Numbers",
        "subtitle": "Main repo totals through December 2, 2026",
        "stats_table": {
            "columns": [
                {"header": "Developer Prompts", "value": "351", "sub": "361 sections"},
                {"header": "Tasks Done / Ready", "value": "265", "sub": "280 rows total"},
                {"header": "Bugs Logged", "value": "158", "sub": "D1–D158"},
                {"header": "Features Tracked", "value": "287", "sub": "through Nov 24"},
                {"header": "Commits on Main", "value": "179+", "sub": "16 calendar days"},
            ],
            "cards": [
                {
                    "title": "Task Rows by Assistant (280)",
                    "accent": CARD_BLUE,
                    "bullets": [
                        "Claude: 130 rows · Gemini: 89 rows",
                        "Copilot: 42 rows · Codex: 19 rows",
                        "265 finished / ready · 280/280 difficulty-rated",
                    ],
                },
                {
                    "title": "Bugs Logged (158)",
                    "accent": CARD_AMBER,
                    "bullets": [
                        "60 reported by me while playtesting",
                        "98 caught by AI review, QA & compile checks",
                        "Every defect linked back to its causing task",
                    ],
                },
                {
                    "title": "Built in 16 Days",
                    "accent": CARD_GREEN,
                    "bullets": [
                        "Nov 16 – Dec 2 with 4 coding assistants",
                        "4 maps · 5 guns · 6 sights · 3 lobby tabs",
                        "Dumb, Human, Fitted & cloud LLM bots",
                    ],
                },
            ],
        },
        "tag": "PROJECT TOTALS",
        "notes": "These are the headline totals from the main GitHub README through December 2: 351 developer prompts (361 sections), 265 completed or ready tasks across 280 ledger rows (Claude 130, Gemini 89, Copilot 42, Codex 19), 158 logged defects (60 developer-reported, 98 caught by AI review/QA/builds), 287 tracked features, and 179+ commits in 16 days.",
    },
    {
        "title": "Antigravity Tokens by Model Family",
        "subtitle": "1.44B exact API tokens parsed from 15 local session logs",
        "media": "../AI_Collaboration/figures/antigravity_tokens_by_family_light.png",
        "media_split": True,
        "media_split_width": 8.1,
        "body": [
            "Neon family: 594.5M exact (41.4%)",
            "Hydrogen family: 390.8M exact (27.2%)",
            "Argon night shift: 328.6M exact (22.9%)",
            "Carbon: 102.5M exact (7.1%)",
        ],
        "tag": "ANTIGRAVITY TOKENS",
        "notes": "Re-parsing all 15 local Antigravity transcript logs totaled 1,435,149,912 exact API tokens across model families: Neon (495.0M xhigh + 99.6M orchestrator), Hydrogen (390.8M), early Argon (328.6M), Carbon (102.5M), and Opus bridge runs (18.7M).",
    },
    {
        "title": "Token Usage by Model",
        "subtitle": "Exact saved API logs vs earlier client estimates",
        "media": "../AI_Collaboration/figures/token_usage_ranking_by_model_light.png",
        "media_split": True,
        "media_split_width": 7.6,
        "body": [
            "1.44B exact Antigravity tokens (15 logs)",
            "Neon family: 594.5M exact",
            "Carbon: 102.5M exact",
            "Copilot Dec 2 sprint: 80.7M exact",
        ],
        "tag": "TOKEN USAGE",
        "notes": "Re-parsing all 15 local Antigravity API transcripts yielded 1,435,149,912 exact tokens: 495.0M on gemini-4-neon-xhigh, 99.6M on orchestrator-neon, 102.5M on Carbon, plus Hydrogen and Argon. Copilot's Dec 2 VS Code SDK sprint added 80,727,124 exact tokens across 653 requests; earlier November totals remain estimates.",
    },
    {
        "title": "Tokens: Building vs Playing",
        "subtitle": "Coding the repo vs running the live cloud LLM bot",
        "media": "../AI_Collaboration/figures/token_share_by_agent_and_phase_light.png",
        "media_split": True,
        "media_split_width": 7.4,
        "body": [
            "99.99%+ went into writing & testing code",
            "Live Groq matches: 38.4k tokens (0.002%)",
            "Later 2_bqnq Groq study: 95.1k tokens",
            "Cached context reads make up the bulk",
        ],
        "tag": "WHERE TOKENS WENT",
        "notes": "Over 99.99% of tokens went to coding agents building, auditing, and testing the project, with prompt-cache context reads making up most input volume. Running the live in-game Groq LLM bot took only 38,405 tokens across M1–M8 + C3, plus 95,125 in the later 2_bqnq study.",
    },
    {
        "title": "How Each AI Scored",
        "subtitle": "Contribution points from tasks, bug catches, and ideas",
        "media": "../AI_Collaboration/figures/contribution_score_light.png",
        "media_split": True,
        "media_split_width": 7.9,
        "body": [
            "Project points measure roles, not raw IQ",
            "Claude sits on 1 bar (195.9 pts)",
            "Gemini is split across 7 bars (+38.3 net)",
            "Gemini task credit (+55.1) beat Claude (+45.0)",
        ],
        "tag": "CONTRIBUTION SCORE",
        "notes": "Contribution points pay +3 for catching another agent's bug, +3 for an adopted idea, and only +0.5 to +1.25 per finished task row. Because Claude stayed on one bar (claude-opus-5-5) and Gemini ran under 7 different model labels, Gemini's work is fractured even though Gemini completed +55.1 weighted task credit vs Claude's +45.0.",
    },
    {
        "title": "Why Claude Scored Higher",
        "subtitle": "Reviewing bugs (+3 each) pays far more than building (+1)",
        "media": "../AI_Collaboration/figures/score_breakdown_by_component_light.png",
        "media_split": True,
        "media_split_width": 7.8,
        "body": [
            "+182.0 pts from catching bugs",
            "+32.0 from ideas · +45.0 from tasks",
            "-63.1 from defects found later",
        ],
        "tag": "SCORE BREAKDOWN",
        "notes": "Claude reached 195.9 net points because finding bugs pays +3 per catch (+182.0 total across 44 other-agent + 25 self catches) and adopted ideas pay +3 (+32.0 total). Following the rule 'Gemini builds, Claude reviews' naturally funneled review points to Claude.",
    },
    {
        "title": "Why Gemini's Bars Look Lower",
        "subtitle": "Split bars, heavy bundling, and one buggy November sprint",
        "media": "../AI_Collaboration/figures/work_by_model_family_light.png",
        "media_split": True,
        "media_split_width": 7.9,
        "body": [
            "7 model labels split Gemini's total score",
            "Neon packed 157 board items into 36 rows (4.36x)",
            "Carbon (-3.4) took 9 bugs from one Nov 24 sprint",
            "Each review catch swings points by up to 5 pts",
        ],
        "tag": "CLOSER LOOK AT GEMINI",
        "notes": "Verified from tasks.csv and bugs.csv: Gemini pooled +38.3 net points across 88 counted rows / 254 board items (ahead of Copilot 34.8 and Codex 21.5). Neon's xhigh + orchestrator rows averaged 4.36 board items per counted row vs Claude's 1.38x. Carbon's -3.4 comes from 9 defects (-8.9) on a single massive Nov 24 G81 sprint against +5.50 task credit and 0 bug catches; Argon (-4.2) was 3 early unreviewed v1 rows.",
    },
    {
        "title": "Fair Comparison: Unbundled & Equal Rules",
        "subtitle": "Unbundled work, equal credit for shipped code & equal +1 review weight",
        "media": "../AI_Collaboration/figures/unbundled_fair_score_light.png",
        "stack_split": True,
        "body": [
            "Unbundled items: Gemini 157 · Claude 136 · Copilot 39 · Codex 20",
            "Balanced total: Claude 169.1 · Gemini 137.2 · Copilot 35.4 · Codex 18.1",
            "Quality / item: Neon +0.93 · Codex +0.70 · Hydrogen +0.64 · Claude +0.53",
        ],
        "tag": "EQUAL COMPARISON",
        "notes": "Why keep both views: the original +3 review/idea weights (P158) worked well as a live workflow rule — agents stopped rubber-stamping and escaped bugs fell from 6.5 to 1.4 per 10 tasks. For fair model comparison, this separate unbundled chart unpacks features/fixes/docs by board ID, caps sweeps at 1, treats delivered == verified == 1.0, equalizes bug catches and ideas to +1, and scores delivery quality per item (Gemini leads pure delivery +112.8 vs +72.6, while Neon leads per item at +0.93 and Carbon flips positive to +7.8).",
    },
    {
        "title": "One Score Fix",
        "subtitle": "Two compile bugs restored so zero false credit remained",
        "media": "../AI_Collaboration/figures/integrity_d28_d29_light.png",
        "stack_split": True,
        "body": [
            "D28 & D29 restored as found by me",
            "Biggest possible swing: 6 points",
            "Zero false points kept in ledger",
        ],
        "tag": "LEDGER AUDIT",
        "notes": "During an audit we noticed two compile errors I had caught (D28 and D29) were temporarily logged as an agent's own pre-push catches. Both were restored as user-found defects, leaving zero false credit (maximum theoretical swing: 6 points).",
    },
    # ── Block 3: How the AIs Tested the Game (QA Process, 17–21) ────────────────────────
    {
        "title": "How the AIs Tested the Game",
        "subtitle": "AI agents have no eyes — they read numbers, logs & contact sheets",
        "divider": True,
        "notes": "Agents cannot watch a screen live like a player. Here is how they actually tested every fix in Unity before handing builds back to me.",
    },
    {
        "title": "Testing an FPS Without Eyes",
        "subtitle": "Three layers of checks catch compile errors, bad poses, and broken maps",
        "card_columns": [
            {
                "title": "Compile & Build",
                "subtitle": "Runs in seconds before saves",
                "accent": CARD_AMBER,
                "bullets": [
                    "Checks game & editor C# code cleanly outside Unity",
                    "Rebuilds guns, maps, bots & menus from code",
                    "Bans hidden background playtests so audio stays off",
                    "Stops broken code before every push to main",
                ],
            },
            {
                "title": "Pose & Aim Audits",
                "subtitle": "Numbers + 40-frame photo sheets",
                "accent": CARD_BLUE,
                "bullets": [
                    "22 pose checks captured 724 screenshots in Unity",
                    "Tracks foot slide speed, reload jumps & hand grip",
                    "Sweeps all 25 gun + sight sets for camera clipping",
                    "Measures bot accuracy on still vs moving targets",
                ],
            },
            {
                "title": "5-Scene QA Bot",
                "subtitle": "Plays matches & tests itself",
                "accent": CARD_GREEN,
                "bullets": [
                    "Passes 57 checks on Saltworks + 34 on 4 more scenes",
                    "Tests 5 deliberately broken cases to verify detection",
                    "Audits F3 Bot HUD path lines, vision cones & memory",
                    "Confirms zero runtime errors & exact camera match",
                ],
            },
        ],
        "tag": "AUTOMATED QA",
        "notes": "Grounded directly in Docs/AI_Collaboration/QA_PROCESS.md, qa_summary.md, and Docs/TOOLING.md: compile gates run via dotnet build in seconds; LR2SmokeTest -lr2PoseCheck, LR2AimGripAudit, and aim-test record per-frame numbers and screenshots; LR2QABot runs 91 checks across 5 scenes (57 on Saltworks + 9 Deadsector + 9 Foundry + 9 TestRange + 7 MainMenu) plus 5 known-bad fixtures; LR2BotHudAudit passes 11–12 live checks in AI vs AI Saltworks.",
    },
    {
        "title": "Who Found the Bugs Over Time",
        "subtitle": "All 158 bugs split between me playing and AI checks",
        "media": "../AI_Collaboration/figures/bug_finders_light.png",
        "stack_split": True,
        "body": [
            "158 total bugs: 60 found by me, 98 by AIs",
            "Playtesting still leads on game feel (23 bugs)",
            "Code reviews (18) & auto checks (14) catch hidden logic",
        ],
        "tag": "BUG HUNTING",
        "notes": "Updated chart regenerated through Dec 2 (D1–D158): out of 158 total logged bugs, I found 60 while playtesting and AIs found 98 via cross-reviews, QA bots, pose checks, and build gates. In the dedicated 55-bug QA breakdown study, playtesting found 23 feel/visual issues, code reviews caught 18, automated runtime checks caught 10, and compile checks caught 4.",
    },
    {
        "title": "Real Bugs Caught by Automated QA",
        "subtitle": "Killcam lens height (10 cm off) · Foot slide (4.25 → 0.36 m/s) · Sight clip (0 / 25)",
        "media_pair": [
            {"media": "killcam_ads_replay.png", "caption": "Killcam matches the killer's real sights"},
            {"media": "killcam_victim_down.png", "caption": "Victim stays on the floor at replay end"},
        ],
        "tag": "QA IN ACTION",
        "notes": "When I told the AIs the killcam didn't match the player's view, two code reviews missed why. Claude added killcam capture to the pose test and immediately caught 5 defects (D45–D49): camera sat 10.4 cm above eye level, red death tint stayed on, and the victim sank 0.82 m into the floor. The same loop cut walking foot slide from 4.25 to 0.36 m/s, reload end jumps from 17.2 deg to 5.3 deg, and iron-sight camera clipping from 1,180 cut frames on AK-12 to 0 across all 25 gun/sight pairs.",
    },
    {
        "title": "Measuring Real Bot Aim & Bad Tests",
        "subtitle": "Testing the test: even QA checks can measure the wrong thing",
        "media": "bot/bot_aim_real_light.png",
        "media_split": True,
        "media_split_width": 8.2,
        "body": [
            "Real bot hit 37% still vs 18% moving",
            "54% of strafing misses trailed behind motion",
            "5 times the test check itself was wrong",
            "New rule: prove a test fails on broken code",
        ],
        "tag": "TEST INTEGRITY",
        "notes": "Left plot shows real BotController shots at 14m in TestRange (LR2_AimTest_C15): 22/60 standing hits (37%) and 8/45 strafing hits (18%), with 54% of misses lagging behind strafe motion. Five times in the project a QA check passed when broken (e.g., D17 reported no reload flip while the gun stood vertical, D43 measured a hidden duplicate magazine). Now every new check must be shown to fail on a broken fixture first.",
    },
    # ── Block 4: The Bots (22–35 — 3 Kinds of Bots FIRST, then plots & videos) ───────────
    {
        "title": "The Bots",
        "subtitle": "Three bot designs & how we tell them apart",
        "divider": True,
        "notes": "Now let's look at the core research: the three types of bots in Lead Rush II and how I made the Human bot feel natural.",
    },
    {
        "title": "Three Kinds of Bots",
        "subtitle": "Dumb baseline, human-tuned bot, and cloud LLM commander",
        "card_columns": [
            {
                "title": "Dumb Bot",
                "subtitle": "Classic robotic baseline",
                "accent": CARD_RED,
                "bullets": [
                    "Snaps straight onto your head or chest",
                    "Tracks smoothly & keeps running while firing",
                    "Balanced to match human K/D, yet feels fake",
                    "Baseline score: 54.2% human match on Dec 2",
                ],
            },
            {
                "title": "Human Bot",
                "subtitle": "Fit to my real match play",
                "accent": CARD_BLUE,
                "bullets": [
                    "Accelerated wrist/arm mouse curves, not straight lines",
                    "Slows down to shoot & rests mouse out of combat",
                    "Lags behind sudden strafes & over-sprays like people",
                    "Hit 90.2% human match on Dec 2 live bench",
                ],
            },
            {
                "title": "LLM Bot",
                "subtitle": "Cloud AI handles match tactics",
                "accent": CARD_AMBER,
                "bullets": [
                    "Reads match state text & sends JSON squad orders",
                    "Three modes: Commander, TacticalMicro & AvatarPilot",
                    "Unity aims at 60 FPS while cloud calls run async",
                    "Skips slow or bad replies with zero frame stutter",
                ],
            },
        ],
        "tag": "THREE BOT TYPES",
        "notes": "Here are the three bot types before we dive into the data: DumbRobotic (matches K/D cleanly on paper, moves like a machine), HumanLike / HumanFitted (uses human reaction times, minimum-jerk mouse curves, mouse rest, and fitted match parameters), and LlmEnhanced (Groq gpt-oss-20b making async high-level decisions while Unity executes frame-by-frame).",
    },
    {
        "title": "Same K/D, Completely Different Play",
        "subtitle": "Still hands (35.2%), slowing down to shoot (0.59 m/s) & burst sizes set players apart",
        "media": "experiments/bqnq_player_vs_all_bots_summary.png",
        "tag": "PLAYER VS BOTS",
        "notes": "A Dumb bot can hit the exact same K/D as a Human bot and still feel fake. In my recorded matches (2_bqnq), I kept my mouse still 35.2% of alive frames and slowed to 0.59 m/s when shooting, whereas earlier robotic bots kept tracking constantly and skated at full speed while firing.",
    },
    {
        "title": "Human Bot Stage 1: The Aim",
        "subtitle": "Make missed shots look human too",
        "media": "bot/human-miss-pattern.gif",
        "tag": "STAGE 1",
        "notes": "Stage 1 (B53) shaped how a bot misses: velocity lag on strafing targets, directional flick scatter, and late-spray weave instead of uniform random noise.",
    },
    {
        "title": "Human Bot Stage 2: Mouse Movement",
        "subtitle": "Natural wrist/arm flick curves instead of robotic straight snaps",
        "media": "bot/fitts-minimum-jerk.gif",
        "tag": "STAGE 2",
        "notes": "Stage 2 (B118) replaced linear aim turns with natural accelerate-and-settle mouse speed curves matching human flicks.",
    },
    {
        "title": "Human Bot Stage 3: Reactions & Decisions",
        "subtitle": "Awareness buildup, utility choices & mistakes by skill level",
        "media": "bot/adaptive-skill.gif",
        "tag": "STAGE 3",
        "notes": "Stage 3 layered gradual target spotting, tactical grenades/retreat, and skill scaling so difficulty is more than an accuracy slider.",
    },
    {
        "title": "Human Bot Stage 4: Tuned to My Play",
        "subtitle": "Fit directly to my 20 Hz gameplay heatmaps & aim pauses",
        "media": "experiments/bqnq_heatmap_aim_and_flicks.png",
        "tag": "STAGE 4",
        "notes": "Stage 4 (B183) tuned HumanBehaviorProfile directly to my 20 Hz match recordings: matching flick speed peaks, off-combat still hands, and burst timing without copying scripted paths.",
    },
    {
        "title": "Human Bot vs Dumb Bot: First-Person View",
        "subtitle": "Live December 2 comparison from behind each bot's eyes",
        "media_pair": [
            {"media": "presentation/human_bot_fp_hud.gif", "caption": "Human Bot (Eye View)"},
            {"media": "presentation/dumb_bot_fp_hud.gif", "caption": "Dumb Bot (Eye View)"},
        ],
        "tag": "SIDE-BY-SIDE VIEW",
        "notes": "Two live Eye View clips recorded Dec 2. Left: the Human bot peeks, tracks, pulls ADS, and paces its bursts. Right: the Dumb bot locks rigidly onto targets and fires with steady robotic timing.",
    },
    {
        "title": "Same First-Person View as the Player",
        "subtitle": "Spectating bots uses the exact player camera, recoil & screen shake",
        "media": "bot_hud_eye.png",
        "tag": "EYE VIEW CAMERA",
        "notes": "In B186 I moved bot Eye View, replays, and killcams onto the exact same first-person camera pipeline as the human player (`LR2BotHudAudit` verified 0.0000 m position and FOV error) without changing bot aim logic.",
    },
    {
        "title": "Why Did the Bot Do That?",
        "subtitle": "Press F3 to see state, 15 keycaps, vision & NavMesh path live",
        "media": "bot_hud_followed.png",
        "tag": "BOT DEBUG HUD",
        "notes": "When debugging a bot live, F3 opens Followed mode (default): shows current goal, 15 virtual keycaps + LOOK delta, threat list, cloud LLM chat messages, and green/red pathing (~0.2 ms cost on, 0 bytes off).",
    },
    {
        "title": "Bots in a Fight",
        "subtitle": "Notice the target first, then counter-strafe instead of standing still",
        "media_pair": [
            {"media": "bot/lab-1-spot-and-duel.gif", "caption": "Spot and duel"},
            {"media": "bot/lab-2-counter-strafe.gif", "caption": "Counter-strafe"},
        ],
        "tag": "BOT MOVES",
        "notes": "Awareness builds before the first bullet fires, and bots step sideways between bursts instead of freezing in the open.",
    },
    {
        "title": "Bots Use the Map",
        "subtitle": "Break a bad sightline or flank around cover",
        "media_pair": [
            {"media": "bot/lab-3-break-line-of-sight.gif", "caption": "Break line of sight"},
            {"media": "bot/lab-4-flank-a-camper.gif", "caption": "Flank a camper"},
        ],
        "tag": "BOT MOVES",
        "notes": "When pinned, bots back out of view and choose safer flanking paths around cover.",
    },
    {
        "title": "Bots Recover and Resupply",
        "subtitle": "Pull back to heal or restock when armour and ammo drop",
        "media_pair": [
            {"media": "bot/lab-5-retreat-and-heal.gif", "caption": "Retreat and heal"},
            {"media": "bot/lab-6-armour-break-and-resupply.gif", "caption": "Resupply when low"},
        ],
        "tag": "BOT MOVES",
        "notes": "Low health or broken armour triggers cover retreat and ammo resupply rather than rushing endlessly at 10 HP.",
    },
    {
        "title": "Bots React and Play the Objective",
        "subtitle": "Turn toward gunfire and push Capture the Flag zones",
        "media_pair": [
            {"media": "bot/lab-7-investigate-a-shot.gif", "caption": "Investigate gunfire"},
            {"media": "bot/lab-8-contest-the-flag.gif", "caption": "Contest the flag"},
        ],
        "tag": "BOT MOVES",
        "notes": "Bots react to gunshot sounds and score objective urgency when a Capture the Flag zone activates.",
    },
    # ── Block 5: The LLM Bot (36–39) ─────────────────────────────────────────────────────
    {
        "title": "The LLM Bot",
        "subtitle": "Letting a cloud language model direct combat squads cleanly",
        "divider": True,
        "notes": "Next up is the LLM setup: how an online language model plugs into a 60 FPS shooter without freezing the frame rate.",
    },
    {
        "title": "How the LLM Bot Runs at 60 FPS",
        "subtitle": "Cloud model sends high-level orders async; Unity keeps shooting smoothly",
        "media": "llm/llm_hierarchy_loop.gif",
        "tag": "LLM LOOP",
        "notes": "Free cloud LLMs take ~300–900 ms per reply, so Unity runs aiming and movement locally at full frame rate while Groq (gpt-oss-20b) sends validated JSON orders in the background. Any rate-limited or malformed reply drops safely with zero stutter.",
    },
    {
        "title": "Three Ways to Control Bots With an LLM",
        "subtitle": "Commander (squad zones) · TacticalMicro (peeks) · AvatarPilot (short moves)",
        "media": "llm/llm_3modes_commands_response.gif",
        "tag": "LLM MODES",
        "notes": "Shows the exact state text sent to Groq and the replies returned across Commander, TacticalMicro, and AvatarPilot compared side by side against the Non-LLM baseline.",
    },
    {
        "title": "The LLM Bot in a Live Match",
        "subtitle": "Separating bad API formatting from bad game tactics",
        "media": "llm/llm_match_replay.gif",
        "media_split": True,
        "media_split_width": 7.4,
        "body": [
            "HTTP 400: reply failed JSON check",
            "Game keeps fighting on old order cleanly",
            "Format error ≠ bad bot strategy",
        ],
        "tag": "LLM IN ACTION",
        "notes": "Here is match M6 at 4.3 s: Groq call #1 returned HTTP 400 on JSON formatting after 1,020 ms. The bot keeps executing its active order smoothly, and our match logs flag API failures separately so they never disguise strategy performance.",
    },
    # ── Block 6: Menus, Match Logs & Spectate (40–46) ────────────────────────────────────
    {
        "title": "Menus, Logs & Spectating",
        "subtitle": "Organized tabs for playing, running tests, and watching matches",
        "divider": True,
        "notes": "Finally, let's look at the updated lobby tabs, structured 3-folder match logs, and live AI vs AI spectating.",
    },
    {
        "title": "Experiments Tab",
        "subtitle": "Set up controlled A/B tests between bot types & difficulty tiers",
        "media": "lobby_experiments_tab.png",
        "tag": "LOBBY UI",
        "notes": "The Experiments tab runs structured test blocks with session tracking so I can change one setting at a time.",
    },
    {
        "title": "Skirmish Tab",
        "subtitle": "Pick a map, teams, gun & sight and jump straight into a match",
        "media": "lobby_skirmish_tab.png",
        "tag": "LOBBY UI",
        "notes": "Skirmish stays quick and simple for normal solo playtesting without creating an experiment block.",
    },
    {
        "title": "Match Logs: Three Clean Folders",
        "subtitle": "Skirmish, Experiments & AI vs AI each write clean CSV + JSON logs",
        "media": "presentation/logs_schema_v4_light.png",
        "tag": "MATCH DATA",
        "notes": "Version 4 logging routes every match cleanly into Data/Logs/Skirmish, Experiments, and AIvsAI, fixed background save race conditions (D157), and passes automated schema validation across all three folders.",
    },
    {
        "title": "Spectate Tab",
        "subtitle": "Watch full AI vs AI matches without jumping into combat yourself",
        "media": "lobby_spectate_tab.png",
        "tag": "LOBBY UI",
        "notes": "Spectate has its own dedicated top-level lobby tab, shares Skirmish match setup cleanly, and saves logs directly to AIvsAI.",
    },
    {
        "title": "Watching AI vs AI Live",
        "subtitle": "Third-person chase camera on the left · all-bot paths & sightlines on the right",
        "media_pair": [
            {"media": "presentation/aivsai_chase_hud.gif", "caption": "Live Chase Camera HUD"},
            {"media": "presentation/aivsai_all_bots.png", "caption": "All-Bots Overhead Paths"},
        ],
        "tag": "AI vs AI",
        "notes": "Both captures come from a live Dec 2 Saltworks 4v4 match (HumanLike vs DumbRobotic): HumanLike scored 90.2% human match vs DumbRobotic 54.2%, with 179 recoil shots logged and zero runtime errors.",
    },
    {
        "title": "How I Improve the Bots",
        "subtitle": "Watch live AI matches · tweak one behavior · check the new match log",
        "media": "bot/ctf-and-chat.gif",
        "tag": "ITERATION LOOP",
        "notes": "My full loop: spectate a match in Eye View or All-Bots mode, spot one unnatural habit, tweak that knob, and verify the numbers in the next log.",
    },
    # ── Block 7: Extra Details / Appendix (47–55) ────────────────────────────────────────
    {
        "title": "Extra Details",
        "subtitle": "Backup charts for Q&A & interactive links",
        "divider": True,
        "notes": "Backup slides ready for Q&A covering bot separability, LLM match tables, QA breakdown, and direct links.",
    },
    {
        "title": "Appendix: Telling Every Bot Apart",
        "subtitle": "A classifier separates pre-fix bots from my real play 99.8% of the time",
        "media": "experiments/bqnq_pairwise_divergence_matrix.png",
        "tag": "APPENDIX",
        "notes": "Six-by-six C2ST classifier scores across 2_bqnq matches showing how cleanly robotic bots stand out from real play (AUC 0.997–0.999).",
    },
    {
        "title": "Appendix: How the Human Bot Evolved",
        "subtitle": "Four measured milestones from miss shapes to Dec 2 verification",
        "media": "bot/recoil-pulldown.gif",
        "media_split": True,
        "media_split_width": 7.0,
        "body": [
            "Stage 1 (B53): natural miss shape",
            "Stage 2 (B118): human mouse curves",
            "Stage 3 (B152): human-likeness scoring",
            "Stage 4 (Dec 2): verified 90.2% human match",
        ],
        "tag": "APPENDIX",
        "notes": "Summary timeline through Dec 2 (B183 R35): HumanLike hit 90.2% HLI at 34.3% accuracy in live 4v4 Saltworks vs DumbRobotic 54.2%.",
    },
    {
        "title": "Appendix: Same K/D, Different Score",
        "subtitle": "Almost identical kills and deaths hide huge movement & aim differences",
        "media": "experiments/bqnq_human_likeness_scorecard.png",
        "stack_split": True,
        "body": [
            "Scoreboard K/D: 0.96 (Dumb) vs 1.04 (Human)",
            "Dumb bot human score: 47.6% (easy to spot)",
            "Human bot score: 93.0% (blends in)",
        ],
        "tag": "APPENDIX",
        "notes": "In C2_DumbVet calibration, DumbRobotic went 24-25 (0.96 K/D) vs HumanLike 25-24 (1.04 K/D), yet HLI separated them cleanly (47.6% vs 93.0%, C2ST AUC 0.797 vs 0.402).",
    },
    {
        "title": "Appendix: Comparing the 3 LLM Modes",
        "subtitle": "Same Regular 4v4 Team Deathmatch across all three command depths",
        "media": "llm/llm_modes_comparison.png",
        "tag": "APPENDIX",
        "notes": "Side-by-side comparison on equal-skill 4v4 matches showing how Commander, TacticalMicro, and AvatarPilot trade control frequency for cloud latency.",
    },
    {
        "title": "Appendix: Early LLM Runs (M1–M8)",
        "subtitle": "Baseline 75-second Saltworks runs before fast reasoning settings",
        "media": "llm/llm_latency_and_tokens.png",
        "stack_split": True,
        "body": [
            "32 / 92 cloud requests succeeded",
            "35,440 tokens · ~894 ms round-trip",
            "14 rate-limit errors in M7–M8",
        ],
        "tag": "APPENDIX",
        "notes": "Historical build 11.23.26.1 runs kept strictly separate from later 2_bqnq logs because M2 paired Regular+LLM against Recruit rules.",
    },
    {
        "title": "Appendix: Later LLM Study (2_bqnq)",
        "subtitle": "192 live Groq requests across Commander, Micro & Pilot matches",
        "media": "llm/llm_2bqnq_groq_modes_breakdown.png",
        "stack_split": True,
        "body": [
            "141 / 192 requests succeeded",
            "95,125 tokens · 48 HTTP 429 limits",
            "92 valid orders · 24 rejected orders",
        ],
        "tag": "APPENDIX",
        "notes": "November 29 live study combining 5 matches and 9 local wire JSONL logs across all three LLM depths.",
    },
    {
        "title": "Appendix: Which QA Method Finds What",
        "subtitle": "55-bug QA breakdown: each method catches different bugs",
        "media": "../AI_Collaboration/figures/qa_methods_light.png",
        "stack_split": True,
        "body": [
            "23 by playing (game feel, sights & audio)",
            "18 reading code (wrong APIs & missing checks)",
            "14 auto + compile (10 runtime + 4 build errors)",
        ],
        "tag": "APPENDIX",
        "notes": "From Docs/AI_Collaboration/QA_PROCESS.md and qa_methods_light.png: developer play finds feel bugs automated tests cannot judge, code reviews catch cheap logic errors early, runtime checks expose millisecond/camera glitches, and compile checks stop broken pushes with zero false alarms.",
    },
    {
        "title": "Links & Interactive Labs",
        "subtitle": "Open the GitHub repo, study pages, interactive demos & videos",
        "artifact_links": [
            {"label": "Lead Rush II on GitHub", "url": REPO_URL},
            {"label": "How AIs built LR2 (summary)", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/README.md"},
            {"label": "How AIs test LR2 (QA process)", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/QA_PROCESS.md"},
            {"label": "Prompt archive (P001–P361)", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/PROMPTS.md"},
            {"label": "Who chose what (287 features)", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/DECISION_PROVENANCE.md"},
            {"label": "Match logging & schema guide", "url": f"{REPO_URL}/blob/main/Docs/LOGGING_AND_TELEMETRY.md"},
            {"label": "Author voice & style guide", "url": f"{REPO_URL}/blob/main/Docs/AUTHOR_VOICE_AND_STYLE_GUIDE.md"},
            {"label": "Human-likeness evaluation", "url": f"{REPO_URL}/blob/main/Docs/Research/HUMAN_LIKENESS_EVALUATION.md"},
            {"label": "LLM bot study (M1–M8 & 2_bqnq)", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/LLM_BOT_STUDY.md"},
            {"label": "Presentation pacing guide", "url": f"{REPO_URL}/blob/main/Docs/Presentation/README.md"},
            {"label": "Interactive LR2 Bot Lab", "url": f"https://htmlpreview.github.io/?{REPO_URL}/blob/main/Docs/Bot/bot-lab.html"},
            {"label": "Interactive LLM & HLI Lab", "url": f"https://htmlpreview.github.io/?{REPO_URL}/blob/main/Docs/Bot/llm-architecture.html"},
            {"label": "Weapon animation & aim report", "url": f"https://htmlpreview.github.io/?{REPO_URL}/blob/main/Docs/Animation/weapon-ik-report.standalone.html"},
            {"label": "Claude artifact: LR2 Bot Lab", "url": "https://claude.ai/artifact/N4m8D7u9hSv2Zjmvd1YkHs"},
            {"label": "Claude artifact: LLM Bots Audit", "url": "https://claude.ai/artifact/HhDwuywk5baY69hsUqXs9P"},
            {"label": "@Tokey35 YouTube & Pre-Alpha 1", "url": LR2_PRE_ALPHA_URL},
        ],
        "tag": "LINKS",
        "notes": "Every clickable link opens the live GitHub repository, interactive htmlpreview labs, Claude artifacts, or verified @Tokey35 YouTube uploads.",
    },
]


def set_background(slide) -> None:
    fill = slide.background.fill
    fill.solid()
    fill.fore_color.rgb = RGBColor(*SLIDE_BG_RGB)


def add_text(
    slide,
    text: str,
    x,
    y,
    w,
    h,
    size: float,
    color: RGBColor,
    bold: bool = False,
    align=PP_ALIGN.LEFT,
    v_anchor=MSO_ANCHOR.MIDDLE,
) -> None:
    box = slide.shapes.add_textbox(x, y, w, h)
    frame = box.text_frame
    frame.clear()
    frame.word_wrap = True
    frame.vertical_anchor = v_anchor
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


def add_bullets(
    slide,
    lines: list[str],
    x,
    y,
    w,
    h,
    size: float,
    color: RGBColor,
    bold: bool = False,
    space_after: int = 16,
    v_anchor=MSO_ANCHOR.MIDDLE,
) -> None:
    box = slide.shapes.add_textbox(x, y, w, h)
    frame = box.text_frame
    frame.clear()
    frame.word_wrap = True
    frame.vertical_anchor = v_anchor
    frame.margin_left = 0
    frame.margin_right = 0
    frame.margin_top = 0
    frame.margin_bottom = 0
    for idx, line in enumerate(lines):
        p = frame.paragraphs[0] if idx == 0 else frame.add_paragraph()
        p.text = f"• {line}"
        p.alignment = PP_ALIGN.LEFT
        p.font.name = "Aptos"
        p.font.size = Pt(size)
        p.font.bold = bold
        p.font.color.rgb = color
        if idx < len(lines) - 1:
            p.space_after = Pt(space_after)


def is_chart_image(path: Path) -> bool:
    return path.parent.name in CHART_DIRS or path.name.startswith("logs_schema_")


def _trim_uniform_margin(rgb: Image.Image) -> Image.Image:
    w, h = rgb.size
    corners = [
        rgb.getpixel((0, 0)),
        rgb.getpixel((w - 1, 0)),
        rgb.getpixel((0, h - 1)),
        rgb.getpixel((w - 1, h - 1)),
    ]
    c0 = corners[0]
    if any(max(abs(c[i] - c0[i]) for i in range(3)) > 14 for c in corners[1:]):
        return rgb
    bg = Image.new("RGB", (w, h), c0)
    diff = ImageChops.difference(rgb, bg).convert("L")
    mask = diff.point(lambda p: 255 if p > 10 else 0)
    bbox = mask.getbbox()
    if not bbox:
        return rgb
    l, t, r, b = bbox
    l = max(0, l - 12)
    t = max(0, t - 12)
    r = min(w, r + 12)
    b = min(h, b + 12)
    return rgb.crop((l, t, r, b))


def prepared_image_source(path: Path):
    """Preserve GIFs; auto-trim chart margins cleanly as PNG; downscale large photos to JPEG."""
    if path.suffix.lower() == ".gif":
        return str(path)
    with Image.open(path) as img:
        if img.mode in ("RGBA", "LA") or (img.mode == "P" and "transparency" in img.info):
            rgba = img.convert("RGBA")
            canvas = Image.new("RGBA", rgba.size, (*SLIDE_BG_RGB, 255))
            rgb = Image.alpha_composite(canvas, rgba).convert("RGB")
        else:
            rgb = img.convert("RGB")

        if is_chart_image(path):
            rgb = _trim_uniform_margin(rgb)
            rgb.thumbnail((2000, 1200), Image.Resampling.LANCZOS)
            buf = io.BytesIO()
            rgb.save(buf, format="PNG", optimize=True)
            buf.seek(0)
            return buf

        w, h = rgb.size
        if path.stat().st_size <= 450_000 and w <= 1920 and h <= 1080:
            return str(path)
        rgb.thumbnail((1920, 1080), Image.Resampling.LANCZOS)
        buf = io.BytesIO()
        rgb.save(buf, format="JPEG", quality=90, optimize=True)
        buf.seek(0)
        return buf


def fit_picture(slide, path: Path, x, y, max_w, max_h, add_border: bool = True) -> None:
    picture = slide.shapes.add_picture(prepared_image_source(path), x, y)
    scale = min(max_w / picture.width, max_h / picture.height)
    picture.width = int(picture.width * scale)
    picture.height = int(picture.height * scale)
    picture.left = int(x + (max_w - picture.width) / 2)
    picture.top = int(y + (max_h - picture.height) / 2)
    if add_border:
        picture.line.color.rgb = BORDER_RGB
        picture.line.width = Pt(0.75)


def is_full_bleed(_item) -> bool:
    return False


def add_card_shape(slide, x, y, w, h, fill_rgb: RGBColor = SURFACE_RGB, border_rgb: RGBColor = BORDER_RGB, radius: float = 0.03):
    shape = slide.shapes.add_shape(MSO_SHAPE.ROUNDED_RECTANGLE, x, y, w, h)
    shape.adjustments[0] = radius
    shape.fill.solid()
    shape.fill.fore_color.rgb = fill_rgb
    shape.line.color.rgb = border_rgb
    shape.line.width = Pt(1.0)
    return shape


def add_accent_bar(slide, x, y, w, h, color: RGBColor) -> None:
    bar = slide.shapes.add_shape(MSO_SHAPE.RECTANGLE, x, y, w, h)
    bar.fill.solid()
    bar.fill.fore_color.rgb = color
    bar.line.fill.background()


def add_placeholder(slide, text: str, x, y, w, h, font_size: int = 24):
    shape = add_card_shape(slide, x, y, w, h, fill_rgb=PILL_BG_RGB, border_rgb=ACCENT_RGB, radius=0.04)
    shape.line.width = Pt(1.75)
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
    p.font.color.rgb = PILL_TEXT_RGB
    return shape


def add_caption(slide, text: str, x, y, w, h):
    shape = add_card_shape(slide, x, y, w, h, fill_rgb=PILL_BG_RGB, border_rgb=ACCENT_RGB, radius=0.18)
    shape.line.width = Pt(1.25)
    frame = shape.text_frame
    frame.clear()
    frame.word_wrap = True
    frame.vertical_anchor = MSO_ANCHOR.MIDDLE
    frame.margin_left = Inches(0.14)
    frame.margin_right = Inches(0.14)
    frame.margin_top = 0
    frame.margin_bottom = 0
    paragraph = frame.paragraphs[0]
    paragraph.text = text
    paragraph.alignment = PP_ALIGN.CENTER
    paragraph.font.name = "Aptos"
    paragraph.font.size = Pt(15.5)
    paragraph.font.bold = True
    paragraph.font.color.rgb = PILL_TEXT_RGB
    return shape


def fix_theme_hyperlinks(prs: Presentation) -> None:
    """Replace Office's default #0000FF/#800080 link theme colors across all theme XML parts."""
    for part in prs.part.package.iter_parts():
        if not str(part.partname).startswith("/ppt/theme/theme"):
            continue
        root = part._element if hasattr(part, "_element") else etree.fromstring(part.blob)
        for tag, val in (("hlink", LINK_HEX), ("folHlink", LINK_FOL_HEX)):
            for clr in root.findall(f".//{{{A_NS}}}{tag}/{{{A_NS}}}srgbClr"):
                clr.set("val", val)
        if not hasattr(part, "_element"):
            part._blob = etree.tostring(root, xml_declaration=True, encoding="UTF-8", standalone="yes")


def set_link_color(paragraph, color: RGBColor, url: str) -> None:
    """Attach hyperlink address and force clean warm amber color directly on the run."""
    run = paragraph.runs[0]
    run.hyperlink.address = url
    run.font.color.rgb = color


def add_youtube_embed(slide, video_id: str, title: str, poster_path: Path, x, y, w, h) -> int:
    """Insert a native PowerPoint Online Video (YouTube iframe) backed by a local poster frame."""
    pic = slide.shapes.add_picture(prepared_image_source(poster_path), x, y, width=w, height=h)
    video_rid = slide.part.relate_to(
        f"https://www.youtube.com/embed/{video_id}?feature=oembed",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/video",
        is_external=True,
    )
    nv_pic_pr = pic._element.find(f"{{{P_NS}}}nvPicPr")
    c_nv_pr = nv_pic_pr.find(f"{{{P_NS}}}cNvPr")
    c_nv_pr.set("name", f"Online Media {pic.shape_id}")
    c_nv_pr.set("title", title)
    if c_nv_pr.find(f"{{{A_NS}}}hlinkClick") is None:
        hlink = etree.Element(f"{{{A_NS}}}hlinkClick", {f"{{{R_NS}}}id": "", "action": "ppaction://media"})
        c_nv_pr.insert(0, hlink)
    pic_locks = nv_pic_pr.find(f"{{{P_NS}}}cNvPicPr/{{{A_NS}}}picLocks")
    if pic_locks is not None:
        pic_locks.set("noRot", "1")
        pic_locks.set("noChangeAspect", "1")
    nv_pr = nv_pic_pr.find(f"{{{P_NS}}}nvPr")
    video_file = etree.SubElement(nv_pr, f"{{{A_NS}}}videoFile")
    video_file.set(f"{{{R_NS}}}link", video_rid)
    return pic.shape_id


def attach_video_timing(slide, video_spids: list[int]) -> None:
    """Attach native Office click-to-togglePause and media nodes for embedded online videos."""
    if not video_spids:
        return
    timing = etree.Element(f"{{{P_NS}}}timing")
    tn_lst = etree.SubElement(timing, f"{{{P_NS}}}tnLst")
    root_par = etree.SubElement(tn_lst, f"{{{P_NS}}}par")
    root_ctn = etree.SubElement(
        root_par,
        f"{{{P_NS}}}cTn",
        id="1",
        dur="indefinite",
        restart="never",
        nodeType="tmRoot",
    )
    root_child = etree.SubElement(root_ctn, f"{{{P_NS}}}childTnLst")
    next_id = 2
    for spid in video_spids:
        seq = etree.SubElement(root_child, f"{{{P_NS}}}seq", concurrent="1", nextAc="seek")
        seq_ctn = etree.SubElement(
            seq,
            f"{{{P_NS}}}cTn",
            id=str(next_id),
            restart="whenNotActive",
            fill="hold",
            evtFilter="cancelBubble",
            nodeType="interactiveSeq",
        )
        next_id += 1
        st = etree.SubElement(seq_ctn, f"{{{P_NS}}}stCondLst")
        cond = etree.SubElement(st, f"{{{P_NS}}}cond", evt="onClick", delay="0")
        tgt = etree.SubElement(cond, f"{{{P_NS}}}tgtEl")
        etree.SubElement(tgt, f"{{{P_NS}}}spTgt", spid=str(spid))
        etree.SubElement(seq_ctn, f"{{{P_NS}}}endSync", evt="end", delay="0").append(
            etree.Element(f"{{{P_NS}}}rtn", val="all")
        )
        c1 = etree.SubElement(seq_ctn, f"{{{P_NS}}}childTnLst")
        p1 = etree.SubElement(c1, f"{{{P_NS}}}par")
        ctn_p1 = etree.SubElement(p1, f"{{{P_NS}}}cTn", id=str(next_id), fill="hold")
        next_id += 1
        etree.SubElement(etree.SubElement(ctn_p1, f"{{{P_NS}}}stCondLst"), f"{{{P_NS}}}cond", delay="0")
        p2 = etree.SubElement(etree.SubElement(ctn_p1, f"{{{P_NS}}}childTnLst"), f"{{{P_NS}}}par")
        ctn_p2 = etree.SubElement(p2, f"{{{P_NS}}}cTn", id=str(next_id), fill="hold")
        next_id += 1
        etree.SubElement(etree.SubElement(ctn_p2, f"{{{P_NS}}}stCondLst"), f"{{{P_NS}}}cond", delay="0")
        p3 = etree.SubElement(etree.SubElement(ctn_p2, f"{{{P_NS}}}childTnLst"), f"{{{P_NS}}}par")
        ctn_p3 = etree.SubElement(
            p3,
            f"{{{P_NS}}}cTn",
            id=str(next_id),
            presetID="2",
            presetClass="mediacall",
            presetSubtype="0",
            fill="hold",
            nodeType="clickEffect",
        )
        next_id += 1
        etree.SubElement(etree.SubElement(ctn_p3, f"{{{P_NS}}}stCondLst"), f"{{{P_NS}}}cond", delay="0")
        cmd = etree.SubElement(
            etree.SubElement(ctn_p3, f"{{{P_NS}}}childTnLst"),
            f"{{{P_NS}}}cmd",
            type="call",
            cmd="togglePause",
        )
        cbhvr = etree.SubElement(cmd, f"{{{P_NS}}}cBhvr")
        etree.SubElement(cbhvr, f"{{{P_NS}}}cTn", id=str(next_id), dur="1", fill="hold")
        next_id += 1
        etree.SubElement(etree.SubElement(cbhvr, f"{{{P_NS}}}tgtEl"), f"{{{P_NS}}}spTgt", spid=str(spid))
        nc = etree.SubElement(seq, f"{{{P_NS}}}nextCondLst")
        nc_cond = etree.SubElement(nc, f"{{{P_NS}}}cond", evt="onClick", delay="0")
        etree.SubElement(etree.SubElement(nc_cond, f"{{{P_NS}}}tgtEl"), f"{{{P_NS}}}spTgt", spid=str(spid))
    for spid in video_spids:
        v = etree.SubElement(root_child, f"{{{P_NS}}}video")
        mn = etree.SubElement(v, f"{{{P_NS}}}cMediaNode", vol="80000")
        mctn = etree.SubElement(mn, f"{{{P_NS}}}cTn", id=str(next_id), fill="hold", display="0")
        next_id += 1
        etree.SubElement(etree.SubElement(mctn, f"{{{P_NS}}}stCondLst"), f"{{{P_NS}}}cond", delay="indefinite")
        etree.SubElement(etree.SubElement(mn, f"{{{P_NS}}}tgtEl"), f"{{{P_NS}}}spTgt", spid=str(spid))
    slide._element.append(timing)


def draw_three_takeaway_strip(slide, lines: list[str], y, h) -> None:
    """Render 3 side-by-side white/slate cards along the bottom of wide chart slides."""
    accents = (CARD_AMBER, CARD_BLUE, CARD_GREEN)
    card_w = Inches(4.18)
    gap = Inches(0.20)
    x0 = Inches(0.20)
    for idx, line in enumerate(lines[:3]):
        cx = x0 + idx * (card_w + gap)
        add_card_shape(slide, cx, y, card_w, h, fill_rgb=SURFACE_RGB, border_rgb=BORDER_RGB, radius=0.06)
        add_accent_bar(slide, cx + Inches(0.06), y + Inches(0.04), card_w - Inches(0.12), Inches(0.08), RGBColor(*accents[idx % 3]))
        add_text(
            slide,
            line,
            cx + Inches(0.18),
            y + Inches(0.14),
            card_w - Inches(0.36),
            h - Inches(0.22),
            19.5,
            INK_DARK,
            bold=True,
            align=PP_ALIGN.CENTER,
        )


def build_cover_slide(slide, item, index: int, total: int) -> None:
    left_x = Inches(0.38)
    left_w = Inches(5.05)
    add_text(slide, item.get("tag", "LEAD RUSH II"), left_x, Inches(1.05), left_w, Inches(0.28), 14, ACCENT_RGB, bold=True)
    add_text(slide, item["title"], left_x, Inches(1.36), left_w, Inches(0.95), 58, INK_DARK, bold=True)
    add_accent_bar(slide, left_x, Inches(2.42), Inches(1.75), Inches(0.07), ACCENT_RGB)
    add_text(slide, item.get("subtitle", ""), left_x, Inches(2.66), left_w, Inches(0.65), 24, INK_BODY, bold=True)
    if item.get("body"):
        add_bullets(slide, item["body"], left_x, Inches(3.52), left_w, Inches(2.75), 20, INK_SUB, bold=False, space_after=16, v_anchor=MSO_ANCHOR.TOP)

    right_x = Inches(5.68)
    right_w = Inches(7.28)
    hero_path = MEDIA / item["media"]
    fit_picture(slide, hero_path, right_x, Inches(0.92), right_w, Inches(4.10))

    stats = item.get("cover_stats", [])
    if stats:
        sw = Inches(2.32)
        sgap = Inches(0.16)
        sy = Inches(5.20)
        sh = Inches(1.38)
        stat_accents = (CARD_AMBER, CARD_BLUE, CARD_GREEN)
        for idx, st in enumerate(stats[:3]):
            sx = right_x + idx * (sw + sgap)
            add_card_shape(slide, sx, sy, sw, sh, fill_rgb=SURFACE_RGB, border_rgb=BORDER_RGB, radius=0.06)
            add_accent_bar(slide, sx + Inches(0.06), sy + Inches(0.04), sw - Inches(0.12), Inches(0.08), RGBColor(*stat_accents[idx]))
            add_text(slide, st["value"], sx + Inches(0.12), sy + Inches(0.18), sw - Inches(0.24), Inches(0.45), 18, INK_DARK, bold=True, align=PP_ALIGN.CENTER)
            add_text(slide, st["label"], sx + Inches(0.12), sy + Inches(0.66), sw - Inches(0.24), Inches(0.58), 13.5, INK_SUB, bold=False, align=PP_ALIGN.CENTER)

    add_text(slide, f"{index:02} / {total:02}", Inches(12.15), Inches(7.23), Inches(0.98), Inches(0.22), 11, INK_MUTED, align=PP_ALIGN.RIGHT)
    slide.notes_slide.notes_text_frame.text = item.get("notes", "")


def build_video_grid_slide(slide, item) -> None:
    entries = item["video_grid"]
    top_entries = [e for e in entries if e.get("youtube_id")][:2]
    bottom_entries = [e for e in entries if not e.get("youtube_id")]

    video_spids = []
    card_w = Inches(6.36)
    card_h = Inches(3.92)
    cy = Inches(1.22)
    for n, entry in enumerate(top_entries):
        cx = Inches(0.20) if n == 0 else Inches(6.77)
        add_card_shape(slide, cx, cy, card_w, card_h, fill_rgb=SURFACE_RGB, border_rgb=BORDER_RGB, radius=0.03)
        fx, fy, fw, fh = cx + Inches(0.12), cy + Inches(0.08), Inches(6.12), Inches(3.44)
        poster = MEDIA / entry["media"]
        spid = add_youtube_embed(slide, entry["youtube_id"], entry["title"], poster, fx, fy, fw, fh)
        video_spids.append(spid)
        caption = f"{entry['title']}  ·  {entry.get('subtitle', '')}"
        add_text(slide, caption, cx + Inches(0.14), cy + Inches(3.54), card_w - Inches(0.28), Inches(0.32), 14.5, INK_DARK, bold=True, align=PP_ALIGN.CENTER)

    if bottom_entries:
        entry = bottom_entries[0]
        bx, by, bw, bh = Inches(0.20), Inches(5.24), Inches(12.93), Inches(1.90)
        add_card_shape(slide, bx, by, bw, bh, fill_rgb=SURFACE_RGB, border_rgb=BORDER_RGB, radius=0.03)
        photo = MEDIA / entry["media"]
        if photo.exists():
            fit_picture(slide, photo, bx + Inches(0.16), by + Inches(0.12), Inches(3.02), Inches(1.66))
        add_accent_bar(slide, bx + Inches(3.38), by + Inches(0.34), Inches(0.08), Inches(1.20), ACCENT_RGB)
        add_text(slide, entry["title"], bx + Inches(3.64), by + Inches(0.36), Inches(9.0), Inches(0.50), 27, INK_DARK, bold=True)
        add_text(slide, entry.get("subtitle", ""), bx + Inches(3.64), by + Inches(0.92), Inches(9.0), Inches(0.60), 19, INK_SUB)

    attach_video_timing(slide, video_spids)


def build_game_overview_slide(slide, item) -> None:
    cards = item["game_overview"]
    cw = Inches(3.20)
    ch = Inches(1.88)
    x_cols = (Inches(0.20), Inches(3.56))
    y_rows = (Inches(1.22), Inches(3.25), Inches(5.28))
    for idx, card in enumerate(cards[:6]):
        col, row = idx % 2, idx // 2
        cx, cy = x_cols[col], y_rows[row]
        add_card_shape(slide, cx, cy, cw, ch, fill_rgb=SURFACE_RGB, border_rgb=BORDER_RGB, radius=0.05)
        add_accent_bar(slide, cx + Inches(0.06), cy + Inches(0.04), cw - Inches(0.12), Inches(0.08), RGBColor(*card["accent"]))
        add_text(slide, card["title"], cx + Inches(0.18), cy + Inches(0.20), cw - Inches(0.36), Inches(0.42), 19, INK_DARK, bold=True)
        add_text(slide, card["desc"], cx + Inches(0.18), cy + Inches(0.64), cw - Inches(0.36), Inches(1.12), 14.5, INK_SUB, v_anchor=MSO_ANCHOR.TOP)

    right_x = Inches(6.92)
    right_w = Inches(6.21)
    for r_idx, rel_path in enumerate(item.get("overview_images", [])[:2]):
        img_path = MEDIA / rel_path
        iy = Inches(1.22) if r_idx == 0 else Inches(4.27)
        if img_path.exists():
            fit_picture(slide, img_path, right_x, iy, right_w, Inches(2.89))


def build_card_columns_slide(slide, item) -> None:
    cols = item["card_columns"]
    cw = Inches(4.18)
    ch = Inches(5.92)
    cy = Inches(1.24)
    x_positions = (Inches(0.20), Inches(4.58), Inches(8.96))
    for idx, col in enumerate(cols[:3]):
        cx = x_positions[idx]
        accent_rgb = RGBColor(*col["accent"])
        add_card_shape(slide, cx, cy, cw, ch, fill_rgb=SURFACE_RGB, border_rgb=BORDER_RGB, radius=0.04)
        add_accent_bar(slide, cx + Inches(0.06), cy + Inches(0.04), cw - Inches(0.12), Inches(0.11), accent_rgb)
        add_text(slide, col["title"], cx + Inches(0.22), cy + Inches(0.26), cw - Inches(0.44), Inches(0.52), 25, INK_DARK, bold=True)
        add_text(slide, col.get("subtitle", ""), cx + Inches(0.22), cy + Inches(0.80), cw - Inches(0.44), Inches(0.34), 14.5, accent_rgb, bold=True)
        add_accent_bar(slide, cx + Inches(0.22), cy + Inches(1.20), cw - Inches(0.44), Inches(0.02), RULE_RGB)
        add_bullets(slide, col["bullets"], cx + Inches(0.22), cy + Inches(1.36), cw - Inches(0.44), Inches(4.38), 18.5, INK_BODY, bold=False, space_after=15, v_anchor=MSO_ANCHOR.TOP)


def build_prov_split_slide(slide, item) -> None:
    left_media = MEDIA / item["media"]
    right_media = MEDIA / item["media_right"]
    if left_media.exists():
        fit_picture(slide, left_media, Inches(0.20), Inches(1.22), Inches(6.20), Inches(2.54))
    if right_media.exists():
        fit_picture(slide, right_media, Inches(6.56), Inches(1.22), Inches(6.57), Inches(5.90))

    cards = item.get("stat_cards", [])
    cw = Inches(3.02)
    ch = Inches(3.20)
    cy = Inches(3.92)
    x_positions = (Inches(0.20), Inches(3.38))
    for idx, card in enumerate(cards[:2]):
        cx = x_positions[idx]
        accent_rgb = RGBColor(*card["accent"])
        add_card_shape(slide, cx, cy, cw, ch, fill_rgb=SURFACE_RGB, border_rgb=BORDER_RGB, radius=0.05)
        add_accent_bar(slide, cx + Inches(0.06), cy + Inches(0.04), cw - Inches(0.12), Inches(0.11), accent_rgb)
        add_text(slide, card["value"], cx + Inches(0.16), cy + Inches(0.28), cw - Inches(0.32), Inches(0.85), 40, accent_rgb, bold=True, align=PP_ALIGN.CENTER)
        add_text(slide, card["title"], cx + Inches(0.16), cy + Inches(1.18), cw - Inches(0.32), Inches(0.50), 17, INK_DARK, bold=True, align=PP_ALIGN.CENTER)
        add_accent_bar(slide, cx + Inches(0.24), cy + Inches(1.74), cw - Inches(0.48), Inches(0.02), RULE_RGB)
        add_text(slide, card["sub"], cx + Inches(0.18), cy + Inches(1.90), cw - Inches(0.36), Inches(1.14), 14, INK_SUB, bold=False, align=PP_ALIGN.CENTER, v_anchor=MSO_ANCHOR.TOP)


def build_stats_table_slide(slide, item) -> None:
    st = item["stats_table"]
    cols = st["columns"]
    n_cols = len(cols)
    t_shape = slide.shapes.add_table(2, n_cols, Inches(0.20), Inches(1.28), Inches(12.93), Inches(2.02))
    table = t_shape.table
    table.first_row = False
    table.horz_banding = False
    col_w = Inches(12.93 / n_cols)
    for c_idx in range(n_cols):
        table.columns[c_idx].width = col_w
    table.rows[0].height = Inches(0.58)
    table.rows[1].height = Inches(1.44)

    header_bg = RGBColor(30, 41, 59)
    for idx, col in enumerate(cols):
        hc = table.cell(0, idx)
        hc.fill.solid()
        hc.fill.fore_color.rgb = header_bg
        hc.vertical_anchor = MSO_ANCHOR.MIDDLE
        hp = hc.text_frame.paragraphs[0]
        hp.text = col["header"]
        hp.alignment = PP_ALIGN.CENTER
        hp.font.name = "Aptos"
        hp.font.size = Pt(15)
        hp.font.bold = True
        hp.font.color.rgb = RGBColor(255, 255, 255)

        vc = table.cell(1, idx)
        vc.fill.solid()
        vc.fill.fore_color.rgb = SURFACE_RGB
        vc.vertical_anchor = MSO_ANCHOR.MIDDLE
        tf = vc.text_frame
        tf.clear()
        p0 = tf.paragraphs[0]
        p0.text = col["value"]
        p0.alignment = PP_ALIGN.CENTER
        p0.font.name = "Aptos"
        p0.font.size = Pt(34)
        p0.font.bold = True
        p0.font.color.rgb = INK_DARK
        p0.space_after = Pt(4)
        p1 = tf.add_paragraph()
        p1.text = col["sub"]
        p1.alignment = PP_ALIGN.CENTER
        p1.font.name = "Aptos"
        p1.font.size = Pt(13.5)
        p1.font.color.rgb = INK_SUB

    cards = st.get("cards", [])
    cw = Inches(4.18)
    ch = Inches(3.52)
    cy = Inches(3.54)
    x_positions = (Inches(0.20), Inches(4.58), Inches(8.96))
    for idx, card in enumerate(cards[:3]):
        cx = x_positions[idx]
        accent_rgb = RGBColor(*card["accent"])
        add_card_shape(slide, cx, cy, cw, ch, fill_rgb=SURFACE_RGB, border_rgb=BORDER_RGB, radius=0.05)
        add_accent_bar(slide, cx + Inches(0.06), cy + Inches(0.04), cw - Inches(0.12), Inches(0.10), accent_rgb)
        add_text(slide, card["title"], cx + Inches(0.20), cy + Inches(0.24), cw - Inches(0.40), Inches(0.46), 21, INK_DARK, bold=True)
        add_accent_bar(slide, cx + Inches(0.20), cy + Inches(0.74), cw - Inches(0.40), Inches(0.02), RULE_RGB)
        add_bullets(slide, card["bullets"], cx + Inches(0.20), cy + Inches(0.88), cw - Inches(0.40), Inches(2.50), 17, INK_BODY, bold=False, space_after=12, v_anchor=MSO_ANCHOR.TOP)


def build_pptx() -> Path:
    OUTPUT.mkdir(parents=True, exist_ok=True)
    prs = Presentation()
    prs.slide_width = Inches(SLIDE_W_IN)
    prs.slide_height = Inches(SLIDE_H_IN)
    prs.core_properties.title = "Lead Rush II: Development, QA & AI Bots"
    blank = prs.slide_layouts[6]
    total = len(SLIDES)

    for index, item in enumerate(SLIDES, 1):
        slide = prs.slides.add_slide(blank)
        set_background(slide)

        if item.get("cover"):
            build_cover_slide(slide, item, index, total)
            continue

        if item.get("divider"):
            add_text(slide, item["title"], Inches(0.6), Inches(2.75), Inches(12.13), Inches(1.05), 56, INK_DARK, bold=True, align=PP_ALIGN.CENTER)
            add_accent_bar(slide, Inches(5.46), Inches(3.92), Inches(2.40), Inches(0.07), ACCENT_RGB)
            if item.get("subtitle"):
                add_text(slide, item["subtitle"], Inches(0.9), Inches(4.18), Inches(11.53), Inches(0.50), 21, INK_SUB, align=PP_ALIGN.CENTER)
            add_text(slide, f"{index:02} / {total:02}", Inches(12.15), Inches(7.23), Inches(0.98), Inches(0.22), 11, INK_MUTED, align=PP_ALIGN.RIGHT)
            slide.notes_slide.notes_text_frame.text = item.get("notes", "")
            continue

        # Standard compact header on pure white background
        title_text = item["title"]
        title_size = 34 if len(title_text) > 38 else 36
        add_text(slide, item.get("tag", "LEAD RUSH II"), Inches(0.22), Inches(0.08), Inches(9.5), Inches(0.22), 12, ACCENT_RGB, bold=True)
        add_text(slide, title_text, Inches(0.22), Inches(0.28), Inches(12.88), Inches(0.50), title_size, INK_DARK, bold=True)
        add_text(slide, item.get("subtitle", ""), Inches(0.22), Inches(0.80), Inches(12.88), Inches(0.30), 18.5, INK_SUB)
        add_accent_bar(slide, Inches(0.22), Inches(1.13), Inches(12.89), Inches(0.02), RULE_RGB)

        media_path = MEDIA / item["media"] if item.get("media") else None
        has_media = media_path is not None and media_path.exists()

        if item.get("video_grid"):
            build_video_grid_slide(slide, item)
        elif item.get("video_file"):
            video_path = MEDIA / item["video_file"]
            poster_path = MEDIA / item["poster"]
            box_x, box_y = Inches(0.18), Inches(1.20)
            max_w = Inches(12.97)
            max_h = Inches(5.40) if item.get("video_placeholder") else Inches(5.96)
            with Image.open(poster_path) as im:
                iw, ih = im.size
            scale = min(max_w / iw, max_h / ih)
            vw = int(iw * scale)
            vh = int(ih * scale)
            vx = int(box_x + (max_w - vw) / 2)
            vy = int(box_y + (max_h - vh) / 2)
            slide.shapes.add_movie(
                str(video_path),
                vx,
                vy,
                vw,
                vh,
                poster_frame_image=str(poster_path),
                mime_type="video/mp4",
            )
        elif item.get("game_overview"):
            build_game_overview_slide(slide, item)
        elif item.get("prov_split"):
            build_prov_split_slide(slide, item)
        elif item.get("stats_table"):
            build_stats_table_slide(slide, item)
        elif item.get("card_columns"):
            build_card_columns_slide(slide, item)
        elif item.get("stack_split") and has_media:
            fit_picture(slide, media_path, Inches(0.18), Inches(1.22), Inches(12.97), Inches(4.42))
            if item.get("body"):
                draw_three_takeaway_strip(slide, item["body"], Inches(5.78), Inches(1.36))
        elif item.get("media_split") and has_media:
            split_w = item.get("media_split_width", 7.9)
            fit_picture(slide, media_path, Inches(0.18), Inches(1.22), Inches(split_w), Inches(5.96))
            if item.get("body"):
                bx = Inches(0.18) + Inches(split_w) + Inches(0.34)
                bw = Inches(SLIDE_W_IN) - bx - Inches(0.24)
                n_lines = len(item["body"])
                max_len = max((len(x) for x in item["body"]), default=0)
                b_size = 21 if (n_lines >= 4 and max_len > 36) else (22.5 if n_lines >= 4 else 25)
                add_bullets(slide, item["body"], bx, Inches(1.26), bw, Inches(5.88), b_size, INK_DARK, bold=True, space_after=18)
        elif has_media:
            max_h = Inches(5.40) if item.get("video_placeholder") else Inches(5.98)
            fit_picture(slide, media_path, Inches(0.18), Inches(1.20), Inches(12.97), max_h)
        elif media_path:
            add_placeholder(slide, f"Missing media: {media_path.name}", Inches(0.30), Inches(1.30), Inches(12.73), Inches(5.75))

        if item.get("media_pair"):
            positions = ((Inches(0.18), Inches(1.22)), (Inches(6.73), Inches(1.22)))
            for pair, (x, y) in zip(item["media_pair"], positions):
                pair_path = MEDIA / pair["media"]
                fit_picture(slide, pair_path, x, y, Inches(6.42), Inches(5.26))
                add_text(slide, pair["caption"], x, Inches(6.54), Inches(6.42), Inches(0.54), 22, INK_DARK, bold=True, align=PP_ALIGN.CENTER)

        if item.get("video_placeholder"):
            caption = add_caption(slide, item["video_placeholder"], Inches(1.0), Inches(6.70), Inches(11.33), Inches(0.46))
            set_link_color(caption.text_frame.paragraphs[0], PILL_TEXT_RGB, item["video_link_url"])

        if item.get("artifact_links"):
            columns = 2
            rows = (len(item["artifact_links"]) + columns - 1) // columns
            start_x = Inches(0.22)
            start_y = Inches(1.24)
            cell_w = Inches(6.32)
            row_pitch = Inches(5.88 / rows)
            card_h = min(Inches(0.62), row_pitch - Inches(0.10))
            for n, artifact in enumerate(item["artifact_links"]):
                column, row = n % columns, n // columns
                shape = add_card_shape(
                    slide,
                    start_x + column * Inches(6.57),
                    start_y + row * row_pitch,
                    cell_w,
                    card_h,
                    fill_rgb=SURFACE_RGB,
                    border_rgb=BORDER_RGB,
                    radius=0.14,
                )
                frame = shape.text_frame
                frame.clear()
                frame.vertical_anchor = MSO_ANCHOR.MIDDLE
                frame.word_wrap = True
                frame.margin_left = Inches(0.20)
                frame.margin_right = Inches(0.16)
                frame.margin_top = 0
                frame.margin_bottom = 0
                paragraph = frame.paragraphs[0]
                paragraph.text = artifact["label"]
                paragraph.font.name = "Aptos"
                paragraph.font.size = Pt(16.5)
                paragraph.font.bold = True
                paragraph.font.color.rgb = ACCENT_RGB
                set_link_color(paragraph, ACCENT_RGB, artifact["url"])

        add_text(slide, f"{index:02} / {total:02}", Inches(12.15), Inches(7.23), Inches(0.98), Inches(0.22), 11, INK_MUTED, align=PP_ALIGN.RIGHT)
        slide.notes_slide.notes_text_frame.text = item.get("notes", "")

    fix_theme_hyperlinks(prs)
    target = OUTPUT / "Lead_Rush_II_Presentation.pptx"
    prs.save(target)
    return target


def _rgb_hex(rgb_tuple: tuple[int, int, int]) -> str:
    return f"#{rgb_tuple[0]:02x}{rgb_tuple[1]:02x}{rgb_tuple[2]:02x}"


def build_html() -> Path:
    OUTPUT.mkdir(parents=True, exist_ok=True)
    cards = []
    total = len(SLIDES)

    for index, item in enumerate(SLIDES, 1):
        notes_html = f'<details><summary>Speaker notes</summary><p>{html.escape(item.get("notes", ""))}</p></details>'
        title_esc = html.escape(item["title"])
        title_attr = html.escape(item["title"], quote=True)
        sub_esc = html.escape(item.get("subtitle", ""))
        tag_esc = html.escape(item.get("tag", "LEAD RUSH II"))

        if item.get("cover"):
            hero_rel = (Path("..") / "Media" / Path(item["media"])).as_posix()
            bullets_html = "".join(f"<li>{html.escape(line)}</li>" for line in item.get("body", []))
            stats_html = "".join(
                f'<div class="stat-card" style="--accent:{_rgb_hex((CARD_AMBER, CARD_BLUE, CARD_GREEN)[i])}">'
                f'<strong>{html.escape(st["value"])}</strong><span>{html.escape(st["label"])}</span></div>'
                for i, st in enumerate(item.get("cover_stats", [])[:3])
            )
            cards.append(
                f'<section class="slide cover" id="s{index}" data-title="{title_attr}">'
                f'<div class="cover-grid">'
                f'<div class="cover-left">'
                f'<small>{index:02} / {total:02} · {tag_esc}</small>'
                f'<h1>{title_esc}</h1><div class="cover-rule"></div>'
                f'<p class="cover-sub">{sub_esc}</p>'
                f'<ul class="cover-bullets">{bullets_html}</ul>'
                f'</div>'
                f'<div class="cover-right">'
                f'<img class="cover-hero" src="{html.escape(hero_rel)}" alt="{title_attr}">'
                f'<div class="stat-row">{stats_html}</div>'
                f'</div></div>{notes_html}</section>'
            )
            continue

        if item.get("divider"):
            sub_block = f'<p class="divider-sub">{sub_esc}</p>' if item.get("subtitle") else ""
            cards.append(
                f'<section class="slide divider" id="s{index}" data-title="{title_attr}">'
                f'<small>{index:02} / {total:02}</small>'
                f'<h1>{title_esc}</h1><div class="divider-rule"></div>{sub_block}'
                f'{notes_html}</section>'
            )
            continue

        content = ""
        if item.get("video_grid"):
            top_tiles = []
            bot_tile = ""
            for entry in item["video_grid"]:
                ct = html.escape(entry["title"])
                cs = html.escape(entry.get("subtitle", ""))
                yt_id = entry.get("youtube_id")
                thumb = entry.get("media")
                if yt_id:
                    embed_src = f"https://www.youtube.com/embed/{yt_id}?rel=0"
                    top_tiles.append(
                        f'<div class="video-card">'
                        f'<iframe class="video-embed" src="{html.escape(embed_src, quote=True)}" title="{ct}" '
                        f'frameborder="0" allow="accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share" '
                        f'referrerpolicy="strict-origin-when-cross-origin" allowfullscreen></iframe>'
                        f'<div class="video-meta"><strong>{ct}</strong> · <span>{cs}</span></div></div>'
                    )
                elif thumb and (MEDIA / thumb).exists():
                    rel = (Path("..") / "Media" / Path(thumb)).as_posix()
                    bot_tile = (
                        f'<div class="hdrp-row">'
                        f'<img src="{html.escape(rel)}" alt="{ct}">'
                        f'<div class="hdrp-text"><strong>{ct}</strong><span>{cs}</span></div>'
                        f'</div>'
                    )
            content = f'<div class="video-grid two-col">{"".join(top_tiles)}</div>{bot_tile}'

        elif item.get("game_overview"):
            feat_cards = "".join(
                f'<div class="feat-card" style="--accent:{_rgb_hex(c["accent"])}">'
                f'<strong>{html.escape(c["title"])}</strong>'
                f'<p>{html.escape(c["desc"])}</p></div>'
                for c in item["game_overview"][:6]
            )
            imgs = "".join(
                f'<img src="{html.escape((Path("..") / "Media" / Path(p)).as_posix())}" alt="{title_attr}">'
                for p in item.get("overview_images", [])[:2]
                if (MEDIA / p).exists()
            )
            content = f'<div class="overview-grid"><div class="feat-grid">{feat_cards}</div><div class="overview-imgs">{imgs}</div></div>'

        elif item.get("prov_split"):
            l_rel = (Path("..") / "Media" / Path(item["media"])).as_posix()
            r_rel = (Path("..") / "Media" / Path(item["media_right"])).as_posix()
            sc_html = "".join(
                f'<div class="prov-card" style="--accent:{_rgb_hex(c["accent"])}">'
                f'<div class="prov-val">{html.escape(c["value"])}</div>'
                f'<strong>{html.escape(c["title"])}</strong>'
                f'<span>{html.escape(c["sub"])}</span></div>'
                for c in item.get("stat_cards", [])[:2]
            )
            content = (
                f'<div class="prov-grid">'
                f'<div class="prov-left"><img src="{html.escape(l_rel)}" alt="{title_attr}">'
                f'<div class="prov-cards">{sc_html}</div></div>'
                f'<div class="prov-right"><img src="{html.escape(r_rel)}" alt="{title_attr}"></div>'
                f'</div>'
            )

        elif item.get("stats_table"):
            st = item["stats_table"]
            ths = "".join(f'<th>{html.escape(c["header"])}</th>' for c in st["columns"])
            tds = "".join(
                f'<td><strong>{html.escape(c["value"])}</strong><span>{html.escape(c["sub"])}</span></td>'
                for c in st["columns"]
            )
            sub_cards = "".join(
                f'<div class="bot-card" style="--accent:{_rgb_hex(c["accent"])}">'
                f'<h2>{html.escape(c["title"])}</h2>'
                f'<ul>{"".join(f"<li>{html.escape(b)}</li>" for b in c["bullets"])}</ul></div>'
                for c in st.get("cards", [])[:3]
            )
            content = (
                f'<div class="stats-wrap">'
                f'<table class="stats-table"><thead><tr>{ths}</tr></thead><tbody><tr>{tds}</tr></tbody></table>'
                f'<div class="stats-cards">{sub_cards}</div></div>'
            )

        elif item.get("card_columns"):
            cols_html = "".join(
                f'<div class="bot-card" style="--accent:{_rgb_hex(c["accent"])}">'
                f'<h2>{html.escape(c["title"])}</h2>'
                f'<div class="card-tag">{html.escape(c.get("subtitle", ""))}</div>'
                f'<ul>{"".join(f"<li>{html.escape(b)}</li>" for b in c["bullets"])}</ul></div>'
                for c in item["card_columns"][:3]
            )
            content = f'<div class="card-columns">{cols_html}</div>'

        elif item.get("media_pair"):
            figs = []
            for pair in item["media_pair"]:
                rel = (Path("..") / "Media" / Path(pair["media"])).as_posix()
                figs.append(
                    f'<figure><img src="{html.escape(rel)}" alt="{html.escape(pair["caption"], quote=True)}">'
                    f'<figcaption>{html.escape(pair["caption"])}</figcaption></figure>'
                )
            content = f'<div class="media-pair">{"".join(figs)}</div>'

        elif item.get("artifact_links"):
            links_html = "".join(
                f'<a href="{html.escape(a["url"], quote=True)}" target="_blank" rel="noopener">{html.escape(a["label"])}</a>'
                for a in item["artifact_links"]
            )
            content = f'<div class="artifact-links">{links_html}</div>'

        elif item.get("video_file") and (MEDIA / item["video_file"]).exists():
            v_rel = (Path("..") / "Media" / Path(item["video_file"])).as_posix()
            p_rel = (Path("..") / "Media" / Path(item["poster"])).as_posix()
            pill = ""
            if item.get("video_placeholder"):
                pill = (
                    f'<a class="video-placeholder" href="{html.escape(item["video_link_url"], quote=True)}" '
                    f'target="_blank" rel="noopener">{html.escape(item["video_placeholder"])}</a>'
                )
            content = (
                f'<div class="single-media">'
                f'<video class="slide-video" controls preload="metadata" poster="{html.escape(p_rel, quote=True)}">'
                f'<source src="{html.escape(v_rel, quote=True)}" type="video/mp4"></video>{pill}</div>'
            )

        elif item.get("media") and (MEDIA / item["media"]).exists():
            rel = (Path("..") / "Media" / Path(item["media"])).as_posix()
            img_tag = f'<img src="{html.escape(rel)}" alt="{title_attr}">'
            if item.get("stack_split"):
                strip = "".join(
                    f'<div class="take-card" style="--accent:{_rgb_hex((CARD_AMBER, CARD_BLUE, CARD_GREEN)[i % 3])}">'
                    f'{html.escape(b)}</div>'
                    for i, b in enumerate(item.get("body", [])[:3])
                )
                content = f'<div class="stack-split">{img_tag}<div class="take-row">{strip}</div></div>'
            elif item.get("media_split"):
                bullets = "".join(f"<li>{html.escape(b)}</li>" for b in item.get("body", []))
                content = f'<div class="media-split">{img_tag}<ul>{bullets}</ul></div>'
            else:
                pill = ""
                if item.get("video_placeholder"):
                    pill = (
                        f'<a class="video-placeholder" href="{html.escape(item["video_link_url"], quote=True)}" '
                        f'target="_blank" rel="noopener">{html.escape(item["video_placeholder"])}</a>'
                    )
                content = f'<div class="single-media">{img_tag}{pill}</div>'

        cards.append(
            f'<section class="slide" id="s{index}" data-title="{title_attr}">'
            f'<div class="slide-head">'
            f'<small>{index:02} / {total:02} · {tag_esc}</small>'
            f'<h1>{title_esc}</h1><p class="subtitle">{sub_esc}</p>'
            f'</div>{content}{notes_html}</section>'
        )

    document = """<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Lead Rush II — Development, QA &amp; AI Bots</title>
<style>
*{box-sizing:border-box}html{scroll-behavior:smooth}
body{margin:0;background:#fff;color:#111827;font:18px/1.45 Aptos,Segoe UI,sans-serif;padding-bottom:3.5rem}
.slide{min-height:100vh;padding:1.2rem 2.2vw 2.4rem;display:flex;flex-direction:column;justify-content:flex-start;gap:.75rem;border-bottom:1px solid #e2e8f0;background:#fff}
.slide-head{border-bottom:1px solid #e2e8f0;padding-bottom:.45rem}
small{color:#b45309;letter-spacing:.10em;text-transform:uppercase;font-size:.9rem;font-weight:700;display:block}
h1{font-size:clamp(2rem,3.4vw,3.1rem);line-height:1.08;margin:.1rem 0;color:#111827}
.subtitle{color:#4b5563;font-size:1.22rem;margin:.1rem 0 0}
.slide img{max-width:100%;max-height:73vh;object-fit:contain;border-radius:10px;border:1px solid #cbd5e1;background:#fff}
.slide-video{width:100%;max-width:100%;max-height:69vh;border-radius:10px;border:1px solid #cbd5e1;background:#000}
.single-media{flex:1;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:.65rem}
.video-placeholder{border:1.5px solid #b45309;border-radius:999px;background:#fffbeb;color:#92400e;text-decoration:none;padding:.45em 1.2em;font-size:1.02rem;font-weight:700}
.cover{justify-content:center}
.cover-grid{display:grid;grid-template-columns:minmax(0,.9fr) minmax(0,1.15fr);gap:2vw;align-items:center}
.cover-left h1{font-size:clamp(3rem,5vw,4.5rem);margin:.15rem 0}
.cover-rule{width:7rem;height:5px;background:#b45309;border-radius:999px;margin:.65rem 0 .85rem}
.cover-sub{font-size:1.5rem;font-weight:700;color:#1f2937;margin:0 0 1rem}
.cover-bullets{font-size:1.28rem;color:#4b5563;padding-left:1.3rem;margin:0;line-height:1.55}
.cover-right{display:flex;flex-direction:column;gap:.85rem}
.cover-hero{width:100%;max-height:56vh;object-fit:contain}
.stat-row{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:.7rem}
.stat-card{border:1px solid #cbd5e1;border-top:5px solid var(--accent);border-radius:10px;background:#f8fafc;padding:.65rem;text-align:center}
.stat-card strong{display:block;font-size:1.1rem;color:#111827}.stat-card span{font-size:.88rem;color:#4b5563}
.divider{justify-content:center;align-items:center;text-align:center;background:linear-gradient(180deg,#fff 0%,#f8fafc 100%)}
.divider h1{font-size:clamp(3.2rem,6vw,5.2rem)}
.divider-rule{width:8rem;height:5px;background:#b45309;border-radius:999px;margin:.6rem auto}
.divider-sub{font-size:1.45rem;color:#4b5563;margin:.2rem 0}
.video-grid.two-col{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:1rem}
.video-card{border:1px solid #cbd5e1;border-radius:12px;background:#f8fafc;padding:.65rem;display:flex;flex-direction:column;gap:.45rem}
.video-embed{width:100%;aspect-ratio:16/9;border:0;border-radius:8px;display:block}
.video-meta{text-align:center;font-size:1rem;color:#4b5563}.video-meta strong{color:#111827}
.hdrp-row{display:grid;grid-template-columns:17rem minmax(0,1fr);gap:1.25rem;align-items:center;border:1px solid #cbd5e1;border-left:6px solid #b45309;border-radius:12px;background:#f8fafc;padding:.65rem .9rem}
.hdrp-row img{width:100%;max-height:11rem;object-fit:cover}
.hdrp-text strong{display:block;font-size:1.5rem;color:#111827}.hdrp-text span{font-size:1.1rem;color:#4b5563}
.overview-grid{display:grid;grid-template-columns:minmax(0,1.08fr) minmax(0,.95fr);gap:1.1rem;align-items:stretch}
.feat-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:.75rem}
.feat-card{border:1px solid #cbd5e1;border-top:5px solid var(--accent);border-radius:10px;background:#f8fafc;padding:.75rem .85rem}
.feat-card strong{display:block;font-size:1.15rem;color:#111827;margin-bottom:.25rem}
.feat-card p{margin:0;font-size:.95rem;color:#374151}
.overview-imgs{display:flex;flex-direction:column;gap:.75rem;justify-content:space-between}
.overview-imgs img{width:100%;max-height:35vh;object-fit:cover}
.card-columns{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:1rem;flex:1}
.bot-card{border:1px solid #cbd5e1;border-top:7px solid var(--accent);border-radius:12px;background:#f8fafc;padding:1rem 1.1rem;display:flex;flex-direction:column}
.bot-card h2{margin:.15rem 0 .25rem;font-size:1.55rem;color:#111827}
.card-tag{font-size:.95rem;font-weight:700;color:var(--accent);padding-bottom:.6rem;margin-bottom:.65rem;border-bottom:1px solid #e2e8f0}
.bot-card ul{margin:0;padding-left:1.2rem;font-size:1.15rem;color:#1f2937;line-height:1.45}.bot-card li{margin-bottom:.6rem}
.media-pair{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:1.25rem;align-items:center;flex:1}
.media-pair figure{margin:0;text-align:center}.media-pair img{width:100%;max-height:66vh}.media-pair figcaption{font-size:1.35rem;font-weight:700;color:#111827;margin-top:.4rem}
.media-split{display:grid;grid-template-columns:minmax(0,1.35fr) minmax(18rem,.85fr);gap:1.6rem;align-items:center;flex:1}
.media-split img{width:100%;max-height:73vh}
.media-split ul{margin:0;padding-left:1.25rem;font-size:clamp(1.25rem,1.8vw,1.65rem);font-weight:700;color:#111827;line-height:1.42}.media-split li{margin-bottom:.65rem}
.stack-split{display:flex;flex-direction:column;gap:.85rem;flex:1;justify-content:center}
.stack-split img{width:100%;max-height:56vh;object-fit:contain}
.take-row{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:.85rem}
.take-card{border:1px solid #cbd5e1;border-top:5px solid var(--accent);border-radius:10px;background:#f8fafc;padding:.85rem;text-align:center;font-size:1.15rem;font-weight:700;color:#111827}
.stats-wrap{display:flex;flex-direction:column;gap:1.1rem;flex:1;justify-content:center}
.stats-table{width:100%;border-collapse:collapse;border:1px solid #cbd5e1;border-radius:10px;overflow:hidden;background:#f8fafc}
.stats-table th{background:#1e293b;color:#fff;padding:.7rem .5rem;font-size:1rem;text-align:center}
.stats-table td{padding:1.1rem .5rem;text-align:center;border-right:1px solid #e2e8f0}
.stats-table td:last-child{border-right:0}
.stats-table td strong{display:block;font-size:2.1rem;line-height:1.1;color:#111827}
.stats-table td span{display:block;font-size:.92rem;color:#4b5563;margin-top:.25rem}
.stats-cards{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:1rem}
.prov-grid{display:grid;grid-template-columns:minmax(0,.95fr) minmax(0,1.05fr);gap:1.1rem;align-items:center;flex:1}
.prov-left{display:flex;flex-direction:column;gap:.85rem}.prov-left img,.prov-right img{width:100%;max-height:70vh}
.prov-cards{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:.85rem}
.prov-card{border:1px solid #cbd5e1;border-top:6px solid var(--accent);border-radius:12px;background:#f8fafc;padding:1rem .9rem;text-align:center;display:flex;flex-direction:column;gap:.35rem}
.prov-val{font-size:2.4rem;font-weight:800;line-height:1.05;color:var(--accent)}
.prov-card strong{font-size:1.1rem;color:#111827}.prov-card span{font-size:.92rem;color:#4b5563}
.artifact-links{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:.55rem .9rem;flex:1;align-content:start}
.artifact-links a{border:1px solid #cbd5e1;background:#f8fafc;color:#b45309;border-radius:10px;padding:.58em .9em;text-decoration:none;font-size:1.05rem;font-weight:700}
.artifact-links a:hover{border-color:#b45309;background:#fffbeb}
details{color:#4b5563;font-size:.95rem}summary{cursor:pointer;color:#b45309;font-weight:600}details p{max-width:85ch;color:#1f2937}
.deck-bar{position:fixed;right:1rem;bottom:1rem;z-index:99;display:flex;align-items:center;gap:.4rem;background:rgba(255,255,255,.94);border:1px solid #cbd5e1;border-radius:999px;padding:.35rem .75rem;backdrop-filter:blur(8px);font-size:.9rem;box-shadow:0 4px 14px rgba(15,23,42,.08)}
.deck-bar button{background:#f8fafc;color:#111827;border:1px solid #cbd5e1;border-radius:999px;padding:.25rem .6rem;cursor:pointer;font:inherit}.deck-bar button:hover{border-color:#b45309;color:#b45309}
body.overview{display:grid;grid-template-columns:repeat(auto-fill,minmax(20rem,1fr));gap:.8rem;padding:1rem 1rem 4.5rem}
body.overview .slide{min-height:13rem;height:auto;padding:.9rem;border:1px solid #cbd5e1;border-radius:12px;cursor:pointer}
body.overview .slide h1{font-size:1.2rem}body.overview .slide .subtitle{font-size:.88rem}body.overview .slide img{max-height:7rem}body.overview .slide ul,body.overview .slide details,body.overview .slide .artifact-links,body.overview .slide .stat-row{display:none}
@media(max-width:900px){.cover-grid,.video-grid.two-col,.hdrp-row,.overview-grid,.feat-grid,.card-columns,.media-pair,.media-split,.take-row,.stats-cards,.prov-grid,.prov-cards,.artifact-links{grid-template-columns:1fr}.slide{min-height:auto}}
</style></head><body>""" + "".join(cards) + """
<nav class="deck-bar" aria-label="Slide navigation">
  <button type="button" id="prevBtn" title="Previous (Left Arrow)">&larr;</button>
  <span id="counter">01 / """ + f"{total:02}" + """</span>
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
  }, { threshold: 0.45 });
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

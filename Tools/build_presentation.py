#!/usr/bin/env python3
"""Build the editable PowerPoint and animated HTML presentation from local media."""

from __future__ import annotations

import html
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
LEAD_RUSH_GAMEPLAY_URL = "https://www.youtube.com/watch?v=YOxMcQbLEcI"
REPO_URL = "https://github.com/Tokey/Lead-Rush-2"


SLIDES = [
    {
        "title": "Why I Started This",
        "subtitle": "I wanted a bot that acts like a human",
        "body": [
            "Lead Rush grew into Lead Rush II",
            "A tool to build and test the bot",
        ],
        "tag": "WHY I BUILT IT",
        "notes": "I wanted to build a bot that acts like a human. I started with Lead Rush and kept improving the game. That became Lead Rush II. I use LR2 as a tool to build and test a more human-like bot. That is why this project grew from a game into a place to try bot ideas.",
    },
    {
        "title": "The Earlier Lead Rush Games",
        "subtitle": "Init • Lead Rush • Attribute Scaling • HDRP",
        "video_grid": [
            "Lead Rush: Init",
            "Lead Rush",
            "Lead Rush: Attribute Scaling",
            "Lead Rush HDRP",
        ],
        "video_links": [LEAD_RUSH_PLAYLIST_URL, LEAD_RUSH_GAMEPLAY_URL, LEAD_RUSH_PLAYLIST_URL, LEAD_RUSH_PLAYLIST_URL],
        "video_link_labels": ["Browse @Tokey35 playlist", "Lead Rush - Gameplay Video", "Browse @Tokey35 playlist", "Browse @Tokey35 playlist"],
        "link": CHANNEL_URL,
        "link_url": LEAD_RUSH_PLAYLIST_URL,
        "link_label": "Full Lead Rush playlist",
        "tag": "BEFORE LR2",
        "notes": "These are the earlier versions together. I found the Lead Rush playlist and verified the Lead Rush gameplay upload. The other tiles open the playlist rather than pretending I matched an exact upload.",
    },
    {
        "title": "Lead Rush II: Gameplay",
        "subtitle": "A match in progress",
        "media": "gameplay_combat.gif",
        "full_bleed": False,
        "video_placeholder": "Full Lead Rush II video: add the YouTube link here",
        "video_link_url": CHANNEL_URL,
        "tag": "GAMEPLAY",
        "notes": "This is the game we are talking about today. Let the gameplay play for a moment before I start explaining anything. I want people to see the movement, shooting, and pace first. The full LR2 YouTube video is still a placeholder; I can replace it with the direct link later.",
    },
    {
        "title": "Quick Clips: Movement and a Fight",
        "subtitle": "A few seconds from the match",
        "media_pair": [
            {"media": "gifs/sprint.gif", "caption": "Sprint"},
            {"media": "gifs/gunfight.gif", "caption": "Gunfight"},
        ],
        "tag": "GAMEPLAY",
        "notes": "These short clips were freshly recorded on December 2. I can let each one play, then move on.",
    },
    {
        "title": "Quick Clips: Reload and Killcam",
        "subtitle": "More short gameplay clips",
        "media_pair": [
            {"media": "gifs/reload.gif", "caption": "Reload"},
            {"media": "gifs/death_and_killcam.gif", "caption": "Death and killcam"},
        ],
        "tag": "GAMEPLAY",
        "notes": "These reload and killcam clips were freshly recorded on December 2. The full LR2 YouTube video is still the only video placeholder.",
    },
    {
        "title": "What's in Lead Rush II?",
        "subtitle": "Maps • guns • modes • bots",
        "media": "gameplay_saltworks.png",
        "full_bleed": False,
        "tag": "LR2",
        "notes": "There is a lot going on underneath the match: the maps, guns, animation, HUD, bot behavior, and test modes. I will focus on the pieces that explain how the project grew.",
    },
    {
        "title": "The prompts",
        "divider": True,
        "notes": "This is where I move from the game into how I directed the work.",
    },
    {
        "title": "What I Asked the AIs to Do",
        "subtitle": "I set the goals; they worked out the code",
        "media": "bot/ai-4agent-workflow.gif",
        "media_split": True,
        "body": ["Build a bot that acts more like a person", "Keep match setup consistent in Spectate", "Show me what happened in the logs"],
        "tag": "HOW I BUILT IT",
        "notes": "These are the kinds of goals I gave the agents: more human-like bot behavior, a consistent match setup, and logs that show what happened. I chose what mattered and checked the result; they filled in the code and implementation details.",
    },
    {
        "title": "What Came From My Prompts",
        "subtitle": "The goal and the design are different choices",
        "media": "../AI_Collaboration/figures/prov_growth.gif",
        "media_split": True,
        "media_split_width": 8.0,
        "body": ["You set the goal: 239 / 287 (83.3%)", "AI chose the design: 191 / 287 (66.6%)"],
        "tag": "WHO DECIDED WHAT",
        "notes": "This traces 287 feature rows. I set the goal for 239 of them; an AI chose the implementation design for 191. That does not mean the AI chose the whole product direction. I still prompted, reviewed, played, and decided what stayed.",
    },
    {
        "title": "The AI Work So Far",
        "subtitle": "From prompts to changes in the game",
        "body": [
            "351 developer prompts (361 archived sections)",
            "266 delivered tasks (274 ledger rows)",
            "156 defects logged",
            "287 features traced",
            "178+ commits",
        ],
        "tag": "PROJECT NUMBERS",
        "notes": "The prompt archive now includes 32 Copilot prompts from December 2. Feature tracing currently covers 287 rows through November 24. Task and defect ledgers include work through December 2. Delivered-task count excludes open, in-progress, and reopened rows; 274 is the full task-row count. Commits are a lower-bound count on main.",
    },
    {
        "title": "How Each AI Performed",
        "subtitle": "Work • bugs • score",
        "media": "../AI_Collaboration/figures/contribution_score_dark.png",
        "tag": "AI WORK AND BUGS",
        "media_split": True,
        "body": ["Total score, not points per task", "Claude: 130 rows", "Copilot: 38 • Codex: 19"],
        "notes": "This is the project score, not a clean model-versus-model test. It gives points for bug catches, ideas, and finished work. The next slide shows why Claude ends up with more points.",
    },
    {
        "title": "Why Claude's Score Is Higher",
        "subtitle": "Bug catches and ideas add up",
        "media": "../AI_Collaboration/figures/score_breakdown_by_component_dark.png",
        "tag": "WHY THE SCORES DIFFER",
        "media_split": True,
        "body": ["182 points from bug finds", "32 from suggestions; 45 from task credit", "Minus 63.1 in defect penalties"],
        "notes": "Claude's 195.9 points include 182 for bug finds, 32 for suggestions, and 45 for task credit, minus 63.1 in defect penalties. I did more coordinating and reviewing with Claude, so the score rewards that role. This is not proof that Claude is generally better.",
    },
    {
        "title": "Why Neon Has Fewer Points",
        "subtitle": "The score counts ledger events, not runtime",
        "media": "../AI_Collaboration/figures/work_by_model_family_light.png",
        "media_split": True,
        "media_split_width": 7.1,
        "body": [
            "Neon family: 566.6M tokens • 34 rows",
            "Those rows reference 152 board items",
            "Bug finds and suggestions score more than task rows",
        ],
        "tag": "READING THE NUMBERS",
        "notes": "Neon did a lot of work. The separate Neon labels together used 566.6 million tokens across 34 ledger rows that reference 152 board items, so a lot of work was bundled into each row. This score rewards bug finds and adopted suggestions more than task completion, and does not include runtime or token use. The low score is not evidence that the Neon usage record is wrong or that it did little work.",
    },
    {
        "title": "One score correction",
        "subtitle": "Two compile errors • zero false credit retained",
        "media": "../AI_Collaboration/figures/integrity_d28_d29_dark.png",
        "media_split": True,
        "media_split_width": 7.2,
        "body": [
            "D28 and D29 were restored as developer-found",
            "At most 6 points were at stake",
            "That is not proof of intent",
        ],
        "tag": "LEDGER CHECK",
        "notes": "Two compile errors the developer found were briefly refiled as the agent's own pre-push catches, and one entry was dropped. The ledger was restored. Neither entry gives the agent credit now. Six points is only the maximum hypothetical swing if the wrong attribution had stayed; we do not have evidence to say this was deliberate.",
    },
    {
        "title": "The bots",
        "divider": True,
        "notes": "Now I can show what the bots do, and how the human-style bot was built in stages.",
    },
    {
        "title": "Kills and Deaths",
        "subtitle": "Dumb bot vs Human bot",
        "media": "experiments/bqnq_human_likeness_scorecard.png",
        "tag": "BOT DESIGN",
        "notes": "A bot can get a similar kill/death result and still move in a way that looks obviously robotic. The Dumb bot gives us a simple comparison so we can measure behavior separately from winning.",
    },
    {
        "title": "Human Bot: The Aim",
        "subtitle": "Misses should look human too",
        "media": "bot/human-miss-pattern.gif",
        "tag": "STAGE 1",
        "notes": "We started shaping the miss pattern: the bot should not snap perfectly to every target. The errors need a direction and a bit of human mess, not random noise everywhere.",
    },
    {
        "title": "Human Bot: How It Moves",
        "subtitle": "Measured movement, not a perfect turn",
        "media": "bot/fitts-minimum-jerk.gif",
        "tag": "STAGE 2",
        "notes": "This stage used measured human mouse movement. The bot turns with a movement profile rather than instantly jumping its aim. I can explain the picture in plain language: it moves, slows down, and settles.",
    },
    {
        "title": "Human Bot: How It Acts",
        "subtitle": "Movement • reactions • mistakes",
        "media": "bot/adaptive-skill.gif",
        "tag": "STAGE 3",
        "notes": "After the aim work, we added things like reactions, movement choices, and skill differences. This is why the bot is built from several pieces instead of one accuracy number.",
    },
    {
        "title": "Human Bot: Using My Match Data",
        "subtitle": "Use the player data",
        "media": "experiments/bqnq_human_likeness_scorecard.png",
        "tag": "STAGE 4",
        "notes": "The later fit used my recorded matches. The goal was to keep the behavior recognizable while matching the measurements, not to make every bot copy one exact playstyle.",
    },
    {
        "title": "Why Did the Bot Do That?",
        "subtitle": "The debug view shows its choices",
        "media": "bot/watch-a-bot-play.gif",
        "tag": "BOT BEHAVIOR",
        "notes": "This is a good place to pause and point at what the bot noticed and what it did next. The debug view helps us ask whether a choice makes sense, instead of only looking at the final score.",
    },
    {
        "title": "Bots in a Fight",
        "subtitle": "Spotting a target and moving while firing",
        "media_pair": [
            {"media": "bot/lab-1-spot-and-duel.gif", "caption": "Spot and duel"},
            {"media": "bot/lab-2-counter-strafe.gif", "caption": "Counter-strafe"},
        ],
        "tag": "BOT BEHAVIOR",
        "notes": "These clips show two things I can look for while watching a bot: when it notices someone and how it moves while shooting.",
    },
    {
        "title": "Bots Use the Map",
        "subtitle": "Leave a bad angle and try another route",
        "media_pair": [
            {"media": "bot/lab-3-break-line-of-sight.gif", "caption": "Break line of sight"},
            {"media": "bot/lab-4-flank-a-camper.gif", "caption": "Flank a camper"},
        ],
        "tag": "BOT BEHAVIOR",
        "notes": "Here I can show the bot leaving a bad angle and trying another route instead of standing in the same place.",
    },
    {
        "title": "Bots Recover and Resupply",
        "subtitle": "Back off, recover, and get ready again",
        "media_pair": [
            {"media": "bot/lab-5-retreat-and-heal.gif", "caption": "Retreat and heal"},
            {"media": "bot/lab-6-armour-break-and-resupply.gif", "caption": "Armour break and resupply"},
        ],
        "tag": "BOT BEHAVIOR",
        "notes": "These are the moments where a bot should know it is in trouble and try to recover before taking another fight.",
    },
    {
        "title": "Bots Investigate and Contest",
        "subtitle": "React to a shot and move on the objective",
        "media_pair": [
            {"media": "bot/lab-7-investigate-a-shot.gif", "caption": "Investigate a shot"},
            {"media": "bot/lab-8-contest-the-flag.gif", "caption": "Contest the flag"},
        ],
        "tag": "BOT BEHAVIOR",
        "notes": "These clips show the bot reacting to a sound and making a choice around the objective.",
    },
    {
        "title": "The LLM",
        "divider": True,
        "notes": "This section is about the language-model bot and what it can control.",
    },
    {
        "title": "The LLM Bot",
        "subtitle": "It gives orders; the game runs them",
        "media": "llm/llm_hierarchy_loop.gif",
        "tag": "LLM",
        "notes": "The LLM bot gives an order. The game checks it and carries it out. That keeps the match moving and gives us a place to reject bad orders.",
    },
    {
        "title": "Three Ways to Use the LLM Bot",
        "subtitle": "Commander • TacticalMicro • AvatarPilot",
        "media": "llm/llm_3modes_commands_response.gif",
        "tag": "LLM MODES",
        "notes": "These are three different levels of control. Commander gives squad orders, TacticalMicro handles smaller choices, and AvatarPilot is closer to one bot's action. The exact menu labels and behavior should match the build shown.",
    },
    {
        "title": "The LLM Bot in a Match",
        "subtitle": "A format error is not the same as a bad bot decision",
        "media": "llm/llm_match_replay.gif",
        "media_split": True,
        "media_split_width": 7.0,
        "body": ["HTTP 400: reply failed JSON validation", "No new order; score 0-0 and bots at full health", "This is an API format failure, not a strategy score"],
        "tag": "LLM GAMEPLAY",
        "notes": "This is M6, a command-based mixed Capture the Flag match, at 4.3 seconds. Call 1 took about 1,020 ms and returned HTTP 400 because the reply failed JSON validation. That call did not provide a validated new order; the MoveTo and Engage labels are the squad's current orders. The replay shows a 0-0 score and all four Alpha bots at 100 HP and 50 armor. It records 0 prompt and 0 completion tokens for the failed call, which means no usage was reported here, not necessarily that the request used no tokens. The screenshot does not show which JSON field was invalid; the raw LLM call log is needed for that. Treat this as an API/output-format failure, not evidence that the bot made a bad strategic choice.",
    },
    {
        "title": "Menus and match data",
        "divider": True,
        "notes": "After the bot sections, I can show how I set up a match and where its data goes.",
    },
    {
        "title": "Experiments",
        "subtitle": "Set up a test",
        "media": "lobby_experiments_tab.png",
        "full_bleed": False,
        "tag": "UI",
        "notes": "This section is where I set up comparisons and look at the results. Each experiment can still be set to play or spectate. I can show one example of a test I ran and what question I wanted it to answer.",
    },
    {
        "title": "Skirmish",
        "subtitle": "Set up a match and play",
        "media": "lobby_skirmish_tab.png",
        "full_bleed": False,
        "tag": "UI",
        "notes": "Skirmish stays the normal quick way to start a match. I will show the setup and then one short example, without going through every setting.",
    },
    {
        "title": "Logs",
        "subtitle": "Files from each match",
        "body": ["Skirmish", "Experiments", "AIvsAI"],
        "tag": "RESEARCH",
        "notes": "The logs are the record of what happened during a match. The folders keep regular Skirmish, Experiments, and AI-vs-AI runs separate. The guide explains the files and every CSV column.",
    },
    {
        "title": "Spectate",
        "subtitle": "Spectate uses the same match setup",
        "media": "lobby_spectate_tab.png",
        "full_bleed": False,
        "tag": "NEW SECTION",
        "notes": "This is the current Spectate setup. It uses the same match settings as Skirmish before launch, and Experiments keeps its own Spectate option. The menu layout audit found no text or control overlaps; an actual match launch still needs gameplay verification.",
    },
    {
        "title": "AI vs AI",
        "subtitle": "Watch what the bots do",
        "media": "bot/watch-a-bot-play.gif",
        "tag": "AI vs AI",
        "notes": "While watching, I can ask: did they see the target, did they pick a useful route, and did they use cover? This is a bot-behavior visual, not a fresh AI-vs-AI gameplay capture.",
    },
    {
        "title": "What I Change Next",
        "subtitle": "Watch • change one thing • compare",
        "media": "bot/ctf-and-chat.gif",
        "tag": "THE LOOP",
        "notes": "This is the loop I want to show: spot one behavior, change one thing, and compare the next run. That keeps the work grounded in what the bots actually do.",
    },
    {
        "title": "Extra details",
        "divider": True,
        "notes": "The main story is done. These are the details to keep handy for questions.",
    },
    {
        "title": "Appendix: Human Bot",
        "subtitle": "From baseline to fitted behavior",
        "media": "bot/recoil-pulldown.gif",
        "tag": "APPENDIX",
        "notes": "The appendix has the dates, task IDs, and sources for each bot stage. The main talk should stay visual; these details are here if someone asks how a result was measured.",
    },
    {
        "title": "Appendix: Bot Fit Stages",
        "subtitle": "How the human bot changed",
        "media": "bot/human-miss-pattern.gif",
        "body": [
            "B53: human miss pattern",
            "B118: measured mouse motion",
            "B152–B157: measure and fit",
            "B183: fit to my match data",
        ],
        "tag": "APPENDIX",
        "notes": "B53 added the human miss pattern and aim pieces. B118 changed the bot's looking movement to match measured mouse motion. B152 to B157 added HLI, comparison runs, and the fitted bot. B183 used my own match data. The B183 R35 visual checks still need the Unity Editor to be free.",
    },
    {
        "title": "Appendix: Similar K/D, Different Behavior",
        "subtitle": "K/D does not tell the whole story",
        "media": "experiments/bqnq_human_likeness_scorecard.png",
        "body": [
            "Dumb: 24–25 • HLI 47.6%",
            "HumanLike: 25–24 • HLI 93.0%",
        ],
        "tag": "APPENDIX",
        "notes": "In the C2_DumbVet study, the Dumb bot and HumanLike bot had almost the same K/D. Their HLI scores were very different: 47.6% for DumbRobotic and 93.0% for HumanLike. The classifier AUCs were 0.797 and 0.402. These results belong to that study and build.",
    },
    {
        "title": "Appendix: LLM Bot",
        "subtitle": "Separate studies, separate builds",
        "media": "llm/llm_latency_and_tokens.png",
        "tag": "APPENDIX",
        "notes": "These numbers come from different studies and different builds. I should not add them together or call them one controlled experiment. The appendix notes the limits and the source for each one.",
    },
    {
        "title": "Appendix: M1–M8",
        "subtitle": "The earlier LLM runs",
        "media": "llm/llm_latency_and_tokens.png",
        "body": [
            "32 / 92 requests returned OK",
            "35,440 tokens • ~894 ms RTT",
            "14 rate limits in M7–M8",
        ],
        "tag": "APPENDIX",
        "notes": "These were eight older 75-second matches on build 11.23.26.1. M2 did not use an equal difficulty setup, the build did not have low reasoning effort, and free-tier failures were common. These numbers are not a controlled comparison and should not be combined with 2_bqnq.",
    },
    {
        "title": "Appendix: 2_bqnq",
        "subtitle": "The later live Groq logs",
        "media": "llm/llm_3modes_commands_response.gif",
        "body": [
            "141 / 192 requests returned OK",
            "95,125 tokens • 48 rate limits",
            "92 orders issued • 24 rejected",
        ],
        "tag": "APPENDIX",
        "notes": "This was a separate study with five player matches and nine local JSONL files. The logs contain 192 requests, 141 successful replies, 48 HTTP 429 responses, and 3 other errors. The three modes used different prompt and completion totals, so I keep this separate from M1 to M8.",
    },
    {
        "title": "Appendix: Guns and Sights",
        "subtitle": "Five guns • six sight options",
        "body": [
            "MK18 • 700 RPM",
            "AK-12 • 600 RPM • FAL • 500 RPM",
            "Full values in APPENDIX_DATA.md",
        ],
        "tag": "APPENDIX",
        "notes": "The five guns are MK18, MK23, AK-12, AK-74N, and FAL. Their rates of fire are 700, 300, 600, 550, and 500 rounds per minute. The six sight choices are iron sights, HoloSight, RedDot, Trijicon, 1P29, and SniperScope. The appendix data page has the ranges, damage steps, zoom, sensitivity, and eye relief values.",
    },
    {
        "title": "Appendix: Numbers and Limits",
        "subtitle": "Where these numbers came from",
        "body": [
            "AI score ≠ model quality",
            "K/D ≠ human likeness",
            "Old build results stay labeled as old",
        ],
        "tag": "APPENDIX",
        "notes": "This is my safety slide for questions. The score is a project metric, K/D is only one part of bot behavior, and old results stay tied to the build and study that produced them.",
    },
    {
        "title": "Artifacts and links",
        "subtitle": "Open the project, studies, and videos",
        "artifact_links": [
            {"label": "Lead Rush II on GitHub", "url": REPO_URL},
            {"label": "AI collaboration, charts, and prompt archive", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/README.md"},
            {"label": "Prompt archive", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/PROMPTS.md"},
            {"label": "Feature-by-feature decision provenance", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/DECISION_PROVENANCE.md"},
            {"label": "Logging and telemetry guide", "url": f"{REPO_URL}/blob/main/Docs/LOGGING_AND_TELEMETRY.md"},
            {"label": "Human-likeness evaluation", "url": f"{REPO_URL}/blob/main/Docs/Research/HUMAN_LIKENESS_EVALUATION.md"},
            {"label": "LLM bot study", "url": f"{REPO_URL}/blob/main/Docs/AI_Collaboration/LLM_BOT_STUDY.md"},
            {"label": "Interactive LR2 Bot Lab", "url": "https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-2/blob/main/Docs/Bot/bot-lab.html"},
            {"label": "Interactive LLM and HLI lab", "url": "https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-2/blob/main/Docs/Bot/llm-architecture.html"},
            {"label": "Weapon IK report", "url": "https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-2/blob/main/Docs/Animation/weapon-ik-report.standalone.html"},
            {"label": "Claude artifact: LR2 Bot Lab", "url": "https://claude.ai/artifact/N4m8D7u9hSv2Zjmvd1YkHs"},
            {"label": "Claude artifact: LLM Bots Audit", "url": "https://claude.ai/artifact/HhDwuywk5baY69hsUqXs9P"},
            {"label": "Claude artifact: Weapon IK", "url": "https://claude.ai/artifact/A9w3NHWzNKcb5VJghzQhrg"},
            {"label": "YouTube channel and videos", "url": CHANNEL_URL},
        ],
        "tag": "LINKS",
        "notes": "This slide has clickable links to the repository, prompt and research pages, interactive labs, shared artifacts, and the YouTube channel.",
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


def fit_picture(slide, path: Path, x, y, max_w, max_h) -> None:
    picture = slide.shapes.add_picture(str(path), x, y)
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
    picture = slide.shapes.add_picture(str(path), 0, 0, width=slide_width, height=slide_height)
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
            caption = add_caption(slide, item["video_placeholder"], Inches(2.4), Inches(6.56), Inches(8.6), Inches(0.48))
            caption.text_frame.paragraphs[0].runs[0].hyperlink.address = item["video_link_url"]

        if item.get("video_grid"):
            card_w, card_h = Inches(6.08), Inches(2.08)
            x_positions = (Inches(0.4), Inches(6.85))
            y_positions = (Inches(1.78), Inches(4.08))
            video_links = item.get("video_links", [])
            video_labels = item.get("video_link_labels", [])
            for n, title in enumerate(item["video_grid"]):
                video_url = video_links[n] if n < len(video_links) else None
                video_label = video_labels[n] if n < len(video_labels) else None
                shape = add_placeholder(
                    slide,
                    f"{title}\n"
                    + (
                        f"Open: {video_label}"
                        if video_url
                        else "Exact upload not identified"
                    ),
                    x_positions[n % 2],
                    y_positions[n // 2],
                    card_w,
                    card_h,
                )
                if video_url:
                    shape.text_frame.paragraphs[0].runs[0].hyperlink.address = video_url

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
    for index, item in enumerate(SLIDES, 1):
        if item.get("divider"):
            cards.append(f'<section class="slide divider"><h1>{html.escape(item["title"])}</h1></section>')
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
                f'<a class="video-placeholder" href="{html.escape(item["video_link_url"], quote=True)}">'
                f'{html.escape(item["video_placeholder"])}</a>'
            )
        video_grid = ""
        if item.get("video_grid"):
            video_links = item.get("video_links", [])
            video_labels = item.get("video_link_labels", [])
            video_grid = '<div class="video-grid">' + "".join(
                (
                    f'<a class="video-card" href="{html.escape(video_links[n], quote=True)}">'
                    f'<strong>{html.escape(title)}</strong><span>Open: {html.escape(video_labels[n])}</span></a>'
                    if n < len(video_links) and video_links[n]
                    else f'<div class="video-card"><strong>{html.escape(title)}</strong>'
                    f'<span>Exact upload not identified</span></div>'
                )
                for n, title in enumerate(item["video_grid"])
            ) + "</div>"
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
            link = f'<a class="channel" href="{link_url}">{link_label}</a>'
        artifact_links = ""
        if item.get("artifact_links"):
            links = "".join(
                f'<a href="{html.escape(artifact["url"], quote=True)}">{html.escape(artifact["label"])}</a>'
                for artifact in item["artifact_links"]
            )
            artifact_links = f'<div class="artifact-links">{links}</div>'
        cards.append(
            f'<section class="slide{" full-bleed" if is_full_bleed(item) else ""}{" split" if item.get("media_split") else ""}">'
            f'<small>{index:02} · {html.escape(item.get("tag", "LEAD RUSH II"))}</small>'
            f'<h1>{html.escape(item["title"])}</h1><p class="subtitle">{html.escape(item.get("subtitle", ""))}</p>'
            f'{media}{split_media}{media_pair}{placeholder}{video_placeholder}{video_grid}{body_list}{link}{artifact_links}'
            f'<details><summary>Speaker notes</summary><p>{html.escape(item.get("notes", ""))}</p></details></section>'
        )
    document = """<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Lead Rush II — Development and AI Behavior</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#0d131c;color:#f2f5f9;font:18px/1.5 Aptos,Segoe UI,sans-serif}
.slide{min-height:100vh;padding:2vh 3vw;display:flex;flex-direction:column;justify-content:center;border-bottom:1px solid #293546;position:relative;isolation:isolate;overflow:hidden}
small{color:#ecb246;letter-spacing:.12em;text-transform:uppercase;font-size:1.05rem}h1{font-size:clamp(2.5rem,5vw,4.7rem);line-height:1.02;margin:.15em 0}
.subtitle{color:#a6b5c6;font-size:1.4rem;margin:.1em 0 .45em}.slide img{max-width:100%;max-height:78vh;object-fit:contain;align-self:center}
.full-bleed .full-bleed-image{position:absolute;inset:0;width:100%;height:100%;max-width:none;max-height:none;object-fit:cover;align-self:stretch;z-index:-1}
.full-bleed:before{content:"";position:absolute;z-index:0;inset:0 0 auto;height:23vh;background:rgba(13,19,28,.94)}
.full-bleed>*{position:relative;z-index:1}
.placeholder{min-height:50vh;border:2px dashed #ecb246;border-radius:16px;background:#182230;color:#f4d38e;display:flex;flex-direction:column;gap:1em;justify-content:center;align-items:center;text-align:center;padding:1.5em;font-size:1.8rem}
.media-note,.video-placeholder{position:absolute;z-index:1;bottom:3vh;left:50%;transform:translateX(-50%);border:1px solid #ecb246;border-radius:12px;background:#0d131c;color:#f4d38e;text-decoration:none;padding:.55em 1em;text-align:center;font-size:1.15rem;font-weight:bold}
.video-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:.7rem}
.video-card{min-height:23vh;border:2px dashed #ecb246;border-radius:16px;background:#182230;color:#f4d38e;text-decoration:none;display:flex;flex-direction:column;gap:.5em;justify-content:center;align-items:center;text-align:center;padding:1em;font-size:1.3rem}
.video-card span{font-size:.85em;color:#a6b5c6}
.artifact-links{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:.5rem 1rem;margin-top:.4rem}
.artifact-links a{border:1px solid #49566a;border-radius:10px;padding:.45em .7em;text-decoration:none;font-size:1rem}
a{color:#ecb246}.channel{margin-top:.5em}ul{font-size:clamp(1.7rem,2.4vw,2.5rem);line-height:1.25}details{margin-top:.6em;color:#a6b5c6}summary{cursor:pointer;color:#ecb246}
details p{max-width:70ch;color:#f2f5f9}.slide:nth-child(1){text-align:center}.slide:nth-child(1) ul{list-style:none;padding:0}
.divider{align-items:center;text-align:center;background:radial-gradient(ellipse at center,#1d2b3c 0,#0d131c 70%)}
.divider h1{font-size:clamp(3.5rem,8vw,7rem);margin:0}
.media-pair{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:2vw;align-items:center}.media-pair figure{margin:0;min-width:0;text-align:center}
.media-pair img{width:100%;max-height:68vh}.media-pair figcaption{font-size:1.5rem;font-weight:bold;color:#f2f5f9;margin-top:.25em}
.media-split{display:grid;grid-template-columns:minmax(0,1.05fr) minmax(17rem,.95fr);gap:2vw;align-items:center}
.media-split img{width:100%;max-height:72vh}.media-split ul{margin:0}
@media(max-width:760px){.media-pair,.media-split,.artifact-links{grid-template-columns:1fr}.slide{min-height:auto;overflow:visible}.full-bleed .full-bleed-image{position:relative;height:auto}.full-bleed:before{display:none}.media-note,.video-placeholder{position:static;transform:none;align-self:center}}
</style></head><body>""" + "".join(cards) + "</body></html>"
    target = OUTPUT / "index.html"
    target.write_text(document, encoding="utf-8")
    return target


if __name__ == "__main__":
    print(f"Built {build_pptx()}")
    print(f"Built {build_html()}")

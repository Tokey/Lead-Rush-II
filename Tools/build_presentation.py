#!/usr/bin/env python3
"""Build the editable PowerPoint and animated HTML presentation from local media."""

from __future__ import annotations

import html
from pathlib import Path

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
        "video_links": [None, LEAD_RUSH_GAMEPLAY_URL, None, None],
        "video_link_labels": [None, "Lead Rush - Gameplay Video", None, None],
        "link": CHANNEL_URL,
        "link_url": LEAD_RUSH_PLAYLIST_URL,
        "link_label": "Full Lead Rush playlist",
        "tag": "BEFORE LR2",
        "notes": "These are the earlier versions together. I found the Lead Rush playlist and verified the gameplay video. I have not matched the Init, attribute scaling, or HDRP versions to exact uploads yet, so I left those tiles for me to fill in instead of guessing.",
    },
    {
        "title": "Lead Rush II: Gameplay",
        "subtitle": "A match in progress",
        "media": "gameplay_combat.gif",
        "tag": "GAMEPLAY",
        "notes": "This is the game we are talking about today. Let the gameplay play for a moment before I start explaining anything. I want people to see the movement, shooting, and pace first.",
    },
    {
        "title": "What's in Lead Rush II?",
        "subtitle": "Maps • guns • modes • bots",
        "media": "gameplay_saltworks.png",
        "tag": "LR2",
        "notes": "There is a lot going on underneath the match: the maps, guns, animation, HUD, bot behavior, and test modes. I will focus on the pieces that explain how the project grew.",
    },
    {
        "title": "How I Used AI to Build Lead Rush II",
        "subtitle": "Each one had a different job",
        "media": "bot/ai-4agent-workflow.gif",
        "tag": "HOW I BUILT IT",
        "notes": "I wrote the prompts, played the builds, and made the calls. The AI tools did different chunks of code and docs. They did not coordinate by magic; the shared board was how they knew what the others had done.",
    },
    {
        "title": "How Each AI Performed",
        "subtitle": "Work • bugs • score",
        "media": "../AI_Collaboration/figures/contribution_score_dark.png",
        "tag": "AI WORK AND BUGS",
        "notes": "This is the project score, not a clean model-versus-model test. It gives points for bug catches, ideas, and finished work. The next slide shows why Claude ends up with more points.",
    },
    {
        "title": "Why Claude's Score Is Higher",
        "subtitle": "Bug catches and ideas add up",
        "media": "../AI_Collaboration/figures/score_breakdown_by_component_dark.png",
        "tag": "WHY THE SCORES DIFFER",
        "notes": "Claude's 195.9 points include 182 for bug finds, 32 for suggestions, and 45 for task credit, minus 63.1 in defect penalties. I did more coordinating and reviewing with Claude, so the score rewards that role. This is not proof that Claude is generally better.",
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
        "subtitle": "It can be slow or hit a limit",
        "media": "llm/llm_match_replay.gif",
        "tag": "LLM GAMEPLAY",
        "notes": "Show the match first, then explain the delay and the limits. The LLM is not a free upgrade: requests can fail or arrive late, so the normal bot logic still matters.",
    },
    {
        "title": "Experiments",
        "subtitle": "Set up a test",
        "media": "lobby_experiments_tab.png",
        "tag": "UI",
        "notes": "This section is where I set up comparisons and look at the results. Each experiment can still be set to play or spectate. I can show one example of a test I ran and what question I wanted it to answer.",
    },
    {
        "title": "Skirmish",
        "subtitle": "Set up a match and play",
        "media": "lobby_skirmish_tab.png",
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
        "subtitle": "Set up a match and watch it",
        "media": "updates/2026-11-19/lobby_aivsai.jpg",
        "placeholder": "Replace with the new SPECTATE menu capture",
        "tag": "NEW SECTION",
        "notes": "Spectate now uses the same match setup as Skirmish: I can pick the mode, map, rules, bot count, type, difficulty, and team, then watch instead of playing. I can also set the debug HUD, spectator camera, and telemetry before the match. Experiments still has its own Spectate option. I need a new screenshot from Unity because the old image does not show this setup.",
    },
    {
        "title": "AI vs AI",
        "subtitle": "Watch what the bots do",
        "media": "updates/2026-11-19/aivsai_chase.gif",
        "tag": "AI vs AI",
        "notes": "While watching, I can ask: did they see the target, did they pick a useful route, and did they use cover? The point is to make a better decision about what to change next.",
    },
    {
        "title": "What I Change Next",
        "subtitle": "Watch • change one thing • compare",
        "media": "bot/ctf-and-chat.gif",
        "tag": "THE LOOP",
        "notes": "This is the loop I want to show: spot one behavior, change one thing, and compare the next run. That keeps the work grounded in what the bots actually do.",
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
]


def set_background(slide) -> None:
    fill = slide.background.fill
    fill.solid()
    fill.fore_color.rgb = RGBColor(13, 19, 28)


def add_text(slide, text: str, x, y, w, h, size: int, color, bold=False) -> None:
    box = slide.shapes.add_textbox(x, y, w, h)
    frame = box.text_frame
    frame.clear()
    frame.word_wrap = True
    frame.vertical_anchor = MSO_ANCHOR.MIDDLE
    paragraph = frame.paragraphs[0]
    paragraph.text = text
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


def add_placeholder(slide, text: str, x, y, w, h):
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
    p.font.size = Pt(22)
    p.font.bold = True
    p.font.color.rgb = RGBColor(244, 211, 142)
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
        add_text(slide, item.get("tag", "LEAD RUSH II"), Inches(0.7), Inches(0.25), Inches(5.8), Inches(0.35), 11, accent, True)
        add_text(slide, item["title"], Inches(0.7), Inches(0.65), Inches(11.9), Inches(0.65), 29, white, True)
        add_text(slide, item.get("subtitle", ""), Inches(0.72), Inches(1.28), Inches(11.8), Inches(0.4), 16, muted)

        media_path = MEDIA / item["media"] if item.get("media") else None
        if media_path and media_path.exists():
            fit_picture(slide, media_path, Inches(0.7), Inches(1.85), Inches(11.95), Inches(4.85))
        elif media_path:
            add_placeholder(slide, f"Missing media: {media_path.name}", Inches(0.8), Inches(2), Inches(11.7), Inches(4.2))
        if item.get("placeholder"):
            add_placeholder(slide, item["placeholder"], Inches(2.1), Inches(2.25), Inches(9.2), Inches(3.35))

        if item.get("video_grid"):
            card_w, card_h = Inches(5.7), Inches(1.75)
            x_positions = (Inches(0.85), Inches(6.78))
            y_positions = (Inches(2.0), Inches(4.0))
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
            box = slide.shapes.add_textbox(Inches(1.0), Inches(2.0), Inches(11.2), Inches(3.7))
            frame = box.text_frame
            frame.clear()
            frame.word_wrap = True
            for n, line in enumerate(item["body"]):
                paragraph = frame.paragraphs[0] if n == 0 else frame.add_paragraph()
                paragraph.text = line
                paragraph.font.name = "Aptos"
                paragraph.font.size = Pt(27 if len(item["body"]) < 4 else 23)
                paragraph.font.color.rgb = white
                paragraph.space_after = Pt(18)

        if item.get("link"):
            link_url = item.get("link_url", CHANNEL_URL)
            link_box = slide.shapes.add_textbox(Inches(0.85), Inches(6.5), Inches(11.6), Inches(0.4))
            p = link_box.text_frame.paragraphs[0]
            p.text = item.get("link_label", f"Channel: {CHANNEL_URL}")
            p.font.name = "Aptos"
            p.font.size = Pt(13)
            p.font.color.rgb = accent
            p.runs[0].hyperlink.address = link_url

        add_text(slide, f"{index:02} / {len(SLIDES):02}", Inches(11.45), Inches(7.02), Inches(1.1), Inches(0.25), 10, muted)
        slide.notes_slide.notes_text_frame.text = item.get("notes", "")

    target = OUTPUT / "Lead_Rush_II_Presentation.pptx"
    prs.save(target)
    return target


def build_html() -> Path:
    OUTPUT.mkdir(parents=True, exist_ok=True)
    cards = []
    for index, item in enumerate(SLIDES, 1):
        media = ""
        if item.get("media"):
            media_path = MEDIA / item["media"]
            if media_path.exists():
                relative = Path("..") / "Media" / Path(item["media"])
                media = f'<img src="{html.escape(relative.as_posix())}" alt="{html.escape(item["title"])}">'
        placeholder = ""
        if item.get("placeholder"):
            link = f'<a href="{CHANNEL_URL}">Open @Tokey35</a>' if item.get("link") else ""
            placeholder = f'<div class="placeholder">{html.escape(item["placeholder"])}{link}</div>'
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
        link = ""
        if item.get("link"):
            link_url = html.escape(item.get("link_url", CHANNEL_URL), quote=True)
            link_label = html.escape(item.get("link_label", "Tokey35 YouTube channel"))
            link = f'<a class="channel" href="{link_url}">{link_label}</a>'
        cards.append(
            f'<section class="slide"><small>{index:02} · {html.escape(item.get("tag", "LEAD RUSH II"))}</small>'
            f'<h1>{html.escape(item["title"])}</h1><p class="subtitle">{html.escape(item.get("subtitle", ""))}</p>'
            f'{media}{placeholder}{video_grid}<ul>{body}</ul>{link}'
            f'<details><summary>Speaker notes</summary><p>{html.escape(item.get("notes", ""))}</p></details></section>'
        )
    document = """<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Lead Rush II — unfinished presentation</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#0d131c;color:#f2f5f9;font:18px/1.5 Aptos,Segoe UI,sans-serif}
.slide{min-height:100vh;padding:5vh 7vw;display:flex;flex-direction:column;justify-content:center;border-bottom:1px solid #293546}
small{color:#ecb246;letter-spacing:.12em;text-transform:uppercase}h1{font-size:clamp(2rem,5vw,4rem);line-height:1.05;margin:.35em 0}
.subtitle{color:#a6b5c6;font-size:1.2rem;margin:.2em 0 1.2em}.slide img{max-width:100%;max-height:65vh;object-fit:contain;align-self:center}
.placeholder{min-height:42vh;border:2px dashed #ecb246;border-radius:16px;background:#182230;color:#f4d38e;display:flex;flex-direction:column;gap:1em;justify-content:center;align-items:center;text-align:center;padding:2em;font-size:1.4rem}
.video-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:1rem}
.video-card{min-height:20vh;border:2px dashed #ecb246;border-radius:16px;background:#182230;color:#f4d38e;text-decoration:none;display:flex;flex-direction:column;gap:.5em;justify-content:center;align-items:center;text-align:center;padding:1.5em}
.video-card span{font-size:.85em;color:#a6b5c6}
a{color:#ecb246}.channel{margin-top:1em}ul{font-size:1.25rem}details{margin-top:1em;color:#a6b5c6}summary{cursor:pointer;color:#ecb246}
details p{max-width:70ch;color:#f2f5f9}.slide:nth-child(1){text-align:center}
</style></head><body>""" + "".join(cards) + "</body></html>"
    target = OUTPUT / "index.html"
    target.write_text(document, encoding="utf-8")
    return target


if __name__ == "__main__":
    print(f"Built {build_pptx()}")
    print(f"Built {build_html()}")

![Cronk dozing off, chilling and reading his picture book](docs/media/hero.webp)

# Cronk

**Your vibe coding buddy.** Cronk is a free and open source desktop pet for Mac and Windows, with 79 custom animations. He lives on your desktop while you code with Claude Code or Codex. He doesn't do much, and that's kind of the point: he chills with you, reads his book, falls asleep when you stop for a bit, and warns you when an agentic session needs your input.

**[Download for Mac](../../releases/latest/download/Cronk-Mac.zip)** · **[Download for Windows](../../releases/latest/download/Cronk-Windows.zip)** · [Watch the 36 s film](../../releases/latest)

## What he does

| Pick him up | He'll warn you | Stop for a bit, he naps |
| --- | --- | --- |
| ![Cronk held up by his arm on the desktop](docs/media/loop-pickup.webp) | ![Cronk holding up his "need ur OK!" sign, then marching with it](docs/media/loop-sign.webp) | ![Cronk lying down for a nap](docs/media/loop-nap.webp) |

- **He chills with you.** He breathes, blinks and fidgets, and every few minutes he gets into something bigger: reading his picture book, sweeping crumbs, shadow boxing, skipping rope, chasing his tail. He naps on his own and sleeps while you're away.
- **He reacts to your sessions.** A long turn ends with a proud "done! ♥" on his sign, and a new chat gets a little celebration.
- **He warns you when a session needs you.** He writes it on his cardboard sign ("need ur OK!", "a question!", with the project's name underneath) and holds it up. Leave him waiting and he points at it, then marches with it like a protest sign. He has quite a temper ^^
- **You can pick him up.** Grab him by the belly, an arm or his tail and carry him wherever you like.
- **He eats berries.** Right-click him → **Give Cronk a berry**, and he catches it every time.
- **He stays on your computer.** He reads your session transcripts locally and never sends anything anywhere.

## Get Cronk

**Mac:** macOS 13 or later, Apple silicon or Intel.

1. Download **Cronk-Mac.zip** and unzip it.
2. Move **Cronk** to your Applications folder and open it. He shows up at the bottom right of your screen.
3. He isn't notarized yet, so the first time macOS says it can't verify the developer. Open **System Settings → Privacy & Security**, scroll down, click **Open Anyway** and confirm. You only do this once.

His session reader uses the Python that comes with Apple's command line tools. If you use git you already have them, otherwise macOS offers to install them the first time.

**Windows:** 64-bit Windows 10 or 11. Nothing else to install: his session reader is built in.

1. Download **Cronk-Windows.zip** and unzip it wherever you keep your apps. Keep the `art` and `fonts` folders beside **Cronk.exe**.
2. Open **Cronk.exe**. He shows up at the bottom right of your main screen.
3. He isn't signed yet, so SmartScreen may say it protected your PC. Click **More info → Run anyway**. You only do this once.

To have him start with Windows, put a shortcut to Cronk.exe in your Startup folder (Win+R, then `shell:startup`).

## Make him yours

Use him as is, or turn him into your first, or next, vibe coding project. Open this repo in your coding agent and ask for what you want:

- "Make him nap more."
- "Add a line to his sign when my tests pass."
- "Make him dance to the music I'm playing."
- "Teach him to notice my other coding agent."

[AGENTS.md](AGENTS.md) gives your agent the map: where each behaviour lives, how to build and test both apps, and how new animations are made.

Built something cool? Keep it in your fork and show it off with **#CronkMods** in [Discussions](https://github.com/waltwildwest/cronk/discussions). Bug fixes and ports (Linux, another coding agent) are welcome as pull requests: see [CONTRIBUTING.md](CONTRIBUTING.md).

## What he hears, and what stays on your computer

Cronk follows your Claude Code, Codex and Hermes Agent sessions on this computer, including Claude Code sessions in the Claude desktop app. A question from an agent brings out his sign, a finished turn gets a "done!" and a new chat gets a little hop. When two projects are waiting he cycles through them, and he puts the sign away once you've answered.

For approval prompts, right-click him → **Connect project approval alerts…** and pick the project. That adds a small hook to the project's Claude Code and Codex settings, which tells Cronk through a local socket when a session is waiting for your OK. It stays silent when Cronk isn't running, so it never gets in your agent's way. Codex asks you to review new hooks in `/hooks`. If you move the app, connect each project again from where it is now: the new hooks replace the old ones. To remove a project's hooks, run `/usr/bin/python3 Cronk.app/Contents/Resources/tools/connect.py --remove "/path/to/project"` on the Mac, or `Cronk.exe --disconnect "C:\path\to\project"` on Windows.

**Hermes Agent** works the same way, through its shell hooks: right-click him → **Connect Hermes alerts…**. That adds Cronk's hook to every Hermes profile's `config.yaml` and approves it in the profile's `shell-hooks-allowlist.json` (Hermes's desktop app never asks about hooks, so an unapproved one would be skipped). His sign shows the profile's name, and subagents and kanban workers don't move him. To remove the hooks, run `/usr/bin/python3 Cronk.app/Contents/Resources/tools/connect.py --hermes --remove` on the Mac, or `Cronk.exe --disconnect-hermes` on Windows. On Windows, start Cronk normally, not with "Run as administrator": Windows doesn't let ordinary programs, hooks included, talk to an app running as administrator.

Everything happens locally. He reads the transcripts on your machine and never sends your prompts, your code or your usage anywhere.

## Living with him

| Do this | And Cronk |
| --- | --- |
| Hover while he sits | spots your cursor, cranes his neck and cocks his head |
| Click | gets a pat: he squishes and leans into it. During an alert, a pat calms him down until you answer |
| Press and drag any part of him | dangles from wherever you grabbed him. Let go and he lands, and remembers the spot |
| Swipe sideways over him with two fingers (on Windows: your touchpad's sideways scroll, or a tilting mouse wheel) | waves and scoots out of sight. A new request sends him racing back |
| Right-click → **Give Cronk a berry** | catches a berry thrown from your cursor |
| Right-click → **Size** | goes Pocket, Classic or Chonky |
| Right-click → **Quiet for an hour** | keeps his sign at his feet: no pointing or marching for an hour |
| Right-click → **Let Cronk go home** | waves and leaves. Call him back from his icon in the menu bar (Mac) or the tray (Windows), or open the app again |

Hold ⌥ Option on the Mac, or Alt on Windows, while you right-click him to preview his sign, his comeback sprint and his calm life at high speed, and to find **Quit Cronk**. His menu bar or tray icon has **Quit Cronk** too (on Windows a left or right click opens it; if Windows tucks the icon under the **^** arrow, drag it onto the taskbar to keep it in view). He never adds himself to your login items or startup apps.

## Build from source

**Mac:** macOS 13 or later and Apple's command line tools.

```sh
./build.sh
open dist/Cronk.app
/usr/bin/python3 -B -m unittest discover -s tests   # the checks
```

**Windows:** the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
powershell -ExecutionPolicy Bypass -File windows/publish.ps1 -Zip   # windows/artifacts/Cronk, and Cronk-Windows.zip
dotnet test windows/Cronk.sln   # the checks
```

[AGENTS.md](AGENTS.md) has the rest: every check, where things live and how to change them.

## How he's made

Cronk started life as Croco, the creature from my Creature Animation Workshop. Each of his 79 animations was keyed on his 3D rig with the workshop's agent workflow, then baked in Godot into the sprite sheets in `art/`: the reading, the workouts, the way he dangles when you pick him up, the handwriting on his sign. The rig itself comes with the workshop, so the repo builds from the baked art.

If you'd like to animate a creature like him, the workshop is on Patreon: **[learn to animate any creature](https://www.patreon.com/afterthewind/posts/drop-01-animate-176301824)**.

## License

The code is GPL-3.0. Cronk (the workshop's Croco) and all of his art are CC BY-NC-SA 4.0: free to use and remix non-commercially, with credit, under the same license. The handwriting font keeps its SIL Open Font License. [LICENSES.md](LICENSES.md) says which files fall under which.

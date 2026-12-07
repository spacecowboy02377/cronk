# Working on Cronk

This guide is for coding agents (Claude Code, Codex, Cursor…) and for people who want to make Cronk their own: change what he does, add a feature, or port him. Read it before you change anything. What comes back to this repo by pull request (fixes and ports) and what lives in your fork (your mods) is in [CONTRIBUTING.md](CONTRIBUTING.md).

## What he is

Cronk is a desk pet for macOS and Windows. Four parts:

1. **The Mac app** (`Sources/`, Swift and AppKit, no Xcode project). A borderless floating window plays sprite sheets of him, frame by frame, and decides what he does next.
2. **The session reader** (`bridge/companion.py`, Python standard library only). The Mac app starts it. It follows Claude Code and Codex transcripts on this computer and prints one JSON line per update (waiting requests, busy, finished turns, new chats). Nothing leaves the computer.
3. **The Windows app** (`windows/`, C# and .NET 10, WinForms and SkiaSharp). The same pet, ported from the Swift and the Python: see [The Windows app](#the-windows-app).
4. **The animation pipeline** (`tools/`). Poses are keyed in Python, run through a 3D rig, baked in Godot to the sprite sheets in `art/`. You only need it to make new animations; both apps build from the checked-in `art/`.

## Build, run, test

```sh
./build.sh                       # builds dist/Cronk.app (TAMAGOCODE_UNIVERSAL=1 for Apple silicon + Intel)
open dist/Cronk.app              # quit the running copy first to see changes
/usr/bin/python3 -B -m unittest discover -s tests   # reader, relay and pipeline checks (rig tests skip without the rig)
sh tests/check-calm.sh           # his calm-life scheduler, pure and fast
tests/check-sign.sh              # the sign's words, layout and handwriting
./build.sh && tests/check-motion.sh   # the real app, headless-ish: opens test windows, takes 2-3 minutes
```

To quit and relaunch the app from a terminal:

```sh
osascript -e 'tell application id "studio.tamagocode.croco" to quit'; open dist/Cronk.app
```

Keep every check green. Write the failing check first, watch it fail, then make it pass: most of his behaviour is pinned by a check in `tests/motion/main.swift` or `tests/calm/main.swift`.

## Where things live

| You want to change… | Look in |
| --- | --- |
| What he does next (a berry he's catching first, then alerts, celebrations, pats, then calm life) | `Sources/Companion.swift`, `chooseNext()` |
| His rhythm: how often he fidgets, does something bigger, reads, naps | `Sources/CalmLife.swift`, `CalmTiming` (the one place for timings) |
| Which idle routines he picks and how they are grouped | `Sources/IdleLife.swift` (`CalmGroup`, `IdleRepertoire`) |
| Activities he sticks with (reading: start, middles, finish) | `ActivityFamily` / `ActivityRun` in `Sources/CalmLife.swift` |
| The sign: when it shows, points, marches | `Sources/SignLadder.swift` |
| What the sign says ("need ur OK!", "done! ♥") | `Sources/SignMessages.swift` |
| The handwriting and how text fits the board | `Sources/SignFont.swift`, `SignLayout.swift`, `SignProjection.swift`, `MarkerBrush.swift` |
| The right-click menu, the menu bar icon, going home, the reader process | `Sources/Desktop.swift` |
| Picking him up and the skin warp | `Sources/BellyDrag.swift`, `Sources/DragWarp.c` |
| His app icon and menu bar icon | `tools/bake-icon.sh` renders the shots in `tools/icon_shots.json` from his rig; `tools/app_icon.py` puts the render on Apple's icon layout and writes `art/Croco.icns`; `tools/menubar_icon.py` cuts `art/MenuBarIcon.png` (replace that file to change the menu bar icon) |
| Giving him a berry | `giveBerry(from:)`, `treatShot(from:catching:)` and `treatFlight()` in `Sources/Companion.swift`, the solved arc in `BerryShot` (`Sources/DeskMotion.swift`), the flying berry's window in `Sources/BerryDesk.swift` |
| Loading sheets and props, drawing him with props | `Sources/Art.swift`, `PropArt.swift`, `IdleStage.swift`, `IdleHandProps.swift` |
| Which sessions he hears, a new agent tool | `bridge/companion.py` (`candidates`, `Watcher`, `Companion`) and `bridge/relay.py` for hook events |
| Project approval hooks | `tools/connect.py` |
| Hermes Agent: its hooks as Claude's, connecting its profiles | `hermes()` in `bridge/relay.py`; `tools/hermes_hooks.py` (`connect.py --hermes`); on Windows `HermesHook.cs`, `HermesConnector.cs` |

`art/clips.json` lists every clip: frames, fps, and for routines their family, whether he is seated, and their beat timing. 79 clips ship today.

## Common changes

- **Make him calmer or busier:** change the ranges in `CalmTiming.live`. The calm checks pin their meaning, so update them with intent.
- **New sign words:** add them in `SignMessages.swift`. `tests/check-sign.sh` checks they fit and read well.
- **Support another coding agent:** teach `bridge/companion.py` to find and parse its transcripts, with a test in `tests/test_companion.py`. The app only needs the JSON it already gets.
- **Reuse existing animation:** routines, activity pieces and transitions are all clips in `clips.json`; new behaviour can recombine them without baking anything.

## New animations

The pipeline needs the creature rig, which isn't in this repo: it comes with Walter's [Creature Animation Workshop](https://www.patreon.com/afterthewind/posts/drop-01-animate-176301824) (Croco is the workshop's creature). With it:

```sh
CROCO_EXAMPLE=/path/to/workshop/example python3 -B -m unittest discover -s tests
CROCO_CLIPS=Clip_A,Clip_B sh tools/bake-art.sh /path/to/workshop/example   # bakes only those clips; needs Godot 4.7, NumPy, Pillow
```

A routine is a Python function in `tools/idle_life.py` registered with `@routine(name, title, family, seated, frames)` (60 Hz beats), plus a timing entry in `tools/idle_timing.py`. It must start and end in his seated or standing rest pose, or chain into the next piece's pose (see the reading pieces and `ReadChain` in `tests/test_paw_grip.py`). The bake refuses poses where his paws cut into his body.


## The Windows app

A native Windows app (C#/.NET 10, WinForms, SkiaSharp) lives in `windows/`, beside the Mac app. Its behaviour and constants are ported from the Swift sources and the Python reader, so the two apps act the same: a change to what he does belongs in both (`windows/src/Cronk.Core` holds the ported logic and the session reader, `windows/src/Cronk.App` the window and menus).


```powershell
dotnet test windows/Cronk.sln                                          # the ported checks (Cronk.Core.Tests)
powershell -ExecutionPolicy Bypass -File windows/publish.ps1 [-Zip]   # windows/artifacts/Cronk: Cronk.exe with art/ and fonts/ beside it, and Cronk-Windows.zip
```

On Windows, project approval hooks run `Cronk.exe --relay` (a local named pipe instead of the Mac's Unix socket) and `Cronk.exe --disconnect "<project>"` removes them. Hermes Agent's hooks run `Cronk.exe --relay Hermes`, and `Cronk.exe --disconnect-hermes` removes them from every profile. `windows/SYNCED` records the Mac commit the Windows app last caught up with.

## Porting to Linux (or another shell)

Help is very welcome, and a port comes back to this repo by pull request. What carries over as is:

- the sprite sheets and `clips.json`;
- the prop plates in `art/props`;
- the session reader (point it at the platform's Claude Code and Codex folders).

What needs a new shell:

- a transparent, always-on-top, click-through-except-on-him window;
- frame playback at 60 fps;
- the decision logic in `Companion.swift`, `CalmLife.swift`, `IdleLife.swift` and `SignLadder.swift`, which is plain logic and ports directly (`windows/src/Cronk.Core` is a second reference, already ported once);
- the sign's handwriting renderer.

## Rules of the house

- No speech bubble: the sign is the only thing he writes.
- Don't commit `dist/` or `.build/`.
- The code is GPL-3.0. Cronk's art is CC BY-NC-SA 4.0. See `LICENSES.md`.

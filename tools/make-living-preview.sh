#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
swiftc -O -module-cache-path .build/ModuleCache Sources/Art.swift Sources/PropArt.swift Sources/Flipbook.swift Sources/DeskMotion.swift Sources/IdleStage.swift Sources/IdleHandProps.swift Sources/IdleLife.swift tools/living/main.swift -o .build/living-preview
.build/living-preview dist/Cronk.app/Contents/Resources/art preview/Croco-at-home.mp4 "$(command -v ffmpeg)"
.build/living-preview dist/Cronk.app/Contents/Resources/art preview/Croco-three-takes.mp4 "$(command -v ffmpeg)" ShadowBox TailChase PawWash
.build/living-preview dist/Cronk.app/Contents/Resources/art preview/Croco-idle-gags.mp4 "$(command -v ffmpeg)" Hello CheekScratch WallBall ChinRest DustOff TippyToes BellyPat NoseBalance SnoutWipe Patrol SkyToss ToeCheck Hiccups ScentCheck Dribble Yawn
.build/living-preview dist/Cronk.app/Contents/Resources/art preview/Croco-first-look.mp4 "$(command -v ffmpeg)" --first-look
.build/living-preview dist/Cronk.app/Contents/Resources/art preview/Croco-props.mp4 "$(command -v ffmpeg)" ChinRest ShadowBox DustOff

.build/living-preview dist/Cronk.app/Contents/Resources/art preview/Croco-sweep-and-box.mp4 "$(command -v ffmpeg)" DustOff ShadowBox

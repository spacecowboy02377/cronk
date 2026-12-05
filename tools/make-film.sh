#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
app=dist/Cronk.app/Contents/Resources
swiftc -O -module-cache-path .build/ModuleCache -import-objc-header Sources/DragWarp.h .build/drag-warp.o Sources/Art.swift Sources/PropArt.swift Sources/Flipbook.swift Sources/DeskMotion.swift Sources/IdleStage.swift Sources/IdleHandProps.swift Sources/BellyDrag.swift tools/film/main.swift -o .build/film
.build/film "$app/art" preview/Croco-on-call.mp4 "$(command -v ffmpeg)"
.build/film "$app/art" preview/Croco-pickups.mp4 "$(command -v ffmpeg)" --pickups

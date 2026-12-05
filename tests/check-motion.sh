#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
swiftc -O -module-cache-path .build/ModuleCache -import-objc-header Sources/DragWarp.h .build/drag-warp.o Sources/Art.swift Sources/PropArt.swift Sources/Flipbook.swift Sources/DeskMotion.swift Sources/IdleStage.swift Sources/IdleHandProps.swift Sources/IdleLife.swift Sources/CalmLife.swift Sources/BellyDrag.swift Sources/BerryDesk.swift Sources/Companion.swift Sources/Desktop.swift Sources/SignFont.swift Sources/SignLayout.swift Sources/SignProjection.swift Sources/MarkerBrush.swift Sources/SignLadder.swift Sources/SignMessages.swift tests/motion/AlertChecks.swift tests/motion/main.swift -o .build/check-motion
.build/check-motion dist/Cronk.app/Contents/Resources/art

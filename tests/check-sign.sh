#!/bin/sh
# Pure checks for the sign's handwriting, layout, projection and ladder.
set -eu
cd "$(dirname "$0")/.."
mkdir -p .build/ModuleCache
swiftc -O -module-cache-path .build/ModuleCache Sources/SignFont.swift Sources/SignLayout.swift \
    Sources/SignProjection.swift Sources/MarkerBrush.swift Sources/SignLadder.swift Sources/SignMessages.swift tests/sign/main.swift -o .build/check-sign
.build/check-sign fonts art

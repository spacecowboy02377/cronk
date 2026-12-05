#!/bin/sh
# Pure checks for Croco's calm life scheduler.
set -eu
cd "$(dirname "$0")/.."
mkdir -p .build/ModuleCache
swiftc -O -module-cache-path .build/ModuleCache Sources/CalmLife.swift tests/calm/main.swift -o .build/check-calm
.build/check-calm

#!/bin/sh
set -eu
cd "$(dirname "$0")"
mkdir -p .build dist
stage=$(mktemp -d .build/bundle.XXXXXX)
app="$stage/Cronk.app/Contents"
mkdir -p "$app/MacOS" "$app/Resources/art" "$app/Resources/bridge" "$app/Resources/tools" .build/ModuleCache
clang -O3 -mmacosx-version-min=13.0 -c Sources/DragWarp.c -o .build/drag-warp.o
# TAMAGOCODE_UNIVERSAL=1 builds for Apple silicon and Intel in one app (the downloadable release).
if [ -n "${TAMAGOCODE_UNIVERSAL:-}" ]; then
    for arch in arm64 x86_64; do
        clang -O3 -arch "$arch" -mmacosx-version-min=13.0 -c Sources/DragWarp.c -o ".build/drag-warp-$arch.o"
        swiftc -import-objc-header Sources/DragWarp.h ".build/drag-warp-$arch.o" -swift-version 5 -target "$arch-apple-macosx13.0" -module-cache-path .build/ModuleCache -O Sources/*.swift -o ".build/Tamagocode-$arch"
    done
    lipo -create .build/Tamagocode-arm64 .build/Tamagocode-x86_64 -output "$app/MacOS/Cronk"
else
    swiftc -import-objc-header Sources/DragWarp.h .build/drag-warp.o -swift-version 5 -target "$(uname -m)-apple-macosx13.0" -module-cache-path .build/ModuleCache -O Sources/*.swift -o "$app/MacOS/Cronk"
fi
cp Info.plist "$app/Info.plist"
if [ -n "${TAMAGOCODE_WORKSHOP_URL:-}" ]; then
    plutil -insert WorkshopURL -string "$TAMAGOCODE_WORKSHOP_URL" "$app/Info.plist"
fi
swiftc -O -module-cache-path .build/ModuleCache tools/pack.swift -o .build/pack
.build/pack art .build/cooked
ditto .build/cooked "$app/Resources/art"
ditto art/props "$app/Resources/art/props"
ditto art/grip "$app/Resources/art/grip"
ditto art/sign "$app/Resources/art/sign"
ditto art/fx "$app/Resources/art/fx"
ditto fonts "$app/Resources/fonts"
cp art/clips.json "$app/Resources/art/"
cp art/MenuBarIcon.png "$app/Resources/art/"
cp art/Croco.icns "$app/Resources/"
cp bridge/companion.py bridge/relay.py "$app/Resources/bridge/"
cp tools/connect.py "$app/Resources/tools/"
codesign --force --sign - "${app%/Contents}"
# Swap the complete signed bundle only after every asset and the reader are ready.
/usr/bin/python3 - "$stage" <<'PYTHON'
import ctypes, os, pathlib, shutil, sys
stage = pathlib.Path(sys.argv[1])
new, installed = stage / "Cronk.app", pathlib.Path("dist/Cronk.app")
if installed.exists():
    libc = ctypes.CDLL(None, use_errno=True)
    if libc.renamex_np(os.fsencode(new), os.fsencode(installed), 2) != 0:  # RENAME_SWAP
        raise OSError(ctypes.get_errno(), "Could not replace the app bundle")
else:
    new.rename(installed)
shutil.rmtree(stage)
PYTHON

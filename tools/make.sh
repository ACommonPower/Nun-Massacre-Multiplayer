#!/bin/bash
# make.sh: builds the two downloads -> dist/Nun Massacre Multiplayer <ver> (Mac).zip and (Windows).zip.  Run on a Mac.
# Needs clang and the .NET SDK 8, and these folders:
#   MANAGED   the game's Managed folder (Nun Massacre.app/Contents/Resources/Data/Managed)
#   BEPMAC, BEPWIN   BepInEx 5.4.23.6, unzipped: macos_x64 and win_x64
#   DOORSTOP  libdoorstop.dylib for macOS 10.13, built with tools/doorstop.sh
#   STEAM     Steamworks.NET-Standalone 2025.165.0, unzipped
#   CONCENTUS  Concentus.dll, built with tools/concentus (only the first time)
set -e; cd "$(dirname "$0")/.."; root="$PWD"
ver=$(sed -n 's/.*const string Version = "\([0-9.]*\)".*/\1/p' src/Net/Session.cs); dotnet="${DOTNET:-dotnet}"
GAMEDIR="${GAMEDIR:-$BEPWIN}"
mkdir -p src/lib; cp "$STEAM/OSX-Linux-x64/Steamworks.NET.dll" src/lib/; [ -f src/lib/Concentus.dll ] || cp "$CONCENTUS" src/lib/
rm -rf dist; mkdir -p dist
( cd src && "$dotnet" build -c Release -p:GameDir="$GAMEDIR" -p:Managed="$MANAGED" 2>&1 | grep -E " error |Build succeeded" | sort -u )
common() { mkdir -p "$1"; cp src/bin/Release/net48/NunMP.dll src/lib/Concentus.dll "$1/"; mkdir -p "$1/licenses"; cp LICENSE "$1/licenses/NunMP.txt"; cp tools/concentus/LICENSE "$1/licenses/Concentus.txt"; cp THIRD-PARTY.md "$1/licenses/THIRD-PARTY.txt"; cp installer/licenses/* "$1/licenses/"; }

m="dist/Nun Massacre Multiplayer $ver (Mac)"; a="$m/Install.app/Contents"; r="$a/Resources"; mkdir -p "$a/MacOS" "$r/files/mod"
cp -R "$BEPMAC/BepInEx" "$DOORSTOP" "$r/files/mod/"; common "$r/files/mod/BepInEx/plugins/NunMP"
cp "$STEAM/OSX-Linux-x64/Steamworks.NET.dll" "$STEAM/OSX-Linux-x64/steam_api.bundle/Contents/MacOS/libsteam_api.dylib" "$r/files/mod/BepInEx/plugins/NunMP/"
clang -Os -arch arm64 -arch x86_64 -mmacosx-version-min=10.13 -framework CoreFoundation -o "$r/files/launcher" installer/mac/launcher.c
clang -fobjc-arc -Os -arch arm64 -arch x86_64 -mmacosx-version-min=10.13 -Wno-deprecated-declarations -framework Cocoa -o "$a/MacOS/Install" installer/mac/Window.m
sed "s/VERSION/$ver/g" installer/mac/Info.plist > "$a/Info.plist"; cp installer/mac/install.sh installer/art/banner.png installer/art/icon.icns "$r/"; chmod +x "$r/install.sh"; cp "installer/READ ME.txt" "$m/"; xattr -cr "$m"
codesign --force --sign - "$r/files/launcher" 2>/dev/null; codesign --force --deep --sign - "$m/Install.app" 2>/dev/null
( cd dist && ditto -c -k --norsrc --keepParent "$(basename "$m")" "$(basename "$m").zip" )

w="dist/Nun Massacre Multiplayer $ver (Windows)"; p="dist/win"; mkdir -p "$w" "$p"
cp -R "$BEPWIN/." "$p/"; rm -f "$p/changelog.txt"; common "$p/BepInEx/plugins/NunMP"
cp "$STEAM/Windows-x64/Steamworks.NET.dll" "$STEAM/Windows-x64/steam_api64.dll" "$p/BepInEx/plugins/NunMP/"
( cd "$p" && find . -name .DS_Store -delete && zip -qr -X ../mod.zip . )
( cd installer/windows && "$dotnet" build -c Release -p:Payload="$root/dist/mod.zip" -o "$root/dist/exe" 2>&1 | grep -E "error|Build succeeded" | sort -u; rm -rf obj bin )
cp "dist/exe/Install (Windows).exe" "$w/"; cp "installer/READ ME.txt" "$w/"
( cd dist && zip -qr -X "$(basename "$w").zip" "$(basename "$w")" )
rm -rf dist/win dist/exe dist/mod.zip; ls -la dist "$w" "$m"

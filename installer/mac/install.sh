#!/bin/bash
# Run by the window (Window.m); works in the Terminal too: install.sh ["/path/Nun Massacre.app"]
# Makes "Nun Massacre Multiplayer", a separate copy of your game with the co-op mod in it. Your own game is only read, never changed.
# Files:  the app  ->  /Applications (or your own Applications folder)
#         the mod  ->  ~/Library/Application Support/Nun Massacre Multiplayer
set -u
here="$(cd "$(dirname "$0")" && pwd)"; files="$here/files"
name="Nun Massacre Multiplayer"
home="${NUNMP_HOME:-$HOME/Library/Application Support/$name}"
quiet="${NUNMP_QUIET:-}"; ui="${NUNMP_UI:-}" # quiet: tests; ui: the window asks and tells
asm="Contents/Resources/Data/Managed/Assembly-CSharp.dll"
known="9b5cfa378a68347c8dc80ddeb7be0286dad58533" # Definitive Edition, Mac, 8 June 2022

stop() { echo; echo "  $1"; [ -z "$quiet$ui" ] && osascript -e 'on run a' -e 'display alert "Nun Massacre Multiplayer" message (item 1 of a) as critical' -e 'end run' "$1" >/dev/null 2>&1; exit 1; }
isgame() { [ -f "$1/$asm" ] && [ -f "$1/Contents/MacOS/Nun Massacre" ] && [ ! -f "$1/Contents/MacOS/$name" ]; }

echo; echo "  NUN MASSACRE MULTIPLAYER"; echo
[ -f "$files/launcher" ] || stop "Unzip the whole download first."

# 1. the game
game="${1:-}"
if [ -z "$game" ]; then
    while IFS= read -r a; do isgame "$a" && { game="$a"; break; }; done < <(
        ls -d /Applications/*.app "$HOME"/Applications/*.app /Applications/*/*.app "$HOME"/Library/Application\ Support/itch/apps/*/*.app "$HOME"/Downloads/*.app "$HOME"/Downloads/*/*.app "$HOME"/Desktop/*.app "$HOME"/Desktop/*/*.app "$here"/../*.app 2>/dev/null | grep -i "nun"
        mdfind 'kMDItemContentType == "com.apple.application-bundle" && kMDItemFSName == "*Nun Massacre*"cd' 2>/dev/null)
fi
if ! isgame "$game" && [ -n "$ui" ]; then echo "  Game not found. Choose OTHER GAME."; exit 3; fi
if ! isgame "$game" && [ -z "$quiet" ]; then
    game="$(osascript -e 'POSIX path of (choose file with prompt "Where is your Nun Massacre game?" of type {"com.apple.application-bundle"})' 2>/dev/null)"; game="${game%/}"
fi
isgame "$game" || stop "That is not Nun Massacre (Definitive Edition)."
echo "  Game:  $game"
[ "$(shasum "$game/$asm" | cut -d' ' -f1)" = "$known" ] || echo "NOTE  Other game version: it may not work."

# 2. where to
dir="${NUNMP_APPS:-/Applications}"; [ -w "$dir" ] || { dir="$HOME/Applications"; mkdir -p "$dir"; }
app="$dir/$name.app"; new="$dir/.$name.new"
if pgrep -f "$app/Contents/MacOS/" >/dev/null; then stop "Close Nun Massacre Multiplayer first."; fi

# 3. the copy (takes no extra space on a normal Mac disk)
echo "  Copying the game..."
rm -rf "$new"; cp -Rc "$game" "$new" 2>/dev/null || { rm -rf "$new"; cp -R "$game" "$new" || { rm -rf "$new"; stop "Could not copy the game. Is the disk full?"; }; }
cp "$files/launcher" "$new/Contents/MacOS/$name" && chmod +x "$new/Contents/MacOS/$name" || stop "Could not write to $dir."
p="$new/Contents/Info.plist"
plutil -replace CFBundleExecutable -string "$name" "$p"
plutil -replace CFBundleIdentifier -string "nunmp.NunMassacreMultiplayer" "$p"
plutil -replace CFBundleName -string "$name" "$p"
plutil -replace NSMicrophoneUsageDescription -string "So your friends can hear you when you talk in the game." "$p"
plutil -replace NSLocalNetworkUsageDescription -string "To connect you with your friends." "$p"
xattr -cr "$new" 2>/dev/null
codesign --force --sign - --identifier nunmp.NunMassacreMultiplayer "$new/Contents/MacOS/Nun Massacre" >/dev/null 2>&1 && codesign --force --sign - "$new" >/dev/null 2>&1 || { rm -rf "$new"; stop "Could not prepare the copy (signing failed)."; }

# 4. the mod (your settings from an earlier install stay)
echo "  Adding multiplayer..."
mkdir -p "$home/BepInEx/plugins" && rm -rf "$home/BepInEx/core" "$home/BepInEx/cache" "$home/BepInEx/plugins/NunMP" && cp -R "$files/mod/" "$home/" && xattr -cr "$home" || stop "Could not write to $home."

# 5. put it in place; take over the settings of the game the first time
rm -rf "$app"; mv "$new" "$app" || stop "Could not write to $dir."
/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f "$app" 2>/dev/null
if [ -z "$quiet" ] && ! defaults read nunmp.NunMassacreMultiplayer >/dev/null 2>&1; then
    defaults export "unity.DefaultCompany.Ps1 Game" - 2>/dev/null | defaults import nunmp.NunMassacreMultiplayer - 2>/dev/null
fi

echo "  Installed: $app"
[ -n "$ui" ] && echo "APP $app"
[ -n "$quiet$ui" ] && exit 0
b="$(osascript -e 'on run a' -e 'button returned of (display dialog (item 1 of a) with title "Nun Massacre Multiplayer" buttons {"Later", "Play"} default button "Play")' -e 'end run' "Installed." 2>/dev/null)"
[ "$b" = "Play" ] && open "$app"
exit 0

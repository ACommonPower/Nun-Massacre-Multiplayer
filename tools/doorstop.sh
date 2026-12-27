#!/bin/bash
# doorstop.sh <UnityDoorstop 4.6.0 source> <libdoorstop.dylib from BepInEx> <new libdoorstop.dylib>
# The Intel part from BepInEx only loads on macOS 11 and newer. This builds it again, unchanged, for macOS 10.13. The Apple parts stay as they are.
set -e; src="$1"; from="$2"; to="$3"; t="$(mktemp -d)"; parts=()
clang -arch x86_64 -mmacosx-version-min=10.13 -Os -DNDEBUG -Wno-deprecated-declarations -dynamiclib -install_name @rpath/libdoorstop.dylib -I"$src/src" -Wl,-x -o "$t/x86_64" \
  "$src"/src/nix/*.c "$src/src/nix/plthook/plthook_osx.c" "$src"/src/*.c "$src"/src/config/*.c "$src"/src/util/*.c "$src"/src/runtimes/*.c
for a in arm64 arm64e; do lipo "$from" -thin $a -output "$t/$a"; parts+=("$t/$a"); done
lipo -create "$t/x86_64" "${parts[@]}" -output "$to"; codesign --force --sign - "$to"; rm -rf "$t"

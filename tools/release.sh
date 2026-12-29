#!/usr/bin/env bash
# Chairlift & Co. release packages (macOS).
#
# Usage: tools/release.sh macos | windows | macos windows
#
# Builds the game with tools/verify.sh and packs it with the player's readme (docs/release/README.txt) into
#   Builds/Release/<version>/ChairliftAndCo-<version>-macOS.zip
#   Builds/Release/<version>/ChairliftAndCo-<version>-Windows-x64.zip
# and writes SHA256SUMS.txt beside them. The version is that of the player settings. Builds/ is ignored by Git;
# nothing is uploaded anywhere.
#
# The macOS app is signed ad hoc, not notarized: players have to allow it once (see the readme).

set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

VERSION="$(sed -n 's/^  bundleVersion: //p' ProjectSettings/ProjectSettings.asset)"
OUT="$PWD/Builds/Release/$VERSION"

usage() {
    sed -n '2,/^$/p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
}

# pack <name>: zips the folder $STAGE/<name>, which has the game in it already.
pack() {
    cp docs/release/README.txt "$STAGE/$1/"
    mkdir -p "$OUT"
    rm -f "$OUT/$1.zip"
    ditto -c -k --norsrc --noextattr --noacl --noqtn --keepParent "$STAGE/$1" "$OUT/$1.zip"
    (cd "$OUT" && shasum -a 256 ./*.zip | sed 's|\./||' >SHA256SUMS.txt)
    echo "package: ${OUT#$PWD/}/$1.zip ($(du -h "$OUT/$1.zip" | cut -f1 | tr -d ' '))"
}

release_macos() {
    tools/verify.sh build
    local name="ChairliftAndCo-$VERSION-macOS" app
    app="$STAGE/$name/ChairliftAndCo.app"
    mkdir -p "$STAGE/$name"
    ditto --norsrc --noextattr --noacl --noqtn Builds/macOS/ChairliftAndCo.app "$app"
    plutil -replace CFBundleName -string "Chairlift & Co." "$app/Contents/Info.plist" # Unity writes "Chairlift _ Co."
    codesign --force --deep --sign - "$app"
    codesign --verify --deep --strict "$app"
    pack "$name"
}

release_windows() {
    tools/verify.sh build-windows
    local name="ChairliftAndCo-$VERSION-Windows-x64"
    mkdir -p "$STAGE/$name"
    rsync -a --exclude '*_DoNotShip' --exclude '*_BackUpThisFolder_ButDontShipItWithYourGame' Builds/Windows/ChairliftAndCo/ "$STAGE/$name/"
    pack "$name"
}

[[ $# -gt 0 ]] || { usage; exit 64; }
for platform in "$@"; do
    case "$platform" in
        macos | windows) ;;
        -h | --help) usage; exit 0 ;;
        *) echo "error: unknown platform '$platform'" >&2; usage >&2; exit 64 ;;
    esac
done

STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
for platform in "$@"; do "release_$platform"; done

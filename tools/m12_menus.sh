#!/bin/bash
# The menus of M12 on their own (docs/M12_UI.md). Needs the project closed in the Unity editor, like tools/verify.sh.
#
#   tools/m12_menus.sh scene               make or update Assets/_Project/Scenes/Title.unity
#   tools/m12_menus.sh gallery [regex]     take the pictures (all, or those whose name matches) into Logs/MenuGallery
#   tools/m12_menus.sh pictures            take the mountain's pictures for the curtain and the regions again (part of the game)
#   tools/m12_menus.sh measure             start-up, frame time, memory and what is left after leaving the title
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export CHAIRLIFT_GALLERY="${CHAIRLIFT_GALLERY:-$ROOT/Logs/MenuGallery}"
test_run() { CHAIRLIFT_TESTS="ChairliftCo.Tests.PlayMode.MenuGalleryTests.$1" "$ROOT/tools/verify.sh" playmode; }

case "${1:-}" in
    scene)
        version="$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")"
        unity="${UNITY_PATH:-/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity}"
        mkdir -p "$ROOT/Logs"
        "$unity" -batchmode -nographics -quit -projectPath "$ROOT" -logFile "$ROOT/Logs/title-scene.log" \
            -executeMethod ChairliftCo.Editor.Title.TitleSceneSetup.CreateOrUpdate
        code=$?
        grep -E '\[Title setup\]|\[Bootstrap setup\]|error CS|Exception' "$ROOT/Logs/title-scene.log"
        exit $code ;;
    gallery) CHAIRLIFT_SHOTS="${2:-}" test_run "${3:-(Gallery|Windows|Saves|Game|First)}" ;;
    pictures) test_run Pictures ;;
    measure) test_run Measure; grep -h "^\[Menus\]" "$ROOT/Logs/Verification/latest/unity.log" ;;
    *) sed -n '2,8p' "${BASH_SOURCE[0]}"; exit 64 ;;
esac

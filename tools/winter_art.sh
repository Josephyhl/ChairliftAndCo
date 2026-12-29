#!/bin/bash
# The M10 art on its own (docs/M10_ART.md). Needs the project closed in the Unity editor, like tools/verify.sh.
#
#   tools/winter_art.sh assets             make materials, prefabs and the preview scene again
#   tools/winter_art.sh gallery [regex]    take the pictures (all, or those whose name matches) into Logs/WinterGallery
#   tools/winter_art.sh small              the same for the resort a new game starts with
#   tools/winter_art.sh measure            frame time, draw calls and memory with and without the winter
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export CHAIRLIFT_GALLERY="${CHAIRLIFT_GALLERY:-$ROOT/Logs/WinterGallery}"
test_run() { CHAIRLIFT_TESTS="ChairliftCo.Tests.PlayMode.WinterGalleryTests.$1" "$ROOT/tools/verify.sh" playmode; }

case "${1:-}" in
    assets)
        version="$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")"
        unity="${UNITY_PATH:-/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity}"
        mkdir -p "$ROOT/Logs"
        "$unity" -batchmode -nographics -quit -projectPath "$ROOT" -logFile "$ROOT/Logs/winter-assets.log" \
            -executeMethod ChairliftCo.Editor.Winter.WinterAssets.CreateOrUpdatePreviewScene
        code=$?
        grep -E '\[Winter art\]|error CS|Exception' "$ROOT/Logs/winter-assets.log"
        exit $code ;;
    gallery) CHAIRLIFT_SHOTS="${2:-}" test_run Gallery ;;
    small) test_run SmallResort ;;
    measure) test_run Measure ;;
    *) sed -n '2,8p' "${BASH_SOURCE[0]}"; exit 64 ;;
esac

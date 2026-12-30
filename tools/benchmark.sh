#!/usr/bin/env bash
# Measures the built game (Step 13.1). Needs the project closed in the Unity editor, like tools/verify.sh, and a quiet computer: other
# programs at work make every figure worse.
#
#   tools/benchmark.sh build                        build the player that measures itself into Builds/Benchmark/
#   tools/benchmark.sh run <name> [arguments ...]   run it at 1920 x 1080; the result goes to Logs/Benchmark/<name>.txt
#     -crowd 100,500,1000   so many guests at noon in the demo resort
#     -maps 2000,4000       bare mountains of that many meters a side
#     -days 7               whole days one after the other, with -visitors 300 each
#     -pictures <folder>    the same views with all trees in full and as they are drawn
#     -zoom <folder>        comes closer step by step and looks for a jump where simple trees and guests change to full ones
#     -rest 45              lets the game run so many seconds before a crowd is measured
# The window has to stay in front, or the system holds it up; the last columns of a FRAME line tell whether it was. "Fixed sum" is the time of
# a small sum that never changes: where it is longer than in the other lines the computer was busy or saving power (a laptop on its battery
# does), and that line says nothing about the game.
set -uo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
APP="$ROOT/Builds/Benchmark/ChairliftBenchmark.app"
case "${1:-}" in
    build)
        version="$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")"
        unity="${UNITY_PATH:-/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity}"
        mkdir -p "$ROOT/Logs/Benchmark" "$(dirname "$APP")"
        rm -rf "$APP"
        "$unity" -batchmode -nographics -quit -projectPath "$ROOT" -buildTarget OSXUniversal -logFile "$ROOT/Logs/Benchmark/build.log" \
            -executeMethod ChairliftCo.Editor.Release.BenchmarkBuild.MacOS -releaseOutput "$APP"
        code=$?
        grep -E 'error CS|BuildFailedException|Build Finished' "$ROOT/Logs/Benchmark/build.log" | sort -u
        exit $code ;;
    run)
        name="${2:?a name for the result}"
        shift 2
        [[ -d "$APP" ]] || { echo "error: build it first: tools/benchmark.sh build" >&2; exit 1; }
        out="$ROOT/Logs/Benchmark/$name.txt"
        mkdir -p "$(dirname "$out")"
        rm -f "$out"
        echo "load before: $(uptime | sed 's/.*averages*: //')"
        "$APP/Contents/MacOS/$(ls "$APP/Contents/MacOS" | head -1)" -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 -logFile "$ROOT/Logs/Benchmark/$name.log" -results "$out" "$@"
        code=$?
        cat "$out"
        exit $code ;;
    *) sed -n '2,18p' "${BASH_SOURCE[0]}"; exit 64 ;;
esac

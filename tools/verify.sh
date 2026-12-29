#!/usr/bin/env bash
# Chairlift & Co. batch verification (macOS).
#
# Usage: tools/verify.sh <command> [<command> ...]
#
# Commands:
#   compile    Open the project in batch mode and check for C# compiler errors
#   editmode   Run EditMode tests
#   playmode   Run PlayMode tests
#   test       editmode + playmode
#   setup      Run the scene setup (may update Bootstrap, DemoResort, StarterResort and Title.unity in Assets/_Project/Scenes)
#   build      Build the macOS game as players get it into Builds/macOS/
#   build-windows  The same for Windows x64 into Builds/Windows/ChairliftAndCo/ (needs Unity's
#              "Windows Build Support (Mono)" module)
#   all        editmode + playmode + build
#
# Every Unity run writes to Logs/Verification/<UTC timestamp>-<command>/:
#   unity.log      full Unity log
#   results.xml    NUnit results (test commands only)
#   summary.txt    exit code, meaning, duration, test totals, compiler error counts
# Logs/Verification/latest points at the most recent run, and every run appends
# one line to Logs/Verification/history.tsv. Logs/ is ignored by Git.
#
# Environment:
#   UNITY_PATH          Unity executable to use (default: the Hub install matching
#                       ProjectSettings/ProjectVersion.txt)
#   CHAIRLIFT_START_HUB 1 (default) starts Unity Hub when it is not running; 0 fails instead
#   CHAIRLIFT_TESTS     Only these tests: a regular expression on their full names, or several names with ";"
#                       between them; "!" in front takes them out instead (default: all tests)
#
# Script exit codes:
#   0   every command succeeded
#   2   tests failed            3   test run error (no tests executed)
#   1   other Unity failure (compiler errors, exception, build failure)
#   10  Unity editor not found  11  Unity Hub not running / could not start
#   12  the project is open in another Unity instance
#   13  the Unity module for the platform is not installed
#   64  usage error
#   198 Unity licensing failure (normally means Hub is not signed in)

set -uo pipefail

PROJECT_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
LOG_ROOT="$PROJECT_ROOT/Logs/Verification"
MAC_PLAYER="$PROJECT_ROOT/Builds/macOS/ChairliftAndCo.app"
WINDOWS_FOLDER="$PROJECT_ROOT/Builds/Windows/ChairliftAndCo"
HUB_PROCESS="Unity Hub.app/Contents/MacOS/Unity Hub"

usage() {
    sed -n '2,/^$/p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
}

die() {
    local code=$1
    shift
    echo "error: $*" >&2
    exit "$code"
}

editor_version() {
    sed -n 's/^m_EditorVersion: //p' "$PROJECT_ROOT/ProjectSettings/ProjectVersion.txt"
}

resolve_unity() {
    local version
    version="$(editor_version)"
    [[ -n "$version" ]] || die 10 "Cannot read the editor version from ProjectSettings/ProjectVersion.txt."
    UNITY="${UNITY_PATH:-/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity}"
    [[ -x "$UNITY" ]] || die 10 "Unity $version not found at '$UNITY'. Install it with Unity Hub or set UNITY_PATH."
    UNITY_VERSION="$version"
}

ensure_hub() {
    pgrep -qf "$HUB_PROCESS" && return 0
    [[ "${CHAIRLIFT_START_HUB:-1}" == 1 ]] ||
        die 11 "Unity Hub is not running. Batch mode needs a running, signed-in Hub for licensing."

    echo "Unity Hub is not running. Starting it, because batch mode gets its license token from Hub..."
    open -g -a "Unity Hub" || die 11 "Could not start Unity Hub."
    local i
    for i in $(seq 1 60); do
        if pgrep -qf "$HUB_PROCESS"; then
            sleep 20 # give Hub time to restore the sign-in session
            return 0
        fi
        sleep 1
    done
    die 11 "Unity Hub did not start within 60 seconds."
}

ensure_project_closed() {
    if pgrep -fl "MacOS/Unity" | grep -v "Unity Hub" | grep -qiF -- "-projectpath $PROJECT_ROOT"; then
        die 12 "The project is open in another Unity instance. Close that editor and retry."
    fi
}

exit_meaning() {
    case "$1" in
        0) echo "success" ;;
        1) echo "Unity failure (compiler errors, exception or build failure)" ;;
        2) echo "tests failed" ;;
        3) echo "test run error (tests did not execute)" ;;
        198) echo "licensing failure (is Unity Hub running and signed in?)" ;;
        *) echo "unexpected Unity exit code" ;;
    esac
}

# begin_run <name>: creates the run folder and sets RUN_DIR.
begin_run() {
    local stamp
    stamp="$(date -u +%Y%m%dT%H%M%SZ)"
    RUN_DIR="$LOG_ROOT/$stamp-$1"
    mkdir -p "$RUN_DIR"
    ln -sfn "$RUN_DIR" "$LOG_ROOT/latest"
    echo "==> $1 (Unity $UNITY_VERSION) ... log: ${RUN_DIR#$PROJECT_ROOT/}/unity.log"
}

# invoke_unity [unity args...]: runs Unity in batch mode without a graphics device; sets RUN_CODE and
# RUN_SECONDS. Set GRAPHICS=1 to keep the GPU (test runs need it for rendering checks).
invoke_unity() {
    local start end graphics_flag=-nographics
    [[ "${GRAPHICS:-0}" == 1 ]] && graphics_flag=
    start=$(date +%s)
    "$UNITY" -batchmode $graphics_flag -projectPath "$PROJECT_ROOT" -logFile "$RUN_DIR/unity.log" "$@"
    RUN_CODE=$?
    end=$(date +%s)
    RUN_SECONDS=$((end - start))
}

# project_cs_errors <log>: compiler errors in project code (not Library/PackageCache).
project_cs_errors() {
    grep 'error CS' "$1" | grep -vc '^Library/PackageCache/'
}

# package_cs_errors <log>: compiler errors inside Unity packages. A fresh clone's first import
# can log transient package errors (e.g. ShaderGraph) that Unity resolves itself; reported only.
package_cs_errors() {
    grep 'error CS' "$1" | grep -c '^Library/PackageCache/'
}

# summarize <name>: prints and stores summary.txt, appends to history.tsv.
summarize() {
    local name=$1
    local log="$RUN_DIR/unity.log"
    local results="$RUN_DIR/results.xml"
    local cs_errors=0 pkg_errors=0 cs_warnings=0 tests="n/a" extra=""

    if [[ -f "$log" ]]; then
        cs_errors=$(project_cs_errors "$log")
        pkg_errors=$(package_cs_errors "$log")
        cs_warnings=$(grep -c 'warning CS' "$log")
    fi

    if [[ -f "$results" ]]; then
        tests=$(grep -oE '<test-run [^>]*>' "$results" |
            grep -oE '(result|total|passed|failed|skipped|inconclusive)="[^"]*"' |
            tr '\n' ' ' | sed 's/ $//')
    elif [[ "$name" == editmode || "$name" == playmode ]]; then
        tests="no results file written"
    fi

    case "$name" in
        setup) extra=$(grep '\[Bootstrap setup\]' "$log" 2>/dev/null | sed 's/^\[Bootstrap setup\] //' | paste -sd ' ' -)
               if [[ -n "$extra" ]]; then extra="[Bootstrap setup] $extra"; else extra="no setup result in log"; fi ;;
        build*) extra=$(grep -m1 'Build Finished' "$log" 2>/dev/null || echo "no build result in log") ;;
    esac

    {
        echo "command:      $name"
        echo "unity:        $UNITY_VERSION"
        echo "exit code:    $RUN_CODE ($(exit_meaning "$RUN_CODE"))"
        echo "duration:     ${RUN_SECONDS}s"
        echo "tests:        $tests"
        echo "cs errors:    $cs_errors (project)"
        [[ $pkg_errors -gt 0 ]] && echo "pkg errors:   $pkg_errors (in Library/PackageCache; transient on first import if exit code is 0)"
        echo "cs warnings:  $cs_warnings"
        [[ -n "$extra" ]] && echo "result:       $extra"
        echo "log:          ${log#$PROJECT_ROOT/}"
        [[ -f "$results" ]] && echo "results:      ${results#$PROJECT_ROOT/}"
    } | tee "$RUN_DIR/summary.txt"

    [[ -f "$LOG_ROOT/history.tsv" ]] ||
        printf 'utc_run\tcommand\texit_code\tseconds\ttests\tcs_errors\n' >"$LOG_ROOT/history.tsv"
    printf '%s\t%s\t%s\t%s\t%s\t%s\n' "$(basename "$RUN_DIR")" "$name" "$RUN_CODE" "$RUN_SECONDS" "$tests" "$cs_errors" \
        >>"$LOG_ROOT/history.tsv"
    echo
}

cmd_compile() {
    begin_run compile
    invoke_unity -quit
    # A clean exit with compiler errors would be a false pass; treat it as failure.
    if [[ $RUN_CODE -eq 0 && $(project_cs_errors "$RUN_DIR/unity.log") -gt 0 ]]; then RUN_CODE=1; fi
    summarize compile
}

cmd_tests() {
    local platform=$1 name
    name=$(echo "$platform" | tr '[:upper:]' '[:lower:]')
    begin_run "$name"
    # With the GPU, so rendering tests (Step 2.1 snow shading) draw real images.
    local only=()
    [[ -n "${CHAIRLIFT_TESTS:-}" ]] && only=(-testFilter "$CHAIRLIFT_TESTS")
    GRAPHICS=1 invoke_unity -runTests -testPlatform "$platform" -testResults "$RUN_DIR/results.xml" ${only[@]+"${only[@]}"}
    summarize "$name"
}

cmd_setup() {
    begin_run setup
    invoke_unity -quit -executeMethod ChairliftCo.Editor.Setup.BootstrapSceneSetup.CreateOrUpdateProjectScenes
    summarize setup
}

# cmd_build <command> <Unity build target> <ReleaseBuild method> <player to write> <what to delete first>
cmd_build() {
    rm -rf "$5"
    mkdir -p "$(dirname "$4")"
    begin_run "$1"
    invoke_unity -quit -buildTarget "$2" -executeMethod "ChairliftCo.Editor.Release.ReleaseBuild.$3" -releaseOutput "$4"
    if [[ $RUN_CODE -eq 0 && ! -e "$4" ]]; then RUN_CODE=1; fi
    summarize "$1"
    [[ $RUN_CODE -eq 0 ]] && echo "player:       ${4#$PROJECT_ROOT/}" && echo
}

ensure_windows_support() {
    local editor="${UNITY%/Unity.app/*}"
    [[ -d "$editor/PlaybackEngines/WindowsStandaloneSupport" || -d "$editor/Unity.app/Contents/PlaybackEngines/WindowsStandaloneSupport" ]] ||
        die 13 "Unity $UNITY_VERSION has no Windows Build Support. Add 'Windows Build Support (Mono)' in Unity Hub > Installs > $UNITY_VERSION > Add modules."
}

main() {
    [[ $# -gt 0 ]] || { usage; exit 64; }

    local commands=() arg
    for arg in "$@"; do
        case "$arg" in
            -h | --help) usage; exit 0 ;;
            compile | editmode | playmode | setup | build | build-windows) commands+=("$arg") ;;
            test) commands+=(editmode playmode) ;;
            all) commands+=(editmode playmode build) ;;
            *) echo "error: unknown command '$arg'" >&2; usage >&2; exit 64 ;;
        esac
    done

    resolve_unity
    [[ " ${commands[*]} " == *" build-windows "* ]] && ensure_windows_support
    ensure_project_closed
    ensure_hub
    mkdir -p "$LOG_ROOT"

    local overall=0 report=() cmd
    for cmd in "${commands[@]}"; do
        case "$cmd" in
            compile) cmd_compile ;;
            editmode) cmd_tests EditMode ;;
            playmode) cmd_tests PlayMode ;;
            setup) cmd_setup ;;
            build) cmd_build build OSXUniversal MacOS "$MAC_PLAYER" "$MAC_PLAYER" ;;
            build-windows) cmd_build build-windows Win64 Windows "$WINDOWS_FOLDER/ChairliftAndCo.exe" "$WINDOWS_FOLDER" ;;
        esac
        report+=("$(printf '%-13s exit %-3s %s' "$cmd" "$RUN_CODE" "$(exit_meaning "$RUN_CODE")")")
        [[ $overall -eq 0 && $RUN_CODE -ne 0 ]] && overall=$RUN_CODE
    done

    echo "==> Summary"
    printf '  %s\n' "${report[@]}"
    echo "  logs: ${LOG_ROOT#$PROJECT_ROOT/}/ (latest -> $(basename "$(readlink "$LOG_ROOT/latest")"))"
    exit "$overall"
}

main "$@"

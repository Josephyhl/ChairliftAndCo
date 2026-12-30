# Chairlift & Co. — working notes for Claude Code

Unity 6000.4.6f1, URP 17.4.0, C#. macOS (Apple silicon) development. Formerly titled "Peak Empire".

## Read first
- Design baseline: `Chairlift_and_Co.md` (requirements, roadmap §7, execution contract §8). Do not edit it except to record an owner-approved change.
- Current state and next assignment: `docs/PROGRESS.md`. Step status: `docs/ROADMAP.md`. Decisions: `docs/ARCHITECTURE.md`. Owner's art requests: `docs/ART_REQUESTS.md` (add new art feedback there).

## How to work
- Work on one assigned step at a time; stop at its boundary. Quote the step's acceptance check and report what ran, passed, failed and remains unverified.
- After a step: update `docs/ROADMAP.md` and `docs/PROGRESS.md`. Mark Verified only with evidence; otherwise Needs verification.
- Status values: Planned, In progress, Blocked, Needs verification, Verified. A milestone stays open until its gate is checked.
- Suggest a commit message; commit or push only when the owner asks.
- Commit messages and PR descriptions carry **no** `Co-Authored-By: Claude` or other Claude attribution lines.

## Verified commands
Close the Unity editor for this project first; batch mode cannot share it.
- `tools/verify.sh test` — EditMode + PlayMode tests
- `tools/verify.sh compile` — compiler check only
- `tools/verify.sh setup` — create/update `Assets/_Project/Scenes/Bootstrap.unity` and `DemoResort.unity` (demo map: `docs/DEMO_RESORT.md`)
- `tools/verify.sh build` — macOS game as players get it (release, no developer panels) in `Builds/macOS/`; `build-windows` needs Windows Build Support
- `tools/release.sh macos | windows` — build and pack the ZIP for players into `Builds/Release/<version>/` (never uploads)
- `tools/verify.sh all` — tests + build
- `tools/benchmark.sh build`, then `run <name> [-crowd 500,1000] [-maps 4000] [-days 7 -visitors 300]` — the built game measures itself (`Logs/Benchmark/`); needs a quiet computer
Logs: `Logs/Verification/latest/` (`unity.log`, `summary.txt`, `results.xml`). Unity exit 198 = Unity Hub not running or signed out; the script starts Hub.

## Code rules
- `ChairliftCo.Core`: engine-free (`noEngineReferences`). Simulation, ledger and routing logic go here as plain C#.
- `ChairliftCo.Runtime`: MonoBehaviours; may use UnityEngine and Core, never UnityEditor (outside `#if UNITY_EDITOR`).
- `ChairliftCo.Editor`: editor-only tools. Inside namespace `ChairliftCo.Editor`, write `UnityEditor.Editor` in full.
- Tests: `Assets/_Project/Tests/EditMode` (editor) and `Tests/PlayMode`. `AssemblyBoundaryTests` enforces the rules above.
- Create new module folders/assemblies only when a step first needs them. No global singleton or god manager.
- Scenes and setup-owned objects are produced by repeatable editor commands (see `BootstrapSceneSetup`), found by `BootstrapMarker` id, never by name.
- Use separate seeded random streams; cosmetic randomness must never change simulation results. Money in integer cents.

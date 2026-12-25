# Progress

## Current state

- **Last verified step:** 0.5 — Document onboarding, repository hygiene and progress tracking
- **Milestone:** M0 · Project foundation — **Verified** (gate checked in the editor on 2026-12-25)
- **Next assignment:** Step 1.1 — Define coordinates and units (M1 · Mountain generation)
- **Blockers:** none

### M0 gate: "Open the baseline scene, run a smoke test and explain how to repeat it"

| Part | Evidence | Status |
|---|---|---|
| Baseline scene opens | `tools/verify.sh setup` opens `Assets/_Project/Scenes/Bootstrap.unity` in batch mode: "existing scene, already up to date" | Verified (batch) |
| Smoke test | `tools/verify.sh test`: 58 EditMode + 2 PlayMode passed, exit 0, on the working copy and on a fresh clone | Verified |
| How to repeat | README "Getting started" and "Running tests and checks" | Verified on a fresh clone |
| In-editor check | Owner, 2026-12-25, Unity 6000.4.6f1 editor: the **Chairlift & Co.** menu appears and opened `Bootstrap` with Main Camera, Directional Light and SimulationRoot; in Play Mode the driver diagnostics showed Simulation Time 11 s, Tick Count 110, Speed 1, not paused, Backlog 0 (10 ticks/s) | Verified |

## Step log

Newest first. Logs referenced below live in `Logs/Verification/` of the machine that ran them (not committed).

### 0.5 · Document onboarding, repository hygiene and progress tracking — Verified
- Acceptance: a fresh checkout has reproducible setup instructions.
- Added `README.md`, `CLAUDE.md`, `docs/ARCHITECTURE.md`, `docs/ROADMAP.md` (all 124 steps), `docs/PROGRESS.md`,
  `docs/ASSET_LICENSES.md`, `.gitattributes`.
- Fresh clone #1 (from 778cd7c): tests passed, but exposed two hygiene defects: (a) `Mobile_RPAsset.asset`
  was rewritten by Unity on first open; (b) transient ShaderGraph package errors on first import would make
  `verify.sh compile` fail falsely.
- Fixes: committed the upgraded `Mobile_RPAsset.asset`; `verify.sh` now separates project and package compiler errors.
- Fresh clone #2 (with fixes, no `Library/`): `compile` exit 0 (project errors 0, package errors 2 reported),
  EditMode 58/58, PlayMode 2/2; Unity modified no tracked files.
- `git add --renormalize .` with the new `.gitattributes` changed no tracked files.
- Not verified: Windows checkout and line endings on Windows.

### 0.4 · Add test and batch verification commands — Verified · 778cd7c
- `tools/verify.sh` with compile, editmode, playmode, test, setup, build, all.
- All commands exit 0. Failure paths checked: bad `UNITY_PATH` → 10, injected compile error → 1,
  injected failing test → 2 (59 total, 1 failed), unknown command → 64.
- Not exercised: Hub-not-running (11) and project-open (12) paths.

### 0.3 · Repeatable scene setup and minimal clock fixture — Verified · 449c94e
- Setup run twice on the real scene path: identical SHA-1, second run "already up to date"; scene has
  3 GameObjects, 1 Camera, 1 Light, 1 AudioListener, 1 clock driver.
- EditMode 58/58, PlayMode 2/2 (clock advances with `Time.timeScale = 0`, stops while paused), macOS build succeeds.
- Editor UI checked by the owner at the M0 gate (menu and Play Mode diagnostics). The unsaved-changes save prompt was not exercised.

### 0.2 · Runtime, editor and test boundaries — Verified · 2b3e9f8
- Core, Runtime, Editor and EditMode test assemblies; boundary tests; deliberate editor reference in Runtime
  made the IL test fail; macOS player contains only Core and Runtime DLLs.

### 0.1 · Establish the Unity project — Verified · fb6d7e4
- Unity 6000.4.6f1, URP 17.4.0, project at `ChairliftAndCo/`; batch open exit 0, 0 compiler errors on second open.
- Batch mode requires Unity Hub running (licensing exit 198 otherwise).

## Open items
- `Bootstrap.unity` is not yet in Build Settings; the template `SampleScene` is still the build entry point.
- macOS and Android bundle identifiers are still the template's (`com.Unity-Technologies.com.unity.template.urp-blank`); set them with the company name before the first distributable build or save system work.
- Windows Build Support module not installed (needed at M14).

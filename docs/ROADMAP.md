# Roadmap

Step tracking for the delivery roadmap in [Chairlift_and_Co.md §7](../Chairlift_and_Co.md#7-delivery-roadmap).
Step titles are abbreviated; the minimum evidence for each step and every milestone gate is in the design baseline.

Status values: Planned, In progress, Blocked, Needs verification, Verified.
A milestone stays open until its integrated gate is checked. Evidence for finished steps is in [PROGRESS.md](PROGRESS.md).

**Priority (owner, 2026-12-26, D29):** finish the whole gameplay loop first (M3–M8), then polish the art.
Gameplay steps use simple, readable placeholder visuals that follow the art direction (ARCHITECTURE,
"Art direction") without detailed modelling; art refinement is collected for later (M14 and polish passes).

**Art pass 2 (owner, 2026-12-27, A9, D71), outside the numbered steps:** fine polish of the mountain, the runs, the
lifts and the join between run and mountain — **Verified** (batch; look approved by the owner from
pictures, not yet looked at in the editor; see PROGRESS.md). It covers part of 14.2 and 14.5; both stay
Planned for what is left (safety nets, lift signs, tracks that build up with traffic).

**Lift models to choose from (owner, 2026-12-27, A11, D73), outside the numbered steps:** a six-seat express and a
gondola, each model's place on the mountain, and a picker with a picture of every model — **Verified** (batch; look approved
by the owner from pictures, not yet looked at in the editor; see PROGRESS.md).

**Facility buildings (owner, 2026-12-27, A12, D75), outside the numbered steps:** modeled buildings for the five
facilities of 7.1 and a very large parking lot (180 × 80 m, 400 places) at the base — **Verified** (batch; the look
was shown to the owner in pictures before committing; not yet looked at in the editor; see PROGRESS.md). What the buildings do stays with 7.3–7.7.

## M0 · Project foundation

Milestone status: **Verified** (gate checked 2026-12-25, see PROGRESS.md) · estimate 2–4 h

| Step | Title | Status | Commit |
|---|---|---|---|
| 0.1 | Inspect the workspace and establish the Unity project | Verified | fb6d7e4 |
| 0.2 | Establish minimal runtime, editor and test boundaries | Verified | 2b3e9f8 |
| 0.3 | Add a repeatable scene setup command and a minimal clock fixture | Verified | 449c94e |
| 0.4 | Add test and batch verification commands | Verified | 778cd7c |
| 0.5 | Document onboarding, repository hygiene and progress tracking | Verified | `git log --grep 'Step 0.5'` |

## M1 · Mountain generation

Milestone status: **Verified** (gate checked 2026-12-25 after generator v4, see PROGRESS.md) · estimate 6–10 h

| Step | Title | Status | Commit |
|---|---|---|---|
| 1.1 | Define coordinates and units | Verified | `git log --grep 'Step 1.1'` |
| 1.2 | Build the sampled grid and mesh chunks | Verified | `git log --grep 'Step 1.2'` |
| 1.3 | Generate seeded peaks, ridges and valleys | Verified | `git log --grep 'Step 1.3'` |
| 1.4 | Add bounded terrain detail | Verified | `git log --grep 'Step 1.4'` |
| 1.5 | Reserve a buildable base | Verified | `git log --grep 'Step 1.5'` |
| 1.6 | Query height, slope and aspect | Verified | `git log --grep 'Step 1.6'` |
| 1.7 | Add camera controls | Verified | `git log --grep 'Step 1.7'` |
| 1.8 | Add terrain inspection and slope overlay | Verified | `git log --grep 'Step 1.8'` |

## M2 · Landscape and art direction

Milestone status: **Verified** (gate checked 2026-12-26 with forest layout v2, see PROGRESS.md) · estimate 5–8 h

| Step | Title | Status | Commit |
|---|---|---|---|
| 2.1 | Add faceted snow shading | Verified | `git log --grep 'Step 2.1'` |
| 2.2 | Expose steep rock | Verified | `git log --grep 'Step 2.2'` |
| 2.3 | Create original conifer variations | Verified | `git log --grep 'Step 2.3'` |
| 2.4 | Distribute trees by slope and elevation | Verified | `git log --grep 'Step 2.4'` |
| 2.5 | Create clearings and protect starter sites | Verified | `git log --grep 'Step 2.5'` |
| 2.6 | Tune light, sky, shadows and haze | Verified | `git log --grep 'Step 2.6'` |
| 2.7 | Batch vegetation | Verified | `git log --grep 'Step 2.7'` |

## M3 · Trail construction

Milestone status: **Verified** (gate checked 2026-12-26, see PROGRESS.md) · estimate 8–14 h

| Step | Title | Status | Commit |
|---|---|---|---|
| 3.1 | Pick terrain under the pointer | Verified | `git log --grep 'Step 3.1'` |
| 3.2 | Draw and edit a centerline | Verified | `git log --grep 'Step 3.2'` |
| 3.3 | Smooth and resample curves | Verified | `git log --grep 'Step 3.3'` |
| 3.4 | Set width | Verified | `git log --grep 'Step 3.4'` |
| 3.5 | Project the trail ribbon | Verified | `git log --grep 'Step 3.5'` |
| 3.6 | Apply tree clearing on confirmation | Verified | `git log --grep 'Step 3.6'` |
| 3.7 | Calculate distance, descent and sustained pitch | Verified | `git log --grep 'Step 3.7'` |
| 3.8 | Assign difficulty | Verified | `git log --grep 'Step 3.8'` |
| 3.9 | Complete preview, quote, commit and removal | Verified | `git log --grep 'Step 3.9'` |

## M4 · Chairlifts

Milestone status: **Verified** (gate checked 2026-12-26, see PROGRESS.md) · estimate 10–16 h

| Step | Title | Status | Commit |
|---|---|---|---|
| 4.1 | Select terminals | Verified | `git log --grep 'Step 4.1'` |
| 4.2 | Sample line clearance | Verified | `git log --grep 'Step 4.2'` |
| 4.3 | Place towers | Verified | `git log --grep 'Step 4.3'` |
| 4.4 | Generate cable loops | Verified | `git log --grep 'Step 4.4'` |
| 4.5 | Orient stations | Verified | `git log --grep 'Step 4.5'` |
| 4.6 | Build seat variants | Verified | `git log --grep 'Step 4.6'` |
| 4.7 | Animate circulation | Verified | `git log --grep 'Step 4.7'` |
| 4.8 | Derive dispatch and capacity | Verified | `git log --grep 'Step 4.8'` |
| 4.9 | Validate placement and quote construction | Verified | `git log --grep 'Step 4.9'` |
| 4.10 | Add controls and status | Verified | `git log --grep 'Step 4.10'` |

## M5 · NPC movement

Milestone status: **Verified** (gate checked 2026-12-27 in batch, see PROGRESS.md; 5.10 moved to M13 by the owner) · estimate 10–18 h

| Step | Title | Status | Commit |
|---|---|---|---|
| 5.1 | Generate a seeded guest roster | Verified | `git log --grep 'Step 5.1'` |
| 5.2 | Add miniature skiers and snowboarders | Verified | `git log --grep 'Step 5.2'` |
| 5.3 | Move by path distance | Verified | `git log --grep 'Step 5.3'` |
| 5.4 | Add varied turns | Verified | `git log --grep 'Step 5.4'` |
| 5.5 | Adjust speed by pitch and skill | Verified | `git log --grep 'Step 5.5'` |
| 5.6 | Add local spacing | Verified | `git log --grep 'Step 5.6:'` |
| 5.6a | Add the demo resort map (owner request, outside the original plan) | Verified | `git log --grep 'Step 5.6a'` |
| 5.7 | Form a boarding queue | Verified | `git log --grep 'Step 5.7'` |
| 5.8 | Board and ride | Verified | `git log --grep 'Step 5.8'` |
| 5.9 | Unload and descend | Verified | `git log --grep 'Step 5.9'` |
| 5.10 | Run 100 and 500 guest trials (moved to M13 by the owner, 2026-12-27) | Planned |  |

## M6 · Decisions and routing

Milestone status: **Verified** (gate checked 2026-12-27 in batch, see PROGRESS.md) · estimate 8–15 h

| Step | Title | Status | Commit |
|---|---|---|---|
| 6.1 | Define guest profiles | Verified | `git log --grep 'Step 6.1'` |
| 6.2 | Build directed connections | Verified | `git log --grep 'Step 6.2'` |
| 6.3 | Find reachable paths | Verified | `git log --grep 'Step 6.3'` |
| 6.4 | Select suitable runs | Verified | `git log --grep 'Step 6.4'` |
| 6.5 | Estimate waits and choose alternatives | Verified | `git log --grep 'Step 6.5'` |
| 6.5a | Link lifts with connector trails (owner, 2026-12-27) | Verified | `git log --grep 'Step 6.5a'` |
| 6.5b | Show lift waits and spread guests over the lifts (owner, 2026-12-27) | Verified | `git log --grep 'Step 6.5b'` |
| 6.6 | Evolve hunger, fatigue and spending intent | Verified | `git log --grep 'Step 6.6'` |
| 6.7 | Record satisfaction drivers | Verified | `git log --grep 'Step 6.7'` |
| 6.8 | Manage arrivals, closures and exits | Verified | `git log --grep 'Step 6.8'` |
| 6.9 | Inspect a guest | Verified | `git log --grep 'Step 6.9'` |

## M7 · Facilities

Milestone status: **Verified 2026-12-28 (batch)** · estimate 6–12 h · gate met by `M7GateTests` (see PROGRESS.md), after the owner's balancing pass (D82)

| Step | Title | Status | Commit |
|---|---|---|---|
| 7.1 | Place footprints | Verified (batch) |  |
| 7.2 | Validate grounding and overlap | Verified (batch) |  |
| 7.3 | Create the base lodge | Verified (batch) |  |
| 7.4 | Serve meals (food for the day, seats, full rooms send guests elsewhere) | Verified (batch) |  |
| 7.5 | Process ticket requests | Verified (batch) |  |
| 7.6 | Rent equipment | Verified (batch) |  |
| 7.7 | Handle parking | Verified (batch) |  |
| 7.8 | Integrate staffing and queues (automatic staffing, owner 2026-12-28, D81) | Verified (batch) |  |

## M8 · Business simulation

Milestone status: **Verified 2026-12-28 (batch)** · estimate 8–14 h · owner's brief 2026-12-28: Economy & Business Simulation, each step committed and pushed on its own · gate met by `M8GateTests` and `M8Experiments` (see PROGRESS.md)

| Step | Title | Status | Commit |
|---|---|---|---|
| 8.0 | Audit the economy and centralize its balance (owner, 2026-12-28) | Verified (batch) | `git log --grep 'Step 8.0'` |
| 8.1 | Financial ledger | Verified (batch) | `git log --grep 'Step 8.1'` |
| 8.2 | Starting economy: inherited scenario and construction budgets | Verified (batch) | `git log --grep 'Step 8.2'` |
| 8.3 | Ticket pricing and demand (with the operating day: open, close, next day) | Verified (batch) | `git log --grep 'Step 8.3'` |
| 8.4 | Season passes | Verified (batch) | `git log --grep 'Step 8.4'` |
| 8.5 | Food and beverage | Verified (batch) | `git log --grep 'Step 8.5'` |
| 8.6 | Rental and parking | Verified (batch) | `git log --grep 'Step 8.6'` |
| 8.7 | Facility upgrades and automatic costs (owner, 2026-12-28; was "Pay staff") | Verified (batch) | `git log --grep 'Step 8.7'` |
| 8.8 | Resort operating expenses | Verified (batch) | `git log --grep 'Step 8.8'` |
| 8.9 | Financial reports | Verified (batch) | `git log --grep 'Step 8.9'` |
| 8.10 | Loans, bankruptcy and progression | Verified (batch) | `git log --grep 'Step 8.10'` |

## M9 · Calendar, regional market and weather

Milestone status: **Verified 2026-12-28 (batch)** · estimate 6–12 h · scope revised by the owner on 2026-12-28 (D97): a regional market and the
resort's pull on it join the calendar and the weather, and every step brings its own part of the interface · gate met by the tests named in PROGRESS.md
and `M9Experiments`

| Step | Title | Status | Commit |
|---|---|---|---|
| 9.1 | Calendar and winter season | Verified (batch) | `git log --grep 'Step 9.1'` |
| 9.2 | Time controls with the calendar | Verified (batch) | with M11 (D96); checked and one fault put right in `git log --grep 'Step 9.3'` |
| 9.3 | Operating hours | Verified (batch) | `git log --grep 'Step 9.3'` |
| 9.4 | Regional market capacity | Verified (batch) | `git log --grep 'Step 9.4'` |
| 9.5 | Weekday and holiday demand | Verified (batch) | `git log --grep 'Step 9.5'` |
| 9.6 | Resort attractiveness and awareness | Verified (batch) | `git log --grep 'Step 9.6'` |
| 9.7 | Weather generation | Verified (batch) | `git log --grep 'Step 9.7'` |
| 9.8 | Weather impact and lift restrictions | Verified (batch) | `git log --grep 'Step 9.8'` |
| 9.9 | Seven-day forecast | Verified (batch) | `git log --grep 'Step 9.9'` |

## M10 · Snow operations

Milestone status: **Verified** (2026-12-29, batch) · scope revised by the owner on 2026-12-28 (thirteen steps; gameplay on `feature/m10-gameplay`, visuals on `feature/m10-art`, D109) · gate met (see PROGRESS.md) · merged into `main` with the owner's approval of 2026-12-29 · open for the owner's own play

| Step | Title | Status | Commit |
|---|---|---|---|
| — | The contract between simulation and art | Verified (batch) | `git log --grep 'M10 contract'` |
| 10.1 | Snow simulation | Verified (batch) | `git log --grep 'Step 10.1'` |
| 10.2 | Natural snowfall and melting | Verified (batch) | `git log --grep 'Step 10.2'` |
| 10.3 | Seven snow conditions | Verified (batch) | `git log --grep 'Step 10.3'` |
| 10.4 | Skier wear | Verified (batch) | `git log --grep 'Step 10.4'` |
| 10.5 | Snowmaking | Verified (batch) | `git log --grep '10.5'` |
| 10.6 | Reservoir management | Verified (batch) | `git log --grep '10.6'` |
| 10.7 | Grooming | Verified (batch) | `git log --grep '10.7'` |
| 10.8 | Continuous day and night | Verified (batch) | `git log --grep '10.8'` |
| 10.9 | Trail opening and closure | Verified (batch) | `git log --grep '10.9'` |
| 10.10 | Mountain integration | Verified (batch) | `git log --grep '10.10'` |
| 10.11 | Snow management interface | Verified (batch) | `git log --grep '10.11'` |
| 10.12 | Economy and guest integration | Verified (batch) | `git log --grep '10.12'` |
| 10.13 | Preseason and seasonal opening | Verified (batch) | `git log --grep '10.13'` |

Art and visual effects of M10 (own numbering, `docs/M10_ART.md`): **Verified (batch)** on `feature/m10-art`, `git log --grep 'M10 art'`; merged with the gameplay, not yet looked at by the owner.

## M11 · Management interface

Milestone status: **In progress** · estimate 8–14 h · taken before M9 and M10 at the owner's request (2026-12-28, A13, D96) · gate met in batch (see PROGRESS.md); six interface faults put right on 2026-12-28 (D107, `git log --grep 'M11 fixes'`); the game's own pointer and a map drag that holds the ground, asked for by the owner on 2026-12-28 (A14, D110, `git log --grep 'M11 pointer'`), are Verified (batch); open for the owner's own play

| Step | Title | Status | Commit |
|---|---|---|---|
| 11.1 | Integrate the HUD | Verified (batch) | `git log --grep 'M11:'` |
| 11.2 | Consolidate build tools | Verified (batch) | `git log --grep 'M11:'` |
| 11.3 | Add financial trends | Verified (batch) | `git log --grep 'M11:'` |
| 11.4 | Show guest segments | Verified (batch) | `git log --grep 'M11:'` |
| 11.5 | Map waits | Verified (batch) | `git log --grep 'M11:'` |
| 11.6 | Map crowding | Verified (batch) | `git log --grep 'M11:'` |
| 11.7 | Integrate terrain, connectivity and snow overlays | Verified (batch); snow views with M10 (10.3, 10.11) | `git log --grep 'M11:'` |
| 11.8 | Prioritize alerts | Verified (batch) | `git log --grep 'M11:'` |

## M12 · Saves, companies and the main menu

Milestone status: **Verified** (2026-12-29, batch and in the built game) · gate met (see PROGRESS.md) · merged into `main` with the owner's approval of 2026-12-29 · open for the owner's own play · estimate 5–10 h · scope revised by the owner on 2026-12-29 (D112, D113). Built in two branches at once: worlds, saves and restoring on `feature/m12-core`,
the main menu and everything seen on `feature/m12-ui`, with `ICampaign` between them. Unlocking upgrades (12.6 of the old plan) is put off to a later milestone about progression.

| Step | Title | Status | Commit |
|---|---|---|---|
| 12.1 | Persistent world architecture | Verified (batch); one region and one resort so far | `git log --grep '12.1'` |
| 12.2 | Save format | Verified (batch) | `git log --grep 'Step 12.2'` |
| 12.3 | Terrain and construction | Verified (batch) | `git log --grep 'Step 12.3'` |
| 12.4 | Economy, calendar, weather and snow | Verified (batch) | `git log --grep 'Step 12.4'` |
| 12.5 | Save anywhere and exact restoration | Verified (batch) | `git log --grep '12.5'` |
| 12.6 | Manual and automatic saves | Verified (batch) | `git log --grep '12.6'` |
| 12.7 | Safety, export and import | Verified (batch); Windows not tried | `git log --grep '12.7'` |
| 12.8 | Contract with the menus | Verified (batch) | `git log --grep 'M12 contract'` |
| 12.9 | Difficulty and new company | Verified (batch); a whole winter on Hard not measured | `git log --grep '12.9'` |
| 12.10 | Company finance | Verified (batch); one resort so far | `git log --grep 'Step 12.10'` |
| 12.11 | Performance | Verified (batch) | `git log --grep '12.11'` |
| 12B.1–11 | The menus: title, new company, saves, settings, loading; the review with the real saves ([M12_UI.md](M12_UI.md)) | Verified (batch and in the packaged player), joined; Windows not tried | `git log --grep '12B'` |

## M13 · Scale and stability

Milestone status: **Planned** · estimate 8–16 h

| Step | Title | Status | Commit |
|---|---|---|---|
| 13.1 | Establish reproducible benchmarks | Planned |  |
| 13.2 | Pool frequently recreated guest views | Planned |  |
| 13.3 | Batch repeated geometry where profiling warrants it | Planned |  |
| 13.4 | Add distance-based detail | Planned |  |
| 13.5 | Reduce distant visual updates | Planned |  |
| 13.6 | Cache routes | Planned |  |
| 13.7 | Stress increasing loads (includes the 100 and 500 guest trials moved from 5.10) | Planned |  |
| 13.8 | Run a multi-day soak test | Planned |  |

## M14 · Demo preparation

Milestone status: **Planned** · estimate 12–25 h

| Step | Title | Status | Commit |
|---|---|---|---|
| 14.1 | Refine buildings | Planned |  |
| 14.2 | Refine lifts | Planned |  |
| 14.3 | Refine guests | Planned |  |
| 14.4 | Add weather effects | Planned |  |
| 14.5 | Add bounded tracks | Planned |  |
| 14.6 | Mix audio | Planned |  |
| 14.7 | Guide the first session | Planned |  |
| 14.8 | Produce desktop builds | Planned (tools and the first packages for macOS and Windows made early for 0.1.0-alpha, D108, and again for 0.2.0-alpha; Windows still to be tried on a PC) |  |

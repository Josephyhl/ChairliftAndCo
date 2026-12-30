# Chairlift & Co.
## Game design and development plan

**Working title · Design baseline 1.0 · December 2026**  
Single-player ski resort management simulation · Desktop · English and Simplified Chinese (owner, 2026-12-30)

> Build a mountain people want to ski. Watch where they get stuck. Spend the next dollar where it will make the biggest difference.

**For Claude Code.** Read this document as project context. Reading it does not authorize development. Follow the owner's current request. When assigned a step, implement only that step and its checks. The execution contract and starter prompts are at the end. No implementation is assumed complete.

## 1. The player experience

The player runs a struggling ski area. From a rotating overhead camera, they can see chairs moving uphill, skiers carving turns through the trees and a lunch queue spilling out of the lodge. Every visible guest has a destination. Every sale has a customer. Every operating decision leaves a trace in the daily report.

A successful first session should tell a story. On Saturday morning the double chair looks crowded. An upgrade seems obvious. At noon the player follows a family and discovers they spent longer waiting for lunch than riding the lift. On Sunday the player builds a second restaurant and prepares more food. With the same ticket price and attendance, more meals are sold, fewer visitors leave hungry and the new restaurant's daily cost pays for itself. The player can verify all three effects.

### Design commitments

- The player manages the resort entirely from above. Skiing, boarding, riding lifts and walking are NPC activities. There is no controllable skier.
- The mountain is the main interface. A queue, an empty run or an idle chair should be visible before the player opens a chart.
- Terrain shapes the business. A steep shortcut is cheap to clear but may leave beginners without a route home.
- Money follows real simulation events. A chair ride affects capacity and satisfaction. Admission is paid once.
- Start with an original miniature alpine landscape, readable silhouettes and lively motion. Use independent models, maps, names, interface designs and sound.

### Scope and release gates

| Gate | Player can do | Deliberately deferred |
|---|---|---|
| M2 · Mountain | Inspect a seeded mountain and find buildable land | Construction |
| M4 · Sandbox | Draw trails and operate a chairlift | Real customers and money |
| M6 · Simulation | Follow a skier through a working network | Paid transactions |
| M8 · First playable business | Price tickets, serve lunch, pay costs, compare days and face insolvency | Dynamic snow, full calendar, persistent saves |
| M12 · Winter campaign | Manage storms, snowmaking, progression and save games | Large-scale tuning |
| M14 · Demo candidate | Play a guided scenario on tested desktop builds | Commercial release commitment |
| M17 · Full game | Take a company from a small hill to linked valleys in the Alps or Colorado, region by region | Summer business, multiplayer |

The demo focuses on one winter mountain. The full game after it is the path through the regions below (owner, 2026-12-29). Summer biking, camping, sightseeing, hotels, a ski school, terrain parks, buying up other operators' resorts and shared passes belong in the expansion backlog. Multiplayer, direct skiing controls and a live map or weather service are outside the current plan.

### The final goal: from a small hill to the great mountains (owner, 2026-12-29)

The world of the game follows the real one. When a company is founded, the player chooses a region on a map of the world and runs a ski resort there. With a rating that is good enough and enough money, the company may go on to a region of the next tier and build there. Every tier is a larger map, a higher mountain and a harder business.

| Tier | Regions | Map (working figures) | What is new to master |
|---|---|---|---|
| 1 · Start | Northeast China, New England | 2.0 × 2.0 km, as today | One small mountain with one base |
| 2 · Advanced | California and the American West, Japan | at least 2.8 × 2.8 km, twice the ground; grows with the top tier | A large mountain with more than one side to it |
| 3 · Top | The Alps, Colorado | at least 4 × 4 km, four times the ground; larger if it runs well | Several valleys, each with a base of its own, joined by lifts over the ridges |

The model for the top tier is Les Trois Vallées in France: guests start in one valley, ski over into the next and have to be back in their own before the last chair. What makes the Alps special is this network, not only the size.

- **Real places, own resorts.** Regions carry their real names and lie where they really are. Relief, height, climate, season, holidays and the number of skiers follow the real region. Resorts, trails and maps stay the game's own, as the design commitments ask.
- **Each region plays differently.** Northeast China is cold and dry and lives on its snow guns; New England is fickle, with thaws and rain; California gets few but enormous storms and a mild spring; Japan has deep natural snow almost every week; Colorado is high, cold and dry; the Alps are high and open above the trees, with villages in the valleys.
- **A character of its own (owner, 2026-12-29; details to be discussed later).** Regions may have local buildings, weather, plants and landforms. Weather and landforms change how a region plays, plants are only seen, and one or two buildings of a region have a real effect. First ideas are in `docs/ART_REQUESTS.md`, A19. No step depends on it yet.
- **Size.** The top tier is to feel huge (owner, 2026-12-29). Three to four times the ground of the first map is the least, not the aim: 4 km a side is the floor, and 6 km (9 times the ground) and 8 km (16 times) are tried in 15.2. The largest size that runs well and that the player can fill with a living resort is taken.
- **Moving up.** Two conditions, both always visible with how far the company has come: the resort's rating and the company's money. The figures are set by measuring played winters, not guessed here.

**Working assumptions, open to the owner.**

1. The company keeps its resort when it moves up: one company, one cash, a result for each resort, as saved games are already laid out. What a resort earns while the player is elsewhere is decided in 16.3.
2. The rating is the reputation the game already has (0 to 100, from what departing guests think), judged at the end of a season.
3. Any region of the next tier may be chosen; the other region of the same tier stays open too.

## 2. Starting scenario and the daily loop

**Pine Hollow** is a fictional, inherited ski hill. Begin with $50,000 in available cash, one working double chair, three marked runs, one aging groomer and a small lodge with a ticket window and kitchen. Include a basic lot and connecting paths. The starter assets are already paid for. The inheritance scenario prevents a new player from spending all available cash before opening.

Use a separate sandbox with unlimited construction for testing. All prices, hours, dimensions, ratings and thresholds below are proposed gameplay defaults. Keep them editable. They are neither industry benchmarks nor certified engineering rules.

| Time | Player decisions | Feedback |
|---|---|---|
| Before opening | Set admission, set each restaurant's food for the day, schedule counters, inspect routes and commit maintenance | Forecast demand, wages, projected cash and blocked connections |
| 09:00–11:30 | Open lifts, watch queues, inspect guest choices | Arrivals, admissions, chair occupancy and wait times |
| 11:30–14:00 | Watch the lunch rush: full dining rooms, queues and guests moving on to another restaurant | Meals sold, seats in use, queues, food left and meal margin |
| 14:00–16:00 | Monitor fatigue, close underused capacity and protect return routes | Departures, last rides and unresolved guests |
| After close | Settle the day, repair equipment and plan tomorrow | Profit, cash bridge, complaints and comparisons |

At M8, repeat a simple day with fixed conditions. At M9 add dates, weekends, forecasts and overnight scheduling. Freeze the simulation during planning. Preview major construction while open and apply it between days. Allow safe operating changes during the day.

**First scenario objective.** End seven operating days with positive cumulative operating profit, at least $50,000 cash and average departing guest satisfaction of 75/100 or higher. Show progress and explain missed targets. Winning unlocks continued play. Provide a restartable scenario and a separate sandbox.

## 3. Mountain, construction and movement

### Terrain and camera

Use meters, Y up, X/Z horizontal, with a configurable 2,000 m square landscape (larger in later regions, §1), approximately 400–1,100 m elevation, two or three ridges and a gently sloped base. Start with 4 m horizontal samples. Store the sampled terrain separately from display geometry. Split render meshes into chunks and share edge samples to avoid seams. A chosen seed and generator version must reproduce the layout.

Calculate local inclination in degrees from the height gradient. Record signed grade separately as 100 × elevation change / horizontal distance. Use a consistent downhill sign convention. Reject a zero horizontal span before division. On a flat patch, aspect is undefined. Make slope windows configurable so a single noisy sample cannot silently determine trail difficulty.

Pan with drag or WASD, rotate with a secondary drag, zoom toward the pointer and reset with Home. Support a trackpad-friendly alternative. Clamp the camera above terrain. Ignore construction clicks over UI. Keep a north indicator, a scale reference and an escape route from every tool.

### Trail tool

1. Select a starting point, add control points downhill and preview a smoothed centerline. Drag points to revise. Escape cancels.
2. Resample along arc length, project onto the terrain and build a width corridor. Preview clearing, construction cost and maintenance.
3. Flag sustained uphill stretches, sharp self-intersections, invalid endpoints and protected structures. Permit an isolated draft but require a valid return path before opening.
4. Confirm once. Clear only affected vegetation and create the trail and graph edges together. Cancellation leaves money, trees and graph unchanged.
5. Display surface length, vertical drop, average angle, steepest sustained section, width, difficulty, open status and hourly traffic.

Begin with green circle, blue square, black diamond and double diamond. Rate a trail by its average pitch from start to end, with provisional bands below 10°, 10–20°, 20–30° and 30° or higher (owner, 2026-12-29; until then its steepest 30 m decided). A short steep stretch does not decide the rating; show the steepest rolling 30 m beside it, over the available length for short runs. Add explicit adjustments for narrow corridors and obstacles. Display the deciding factor. Keep temporary ice or poor coverage in a separate condition warning. Place symbols alongside color.

### Lift tool

Select lower and upper stations. Sample the entire line and preview towers, clearance, cost and capacity. Reject unsuitable stations, terrain intersections and excessive spans using configurable game rules. Two moving strands and turnaround arcs carry chairs around a closed loop. Board at the lower station in queue order. Unload at the top before assigning a trail.

| Lift preset | Best for | Seats | Line speed | Dispatch interval | Ideal riders/hour |
|---|---|---:|---:|---:|---:|
| Double | green runs, lower mountain | 2 | 2.3 m/s | 6 s | 1,200 |
| Fixed quad | green runs, lower mountain | 4 | 2.5 m/s | 6 s | 2,400 |
| Express quad | mid-mountain | 4 | 5.0 m/s | 6 s | 2,400 |
| Express six | base to summit | 6 | 5.0 m/s | 6 s | 3,600 |
| Gondola | base to summit | 8 | 6.0 m/s | 10 s | 2,880 |

The player chooses the model when building (owner, 2026-12-27). Every model has a profile picture, shown with its price and figures. "Best for" is advice, not a rule. From base to summit the player picks between the gondola and the six-seat express. Gondola guests walk into a closed cabin through its doors and out again at the top.

Ideal throughput equals seats × 3,600 / dispatch seconds. Faster travel reduces ride time. Throughput increases only if dispatch or occupancy changes. Measure actual throughput from boarding events. Closing a lift stops boarding, drains occupied chairs and reroutes the queue. Block demolition while anyone is aboard.

### Guest simulation

Represent the resort as directed edges. Lifts go uphill, runs descend and walking links connect stations, shops and exits. Add intersections only at intentional junctions. A visual crossing does not automatically connect routes. Validate that an admitted skill group has a path from the base through a compatible run and back to the exit.

Each guest has a stable ID, skill, budget, admission type, equipment, hunger, energy, patience, preferences and a visit history. Beginners favor gentle runs. Experts value variety. Passholders may still buy lunch or rent equipment. Start with individual guests and add family groups later.

- **Arrival** — check parking and reachable activities, then admit or log a reason for turning away. A paid guest who leaves early remains a paid visit unless explicitly refunded.
- **Choice** — filter unreachable, unaffordable and unsuitable options. Compare remaining choices by preferred difficulty, novelty, travel time, expected queue and need urgency. Break ties deterministically.
- **Movement** — follow distance along the chosen path. Vary speed with skill, slope and snow. Clamp lateral S turns inside the corridor. Slow for nearby riders and narrow sections. Represent distant guests with cheaper visuals.
- **Service** — queue, reserve a server, fulfill the order and release capacity. Charge once at fulfillment. A guest who abandons the line pays nothing.
- **Departure** — record satisfaction, spending, completed runs, waiting and the main reason for leaving. Track unresolved routes separately. If no exit is reachable, log a recovery and arrange a simulated staff return.

Keep queue, riding, skiing, walking, service and departed states mutually exclusive. Never count one guest in two locations. Replan on a relevant closure or decision point. Avoid recalculating every path every frame.

## 4. Operating the business

### Facilities and constraints

| Facility | What limits sales or service | What the player can change |
|---|---|---|
| Parking | Spaces, arrivals and turnover | Expand lot, adjust fee |
| Ticket window | Staff and transaction time | Open another window, change next day's price |
| Restaurant (in the lodge or standalone) | Seats, set by its size, and the food prepared for the day | Set the day's food; build another restaurant |
| Rental shop | Available sets and return time | Buy equipment or expand staffing |
| Lift | Dispatch, seats and downtime | Hours, maintenance and upgrades |

The base lodge is the largest building and combines the ticket window, the rental desk and a restaurant. Implement service points independently so a combined lodge and a later standalone restaurant use the same queue and sales logic.

**Restaurants (owner, 2026-12-27).** Keep them simple. A restaurant has a build cost, a fixed daily operating cost (staff and energy included) and a number of seats set by its size. Each day the owner sets how many meals to prepare. Ingredients are bought for that many meals, and whatever is left at closing is wasted. A meal sells for $20 and its ingredients cost $7; the price is fixed for now. With too few guests, the daily cost and the unsold food make a loss. With about the right number, the restaurant makes a profit. With more guests than seats or food, guests go unserved and leave bad reviews. When a dining room is full, a hungry guest usually goes to another restaurant they can reach, and only queues for a seat if there is none. A guest who waits too long, or finds the food sold out, leaves hungry and complains. Seats are the real limit. Capacity is added by upgrading a restaurant to its next size or by building another one (owner, 2026-12-28, M8); there are no extra counters or shifts.

**Staffing (owner, 2026-12-28).** Staffing is automatic. The player manages the resort's infrastructure, capacity, guest experience and profitability, not employees: there is no hiring, scheduling, individual staff or staff screen. Each facility's staff follows from its configuration. A ticket office has exactly one administrator and automated ticket machines (four by default, 45 simulated seconds per sale); its machine count sets its throughput and is the player's setting. A restaurant's service depends on its kitchen, seats and food; a rental desk's on its counters and sets; the base lodge's on its seats; parking is automated and limited by spaces; lifts keep their own operation. Service points use first-in, first-out lines with patience and abandonment. Wages are part of each facility's daily operating cost, set by its kind and size; there is no separate payroll (owner, 2026-12-28, for M8).

**Lunch and patience (owner, 2026-12-28).** Restaurant demand peaks naturally at lunch: most meals between 11:00 and 14:00, around noon, from each guest's own lunchtime and hunger, never from fixed quotas. How long a guest waits in line depends on the facility and on the guest's own patience: ticketing 15–30 minutes, rentals 20–40, restaurants 5–20 (configurable). A guest who gives up on a restaurant line tries another restaurant it can reach or goes back to skiing; it does not leave the resort for that.

### Attendance and pricing

Lock quoted admission prices for the day. Calculate potential day-ticket demand separately from passholder visits. Begin with a simple adjustable model.

    priceFactor = clamp((ticketPrice / referencePrice) ^ (-elasticity), 0.25, 2.0)
    expectedDayVisitors = baseDemand × priceFactor × calendar × weather × reputation

Use a positive price floor and a separate free-entry rule. Start at $75 reference price and 1.3 elasticity. Use neutral multipliers until their systems exist. Generate potential arrivals in time bands, then count actual admission events. Track lost demand by cause. Apply reputation changes the next morning so the current queue cannot create an immediate demand feedback loop.

Season passes produce cash once at purchase. For the game, defer the sale and recognize equal portions over scheduled season days, with a final rounding adjustment. A scan records attendance only. Its days are those of the calendar: from the day of sale to the last day of the season, 126 in a full winter of 2026–27 and 128 in 2027–28.

### Ledger and settlement

Store money in integer cents. Each posting has a unique event key, simulation time, category, source entity and amount. Retrying an event must have no financial effect. Record refunds as linked reversals. Treat the following as a simplified management model.

| Event | Cash effect | Profit effect |
|---|---|---|
| Day ticket or completed meal | Increase once | Revenue when delivered |
| Pass sold | Increase once | Recognize over scheduled season days |
| Ingredients purchased | Decrease once | Expense when consumed or wasted |
| Wages, energy, routine maintenance | Decrease when paid | Expense when incurred |
| New lift constructed | Decrease by purchase cost | Depreciation over configured useful life |
| Loan drawn or principal repaid | Increase or decrease | None |
| Loan interest | Decrease when paid | Financing expense |

Operating profit equals recognized sales less ingredient use, wages, utilities, maintenance, overhead and depreciation. Show interest below operating profit. Net result here excludes taxes. Closing cash equals opening cash plus receipts and borrowing less supplier payments, payroll, operating payments, investment, principal and interest. Reconcile the two views daily.

**Worked acceptance fixture · One ordinary day**

| Item | Calculation | Amount |
|---|---|---:|
| Day tickets | 180 × $75 | $13,500 |
| Pass visits | 60 scans, no new cash | $0 |
| Pass revenue released | Prior sales allocated today | $600 |
| Meals | 120 × $20 | $2,400 |
| Rentals | 30 × $40 | $1,200 |
| **Recognized revenue** | | **$17,700** |
| Food consumed | 120 × $7 | $840 |
| Payroll | | $6,000 |
| Lift energy | | $1,200 |
| Grooming and maintenance | | $1,500 |
| Other overhead | | $1,000 |
| Depreciation | | $500 |
| **Operating expenses** | | **$11,040** |
| **Operating profit** | | **$6,660** |

Assume inventory is replenished for exactly $840, all current bills are paid, and no loans or construction occur. Cash receipts are $17,100 and cash costs are $10,540. Opening cash of $50,000 closes at **$56,560**. The $100 difference between profit and cash growth is $600 of deferred revenue released less $500 of depreciation.

**Lunch experiment.** Run the same seed with one restaurant and three food settings: too little (it sells out and hungry guests complain), about right, and too much (food is wasted). With $20 meals, $7 of ingredients and a fixed daily cost, profit should be highest at the middle setting. Then, on a crowded day, build a second restaurant. If the first dining room was full, more meals are sold, fewer guests leave hungry and the report names seats or food as the limit.

**Failure and recovery.** Reject unaffordable discretionary construction before changing the world. Mandatory payments can trigger a cash shortfall. Show the amount due, available credit and remedies. Allow one planning period to obtain financing or sell eligible assets. End the scenario only if required payments still cannot be met. Avoid automatic borrowing.

## 5. Winter operations, presentation and feedback

At M9 sample daily weather from a seeded sequence. Show seven days of forecast with uncertainty. Apply wind closures per exposed lift and record downtime. At M10 track snow depth, coverage and surface condition on a grid coarser than the terrain. Update at fixed simulated intervals. Account for snowfall, production, compaction, melt, elevation and aspect. Grooming redistributes and compacts existing snow. It cannot create snow.

Grooming is the owner's call, trail by trail (owner, 2026-12-27). A groomed trail shows corduroy. An ungroomed trail keeps natural snow with no corduroy. Beginners and intermediates pick ungroomed runs less often and lose satisfaction on them. Some advanced and expert guests prefer them. Each groomed trail is charged every night by its area, and the charge is booked as grooming in the daily accounts. Machine hours and fuel refine that charge once groomers are scheduled.

Charge snowmaking by metered water and energy, limited by equipment, available water and a configurable temperature or wet-bulb rule. Display the estimate before scheduling. A closed return trail must trigger a connectivity check before more riders board. Provide a reason and reopening condition for every closure.

### Screen layout

Laid out like the management games of the kind of Two Point Hospital, with original art in the style of the mountain. Every function has a button; keys are shortcuts (owner, 2026-12-28).

| Region | Contents |
|---|---|
| Main bar, bottom left | Lifts, trails, buildings (snow with M10) · guests, resort, money, map · menu |
| Status, bottom right | Cash and today's change, guests, mood, reputation, time, pause and speed, and the button that opens the day (forecast with M9); camera buttons above it |
| Top left | The resort's sign with its stars; alerts under it |
| Top right | The goal, which makes room for the card on the right |
| Card on the right | What is selected: details, relevant actions, restrictions and consequences. While building: the draft's figures, what is in its way and what it costs |
| Above the main bar | The open construction panel (models to choose from, confirm, undo and clear), or the map views: slope, difficulty, trail usage, lift waits and connectivity (snow depth with M10) |
| Windows | Guests, resort, money (overview, prices, accounts, bank) and menu |
| End-of-day report | Receipts, profit, cash change, service failures and comparison to yesterday |

Always distinguish projected, observed and theoretical values. Provide text alongside symbols, remappable shortcuts, scalable labels and a reduced-motion option. Empty charts should explain what event populates them. An alert should focus the affected object when selected.

Use faceted snowy slopes, dark evergreens, blue shadows and warm windows. Reserve bright jackets for moving guests. At mountain scale emphasize flow and routes. At station scale show seats, queues and turns. At close range show subtle ski tracks and pole movement. Layer wind, machinery and lodge ambience by distance. Preserve a clear view of queues through trees and buildings.

## 6. Engineering plan

**Proposed stack.** Unity 6 with URP, C#, Git, macOS development and Windows as a second build target. Pin the exact editor and package versions found or chosen at setup. Prefer a compatible existing installation. Record deviations and migration implications before changing an established project. Use local procedural placeholders first. Keep an asset license log for external art or audio.

### Boundaries and ownership

| Area | Owns | Verification |
|---|---|---|
| Core | Stable IDs, seed streams, clock, commands | Replaying an ordered input sequence |
| Terrain and environment | Height samples, slope queries, trees, render chunks | Synthetic planes and seam tests |
| Trails, lifts and buildings | Placement rules, capacity, lifecycle and graph edges | Valid and invalid construction fixtures |
| Guests | Decisions, routes, motion state, needs and visits | State conservation and reachable exits |
| Economy | Quotes, transactions, inventory costs, financing and reports | Ledger fixture and duplicate retries |
| Weather and snow | Forecasts, snow grid, operational restrictions | Freeze, thaw and closed-route scenarios |
| Presentation | Camera, meshes, animation, input and UI | Play Mode interaction checks |
| Persistence | Versioned snapshots, migrations and recovery | Save, load, continue and compare |

Keep testable simulation logic in ordinary C# where practical. Unity components present state and translate input to commands. Store adjustable definitions in authored configuration assets and copy runtime values into session state. Create modules only when first used. Avoid a single global manager with mutable access to everything.

Suggested layout under Assets/_Project is Core, Terrain, Environment, Camera, Trails, Lifts, Guests, Buildings, Economy, Weather, Snow, UI, SaveSystem, Editor and Tests. Keep editor-only logic out of player builds. Store design and verification notes in docs. Track Unity metadata alongside assets and ignore generated caches.

### Simulation contract

1. Apply pending commands in stable order. Validate geometry, connectivity, ownership and budget before changing state.
2. Advance time and environment. Apply closures and update the network version when availability changes.
3. Generate arrivals, advance service queues and transport, update movement and guest needs.
4. Emit uniquely keyed events for completed admissions, orders, resource use and other billable actions.
5. Post events once, update metrics and publish a read-only snapshot for UI and rendering.
6. At close, stop admissions, bring guests home and settle once per day. Persist only at consistent tick boundaries.

Start with a fixed simulation tick and interpolated rendering. Preserve event ordering at every speed. Use separate seeded random streams for terrain, guests and weather. Cosmetic randomness must never change receipts. Use substeps or scheduled events for chair dispatch and arrivals. Do not skip charges when accelerating time.

Use a flat terrain fixture before M1, an unlimited quote provider before M8, simple looping test guests before M6 and a fixed operating day before M9. Label these development fixtures. Replace them as each owning system arrives. Add a minimal inspection panel with each feature so earlier steps remain testable.

A save contains schema version, generator version, seed and random states, terrain modifications, IDs, network, queues, in-flight riders, guest needs, snow, clock, balances, outstanding obligations and settlement keys. Write to a temporary file, validate it and preserve the last known good save before replacement. Reject unsupported future versions with a useful message.

### Quality targets and risks

- Start with 100 guests, then 500. Record hardware, editor or player build, resolution, speed, frame-time percentiles, simulation time per tick and allocations. A provisional goal is 30 FPS at 1080p with 500 visible guests at normal speed on the owner's development machine. Measure before promising scale.
- Treat 1,000 to 10,000 visits as stress experiments. Distinguish daily visitors, simultaneous agents and visible models. Keep service counts exact when reducing visual detail.
- Compare one day at 1× and 10× with identical inputs. Admissions, completed orders and final cents should match. Track stuck guests and recovery events separately.
- Prioritize graph correctness, financial reconciliation and reliable edits before art polish. If the schedule slips, cut decorative variants, advanced credit products and alternate maps first.

## 7. Delivery roadmap

Each numbered line is a separately assignable Claude Code task. The text after the dash is the minimum evidence for that step. A milestone closes when the integrated result also meets its gate. Use a short test report for every step, even when no automated test is appropriate.

| Block | Steps | Estimated owner effort | Outcome |
|---|---:|---:|---|
| M0–M2 | 20 | 13–22 h | Inspectable mountain |
| M3–M4 | 19 | 18–30 h | Construction sandbox |
| M5–M6 | 19 | 18–33 h | Visible guest simulation |
| M7–M8 | 18 | 14–26 h | First playable business |
| M9–M12 | 32 | 27–51 h | Winter campaign |
| M13–M14 | 16 | 20–41 h | Demo candidate |
| **Total to the demo** | **124** | **110–203 h** | **Before contingency** |
| M15–M17 | 16 | Not estimated; after 15.2 has measured larger maps | Full game: the path through the regions |

M0–M8 totals 76 steps and 63–111 hours. Treat all estimates as initial planning assumptions for an AI-assisted solo developer. They include prompting, review, testing and routine fixes. Allow another 30–50% for integration and rework. Track elapsed time separately from active owner effort. Re-estimate after M2 and M5. No launch date is implied.

### M0 · Project foundation · 2–4 h

- [ ] **0.1** Inspect the workspace and establish the Unity project — record editor, pipeline, project root, baseline errors and launch status. Preserve existing work.
- [ ] **0.2** Establish minimal runtime, editor and test boundaries — compile without player references to editor assemblies.
- [ ] **0.3** Add a repeatable scene setup command and a minimal clock fixture — running twice leaves one camera, light and simulation root.
- [ ] **0.4** Add test and batch verification commands — record actual results, exit codes and log locations.
- [ ] **0.5** Document onboarding, repository hygiene and progress tracking — a fresh checkout has reproducible setup instructions.

**Gate.** Open the baseline scene, run a smoke test and explain how to repeat it. Report any unavailable verification explicitly.

### M1 · Mountain generation · 6–10 h

- [ ] **1.1** Define coordinates and units — round-trip a known map point.
- [ ] **1.2** Build the sampled grid and mesh chunks — verify dimensions, winding, indices and shared edges.
- [ ] **1.3** Generate seeded peaks, ridges and valleys — compare two runs with the same seed.
- [ ] **1.4** Add bounded terrain detail — preserve elevation limits and continuity.
- [ ] **1.5** Reserve a buildable base — prove the starter lodge and lower station fit.
- [ ] **1.6** Query height, slope and aspect — check flat and known inclined planes.
- [ ] **1.7** Add camera controls — pan, rotate, zoom and reset without clipping.
- [ ] **1.8** Add terrain inspection and slope overlay — match displayed samples to query results.

**Gate.** Find a base site and a plausible downhill corridor on the default seed.

### M2 · Landscape and art direction · 5–8 h

- [ ] **2.1** Add faceted snow shading — inspect adjacent chunks in sunlight.
- [ ] **2.2** Expose steep rock — changing the threshold changes coverage predictably.
- [ ] **2.3** Create original conifer variations — inspect silhouettes at three zoom levels.
- [ ] **2.4** Distribute trees by slope and elevation — reproduce positions from the seed.
- [ ] **2.5** Create clearings and protect starter sites — check exclusion masks.
- [ ] **2.6** Tune light, sky, shadows and haze — capture wide and close views.
- [ ] **2.7** Batch vegetation — compare draw calls before and after.

**Gate.** The base, ridge and forest corridors remain distinguishable without overlays.

### M3 · Trail construction · 8–14 h

- [ ] **3.1** Pick terrain under the pointer — UI clicks never place points.
- [ ] **3.2** Draw and edit a centerline — remove the last point without losing earlier ones.
- [ ] **3.3** Smooth and resample curves — avoid loops on tight turns.
- [ ] **3.4** Set width — show both edges and detect self-intersection.
- [ ] **3.5** Project the trail ribbon — inspect steep bends for gaps and flicker.
- [ ] **3.6** Apply tree clearing on confirmation — cancel leaves every tree intact.
- [ ] **3.7** Calculate distance, descent and sustained pitch — verify a known ramp.
- [ ] **3.8** Assign difficulty — test thresholds and display the deciding factor.
- [ ] **3.9** Complete preview, quote, commit and removal — reject invalid paths without side effects.

**Gate.** Draw three distinct runs and inspect their metrics after changing camera angle.

### M4 · Chairlifts · 10–16 h

- [ ] **4.1** Select terminals — reject reversed or overlapping placements.
- [ ] **4.2** Sample line clearance — detect a ridge between valid endpoints.
- [ ] **4.3** Place towers — verify span limits and terrain contact.
- [ ] **4.4** Generate cable loops — verify continuity at both turnarounds.
- [ ] **4.5** Orient stations — show entry and exit anchors.
- [ ] **4.6** Build seat variants — match visible seats to configured capacity.
- [ ] **4.7** Animate circulation — preserve spacing through both turns.
- [ ] **4.8** Derive dispatch and capacity — reproduce the three preset values.
- [ ] **4.9** Validate placement and quote construction — show the first blocking reason.
- [ ] **4.10** Add controls and status — test stop, resume and removal with simulated occupancy.

**Gate.** Construct a working loop from base to summit and back via a marked run.

### M5 · NPC movement · 10–18 h

- [ ] **5.1** Generate a seeded guest roster — unique IDs and stable counts.
- [ ] **5.2** Add miniature skiers and snowboarders — inspect silhouettes in motion.
- [ ] **5.3** Move by path distance — reach endpoints at different frame rates.
- [ ] **5.4** Add varied turns — remain within narrow trail bounds.
- [ ] **5.5** Adjust speed by pitch and skill — enforce minimum and maximum speeds.
- [ ] **5.6** Add local spacing — avoid persistent blockage at a merge.
- [ ] **5.7** Form a boarding queue — confirm first-in order.
- [ ] **5.8** Board and ride — no occupied seat has two guests.
- [ ] **5.9** Unload and descend — complete three loops without lost guests.
- [ ] **5.10** Run 100 and 500 guest trials — record performance and state totals.

**Gate.** Watch a continuously operating, populated lift and trail with conserved guest counts.

### M6 · Decisions and routing · 8–15 h

- [ ] **6.1** Define guest profiles — inspect skill and budget distributions.
- [ ] **6.2** Build directed connections — crossing lines stay separate without a junction.
- [ ] **6.3** Find reachable paths — flag disconnected exits.
- [ ] **6.4** Select suitable runs — beginners reject expert-only descents.
- [ ] **6.5** Estimate waits and choose alternatives — compare a crowded and an empty lift.
- [ ] **6.6** Evolve hunger, fatigue and spending intent — generate requests without charging.
- [ ] **6.7** Record satisfaction drivers — explain each deduction.
- [ ] **6.8** Manage arrivals, closures and exits — drain a closed queue without duplicating riders.
- [ ] **6.9** Inspect a guest — show destination, last decision and alternatives.

**Gate.** Close a popular route mid-day and account for every affected visitor.

### M7 · Facilities · 6–12 h

- [ ] **7.1** Place footprints — preview rotation and access.
- [ ] **7.2** Validate grounding and overlap — reject obstructed entries.
- [ ] **7.3** Create the base lodge — connect walking paths and seating.
- [ ] **7.4** Serve meals — verify food prepared, sold and wasted, seat use, and guests leaving a full dining room for another restaurant.
- [ ] **7.5** Process ticket requests — issue one admission record per paid visit fixture.
- [ ] **7.6** Rent equipment — conserve available, rented and returned sets.
- [ ] **7.7** Handle parking — record arrivals rejected by a full lot.
- [ ] **7.8** Integrate staffing and queues — show how an extra server changes throughput.

**Gate.** Observe an arrival, a lift ride, lunch and departure in one visit.

### M8 · Business simulation · 8–14 h

- [ ] **8.0** Audit the economy — one configurable place for every price and cost, no duplicate financial logic (added by the owner, 2026-12-28).
- [ ] **8.1** Implement the ledger — reject duplicate postings and support linked reversals.
- [ ] **8.2** Load the inherited scenario and enforce construction budgets — no charge for starter assets.
- [ ] **8.3** Sell day tickets — compare demand under two prices and the same seed.
- [ ] **8.4** Sell and scan passes — reconcile deferred balances without charging repeat visits.
- [ ] **8.5** Post food sales and costs — reproduce the lunch experiment.
- [ ] **8.6** Post rentals and parking — verify rental returns generate no second sale.
- [ ] **8.7** Upgrade facilities, with automatic operating costs — three sizes per facility, wages included in each one's daily cost, no payroll to manage (owner, 2026-12-28; replaces "Pay staff").
- [ ] **8.8** Meter lift energy, grooming, overhead and depreciation — compare open and idle costs.
- [ ] **8.9** Settle and report periods — reproduce the worked fixture and reject a second close.
- [ ] **8.10** Handle financing, recovery and scenario results — test profitable, rescued and insolvent paths.

**Gate.** Play seven repeatable days, make a profitable operating change and reconcile the closing balance. Provide a minimal playable dashboard here.

### M9 · Calendar, regional market and weather · 6–12 h

Revised by the owner on 2026-12-28. Every step brings its own part of the interface.

- [ ] **9.1** Calendar and winter season — real dates, US Thanksgiving to March 31, on to the next winter.
- [ ] **9.2** Time controls with the calendar — the same day at every speed, settled once.
- [ ] **9.3** Operating hours — opening, last admission, last chair, closing, settlement; the clock stops every evening.
- [ ] **9.4** Regional market capacity — 250 guests a day to start with, 3,000 at the very most.
- [ ] **9.5** Weekday and holiday demand — a holiday takes the weekday's place.
- [ ] **9.6** Attractiveness and awareness — growth with diminishing returns, a fifth of the way each day.
- [ ] **9.7** Weather generation — seeded days of a New England winter.
- [ ] **9.8** Weather impact — demand, wind limits by lift model, powder days, full closures.
- [ ] **9.9** Seven-day forecast — less certain the further ahead, clearly apart from what was observed.

**Gate.** A storm changes operations, guest decisions and income in the same day; a whole winter is played from Thanksgiving to March 31 and its books agree.

### M10 · Snow operations · 8–15 h

Revised by the owner on 2026-12-28. Every step brings its own part of the interface; the visuals are built apart, on a contract both sides share.

- [ ] **10.1** Snow simulation — a snow of its own for every 50 m of trail and a light model for the rest of the mountain; the same seed gives the same snow.
- [ ] **10.2** Natural snowfall and melting — snow, settling, thaw, rain and frost by height and aspect; no water appears or gets lost.
- [ ] **10.3** Seven conditions — powder, groomed, hardpack, icy, slush, thin cover, moguls, with clear precedence.
- [ ] **10.4** Skier wear — real traffic wears surfaces, more on busy and narrow trails, the same at every speed.
- [ ] **10.5** Snowmaking — coverage, three levels, temperature limits, depth targets, priorities, a daily budget and real costs.
- [ ] **10.6** Reservoir — three sizes; water is never negative and none is lost.
- [ ] **10.7** Grooming — a fleet, policies and priorities, scheduled overnight within its capacity; it makes no snow.
- [ ] **10.8** Day and night — 24 hours without a gap; skipping the night gives the same snow and the same money.
- [ ] **10.9** Opening and closure — by the thinnest stretch and the difficulty; nobody is left without a way back.
- [ ] **10.10** Mountain integration — natural and made snow for the whole mountain through the contract.
- [ ] **10.11** Snow management interface — overlays, installation, fleet, water, costs, warnings, all by mouse.
- [ ] **10.12** Economy and guests — every purchase and cost in the ledger, once; snow quality in satisfaction, routes and demand.
- [ ] **10.13** Preseason and opening — November 1 to March 31; the player opens the season when the mountain is ready.

**Gate.** Compare two identical warm spells with and without overnight snowmaking. Report extra operating hours, cost and resulting margin.

### M11 · Management interface · 8–14 h

- [ ] **11.1** Integrate the HUD — verify counters against simulation snapshots.
- [ ] **11.2** Consolidate build tools — test cancel and invalid placements.
- [ ] **11.3** Add financial trends — drill down from daily totals to events.
- [ ] **11.4** Show guest segments — reconcile arrivals, departures and visitors still present.
- [ ] **11.5** Map waits — distinguish estimates from observed waits.
- [ ] **11.6** Map crowding — normalize by available trail area.
- [ ] **11.7** Integrate terrain, connectivity and snow overlays — retain a readable legend.
- [ ] **11.8** Prioritize alerts — deduplicate warnings and focus the relevant object.

**Gate.** Diagnose a bottleneck, act and verify the result without using developer tools.

### M12 · Saves, companies and the main menu · 5–10 h

Revised by the owner on 2026-12-29. One save is one resort company. Unlocking upgrades (12.6 before) waits for a later milestone about progression.

- [ ] **12.1** World architecture — company, world, region and resort with ids of their own; one region is playable.
- [ ] **12.2** Save format — versioned, the same on every platform, exact to the last bit, checked for damage, able to migrate.
- [ ] **12.3** Terrain and construction — the map from its seed, what the player built from the save; nothing paid or felled twice.
- [ ] **12.4** Economy, calendar, weather and snow — no day, bill or snowfall counted twice.
- [ ] **12.5** Save anywhere — at every moment, guests on chairs and orders in the kitchen included.
- [ ] **12.6** Manual and automatic saves — any number of named ones; five rolling automatic ones and every season's end.
- [ ] **12.7** Safety, export and import — an interrupted write loses nothing; a foreign file is trusted in nothing.
- [ ] **12.8** Contract with the menus — everything a save list shows without loading a game.
- [ ] **12.9** Difficulty and new company — Easy, Normal, Hard and Sandbox in one table.
- [ ] **12.10** Company finance — one cash, a result for each resort.
- [ ] **12.11** Performance — measured with up to 3,000 guests, no visible stop for an automatic save.

**Gate.** Reload a lunch rush with guests on chairs and orders in progress, and other hard moments; the game that goes on is the one that was never interrupted, to the cent and to the last digit.

### M13 · Scale and stability · 8–16 h

- [ ] **13.1** Establish reproducible benchmarks — record hardware and baseline metrics.
- [ ] **13.2** Pool frequently recreated guest views — measure allocations and stale state.
- [ ] **13.3** Batch repeated geometry where profiling warrants it — compare draw calls.
- [ ] **13.4** Add distance-based detail — inspect transitions during zoom.
- [ ] **13.5** Reduce distant visual updates — verify unchanged guest and money totals.
- [ ] **13.6** Cache routes — invalidate on affected closures.
- [ ] **13.7** Stress increasing loads — identify the first bottleneck and tested ceiling.
- [ ] **13.8** Run a multi-day soak test — report memory, stranded guests and ledger drift.

**Gate.** Publish measured limits and known issues. Skip speculative optimizations when evidence shows no benefit.

### M14 · Demo preparation · 12–25 h

- [ ] **14.1** Refine buildings — preserve footprints, service anchors and readability.
- [ ] **14.2** Refine lifts — inspect cable and chair alignment.
- [ ] **14.3** Refine guests — inspect turns, boarding and unloading.
- [ ] **14.4** Add weather effects — preserve visibility of warnings.
- [ ] **14.5** Add bounded tracks — measure memory after a busy day.
- [ ] **14.6** Mix audio — verify volume controls and asset rights.
- [ ] **14.7** Guide the first session — observe a new player opening the hill and reading profit.
- [ ] **14.8** Produce desktop builds — record platform-specific launch, save and reload tests.

**Gate.** A new player can finish a day without developer assistance. List untested platforms and unresolved defects. A build alone is insufficient evidence of a successful launch.

### M15 · Regions and larger maps

M15 to M17 are the owner's final goal of 2026-12-29 (§1). They are an outline: each milestone is worked out again with the owner before it begins.

- [ ] **15.1** One definition for each region — tier, place, map size, relief, climate, season, holidays and market in one table; New England comes out exactly as it is today.
- [ ] **15.2** Larger maps — generate, show, build on, save and load 4, 6 and 8 km a side; report frame time, memory, loading time and save size against 2 km, and name the largest size for each tier.
- [ ] **15.3** Mountains after real places — decide how the relief is made and log the license of any elevation data before it enters the project; green to black runs are possible in every region.
- [ ] **15.4** Several valleys and bases — a guest skis into the next valley and is back at its own base before closing; nobody is stranded.
- [ ] **15.5** Choosing a region on a map of the world — both starting regions can be chosen; locked ones say what they ask for.
- [ ] **15.6** Northeast China — a whole winter is played there and its books agree.

**Gate.** Found one company in each starting region, play a winter in both, save and reload them; the two winters differ in weather, guests and what the player has to do.

### M16 · Moving up

- [ ] **16.1** Conditions for the next tier — rating and money with their progress, judged once at the end of a season; no way to pass them by reloading or by borrowed money.
- [ ] **16.2** A resort in a new region — paid once from the company's cash; the old resort and its history stay.
- [ ] **16.3** Several resorts in one company — saved and loaded together, one played at a time; what the others earn meanwhile is explained and reconciles with the ledger.
- [ ] **16.4** Unlocking upgrades — which are earned and how (put off in M12).
- [ ] **16.5** Balance of the path — measured winters from the start to the top tier at every difficulty.

**Gate.** Take one company from a starting region into the second tier. Its cash, its loans and both resorts' results agree to the cent, before and after a reload.

### M17 · The great mountains

- [ ] **17.1** Japan — deep snow decides how the resort is run; a whole winter reconciles.
- [ ] **17.2** California and the American West — a great storm closes and then fills the mountain; a whole winter reconciles.
- [ ] **17.3** Colorado — a top-tier map at the size chosen in 15.2, within the limits measured in M13.
- [ ] **17.4** The Alps — three valleys joined by lifts in the manner of Les Trois Vallées.
- [ ] **17.5** The whole path — a new player understands what the next region asks for and gets there without help.

**Gate.** Play one company from a starting region to the top tier. In the Alps, follow a guest through all three valleys and back to its own base before closing.

## 8. Claude Code execution contract

### First contact

Read the current user request, repository instructions, this brief and any existing progress notes. Inspect the actual repository before deciding what exists. Separate the game requirements from adjustable defaults. Record a material change and its impact before treating it as a new baseline. When asked for a review, leave the repository unchanged.

### Working on one step

1. State the assigned step, prerequisite evidence, planned changes and acceptance check. Use existing conventions.
2. Implement the narrowest complete change. Prefer repeatable setup scripts for scenes and prefabs. Preserve hand-authored assets and existing work.
3. Exercise the smallest relevant tests and the available regression suite. For visual changes, inspect Play Mode when available or describe the precise pending check.
4. Record what ran, what passed, what failed and what remains unverified. If Unity is unavailable, distinguish static inspection from compilation and gameplay verification.
5. Update progress when the tracking file exists. Do not mark a step complete if required evidence is missing. Stop at the assigned boundary. Suggest a commit message and follow the owner's Git instructions. Never publish or push implicitly.

### Project notes

Keep this document as the design baseline. At 0.5 create or reconcile the following without duplicating the entire brief.

| File | Purpose |
|---|---|
| CLAUDE.md | Short operating instructions, setup and verified commands |
| README.md | Installation, opening the project and running tests |
| docs/ARCHITECTURE.md | Implemented boundaries, decisions, fixtures and dependencies |
| docs/ROADMAP.md | Step IDs, status and references to this plan |
| docs/PROGRESS.md | Last verified step, evidence, blockers and next assignment |

Use Planned, In progress, Blocked, Needs verification and Verified as status values. Keep a milestone open until the integrated gate is checked.

### Prompt A · Read-only project intake

Copy this prompt into Claude Code with the brief in the repository root.

~~~text
Read Chairlift_and_Co.md in full as the design baseline for Chairlift & Co.
This is a read-only planning pass. Do not create or modify files,
initialize a project, install packages, launch Unity or run builds.

Inspect the current folder, existing project instructions and Git status.
Identify any Unity project root, editor version and rendering pipeline
that can be established from existing files. Mark unknowns explicitly.

Summarize the player experience and the M8 business loop in your own words.
Explain how guest behavior, lift capacity and lodge service affect cash
and operating profit. Identify the three highest-risk dependencies.
Separate the work required for Step 0.1 from later milestones.

Return a proposed Step 0.1 plan with exact paths, verification checks
and any decisions that genuinely block setup. Stop after the plan.
~~~

### Prompt B · Start only after the intake has been reviewed

~~~text
Implement only Step 0.1 from Chairlift_and_Co.md using the reviewed intake.
Preserve existing files and reuse a compatible Unity project if present.
If a new project is needed, use the agreed location and installed Unity 6
URP setup. Avoid nesting a second project inside an existing Unity project.
Do not replace an existing pipeline or upgrade an editor without approval.

Verify the project root, editor version, render pipeline and baseline
compilation or launch status where possible. If the editor or license is
unavailable, report the exact blocker and the remaining setup check.
List changes, commands, results and any manual verification still needed.
Stop before Step 0.2. Do not create future gameplay systems.
~~~

### Prompt C · Reusable assignment

~~~text
Read Chairlift_and_Co.md, applicable project instructions and the latest
progress entry. Work only on Step <ID>. Quote its acceptance check.
Verify prerequisites from the repository and note temporary fixtures.

Implement the assigned behavior, add proportionate regression coverage
and run the available checks. Preserve unrelated work. Do not expand
into a later step. If a prerequisite is missing, explain the smallest
necessary correction and whether it blocks this assignment.

Report status, changed paths, how to reproduce the behavior, actual test
results, remaining risks and a suggested commit message. Update tracking
if it exists. Stop after this step.
~~~

## 9. Review after the first playable build

Use the same seed for three comparison runs. Hold all other controls fixed and record admissions, average spend, wait percentiles, abandoned meals, guest satisfaction, operating profit and ending cash.

| Experiment | Hypothesis | Evidence that would change the design |
|---|---|---|
| Increase admission from $75 to $90 | Fewer day visitors, potentially shorter queues | Attendance never changes or the ledger charges existing passholders |
| Build a second restaurant | More meals sold if the first dining room was full | Guests still leave hungry and the UI cannot say whether seats or food ran out |
| Add lift capacity | More runs per visitor until another bottleneck appears | Ticket receipts increase merely because the same guests ride more often |

Keep a feature only if it helps the player understand a decision, act on it or enjoy watching the consequences. The first playable build succeeds when the owner can explain why yesterday lost money and test a different plan today.

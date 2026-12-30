# Art requests

The owner's art requests in one place, so none is forgotten while gameplay comes first (D29). Each entry
keeps the owner's own words, what it means in practice, and where it stands. The general rules live in
[ARCHITECTURE.md › Art direction](ARCHITECTURE.md#art-direction); decisions are in its decision log.

Status: **Open** (not started), **Partial** (a placeholder exists, the request is not met yet), **Done**.

When an art pass is planned, work through the Open and Partial entries here first. Add a new entry
whenever the owner gives art feedback, and update the status when a step delivers it (with the step or
commit).

## Overview

| # | Request | Date | Status | Where it stands |
|---|---|---|---|---|
| A1 | Overall style: a bright, cheerful miniature mountain | 2026-12-25 | Guiding | Art direction rules in ARCHITECTURE.md; every step follows them |
| A2 | Gameplay first, art polished slowly afterwards | 2026-12-26 | Guiding | D29: placeholders in the art-direction palette until M3–M8 are playable |
| A3 | Trail signs as real-resort named panels; the owner names trails | 2026-12-26 | Done (placeholder shapes) | Step 3.9, D39 |
| A4 | Lift signs: white panel, black pictogram and text | 2026-12-26 | Open | Planned with D39 for M4, not built yet |
| A5 | Rounder, more detailed guests (keep the motion) | 2026-12-27 | Done (first pass) | Step 5.2 art pass: rounded figures with gear detail; pole plants and arm swing later |
| A6 | Groomed trails look different from snow off the trails, with a clear boundary | 2026-12-27 | Partial | Art pass 2: runs are part of the mountain's own snow, told apart by tone, corduroy and a soft edge (A10), ski tracks on and beside them; rope lines later |
| A7 | The mountain must look like a ski area, seen from afar | 2026-12-27 | Partial | Art pass 2: gullies and drifts, crags, snow-laden trees, diorama edge; to be tuned with the owner |
| A8 | Lifts shaped like a real fixed-grip chairlift | 2026-12-27 | Partial | Art pass 2: full models of towers, rope, chairs and stations; safety nets and lift signs (A4) later |
| A9 | Fine polish of mountain, runs and lifts, and a natural join between run and mountain | 2026-12-27 | Done | Art pass 2 (D71), approved by the owner from pictures; what is left of A6–A8 stays there |
| A10 | The edges of the runs: not the outlined, ragged edge of art pass 2 | 2026-12-27 | Done | Soft blend without an outline, approved by the owner from pictures |
| A11 | A gondola and a six-seat express, and a profile picture of every lift to choose from | 2026-12-27 | Done | Built (D73), approved by the owner from pictures |
| A12 | Buildings for the five facilities, in the game's style but finer; a very large parking lot by the base lodge | 2026-12-27 | Built | Built (D75), committed on the owner's word after seeing the pictures |
| A13 | One interface for every function, laid out like Two Point Hospital, in the game's own style | 2026-12-28 | Built | Built (D96), committed on the owner's word |
| A14 | A pointer in the style of the interface | 2026-12-28 | Built | Built (D110), committed on the owner's word after seeing the pictures, not yet tried in the hand |
| A17 | Mogul runs that are not covered in mounds from edge to edge | 2026-12-29 | Done | Fewer, softer mounds in groups with smooth snow between; approved by the owner from pictures |
| A18 | Buttons to skip a day, in the style of the interface | 2026-12-29 | Built | Two buttons under the sun's track, built (D120); not yet seen by the owner |
| A19 | A character of its own for every region: buildings, weather, plants, landforms | 2026-12-29 | Open, to be discussed later | Belongs to M15–M17 (D123); what affects play is decided, the rest is open; nothing built |

## A1 · Overall style

> 游戏的美术风格，比如那个雪的状态、缆车、人啊这种，我希望是和 Grand Mountain Adventure 2 的那个风格

- The *feel* of a bright, clean, miniature ski mountain: the look of the snow, lifts and people. The
  game's own models, palette and interface stay original (design doc §1); the reference is a mood,
  never something to copy.
- Spelled out in ARCHITECTURE.md › Art direction: near-white snow with soft blue-violet shadows (smooth,
  wind-shaped relief since the Step 5.2 art pass, A7; the Step 2.1 facets stay available as a mode), clear sky with distance haze, dark saturated conifers, small rounded guests in bright
  jackets, simple lifts with one or two accent colours, readability first.

## A2 · Gameplay before art

> 我觉得美术上不需要特别快的细加工，我希望先把整体的游戏性完成！然后美术上慢慢去打磨

- D29. New things start as simple, readable placeholders in the art-direction palette. Art ideas go in
  this file instead of being done on the spot, unless a gate needs the readability or the owner asks.

## A3 · Trail signs as named panels — Done (placeholder shapes)

> 之后得把 label 变成这个形式，然后也可以给 owner 对 trail 命名的功能

- Horizontal panel in the difficulty colour (green, blue, black; later orange for terrain park, red for
  ski patrol), a white rounded badge with the symbol (circle, square, diamond, double diamond), then the
  trail name in bold white; optional direction arrows.
- The player names each trail (any script, Chinese included).
- Delivered in Step 3.9 (D39). Still to polish in the art pass: panel shape and post, arrows.

## A4 · Lift signs — Open

- Same builder as trail signs: white panel, black lift pictogram, black lift name ("Lift 1", or a name
  the player gives). Belongs at each lift's bottom station (and top station).
- Was planned for M4 in D39 but not built. Needs lift naming too (lifts are "Lift N" for now).

## A5 · Rounder, more detailed guests — Done (first pass)

> 其实挺好的，动作挺好的，只是人物最好再圆润一些，然后美术要细节一点

- Keep: the motion — leaning into turns about the feet, skier vs snowboarder stance, bright jackets.
- Change: rounded shapes instead of boxes (capsule or bevelled limbs and torso, a round helmet, softer
  boots and gloves); more detail — jacket and trouser split, gloves, boots and bindings, goggle strap,
  ski tips turned up, board with rounded nose and tail; still no facial detail (A1).
- Later, with the same art pass: pole plants, arm swing and small body motion (design §: "at close range
  show subtle ski tracks and pole movement"); cheaper visuals for distant guests (M13).
- Current state: Step 5.2 art pass (D52, D53) — capsule limbs, ellipsoid body, round helmet with goggle
  lens and strap, face, boots, bindings, gloves or mittens, darker jacket hem and collar, upturned ski
  tips, pole baskets, a board with rounded nose and tail; smooth normals, about 1,270 triangles, one
  shared mesh per equipment and jacket. `Runtime/Guests/GuestFigureFactory.cs` is the one place to change.
- Still open: pole plants, arm swing, small body motion; a cheaper mesh for distant guests (M13).

## A6 · Groomed trails vs off-piste snow — Partial

> 雪道要是 "groomed" 和不是雪道范围内的地方有纹理上的区别

- Owner's reference screenshot (2026-12-27, kept by the owner, not committed): a groomed run with fine,
  regular corduroy ridges running down the fall line, clearly lit and shadowed so the stripes read at
  mid range; the snow beside it smooth and soft with gentle drifts and old curved ski tracks; tracks of
  riders cut through the corduroy; red rope fences on poles marking the run's edge; snow-laden trees.
- What it means here:
  - **Groomed (on the trail ribbon)** — clearly visible corduroy along the trail, groomer-pass bands
    across its width, slightly smoother and brighter than the snow around it; readable from the default
    camera, fading gracefully when a stripe is smaller than a pixel.
  - **Ungroomed (terrain outside trails)** — a different surface: soft, uneven, wind-shaped snow with
    gentle bumps and drifts, no stripes, so the trail edge is obvious without overlays.
  - **Later details** — ski tracks carved into the corduroy where guests pass (with M5–M6 guests), rope
    or fence markers along trail edges and at closures, grooming state changing with snow and groomers
    (M10, 10.8).
- Current state (Step 5.2 art pass): `Shaders/TrailRibbon.shader` lights its corduroy as relief (the
  ridges tilt the normal, so they read as lit and shaded stripes close up) with soft wrap lighting;
  `TerrainSnow.shader` gives the snow off the trails layered wind-shaped relief (drifts, ridges, small
  bumps), so the trail band reads smooth against rougher snow at mid range.
- Still open: ski tracks through the corduroy, rope lines along trail edges, grooming state (M10).
- Owner, 2026-12-27, with a second reference (top-down close view of a base area):
  > 你可以看到雪道还是和山体有明显分割的
  The groomed area and the snow around it are clearly separated: the corduroy stops along a crisp line
  where the groomer's edge left a small lip and step; outside it the snow is criss-crossed by ski and
  snowboard tracks, footprints and soft lumps, inside it is regular stripes. The boundary reads at a
  glance even where both are white. So: a crisp, always-visible trail boundary (berm lip and a thin
  edge line), stronger corduroy, and later tracks in the off-piste snow.
- Art pass 2 (A9, D71): runs are no longer strips laid on the snow. The terrain shader paints them, so the
  off-piste relief calms down toward the edge (a soft one since A10), junctions round into each other,
  and ski tracks weave down the run and through the soft snow beside it. The strip
  (`TrailRibbon.shader`) now only shows the run being drawn.

## A7 · A mountain that looks like a ski area — Partial

> 雪山的样式是不能接受的，完全没有看到滑雪场的感觉

> 这种感觉 远景 (with two reference images of a ski mountain seen from afar, kept by the owner, not committed)

- What the references show: smooth bright snow carrying a lot of mid-size and small relief (wind drifts,
  gullies, bowls, spurs), so the mountain's form reads from far away; forest in dense dark clumps and
  bands with clean open snow between them; warm red-brown rock in streaks on the steep bands and below
  ridges; a low sun from the side that rakes the relief; a cut-out diorama block.
- What it means here: the faceted look of Step 2.1 is replaced by smooth snow with world-fixed relief
  that fades out where it would be smaller than a pixel; trees gather into groves with open glades; the
  sun sits lower and to the side; rock edges break up along the relief instead of following the slope
  threshold as a ruled line, and get a warmer colour.
- Current state (Step 5.2 art pass, D53): all of the above in a first pass (`TerrainSnow.shader`,
  `ForestLayout` v3, `SceneLook.SunEuler` 32°/−70°). The facets stay available (`_Faceting` 1,
  `_SnowDetail` 0).
- Art pass 2 (A9, D71): gullies run down the fall line and drifts lie across the wind, baked per mountain; rock
  breaks along the gullies into tilted faces with strata and snowy ledges; crags and boulders stand on steep and
  sharp ground; every bough of a tree carries snow; the map ends in a cut block with rock layers.
- Still open: open the glades wider where runs will go; tune against the owner's references with the owner.

## A8 · Chairlift look — Partial

> 缆车可以是类似这种造型

- Owner's reference (2026-12-27, top-down close view, kept by the owner, not committed; the feel only,
  our models stay original): a fixed-grip chairlift — two thin dark haul cables; small chairs, each a
  simple bench of a few wooden or orange slats hanging from one thin bent hanger with a grip on the
  cable; slim single-pole towers with a short crossarm; at the terminal a large flat bullwheel (a disc
  with round cut-outs) on one angled column, the cables wrapping round it, a small operator hut nearby.
- Around it in the reference, for later: red-orange safety nets on poles along edges, wooden rail fences,
  slalom gates, ski racks by the huts, snow-covered roofs.
- Where it fits: the lift art pass (with A4 lift signs). The lift's geometry and colours live in its
  runtime view; simulation is unaffected (D29).
- Art pass 2 (A9, D71, `Runtime/Construction/LiftModel.cs`, `ChairMeshFactory.cs`): thin dark rope; benches of
  orange slats on one bent hanger; single-pole towers with a short crossarm, wheel trains and a padded foot; at
  each terminal of a fixed-grip lift a turning disc with round openings on one leaning column; a log hut with a
  snowy roof; wooden rails along the line-up. The express gets an enclosed station of its own. One accent colour
  per model: Double yellow, Fixed quad blue, Express red (six-seat express purple and gondola teal since A11).
- Still open: safety nets, slalom gates, ski racks, lift signs (A4).

## A9 · Fine polish of mountain, runs and lifts — Done

> 我现在需要你精细的polish这个游戏，现在距离我想要的画面相差很远， 对于山体 雪道缆车的部分 我觉得你可以参考 grandmountain adventure2的美术风格。目前npc暂时不需要去polish，主要是山体的美术，雪道，缆车，雪道和山体直接的自然连接 还需要很精细的polish

- Scope (owner, 2026-12-27): the mountain, the runs, the lifts and the natural join between run and mountain.
  Guests are left alone for now. The reference stays a mood (A1): every model and colour is our own.
- What was in the way: runs were strips lying on the terrain (hard double edges, square ends, flicker where
  they crossed); built lifts were still drawn with the coloured lines of the placement preview; trees carried almost no
  snow; steep ground had no form; the map ended in nothing.
- Delivered as art pass 2 (D71); details under A6, A7 and A8 and in PROGRESS.md.
- Owner, 2026-12-27, on the before/after pictures: the direction is right and they are quite happy with it, except for
  the edges of the runs (A10).
- Next: whatever reads wrong in motion or at the owner's usual zoom in the editor; then safety nets and rope lines, lift signs (A4), buildings with M7.

## A10 · Edges of the runs — Done

> 方向非常对！ 其实我挺满意的，我唯一不是很喜欢的是 雪道边缘化的处理，

- What it looked like: a ragged blue line of even thickness down both sides of every run, like an outline from afar and
  torn paper from near. It came from a narrow, steep windrow, an edge that jittered every 2 m, and stray tracks that
  ran along it.
- Three treatments were compared on the same views: a wide soft blend (blurred from near), a clean narrow blend, and a
  rounded bank (an outline again). Chosen: the clean blend, straying in slow bends, with blown-in snow burying the last
  stripes and a low bank that comes and goes. Stray tracks are fewer and swing in and out.
- Owner, 2026-12-27, on the pictures of the new edge: "可以，就这样".
- This softens A6's "crisp, always-visible trail boundary": the boundary still reads at every distance, from the brighter
  packed snow and its stripes, not from a line. Rope lines and safety nets (later) can mark it where that matters.

## A11 · Lift models to choose from — Done

> 高速缆车是那种箱式缆车吗 就是那种 6-8人的

> 嗯嗯 我觉得可以 双人小缆车/和四人蓝色缆车 一般适用于 绿道 或者 小半山， 然后 山上的半山腰缆车 是高速四人， 从山底到山顶 可以选座 gondola或者 6人高速座椅缆车， 每种缆车记得给那种 profile图片， 就是 之后用户可以选择！

- What it means here: Double (yellow) and Fixed quad (blue) for green runs and the lower mountain; Express quad (red) for
  mid-mountain; from base to summit the player picks the gondola or the six-seat express. The places are advice on the
  card; any model can be built anywhere.
- Delivered (D73): the Express six (purple, wide enclosed stations) and the Gondola (teal cabins of eight, a long hall
  on timber legs with a boarding deck). Guests walk onto the deck, step in one after another and show behind the glass.
  Chairs and cabins of the detachable lifts creep through their stations.
- Profile pictures: one per model, all from the same angle, rendered from the real models. They stand on cards along the
  bottom of the screen while the lift tool is on, with the place, figures and price; a click chooses.
- Owner, 2026-12-27, on the pictures: "可以没问题！". The final look of the cards comes with the interface (M11).

## A12 · Buildings for the facilities — Built

> 五种建筑
> * 雪具大厅 32×20 m（售票、租板、厨房、餐厅都在里面），大小跟基地上预留的一样。
> * 售票处 8×6 m，租赁店 16×12 m，餐厅 24×16 m。
> * 停车场 60×40 m，也是基地预留的大小。
> * 每种都有一个入口，在正面中间，门前有一块空地。
>
> 这是刚刚7.1的内容， 我需要你对 这几个楼 进行建模 和优化， 保持 跟整体游戏一样的美术风格， 并且同时 精美一些 不要过分粗糙

> 停车场要那种非常大型的

> 在山底 base lodge 附近建造的

- What it means here: every facility of Step 7.1 becomes a real building in the style of the lifts and trees (small, bright,
  vertex-colored, original), with enough detail to hold up close; each keeps its footprint, its one entrance in the middle
  of the front and the open ground before it. The lot becomes very large, at the foot of the mountain beside the base lodge.
- Delivered (D75): the lodge, a timber hall with a glazed gable between two log wings and a terrace; a yellow ticket
  kiosk; a violet rental barn with skis in its windows; a restaurant chalet with a balcony and a winter garden; smoke from
  the chimneys, lit windows, snow lying thick on every roof. One color per kind, so each is known from afar.
- The lot: 180 × 80 m with 400 places (the first plan was 60 × 40 m), six times the area. Four lanes A–D, a walkway down the
  middle to a timber gate that opens toward the lodge, a coach stop, snowbanks, light masts and a snowplow. The level ground
  at the base was widened downhill for it.
- Owner, 2026-12-27, shown the pictures: "提交吧".
- Owner, 2026-12-27, on the tan lines Step 7.3 drew between the buildings: "不需要棕色步道， 近的话 玩家可以直接走雪路过去 很贴近现实".
  The lines are gone; guests cross the open snow wherever a building is close enough to walk to.
- Still open: cars and coaches come and go with Step 7.7; guests walking in and out with 7.3–7.6.

## A13 · The game's interface — Built

> ok 现在呢 游戏逻辑 已经达到可以demo的阶段了， 但是UI完完全全没跟上， 我需要你 以那种 模拟经营游戏， 比如 双点医院这样的游戏， 为我的各种功能进行UI制作！ 然后整体美术风格 也要和现在的游戏相匹配， 然后不应该全是快捷键， 应该是那种能点击的按钮， 具体可以参考双点医院

- What it means here: everything the game can do gets its place in one interface, laid out like the management games the owner
  named and drawn in this game's own look. Every function has a button; the keys stay as shortcuts for those who like them.
  Two Point Hospital is a reference for structure and mood only: no picture, icon or text of it is used.
- Delivered (D96):
  - **Where things are**: the main bar at the bottom left (Lifts, Trails, Buildings · Guests, Resort, Money, Map · Menu); money,
    guests, mood, reputation, clock, speed and the large "Open day" button at the bottom right; the resort's timber sign with its
    stars at the top left with the alerts under it; the goal at the top right, which makes room for the card of what was picked.
  - **Look**: thick snow-white panels with colored headers, one color per matter; buttons that stand up from their base and go
    down when pressed; a sign of wood under a cap of snow; navy lettering in a rounded, heavy face; 82 drawn icons. The pictures
    of lifts, buildings and guests are photographs of the game's own models, a guest in the jacket they ski in.
  - **On the mountain**: name tags under the pointer, an outline around what is picked, colored views of waits, crowding,
    connections, difficulty and steepness with a legend, and marks for what is being drawn.
- Lettering: Avenir Next, which comes with macOS (other systems fall back to what they have). A rounded typeface under an open
  license would look the same everywhere; none is added without the owner's word, since it is an outside file.
- Sounds for buttons and events came with A16.
- Still open: remappable keys and a reduced-motion option (design §5); the look of the
  boards at the lifts; whatever the owner finds once they have played with it.

## A14 · The pointer — Built

> 鼠标换成一个 和UI适配的样式， 然后现在这个 地图上拖动太不灵敏了 稍微调的灵敏一点点

- What it means here: the system's pointer gives way to one drawn like the interface. The second half of the wish is about control
  and not about looks: a drag on the mountain has to follow the hand (D110).
- Delivered (D110), white with the navy outline and the orange of the interface:
  - **Arrow** with an orange tail: nothing to click here.
  - **Pointing ski glove** with an orange cuff: buttons, figures that open a panel, and every lift, trail, building and guest that can be picked.
    A button that is pale keeps the arrow.
  - **Fist**: the mountain, a window or something being built is dragged along.
  - **Two turning arrows** around an orange dot: the view is being turned.
  - **Text mark**: a name can be typed here.
- It is the system's own pointer with these pictures, so it is as quick as before and sharp on Retina screens. Name tags and
  explanations stand a little farther away, so that the glove does not cover them.
- The sources are drawn for this game (`tools/pointer/*.svg`); nothing is taken from elsewhere.
- Still open: how it looks on Windows and when it is enlarged in the system's settings, neither of which has been tried.

## A15 · Winter on the mountain: snow, night and weather — Built, waiting for the owner's look

The owner's brief of 2026-12-28 for the art beside M10, ten parts (10.1–10.10). In short: keep the low-poly alpine look, clean shapes, soft
blue shadows, natural colors, readable from the management camera; only original work; nothing copied from other games.

- Delivered (`docs/M10_ART.md`, with pictures): a mountain that whitens from the summit down and greens again in spring; white runs of made
  snow through green meadows; seven surfaces to tell apart; three snow guns, three groomers, three reservoirs; dawn to moonlit night with
  the resort's lights; snow, storm and rain; colors and icons for the snow maps.
- In the game since the merge into `feature/m10-gameplay` (2026-12-28): one stage in every scene, the reservoir as large and as full as the simulation says, one set of colors
  and icons for map, legend, signs and cards (the shades of `SnowStyle`).
- Still open: the owner's own look at it; guns out of use and the wind's direction, which the simulation does not have; guests riding on the mounds of a mogul field instead
  of the ground under them.

## A16 · Music and sounds — Done

> 为整个游戏加入bgm， chill一点的那种简单bgm 你可以参考潜水者戴夫和grand mountain adventure， 然后为那些按键啊 建造啊 升级啊 都配套一些bgm，都是同一风格的 休闲风。

- What it means here: quiet, simple music under the whole game, and a sound for buttons, building, upgrading and what happens at the resort, all in one easy-going style. The two
  games are named for their mood only; no melody, sound or recording is taken from them.
- Delivered (D119, [SOUND.md](SOUND.md)):
  - **Nine pieces**, each a little over two minutes: one for the title, two for planning, four for the day, two for the night. They follow the time of day, with a few quiet seconds in between.
  - **44 sounds** played by the same band on five notes that belong to every piece: buttons, panels, points on the mountain; a tune of its own for a lift, a trail, a building, an upgrade and
    new machines; the day's beginning and end, morning, goal, bankruptcy, a new winter.
  - **Settings → Sound**: volume, music and sounds, each down to *Off*.
- Everything is made for this game by `tools/audio`; nothing is taken from elsewhere.
- Accepted by the owner on 2026-12-29. Every piece and every sound can still be changed or left out on its own.
- Not part of it: nothing on the mountain itself is heard yet, no lifts, skiers, wind or snow guns.

## A17 · Mogul runs — Done

> 对于蘑菇道的美术啊，现在的太丑了，甚至让人觉得密集恐惧症，不应该是完完全全堆满蘑菇

- What it means here: a mogul run is a run with mounds on it, not a carpet of them. Packed edge to edge with sharp creases between, they looked like scales or eggs,
  worst from the height the game is played at.
- Delivered: soft mounds in loose groups, each its own size and shape, with smooth snow and ski tracks between them; on wide runs a winding line stays free. About a quarter of the run
  is raised. Less contrast: the light no longer burns out on the mounds.
- Put right with it: where two runs meet, mounds broke into shards; the first patch of mounds after loading could look like snow beside the run.
- Approved by the owner from pictures on 2026-12-29; not yet looked at in a game in play.
- Not changed: when moguls form, what guests think of them and what grooming does. Guests still ski on the ground under the mounds (A15).

## A18 · Buttons to skip a day — Built, waiting for the owner's look

> 然后 玩家可以选择是否跳过营业这一天。 也为这个功能 设计一个 符合整体设计的按钮

- What it means here: while the resort is open the player can skip the rest of the day, with buttons that belong to the rest of the interface (D120).
- Delivered: two buttons in a row under the sun's track of the status panel, the dark puffed plates of the speed buttons with white symbols drawn for this game:
  **To the evening** (two arrows against a bar) and **To the morning** (a sun coming up over the horizon). The one at work turns green, as the chosen speed does,
  and the line above the clock says "Skipping ahead". They are there only while the day runs.
- In the morning the moon that was there before the season's opening stays beside **Open the resort**: wait a day. One picture for one thing, on to the next morning with the resort closed.
- The sources: `Assets/_Project/Interface/Icons/skip.svg`, `sunrise.svg`; nothing is taken from elsewhere.

## A19 · A character of its own for every region — Open, to be discussed later

> 还有确实可以加一下地区特色的东西， 比如地方特色建筑，特色气候，特色的植物建模？ 甚至特色地形。 这些都可以后面再议

- What it means here: with the regions of the final goal (D123, `Chairlift_and_Co.md` §1), one look at the mountain should tell which part of the world it is in.
- The owner leaves the details for later. The table is a first collection of ideas by Claude to talk about, not the owner's choice and not a list of work:

| Region | Buildings | Weather | Plants | Landforms |
|---|---|---|---|---|
| Northeast China | Log and brick houses, red lanterns at New Year | Dry, bitter cold; rime on the trees | White birch, larch | Low, rounded, wooded hills |
| New England | Red barns, a white church steeple, a covered bridge | Thaws, rain, ice, then cold again | Bare maples and birches among spruce | Old, worn ridges |
| California and the American West | Large lodges of timber and stone | A few enormous storms, much sun | Very tall pines | Pale granite, a lake in the distance |
| Japan | Steep roofs, a hot spring with steam | Snow almost every day | Birches wide apart, firs buried in snow | A lone volcano on the horizon |
| Colorado | Wooden fronts of an old mining town | Dry cold, light powder, strong sun | Aspens | High open bowls above the trees |
| The Alps | Chalets on stone, a village with a church in each valley | Warm wind that melts the snow, fog in the valley | Larch, stone pine | Rock needles, a glacier, deep valleys |

- Stays true for every region: one art direction (A1), models of the game's own, and no packed, repeating round shapes (A17), which matters for snow-covered trees and rime.
- Decided (owner, 2026-12-29, on Claude's suggestion): a region's weather and landforms change how it plays; its plants are only seen; one or two of its buildings have a real effect (for example a hot
  spring that guests enjoy), the others are only seen. Which buildings, and what they do, is still open.
- To be discussed later: how many models of its own each region gets, and how much the regions share.

using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 7.1 acceptance: place footprints — preview rotation and access. Drives the facility tool with pointer frames on
    /// the default seed below the base pad, as a player would: the footprint follows the pointer, turns in 15° steps, shows
    /// its entrance, approach and way to the base, and a click places it.
    /// </summary>
    public class FacilityPlacementToolTests
    {
        const int Width = 1600, Height = 900;

        GameObject _terrainObject, _cameraObject;
        TerrainView _view;
        ForestView _forest;
        Camera _camera;
        RenderTexture _target;
        Material _treeMaterial;
        TrailDrawingTool _trails;
        LiftPlacementTool _lifts;
        TerrainPickingMode _picking;
        TerrainInspectionPanel _panel;
        FacilityPlacementTool _tool;
        MapPoint _base, _spot;
        bool _async;

        [SetUp]
        public void SetUp()
        {
            _async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            _terrainObject = new GameObject("Terrain (facility placement test)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _treeMaterial = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = true };
            _forest = _terrainObject.AddComponent<ForestView>();
            var serialized = new SerializedObject(_forest);
            serialized.FindProperty("material").objectReferenceValue = _treeMaterial;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _forest.Terrain = _view;
            _view.Generate();

            _cameraObject = new GameObject("Camera (facility placement test)");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.farClipPlane = 8000f;
            _target = new RenderTexture(Width, Height, 24);
            _camera.targetTexture = _target;

            _picking = _terrainObject.AddComponent<TerrainPickingMode>();
            _picking.Terrain = _view;
            _picking.ViewCamera = _camera;
            _picking.ShowMarkers = false;
            _trails = _terrainObject.AddComponent<TrailDrawingTool>();
            _trails.Terrain = _view;
            _trails.ViewCamera = _camera;
            _trails.Picking = _picking;
            _trails.Funds = new Funds();
            _lifts = _terrainObject.AddComponent<LiftPlacementTool>();
            _lifts.Terrain = _view;
            _lifts.ViewCamera = _camera;
            _lifts.Picking = _picking;
            _lifts.TrailTool = _trails;
            _tool = _terrainObject.AddComponent<FacilityPlacementTool>();
            _tool.Terrain = _view;
            _tool.ViewCamera = _camera;
            _tool.Picking = _picking;
            _tool.Funds = new Funds(unlimited: true);
            _panel = _terrainObject.AddComponent<TerrainInspectionPanel>();
            _panel.Terrain = _view;
            _panel.Picking = _picking;
            _panel.TrailTool = _trails;
            _panel.LiftTool = _lifts;
            _panel.FacilityTool = _tool;

            _base = _forest.StarterSites.Base.Pad.Center;
            _spot = new MapPoint(_base.East, _forest.StarterSites.Base.LowerGround.MinNorth - 14); // open apron south of the base ground, clear of the Base Lot (7.7)
            Pose(_spot, 0f, 70f, 420f);
        }

        [TearDown]
        public void TearDown()
        {
            _tool.DestroyVisuals();
            _lifts.DestroyVisuals();
            _trails.DestroyVisuals();
            Object.DestroyImmediate(_tool);
            Object.DestroyImmediate(_lifts);
            Object.DestroyImmediate(_trails);
            _camera.targetTexture = null;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
            Object.DestroyImmediate(_treeMaterial);
            ShaderUtil.allowAsyncCompilation = _async;
        }

        Vector3 World(MapPoint p)
        {
            var w = MapFrame.Default.MapToWorld(p, _view.Query.HeightAt(p));
            return new Vector3((float)w.X, (float)w.Y, (float)w.Z);
        }

        Vector2 Screen(MapPoint p)
        {
            var s = _camera.WorldToScreenPoint(World(p));
            return new Vector2(s.x, s.y);
        }

        void Pose(MapPoint focus, float yaw, float pitch, float distance)
        {
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            _camera.transform.SetPositionAndRotation(World(focus) - rotation * Vector3.forward * distance, rotation);
        }

        void Hover(MapPoint p, int turn = 0)
        {
            var frame = PointerFrame.At(Screen(p));
            frame.WidthStep = turn;
            _tool.Step(frame);
            _tool.UpdateVisuals();
        }

        void Click(MapPoint p, bool overUi = false, float drag = 0f)
        {
            var at = Screen(p);
            var hover = PointerFrame.At(at);
            hover.OverUi = overUi;
            _tool.Step(hover);
            var press = hover;
            press.PrimaryPressed = true;
            _tool.Step(press);
            var release = PointerFrame.At(at + new Vector2(drag, 0f));
            release.OverUi = overUi;
            release.PrimaryReleased = true;
            _tool.Step(release);
            _tool.UpdateVisuals();
        }

        void Key(bool cancel = false, bool undo = false)
        {
            var frame = PointerFrame.At(new Vector2(20, 20));
            frame.Cancel = cancel;
            frame.Undo = undo;
            _tool.Step(frame);
            _tool.UpdateVisuals();
        }

        static double Distance(MapPoint a, MapPoint b) => System.Math.Sqrt((a.East - b.East) * (a.East - b.East) + (a.North - b.North) * (a.North - b.North));

        double GroundAt(Vector3 world) => _view.Query.HeightAt(MapFrame.Default.WorldToMap(new ChairliftCo.Core.Spatial.WorldPosition(world.x, world.y, world.z)));

        // Modes

        [Test]
        public void OneConstructionToolAtATime_AndThePanelSaysWhichIsOn()
        {
            Assert.AreEqual("Mode      [INSPECT] · trail [T] · lift [L] · facility [B]", _panel.ModeLine());
            _lifts.Activate();
            Assert.IsFalse(_picking.enabled);
            _tool.Activate();
            Assert.IsTrue(_tool.IsActive);
            Assert.IsFalse(_lifts.IsActive, "the facility tool ends the lift tool");
            Assert.IsFalse(_picking.enabled, "picking stays paused while a tool is on");
            Assert.AreEqual("Mode      inspect · trail [T] · lift [L] · [FACILITY] [B]", _panel.ModeLine());
            _trails.Activate();
            Assert.IsFalse(_tool.IsActive, "the trail tool ends the facility tool");
            _tool.Activate();
            Assert.IsFalse(_trails.IsActive, "and the other way round");
            _lifts.Activate();
            Assert.IsFalse(_tool.IsActive, "the lift tool ends it too");
            _lifts.Deactivate();
            Assert.IsTrue(_picking.enabled, "picking comes back once every tool is off");
        }

        // Preview

        [Test]
        public void Hover_PreviewsTheFootprintAtThePointer_WithEntranceApproachAndTheWayToTheBase()
        {
            _tool.Activate();
            Hover(_spot);
            var candidate = _tool.Candidate;
            Assert.IsTrue(candidate.HasValue);
            var f = candidate.Value;
            Assert.AreEqual(FacilityKind.Lodge, f.Kind);
            Assert.AreEqual(180.0, f.FacingDegrees);
            Assert.Less(Distance(_spot, f.Center), 1.0, "the footprint is centered on the pointer");
            Assert.IsTrue(_tool.CandidateFits);

            var view = _tool.View;
            Assert.IsTrue(view.CandidateShown);
            var outline = view.CandidateOutline;
            Assert.IsTrue(outline.loop);
            Assert.GreaterOrEqual(outline.positionCount, 52, "32 + 20 m edges sampled every 2 m");
            for (int i = 0; i < outline.positionCount; i += 5)
            {
                var p = outline.GetPosition(i);
                Assert.AreEqual(GroundAt(p) + FacilityFootprintView.OutlineLiftMeters, p.y, 0.05, "the outline lies on the ground");
            }

            Assert.AreEqual(FacilityFootprintView.LodgeColor.r, view.CandidateColor.r, 1e-4);
            Assert.AreEqual(FacilityFootprintView.PreviewAlpha, view.CandidateColor.a, 1e-4, "the candidate is faint");
            // Entrance bar between the entrance's ends, on the south side.
            var bar = view.CandidateEntrance;
            Assert.AreEqual(2, bar.positionCount);
            var ends = new[] { World(f.EntranceEnd(-1)), World(f.EntranceEnd(1)) };
            for (int i = 0; i < 2; i++)
            {
                Assert.AreEqual(ends[i].x, bar.GetPosition(i).x, 1e-3);
                Assert.AreEqual(ends[i].z, bar.GetPosition(i).z, 1e-3);
            }

            Assert.Less(bar.GetPosition(0).z, World(f.Center).z, "facing south: the entrance is on the south side");
            Assert.Greater(view.CandidateApproach.positionCount, 4);

            // The way from the approach to the base pad's center.
            var access = _tool.Access;
            Assert.IsNotNull(access);
            Assert.IsTrue(access.HasTarget);
            Assert.AreEqual(_base, access.Target.Value);
            Assert.IsFalse(access.FacesTarget, "a south-facing door below the pad turns its back on the base");
            var way = view.AccessLine;
            Assert.IsTrue(way.gameObject.activeSelf);
            var first = way.GetPosition(0);
            var last = way.GetPosition(way.positionCount - 1);
            Assert.AreEqual(World(f.ApproachPoint).x, first.x, 1e-3);
            Assert.AreEqual(World(f.ApproachPoint).z, first.z, 1e-3);
            Assert.AreEqual(World(_base).x, last.x, 1e-3);
            Assert.AreEqual(World(_base).z, last.z, 1e-3);
            Assert.AreEqual(Distance(f.ApproachPoint, _base), access.WalkMeters, 1e-9);

            StringAssert.StartsWith("Facility  building Lodge — click to build", _tool.StatusLine());
            Assert.AreEqual("Kind      Lodge 32 × 20 m · entrance 6 m · ticket window · rental desk · kitchen · dining room · facing S (180°)", _tool.KindLine());
            StringAssert.StartsWith("Access    entrance ", _tool.AccessLine());
            StringAssert.EndsWith("entrance faces away from it (180° off)", _tool.AccessLine());
        }

        [Test]
        public void Brackets_TurnTheFootprint15DegreesAPress_AboutThePointer()
        {
            _tool.Activate();
            Hover(_spot);
            var before = _tool.Candidate.Value;
            for (int i = 0; i < 6; i++) Hover(_spot, turn: 1);
            var west = _tool.Candidate.Value;
            Assert.AreEqual(270.0, west.FacingDegrees, 1e-9);
            Assert.AreEqual(before.Center, west.Center, "turning keeps the footprint where the pointer is");
            Assert.Less(World(west.Entrance).x, World(west.Center).x - 9f, "facing west: the entrance is on the west side");
            StringAssert.EndsWith("facing W (270°)", _tool.KindLine());
            for (int i = 0; i < 6; i++) Hover(_spot, turn: 1);
            Assert.AreEqual(0.0, _tool.Candidate.Value.FacingDegrees, 1e-9);
            Assert.IsTrue(_tool.Access.FacesTarget, "turned to face north, the entrance looks at the base");
            Assert.AreEqual(0.0, _tool.Access.FacingOffDegrees, 1.0);
            StringAssert.EndsWith("entrance faces it (0° off)", _tool.AccessLine());
            Hover(_spot, turn: -1);
            Assert.AreEqual(345.0, _tool.Candidate.Value.FacingDegrees, 1e-9, "[ turns back");
        }

        [Test]
        public void C_PicksTheNextFacility_AndThePreviewTakesItsSize()
        {
            _tool.Activate();
            Hover(_spot);
            int lodgePoints = _tool.View.CandidateOutline.positionCount;
            _tool.CycleKind();
            Hover(_spot);
            Assert.AreEqual(FacilityKind.TicketOffice, _tool.Candidate.Value.Kind);
            Assert.Less(_tool.View.CandidateOutline.positionCount, lodgePoints, "a ticket office is smaller than the lodge");
            StringAssert.StartsWith("Kind      Ticket office 8 × 6 m", _tool.KindLine());
            _tool.CycleKind(-2);
            var lot = _forest.StarterSites.Base.ParkingLot.Center; // the level place the base pad keeps for it
            Hover(lot);
            Assert.AreEqual(FacilityKind.ParkingLot, _tool.Candidate.Value.Kind);
            Assert.IsTrue(_tool.Report.Has("overlap") && _tool.Report.FirstError.Contains(StarterFacilities.LotName), "since 7.7 the Base Lot stands there: " + string.Join("; ", _tool.Report.Issues));
            Assert.Greater(_tool.View.CandidateOutline.positionCount, lodgePoints);
            Assert.AreEqual(FacilityFootprintView.ErrorColor.b, _tool.View.CandidateColor.b, 1e-4, "red: the Base Lot is already there");
            Assert.AreEqual(lot, _tool.Candidate.Value.Center, "over its reserved place it takes exactly that place");
            StringAssert.Contains("facing E (90°)", _tool.KindLine());
        }

        // Placing

        [Test]
        public void Click_PlacesTheFootprint_BackspaceRemovesTheLatest_EscLeavesButKeepsThem()
        {
            _tool.Activate();
            Click(_spot);
            Assert.AreEqual(3, _tool.Plan.Count);
            var lodge = _tool.Plan.Sites[2];
            Assert.AreEqual("Lodge 1", lodge.Name);
            Assert.AreEqual(180.0, lodge.Footprint.FacingDegrees);
            Assert.Less(Distance(_spot, lodge.Footprint.Center), 1.0);
            StringAssert.StartsWith("Built Lodge 1 facing S (180°) for $150,000", _tool.LastMessage);
            Assert.AreEqual(3, _tool.View.PlacedShown);
            Assert.AreEqual(1f, _tool.View.PlacedOutline(2).GetPropertyBlockColor(), 1e-4, "placed outlines are solid");

            _tool.CycleKind(3); // restaurant
            var east = new MapPoint(_spot.East + 60, _spot.North);
            Hover(east, turn: -6); // facing east
            Click(east);
            Assert.AreEqual(new[] { StarterFacilities.LodgeName, StarterFacilities.LotName, "Lodge 1", "Restaurant 1" }, _tool.Plan.Sites.Select(s => s.Name).ToArray());
            Assert.AreEqual(90.0, _tool.Plan.Sites[3].Footprint.FacingDegrees);
            StringAssert.StartsWith("Built     Base Lodge (starter), Base Lot (starter), Lodge 1, Restaurant 1 · 256 seats · ", _tool.PlacedLine());

            Key(undo: true);
            Assert.AreEqual(3, _tool.Plan.Count);
            Assert.AreEqual("Sold Restaurant 1 for $30,000", _tool.LastMessage);
            Assert.AreEqual(3, _tool.View.PlacedShown);

            Key(cancel: true);
            Assert.IsFalse(_tool.IsActive);
            Assert.IsTrue(_picking.enabled);
            _tool.UpdateVisuals();
            Assert.IsFalse(_tool.View.CandidateShown, "no candidate once the tool is off");
            Assert.AreEqual(0, _tool.View.PlacedShown, "no outlines once the tool is off");
            Assert.AreEqual(3, _tool.Models.PlacedCount, "the buildings stay");
            Assert.IsNull(_tool.Models.Candidate);
            Assert.AreEqual("Facility  mode off  [B] · 3 buildings", _tool.StatusLine());
        }

        [Test]
        public void Backspace_AsksFirst_WhereSomebodyCanBeAsked()
        {
            var asked = new List<FacilitySite>();
            _tool.AskToSell = asked.Add;
            _tool.Activate();
            Key(undo: true);
            Assert.IsEmpty(asked, "what came with the resort is not for sale");
            Click(_spot);
            Key(undo: true);
            CollectionAssert.AreEqual(new[] { _tool.Plan.Sites[2] }, asked);
            Assert.AreEqual(3, _tool.Plan.Count, "nothing is sold before the answer");
        }

        [Test]
        public void DragsAndClicksOverThePanel_PlaceNothing()
        {
            _tool.Activate();
            Click(_spot, overUi: true);
            Click(_spot, drag: 40f);
            Assert.AreEqual(2, _tool.Plan.Count);
            Assert.IsNull(_tool.LastMessage);
        }

        [Test]
        public void AFootprintThatWouldLeaveTheMap_IsRefused_AndShownRed()
        {
            _tool.Activate();
            Hover(_spot);
            Assert.IsNull(_tool.TryPlace(new MapPoint(8, 1000)));
            Assert.AreEqual("Lodge can't go here: it would leave the map", _tool.LastMessage);
            Assert.AreEqual(2, _tool.Plan.Count);

            var edge = new MapPoint(1000, 6);
            Pose(edge, 0f, 70f, 300f);
            Hover(edge);
            Assert.IsTrue(_tool.Candidate.HasValue);
            Assert.IsFalse(_tool.CandidateFits);
            Assert.AreEqual(FacilityFootprintView.ErrorColor.r, _tool.View.CandidateColor.r, 1e-4);
            Assert.IsFalse(_tool.View.AccessLine.gameObject.activeSelf, "no way to the base from a refused footprint");
            StringAssert.StartsWith("Facility  Lodge can't go here — it would leave the map", _tool.StatusLine());
            Click(edge);
            Assert.AreEqual(2, _tool.Plan.Count);
        }

        [Test]
        public void AnObstructedFootprint_IsShownRedWithItsReasons_AndAClickIsRefused()
        {
            _tool.Activate();
            Click(_spot);
            Assert.AreEqual(3, _tool.Plan.Count);

            _tool.CycleKind(3); // restaurant, 10 m east: it overlaps the lodge
            var near = new MapPoint(_spot.East + 10, _spot.North);
            Hover(near);
            Assert.IsTrue(_tool.Report.HasErrors);
            Assert.IsFalse(_tool.CandidateFits);
            Assert.AreEqual(FacilityFootprintView.ErrorColor.r, _tool.View.CandidateColor.r, 1e-4);
            StringAssert.StartsWith("Facility  Restaurant can't go here — it overlaps Lodge 1", _tool.StatusLine());
            Assert.AreEqual("          ✗ it overlaps Lodge 1", _tool.IssueLines()[0]);
            StringAssert.StartsWith("Ground    ", _tool.GroundLine());

            Click(near);
            Assert.AreEqual(3, _tool.Plan.Count);
            Assert.AreEqual("Restaurant can't go here: it overlaps Lodge 1", _tool.LastMessage);

            // Removing the lodge clears the way: the cached check follows the plan.
            Key(undo: true);
            Hover(near);
            Assert.IsFalse(_tool.Report.Has("overlap"), string.Join("; ", _tool.Report.Issues));
        }

        [Test]
        public void ABuiltLiftsLine_RefusesAFootprintUnderIt()
        {
            _tool.Activate();
            Hover(_spot);
            Assert.IsTrue(_tool.CandidateFits, string.Join("; ", _tool.Report.Issues));
            var lift = LiftLoopTests.BuildLift(_lifts.Lifts, new MapPoint(_spot.East, _spot.North - 200), new MapPoint(_spot.East, _spot.North + 200));
            Hover(_spot);
            Assert.IsTrue(_tool.Report.Has("lift-line"), string.Join("; ", _tool.Report.Issues));
            Assert.IsNull(_tool.TryPlace(_spot));
            Assert.AreEqual("Lodge can't go here: it would stand under " + lift.Name + "'s line", _tool.LastMessage);
        }

        // Step 7.3: building

        [Test]
        public void TheStarterLodge_StandsOnTheBasePadFromTheStart_WithinAWalkOfTheBase_AndStays()
        {
            Assert.AreEqual(new[] { StarterFacilities.LodgeName, StarterFacilities.LotName }, _tool.Plan.Sites.Select(x => x.Name).ToArray(), "the inherited lodge and lot (7.7)");
            Assert.IsTrue(_tool.Plan.Sites.All(x => x.Starter));
            var lodge = _tool.Plan.Sites[0];
            Assert.IsTrue(lodge.Starter);
            Assert.AreEqual(StarterFacilities.LodgeName, lodge.Name);
            Assert.IsTrue(_forest.StarterSites.Base.Pad.Contains(lodge.Footprint.Center));
            Assert.AreEqual(96, _tool.DiningRooms.Seats);
            Assert.IsTrue(_tool.Paths.Any(p => p.ToBase), FacilityPaths.Describe(_tool.Paths));
            _tool.UpdateVisuals();
            Assert.AreEqual(2, _tool.Models.PlacedCount, "the building stands with the tool off");
            Assert.AreEqual(0, _tool.View.PlacedShown, "without an outline");
            Assert.IsEmpty(_tool.View.Root.GetComponentsInChildren<LineRenderer>(false), "nothing is drawn on the snow: guests walk straight over it");
            StringAssert.StartsWith("Built     Base Lodge (starter), Base Lot (starter) · 96 seats · ", _tool.PlacedLine());

            _tool.Activate();
            Key(undo: true);
            Assert.AreEqual(2, _tool.Plan.Count);
            Assert.AreEqual("Base Lodge came with the resort and stays", _tool.LastMessage);
        }

        [Test]
        public void Building_SpendsTheCash_ClearsTheTreesUnderIt_AndDemolishingGivesThemBack()
        {
            _tool.Funds = new Funds(1_000_000);
            // A wooded spot well away from the base: the densest 30 m circle of trees on the map below 1,400 m north.
            var trees = _forest.Trees;
            MapPoint spot = default;
            int best = -1;
            for (int i = 0; i < trees.Count; i += 7)
            {
                var c = trees[i].Position;
                if (c.North > 1400 || c.North < 200 || c.East < 200 || c.East > 1800) continue;
                int n = 0;
                foreach (var t in trees)
                    if (Distance(t.Position, c) < 30) n++;
                if (n > best)
                {
                    best = n;
                    spot = c;
                }
            }

            _tool.Activate();
            _tool.Draft.SetKind(FacilityKind.TicketOffice);
            var report = _tool.Check(_tool.Draft.At(spot));
            Assume.That(report.HasErrors, Is.False, string.Join("; ", report.Issues));
            int before = _forest.Trees.Count;
            var site = _tool.TryPlace(spot);
            Assert.IsNotNull(site, _tool.LastMessage);
            Assert.AreEqual(1_000_000 - 15_000, _tool.Funds.Balance);
            Assert.Less(_forest.Trees.Count, before, "trees under it are cleared");
            StringAssert.StartsWith("Built Ticket office 1 facing S (180°) for $15,000, ", _tool.LastMessage);
            StringAssert.Contains("trees cleared", _tool.LastMessage);
            foreach (var t in _forest.Trees) Assert.IsFalse(site.Footprint.Body.Contains(t.Position), "no tree inside the building");
            foreach (var path in _tool.PathsOf(site))
                Assert.IsFalse(_forest.Exclusions.TreeFactorAt(new MapPoint((path.From.East + path.To.East) / 2, (path.From.North + path.To.North) / 2), 0) > 0, "its paths are cleared");

            Assert.AreSame(site, _tool.SellLast());
            Assert.AreEqual(before, _forest.Trees.Count, "selling gives the ground back to the forest");
            Assert.AreEqual(1_000_000 - 7_500, _tool.Funds.Balance, "half of what it was worth (Step 8.10)");
            Assert.IsNull(_tool.SellLast(), "what came with the resort stays");
        }

        [Test]
        public void AFacilityTheCashCannotCover_IsShownRedAndRefused()
        {
            _tool.Funds = new Funds(50_000);
            _tool.Activate();
            Hover(_spot);
            Assert.IsTrue(_tool.CandidateFits);
            Assert.IsFalse(_tool.CandidateBuildable);
            Assert.AreEqual(FacilityFootprintView.ErrorColor.r, _tool.View.CandidateColor.r, 1e-4);
            StringAssert.StartsWith("Facility  Lodge needs $150,000, have $50,000", _tool.StatusLine());
            Assert.AreEqual("Build     $150,000 · 1 ticket window · 2 rental counters · 60 rental sets · 4 kitchen stations · 96 seats · $1,700 a day · have $50,000", _tool.CostLine());
            Click(_spot);
            Assert.AreEqual(2, _tool.Plan.Count);
            Assert.AreEqual("Lodge can't be built: needs $150,000, have $50,000", _tool.LastMessage);
            Assert.AreEqual(50_000, _tool.Funds.Balance);

            _tool.CycleKind(); // a ticket office is affordable
            Hover(_spot);
            Assert.IsTrue(_tool.CandidateBuildable);
        }

        [Test]
        public void TrailsAndLifts_MayNotRunIntoTheStarterLodge()
        {
            var lodge = _tool.Plan.Sites[0].Footprint;
            _trails.Funds = new Funds(unlimited: true);
            _trails.Activate();
            _trails.Step(default);
            foreach (var p in new[] { new MapPoint(lodge.Center.East, lodge.Center.North + 260), new MapPoint(lodge.Center.East, lodge.Center.North + 130), lodge.Center })
                _trails.Draft.Add(p);
            Assert.AreEqual("it runs into " + StarterFacilities.LodgeName, _trails.ConfirmBlocker());
            _trails.Deactivate();

            _lifts.Activate();
            _lifts.Step(default);
            _lifts.Proposal.Place(lodge.Center);
            _lifts.Proposal.Place(new MapPoint(lodge.Center.East, lodge.Center.North + 400));
            var report = _lifts.Report;
            Assert.IsNotNull(report);
            Assert.IsTrue(report.Has("facility"), string.Join("; ", report.Issues));
            Assert.IsNotNull(_lifts.Blocker);
        }

        [Test]
        public void RebuildingTheTerrain_ClearsThePlacedFootprints()
        {
            _tool.Activate();
            Click(_spot);
            Assert.AreEqual(3, _tool.Plan.Count);
            _tool.Deactivate();
            _view.Generate();
            _tool.UpdateVisuals();
            Assert.AreEqual(2, _tool.Plan.Count, "only the starter lodge and lot on the new map");
            Assert.AreEqual(2, _tool.Models.PlacedCount);
        }
    }

    static class LineColorExtensions
    {
        /// <summary>The alpha of the color a line was tinted with through its property block.</summary>
        public static float GetPropertyBlockColor(this LineRenderer line)
        {
            var block = new MaterialPropertyBlock();
            line.GetPropertyBlock(block);
            return block.GetColor("_Color").a;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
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
    /// Step 3.9 acceptance: the full preview (quote, connections, name) before building; one confirmation
    /// spends the quote, clears the trees and adds the trail together; invalid paths are rejected with no side
    /// effects; built trails can be renamed and removed; junctions connect only where the player put an end.
    /// </summary>
    public class TrailBuildTests
    {
        const int Width = 640, Height = 480;
        static readonly Vector2 Corner = new Vector2(20, 20);

        /// <summary>A branch that leaves the forest run (its first point lands on the run's surface, 6 m east of the centerline).</summary>
        static readonly MapPoint[] Branch = { new MapPoint(646, 880), new MapPoint(720, 800), new MapPoint(760, 690) };

        GameObject _terrainObject;
        GameObject _cameraObject;
        TerrainView _view;
        ForestView _forest;
        Camera _camera;
        RenderTexture _target;
        Material _treeMaterial;
        TrailDrawingTool _tool;
        bool _async;

        [SetUp]
        public void SetUp()
        {
            _async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            _terrainObject = new GameObject("Terrain (trail build test)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _treeMaterial = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = true };
            _forest = _terrainObject.AddComponent<ForestView>();
            var serialized = new SerializedObject(_forest);
            serialized.FindProperty("material").objectReferenceValue = _treeMaterial;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _forest.Terrain = _view;
            _view.Generate();

            _cameraObject = new GameObject("Camera (trail build test)");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.farClipPlane = 8000f;
            _target = new RenderTexture(Width, Height, 24);
            _camera.targetTexture = _target;
            var focus = World(new MapPoint(660, 820));
            var rotation = Quaternion.Euler(80f, 0f, 0f);
            _camera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * 700f, rotation);

            _tool = _terrainObject.AddComponent<TrailDrawingTool>();
            _tool.Terrain = _view;
            _tool.ViewCamera = _camera;
            _tool.Funds = new Funds();
            _tool.Activate();
            _tool.Step(default);
        }

        [TearDown]
        public void TearDown()
        {
            _tool.DestroyVisuals();
            Object.DestroyImmediate(_tool);
            _camera.targetTexture = null;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
            Object.DestroyImmediate(_treeMaterial);
            ShaderUtil.allowAsyncCompilation = _async;
            UiFocus.IsTyping = false;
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

        void Click(MapPoint p)
        {
            var at = Screen(p);
            _tool.Step(PointerFrame.At(at));
            var press = PointerFrame.At(at);
            press.PrimaryPressed = true;
            _tool.Step(press);
            var release = PointerFrame.At(at);
            release.PrimaryReleased = true;
            _tool.Step(release);
        }

        void Draw(IEnumerable<MapPoint> points)
        {
            foreach (var p in points) Click(p);
            _tool.Step(PointerFrame.At(Corner));
            _tool.UpdateVisuals();
        }

        /// <summary>Adds points to the draft directly (no snapping), for shapes off the camera's view.</summary>
        void Place(params MapPoint[] points)
        {
            foreach (var p in points) Assert.AreEqual(DraftEditResult.Added, _tool.Draft.Add(p), "placed " + p);
        }

        void Confirm() => _tool.Step(new PointerFrame { Position = Corner, HasPointer = true, Confirm = true });

        BuiltTrail BuildForestRun(string name = null)
        {
            Draw(ForestClearingTests.ForestRun);
            if (name != null) _tool.DraftName = name;
            var trail = _tool.TryConfirm();
            Assert.IsNotNull(trail, _tool.LastConfirmMessage);
            return trail;
        }

        /// <summary>Everything a refused confirmation must leave alone.</summary>
        (long balance, int entries, ulong trees, int clearings, int trails, int meshes) State() =>
            (_tool.Funds.Balance, _tool.Funds.Entries.Count, _forest.Checksum, _forest.Clearings.Count, _tool.BuiltTrails.Count, _tool.BuiltTrailMeshes.Count);

        void AssertRefused(string expected)
        {
            var before = State();
            int version = _tool.Draft.Version;
            string blocker = _tool.ConfirmBlocker();
            Assert.IsNotNull(blocker, "should be refused");
            StringAssert.Contains(expected, blocker);
            StringAssert.Contains("not yet: " + blocker, _tool.BuildLine());
            Confirm();
            Assert.IsNull(_tool.TryConfirm());
            Assert.AreEqual(before, State(), "a refused build changes no money, trees or trails");
            Assert.AreEqual(version, _tool.Draft.Version, "and keeps the draft for fixing");
            StringAssert.StartsWith("can't build: ", _tool.LastConfirmMessage);
        }

        [Test]
        public void Preview_ShowsQuoteConnectionsAndName_BeforeBuilding()
        {
            Draw(ForestClearingTests.ForestRun);
            var quote = _tool.Quote.Value;
            var expected = TrailCost.Quote(_tool.Metrics.SurfaceLengthMeters, _tool.Draft.WidthMeters, _tool.ClearingPreview.Count);
            Assert.AreEqual(expected.Total, quote.Total);
            Assert.AreEqual(_tool.ClearingPreview.Count, quote.Trees);
            Assert.Greater(quote.Clearing, 0, "the run goes through forest");
            StringAssert.StartsWith("Cost      " + Funds.Format(quote.Total) + " (base $1,000", _tool.QuoteLine());
            StringAssert.Contains("upkeep " + Funds.Format(quote.DailyMaintenance) + " + grooming " + Funds.Format(quote.NightlyGrooming) + "/day · cash $50,000", _tool.QuoteLine());
            Assert.AreEqual("Ends      top on open snow · bottom on open snow", _tool.EndsLine());
            Assert.AreEqual(TrailNames.Suggestions[0], _tool.EffectiveDraftName);
            StringAssert.Contains("ready — Enter builds " + TrailNames.Suggestions[0], _tool.BuildLine());
            Assert.AreEqual(TrailNames.Suggestions[0], _tool.View.SignLabel, "the draft's sign previews the name");
            Assert.AreEqual(TrailNames.Suggestions[0], _tool.View.Signs.LabelOf(_tool.View.Sign));
            Assert.AreEqual(50_000, _tool.Funds.Balance, "previewing costs nothing");
        }

        [Test]
        public void Confirm_SpendsTheQuote_ClearsTrees_AndAddsTheTrail_Together()
        {
            Draw(ForestClearingTests.ForestRun);
            var quote = _tool.Quote.Value;
            int trees = _tool.ClearingPreview.Count;
            _tool.DraftName = "  Fox   Run ";
            Confirm();

            Assert.AreEqual(1, _tool.BuiltTrails.Count, _tool.LastConfirmMessage);
            var trail = _tool.BuiltTrails[0];
            Assert.AreEqual("Fox Run", trail.Name);
            Assert.AreEqual(quote.Total, trail.Quote.Total);
            Assert.AreEqual(trees, trail.TreesCleared);
            Assert.AreEqual(50_000 - quote.Total, _tool.Funds.Balance);
            Assert.AreEqual(1, _tool.Funds.Entries.Count);
            Assert.AreEqual("Trail: Fox Run", _tool.Funds.Entries[0].Description);
            Assert.AreEqual(1, _forest.Clearings.Count);
            Assert.IsFalse(trail.IsOpen, "no lift serves it yet");
            StringAssert.Contains("Fox Run built for " + Funds.Format(quote.Total), _tool.StatusLine());
            Assert.AreEqual("", _tool.DraftName, "the next trail gets a fresh name");
            Assert.AreEqual(TrailNames.Suggestions[0], _tool.EffectiveDraftName, "the first suggestion is free again");

            var sign = _tool.BuiltTrailSigns[0];
            Assert.IsNotNull(sign);
            Assert.AreEqual("Fox Run", _tool.BuiltSigns.LabelOf(sign));
            Assert.AreEqual(trail.Difficulty.Level, _tool.BuiltSigns.LevelOf(sign));
        }

        [Test]
        public void Refused_WithoutEnoughCash_ChangingNothing()
        {
            _tool.Funds = new Funds(500);
            Draw(ForestClearingTests.ForestRun);
            AssertRefused("needs " + Funds.Format(_tool.Quote.Value.Total) + ", have $500");
            StringAssert.Contains("not enough cash", _tool.QuoteLine());
        }

        [Test]
        public void Sandbox_BuildsWithNoCash()
        {
            _tool.Funds = new Funds(0, unlimited: true);
            var trail = BuildForestRun();
            Assert.AreEqual(-trail.Quote.Total, _tool.Funds.Balance);
            Assert.AreEqual(trail.Quote.Total, _tool.Funds.Spent);
            Draw(ForestClearingTests.ForestRun.Select(p => new MapPoint(p.East + 120, p.North)));
            StringAssert.Contains("cash unlimited (sandbox)", _tool.QuoteLine());
        }

        [Test]
        public void Refused_Uphill_ChangingNothing()
        {
            Place(ForestClearingTests.ForestRun.Reverse().ToArray());
            AssertRefused("ends higher than it starts");
        }

        [Test]
        public void Refused_TooShort_ChangingNothing()
        {
            Place(new MapPoint(600, 1000), new MapPoint(600, 976));
            AssertRefused("at least 30 m long");
        }

        [Test]
        public void Refused_DuplicateName_ChangingNothing()
        {
            BuildForestRun("Fox Run");
            Place(Branch.Skip(1).Concat(new[] { new MapPoint(780, 600) }).ToArray());
            _tool.DraftName = "FOX run";
            AssertRefused("already called Fox Run");
            _tool.DraftName = "";
            Assert.IsNull(_tool.ConfirmBlocker(), "the suggested name is always free");
        }

        [Test]
        public void Refused_ThroughAStation_ButMayStartThere()
        {
            var site = _forest.StarterSites.TopSite;
            var c = site.Center;
            var west = new MapPoint(c.East - 80, c.North);
            var east = new MapPoint(c.East + 80, c.North);
            bool westHigher = _view.Query.HeightAt(west) > _view.Query.HeightAt(east);
            Place(westHigher ? west : east, c, westHigher ? east : west);
            AssertRefused("runs through the Starter top station");

            // Leaving the station is fine: start in it, ski 150 m down its steepest side.
            _tool.Draft.Clear();
            MapPoint best = c;
            double drop = double.NegativeInfinity;
            for (int k = 0; k < 8; k++)
            {
                double a = k * Mathf.PI / 4;
                var p = new MapPoint(c.East + 150 * System.Math.Cos(a), c.North + 150 * System.Math.Sin(a));
                if (!MapFrame.Default.Contains(p)) continue;
                double d = _view.Query.HeightAt(c) - _view.Query.HeightAt(p);
                if (d > drop) { drop = d; best = p; }
            }

            Assume.That(drop > 5, "the top station sits above some slope");
            Place(c, best);
            Assert.AreEqual(TrailEndKind.Station, _tool.DraftStart.Value.Kind);
            StringAssert.Contains("starts at the Starter top station", _tool.EndsLine());
            var trail = _tool.TryConfirm();
            Assert.IsNotNull(trail, _tool.LastConfirmMessage);
            Assert.AreEqual("Starter top station", trail.Start.StationName);
        }

        [Test]
        public void Refused_BadShape_StillRejectedFirst()
        {
            Place(new MapPoint(600, 1000), new MapPoint(600, 900), new MapPoint(640, 950), new MapPoint(560, 950));
            Assert.IsNotNull(_tool.ConfirmBlocker());
            var before = State();
            Assert.IsNull(_tool.TryConfirm());
            Assert.AreEqual(before, State());
        }

        [Test]
        public void Junction_AnEndOnABuiltTrailSnapsAndJoins_ACrossingDoesNot()
        {
            var run = BuildForestRun("Fox Run");
            Draw(Branch);
            var start = _tool.Draft.Points[0];
            Assert.IsTrue(_tool.Network.TryFindJunction(start, out var j));
            Assert.AreEqual(0, TrailNetwork.Project(run.Centerline, start, out _, out _), 1e-6, "the first point moved onto the run's centerline");
            Assert.AreEqual(TrailEndKind.Trail, _tool.DraftStart.Value.Kind);
            Assert.AreEqual(run.Id, _tool.DraftStart.Value.TrailId);
            Assert.AreEqual(TrailEndKind.Open, _tool.DraftFinish.Value.Kind);
            StringAssert.StartsWith("Ends      starts from Fox Run at ", _tool.EndsLine());
            _tool.DraftName = "Branch";
            var branch = _tool.TryConfirm();
            Assert.IsNotNull(branch, _tool.LastConfirmMessage);
            Assert.AreEqual(run.Id, branch.Start.TrailId);
            CollectionAssert.AreEqual(new[] { branch }, _tool.Network.Dependents(run.Id));

            // A trail drawn across the run, ends off it, stays unconnected.
            Draw(new[] { new MapPoint(540, 900), new MapPoint(600, 830), new MapPoint(700, 760) });
            Assert.AreEqual(TrailEndKind.Open, _tool.DraftStart.Value.Kind);
            Assert.AreEqual(TrailEndKind.Open, _tool.DraftFinish.Value.Kind);
        }

        [Test]
        public void Remove_IsRefusedWhileJoined_ThenRemovesSurfaceAndSign_KeepingTheClearing()
        {
            var run = BuildForestRun("Fox Run");
            Draw(Branch);
            var branch = _tool.TryConfirm();
            Assert.IsNotNull(branch, _tool.LastConfirmMessage);
            var before = State();
            var runMesh = _tool.BuiltTrailMeshes[0].GameObject;
            var runSign = _tool.BuiltTrailSigns[0];

            StringAssert.Contains(branch.Name + " joins it", _tool.RemoveTrail(run.Id));
            Assert.AreEqual(before, State(), "a refused removal changes nothing");
            StringAssert.StartsWith("can't remove: ", _tool.LastNetworkMessage);

            int removedEvents = 0;
            _tool.TrailRemoved += (_, __) => removedEvents++;
            Assert.IsNull(_tool.RemoveTrail(branch.Id));
            Assert.IsNull(_tool.RemoveTrail(run.Id));
            Assert.AreEqual(2, removedEvents);
            Assert.AreEqual(0, _tool.BuiltTrails.Count);
            Assert.AreEqual(0, _tool.BuiltTrailMeshes.Count);
            Assert.AreEqual(0, _tool.BuiltTrailSigns.Count);
            Assert.IsTrue(runMesh == null, "the surface is gone");
            Assert.IsTrue(runSign == null, "the sign is gone");
            Assert.AreEqual(before.balance, _tool.Funds.Balance, "no refund");
            Assert.AreEqual(before.trees, _forest.Checksum, "felled trees do not grow back");
            Assert.AreEqual(before.clearings, _forest.Clearings.Count);
            StringAssert.Contains("Fox Run removed", _tool.LastNetworkMessage);
            Assert.IsNull(_tool.Network.NameProblem("Fox Run"), "its name is free again");
        }

        [Test]
        public void Rename_UpdatesTrailAndSign_RefusingDuplicates()
        {
            var a = BuildForestRun("Fox");
            Draw(Branch);
            var b = _tool.TryConfirm();
            float width = _tool.BuiltSigns.WidthOf(_tool.BuiltTrailSigns[0]);

            Assert.IsNull(_tool.RenameTrail(a.Id, "The Long Fox Traverse"));
            Assert.AreEqual("The Long Fox Traverse", a.Name);
            Assert.AreEqual("The Long Fox Traverse", _tool.BuiltSigns.LabelOf(_tool.BuiltTrailSigns[0]));
            Assert.Greater(_tool.BuiltSigns.WidthOf(_tool.BuiltTrailSigns[0]), width, "the panel grows with the name");
            StringAssert.Contains("already called", _tool.RenameTrail(b.Id, "the long fox traverse"));
            Assert.AreEqual(_tool.Network.Find(b.Id).Name, _tool.BuiltSigns.LabelOf(_tool.BuiltTrailSigns[1]));
            var lines = TerrainInspectionPanel.DescribeTrail(a, _tool.Network);
            StringAssert.Contains("The Long Fox Traverse", lines[0]);
            StringAssert.Contains("closed (no lift serves it yet) · traffic —", lines[0]);
            StringAssert.Contains("built for " + Funds.Format(a.Quote.Total), lines[2]);
            Assert.AreEqual("Ends      top on open snow · bottom on open snow", lines[3]);
        }

        [Test]
        public void TerrainRebuild_DiscardsTrailsSignsAndClearings()
        {
            BuildForestRun();
            _view.Generate();
            _tool.Step(default);
            Assert.AreEqual(0, _tool.BuiltTrails.Count);
            Assert.AreEqual(0, _tool.BuiltTrailSigns.Count);
            Assert.AreEqual(0, _forest.Clearings.Count);
        }
    }
}

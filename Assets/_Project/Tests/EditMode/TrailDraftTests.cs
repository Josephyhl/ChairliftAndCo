using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Viewing;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.2: the trail draft's control points (Core).</summary>
    public class TrailDraftTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        [Test]
        public void Add_AppendsInOrder_AndCountsLength()
        {
            var draft = new TrailDraft(Frame);
            Assert.IsTrue(draft.IsEmpty);
            Assert.AreEqual(DraftEditResult.Added, draft.Add(new MapPoint(1000, 1500)));
            Assert.AreEqual(DraftEditResult.Added, draft.Add(new MapPoint(1030, 1460)));
            Assert.AreEqual(DraftEditResult.Added, draft.Add(new MapPoint(1030, 1400)));
            Assert.AreEqual(3, draft.Count);
            Assert.AreEqual(new MapPoint(1000, 1500), draft.Points[0]);
            Assert.AreEqual(new MapPoint(1030, 1400), draft.Points[2]);
            Assert.AreEqual(50.0 + 60.0, draft.StraightLengthMeters, 1e-9);
        }

        [Test]
        public void RemoveLast_KeepsEveryEarlierPoint()
        {
            var draft = new TrailDraft(Frame);
            var points = new[] { new MapPoint(500, 1800), new MapPoint(520, 1700), new MapPoint(560, 1610), new MapPoint(580, 1500) };
            foreach (var p in points) draft.Add(p);

            for (int remaining = points.Length - 1; remaining >= 0; remaining--)
            {
                Assert.IsTrue(draft.RemoveLast());
                Assert.AreEqual(remaining, draft.Count);
                for (int i = 0; i < remaining; i++) Assert.AreEqual(points[i], draft.Points[i], $"point {i} after removing down to {remaining}");
            }

            int version = draft.Version;
            Assert.IsFalse(draft.RemoveLast(), "nothing to remove");
            Assert.AreEqual(version, draft.Version);

            // The draft keeps working after being emptied.
            Assert.AreEqual(DraftEditResult.Added, draft.Add(points[0]));
        }

        [Test]
        public void Add_RejectsOffMapAndDoubleClicks()
        {
            var draft = new TrailDraft(Frame);
            Assert.AreEqual(DraftEditResult.OutsideMap, draft.Add(new MapPoint(-1, 500)));
            Assert.AreEqual(DraftEditResult.OutsideMap, draft.Add(new MapPoint(500, 2000.5)));
            Assert.AreEqual(DraftEditResult.Added, draft.Add(new MapPoint(2000, 0)), "the map edge is on the map");
            Assert.AreEqual(DraftEditResult.TooClose, draft.Add(new MapPoint(1999, 0.5)));
            Assert.AreEqual(1, draft.Count);
            Assert.AreEqual(DraftEditResult.Added, draft.Add(new MapPoint(1997, 0)));
        }

        [Test]
        public void Move_ChangesOnePoint_AndRejectsOffMap()
        {
            var draft = new TrailDraft(Frame);
            draft.Add(new MapPoint(100, 100));
            draft.Add(new MapPoint(200, 100));
            int version = draft.Version;

            Assert.IsTrue(draft.Move(0, new MapPoint(110, 120)));
            Assert.AreEqual(new MapPoint(110, 120), draft.Points[0]);
            Assert.AreEqual(new MapPoint(200, 100), draft.Points[1]);
            Assert.Greater(draft.Version, version);

            version = draft.Version;
            Assert.IsFalse(draft.Move(1, new MapPoint(2100, 100)));
            Assert.AreEqual(new MapPoint(200, 100), draft.Points[1]);
            Assert.IsTrue(draft.Move(1, new MapPoint(200, 100)), "moving onto itself is allowed");
            Assert.AreEqual(version, draft.Version, "and changes nothing");
            Assert.Throws<ArgumentOutOfRangeException>(() => draft.Move(2, new MapPoint(1, 1)));
            Assert.Throws<ArgumentOutOfRangeException>(() => draft.Move(-1, new MapPoint(1, 1)));
        }

        [Test]
        public void Clear_EmptiesTheDraft()
        {
            var draft = new TrailDraft(Frame);
            draft.Clear();
            Assert.AreEqual(0, draft.Version, "clearing an empty draft is no change");
            draft.Add(new MapPoint(100, 100));
            draft.Clear();
            Assert.IsTrue(draft.IsEmpty);
            Assert.AreEqual(0.0, draft.StraightLengthMeters);
            Assert.Throws<ArgumentNullException>(() => new TrailDraft(null));
        }
    }

    /// <summary>Step 3.2: the trail drawing tool, driven frame by frame.</summary>
    public class TrailDrawingToolTests
    {
        const int Width = 640, Height = 480;
        static readonly Vector2 Center = new Vector2(Width / 2f, Height / 2f);
        static readonly Vector2 Sky = new Vector2(Width / 2f, Height - 2f);

        GameObject _terrainObject;
        GameObject _cameraObject;
        TerrainView _view;
        Camera _camera;
        RenderTexture _target;
        OrbitCameraController _controller;
        TerrainPickingMode _picking;
        TrailDrawingTool _tool;

        [SetUp]
        public void SetUp()
        {
            _terrainObject = new GameObject("Terrain (trail tool test)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _view.Generate();
            _cameraObject = new GameObject("Camera (trail tool test)");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.farClipPlane = 8000f;
            _target = new RenderTexture(Width, Height, 24);
            _camera.targetTexture = _target;
            _controller = _cameraObject.AddComponent<OrbitCameraController>();
            _controller.Terrain = _view;
            _controller.EnsureRig();
            _picking = _terrainObject.AddComponent<TerrainPickingMode>();
            _picking.Terrain = _view;
            _picking.ViewCamera = _camera;
            _tool = _terrainObject.AddComponent<TrailDrawingTool>();
            _tool.Terrain = _view;
            _tool.ViewCamera = _camera;
            _tool.CameraController = _controller;
            _tool.Picking = _picking;
            _tool.Activate();
            _tool.Step(default);
        }

        [TearDown]
        public void TearDown()
        {
            _tool.DestroyVisuals();
            _picking.DestroyMarkers();
            _camera.targetTexture = null;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
        }

        static PointerFrame Press(Vector2 p) { var f = PointerFrame.At(p); f.PrimaryPressed = true; return f; }
        static PointerFrame Release(Vector2 p) { var f = PointerFrame.At(p); f.PrimaryReleased = true; return f; }
        static PointerFrame Key(bool cancel = false, bool undo = false) => new PointerFrame { Position = Center, HasPointer = true, Cancel = cancel, Undo = undo };

        void Click(Vector2 p)
        {
            _tool.Step(PointerFrame.At(p));
            _tool.Step(Press(p));
            _tool.Step(Release(p));
        }

        Vector2 ScreenOf(int index)
        {
            var point = _tool.Draft.Points[index];
            var world = MapFrame.Default.MapToWorld(point, _view.Query.HeightAt(point));
            var s = _camera.WorldToScreenPoint(new Vector3((float)world.X, (float)world.Y, (float)world.Z));
            return new Vector2(s.x, s.y);
        }

        static readonly Vector2[] Clicks = { new Vector2(300, 330), new Vector2(330, 260), new Vector2(310, 190), new Vector2(350, 120) };

        [Test]
        public void Activate_PausesPickingMode_AndStartsAnEmptyDraft()
        {
            Assert.IsTrue(_tool.IsActive);
            Assert.IsFalse(_picking.enabled);
            Assert.IsNotNull(_tool.Draft);
            Assert.IsTrue(_tool.Draft.IsEmpty);
        }

        [Test]
        public void Clicks_AddControlPointsInOrder()
        {
            foreach (var c in Clicks)
            {
                Click(c);
                Assert.AreEqual(_tool.Hover.Point, _tool.Draft.Points[_tool.Draft.Count - 1]);
            }

            Assert.AreEqual(Clicks.Length, _tool.Draft.Count);
            Assert.AreEqual(DraftEditResult.Added, _tool.LastAddResult);
            Assert.IsFalse(_picking.HasSelection, "the paused picking mode selected nothing");
        }

        [Test]
        public void Undo_RemovesTheLastPointOnly()
        {
            foreach (var c in Clicks) Click(c);
            var before = new MapPoint[Clicks.Length];
            for (int i = 0; i < before.Length; i++) before[i] = _tool.Draft.Points[i];

            _tool.Step(Key(undo: true));
            Assert.AreEqual(Clicks.Length - 1, _tool.Draft.Count);
            for (int i = 0; i < Clicks.Length - 1; i++) Assert.AreEqual(before[i], _tool.Draft.Points[i]);

            for (int i = 0; i < 10; i++) _tool.Step(Key(undo: true)); // more than there are points
            Assert.IsTrue(_tool.Draft.IsEmpty);
            Assert.IsTrue(_tool.IsActive, "undo never leaves the tool");
        }

        [Test]
        public void DraggingTerrain_PansAndAddsNothing()
        {
            _tool.Step(Press(Center));
            _tool.Step(PointerFrame.At(Center + new Vector2(50, 0)));
            _tool.Step(Release(Center + new Vector2(50, 0)));
            Assert.IsTrue(_tool.Draft.IsEmpty);
            Assert.IsFalse(_controller.PrimaryDragCaptured, "camera pan stays available");
        }

        [Test]
        public void DraggingAPoint_MovesIt_AndHoldsTheCameraPan()
        {
            Click(Clicks[0]);
            Click(Clicks[1]);
            var second = _tool.Draft.Points[1];
            var grab = ScreenOf(0) + new Vector2(3, 0);

            _tool.Step(PointerFrame.At(grab));
            Assert.AreEqual(0, _tool.HoveredPoint);
            _tool.Step(Press(grab));
            Assert.IsTrue(_tool.IsDragging);
            Assert.IsTrue(_controller.PrimaryDragCaptured);

            var target = grab + new Vector2(-60, 25);
            _tool.Step(PointerFrame.At(target));
            Assert.AreEqual(_tool.Hover.Point, _tool.Draft.Points[0]);
            _tool.Step(Release(target));

            Assert.IsFalse(_tool.IsDragging);
            Assert.IsFalse(_controller.PrimaryDragCaptured);
            Assert.AreEqual(2, _tool.Draft.Count, "a drag adds no point");
            Assert.AreEqual(second, _tool.Draft.Points[1], "other points stay");
        }

        [Test]
        public void ClickingAPoint_NeitherMovesNorAdds()
        {
            Click(Clicks[0]);
            var original = _tool.Draft.Points[0];
            var near = ScreenOf(0) + new Vector2(4, -3);
            _tool.Step(PointerFrame.At(near));
            _tool.Step(Press(near));
            _tool.Step(Release(near + new Vector2(1, 0)));
            Assert.AreEqual(1, _tool.Draft.Count);
            Assert.AreEqual(original, _tool.Draft.Points[0]);
        }

        [Test]
        public void Escape_CancelsDragThenDraftThenLeaves()
        {
            Click(Clicks[0]);
            Click(Clicks[1]);
            var original = _tool.Draft.Points[0];
            var grab = ScreenOf(0);
            _tool.Step(PointerFrame.At(grab));
            _tool.Step(Press(grab));
            _tool.Step(PointerFrame.At(grab + new Vector2(70, 0)));
            Assert.AreNotEqual(original, _tool.Draft.Points[0]);

            _tool.Step(Key(cancel: true));
            Assert.IsFalse(_tool.IsDragging);
            Assert.IsFalse(_controller.PrimaryDragCaptured);
            Assert.AreEqual(original, _tool.Draft.Points[0], "Escape puts the point back");
            Assert.AreEqual(2, _tool.Draft.Count);

            _tool.Step(Key(cancel: true));
            Assert.IsTrue(_tool.IsActive);
            Assert.IsTrue(_tool.Draft.IsEmpty, "second Escape cancels the draft");

            _tool.Step(Key(cancel: true));
            Assert.IsFalse(_tool.IsActive, "third Escape leaves the tool");
            Assert.IsTrue(_picking.enabled, "picking mode is back");
            Assert.IsNull(_tool.Draft);
        }

        [Test]
        public void UiSkyAndDoubleClicks_AddNothing()
        {
            var press = Press(Center);
            press.OverUi = true;
            _tool.Step(press);
            _tool.Step(Release(Center));
            Assert.IsTrue(_tool.Draft.IsEmpty, "press over UI");

            _controller.Apply(new CameraInput { PitchDegrees = -90 });
            Click(Sky);
            Assert.IsTrue(_tool.Draft.IsEmpty, "sky");

            Click(Center);
            Click(Center); // lands on the new point: grabs it, adds nothing
            Assert.AreEqual(1, _tool.Draft.Count);
        }

        [Test]
        public void Preview_LiesOnTheTerrainAndFollowsEdits()
        {
            Click(Clicks[0]);
            Click(Clicks[1]);
            _tool.UpdateVisuals();
            var view = _tool.View;
            Assert.IsNotNull(view);
            Assert.IsTrue(view.Root.activeSelf);
            Assert.IsEmpty(view.Root.GetComponentsInChildren<Collider>(true));

            // The line is the smoothed path (Step 3.3), laid on the terrain.
            var path = _tool.Path;
            Assert.AreEqual(path.Points.Count, view.Line.positionCount);
            Assert.AreEqual(_tool.Draft.Points[0], path.Points[0]);
            Assert.AreEqual(_tool.Draft.Points[1], path.Points[path.Points.Count - 1]);
            for (int i = 0; i < view.Line.positionCount; i++)
            {
                var p = view.Line.GetPosition(i);
                var map = MapFrame.Default.WorldToMap(new WorldPosition(p.x, 0, p.z));
                Assert.AreEqual(_view.Query.HeightAt(map) + TrailDraftView.LiftMeters, p.y, 0.01, $"line vertex {i}");
            }

            Assert.AreEqual(2, view.PointPositions.Count);
            _tool.Step(Key(undo: true));
            _tool.UpdateVisuals();
            Assert.AreEqual(1, view.Line.positionCount);
            Assert.IsTrue(view.PointObjects[0].activeSelf);
            Assert.IsFalse(view.PointObjects[1].activeSelf);

            _tool.Deactivate();
            Assert.IsFalse(view.Root.activeSelf, "no preview after leaving the tool");
        }

        [Test]
        public void Preview_DrapesTheTrailSurface_AndFollowsWidth()
        {
            Click(Clicks[0]);
            Click(Clicks[1]);
            _tool.UpdateVisuals();
            var ribbonMesh = _tool.View.Ribbon;
            Assert.IsNotNull(ribbonMesh, "the draft shows its surface (material made from the shader when unset)");
            Assert.AreEqual(TrailDraftView.RibbonShaderName, ribbonMesh.Renderer.sharedMaterial.shader.name);
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, ribbonMesh.Renderer.shadowCastingMode);
            Assert.IsTrue(ribbonMesh.Renderer.receiveShadows);
            Assert.IsEmpty(_tool.View.Root.GetComponentsInChildren<Collider>(true));
            Assert.AreEqual(_tool.Ribbon.Positions.Count, ribbonMesh.Mesh.vertexCount);
            Assert.AreEqual(_tool.Ribbon.Triangles.Count, ribbonMesh.Mesh.triangles.Length);
            int narrow = ribbonMesh.Mesh.vertexCount;

            _tool.Step(new PointerFrame { Position = Center, HasPointer = true, WidthStep = 1 });
            _tool.UpdateVisuals();
            Assert.Greater(ribbonMesh.Mesh.vertexCount, narrow, "a wider trail gets more vertices across");
            Assert.AreEqual(_tool.Ribbon.Positions.Count, ribbonMesh.Mesh.vertexCount);

            // Picking still hits the terrain under the surface.
            _tool.Step(PointerFrame.At(Center));
            Assert.IsTrue(_tool.Hover.IsValid);

            _tool.Deactivate();
            Assert.IsFalse(_tool.View.Root.activeSelf, "no surface after leaving the tool");
        }

        [Test]
        public void Leaving_DiscardsTheDraft_AndAFreshOneStartsNextTime()
        {
            Click(Clicks[0]);
            _tool.Deactivate();
            Assert.IsNull(_tool.Draft);
            _tool.Activate();
            _tool.Step(default);
            Assert.IsNotNull(_tool.Draft);
            Assert.IsTrue(_tool.Draft.IsEmpty);
        }

        [Test]
        public void TerrainRebuild_DiscardsTheDraft()
        {
            Click(Clicks[0]);
            var draft = _tool.Draft;
            _view.Build(HeightField.Flat(MapFrame.Default, 400f));
            _tool.Step(PointerFrame.At(Center));
            Assert.AreNotSame(draft, _tool.Draft);
            Assert.IsTrue(_tool.Draft.IsEmpty);
        }

        [Test]
        public void WidthKeys_ChangeTheCorridor_AndCarryOverToTheNextTrail()
        {
            Click(Clicks[0]);
            Click(Clicks[1]);
            Assert.AreEqual(TrailDraft.DefaultWidthMeters, _tool.Corridor.WidthMeters);

            _tool.Step(new PointerFrame { Position = Center, HasPointer = true, WidthStep = 1 });
            _tool.Step(new PointerFrame { Position = Center, HasPointer = true, WidthStep = 1 });
            Assert.AreEqual(TrailDraft.DefaultWidthMeters + 2 * TrailDrawingTool.WidthStepMeters, _tool.Draft.WidthMeters);
            Assert.AreEqual(_tool.Draft.WidthMeters, _tool.Corridor.WidthMeters, "corridor follows the width");
            StringAssert.Contains("28 m wide", _tool.StatusLine());

            for (int i = 0; i < 40; i++) _tool.Step(new PointerFrame { Position = Center, HasPointer = true, WidthStep = -1 });
            Assert.AreEqual(TrailDraft.MinWidthMeters, _tool.Draft.WidthMeters);

            _tool.Step(Key(cancel: true)); // cancel the draft
            Click(Clicks[0]);
            Assert.AreEqual(TrailDraft.MinWidthMeters, _tool.Draft.WidthMeters, "the chosen width carries over");
        }

        [Test]
        public void Preview_ShowsBothEdges_AndMarksProblemsInRed()
        {
            Click(Clicks[0]);
            Click(Clicks[1]);
            _tool.UpdateVisuals();
            var view = _tool.View;
            var corridor = _tool.Corridor;
            Assert.AreEqual(corridor.Left.Count, view.LeftEdge.positionCount);
            Assert.AreEqual(corridor.Right.Count, view.RightEdge.positionCount);
            for (int i = 0; i < view.LeftEdge.positionCount; i += 10)
            {
                var p = view.LeftEdge.GetPosition(i);
                var map = MapFrame.Default.WorldToMap(new WorldPosition(p.x, 0, p.z));
                Assert.AreEqual(corridor.Left[i].East, map.East, 1e-3);
                Assert.AreEqual(_view.Query.HeightAt(map) + TrailDraftView.LiftMeters, p.y, 0.01, "edge lies on the terrain");
            }

            Assert.AreEqual(0, view.ActiveProblemLines, "a gentle two-point run has no problems");

            // A hairpin far too tight for the widest run: red appears, and goes when narrowed.
            _tool.Step(Key(cancel: true));
            _controller.Apply(new CameraInput { ZoomFactor = 0.15 });
            Click(Center + new Vector2(0, 120));
            Click(Center + new Vector2(0, -60));
            Click(Center + new Vector2(25, -60));
            Click(Center + new Vector2(25, 120));
            for (int i = 0; i < 30; i++) _tool.Step(new PointerFrame { Position = Center, HasPointer = true, WidthStep = 1 });
            _tool.UpdateVisuals();
            Assert.IsTrue(_tool.Corridor.SelfIntersects);
            Assert.Greater(view.ActiveProblemLines, 0);
            Assert.IsTrue(view.ProblemLine(0).gameObject.activeSelf);
            StringAssert.Contains("·", _tool.StatusLine());

            for (int i = 0; i < 30; i++) _tool.Step(new PointerFrame { Position = Center, HasPointer = true, WidthStep = -1 });
            _tool.UpdateVisuals();
            if (!_tool.Corridor.SelfIntersects) Assert.AreEqual(0, view.ActiveProblemLines);
        }

        [Test]
        public void StatusLine_ReportsTheDraft()
        {
            StringAssert.StartsWith("Trail     0 points", _tool.StatusLine());
            // Zoomed in, two clicks 2 px apart land well under the 2 m minimum spacing; a 1 px grab radius
            // keeps the second click from grabbing the first point.
            _controller.Apply(new CameraInput { ZoomFactor = 0.01 });
            _tool.GrabRadiusPixels = 1f;
            Click(Center);
            Click(Center + new Vector2(2, 0));
            Assert.AreEqual(DraftEditResult.TooClose, _tool.LastAddResult);
            StringAssert.Contains("1 point,", _tool.StatusLine());
            StringAssert.Contains("too close", _tool.StatusLine());
            _tool.Deactivate();
            Assert.AreEqual("Trail     tool off  [T]", _tool.StatusLine());
        }
    }
}

using System;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 1.8: terrain inspection and slope overlay — displayed samples match query results.</summary>
    public class SlopeOverlayTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        static HeightField PlaneNorth(double grade, double baseHeight = 400.0)
        {
            var field = new HeightField(Frame, 0f);
            for (int i = 0; i < field.SampleCount; i++)
                field.SetAtIndex(i, (float)(baseHeight + grade * Frame.SampleToMap(Frame.FromIndex(i)).North));
            return field;
        }

        // Bands

        [TestCase(0.0, SlopeBand.Gentle)]
        [TestCase(9.999, SlopeBand.Gentle)]
        [TestCase(10.0, SlopeBand.Moderate)]
        [TestCase(19.999, SlopeBand.Moderate)]
        [TestCase(20.0, SlopeBand.Steep)]
        [TestCase(29.999, SlopeBand.Steep)]
        [TestCase(30.0, SlopeBand.Extreme)]
        [TestCase(89.0, SlopeBand.Extreme)]
        public void Bands_IncludeTheirLowerBound(double degrees, SlopeBand expected)
        {
            Assert.AreEqual(expected, SlopeBands.Classify(degrees));
        }

        [Test]
        public void Bands_RejectNaN()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => SlopeBands.Classify(double.NaN));
        }

        // Overlay map on known terrain

        [Test]
        public void Flat_IsGentleEverywhere()
        {
            var map = SlopeOverlayMap.Compute(new TerrainQuery(HeightField.Flat(Frame, 400f)), 8.0);
            CollectionAssert.AreEqual(new[] { Frame.SampleCount, 0, 0, 0 }, map.CountByBand());
            Assert.AreEqual(0f, map.DegreesAt(new GridCoord(250, 250)));
        }

        [TestCase(5.0, SlopeBand.Gentle)]
        [TestCase(15.0, SlopeBand.Moderate)]
        [TestCase(25.0, SlopeBand.Steep)]
        [TestCase(35.0, SlopeBand.Extreme)]
        public void InclinedPlane_HasOneBandAndExactDegrees(double degrees, SlopeBand expected)
        {
            double grade = Math.Tan(degrees * Math.PI / 180.0);
            var map = SlopeOverlayMap.Compute(new TerrainQuery(PlaneNorth(grade, 400.0 - 0.0)), 8.0);

            Assert.AreEqual(Frame.SampleCount, map.CountByBand()[(int)expected]);
            foreach (var sample in new[] { new GridCoord(0, 0), new GridCoord(250, 250), new GridCoord(500, 500), new GridCoord(3, 498) })
                Assert.AreEqual(degrees, map.DegreesAt(sample), 0.02, $"{sample.Column},{sample.Row}");
        }

        [Test]
        public void OverlayMap_EqualsQueryAtEverySampleChecked()
        {
            var query = new TerrainQuery(MountainGenerator.Generate(Frame, new MountainSettings()).Field);
            var map = SlopeOverlayMap.Compute(query, 8.0);
            var random = new DeterministicRandom(18);

            for (int n = 0; n < 2000; n++)
            {
                var sample = Frame.FromIndex(random.Range(0, Frame.SampleCount));
                var slope = query.SlopeAt(Frame.SampleToMap(sample), 8.0);
                Assert.AreEqual((float)slope.InclinationDegrees, map.DegreesAt(sample));
                Assert.AreEqual(SlopeBands.Classify(slope.InclinationDegrees), map.BandAt(sample));
            }

            Assert.AreEqual(Frame.SampleCount, map.CountByBand().Sum());
        }

        // Inspection

        [Test]
        public void Inspect_ReportsTheNearestSampleExactlyAsTheQueryDoes()
        {
            var query = new TerrainQuery(MountainGenerator.Generate(Frame, new MountainSettings()).Field);
            var point = new MapPoint(1001.3, 1498.9);
            var inspection = TerrainInspector.Inspect(query, point, 8.0);

            Assert.AreEqual(new GridCoord(250, 375), inspection.Sample);
            Assert.AreEqual(new MapPoint(1000, 1500), inspection.SamplePoint);
            Assert.AreEqual(query.HeightAt(point), inspection.HeightAtPoint);
            Assert.AreEqual(query.Field[inspection.Sample], inspection.SampleElevation);
            var slope = query.SlopeAt(inspection.SamplePoint, 8.0);
            Assert.AreEqual(slope.InclinationDegrees, inspection.Slope.InclinationDegrees);
            Assert.AreEqual(slope.AspectDegrees, inspection.Slope.AspectDegrees);
            Assert.AreEqual(SlopeBands.Classify(slope.InclinationDegrees), inspection.Band);

            Assert.Throws<ArgumentOutOfRangeException>(() => TerrainInspector.Inspect(query, new MapPoint(-5, 5), 8.0));
        }

        [Test]
        public void PanelText_ShowsTheQueryValues()
        {
            var query = new TerrainQuery(PlaneNorth(Math.Tan(25.0 * Math.PI / 180.0)));
            var inspection = TerrainInspector.Inspect(query, new MapPoint(600.4, 800.2), 8.0);
            var lines = TerrainInspectionPanel.Describe(inspection, 8.0);
            var c = CultureInfo.InvariantCulture;

            StringAssert.Contains("(150, 200)", lines[1]);
            StringAssert.Contains(inspection.SampleElevation.ToString("0.0", c) + " m", lines[2]);
            StringAssert.Contains("25.0°", lines[3]);
            StringAssert.Contains(inspection.Slope.GradePercent.ToString("0.0", c) + " % grade", lines[3]);
            StringAssert.Contains("180° S", lines[4]);
            StringAssert.Contains("black diamond", lines[5]);

            var flat = TerrainInspector.Inspect(new TerrainQuery(HeightField.Flat(Frame, 400f)), new MapPoint(10, 10), 8.0);
            StringAssert.Contains("flat, none", TerrainInspectionPanel.Describe(flat, 8.0)[4]);
        }

        [TestCase(0.0, "N")]
        [TestCase(22.4, "N")]
        [TestCase(22.5, "NE")]
        [TestCase(90.0, "E")]
        [TestCase(180.0, "S")]
        [TestCase(315.0, "NW")]
        [TestCase(337.6, "N")]
        public void Compass_NamesEightPoints(double bearing, string expected)
        {
            Assert.AreEqual(expected, TerrainInspectionPanel.Compass(bearing));
        }

        // Display

        [Test]
        public void MeshVertexColors_MatchTheQueryBandOfTheirSample()
        {
            var go = new GameObject("Terrain (overlay test)");
            try
            {
                var view = go.AddComponent<TerrainView>();
                var field = MountainGenerator.Generate(Frame, new MountainSettings()).Field;
                view.Build(field);
                var query = new TerrainQuery(field);

                foreach (var chunk in new[] { view.Layout.GetChunk(0, 0), view.Layout.GetChunk(4, 5), view.Layout.GetChunk(9, 9), view.Layout.GetChunk(5, 1) })
                {
                    var mesh = view.ChunkObjects.Single(o => o.name == $"Chunk {chunk.ChunkX},{chunk.ChunkZ}").GetComponent<MeshFilter>().sharedMesh;
                    var colors = mesh.colors32;
                    var vertices = mesh.vertices;
                    var origin = go.transform.Find($"Chunk {chunk.ChunkX},{chunk.ChunkZ}").localPosition;
                    Assert.AreEqual(chunk.VertexCount, colors.Length);

                    for (int v = 0; v < colors.Length; v++)
                    {
                        // Identify the sample from the vertex's own world position, then compare with the query.
                        var world = vertices[v] + origin;
                        var sample = Frame.NearestSample(Frame.WorldToMap(new WorldPosition(world.x, world.y, world.z)));
                        Assert.AreEqual(field[sample], world.y, 1e-3f, "vertex sits on its sample");
                        var band = SlopeBands.Classify(query.SlopeAt(Frame.SampleToMap(sample), view.SlopeWindowMeters).InclinationDegrees);
                        Assert.AreEqual(TerrainView.BandColors[(int)band], colors[v], $"chunk {chunk.ChunkX},{chunk.ChunkZ} vertex {v}");
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Overlay_SwapsTheChunkMaterial_OnlyWhenAnOverlayMaterialExists()
        {
            var go = new GameObject("Terrain (overlay toggle test)");
            try
            {
                var view = go.AddComponent<TerrainView>();
                view.Build(HeightField.Flat(Frame, 400f));
                view.SetSlopeOverlayVisible(true);
                Assert.IsFalse(view.SlopeOverlayVisible, "no overlay material: stays off");

                var overlay = new Material(Shader.Find(ChairliftCo.Editor.Setup.BootstrapSceneSetup.OverlayShaderName));
                var serialized = new UnityEditor.SerializedObject(view);
                serialized.FindProperty("overlayMaterial").objectReferenceValue = overlay;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                view.SetSlopeOverlayVisible(true);
                Assert.IsTrue(view.SlopeOverlayVisible);
                Assert.IsTrue(view.ChunkObjects.All(o => o.GetComponent<MeshRenderer>().sharedMaterial == overlay));

                view.Build(HeightField.Flat(Frame, 410f));
                Assert.IsTrue(view.ChunkObjects.All(o => o.GetComponent<MeshRenderer>().sharedMaterial == overlay), "rebuilt chunks keep the overlay");

                view.SetSlopeOverlayVisible(false);
                Assert.IsTrue(view.ChunkObjects.All(o => o.GetComponent<MeshRenderer>().sharedMaterial == view.Material));
                UnityEngine.Object.DestroyImmediate(overlay);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Panel_PicksTheSampleUnderTheScreenCenter()
        {
            var terrainObject = new GameObject("Terrain (pick test)");
            var cameraObject = new GameObject("Camera (pick test)");
            var target = new RenderTexture(64, 64, 16);
            try
            {
                var view = terrainObject.AddComponent<TerrainView>();
                view.Build(MountainGenerator.Generate(Frame, new MountainSettings()).Field);
                var camera = cameraObject.AddComponent<Camera>();
                camera.targetTexture = target;
                camera.farClipPlane = 5000f;
                // Straight down over map point (1233, 1567) = world (233, 567).
                cameraObject.transform.SetPositionAndRotation(new Vector3(233f, 2500f, 567f), Quaternion.Euler(90f, 0f, 0f));

                var panel = terrainObject.AddComponent<TerrainInspectionPanel>();
                panel.Terrain = view;
                panel.ViewCamera = camera;

                var picked = panel.Pick(new Vector2(camera.pixelWidth / 2f, camera.pixelHeight / 2f));
                Assert.IsTrue(picked.HasValue);
                // Unity builds the ray in float: over ~1.5 km of travel it lands a few centimetres off.
                Assert.AreEqual(1233.0, picked.Value.Point.East, 0.25);
                Assert.AreEqual(1567.0, picked.Value.Point.North, 0.25);
                Assert.AreEqual(new GridCoord(308, 392), picked.Value.Sample);

                var direct = TerrainInspector.Inspect(view.Query, picked.Value.Point, view.SlopeWindowMeters);
                Assert.AreEqual(direct.SampleElevation, picked.Value.SampleElevation);
                Assert.AreEqual(direct.Slope.InclinationDegrees, picked.Value.Slope.InclinationDegrees);
                Assert.AreEqual(view.SlopeMap.BandAt(direct.Sample), picked.Value.Band, "panel band = overlay band at that sample");

                cameraObject.transform.rotation = Quaternion.Euler(-30f, 0f, 0f); // looking at the sky
                Assert.IsFalse(panel.Pick(new Vector2(camera.pixelWidth / 2f, camera.pixelHeight / 2f)).HasValue);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(terrainObject);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}

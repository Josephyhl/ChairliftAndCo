using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Construction;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 4.6 acceptance: build seat variants — match visible seats to configured capacity.</summary>
    public class LiftChairTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static readonly double Tan20 = Math.Tan(20 * Math.PI / 180);

        static TerrainQuery Ramp()
        {
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)(row * Frame.SampleSpacingMeters * Tan20);
            return new TerrainQuery(field);
        }

        [Test]
        public void Presets_MatchTheDesignTable()
        {
            Assert.AreEqual(3, LiftPreset.All.Count);
            Assert.AreSame(LiftPreset.Double, LiftPreset.All[0]);
            Assert.AreSame(LiftPreset.FixedQuad, LiftPreset.All[1]);
            Assert.AreSame(LiftPreset.ExpressQuad, LiftPreset.All[2]);
            Assert.AreEqual((2, 2.3, 6.0, false), (LiftPreset.Double.Seats, LiftPreset.Double.LineSpeedMetersPerSecond, LiftPreset.Double.DispatchIntervalSeconds, LiftPreset.Double.Detachable));
            Assert.AreEqual((4, 2.5, 6.0, false), (LiftPreset.FixedQuad.Seats, LiftPreset.FixedQuad.LineSpeedMetersPerSecond, LiftPreset.FixedQuad.DispatchIntervalSeconds, LiftPreset.FixedQuad.Detachable));
            Assert.AreEqual((4, 5.0, 6.0, true), (LiftPreset.ExpressQuad.Seats, LiftPreset.ExpressQuad.LineSpeedMetersPerSecond, LiftPreset.ExpressQuad.DispatchIntervalSeconds, LiftPreset.ExpressQuad.Detachable));
            Assert.AreEqual(13.8, LiftPreset.Double.ChairSpacingMeters, 1e-9);
            Assert.AreEqual(15.0, LiftPreset.FixedQuad.ChairSpacingMeters, 1e-9);
            Assert.AreEqual(30.0, LiftPreset.ExpressQuad.ChairSpacingMeters, 1e-9);
        }

        [Test]
        public void ChairLayout_HasOneSeatAndBackPerRider_SideBySideWithGaps()
        {
            for (int seats = 1; seats <= 8; seats++)
            {
                var layout = ChairLayout.For(seats);
                Assert.AreEqual(seats, layout.Count(ChairPartKind.Seat), $"{seats}: seats");
                Assert.AreEqual(seats, layout.Count(ChairPartKind.Back), $"{seats}: backs");
                Assert.AreEqual(1, layout.Count(ChairPartKind.Hanger));
                var cushions = new List<ChairPart>();
                foreach (var p in layout.Parts) if (p.Kind == ChairPartKind.Seat) cushions.Add(p);
                cushions.Sort((a, b) => a.CenterX.CompareTo(b.CenterX));
                for (int i = 0; i < cushions.Count; i++)
                {
                    Assert.AreEqual(i, cushions[i].Seat);
                    Assert.AreEqual(-cushions[cushions.Count - 1 - i].CenterX, cushions[i].CenterX, 1e-9, "symmetric about the hanger");
                    if (i > 0) Assert.AreEqual(ChairLayout.SeatGapMeters, cushions[i].MinX - cushions[i - 1].MaxX, 1e-9, "a gap between neighbours");
                }

                Assert.AreEqual(layout.WidthMeters, cushions[cushions.Count - 1].MaxX - cushions[0].MinX, 1e-9);
                foreach (var p in layout.Parts) Assert.LessOrEqual(p.CenterY + p.SizeY / 2, 0.1, "everything hangs below the grip");
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => ChairLayout.For(0));
        }

        [Test]
        public void Chairs_SpreadEvenlyAroundTheLoop_AtThePresetSpacing()
        {
            var q = Ramp();
            var report = LiftPlacementCheck.Check(new MapPoint(1000, 500), new MapPoint(1000, 1000), q);
            var loop = report.Cable;
            Assert.IsNotNull(loop);
            foreach (var preset in LiftPreset.All)
            {
                var set = LiftChairSet.Place(loop, preset);
                int expected = (int)Math.Floor(loop.LengthMeters / preset.ChairSpacingMeters);
                Assert.AreEqual(expected, set.Chairs.Count, preset.Name);
                Assert.AreEqual(expected * preset.Seats, set.SeatCount);
                Assert.GreaterOrEqual(set.SpacingMeters, preset.ChairSpacingMeters);
                Assert.Less(set.SpacingMeters, preset.ChairSpacingMeters * (1 + 1.0 / expected) + 1e-9, "spacing stretched by less than one chair over the loop");
                Assert.AreEqual(loop.LengthMeters, set.SpacingMeters * set.Chairs.Count, 1e-6, "the loop closes evenly");
                for (int i = 0; i < set.Chairs.Count; i++)
                {
                    var c = set.Chairs[i];
                    Assert.AreEqual(i * set.SpacingMeters, c.DistanceMeters, 1e-6);
                    Assert.AreEqual(1.0, Math.Sqrt(c.HeadingEast * c.HeadingEast + c.HeadingNorth * c.HeadingNorth), 1e-9);
                    if (c.Part == CablePart.UpStrand) Assert.Greater(c.HeadingNorth, 0.99, "riders face uphill going up");
                    if (c.Part == CablePart.DownStrand) Assert.Less(c.HeadingNorth, -0.99, "and downhill coming down");
                }

                Assert.AreEqual(CablePart.UpStrand, set.Chairs[0].Part, "the first chair starts the up strand");
            }

            Assert.Greater(LiftChairSet.Place(loop, LiftPreset.Double).Chairs.Count, LiftChairSet.Place(loop, LiftPreset.ExpressQuad).Chairs.Count * 2 - 1, "express chairs are twice as far apart");
        }

        [Test]
        public void ChairMeshes_ShowExactlyTheConfiguredSeats_WhenRendered()
        {
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var material = new Material(Shader.Find(ChairMeshFactory.ShaderName));
            var cameraObject = new GameObject("Seat count camera");
            var camera = cameraObject.AddComponent<Camera>();
            var target = new RenderTexture(640, 360, 24);
            camera.targetTexture = target;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.orthographic = true;
            camera.orthographicSize = 1.6f;
            camera.cullingMask = 1 << 31;
            var chair = new GameObject("Chair under test") { layer = 31 };
            chair.transform.position = new Vector3(0f, -5000f, 0f);
            chair.AddComponent<MeshFilter>();
            var renderer = chair.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            try
            {
                foreach (var preset in LiftPreset.All)
                {
                    var mesh = ChairMeshFactory.Create(ChairLayout.For(preset.Seats));
                    chair.GetComponent<MeshFilter>().sharedMesh = mesh;
                    // In front of the riders, a little above, looking back at the chair: seats and backs face the camera.
                    var seat = chair.transform.position + Vector3.up * (float)-ChairLayout.HangerMeters;
                    var rotation = Quaternion.Euler(20f, 180f, 0f);
                    camera.transform.SetPositionAndRotation(seat - rotation * Vector3.forward * 10f, rotation);
                    camera.Render();
                    int blobs = CountRedBlobs(target, out int redPixels);
                    Assert.Greater(redPixels, 500, preset.Name + ": seats are visible");
                    Assert.AreEqual(preset.Seats, blobs, preset.Name + ": visible seats");
                    Object.DestroyImmediate(mesh);
                }
            }
            finally
            {
                camera.targetTexture = null;
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(chair);
                Object.DestroyImmediate(material);
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        /// <summary>Seats seen side by side: runs of at least 6 image columns that each hold red pixels.</summary>
        static int CountRedBlobs(RenderTexture target, out int redPixels)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var tex = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            var pixels = tex.GetPixels();
            Object.DestroyImmediate(tex);
            int w = target.width, h = target.height;
            var red = new bool[pixels.Length];
            redPixels = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                red[i] = c.r > 0.04f && c.r > 1.6f * c.g && c.r > 1.6f * c.b;
                if (red[i]) redPixels++;
            }

            // A rider's back and cushion shade differently, so count seats as
            // runs of columns that hold red, not as connected red regions.
            int blobs = 0, run = 0;
            for (int x = 0; x <= w; x++)
            {
                int column = 0;
                if (x < w)
                    for (int y = 0; y < h; y++)
                        if (red[y * w + x]) column++;
                if (column >= 3) { run++; continue; }
                if (run >= 6) blobs++;
                run = 0;
            }

            return blobs;
        }
    }
}

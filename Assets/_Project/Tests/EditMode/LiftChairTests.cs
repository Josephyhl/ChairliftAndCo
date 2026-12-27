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
    /// <summary>
    /// Step 4.6 acceptance: build seat variants — match visible seats to configured capacity.
    /// Step 4.7 acceptance: animate circulation — preserve spacing through both turns.
    /// </summary>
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
            Assert.AreEqual(5, LiftPreset.All.Count);
            Assert.AreSame(LiftPreset.Double, LiftPreset.All[0]);
            Assert.AreSame(LiftPreset.FixedQuad, LiftPreset.All[1]);
            Assert.AreSame(LiftPreset.ExpressQuad, LiftPreset.All[2]);
            Assert.AreSame(LiftPreset.ExpressSix, LiftPreset.All[3]);
            Assert.AreSame(LiftPreset.Gondola, LiftPreset.All[4]);
            Assert.AreEqual((2, 2.3, 6.0, false), (LiftPreset.Double.Seats, LiftPreset.Double.LineSpeedMetersPerSecond, LiftPreset.Double.DispatchIntervalSeconds, LiftPreset.Double.Detachable));
            Assert.AreEqual((4, 2.5, 6.0, false), (LiftPreset.FixedQuad.Seats, LiftPreset.FixedQuad.LineSpeedMetersPerSecond, LiftPreset.FixedQuad.DispatchIntervalSeconds, LiftPreset.FixedQuad.Detachable));
            Assert.AreEqual((4, 5.0, 6.0, true), (LiftPreset.ExpressQuad.Seats, LiftPreset.ExpressQuad.LineSpeedMetersPerSecond, LiftPreset.ExpressQuad.DispatchIntervalSeconds, LiftPreset.ExpressQuad.Detachable));
            Assert.AreEqual((6, 5.0, 6.0, true), (LiftPreset.ExpressSix.Seats, LiftPreset.ExpressSix.LineSpeedMetersPerSecond, LiftPreset.ExpressSix.DispatchIntervalSeconds, LiftPreset.ExpressSix.Detachable));
            Assert.AreEqual((8, 6.0, 10.0, true), (LiftPreset.Gondola.Seats, LiftPreset.Gondola.LineSpeedMetersPerSecond, LiftPreset.Gondola.DispatchIntervalSeconds, LiftPreset.Gondola.Detachable));
            Assert.AreEqual(13.8, LiftPreset.Double.ChairSpacingMeters, 1e-9);
            Assert.AreEqual(15.0, LiftPreset.FixedQuad.ChairSpacingMeters, 1e-9);
            Assert.AreEqual(30.0, LiftPreset.ExpressQuad.ChairSpacingMeters, 1e-9);
        }

        [Test]
        public void Presets_SayWhereTheyBelong_AndOnlyTheGondolaHasCabins()
        {
            // Owner A11: double and fixed quad for green runs and the lower mountain, the express quad halfway up,
            // the gondola or the six-seat express from the base to the summit.
            Assert.AreEqual(LiftRole.LowerMountain, LiftPreset.Double.Role);
            Assert.AreEqual(LiftRole.LowerMountain, LiftPreset.FixedQuad.Role);
            Assert.AreEqual(LiftRole.MidMountain, LiftPreset.ExpressQuad.Role);
            Assert.AreEqual(LiftRole.BaseToSummit, LiftPreset.ExpressSix.Role);
            Assert.AreEqual(LiftRole.BaseToSummit, LiftPreset.Gondola.Role);
            var ids = new HashSet<string>();
            foreach (var preset in LiftPreset.All)
            {
                Assert.AreEqual(preset == LiftPreset.Gondola ? LiftCarrier.Cabin : LiftCarrier.Chair, preset.Carrier, preset.Name);
                Assert.AreEqual(preset == LiftPreset.Gondola ? "cabin" : "chair", preset.CarrierName);
                Assert.IsNotEmpty(preset.RoleLabel);
                Assert.IsTrue(ids.Add(preset.Id), "ids are unique");
            }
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
                // Step 4.8: the fewest whole chairs no farther apart than the preset's spacing.
                int expected = (int)Math.Ceiling(loop.LengthMeters / preset.ChairSpacingMeters);
                Assert.AreEqual(expected, set.Chairs.Count, preset.Name);
                Assert.AreEqual(expected * preset.Seats, set.SeatCount);
                Assert.LessOrEqual(set.SpacingMeters, preset.ChairSpacingMeters + 1e-9);
                Assert.Greater(set.SpacingMeters, preset.ChairSpacingMeters * (expected - 1) / expected, "spacing shortened by less than one chair over the loop");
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

        static double Dist3(ChairPose a, ChairPose b)
        {
            double de = b.Point.East - a.Point.East, dn = b.Point.North - a.Point.North, dz = b.GripElevationMeters - a.GripElevationMeters;
            return Math.Sqrt(de * de + dn * dn + dz * dz);
        }

        static IEnumerable<LiftCableLoop> TestLoops()
        {
            var q = Ramp();
            yield return LiftPlacementCheck.Check(new MapPoint(1000, 500), new MapPoint(1000, 1000), q).Cable;
            yield return LiftPlacementCheck.Check(new MapPoint(900, 450), new MapPoint(1150, 1000), q).Cable;
        }

        /// <summary>Center (plan), radius and height of a turn, from its two end points (a diameter).</summary>
        static (double e, double n, double r, double z) Turn(LiftCableLoop loop, CablePart part)
        {
            var pts = new List<CablePoint>();
            foreach (var p in loop.Points) if (p.Part == part) pts.Add(p);
            int start = loop.StartOf(part);
            var first = loop.Points[start - 1];
            var last = pts[pts.Count - 1];
            double e = (first.Point.East + last.Point.East) / 2, n = (first.Point.North + last.Point.North) / 2;
            return (e, n, loop.BullwheelRadiusMeters, last.ElevationMeters);
        }

        [Test]
        public void Circulation_KeepsEveryChairOneSpacingBehindTheNext_ThroughBothTurns()
        {
            foreach (var loop in TestLoops())
            {
                Assert.IsNotNull(loop);
                Assert.AreEqual(loop.LengthMeters, loop.Points[loop.Points.Count - 1].DistanceMeters, 1e-6, "one lap is the loop's length");
                var upper = Turn(loop, CablePart.UpperTurn);
                var lower = Turn(loop, CablePart.LowerTurn);
                foreach (var preset in LiftPreset.All)
                {
                    var set = LiftChairSet.Place(loop, preset);
                    int n = set.Count;
                    double dt = 0.1;
                    double step = set.LineSpeedMetersPerSecond * dt;
                    double piece = Math.PI * loop.BullwheelRadiusMeters / 24;
                    double maxTurn = (Math.Floor(step / piece) + 1) * 180.0 / 24 + 0.5;
                    double minDot = Math.Cos(maxTurn * Math.PI / 180);
                    var seen = new HashSet<(int, CablePart)>();
                    var now = new List<ChairPose>();
                    var next = new List<ChairPose>();
                    // A whole lap at the simulation tick: every chair goes through both turns.
                    int ticks = (int)Math.Ceiling(set.LapSeconds / dt) + 1;
                    set.PosesAt(0, now);
                    for (int t = 0; t < ticks; t++)
                    {
                        double seconds = t * dt;
                        set.PosesAt(seconds + dt, next);
                        for (int k = 0; k < n; k++)
                        {
                            var c = now[k];
                            seen.Add((k, c.Part));
                            // Along the rope, the chair ahead is always exactly one spacing ahead.
                            double gap = set.DistanceAt((k + 1) % n, seconds) - set.DistanceAt(k, seconds);
                            if (gap < 0) gap += loop.LengthMeters;
                            if (n > 1 && Math.Abs(gap - set.SpacingMeters) > 1e-6) Assert.Fail($"{preset.Name} chair {k} at {seconds:0.0} s ({c.Part}): {gap} m behind the next, not {set.SpacingMeters}");
                            // ...and every chair moves at line speed everywhere, turns included: never farther than
                            // line speed allows, and short of it only by cutting a corner of the rope (at most where a
                            // sloping strand meets a level turn, well under 4 %).
                            double moved = Dist3(c, next[k]);
                            if (moved > step + 1e-9 || moved < step * 0.96) Assert.Fail($"{preset.Name} chair {k} at {seconds:0.0} s: moved {moved} m in {c.Part}, line speed gives {step}");
                            // In a turn the chair is on the bullwheel circle at the terminal line height.
                            if (c.Part == CablePart.UpperTurn || c.Part == CablePart.LowerTurn)
                            {
                                var w = c.Part == CablePart.UpperTurn ? upper : lower;
                                double r = Math.Sqrt((c.Point.East - w.e) * (c.Point.East - w.e) + (c.Point.North - w.n) * (c.Point.North - w.n));
                                if (Math.Abs(r - w.r) > 0.02) Assert.Fail($"{preset.Name} chair {k}: {r} m from the bullwheel center, radius {w.r}");
                                if (Math.Abs(c.GripElevationMeters - w.z) > 1e-6) Assert.Fail($"{preset.Name} chair {k}: turns are level");
                            }

                            // Riders turn smoothly: heading changes only by the turn pieces passed this tick (7.5° each).
                            double dot = c.HeadingEast * next[k].HeadingEast + c.HeadingNorth * next[k].HeadingNorth;
                            if (dot < minDot) Assert.Fail($"{preset.Name} chair {k}: heading jump in {c.Part}");
                        }

                        (now, next) = (next, now);
                    }

                    for (int k = 0; k < n; k++)
                    foreach (CablePart part in Enum.GetValues(typeof(CablePart)))
                        Assert.IsTrue(seen.Contains((k, part)), $"{preset.Name} chair {k} went through {part}");
                }
            }
        }

        [Test]
        public void Circulation_DependsOnlyOnTime_AndRepeatsEveryHeadway()
        {
            var loop = Ramp() is var q ? LiftPlacementCheck.Check(new MapPoint(1000, 500), new MapPoint(1000, 1000), q).Cable : null;
            foreach (var preset in LiftPreset.All)
            {
                var set = LiftChairSet.Place(loop, preset);
                int n = set.Count;
                Assert.AreEqual(set.SpacingMeters / set.LineSpeedMetersPerSecond, set.HeadwaySeconds, 1e-9);
                Assert.AreEqual(loop.LengthMeters / set.LineSpeedMetersPerSecond, set.LapSeconds, 1e-9);
                Assert.AreEqual(preset.DispatchIntervalSeconds, set.HeadwaySeconds, 1e-12, "exactly the preset's interval");
                for (int k = 0; k < n; k++)
                    Assert.AreEqual(set.Chairs[k].DistanceMeters, set.PoseAt(k, 0).DistanceMeters, 1e-9, "time zero is where 4.6 hung them");

                foreach (double t in new[] { 0.0, 3.3, 47.25, 600.0, 3 * 86400.0 + 0.4 })
                {
                    for (int k = 0; k < n; k++)
                    {
                        var a = set.PoseAt(k, t + set.HeadwaySeconds);
                        var b = set.PoseAt((k + 1) % n, t);
                        Assert.AreEqual(0.0, Dist3(a, b), 1e-4, $"{preset.Name}: after one headway chair {k} is where chair {k + 1} was");
                        var lap = set.PoseAt(k, t + set.LapSeconds);
                        Assert.AreEqual(0.0, Dist3(lap, set.PoseAt(k, t)), 1e-4, "after a lap every chair is back");
                        var again = set.PoseAt(k, t);
                        Assert.AreEqual(set.PoseAt(k, t).DistanceMeters, again.DistanceMeters, 0.0, "same time, same place");
                    }
                }

                Assert.Throws<ArgumentOutOfRangeException>(() => set.PoseAt(n, 0));
            }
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
                    if (preset.Carrier == LiftCarrier.Cabin) continue; // see CabinTests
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

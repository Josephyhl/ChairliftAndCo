using System;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 4.5 acceptance: orient stations — show entry and exit anchors.</summary>
    public class LiftStationTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static readonly double Tan20 = Math.Tan(20 * Math.PI / 180);
        static GeneratedMountain _mountain;
        static StarterSites _starter;
        static GeneratedMountain Mountain => _mountain ??= MountainGenerator.Generate(Frame, new MountainSettings());
        static StarterSites Starter => _starter ??= StarterSites.Plan(Mountain);

        static MapPoint P(double e, double n) => new MapPoint(e, n);

        /// <summary>A cone rising toward (1000, 1600), 20° everywhere, so a line in any direction toward it climbs.</summary>
        static TerrainQuery Cone()
        {
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            double s = Frame.SampleSpacingMeters;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
            {
                double de = col * s - 1000, dn = row * s - 1600;
                field[new GridCoord(col, row)] = (float)(800 - Math.Sqrt(de * de + dn * dn) * Tan20);
            }

            return new TerrainQuery(field);
        }

        static TerrainQuery Ramp()
        {
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)(row * Frame.SampleSpacingMeters * Tan20);
            return new TerrainQuery(field);
        }

        static double Dot(double ae, double an, double be, double bn) => ae * be + an * bn;

        /// <summary>Anchor position in station terms: (along the uphill direction, toward the up-strand side) from the center.</summary>
        static (double Along, double Side) Local(LiftStation st, MapPoint p)
        {
            double de = p.East - st.Center.East, dn = p.North - st.Center.North;
            return (Dot(de, dn, st.UphillEast, st.UphillNorth), Dot(de, dn, st.UpSideEast, st.UpSideNorth));
        }

        static void AssertOriented(LiftPlacementReport r, TerrainQuery q, string label)
        {
            Assert.IsTrue(r.LowerStation.HasValue && r.UpperStation.HasValue, label);
            var a = r.Alignment.Value;
            var lo = r.LowerStation.Value;
            var up = r.UpperStation.Value;

            // Facing: the lower station faces up the line, the upper one down it.
            Assert.AreEqual(a.DirectionEast, lo.FacingEast, 1e-9, label);
            Assert.AreEqual(a.DirectionNorth, lo.FacingNorth, 1e-9, label);
            Assert.AreEqual(-a.DirectionEast, up.FacingEast, 1e-9, label);
            Assert.AreEqual(-a.DirectionNorth, up.FacingNorth, 1e-9, label);
            Assert.AreEqual(0, AngleDiff(a.BearingDegrees, lo.FacingDegrees), 1e-6, label + ": lower faces the line's bearing");
            Assert.AreEqual(0, AngleDiff(a.BearingDegrees + 180, up.FacingDegrees), 1e-6, label + ": upper faces back down");
            Assert.AreEqual(1.0, Math.Sqrt(lo.UpSideEast * lo.UpSideEast + lo.UpSideNorth * lo.UpSideNorth), 1e-12);
            Assert.AreEqual(0.0, Dot(lo.UpSideEast, lo.UpSideNorth, lo.UphillEast, lo.UphillNorth), 1e-12, "up side is across the line");
            Assert.Less(lo.UphillEast * lo.UpSideNorth - lo.UphillNorth * lo.UpSideEast, 0, "up side is on the right looking uphill");

            // Bullwheels at the terminal centers, at the line height, radius half the gauge.
            foreach (var st in new[] { lo, up })
            {
                Assert.AreEqual(q.HeightAt(st.Center), st.GroundMeters, 1e-9);
                Assert.AreEqual(st.GroundMeters + 8.0, st.BullwheelElevationMeters, 1e-9);
                Assert.AreEqual(2.5, st.BullwheelRadiusMeters, 1e-12);
                Assert.Greater(st.RoofMeters, st.BullwheelElevationMeters, "the roof is above the bullwheel");
            }

            // Anchors: lower entry behind the back edge on the up-strand side, load in front under the up strand; both face uphill.
            var entry = lo.Find(StationAnchorKind.Entry).Value;
            var load = lo.Find(StationAnchorKind.Load).Value;
            var (ea, es) = Local(lo, entry.Point);
            var (la, ls) = Local(lo, load.Point);
            Assert.AreEqual(-(6 + 3), ea, 1e-9, label + ": entry 3 m behind the 12 m station");
            Assert.AreEqual(2.5, es, 1e-9, label + ": entry on the up-strand side");
            Assert.AreEqual(3, la, 1e-9, label + ": load 3 m in front of the bullwheel");
            Assert.AreEqual(2.5, ls, 1e-9, label + ": load under the up strand");
            Assert.AreEqual(lo.UphillEast, entry.FacingEast, 1e-12);
            Assert.AreEqual(lo.UphillEast, load.FacingEast, 1e-12);
            Assert.IsFalse(lo.Footprint.Contains(entry.Point), "the entry is outside the station, where the queue starts");

            // Upper: unload before the bullwheel under the up strand, exit off the up-strand side facing away from the lift.
            var unload = up.Find(StationAnchorKind.Unload).Value;
            var exit = up.Find(StationAnchorKind.Exit).Value;
            var (ua, us) = Local(up, unload.Point);
            var (xa, xs) = Local(up, exit.Point);
            Assert.AreEqual(-3, ua, 1e-9, label + ": unload 3 m before the bullwheel");
            Assert.AreEqual(2.5, us, 1e-9, label + ": unload under the up strand");
            Assert.AreEqual(-3, xa, 1e-9);
            Assert.AreEqual(8 + 3, xs, 1e-9, label + ": exit 3 m beyond the 16 m station's side");
            Assert.AreEqual(up.UpSideEast, exit.FacingEast, 1e-12, label + ": exit faces away from the lift");
            Assert.AreEqual(up.UpSideNorth, exit.FacingNorth, 1e-12);
            Assert.IsFalse(up.Footprint.Contains(exit.Point), "the exit is outside the station");

            // Every anchor stands on the ground and on the map.
            foreach (var st in new[] { lo, up })
                foreach (var anchor in st.Anchors)
                {
                    Assert.IsTrue(anchor.OnMap, label);
                    Assert.AreEqual(q.HeightAt(anchor.Point), anchor.GroundMeters, 1e-9, label + ": anchor on the ground");
                }

            Assert.AreEqual(StationAnchorKind.Entry, lo.In.Kind);
            Assert.AreEqual(StationAnchorKind.Load, lo.Out.Kind);
            Assert.AreEqual(StationAnchorKind.Unload, up.In.Kind);
            Assert.AreEqual(StationAnchorKind.Exit, up.Out.Kind);
        }

        [Test]
        public void Stations_FaceTheLine_InEveryDirection_WithAnchorsInPlace()
        {
            var q = Cone();
            var summit = P(1000, 1600);
            for (int k = 0; k < 8; k++)
            {
                double a = k * Math.PI / 4;
                var lower = P(summit.East + Math.Sin(a) * 600, summit.North + Math.Cos(a) * 600);
                var upper = P(summit.East + Math.Sin(a) * 200, summit.North + Math.Cos(a) * 200);
                if (!Frame.Contains(lower)) continue;
                var r = LiftPlacementCheck.Check(lower, upper, q);
                AssertOriented(r, q, $"direction {k * 45}°");
            }
        }

        [Test]
        public void LoadAndUnload_LieUnderTheUpStrand_OfTheCableLoop()
        {
            var q = Ramp();
            var r = LiftPlacementCheck.Check(P(1000, 500), P(1000, 1000), q);
            Assert.IsNotNull(r.Cable);
            foreach (var kind in new[] { StationAnchorKind.Load, StationAnchorKind.Unload })
            {
                var anchor = (kind == StationAnchorKind.Load ? r.LowerStation : r.UpperStation).Value.Find(kind).Value;
                double nearest = double.MaxValue;
                for (int i = 1; i < r.Cable.Points.Count; i++)
                {
                    var a = r.Cable.Points[i - 1];
                    var b = r.Cable.Points[i];
                    if (a.Part != CablePart.UpStrand || b.Part != CablePart.UpStrand) continue;
                    nearest = Math.Min(nearest, DistanceToSegment(anchor.Point, a.Point, b.Point));
                }

                Assert.Less(nearest, 1e-6, kind + " is right under the up strand");
            }

            // The bullwheel matches the cable's turns: every turn point is on the station's bullwheel circle.
            foreach (var p in r.Cable.Points)
            {
                if (p.Part != CablePart.UpperTurn && p.Part != CablePart.LowerTurn) continue;
                var st = (p.Part == CablePart.UpperTurn ? r.UpperStation : r.LowerStation).Value;
                double d = Math.Sqrt((p.Point.East - st.Center.East) * (p.Point.East - st.Center.East) + (p.Point.North - st.Center.North) * (p.Point.North - st.Center.North));
                Assert.AreEqual(st.BullwheelRadiusMeters, d, 1e-6);
                Assert.AreEqual(st.BullwheelElevationMeters, p.ElevationMeters, 1e-6);
            }
        }

        [Test]
        public void LowerOnly_StationFacesNorth_WithItsAnchors()
        {
            var q = Ramp();
            var r = LiftPlacementCheck.Check(P(1000, 500), null, q);
            Assert.IsTrue(r.LowerStation.HasValue);
            Assert.IsFalse(r.UpperStation.HasValue);
            var st = r.LowerStation.Value;
            Assert.AreEqual(0, AngleDiff(0, st.FacingDegrees), 1e-9);
            Assert.AreEqual(P(1002.5, 491), st.Find(StationAnchorKind.Entry).Value.Point);
            Assert.AreEqual(P(1002.5, 503), st.Find(StationAnchorKind.Load).Value.Point);
        }

        [Test]
        public void AnchorOffTheMap_IsAnError_AndSteepExitAWarning()
        {
            var q = Ramp();
            // Lower terminal 10 m from the south edge: its entry (9 m behind) is still on, at 5 m it is off.
            var near = LiftPlacementCheck.Check(P(1000, 10), P(1000, 300), q);
            Assert.IsFalse(near.Has("anchor-off-map"));
            var off = LiftPlacementCheck.Check(P(1000, 7), P(1000, 300), q);
            Assert.IsTrue(off.Has("anchor-off-map"));
            Assert.IsTrue(off.HasErrorAt(TerminalEnd.Lower));
            StringAssert.Contains("lower terminal's entry is off the map", FindIssue(off, "anchor-off-map").Message);

            // Upper terminal near the east edge with the exit on that side (line runs north: up side = east).
            var exitOff = LiftPlacementCheck.Check(P(1991, 500), P(1991, 900), q);
            Assert.IsTrue(exitOff.Has("anchor-off-map"));
            StringAssert.Contains("upper terminal's exit", FindIssue(exitOff, "anchor-off-map").Message);

            // A 20° ramp is not steep; with a lower warning threshold it is.
            var ok = LiftPlacementCheck.Check(P(1000, 500), P(1000, 900), q);
            Assert.IsFalse(ok.Has("steep-exit"));
            var strict = LiftPlacementCheck.Check(P(1000, 500), P(1000, 900), q, settings: new LiftPlacementSettings { Stations = new LiftStationSettings { SteepExitWarningDegrees = 15 } });
            Assert.IsTrue(strict.Has("steep-exit"));
            Assert.AreEqual(LiftIssueSeverity.Warning, FindIssue(strict, "steep-exit").Severity);
        }

        [Test]
        public void DefaultSeed_StarterLift_StationsAndAnchors()
        {
            var q = new TerrainQuery(Mountain.Field);
            var r = LiftPlacementCheck.Check(Starter.LiftBottom, Starter.LiftTop, q, Starter.ToMask(), Starter);
            AssertOriented(r, q, "starter");
            Assert.IsFalse(r.HasErrors);
            Assert.AreEqual(0, AngleDiff(0, r.LowerStation.Value.FacingDegrees), 1e-6, "the starter lift runs due north");
            Assert.AreEqual(0, AngleDiff(180, r.UpperStation.Value.FacingDegrees), 1e-6);
            Assert.Less(r.LowerStation.Value.FacingDegrees, 360, "bearings stay in 0–360");
            var entry = r.LowerStation.Value.Find(StationAnchorKind.Entry).Value;
            Assert.IsTrue(Starter.Base.Pad.Contains(entry.Point), "the queue starts on the base pad");
            Assert.IsTrue(r.Has("steep-exit"), "the starter top site sits on a 36–38° slope (grading comes later)");
        }

        static double AngleDiff(double a, double b)
        {
            double d = (a - b) % 360;
            if (d < 0) d += 360;
            return Math.Min(d, 360 - d);
        }

        static double DistanceToSegment(MapPoint p, MapPoint a, MapPoint b)
        {
            double de = b.East - a.East, dn = b.North - a.North;
            double len2 = de * de + dn * dn;
            double t = len2 > 0 ? Math.Max(0, Math.Min(1, ((p.East - a.East) * de + (p.North - a.North) * dn) / len2)) : 0;
            double x = a.East + de * t - p.East, y = a.North + dn * t - p.North;
            return Math.Sqrt(x * x + y * y);
        }

        static LiftIssue FindIssue(LiftPlacementReport r, string code)
        {
            foreach (var i in r.Issues) if (i.Code == code) return i;
            Assert.Fail("no issue " + code);
            return default;
        }
    }
}

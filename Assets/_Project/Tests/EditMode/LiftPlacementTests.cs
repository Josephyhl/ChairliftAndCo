using System;
using System.Linq;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 4.1, Core: the proposal, terminal footprints, preliminary metrics and placement checks.</summary>
    public class LiftPlacementTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static readonly double Tan20 = Math.Tan(20 * Math.PI / 180);
        static TerrainQuery _ramp;
        static GeneratedMountain _mountain;
        static StarterSites _starter;
        static TerrainQuery _real;

        /// <summary>Height rises 20° northward: north n is n·tan20 m high.</summary>
        static TerrainQuery Ramp
        {
            get
            {
                if (_ramp != null) return _ramp;
                var field = new HeightField(Frame, 0f);
                int n = Frame.SamplesPerSide;
                for (int row = 0; row < n; row++)
                for (int col = 0; col < n; col++)
                    field[new GridCoord(col, row)] = (float)(row * Frame.SampleSpacingMeters * Tan20);
                return _ramp = new TerrainQuery(field);
            }
        }

        static GeneratedMountain Mountain => _mountain ??= MountainGenerator.Generate(Frame, new MountainSettings());
        static StarterSites Starter => _starter ??= StarterSites.Plan(Mountain);
        static TerrainQuery Real => _real ??= new TerrainQuery(Mountain.Field);

        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static LiftPlacementReport OnRamp(MapPoint? lower, MapPoint? upper, TrailNetwork trails = null) => LiftPlacementCheck.Check(lower, upper, Ramp, null, null, trails);

        // ---- Metrics ----

        [Test]
        public void Alignment_400By300_Gives500AndAbout36_87Degrees()
        {
            var a = LiftAlignment.Between(P(500, 500), 1000, P(740, 820), 1300); // 240² + 320² = 400²
            Assert.AreEqual(400, a.HorizontalMeters, 1e-9);
            Assert.AreEqual(300, a.RiseMeters, 1e-9);
            Assert.AreEqual(500, a.InclinedMeters, 1e-9);
            Assert.AreEqual(36.8699, a.InclinationDegrees, 1e-4);
            Assert.AreEqual(0.6, a.DirectionEast, 1e-12);
            Assert.AreEqual(0.8, a.DirectionNorth, 1e-12);
            Assert.AreEqual(Math.Atan2(0.6, 0.8) * 180 / Math.PI, a.BearingDegrees, 1e-9);
        }

        [Test]
        public void Alignment_HandlesDegenerateAndReversedInputs_WithoutNaN()
        {
            var same = LiftAlignment.Between(P(500, 500), 800, P(500, 500), 800);
            Assert.AreEqual(0, same.HorizontalMeters);
            Assert.AreEqual(0, same.InclinedMeters);
            Assert.AreEqual(0, same.InclinationDegrees);
            Assert.IsTrue(same.IsDegenerate);
            Assert.AreEqual(1, same.DirectionNorth, "degenerate lines point north");
            var vertical = LiftAlignment.Between(P(500, 500), 800, P(500, 500), 850);
            Assert.AreEqual(90, vertical.InclinationDegrees, 1e-9);
            Assert.AreEqual(50, vertical.InclinedMeters, 1e-9);
            var reversed = LiftAlignment.Between(P(500, 500), 900, P(500, 900), 600);
            Assert.AreEqual(-300, reversed.RiseMeters, 1e-9);
            Assert.AreEqual(-36.8699, reversed.InclinationDegrees, 1e-4);
            Assert.Throws<ArgumentOutOfRangeException>(() => LiftAlignment.Between(P(0, 0), double.NaN, P(1, 1), 0));
        }

        // ---- Proposal ----

        [Test]
        public void Proposal_PlacesLowerThenUpper_UndoesInReverse_AndRefusesOffMap()
        {
            var p = new LiftProposal(Frame);
            Assert.AreEqual(TerminalEnd.Lower, p.Next);
            Assert.IsFalse(p.Place(P(-5, 100)), "off the map");
            Assert.IsTrue(p.IsEmpty);
            Assert.IsTrue(p.Place(P(500, 400)));
            Assert.AreEqual(TerminalEnd.Upper, p.Next);
            Assert.IsTrue(p.Place(P(500, 800)));
            Assert.IsTrue(p.IsComplete);
            Assert.IsNull(p.Next);
            int v = p.Version;
            Assert.IsFalse(p.Place(P(600, 900)), "a complete proposal takes no third terminal");
            Assert.AreEqual(v, p.Version);
            Assert.IsTrue(p.Move(TerminalEnd.Lower, P(510, 410)));
            Assert.AreEqual(P(510, 410), p.Lower);
            Assert.IsFalse(p.Move(TerminalEnd.Upper, P(2100, 10)));
            Assert.IsTrue(p.RemoveLast());
            Assert.IsFalse(p.HasUpper);
            Assert.IsTrue(p.HasLower, "undo removes only the most recent terminal");
            Assert.IsTrue(p.RemoveLast());
            Assert.IsFalse(p.RemoveLast());
            p.Place(P(1, 1));
            p.Clear();
            Assert.IsTrue(p.IsEmpty);
        }

        // ---- Footprints ----

        [Test]
        public void Footprint_FollowsTheLiftDirection()
        {
            var f = new TerminalFootprint(P(100, 100), 1, 0, 16, 12); // lift runs east
            Assert.IsTrue(f.Contains(P(105.9, 107.9)));
            Assert.IsFalse(f.Contains(P(106.1, 100)), "6 m along is the edge (12 m long)");
            Assert.IsFalse(f.Contains(P(100, 108.1)), "8 m across is the edge (16 m wide)");
            Assert.AreEqual(P(106, 100), f.Front);
            Assert.AreEqual(2.0, f.DistanceTo(P(108, 100)), 1e-9);
            var rotated = new TerminalFootprint(P(100, 100), 1, 1, 16, 12);
            Assert.IsTrue(rotated.Overlaps(f));
            Assert.IsFalse(f.Overlaps(new TerminalFootprint(P(112.01, 100), 1, 0, 16, 12)), "touching ends do not overlap");
            Assert.IsTrue(f.Overlaps(new TerminalFootprint(P(111.9, 100), 1, 0, 16, 12)));
            Assert.IsTrue(f.Overlaps(new MapRect(105, 90, 120, 92.5)));
            Assert.IsTrue(new TerminalFootprint(P(10, 10), 0, 1, 16, 12).InsideMap(Frame));
            Assert.IsFalse(new TerminalFootprint(P(7, 10), 0, 1, 16, 12).InsideMap(Frame), "8 m half width past the west edge");
        }

        // ---- Checks on a plain 20° ramp ----

        [Test]
        public void Check_ValidProposal_HasNoErrors_AndGivesTheMetrics()
        {
            var r = OnRamp(P(1000, 400), P(1000, 800));
            Assert.IsFalse(r.HasErrors, string.Join("; ", r.Issues));
            var a = r.Alignment.Value;
            Assert.AreEqual(400, a.HorizontalMeters, 1e-9);
            Assert.AreEqual(400 * Tan20, a.RiseMeters, 1e-3);
            Assert.AreEqual(20, a.InclinationDegrees, 1e-3);
            Assert.AreEqual(400 / Math.Cos(20 * Math.PI / 180), a.InclinedMeters, 1e-2);
            Assert.AreEqual(1, r.Lower.Value.DirectionNorth, 1e-12, "footprints face along the line");
            Assert.IsTrue(r.Has("uneven"), "a 12 m footprint on a 20° ramp varies by about 4.4 m");
        }

        [Test]
        public void Check_LowerOnly_UsesANorthFacingFootprint()
        {
            var r = OnRamp(P(1000, 400), null);
            Assert.IsNull(r.Alignment);
            Assert.IsTrue(r.Lower.HasValue);
            Assert.IsFalse(r.Upper.HasValue);
            Assert.AreEqual(1, r.Lower.Value.DirectionNorth, 1e-12);
            Assert.IsFalse(r.HasErrors);
        }

        [Test]
        public void Check_Reversed_IsAnError()
        {
            var r = OnRamp(P(1000, 800), P(1000, 400));
            Assert.IsTrue(r.Has("reversed"));
            Assert.IsTrue(r.HasErrors);
            StringAssert.Contains("lower than the lower one", r.FirstError.Value.Message);
        }

        [Test]
        public void Check_SameSpot_IsAnError()
        {
            var r = OnRamp(P(1000, 600), P(1000, 600));
            Assert.IsTrue(r.Has("same-spot"));
            Assert.IsFalse(double.IsNaN(r.Alignment.Value.InclinationDegrees));
        }

        [Test]
        public void Check_OverlappingFootprints_AreAnError()
        {
            var r = OnRamp(P(1000, 600), P(1003, 610));
            Assert.IsTrue(r.Has("overlap"));
            Assert.IsTrue(r.Has("too-close"));
        }

        [TestCase(99.0, true)]
        [TestCase(100.0, false)]
        [TestCase(150.0, false)]
        public void Check_MinimumSeparation(double meters, bool error)
        {
            var r = OnRamp(P(1000, 600), P(1000, 600 + meters));
            Assert.AreEqual(error, r.Has("too-close"), string.Join("; ", r.Issues));
            Assert.IsFalse(r.Has("overlap"));
        }

        [Test]
        public void Check_OffMapAndPartlyOffMapFootprints_AreErrors()
        {
            var off = OnRamp(P(-10, 400), P(1000, 800));
            Assert.IsTrue(off.Has("off-map"));
            Assert.IsTrue(off.HasErrorAt(TerminalEnd.Lower));
            Assert.IsFalse(off.HasErrorAt(TerminalEnd.Upper));
            var partly = OnRamp(P(1000, 400), P(1000, 1996)); // 6 m half length past the north edge
            Assert.IsTrue(partly.Has("edge"));
            Assert.IsTrue(partly.HasErrorAt(TerminalEnd.Upper));
            var west = OnRamp(P(4, 400), P(4, 800));
            Assert.IsTrue(west.HasErrorAt(TerminalEnd.Lower) && west.HasErrorAt(TerminalEnd.Upper), "8 m half width past the west edge");
        }

        [Test]
        public void Check_WarningsAreNotErrors()
        {
            var steep = LiftPlacementCheck.Check(P(1000, 400), P(1000, 800), Ramp, settings: new LiftPlacementSettings { SteepWarningDegrees = 15 });
            Assert.IsTrue(steep.Has("steep"));
            Assert.IsFalse(steep.HasErrors);
            var low = OnRamp(P(1000, 400), P(1150, 420)); // rises 20·tan20 ≈ 7.3 m
            Assert.IsTrue(low.Has("low-rise"));
            Assert.IsFalse(low.HasErrors);
        }

        // ---- Starter reservations (default seed) ----

        LiftPlacementReport OnMountain(MapPoint? lower, MapPoint? upper, TrailNetwork trails = null) =>
            LiftPlacementCheck.Check(lower, upper, Real, Starter.ToMask(), Starter, trails);

        [Test]
        public void Starter_TheReservedLowerAndTopSites_AcceptTheStarterLift()
        {
            var r = OnMountain(Starter.LiftBottom, Starter.LiftTop);
            Assert.IsFalse(r.HasErrors, string.Join("; ", r.Issues));
            Assert.IsTrue(r.UsesStarterLowerSite);
            Assert.IsTrue(r.UsesStarterUpperSite);
            Assert.IsFalse(r.Has("crosses-corridor"), "it follows its own lift line");
            Assert.AreEqual(600, r.Alignment.Value.HorizontalMeters, 1e-6);
            Assert.Greater(r.Alignment.Value.RiseMeters, 100);
            // The default footprints are the reservations themselves.
            var lower = r.Lower.Value;
            Assert.IsTrue(lower.Contains(new MapPoint(Starter.Base.LowerStation.MinEast + 0.01, Starter.Base.LowerStation.MinNorth + 0.01)));
            Assert.IsTrue(Starter.TopSite.Contains(r.Upper.Value.Corner(0)) && Starter.TopSite.Contains(r.Upper.Value.Corner(2)));
        }

        [Test]
        public void Starter_ReservationsRefuseTheWrongTerminal()
        {
            var r = OnMountain(new MapPoint(Starter.LiftBottom.East - 300, Starter.LiftBottom.North - 150), Starter.LiftBottom);
            Assert.IsTrue(r.Has("reserved"));
            Assert.IsTrue(r.HasErrorAt(TerminalEnd.Upper));
            var top = OnMountain(Starter.LiftTop, new MapPoint(Starter.LiftTop.East + 300, Starter.LiftTop.North));
            Assert.IsTrue(top.HasErrorAt(TerminalEnd.Lower), "the top site takes an upper terminal, not a lower");
        }

        [Test]
        public void Starter_LiftLineIsKeptClear_ButMayBeCrossed()
        {
            var mid = Starter.LiftBottom.North + 300;
            var block = OnMountain(new MapPoint(Starter.LiftBottom.East + 4, mid), new MapPoint(Starter.LiftBottom.East + 250, mid + 250));
            Assert.IsTrue(block.Has("blocks-corridor"));
            Assert.IsTrue(block.HasErrorAt(TerminalEnd.Lower));
            var cross = OnMountain(new MapPoint(Starter.LiftBottom.East - 150, mid - 150), new MapPoint(Starter.LiftBottom.East + 150, mid + 150));
            Assert.IsFalse(cross.Has("blocks-corridor"));
            Assert.IsTrue(cross.Has("crosses-corridor"), "crossing is a warning: clearance is checked later");
        }

        [Test]
        public void Starter_LowerTerminalKeepsOffTheLodge()
        {
            var r = OnMountain(Starter.Base.Lodge.Center, new MapPoint(Starter.Base.Lodge.Center.East, Starter.Base.Lodge.Center.North + 400));
            Assert.IsTrue(r.Has("lodge"));
            Assert.IsTrue(r.UsesStarterLowerSite, "on the base pad, but on the lodge");
        }

        // ---- Trails ----

        static TrailNetwork Trails(params MapPoint[][] lines)
        {
            var net = new TrailNetwork();
            foreach (var line in lines)
            {
                var path = new TrailPath();
                path.Rebuild(line, Frame);
                int id = net.TakeId();
                net.Add(new BuiltTrail(id, line, path.Points, 24, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, path.Points, 24, 0), 0, name: "Run " + id));
            }

            return net;
        }

        [Test]
        public void Trails_ThatStartOrEndAtATerminal_StayCompatible()
        {
            var net = Trails(
                new[] { P(1000, 806), P(1100, 700), P(1150, 560) },  // starts at the upper terminal
                new[] { P(900, 560), P(980, 460), P(1000, 404) });   // ends at the lower terminal
            var r = OnRamp(P(1000, 400), P(1000, 800), net);
            Assert.IsFalse(r.Has("trail"), string.Join("; ", r.Issues));
            Assert.AreEqual(2, r.TrailLinks.Count);
            var upper = r.TrailLinks.Single(l => l.Terminal == TerminalEnd.Upper);
            var lower = r.TrailLinks.Single(l => l.Terminal == TerminalEnd.Lower);
            Assert.IsTrue(upper.TrailStart, "Run 1 starts at the upper terminal");
            Assert.AreEqual(1, upper.TrailId);
            Assert.IsFalse(lower.TrailStart, "Run 2 ends at the lower terminal");
            Assert.AreEqual(2, lower.TrailId);
        }

        [Test]
        public void Trails_ATerminalOnTheMiddleOfATrail_IsAnError()
        {
            var net = Trails(new[] { P(850, 820), P(1000, 800), P(1150, 780) });
            var r = OnRamp(P(1000, 400), P(1000, 800), net);
            Assert.IsTrue(r.Has("trail"));
            Assert.IsTrue(r.HasErrorAt(TerminalEnd.Upper));
            StringAssert.Contains("would sit on Run 1", r.FirstError.Value.Message);
            Assert.AreEqual(0, r.TrailLinks.Count);
            Assert.AreEqual(1, net.Count, "checking changes nothing");
        }

        [Test]
        public void Trails_TheLineMayCrossATrail()
        {
            var net = Trails(new[] { P(850, 620), P(1000, 600), P(1150, 580) });
            var r = OnRamp(P(1000, 400), P(1000, 800), net);
            Assert.IsFalse(r.Has("trail"));
            Assert.IsFalse(r.HasErrors);
        }
    }
}

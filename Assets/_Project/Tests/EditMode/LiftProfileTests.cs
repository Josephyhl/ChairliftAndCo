using System;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 4.2 acceptance: sample line clearance — detect a ridge between valid endpoints.</summary>
    public class LiftProfileTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static readonly double Tan20 = Math.Tan(20 * Math.PI / 180);

        /// <summary>The ridge line found on the default seed: both terminals valid, a spur between them.</summary>
        internal static readonly MapPoint RidgeLower = new MapPoint(802, 806), RidgeUpper = new MapPoint(378, 1017);

        static GeneratedMountain _mountain;
        static StarterSites _starter;
        static GeneratedMountain Mountain => _mountain ??= MountainGenerator.Generate(Frame, new MountainSettings());
        static StarterSites Starter => _starter ??= StarterSites.Plan(Mountain);

        static MapPoint P(double e, double n) => new MapPoint(e, n);

        /// <summary>A 20° ramp rising north, plus extra height from <paramref name="extra"/>(east, north).</summary>
        static TerrainQuery Terrain(Func<double, double, double> extra = null)
        {
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            double s = Frame.SampleSpacingMeters;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)(row * s * Tan20 + (extra?.Invoke(col * s, row * s) ?? 0.0));
            return new TerrainQuery(field);
        }

        static Func<double, double, double> Bump(double e, double n, double height, double sigma) =>
            (x, y) => height * Math.Exp(-((x - e) * (x - e) + (y - n) * (y - n)) / (2 * sigma * sigma));

        // The test line runs north from (1000, 600) to (1000, 1000): 400 m, 20°.
        static readonly MapPoint Lower = P(1000, 600), Upper = P(1000, 1000);

        [Test]
        public void EvenSlope_IsClear_AtTheTerminalLineHeight()
        {
            var profile = LiftProfile.Sample(Lower, Upper, Terrain());
            Assert.IsTrue(profile.IsClear);
            Assert.AreEqual(400, profile.LengthMeters, 1e-9);
            Assert.AreEqual(0, profile.Samples[0].DistanceMeters);
            Assert.AreEqual(201, profile.Samples.Count, "every 2 m, both ends included");
            for (int i = 1; i < profile.Samples.Count; i++)
                Assert.LessOrEqual(profile.Samples[i].DistanceMeters - profile.Samples[i - 1].DistanceMeters, 2.0 + 1e-9);
            Assert.AreEqual(8.0, profile.LowestClearanceMeters, 0.01, "line 8 m above both terminals, parallel to the slope");
            Assert.AreEqual(600 * Tan20 + 8, profile.Samples[0].LineMeters, 1e-3);
            Assert.AreEqual(1000 * Tan20 + 8, profile.Samples[profile.Samples.Count - 1].LineMeters, 1e-3);
        }

        [Test]
        public void ConcaveValley_IsClear()
        {
            // A hollow 30 m deep in the middle of the line: the line only gets higher above the ground.
            var profile = LiftProfile.Sample(Lower, Upper, Terrain(Bump(1000, 800, -30, 60)));
            Assert.IsTrue(profile.IsClear);
            Assert.Greater(profile.LowestClearanceMeters, 7.9);
            Assert.Less(profile.LowestClearanceMeters, 8.5, "the ends are the lowest points");
        }

        [Test]
        public void RidgeBetweenValidEndpoints_IsDetected_AtItsCrest()
        {
            var query = Terrain(Bump(1000, 800, 40, 30));
            var report = LiftPlacementCheck.Check(Lower, Upper, query);
            Assert.IsFalse(report.HasErrors, "both endpoints are valid");
            var profile = report.Profile;
            Assert.IsNotNull(profile);
            Assert.AreEqual(1, profile.Problems.Count);
            var ridge = profile.Problems[0];
            Assert.IsTrue(ridge.GroundAboveLine);
            Assert.AreEqual(200, ridge.CrestMeters, 2.0, "crest at the bump");
            Assert.AreEqual(40 - 8, -ridge.LowestClearanceMeters, 0.5, "40 m bump, line 8 m above the slope");
            Assert.AreEqual(40, ridge.ShortfallMeters, 0.5, "the line needs to be 40 m higher there");
            Assert.Less(ridge.StartMeters, 200);
            Assert.Greater(ridge.EndMeters, 200);
            Assert.AreEqual(ridge.CrestMeters, profile.Tightest.DistanceMeters, 1e-9);
            Assert.AreEqual(1000, ridge.CrestPoint.East, 1e-9);
            Assert.AreEqual(800, ridge.CrestPoint.North, 2.0);

            Assert.IsTrue(report.Has("ridge"));
            var issue = FindIssue(report, "ridge");
            Assert.AreEqual(LiftIssueSeverity.Info, issue.Severity, "the towers (Step 4.3) carry the line over it, so it is context");
            StringAssert.Contains("32.", issue.Message);
            StringAssert.Contains("crest at 200 m", issue.Message);
        }

        [Test]
        public void LowKnoll_IsLowClearance_NotARidge()
        {
            var report = LiftPlacementCheck.Check(Lower, Upper, Terrain(Bump(1000, 800, 5, 30)));
            var p = report.Profile.Problems;
            Assert.AreEqual(1, p.Count);
            Assert.IsFalse(p[0].GroundAboveLine);
            Assert.AreEqual(3.0, p[0].LowestClearanceMeters, 0.3);
            Assert.IsTrue(report.Has("low-clearance"));
            Assert.IsFalse(report.Has("ridge"));
            StringAssert.Contains("needs 8.0 m", FindIssue(report, "low-clearance").Message);
        }

        [Test]
        public void TwoRidges_AreSeparate_InOrder_AndExtraOnesAreSummed()
        {
            Func<double, double, double> two = (x, y) => Bump(1000, 700, 30, 15)(x, y) + Bump(1000, 900, 20, 15)(x, y);
            var query = Terrain(two);
            var report = LiftPlacementCheck.Check(Lower, Upper, query);
            var p = report.Profile.Problems;
            Assert.AreEqual(2, p.Count);
            Assert.AreEqual(100, p[0].CrestMeters, 2.0);
            Assert.AreEqual(300, p[1].CrestMeters, 2.0);
            Assert.Less(p[0].EndMeters, p[1].StartMeters);

            var limited = LiftPlacementCheck.Check(Lower, Upper, query, settings: new LiftPlacementSettings { MaxClearanceIssues = 1 });
            Assert.AreEqual(1, CountCode(limited, "ridge"));
            Assert.IsTrue(limited.Has("clearance-more"));
            StringAssert.Contains("1 more stretch without clearance", FindIssue(limited, "clearance-more").Message);
        }

        [Test]
        public void NarrowSpike_BetweenSamples_IsStillCaught()
        {
            // One grid sample 30 m high on the line: the 2 m spacing still sees it.
            var field = new HeightField(Frame, 0f);
            field[new GridCoord(250, 200)] = 30f; // map (1000, 800)
            var profile = LiftProfile.Sample(P(1000, 600), P(1000, 1000), new TerrainQuery(field));
            Assert.AreEqual(1, profile.Problems.Count);
            Assert.AreEqual(200, profile.Problems[0].CrestMeters, 1e-6);
            Assert.AreEqual(-22, profile.Problems[0].LowestClearanceMeters, 1e-3);
        }

        [Test]
        public void RequiredClearance_EasesFromTheTerminals_WhenTheyDiffer()
        {
            var s = new LiftProfileSettings { TerminalLineHeightMeters = 5, TerminalClearanceMeters = 5, MinimumClearanceMeters = 8, ApproachMeters = 40 };
            Assert.AreEqual(5, s.RequiredAt(0, 400), 1e-9);
            Assert.AreEqual(6.5, s.RequiredAt(20, 400), 1e-9);
            Assert.AreEqual(8, s.RequiredAt(40, 400), 1e-9);
            Assert.AreEqual(8, s.RequiredAt(200, 400), 1e-9);
            Assert.AreEqual(6.5, s.RequiredAt(380, 400), 1e-9);
            Assert.AreEqual(5, s.RequiredAt(400, 400), 1e-9);

            // The line 5 m above the terminals on an even slope: short only away from the terminals, ends are fine.
            var profile = LiftProfile.Sample(Lower, Upper, Terrain(), s);
            Assert.AreEqual(1, profile.Problems.Count);
            Assert.Greater(profile.Problems[0].StartMeters, 0);
            Assert.Less(profile.Problems[0].EndMeters, 400);
            Assert.AreEqual(5.0, profile.Problems[0].LowestClearanceMeters, 0.01);
        }

        [Test]
        public void SideSlope_UsesTheHigherStrandsGround()
        {
            // Ground rising 20° to the east under a line running north: the right (east) strand is 2.5 m uphill.
            var q = Terrain((e, n) => (e - 1000) * Tan20 - n * Tan20);
            var profile = LiftProfile.Sample(Lower, Upper, q);
            double expected = 2.5 * Tan20;
            Assert.AreEqual(expected, profile.Samples[100].GroundMeters - profile.Samples[100].CenterGroundMeters, 0.01, "the right strand's ground is higher");
            Assert.AreEqual(8.0 - expected, profile.LowestClearanceMeters, 0.02, "clearance is measured from the higher strand");
            var centerOnly = LiftProfile.Sample(Lower, Upper, q, new LiftProfileSettings { GaugeMeters = 0 });
            Assert.AreEqual(8.0, centerOnly.LowestClearanceMeters, 0.02);
        }

        [Test]
        public void ProfileOnlyExists_ForTwoSeparateTerminalsOnTheMap()
        {
            var q = Terrain();
            Assert.IsNull(LiftPlacementCheck.Check(Lower, null, q).Profile);
            Assert.IsNull(LiftPlacementCheck.Check(Lower, Lower, q).Profile);
            Assert.IsNull(LiftPlacementCheck.Check(Lower, P(1000, 2100), q).Profile);
            Assert.IsNotNull(LiftPlacementCheck.Check(Upper, Lower, q).Profile, "a reversed line still gets a profile");
            Assert.Throws<ArgumentException>(() => LiftProfile.Sample(Lower, Lower, q));
            Assert.Throws<ArgumentOutOfRangeException>(() => LiftProfile.Sample(Lower, P(-5, 600), q));
            Assert.Throws<ArgumentOutOfRangeException>(() => LiftProfile.Sample(Lower, Upper, q, new LiftProfileSettings { SampleSpacingMeters = 0 }));
        }

        [Test]
        public void FinerSampling_FindsTheSameRidge()
        {
            var q = Terrain(Bump(1010, 790, 25, 20));
            var coarse = LiftProfile.Sample(Lower, Upper, q);
            var fine = LiftProfile.Sample(Lower, Upper, q, new LiftProfileSettings { SampleSpacingMeters = 0.5 });
            Assert.AreEqual(1, coarse.Problems.Count);
            Assert.AreEqual(1, fine.Problems.Count);
            Assert.AreEqual(fine.Problems[0].CrestMeters, coarse.Problems[0].CrestMeters, 2.0);
            Assert.AreEqual(fine.Problems[0].LowestClearanceMeters, coarse.Problems[0].LowestClearanceMeters, 0.2);
        }

        [Test]
        public void DefaultSeed_StarterLiftIsClear_AndASpurLineHasARidge()
        {
            var query = new TerrainQuery(Mountain.Field);
            var starter = LiftPlacementCheck.Check(Starter.LiftBottom, Starter.LiftTop, query, Starter.ToMask(), Starter);
            Assert.IsTrue(starter.Profile.IsClear, "the starter lift line is concave");
            Assert.IsFalse(starter.Has("ridge") || starter.Has("low-clearance"));

            var spur = LiftPlacementCheck.Check(RidgeLower, RidgeUpper, query, Starter.ToMask(), Starter);
            Assert.IsFalse(spur.HasErrors, "both terminals are valid");
            Assert.AreEqual(1, spur.Profile.Problems.Count);
            var ridge = spur.Profile.Problems[0];
            Assert.IsTrue(ridge.GroundAboveLine);
            Assert.Greater(-ridge.LowestClearanceMeters, 40, "a spur well above the straight line");
            Assert.Greater(ridge.CrestMeters, 100);
            Assert.Less(ridge.CrestMeters, spur.Profile.LengthMeters - 100);
            Assert.IsTrue(spur.Has("ridge"));
        }

        static LiftIssue FindIssue(LiftPlacementReport r, string code)
        {
            foreach (var i in r.Issues) if (i.Code == code) return i;
            Assert.Fail("no issue " + code);
            return default;
        }

        static int CountCode(LiftPlacementReport r, string code)
        {
            int n = 0;
            foreach (var i in r.Issues) if (i.Code == code) n++;
            return n;
        }
    }
}

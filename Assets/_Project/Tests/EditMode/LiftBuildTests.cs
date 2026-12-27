using System;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 4.9 acceptance: validate placement and quote construction — show the first blocking reason.</summary>
    public class LiftBuildTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        static TerrainQuery Ramp()
        {
            double tan = Math.Tan(20 * Math.PI / 180);
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)(row * Frame.SampleSpacingMeters * tan);
            return new TerrainQuery(field);
        }

        static readonly MapPoint Lower = new MapPoint(1000, 500), Upper = new MapPoint(1000, 1000);

        static BuiltLift Build(LiftPlacementReport report, int id)
        {
            var chairs = LiftChairSet.Place(report.Cable, LiftPreset.FixedQuad);
            var quote = LiftCost.Quote(report, chairs, 0).Value;
            var zone = ExclusionZone.Corridor(BuiltLift.ClearingName(id), ExclusionKind.Clearing, report.Lower.Value.Center, report.Upper.Value.Center, 16, 0);
            return new BuiltLift(id, LiftNetwork.DefaultName(id), report, chairs, LiftCapacity.For(chairs, report.LowerStation, report.UpperStation), quote, zone, 0);
        }

        [Test]
        public void Quote_PricesEveryPart_FromTheCheckedLine()
        {
            var report = LiftPlacementCheck.Check(Lower, Upper, Ramp());
            var costs = new LiftCostSettings();
            foreach (var preset in LiftPreset.All)
            {
                var chairs = LiftChairSet.Place(report.Cable, preset);
                var q = LiftCost.Quote(report, chairs, 25, costs).Value;
                bool cabins = preset.Carrier == LiftCarrier.Cabin;
                double factor = cabins ? 3.0 : preset.Detachable ? 2.0 : 1.0;
                Assert.AreEqual((long)(13_000 * factor), q.Terminals, preset.Name + ": terminals");
                double towers = 0;
                foreach (var t in report.Towers.Towers) towers += (1_000 + 60 * t.HeightMeters) * (cabins ? 1.25 : 1.0);
                Assert.AreEqual(Math.Round(towers, MidpointRounding.AwayFromZero), q.Towers, 1.0, "towers");
                Assert.AreEqual(report.Towers.Towers.Count, q.TowerCount);
                Assert.AreEqual(Math.Round(report.Cable.LengthMeters * 6, MidpointRounding.AwayFromZero), q.Rope, 1.0, "rope over the whole loop");
                Assert.AreEqual(chairs.Count * preset.Seats * (cabins ? 250 : preset.Detachable ? 150 : 100), q.Chairs, 1.0, "chairs by seat");
                Assert.AreEqual(25 * 40, q.Clearing);
                Assert.AreEqual(q.Terminals + q.Towers + q.Rope + q.Chairs + q.Clearing, q.Total);
                Assert.AreEqual(Math.Round(report.Cable.LengthMeters * 0.05 + chairs.Count * (cabins ? 2 : 1), MidpointRounding.AwayFromZero), q.DailyUpkeep, 1.0);
            }

            var express = LiftCost.Quote(report, LiftChairSet.Place(report.Cable, LiftPreset.ExpressQuad), 0).Value;
            var fixedQuad = LiftCost.Quote(report, LiftChairSet.Place(report.Cable, LiftPreset.FixedQuad), 0).Value;
            Assert.Greater(express.Total, fixedQuad.Total, "the express costs more for the same capacity");
            var six = LiftCost.Quote(report, LiftChairSet.Place(report.Cable, LiftPreset.ExpressSix), 0).Value;
            var gondola = LiftCost.Quote(report, LiftChairSet.Place(report.Cable, LiftPreset.Gondola), 0).Value;
            Assert.Greater(six.Total, express.Total, "six seats cost more than four");
            Assert.Greater(gondola.Total, six.Total, "the gondola is the dearest");

            // Nothing to price without a cable loop.
            Assert.IsNull(LiftCost.Quote(LiftPlacementCheck.Check(Lower, null, Ramp()), null, 0));
        }

        [Test]
        public void FirstBlocker_IsTheHighestRankedReason_NotTheFirstListed()
        {
            var q = Ramp();
            Assert.AreEqual("place-lower", LiftBuildCheck.FirstBlocker(false, false, null, null, null).Value.Code);
            Assert.AreEqual("place-upper", LiftBuildCheck.FirstBlocker(true, false, LiftPlacementCheck.Check(Lower, null, q), null, null).Value.Code);

            // Reversed and on protected land: the report lists the land first (terminals are checked before the
            // line), but the reversed line is what to fix first.
            var mask = new ExclusionMask();
            mask.Add(ExclusionZone.Rect("Nature reserve", ExclusionKind.Protected, MapRect.FromCenter(Lower, 30, 30), 0));
            var both = LiftPlacementCheck.Check(Upper, Lower, q, mask);
            Assert.IsTrue(both.Has("protected") && both.Has("reversed"), string.Join("; ", both.Issues));
            Assert.AreEqual("protected", both.FirstError.Value.Code, "listed first");
            var first = LiftBuildCheck.FirstBlocker(true, true, both, null, null).Value;
            Assert.AreEqual("reversed", first.Code, "ranked first");
            StringAssert.StartsWith("the upper terminal is ", first.Message);

            // At the map edge and reversed: the terminal itself first.
            var edge = LiftPlacementCheck.Check(new MapPoint(1000, 1995), new MapPoint(1000, 1500), q);
            Assert.IsTrue(edge.Has("edge") && edge.Has("reversed"));
            Assert.AreEqual("edge", LiftBuildCheck.FirstBlocker(true, true, edge, null, null).Value.Code);

            // A valid line: the price decides.
            var ok = LiftPlacementCheck.Check(Lower, Upper, q);
            Assert.IsFalse(ok.HasErrors);
            var quote = LiftCost.Quote(ok, LiftChairSet.Place(ok.Cable, LiftPreset.FixedQuad), 0);
            var poor = new Funds(1_000);
            var funds = LiftBuildCheck.FirstBlocker(true, true, ok, quote, poor).Value;
            Assert.AreEqual("funds", funds.Code);
            Assert.AreEqual("needs " + Funds.Format(quote.Value.Total) + ", have $1,000", funds.Message);
            Assert.IsNull(LiftBuildCheck.FirstBlocker(true, true, ok, quote, new Funds(1_000, unlimited: true)), "sandbox: buildable");
            Assert.IsNull(LiftBuildCheck.FirstBlocker(true, true, ok, quote, new Funds(quote.Value.Total)), "exactly affordable");

            // Every placement error ranks before the price.
            foreach (var code in new[] { "off-map", "edge", "same-spot", "reversed", "too-close", "overlap", "protected", "reserved", "lodge", "lot",
                         "blocks-corridor", "trail", "lift", "lift-line", "anchor-off-map", "towers-fail", "some-new-error" })
                Assert.Less(LiftBuildCheck.Rank(code), LiftBuildCheck.Rank("funds"), code);
            Assert.Less(LiftBuildCheck.Rank("reversed"), LiftBuildCheck.Rank("protected"));
            Assert.Less(LiftBuildCheck.Rank("protected"), LiftBuildCheck.Rank("towers-fail"));
        }

        [Test]
        public void BuiltLifts_BlockTerminalsOnThemOrUnderTheirLine_AndCrossingsWarn()
        {
            var q = Ramp();
            var lifts = new LiftNetwork();
            lifts.Add(Build(LiftPlacementCheck.Check(Lower, Upper, q), lifts.TakeId()));

            var same = LiftPlacementCheck.Check(Lower, Upper, q, lifts: lifts);
            Assert.IsTrue(same.Has("lift"));
            Assert.AreEqual("the lower terminal overlaps Lift 1's lower terminal", same.FirstError.Value.Message);

            var under = LiftPlacementCheck.Check(new MapPoint(1004, 700), new MapPoint(1200, 1100), q, lifts: lifts);
            Assert.IsTrue(under.Has("lift-line"), string.Join("; ", under.Issues));
            Assert.AreEqual(LiftIssueSeverity.Error, Find(under, "lift-line").Severity);

            var crossing = LiftPlacementCheck.Check(new MapPoint(900, 600), new MapPoint(1100, 900), q, lifts: lifts);
            Assert.IsFalse(crossing.HasErrors, string.Join("; ", crossing.Issues));
            Assert.IsTrue(crossing.Has("crosses-lift"));
            Assert.AreEqual(LiftIssueSeverity.Warning, Find(crossing, "crosses-lift").Severity);

            var beside = LiftPlacementCheck.Check(new MapPoint(1040, 500), new MapPoint(1040, 1000), q, lifts: lifts);
            Assert.IsFalse(beside.HasErrors, "a parallel lift 40 m away: " + string.Join("; ", beside.Issues));
            Assert.IsFalse(beside.Has("crosses-lift"));
        }

        static LiftIssue Find(LiftPlacementReport r, string code)
        {
            foreach (var i in r.Issues) if (i.Code == code) return i;
            throw new AssertionException("no " + code);
        }

        [Test]
        public void LiftNetwork_NeverReusesIds()
        {
            var q = Ramp();
            var lifts = new LiftNetwork();
            Assert.AreEqual(1, lifts.PeekId());
            lifts.Add(Build(LiftPlacementCheck.Check(Lower, Upper, q), lifts.TakeId()));
            lifts.Add(Build(LiftPlacementCheck.Check(new MapPoint(1100, 500), new MapPoint(1100, 1000), q), lifts.TakeId()));
            Assert.AreEqual("Lift 2", lifts.Find(2).Name);
            Assert.IsTrue(lifts.Remove(2));
            Assert.IsFalse(lifts.Remove(2));
            Assert.AreEqual(3, lifts.PeekId(), "a removed lift's id is not handed out again");
            Assert.Throws<ArgumentException>(() => lifts.Add(Build(LiftPlacementCheck.Check(Lower, Upper, q), 1)));
        }
    }
}

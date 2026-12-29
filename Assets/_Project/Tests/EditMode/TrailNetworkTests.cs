using System;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.9: cash, quotes, names, junctions, removal rules and protected station sites.</summary>
    public class TrailNetworkTests
    {
        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static BuiltTrail Trail(TrailNetwork net, string name, double width, params MapPoint[] line) =>
            Trail(net, name, width, null, null, line);

        static BuiltTrail Trail(TrailNetwork net, string name, double width, TrailEnd? start, TrailEnd? end, params MapPoint[] line)
        {
            int id = net.TakeId();
            var t = new BuiltTrail(id, line, line, width, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, line, width, 0), 0, name: name, start: start, end: end);
            net.Add(t);
            return t;
        }

        [Test]
        public void Funds_StartAtFiftyThousand_AndRefuseWhatTheyCannotPay()
        {
            var funds = new Funds();
            Assert.AreEqual(50_000, funds.Balance);
            int changes = 0;
            funds.Changed += _ => changes++;
            Assert.IsFalse(funds.TrySpend(50_001, "too much"));
            Assert.AreEqual(50_000, funds.Balance, "a refused purchase changes nothing");
            Assert.AreEqual(0, funds.Entries.Count);
            Assert.AreEqual(0, changes);

            Assert.IsTrue(funds.TrySpend(12_345, "Trail: Fox Run"));
            Assert.AreEqual(37_655, funds.Balance);
            Assert.AreEqual(12_345, funds.Spent);
            Assert.AreEqual(1, funds.Entries.Count);
            Assert.AreEqual("Trail: Fox Run", funds.Entries[0].Description);
            Assert.AreEqual(3_765_500, funds.Entries[0].BalanceAfterCents);
            Assert.AreEqual(1, changes);
            Assert.IsTrue(funds.TrySpend(37_655, "all of it"));
            Assert.AreEqual(0, funds.Balance);
            Assert.IsFalse(funds.CanAfford(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => funds.TrySpend(-1, "refund"));
            Assert.AreEqual("$50,000", Funds.Format(50_000));
            Assert.AreEqual("−$1,200", Funds.Format(-1_200));
        }

        [Test]
        public void Funds_Sandbox_NeverRefuses_ButStillRecords()
        {
            var funds = new Funds(0, unlimited: true);
            Assert.IsTrue(funds.TrySpend(1_000_000, "big trail"));
            Assert.AreEqual(-1_000_000, funds.Balance);
            Assert.AreEqual(1_000_000, funds.Spent);
            funds.Unlimited = false;
            Assert.IsFalse(funds.CanAfford(1));
        }

        [Test]
        public void Quote_IsBasePlusGradingPlusTrees_WithUpkeepByArea()
        {
            var q = TrailCost.Quote(500, 24, 64);
            Assert.AreEqual(12_000, q.AreaSquareMeters, 1e-9);
            Assert.AreEqual(1_000, q.BaseCost);
            Assert.AreEqual(7_200, q.Grading);
            Assert.AreEqual(2_560, q.Clearing);
            Assert.AreEqual(10_760, q.Total);
            Assert.AreEqual((96L, 144L), (q.DailyMaintenance, q.NightlyGrooming));

            var settings = new TrailCostSettings { BaseDollars = 0, GradingPerSquareMeter = 1, ClearingPerTree = 0, MaintenancePerSquareMeterPerDay = 0 };
            Assert.AreEqual(1_000, TrailCost.Quote(100, 10, 5, settings).Total);
            Assert.AreEqual(1_000, TrailCost.Quote(0, 24, 0).Total, "an empty trail still pays the base");
        }

        [TestCase("  Fox   Run ", "Fox Run")]
        [TestCase("猎狐道", "猎狐道")]
        [TestCase("Owl's\tGlen", "Owl's Glen")]
        public void Names_AreTrimmedAndCollapsed(string typed, string expected) => Assert.AreEqual(expected, TrailNames.Normalize(typed));

        [Test]
        public void Names_MustBeNonEmpty_Short_AndUnique()
        {
            var net = new TrailNetwork();
            Assert.AreEqual("the name is empty", net.NameProblem("   "));
            Assert.IsNotNull(net.NameProblem(new string('x', TrailNames.MaxLength + 1)));
            Assert.IsNull(net.NameProblem(new string('x', TrailNames.MaxLength)));
            var fox = Trail(net, "Fox Run", 20, P(100, 500), P(100, 400));
            StringAssert.Contains("already called Fox Run", net.NameProblem("fox  run"));
            Assert.IsNull(net.NameProblem("Fox Run", fox.Id), "a trail may keep its own name");
            Assert.Throws<ArgumentException>(() => Trail(net, "FOX RUN", 20, P(300, 500), P(300, 400)));
        }

        [Test]
        public void SuggestName_SkipsNamesInUse_ThenFallsBackToNumbers()
        {
            var net = new TrailNetwork();
            Assert.AreEqual(TrailNames.Suggestions[0], net.SuggestName());
            Trail(net, TrailNames.Suggestions[0], 20, P(100, 500), P(100, 400));
            Assert.AreEqual(TrailNames.Suggestions[1], net.SuggestName());
            for (int i = 1; i < TrailNames.Suggestions.Length; i++) Trail(net, TrailNames.Suggestions[i], 20, P(100 + 30 * i, 500), P(100 + 30 * i, 400));
            Assert.AreEqual(BuiltTrail.ClearingName(net.NextId), net.SuggestName());
        }

        [Test]
        public void Rename_ChangesOnlyTheName_AndRefusesDuplicates()
        {
            var net = new TrailNetwork();
            var a = Trail(net, "Fox Run", 20, P(100, 500), P(100, 400));
            var b = Trail(net, "Lookout", 20, P(200, 500), P(200, 400));
            int changes = 0;
            net.Changed += _ => changes++;
            Assert.IsNull(net.Rename(a.Id, "  Big   Fox "));
            Assert.AreEqual("Big Fox", a.Name);
            Assert.AreEqual("Trail 1", a.Clearing.Name, "the clearing keeps its id-based name");
            Assert.AreEqual(1, changes);
            StringAssert.Contains("already called Lookout", net.Rename(a.Id, "LOOKOUT"));
            Assert.AreEqual("Big Fox", a.Name);
            Assert.AreEqual("the name is empty", net.Rename(b.Id, ""));
            Assert.AreEqual("Lookout", b.Name);
            Assert.AreEqual(1, changes, "refused renames raise nothing");
            Assert.AreEqual("no such trail", net.Rename(99, "X"));
        }

        [Test]
        public void Junction_SnapsToTheNearestCenterline_OnlyOnATrailSurface()
        {
            var net = new TrailNetwork();
            var a = Trail(net, "Fox Run", 24, P(500, 800), P(500, 600), P(600, 500));
            Assert.IsTrue(net.TryFindJunction(P(508, 700), out var j), "8 m off a 24 m trail is on its surface");
            Assert.AreEqual(TrailEndKind.Trail, j.Kind);
            Assert.AreEqual(a.Id, j.TrailId);
            Assert.AreEqual(500, j.Point.East, 1e-9);
            Assert.AreEqual(700, j.Point.North, 1e-9);
            Assert.AreEqual(100, j.DistanceMeters, 1e-9);
            Assert.IsFalse(net.TryFindJunction(P(513, 700), out _), "13 m off is beyond its edge");
            Assert.IsTrue(net.TryFindJunction(P(550, 550), out j));
            Assert.AreEqual(200 + Math.Sqrt(2) * 50, j.DistanceMeters, 1e-9, "distance runs along the bend");
            Assert.AreSame(a, net.FindAt(P(495, 650)));
            Assert.IsNull(net.FindAt(P(400, 650)));
        }

        [Test]
        public void Junction_PicksTheNearerTrail_WhereSurfacesOverlap()
        {
            var net = new TrailNetwork();
            Trail(net, "West", 30, P(500, 800), P(500, 600));
            var east = Trail(net, "East", 30, P(520, 800), P(520, 600));
            Assert.IsTrue(net.TryFindJunction(P(512, 700), out var j));
            Assert.AreEqual(east.Id, j.TrailId);
        }

        [Test]
        public void Remove_IsRefused_WhileAnotherTrailJoinsIt()
        {
            var net = new TrailNetwork();
            var main = Trail(net, "Main", 24, P(500, 900), P(500, 500));
            var fork = Trail(net, "Fork", 20, TrailEnd.OnTrail(main.Id, 100, P(500, 800)), null, P(500, 800), P(600, 650));
            var merge = Trail(net, "Merge", 20, null, TrailEnd.OnTrail(main.Id, 300, P(500, 600)), P(400, 750), P(500, 600));
            Trail(net, "Crosser", 20, P(400, 700), P(600, 690)); // crosses Main: no connection

            CollectionAssert.AreEquivalent(new[] { fork, merge }, net.Dependents(main.Id));
            string blocker = net.RemovalBlocker(main.Id);
            StringAssert.Contains("Fork", blocker);
            StringAssert.Contains("Merge", blocker);
            Assert.IsFalse(net.Remove(main.Id));
            Assert.AreEqual(4, net.Count, "a refused removal changes nothing");

            Assert.IsTrue(net.Remove(fork.Id));
            Assert.IsTrue(net.Remove(merge.Id));
            Assert.IsNull(net.RemovalBlocker(main.Id));
            Assert.IsTrue(net.Remove(main.Id));
            Assert.AreEqual(1, net.Count);
            Assert.AreEqual("no such trail", net.RemovalBlocker(main.Id));
        }

        [Test]
        public void Add_RefusesAJunctionOnAMissingTrail()
        {
            var net = new TrailNetwork();
            var line = new[] { P(500, 800), P(500, 600) };
            var t = new BuiltTrail(net.TakeId(), line, line, 20, default, 0, name: "Orphan", start: TrailEnd.OnTrail(42, 0, line[0]));
            Assert.Throws<ArgumentException>(() => net.Add(t));
            Assert.AreEqual(0, net.Count);
        }

        [Test]
        public void ALiftTakenDown_LeavesTheTrailEndsAtItsStationsInTheOpen()
        {
            var net = new TrailNetwork();
            var run = Trail(net, "Run", 20, TrailEnd.AtLift(1, true, "Lift 1 top station", P(0, 100)), TrailEnd.AtLift(1, false, "Lift 1 bottom station", P(0, 0)), P(0, 100), P(0, 0));
            var link = Trail(net, "Link", 20, TrailEnd.AtLift(1, false, "Lift 1 bottom station", P(0, 0)), TrailEnd.AtLift(2, false, "Lift 2 bottom station", P(100, 0)), P(0, 0), P(100, 0));
            var fork = Trail(net, "Fork", 20, TrailEnd.OnTrail(run.Id, 50, P(0, 50)), TrailEnd.AtLift(2, false, "Lift 2 bottom station", P(100, 0)), P(0, 50), P(100, 0));
            int changes = 0;
            net.Changed += _ => changes++;
            net.LiftRemoved(3);
            Assert.AreEqual(0, changes, "no trail ends there");

            net.LiftRemoved(1);
            Assert.AreEqual(1, changes);
            foreach (var end in new[] { run.Start, run.End, link.Start }) Assert.AreEqual((TrailEndKind.Open, 0, (string)null), (end.Kind, end.LiftId, end.StationName));
            Assert.AreEqual((0.0, 100.0), (run.Start.Point.East, run.Start.Point.North), "where it is stays");
            Assert.AreEqual((2, "Lift 2 bottom station"), (link.End.LiftId, link.End.StationName), "the other lift still stands");
            Assert.AreEqual(run.Id, fork.Start.TrailId);
            Assert.IsTrue(link.IsConnector, "a connector is no run without its lift either");
            Assert.IsFalse(run.IsConnector || fork.IsConnector);
        }

        static ExclusionMask Stations() => new ExclusionMask(new[]
        {
            ExclusionZone.Rect("Base pad", ExclusionKind.Protected, new MapRect(450, 200, 550, 260), 12),
            ExclusionZone.Corridor("Starter lift line", ExclusionKind.Protected, P(500, 230), P(500, 830), 20, 6),
            ExclusionZone.Rect("Starter top station", ExclusionKind.Protected, MapRect.FromCenter(P(500, 830), 32, 28), 10),
            ExclusionZone.Rect("Old clearing", ExclusionKind.Clearing, new MapRect(100, 100, 200, 200), 0),
        });

        static MapPoint[] Line(params MapPoint[] corners)
        {
            // 4 m samples like a trail path.
            var points = new System.Collections.Generic.List<MapPoint> { corners[0] };
            for (int i = 1; i < corners.Length; i++)
            {
                var a = corners[i - 1];
                var b = corners[i];
                double len = Math.Sqrt((b.East - a.East) * (b.East - a.East) + (b.North - a.North) * (b.North - a.North));
                int steps = Math.Max(1, (int)Math.Ceiling(len / 4));
                for (int k = 1; k <= steps; k++) points.Add(P(a.East + (b.East - a.East) * k / steps, a.North + (b.North - a.North) * k / steps));
            }

            return points.ToArray();
        }

        [Test]
        public void Stations_MayBeLeftOrReached_ButNotPassedThrough()
        {
            var mask = Stations();
            var fromTop = TrailSiteCheck.Check(Line(P(500, 830), P(620, 700), P(560, 400)), mask);
            Assert.IsNull(fromTop.Blocker);
            Assert.AreEqual("Starter top station", fromTop.StartsAt);
            Assert.IsNull(fromTop.EndsAt);

            var toBase = TrailSiteCheck.Check(Line(P(620, 700), P(560, 400), P(500, 230)), mask);
            Assert.IsNull(toBase.Blocker);
            Assert.AreEqual("Base pad", toBase.EndsAt);

            var through = TrailSiteCheck.Check(Line(P(380, 300), P(500, 230), P(620, 150)), mask);
            Assert.AreEqual("runs through the Base pad", through.Blocker);

            var inside = TrailSiteCheck.Check(Line(P(460, 250), P(540, 210)), mask);
            Assert.AreEqual("lies inside the Base pad", inside.Blocker);
        }

        [Test]
        public void Stations_IgnoreLiftLinesAndClearings()
        {
            var report = TrailSiteCheck.Check(Line(P(400, 600), P(600, 500), P(150, 150), P(300, 90)), Stations());
            Assert.IsNull(report.Blocker, "crossing the lift line or an old clearing is allowed");
            Assert.IsNull(report.StartsAt);
            Assert.IsNull(report.EndsAt);
            Assert.IsNull(TrailSiteCheck.Check(Line(P(400, 600), P(600, 500)), null).Blocker);
        }
    }
}

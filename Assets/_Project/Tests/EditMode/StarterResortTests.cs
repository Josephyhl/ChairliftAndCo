using System;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Demo;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Demo;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 8.2: a new game starts with $50,000, a running double chair, three runs, the Base Lodge and the Base Lot, none of it
    /// charged; what the player builds is paid all at once or not built at all; sandbox builds without limit.
    /// </summary>
    public sealed class StarterResortTests
    {
        DemoResortFixture _resort;

        [TearDown]
        public void TearDown()
        {
            _resort?.Dispose();
            _resort = null;
        }

        [Test]
        public void ANewGame_InheritsAWorkingResort_FreeOfCharge()
        {
            _resort = new DemoResortFixture(guests: 100, timed: true, restaurants: true, layout: ResortLayout.Starter);
            Assert.AreEqual(Funds.DefaultStartingCash, _resort.Funds.Balance);
            Assert.AreEqual(0, _resort.Funds.Ledger.Entries.Count, "what comes with the resort is not in the books");

            var lift = _resort.Lifts.Lifts.Lifts.Single();
            Assert.AreEqual(LiftPreset.Double, lift.Preset);
            Assert.AreEqual(LiftState.Open, lift.Operation.State);
            Assert.IsTrue(lift.Report.UsesStarterLowerSite && lift.Report.UsesStarterUpperSite, "on its reserved line");
            CollectionAssert.AreEqual(new[] { "First Tracks", "Birch Run", "Pine Hollow" }, _resort.Trails.Network.Trails.Select(t => t.Name));
            CollectionAssert.AreEqual(new[] { DifficultyLevel.Green, DifficultyLevel.Blue, DifficultyLevel.Blue }, _resort.Trails.Network.Trails.Select(t => t.Difficulty.Level));
            foreach (var t in _resort.Trails.Network.Trails)
                Assert.IsTrue(t.Start.Kind == TrailEndKind.Lift && t.Start.IsUpperStation && t.End.Kind == TrailEndKind.Lift && !t.End.IsUpperStation, t.Name + " runs from the lift's top to its bottom");

            var plan = _resort.Facilities.Plan;
            CollectionAssert.AreEqual(new[] { StarterFacilities.LodgeName, StarterFacilities.LotName }, plan.Sites.Select(s => s.Name));
            Assert.IsTrue(plan.Sites.All(s => s.Starter));

            // Every skill finds a way down it can ski, beginners included.
            foreach (GuestSkill skill in Enum.GetValues(typeof(GuestSkill)))
            {
                var guest = _resort.Guests.Roster.Guests.First(g => g.Skill == skill);
                Assert.IsTrue(_resort.Traffic.OptionsFromTop(lift.Id).Any(o => RunChooser.Rejection(guest, o) == null), skill + " can ski down");
            }

            // The first two hours: guests park, buy tickets, rent and ride, and the resort earns its first money.
            for (int k = 0; k < 24; k++) _resort.Traffic.AdvanceTicks(3000);
            Assert.Greater(_resort.Traffic.CompletedRuns, 20);
            Assert.Greater(_resort.Traffic.TicketWindows.PaidVisits, 10);
            Assert.Greater(_resort.Funds.Received, 1_000);
            Assert.IsNull(_resort.Funds.Ledger.Check());
            Assert.AreEqual(0, _resort.Funds.Entries.Count(e => LedgerCategories.Section(e.Category) == LedgerSection.Capital), "still nothing built");
        }

        [Test]
        public void ConstructionIsPaidInFull_OrNothingChanges()
        {
            _resort = new DemoResortFixture(guests: 0, layout: ResortLayout.Starter, funds: new Funds(30_000));
            var facilities = _resort.Facilities;
            facilities.Activate();
            facilities.Step(default);

            // A restaurant ($60,000) is out of reach: no building, no cash, no entry.
            facilities.Draft.SetKind(FacilityKind.Restaurant);
            var before = Snapshot();
            Assert.IsNull(facilities.TryPlace(FreeSpot(FacilityKind.Restaurant)));
            StringAssert.Contains("needs $60,000, have $30,000", facilities.LastMessage);
            Assert.AreEqual(before, Snapshot());

            // A ticket office ($15,000) is not: built and paid together, once.
            facilities.Draft.SetKind(FacilityKind.TicketOffice);
            var site = facilities.TryPlace(FreeSpot(FacilityKind.TicketOffice));
            Assert.IsNotNull(site, facilities.LastMessage);
            Assert.AreEqual(15_000, _resort.Funds.Balance);
            var entry = _resort.Funds.Entries.Single();
            Assert.AreEqual((LedgerCategory.Construction, site.Name, 1_500_000L), (entry.Category, entry.Source.Name, entry.Cents));

            // Its lift and trail tools refuse the same way.
            var trails = _resort.Trails;
            trails.Activate();
            trails.Step(default);
            var street = DemoResortPlan.FindTrail("Easy Street");
            trails.Draft.SetWidth(street.WidthMeters);
            foreach (var p in street.Points) trails.Draft.Add(p);
            _resort.Funds.TrySpend(14_000, "Other works");
            before = Snapshot();
            Assert.IsNull(trails.TryConfirm());
            StringAssert.Contains("needs $", trails.LastConfirmMessage);
            Assert.AreEqual(before, Snapshot());
            trails.Deactivate();
            var lifts = _resort.Lifts;
            lifts.Activate();
            lifts.Step(default);
            var school = DemoResortPlan.FindLift("Schoolhouse Double");
            lifts.Preset = school.Preset;
            lifts.Proposal.Place(school.Lower);
            lifts.Proposal.Place(school.Upper);
            Assert.IsNull(lifts.TryBuild());
            StringAssert.Contains("needs $", lifts.LastBuildMessage);
            Assert.AreEqual(before, Snapshot());

            // Sandbox: the same lift is built whatever it costs; the balance shows what it would have cost.
            _resort.Funds.Unlimited = true;
            var lift = lifts.TryBuild();
            Assert.IsNotNull(lift, lifts.LastBuildMessage);
            Assert.AreEqual(1_000 - lift.Quote.Total, _resort.Funds.Balance);
            Assert.IsNull(_resort.Funds.Ledger.Check());
        }

        /// <summary>The first place on a coarse grid around the base where the tool accepts the building.</summary>
        MapPoint FreeSpot(FacilityKind kind)
        {
            for (double north = 330; north <= 480; north += 10)
            for (double east = 1270; east <= 1460; east += 10)
            {
                var p = new MapPoint(east, north);
                if (!_resort.Facilities.Check(_resort.Facilities.Draft.At(p)).HasErrors) return p;
            }

            Assert.Fail("no room for a " + kind);
            return default;
        }

        (long cents, int entries, int sites, int trails, int lifts, int clearings, int trees) Snapshot()
        {
            var forest = _resort.View.GetComponent<Runtime.Vegetation.ForestView>();
            return (_resort.Funds.BalanceCents, _resort.Funds.Entries.Count, _resort.Facilities.Plan.Count, _resort.Trails.Network.Count, _resort.Lifts.Lifts.Count, forest.Clearings.Count, forest.Trees.Count);
        }

        [Test]
        public void AFailedConstruction_IsUndoneAndNotPaid()
        {
            var funds = new Funds(1_000);
            var world = new System.Collections.Generic.List<string>();
            var source = LedgerSource.Trail(1, "Fox Run");
            Assert.Throws<InvalidOperationException>(() => funds.TryInvest<string>(400, "Trail", LedgerCategory.Construction, source, "build:1", () =>
            {
                world.Add("trail");
                throw new InvalidOperationException("ground gave way");
            }, () => world.Clear()));
            Assert.IsEmpty(world);
            Assert.AreEqual((1_000L, 0), (funds.Balance, funds.Entries.Count));

            Assert.IsNull(funds.TryInvest<string>(400, "Trail", LedgerCategory.Construction, source, "build:1", () => null, () => world.Add("undone")));
            CollectionAssert.AreEqual(new[] { "undone" }, world);
            Assert.AreEqual(0, funds.Entries.Count);

            Assert.IsNull(funds.TryInvest(1_001, "Trail", LedgerCategory.Construction, source, "build:1", () => { world.Add("built"); return "x"; }), "too dear: never tried");
            Assert.AreEqual(1, world.Count);
            Assert.AreEqual("x", funds.TryInvest(1_000, "Trail", LedgerCategory.Construction, source, "build:1", () => "x"));
            Assert.IsNull(funds.TryInvest(0, "Trail", LedgerCategory.Construction, source, "build:1", () => "y"), "that one is built and paid");
            Assert.AreEqual((0L, 1), (funds.Balance, funds.Entries.Count));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Demo;
using ChairliftCo.Core.Economy;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The controlled comparisons of the M8 gate: the same resort, seed and days with one thing changed, over three seeds. They take
    /// minutes, so they run only when named ("ChairliftCo.Tests.EditMode.M8TicketPrice" and so on); each prints a table of
    /// <see cref="LabRow"/>s and checks the direction of the result, not its size.
    /// </summary>
    public abstract class M8Experiment
    {
        protected const int Days = 3;

        private protected static LabRow Run(string name, int seed, Action<EconomyLab> change = null, double visitors = 1.0, long cash = Funds.DefaultStartingCash, int days = Days)
        {
            using var lab = new EconomyLab(seed, visitors, cash);
            change?.Invoke(lab);
            var row = lab.Run(name, days);
            TestContext.WriteLine(row);
            return row;
        }
    }

    /// <summary>1: low, reference and high ticket prices.</summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M8TicketPrice : M8Experiment
    {
        [Test]
        public void ADearerTicket_BringsFewer_AndTheBestPriceIsInTheMiddle([Values(8, 21, 34)] int seed)
        {
            var low = Run("$45", seed, l => l.Business.SetTicketPrice(45));
            var middle = Run("$75", seed);
            var high = Run("$140", seed, l => l.Business.SetTicketPrice(140));
            Assert.Greater(low.Guests, middle.Guests);
            Assert.Greater(middle.Guests, high.Guests);
            Assert.Greater(middle.Profit, high.Profit);
            Assert.Greater(middle.Profit, low.Profit);
        }
    }

    /// <summary>
    /// 2: a small and a large restaurant beside the lodge, on ordinary and on crowded days, each preparing its usual meals. Which
    /// size pays in a larger resort is in <c>RestaurantFinanceTests.TheRightRestaurant_DependsOnTheSizeOfTheResort</c>.
    /// </summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M8RestaurantSize : M8Experiment
    {
        static void Resort(EconomyLab lab, int restaurant)
        {
            lab.Build(FacilityKind.RentalShop); // gear for everyone, so food is what differs
            var site = lab.Build(FacilityKind.Restaurant);
            lab.Enlarge(site, restaurant - 1);
        }

        [Test]
        public void AtThisSize_ARestaurantFeedsEveryone_ButTheLodgeEarnsMore([Values(8, 21, 34)] int seed)
        {
            var none = Run("lodge only, ordinary days", seed, l => l.Build(FacilityKind.RentalShop), cash: 300_000, days: 2);
            var small = Run("small, ordinary days", seed, l => Resort(l, 1), cash: 300_000, days: 2);
            var large = Run("large, ordinary days", seed, l => Resort(l, 3), cash: 300_000, days: 2);
            var noneCrowd = Run("lodge only, twice the visitors", seed, l => l.Build(FacilityKind.RentalShop), 2.0, 300_000, 2);
            var smallCrowd = Run("small, twice the visitors", seed, l => Resort(l, 1), 2.0, 300_000, 2);
            var largeCrowd = Run("large, twice the visitors", seed, l => Resort(l, 3), 2.0, 300_000, 2);
            Assert.Greater(small.Meals, none.Meals);
            Assert.Greater(smallCrowd.Meals, noneCrowd.Meals);
            Assert.Greater(largeCrowd.Meals, smallCrowd.Meals);
            Assert.Greater(largeCrowd.Satisfaction, noneCrowd.Satisfaction);
            Assert.Less(small.Profit, none.Profit, "the lodge has seats enough for these guests");
            Assert.Less(large.Profit, small.Profit);
        }
    }

    /// <summary>3: free, cheap and dear parking.</summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M8ParkingFee : M8Experiment
    {
        [Test]
        public void ASmallFee_BringsMoney_ALargeOneKeepsPeopleAway([Values(8, 21, 34)] int seed)
        {
            var free = Run("free", seed);
            var fair = Run("$6", seed, l => l.Business.SetParkingFee(6));
            var dear = Run("$30", seed, l => l.Business.SetParkingFee(30));
            Assert.AreEqual(0, free.Report.Of(LedgerCategory.Parking));
            Assert.Greater(fair.Report.Of(LedgerCategory.Parking), 0);
            Assert.Less(dear.Guests, fair.Guests);
            Assert.Less(dear.Profit, fair.Profit);
        }
    }

    /// <summary>4: quiet, ordinary and busy days.</summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M8VisitorDemand : M8Experiment
    {
        [Test]
        public void QuietDaysLose_BusyDaysEarn_UntilTheResortIsFull([Values(8, 21, 34)] int seed)
        {
            var quiet = Run("half the visitors", seed, visitors: 0.5);
            var ordinary = Run("ordinary", seed);
            var busy = Run("half as many again", seed, visitors: 1.5);
            Assert.Less(quiet.Profit, ordinary.Profit);
            Assert.Less(quiet.Guests, ordinary.Guests);
            Assert.Greater(busy.Guests, ordinary.Guests);
        }
    }

    /// <summary>5: the resort as it is, with a second area (a quad, two runs and the way there and back), and with a second chair beside the first.</summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M8LiftCapacity : M8Experiment
    {
        // All with a larger lodge, so that gear does not hold them back; busy days with a larger lot too.
        static LabRow With(string name, int seed, ResortPlan plan, double visitors, int days = Days)
        {
            using var lab = new EconomyLab(seed, visitors, 250_000);
            lab.Enlarge(lab.Site(FacilityKind.Lodge));
            if (visitors > 1.0) lab.Enlarge(lab.Site(FacilityKind.ParkingLot));
            if (plan != null) lab.Build(plan);
            Assert.AreEqual(plan == null ? 1 : 2, lab.Business.Forecast().Offer.Lifts);
            var row = lab.Run(name, days);
            TestContext.WriteLine(row);
            foreach (var lift in lab.Resort.Lifts.Lifts.Lifts) TestContext.WriteLine("  " + lift.Name + ": " + lift.Operation.TotalBoarded + " riders on the last day");
            Assert.IsTrue(lab.Resort.Lifts.Lifts.Lifts.All(l => l.Operation.TotalBoarded > 0), "guests use every lift");
            return row;
        }

        [Test]
        public void ASecondArea_BringsVisitors_AndMoreMoney([Values(8, 21, 34)] int seed)
        {
            var one = With("one double chair", seed, null, 1.0);
            var two = With("and a quad on the West Ridge", seed, EconomyLab.WestRidge, 1.0);
            Assert.Greater(two.Guests, one.Guests);
            Assert.Greater(two.Profit, one.Profit);
        }

        [Test]
        public void ASecondChairBesideTheFirst_BringsVisitors_AndMoreMoney([Values(8, 21, 34)] int seed)
        {
            var one = With("one double chair, busy days", seed, null, 1.5, 2);
            var two = With("and a quad beside it, busy days", seed, EconomyLab.SecondChair, 1.5, 2);
            Assert.Greater(two.Guests, one.Guests);
            Assert.Greater(two.Profit, one.Profit);
        }
    }

    /// <summary>What the weeks share: a table with a line for each day, and where the goal stands.</summary>
    public abstract class M8Week : M8Experiment
    {
        private protected static void Print(EconomyLab lab)
        {
            foreach (var d in lab.Business.Days)
                TestContext.WriteLine(new LabRow("day " + d.Day, lab.Resort.Guests.Seed, new List<BusinessDay> { d }, lab.Funds.Ledger));
            TestContext.WriteLine("goal met on day " + lab.Business.GoalMetOnDay + " · " + string.Join(" · ", lab.Business.Goal.Describe().Skip(1)));
        }
    }

    /// <summary>The week of the gate test on ordinary days.</summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M8WeekOfTheGate : M8Week
    {
        [Test]
        public void ItReconciles_AndEarnsAProfit([Values(8, 21, 34)] int seed) => M8GateTests.Week(seed, 1.0);
    }

    /// <summary>A week in which the player only opens the days.</summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M8WeekLeftAlone : M8Week
    {
        [Test]
        public void TheResortEarns_AndReachesTheGoal([Values(8, 21, 34)] int seed)
        {
            using var lab = new EconomyLab(seed);
            TestContext.WriteLine(lab.Run("left alone", 7));
            Print(lab);
            Assert.AreEqual(7, lab.Business.GoalMetOnDay);
        }
    }

    /// <summary>The same resort with a larger lodge, paid parking and a second area on credit.</summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M8WeekInvested : M8Week
    {
        [Test]
        public void TheResortEarnsMoreEachDay([Values(8, 21, 34)] int seed)
        {
            using var lab = new EconomyLab(seed);
            var business = lab.Business;
            lab.Enlarge(lab.Site(FacilityKind.Lodge)); // gear holds the starter resort back first
            business.SetParkingFee(6);
            lab.Run("a larger lodge", 1);
            while (lab.Funds.Balance + business.Bank.AvailableDollars < EconomyLab.WestRidgeDollars) lab.Run("saving", 1);
            business.Bank.Borrow(EconomyLab.WestRidgeDollars - lab.Funds.Balance);
            int opened = business.Day;
            lab.Build(EconomyLab.WestRidge);
            lab.Run("two areas", 7);
            TestContext.WriteLine("West Ridge opened on day " + opened);
            Print(lab);
            Assert.AreEqual(SolvencyState.Sound, business.Solvency.State);
            Assert.Greater(business.LastDay.Report.OperatingProfitCents, business.Days[0].Report.OperatingProfitCents);
        }
    }

    /// <summary>A resort overbuilt on credit with a dear ticket, and its way back; and the same days twice.</summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M8WeekOverbuilt : M8Week
    {
        /// <summary>All the credit there is, spent on buildings a small resort cannot fill, and a ticket nobody wants to pay.</summary>
        static List<FacilitySite> Overbuild(EconomyLab lab)
        {
            lab.Business.Bank.Borrow(75_000);
            var built = new[] { FacilityKind.Restaurant, FacilityKind.RentalShop, FacilityKind.TicketOffice }.Select(lab.Build).ToList();
            lab.Business.SetTicketPrice(200);
            return built;
        }

        static void RunUntil(EconomyLab lab, SolvencyState state, Action each = null)
        {
            for (int days = 0; lab.Business.Solvency.State != state && days < 60; days++)
            {
                each?.Invoke();
                if (lab.Business.Solvency.State != state) lab.Run("overbuilt", 1);
            }

            TestContext.WriteLine("day " + lab.Business.LastDay.Day + ": " + lab.Business.CashWarning());
            Assert.AreEqual(state, lab.Business.Solvency.State);
        }

        [Test]
        public void ItRunsOutOfCash_AndRecoversOnceItIsCutBack([Values(8, 21, 34)] int seed)
        {
            using var lab = new EconomyLab(seed, 0.5); // few visitors when it matters
            var business = lab.Business;
            var built = Overbuild(lab);
            RunUntil(lab, SolvencyState.Short);

            // The way back: a fair price, no buildings nobody needs, and ordinary days again.
            business.Modifiers = new DemandModifiers(1.0, 1.0);
            foreach (var site in built) Assert.IsTrue(lab.Resort.Facilities.Sell(site), lab.Resort.Facilities.LastMessage);
            business.SetTicketPrice(75);
            lab.Run("cut back", 3);
            Print(lab);
            Assert.AreEqual(SolvencyState.Sound, business.Solvency.State);
            Assert.Greater(business.LastDay.Report.OperatingProfitCents, 0);
        }

        [Test]
        public void AnOwnerWhoChangesNothing_SellsEverythingAndGoesBankrupt()
        {
            using var lab = new EconomyLab(8, 0.5); // a poor season
            var business = lab.Business;
            var tool = lab.Resort.Facilities;
            var built = Overbuild(lab);
            RunUntil(lab, SolvencyState.Bankrupt, () =>
            {
                while (business.Solvency.State == SolvencyState.MustSettle && lab.Funds.BalanceCents < 0)
                {
                    if (built.Count == 0) { business.OpenDay(); return; } // refused: nothing left to pay with
                    Assert.IsTrue(tool.Sell(built[0]), tool.LastMessage);
                    built.RemoveAt(0);
                }
            });
            Print(lab);
            Assert.IsFalse(business.OpenDay());
            lab.CheckBooks();
            business.EnterSandbox();
            Assert.IsTrue(business.OpenDay(), "and may go on without the goal");
        }

        [Test]
        public void TheSameDays_ComeOutTheSame_AndAnotherSeedDoesNot()
        {
            string Entries(int seed)
            {
                using var lab = new EconomyLab(seed);
                lab.Business.Bank.Borrow(10_000);
                lab.Run("a", 1);
                lab.Enlarge(lab.Site(FacilityKind.Lodge));
                lab.Business.SetTicketPrice(85);
                lab.Run("b", 2);
                return string.Join("\n", lab.Funds.Entries.Select(e => e.Key + " " + e.Cents + " " + e.Seconds.ToString("R")));
            }

            string first = Entries(8);
            Assert.AreEqual(first, Entries(8));
            Assert.AreNotEqual(first, Entries(21));
        }
    }

    /// <summary>The demo resort (five lifts, 21 runs) with the lodge and the lot the starter has: one day.</summary>
    [Explicit("Minutes long: run by name."), Timeout(1_800_000)]
    public sealed class M8DemoResortDay : M8Experiment
    {
        [Test]
        public void ItRunsAndReconciles()
        {
            using var demo = new DemoResortFixture(guests: 0, timed: true, restaurants: true);
            var business = demo.NewBusiness();
            var forecast = business.Forecast();
            TestContext.WriteLine("expected " + forecast.Expected + " · " + forecast.Offer.Lifts + " lifts, " + forecast.Offer.Runs + " runs");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var day = business.RunDay(6000);
            TestContext.WriteLine(new LabRow("demo resort", demo.Guests.Seed, new List<BusinessDay> { day }, demo.Funds.Ledger) + " · " + clock.Elapsed.TotalSeconds.ToString("0") + " s");
            Assert.IsNull(day.Report.Check());
            Assert.IsNull(demo.Funds.Ledger.Check());
        }
    }
}

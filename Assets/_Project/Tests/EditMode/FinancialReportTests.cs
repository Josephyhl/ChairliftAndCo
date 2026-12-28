using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 8.9: the reports are read from the ledger and agree with it. The figures of the first test are the worked day of the
    /// design document (M8). Whole simulated days are checked in <see cref="ResortBusinessTests"/>.
    /// </summary>
    public sealed class FinancialReportTests
    {
        static readonly LedgerSource Lodge = new LedgerSource(LedgerSourceKind.Facility, 1, "Base Lodge"), Lot = new LedgerSource(LedgerSourceKind.Facility, 2, "Parking Lot 1");

        /// <summary>Day 1: passes sold and a lift built. Day 2: the design document's worked day.</summary>
        static Ledger WorkedDay(long interestCents = 0)
        {
            var l = new Ledger(149_400_00);
            l.Post(LedgerCategory.PassSales, 600_00, LedgerSource.Passes, "passes");
            l.Post(LedgerCategory.Construction, 100_000_00, LedgerSource.Lift(1, "Lift 1"), "lift");
            l.StartDay(2);
            Assert.AreEqual(50_000_00, l.CashCents);
            for (int i = 0; i < 180; i++) l.Post(LedgerCategory.Tickets, 75_00, Lodge, "ticket");
            l.Post(LedgerCategory.PassRevenue, 600_00, LedgerSource.Passes, "a day of the passes");
            for (int i = 0; i < 120; i++) l.Post(LedgerCategory.Food, 20_00, Lodge, "meal");
            for (int i = 0; i < 30; i++) l.Post(LedgerCategory.Rentals, 40_00, Lodge, "set");
            l.Post(LedgerCategory.FoodPurchase, 840_00, Lodge, "food");
            l.Post(LedgerCategory.Ingredients, 840_00, Lodge, "food");
            l.Post(LedgerCategory.FacilityOperations, 6_000_00, Lodge, "lodge");
            l.Post(LedgerCategory.LiftEnergy, 1_200_00, LedgerSource.Lift(1, "Lift 1"), "power");
            l.Post(LedgerCategory.Grooming, 1_500_00, LedgerSource.Trail(1, "Trail 1"), "grooming");
            l.Post(LedgerCategory.Overhead, 1_000_00, LedgerSource.Resort, "overhead");
            l.Post(LedgerCategory.Depreciation, 500_00, LedgerSource.Lift(1, "Lift 1"), "wear");
            l.Post(LedgerCategory.Interest, interestCents, LedgerSource.Bank, "interest");
            Assert.IsNull(l.Check());
            return l;
        }

        [Test]
        public void TheDesignDocumentsDay_ComesOutToTheCent()
        {
            var ledger = WorkedDay();
            var r = FinancialReport.Of(ledger, 2, 2);
            Assert.AreEqual((17_700_00L, 11_040_00L, 6_660_00L), (r.RevenueCents, r.ExpenseCents, r.OperatingProfitCents));
            Assert.AreEqual((17_100_00L, 10_540_00L), (r.CashInCents, r.CashOutCents));
            Assert.AreEqual((50_000_00L, 56_560_00L, 6_560_00L), (r.OpeningCashCents, r.ClosingCashCents, r.NetCashCents));
            Assert.AreEqual(0, r.CapitalCents, "the lift was built the day before");
            Assert.IsNull(r.Check());

            var parts = r.Segments.ToDictionary(s => s.Name, s => s.ResultCents);
            Assert.AreEqual(13_500_00 + 600_00 - 1_200_00 - 1_500_00 - 500_00, parts[FinancialReport.SkiingName]);
            Assert.AreEqual(2_400_00 + 1_200_00 - 840_00 - 6_000_00, parts["Base Lodge"]);
            Assert.AreEqual(-1_000_00, parts[FinancialReport.OverheadName]);
            Assert.AreEqual(13_500_00, r.Segments.Single(s => s.Name == "Base Lodge").TicketCents, "shown beside the lodge, counted once");

            // Interest is below the operating profit and out of the cash.
            var withLoan = FinancialReport.Of(WorkedDay(25_00), 2, 2);
            Assert.AreEqual((6_660_00L, 6_635_00L, 56_535_00L), (withLoan.OperatingProfitCents, withLoan.NetResultCents, withLoan.ClosingCashCents));
            Assert.IsNull(withLoan.Check());
        }

        [Test]
        public void EveryCategory_IsInTheRows_AndProfitLeadsToCash()
        {
            // An amount of its own for each category on each day: whatever is left out or counted twice shows.
            var ledger = new Ledger(1_000_000_00);
            var random = new Random(8);
            var sources = new[] { Lodge, Lot, LedgerSource.Lift(1, "Lift 1"), LedgerSource.Trail(3, "Fox Run"), LedgerSource.Resort };
            for (int day = 1; day <= 12; day++)
            {
                if (day > 1) ledger.StartDay(day);
                if (day == 5) continue; // nothing at all
                foreach (LedgerCategory c in Enum.GetValues(typeof(LedgerCategory)))
                    ledger.Post(c, random.Next(1, 900_000), sources[random.Next(sources.Length)], c.ToString(), ledger.Today(c.ToString()));
            }

            Assert.IsNull(ledger.Check());
            var days = Enumerable.Range(1, 12).Select(d => FinancialReport.Of(ledger, d, d)).ToList();
            foreach (var r in days)
            {
                Assert.IsNull(r.Check(), "day " + r.FromDay);
                var profit = r.ProfitRows();
                long Total(string label) => profit.Single(row => row.Kind == ReportRowKind.Total && row.Label == label).Cents;
                Assert.AreEqual(Total("Total revenue") - Total("Total operating expenses"), Total("Operating profit"));
                if (r.FromDay != 5) Assert.AreEqual(profit.Where(row => row.Kind == ReportRowKind.Item).Sum(row => row.Cents), r.RevenueCents + r.ExpenseCents + r.InterestCents);
            }

            Assert.AreEqual((0L, days[3].ClosingCashCents, days[3].ClosingCashCents), (days[4].NetCashCents, days[4].OpeningCashCents, days[4].ClosingCashCents), "a day without postings");
            for (int i = 1; i < days.Count; i++) Assert.AreEqual(days[i - 1].ClosingCashCents, days[i].OpeningCashCents);

            // A longer stretch is its days added up.
            foreach (var (from, to) in new[] { (1, 12), (3, 9), (5, 5), (11, 12) })
            {
                var sum = FinancialReport.Of(ledger, from, to);
                var its = days.Where(r => r.FromDay >= from && r.FromDay <= to).ToList();
                Assert.IsNull(sum.Check());
                foreach (LedgerCategory c in Enum.GetValues(typeof(LedgerCategory))) Assert.AreEqual(its.Sum(r => r.Of(c)), sum.Of(c), c.ToString());
                Assert.AreEqual(its.Sum(r => r.NetCashCents), sum.NetCashCents);
                Assert.AreEqual((its[0].OpeningCashCents, its[its.Count - 1].ClosingCashCents), (sum.OpeningCashCents, sum.ClosingCashCents));
            }

            var all = FinancialReport.Of(ledger, 1, 12);
            Assert.AreEqual((ledger.CashCents, ledger.ProfitCents), (all.ClosingCashCents, all.NetResultCents));
            Assert.AreEqual((ledger.CashInCents, ledger.CashOutCents), (all.CashInCents, all.CashOutCents));
            Assert.Throws<ArgumentOutOfRangeException>(() => FinancialReport.Of(ledger, 0, 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => FinancialReport.Of(ledger, 4, 3));
        }

        [Test]
        public void ADayWithoutGuests_SaysWhatItCostAllTheSame()
        {
            var ledger = new Ledger(50_000_00);
            ledger.Post(LedgerCategory.FacilityOperations, 1_700_00, Lodge, "lodge");
            ledger.Post(LedgerCategory.Overhead, 2_500_00, LedgerSource.Resort, "overhead");
            var visitors = VisitorStats.Of(new GuestRoster(1), new List<GuestDeparture>(), id => null);
            var economy = new EconomySettings();
            var forecast = DemandModel.Forecast(new ResortOffer(0, 0, 0, 0), economy.ReferencePrices, 75.0, economy);
            var day = new BusinessDay(1, economy.ReferencePrices, forecast, visitors, 75.0, report: FinancialReport.Of(ledger, 1, 1));
            var lines = DayReview.Of(day);
            Assert.AreEqual("Day 1 lost $4,200: $0 earned, $4,200 spent on running the resort.", lines[0]);
            Assert.AreEqual("Nobody came in, and the fixed costs of $4,200 are owed all the same.", lines[1]);
            CollectionAssert.Contains(lines, "Base Lodge cost $1,700 and earned nothing of its own.");
            Assert.AreEqual((0L, 0), (DayReview.PerGuestCents(day), DayReview.BreakEvenGuests(day)));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 8.1: one ledger in integer cents; each event once; cash and profit told apart; services posted as they complete.</summary>
    public sealed class LedgerTests
    {
        static readonly LedgerSource Lodge = new LedgerSource(LedgerSourceKind.Facility, 1, "Base Lodge");

        [Test]
        public void AnEventIsPostedOnce_AndARetryChangesNothing()
        {
            var ledger = new Ledger(Money.Cents(1_000));
            Assert.IsTrue(ledger.Post(LedgerCategory.Tickets, 7_500, Lodge, "Ticket", ledger.Today("ticket:7"), 120.5));
            Assert.IsFalse(ledger.Post(LedgerCategory.Tickets, 7_500, Lodge, "Ticket", ledger.Today("ticket:7"), 121.0), "the same guest's ticket again");
            Assert.AreEqual(1, ledger.Entries.Count);
            Assert.AreEqual(1, ledger.DuplicatesRefused);
            Assert.AreEqual(107_500, ledger.CashCents);
            var e = ledger.Entries[0];
            Assert.AreEqual(("d1:ticket:7", 1, 120.5, LedgerCategory.Tickets, "Base Lodge", 7_500L, 107_500L), (e.Key, e.Day, e.Seconds, e.Category, e.Source.Name, e.Cents, e.BalanceAfterCents));

            ledger.StartDay(2);
            Assert.IsTrue(ledger.Post(LedgerCategory.Tickets, 7_500, Lodge, "Ticket", ledger.Today("ticket:7")), "guest 7 of the next day is another sale");
            Assert.AreEqual(2, ledger.Entries[1].Day);
            Assert.Throws<ArgumentOutOfRangeException>(() => ledger.StartDay(2), "days only go forward");
            Assert.Throws<ArgumentOutOfRangeException>(() => ledger.Post(LedgerCategory.Tickets, -1, Lodge, "x"));
            Assert.IsNull(ledger.Check());
        }

        [Test]
        public void EveryCategoryMovesCashAndProfitAsTheDesignSays()
        {
            // Category, cash, profit, held or owed.
            var expected = new Dictionary<LedgerCategory, (int cash, int profit)>
            {
                [LedgerCategory.Tickets] = (1, 1), [LedgerCategory.PassRevenue] = (0, 1), [LedgerCategory.Food] = (1, 1), [LedgerCategory.Rentals] = (1, 1), [LedgerCategory.Parking] = (1, 1),
                [LedgerCategory.Ingredients] = (0, -1), [LedgerCategory.FoodWaste] = (0, -1), [LedgerCategory.FacilityOperations] = (-1, -1), [LedgerCategory.RentalMaintenance] = (-1, -1),
                [LedgerCategory.LiftEnergy] = (-1, -1), [LedgerCategory.LiftMaintenance] = (-1, -1), [LedgerCategory.Grooming] = (-1, -1), [LedgerCategory.Snowmaking] = (-1, -1), [LedgerCategory.TrailMaintenance] = (-1, -1),
                [LedgerCategory.Overhead] = (-1, -1), [LedgerCategory.Depreciation] = (0, -1), [LedgerCategory.Interest] = (-1, -1), [LedgerCategory.Construction] = (-1, 0), [LedgerCategory.Upgrades] = (-1, 0),
                [LedgerCategory.PassSales] = (1, 0), [LedgerCategory.FoodPurchase] = (-1, 0), [LedgerCategory.LoanDrawn] = (1, 0), [LedgerCategory.LoanRepaid] = (-1, 0), [LedgerCategory.AssetSales] = (1, 0),
            };
            Assert.AreEqual(LedgerCategories.Count, expected.Count);
            foreach (LedgerCategory c in Enum.GetValues(typeof(LedgerCategory)))
            {
                var ledger = new Ledger(100_000);
                Assert.IsTrue(ledger.Post(c, 1_234, LedgerSource.Resort, c.ToString()));
                Assert.AreEqual(100_000 + 1_234 * expected[c].cash, ledger.CashCents, c + " cash");
                Assert.AreEqual(1_234 * expected[c].profit, ledger.ProfitCents, c + " profit");
                Assert.AreEqual(expected[c].cash != expected[c].profit, LedgerCategories.Account(c) != LedgerAccount.None, c + ": a difference is held or owed somewhere");
                Assert.AreEqual(LedgerCategories.Section(c) == LedgerSection.Revenue, expected[c].profit == 1, c + " section");
                Assert.IsNull(ledger.Check(), c.ToString());
            }
        }

        [Test]
        public void CashFlowAndProfitDiffer_ByWhatIsHeldAndOwed()
        {
            var ledger = new Ledger(Money.Cents(50_000));
            ledger.Post(LedgerCategory.LoanDrawn, 2_000_000, LedgerSource.Bank, "Loan");
            ledger.Post(LedgerCategory.Construction, 3_000_000, LedgerSource.Trail(4, "Fox Run"), "Trail");
            ledger.Post(LedgerCategory.PassSales, 45_000, LedgerSource.Passes, "Pass 1");
            ledger.Post(LedgerCategory.PassRevenue, 750, LedgerSource.Passes, "Day 1");
            ledger.Post(LedgerCategory.FoodPurchase, 42_000, Lodge, "60 meals");
            ledger.Post(LedgerCategory.Ingredients, 35_000, Lodge, "50 eaten");
            ledger.Post(LedgerCategory.FoodWaste, 7_000, Lodge, "10 wasted");
            ledger.Post(LedgerCategory.Depreciation, 1_000, LedgerSource.Trail(4, "Fox Run"), "Day 1");
            ledger.Post(LedgerCategory.LoanRepaid, 500_000, LedgerSource.Bank, "Repaid");
            ledger.Post(LedgerCategory.Interest, 5_000, LedgerSource.Bank, "Interest");
            Assert.AreEqual(5_000_000 + 2_000_000 - 3_000_000 + 45_000 - 42_000 - 500_000 - 5_000, ledger.CashCents);
            Assert.AreEqual(750 - 35_000 - 7_000 - 1_000 - 5_000, ledger.ProfitCents, "principal, construction and the pass sale are not profit");
            Assert.AreEqual((2_999_000L, 0L, 44_250L, 1_500_000L), (ledger.AssetsCents, ledger.FoodStockCents, ledger.DeferredPassCents, ledger.DebtCents));
            Assert.IsNull(ledger.Check());
        }

        [Test]
        public void AReversalIsLinkedAndMadeOnce()
        {
            var ledger = new Ledger(0);
            ledger.Post(LedgerCategory.Food, 2_000, Lodge, "meal", "meal");
            Assert.IsTrue(ledger.Reverse("meal", "never served"));
            Assert.IsFalse(ledger.Reverse("meal", "again"));
            Assert.IsFalse(ledger.Reverse("unknown", "x"));
            Assert.IsFalse(ledger.Reverse("reverse:meal", "a reversal stays"));
            Assert.AreEqual((2, 0L, 0L), (ledger.Entries.Count, ledger.CashCents, ledger.ProfitCents));
            Assert.AreEqual(1, ledger.Entries[1].Reverses);
            Assert.IsNull(ledger.Check());
        }

        [Test]
        public void FundsAreTheLedgersCash_AndRefusedSpendingLeavesNoTrace()
        {
            var funds = new Funds(100);
            Assert.IsFalse(funds.TrySpend(101, "too much"));
            Assert.AreEqual(0, funds.Ledger.Entries.Count);
            Assert.IsTrue(funds.TrySpend(60, "hut", LedgerCategory.Construction, Lodge, "build:1"));
            Assert.IsFalse(funds.TrySpend(10, "hut", LedgerCategory.Construction, Lodge, "build:1"), "that building is paid");
            Assert.AreEqual((40L, 60L, 0L, 4_000L), (funds.Balance, funds.Spent, funds.Received, funds.BalanceCents));
            Assert.Throws<ArgumentException>(() => funds.Receive(LedgerCategory.Construction, 1, Lodge, "x"), "building brings nothing in");
            Assert.Throws<ArgumentException>(() => funds.Charge(LedgerCategory.Food, 1, Lodge, "x"));
            Assert.Throws<ArgumentException>(() => funds.TrySpend(1, "x", LedgerCategory.Depreciation), "no cash moves");
            funds.Ledger.Post(LedgerCategory.Interest, 4_050, LedgerSource.Bank, "interest");
            Assert.AreEqual(-1, funds.Balance, "50 cents short shows as a dollar short");
            Assert.AreEqual("−$0.50", Money.Format(funds.BalanceCents));
            Assert.AreEqual("$1,234,567", Money.Format(123_456_700));
        }

        [Test]
        public void ServicesPostOnce_AndTheirListAgreesWithTheLedger()
        {
            var plan = new FacilityPlan();
            var site = plan.Place(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.Restaurant), new MapPoint(500, 500), 0.0));
            var funds = new Funds(0);
            var services = new List<CompletedService>
            {
                new CompletedService(ServiceKind.DayTicket, 3, site, 100.0, 75, 0.0),
                new CompletedService(ServiceKind.PassScan, 4, site, 101.0, 0, 0.0),
                new CompletedService(ServiceKind.Rental, 3, site, 220.0, 40, 0.0),
                new CompletedService(ServiceKind.Meal, 3, site, 9_000.5, 20, 0.0),
                new CompletedService(ServiceKind.Meal, 3, site, 15_000.0, 20, 0.0),
                new CompletedService(ServiceKind.RentalReturn, 3, site, 20_000.0, 0, 0.0),
            };
            foreach (var s in services) Assert.IsTrue(ServiceLedger.Post(funds, s));
            Assert.AreEqual(155, funds.Received, "a second meal is a second sale; a scan and a return are not");
            Assert.AreEqual(4, funds.Entries.Count);
            foreach (var s in services.Where(s => s.Dollars > 0)) Assert.IsFalse(ServiceLedger.Post(funds, s), "posted already");
            Assert.AreEqual(155, funds.Received);
            Assert.IsNull(ServiceLedger.Check(funds.Ledger, services));
            services.RemoveAt(3);
            StringAssert.Contains("4 sales in the ledger, 3 services", ServiceLedger.Check(funds.Ledger, services));
        }
    }
}

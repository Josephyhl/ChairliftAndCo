using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 8.10: loans the player draws and repays, cash below zero from the first warning to recovery or bankruptcy, and the
    /// seven-day goal. The same on a simulated resort: <see cref="ResortFinancingTests"/>.
    /// </summary>
    public sealed class FinancingTests
    {
        static readonly LedgerSource Lift = LedgerSource.Lift(1, "Lift 1");

        [Test]
        public void ALoan_MovesCash_NeverRevenueOrProfit_AndCostsInterestOnceADay()
        {
            var funds = new Funds(10_000);
            var bank = new Bank(funds);
            var ledger = funds.Ledger;
            Assert.AreEqual((75_000L, 75_000L, 0L), (bank.LimitDollars, bank.AvailableDollars, bank.DebtDollars));
            Assert.AreEqual(20_000, bank.Borrow(20_000));
            Assert.AreEqual((30_000L, 20_000L, 55_000L), (funds.Balance, bank.DebtDollars, bank.AvailableDollars));
            bank.CloseDay(100.0);
            bank.CloseDay(200.0);
            var r = FinancialReport.Of(ledger, 1, 1);
            Assert.AreEqual((0L, 0L, 60_00L, -60_00L), (r.RevenueCents, r.OperatingProfitCents, r.InterestCents, r.NetResultCents), "0.3 % of $20,000, once, below the operating profit");
            Assert.AreEqual(20_000_00 - 60_00, r.NetCashCents);
            Assert.IsNull(r.Check());

            // Building raises what the bank lends by half of what it is worth.
            Assert.IsTrue(funds.TrySpend(24_000, "Lift 1", LedgerCategory.Construction, Lift, "build:lift:1"));
            Assert.AreEqual((87_000L, 67_000L), (bank.LimitDollars, bank.AvailableDollars));
            Assert.AreEqual(67_000, bank.Borrow(1_000_000), "no more than the limit");
            Assert.AreEqual(0, bank.Borrow(5_000));

            // Repaid as far as there is cash and debt; the principal is no expense.
            long profit = ledger.ProfitCents;
            Assert.AreEqual(funds.Balance, bank.Repay(1_000_000));
            Assert.AreEqual(0, funds.Balance);
            Assert.AreEqual(0, bank.Repay(1), "nothing left to repay with");
            funds.Receive(LedgerCategory.Tickets, 90_000, LedgerSource.Resort, "takings");
            long owed = bank.DebtDollars;
            Assert.AreEqual(owed, bank.Repay(1_000_000), "no more than is owed");
            Assert.AreEqual((0L, 0L, profit + 90_000_00), (bank.DebtDollars, ledger.DebtCents, ledger.ProfitCents));
            ledger.StartDay(2);
            bank.CloseDay(0.0);
            Assert.AreEqual(0, ledger.Entries.Count(e => e.Day == 2), "no debt, no interest");
            Assert.AreEqual(0, ledger.DuplicatesRefused);
            Assert.IsNull(ledger.Check());
        }

        [Test]
        public void CashBelowZero_CostsMoreThanALoan_AndNothingInTheSandbox()
        {
            foreach (bool sandbox in new[] { false, true })
            {
                var funds = new Funds(1_000, sandbox);
                funds.Charge(LedgerCategory.Overhead, 3_000, LedgerSource.Resort, "overhead");
                new Bank(funds).CloseDay(0.0);
                Assert.AreEqual(sandbox ? 0 : 20_00, FinancialReport.Of(funds.Ledger, 1, 1).InterestCents, "1 % of $2,000");
                Assert.AreEqual(0, funds.Ledger.DebtCents, "nothing is borrowed by itself");
            }
        }

        [Test]
        public void ABuildingSold_BringsPartOfItsWorth_AndTheRestIsWrittenOff()
        {
            var economy = new EconomySettings { FacilityLifeDays = 10 };
            var funds = new Funds(100_000, false, economy);
            var ledger = funds.Ledger;
            var register = new AssetRegister();
            var shop = new LedgerSource(LedgerSourceKind.Facility, 7, "Rental shop 1");
            funds.TrySpend(35_000, "shop", LedgerCategory.Construction, shop, "build:facility:7");
            funds.TrySpend(20_000, "larger", LedgerCategory.Upgrades, shop, "upgrade:7:2");
            register.CloseDay(ledger, economy, s => true, 0.0);
            Assert.AreEqual(49_500_00, ledger.BookOf(shop));
            ledger.StartDay(2);
            long price = Bank.SaleDollars(ledger.BookOf(shop), economy.Financing);
            Assert.AreEqual(24_750, price);
            Assert.IsTrue(funds.Receive(LedgerCategory.AssetSales, price, shop, "sold", "sell:facility:7"));
            Assert.IsFalse(funds.Receive(LedgerCategory.AssetSales, price, shop, "sold", "sell:facility:7"), "sold once");
            Assert.AreEqual(5_500_00 * -1, ledger.ProfitCents, "a sale is no income");
            register.CloseDay(ledger, economy, s => false, 0.0);
            Assert.AreEqual((0L, 0L, 0), (ledger.BookOf(shop), ledger.AssetsCents, register.Count));
            var day = FinancialReport.Of(ledger, 2, 2);
            Assert.AreEqual((0L, 24_750_00L, 24_750_00L), (day.RevenueCents, day.Of(LedgerCategory.Depreciation), day.NetCashCents));
            Assert.IsNull(day.Check());
            Assert.IsNull(ledger.Check());
        }

        [Test]
        public void ShortOfCash_WarnsFirst_ThenHasToSettle_AndEndsOnlyWhenNothingIsLeft()
        {
            var s = new FinancingSettings();
            var solvency = new Solvency();
            Assert.AreEqual(SolvencyState.Sound, solvency.EndDay(0, 0, s));
            Assert.IsNull(solvency.Describe(0, 0, s));

            // One day below zero is a warning, even with nothing to borrow; the next day may open and earn it back.
            Assert.AreEqual(SolvencyState.Short, solvency.EndDay(-500_00, 0, s));
            StringAssert.StartsWith("$500 short, at 1 % interest a day. Bring cash above zero by the end of the next day", solvency.Describe(-500_00, 0, s));
            Assert.IsTrue(solvency.MayOpen(-500_00, 0));
            Assert.AreEqual(SolvencyState.Sound, solvency.EndDay(200_00, 0, s), "recovered by operating");
            Assert.AreEqual(0, solvency.DaysShort);

            // Twice in a row: nothing opens until it is paid, as long as it can be.
            solvency.EndDay(-500_00, 1_000, s);
            Assert.AreEqual(SolvencyState.MustSettle, solvency.EndDay(-900_00, 1_000, s));
            Assert.IsFalse(solvency.MayOpen(-900_00, 1_000));
            Assert.AreEqual(SolvencyState.MustSettle, solvency.State, "waiting for the player, not over");
            StringAssert.StartsWith("$900 of bills must be paid before the next day opens. Up to $1,000", solvency.Describe(-900_00, 1_000, s));
            Assert.IsTrue(solvency.MayOpen(100_00, 0), "borrowed in time");
            Assert.AreEqual(SolvencyState.Sound, solvency.State);

            // Short again the same evening with nothing left within reach: over, and it stays over.
            Assert.AreEqual(SolvencyState.Bankrupt, solvency.EndDay(-900_01, 900, s), "one cent too much");
            Assert.IsFalse(solvency.MayOpen(1_000_00, 0));
            Assert.AreEqual(SolvencyState.Bankrupt, solvency.EndDay(1_000_00, 0, s));
            StringAssert.StartsWith("Bankrupt: ", solvency.Describe(-900_01, 900, s));

            // What was within reach at closing can be gone at opening.
            var second = new Solvency();
            second.EndDay(-100_00, 200, s);
            second.EndDay(-100_00, 200, s);
            Assert.IsFalse(second.MayOpen(-100_00, 50));
            Assert.AreEqual(SolvencyState.Bankrupt, second.State);
        }

        [Test]
        public void WithinReach_IsCredit_OrSellingAndTheCreditLeftThen()
        {
            var funds = new Funds(200_000);
            var bank = new Bank(funds);
            funds.TrySpend(100_000, "shop", LedgerCategory.Construction, new LedgerSource(LedgerSourceKind.Facility, 7, "Shop"), "build:facility:7");
            Assert.AreEqual(125_000, bank.LimitDollars);
            Assert.AreEqual(125_000, bank.WithinReach(100_000_00), "sold: $50,000 and $75,000 of credit, the same");
            bank.Borrow(125_000);
            Assert.AreEqual(0, bank.WithinReach(0));
            Assert.AreEqual(50_000, bank.WithinReach(100_000_00), "with the credit used up a sale is what is left");
        }

        /// <summary>A finished day with <paramref name="guests"/> admitted guests of one satisfaction and one profit.</summary>
        static BusinessDay Day(int day, long profitCents, int guests, double satisfaction)
        {
            var ledger = new Ledger();
            if (day > 1) ledger.StartDay(day);
            if (profitCents >= 0) ledger.Post(LedgerCategory.Tickets, profitCents, LedgerSource.Resort, "takings");
            else ledger.Post(LedgerCategory.Overhead, -profitCents, LedgerSource.Resort, "costs");
            var roster = new GuestRoster(day);
            var gone = new List<GuestDeparture>();
            foreach (var g in guests > 0 ? roster.Generate(guests) : new List<Guest>())
            {
                g.Satisfaction.Add(SatisfactionDriver.Waits, satisfaction - g.Satisfaction.Score, 0.0, "test");
                gone.Add(new GuestDeparture(g, 0.0, DepartureKind.Left, "the day is over"));
            }

            var economy = new EconomySettings();
            return new BusinessDay(day, economy.ReferencePrices, DemandModel.Forecast(new ResortOffer(1, 1_500, 3, 2), economy.ReferencePrices, 75.0, economy),
                VisitorStats.Of(roster, gone, id => true), 75.0, report: FinancialReport.Of(ledger, day, day));
        }

        [Test]
        public void TheGoal_JudgesTheLastSevenDaysTogether_AndSaysWhatIsMissing()
        {
            var s = new GoalSettings();
            var days = new List<BusinessDay>();
            Assert.IsFalse(GoalStatus.Of(days, 90_000_00, 0, s).Met);
            for (int d = 1; d <= 6; d++) days.Add(Day(d, 1_000_00, 10, 80.0));
            Assert.IsFalse(GoalStatus.Of(days, 90_000_00, 0, s).Met, "six days are not seven");
            StringAssert.StartsWith("✗ 6 of 7 days", GoalStatus.Of(days, 90_000_00, 0, s).Describe()[1]);
            days.Add(Day(7, -5_999_00, 10, 80.0));
            var seven = GoalStatus.Of(days, 50_000_00, 0, s);
            Assert.IsTrue(seven.Met, "just a profit, just the cash");
            Assert.AreEqual((1, 7, 1_00L), (seven.FromDay, seven.Days, seven.ProfitCents));
            Assert.IsFalse(GoalStatus.Of(days, 49_999_99, 0, s).Met);
            Assert.IsFalse(GoalStatus.Of(days, 60_000_00, 20_000_00, s).Met, "borrowed cash does not count");
            StringAssert.Contains("$10,000 missing", GoalStatus.Of(days, 60_000_00, 20_000_00, s).Describe()[3]);

            // Satisfaction weighs guests, not days; the first day drops out as the eighth comes in.
            days.Add(Day(8, 500_00, 60, 72.0));
            var eighth = GoalStatus.Of(days, 90_000_00, 0, s);
            Assert.AreEqual((2, 7), (eighth.FromDay, eighth.Days));
            Assert.AreEqual((60 * 80.0 + 60 * 72.0) / 120, eighth.Satisfaction, 1e-9);
            Assert.AreEqual(-499_00, eighth.ProfitCents);
            Assert.IsFalse(eighth.Met);
            Assert.AreEqual((false, true, true), (eighth.ProfitMet, eighth.CashMet, eighth.SatisfactionMet));

            // Nobody at all: no satisfaction to speak of, so not met either.
            var empty = GoalStatus.Of(Enumerable.Range(1, 7).Select(d => Day(d, 1_00, 0, 0.0)).ToList(), 90_000_00, 0, s);
            Assert.IsFalse(empty.SatisfactionMet || empty.Met);
        }
    }
}

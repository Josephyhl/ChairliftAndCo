using System;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 8.10 on the starting resort: running out of cash with a closed lift, with a loan that only puts it off, and a resort
    /// that earns its way back.
    /// </summary>
    public sealed class ResortFinancingTests
    {
        DemoResortFixture _resort;

        [TearDown]
        public void TearDown()
        {
            _resort?.Dispose();
            _resort = null;
        }

        ResortBusiness Start(long cash, EconomySettings economy = null)
        {
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter, funds: new Funds(cash, false, economy));
            return _resort.NewBusiness();
        }

        [Test]
        public void AResortThatEarnsNothing_IsWarned_MustPay_AndGoesBankrupt_ButCanGoOnInTheSandbox()
        {
            var business = Start(8_000, new EconomySettings { OverheadDollars = 2_500, Financing = new FinancingSettings { CreditDollars = 10_000 } }); // bills of about $5,000 a day, so that each step comes on a day of its own
            var ledger = _resort.Funds.Ledger;
            _resort.Lifts.Lifts.Lifts.Single().Operation.Close();
            Assert.IsNull(business.CashWarning());

            var first = business.RunDay();
            Assert.AreEqual((0, SolvencyState.Sound), (first.Visitors.Visitors, business.Solvency.State));
            Assert.Less(first.Report.OperatingProfitCents, -4_000_00);
            StringAssert.StartsWith("Cash is less than the last day's bills", business.CashWarning());

            // Below zero: a warning, interest, and no next day by itself; the player may still open it.
            business.AutoContinue = true;
            Assert.IsTrue(business.OpenDay());
            while (business.Phase == DayPhase.Open)
            {
                _resort.Traffic.AdvanceTicks(3000);
                business.CloseDay();
            }

            Assert.AreEqual((3, SolvencyState.Short), (business.Day, business.Solvency.State));
            Assert.Less(ledger.CashCents, 0);
            Assert.Greater(business.LastDay.Report.InterestCents, 0);
            StringAssert.Contains(" short, at 1 % interest a day", business.CashWarning());
            Assert.AreEqual(0, ledger.DebtCents, "nothing is borrowed by itself");
            Assert.IsFalse(_resort.Facilities.TryUpgrade(_resort.Facilities.Plan.Sites.First()), "and nothing can be bought");

            // Again: the bills come first. A loan pays them.
            business.AutoContinue = false;
            business.RunDay();
            Assert.AreEqual(SolvencyState.MustSettle, business.Solvency.State);
            int entries = ledger.Entries.Count;
            Assert.IsFalse(business.OpenDay());
            Assert.Throws<InvalidOperationException>(() => business.RunDay());
            Assert.AreEqual(entries, ledger.Entries.Count, "a refused opening charges nothing");
            Assert.AreEqual(10_000, business.Bank.Borrow(20_000));
            StringAssert.StartsWith("Cash is less than the last day's bills", business.CashWarning());
            var fourth = business.RunDay();
            Assert.AreEqual(0, fourth.Report.RevenueCents, "a loan is no income");

            // Nothing left to borrow or sell.
            Assert.AreEqual(SolvencyState.Bankrupt, business.Solvency.State);
            Assert.IsTrue(business.Bankrupt);
            Assert.IsFalse(business.OpenDay());
            StringAssert.StartsWith("Bankrupt: ", business.CashWarning());
            Assert.IsNull(ledger.Check());
            foreach (var day in business.Days) Assert.IsNull(day.Report.Check());

            business.EnterSandbox();
            Assert.IsNull(business.CashWarning());
            Assert.AreEqual(5, business.RunDay().Day);
            Assert.IsFalse(business.GoalCounts);
            Assert.AreEqual(0, business.GoalMetOnDay);
        }

        [Test]
        public void AResortShortOfCash_EarnsItsWayBack()
        {
            var business = Start(2_000);
            var lift = _resort.Lifts.Lifts.Lifts.Single().Operation;
            lift.Close();
            business.RunDay();
            Assert.AreEqual(SolvencyState.Short, business.Solvency.State);
            lift.Open();
            var day = business.RunDay();
            TestContext.WriteLine(day + " · profit " + Money.Format(day.Report.OperatingProfitCents) + " · cash " + Money.Format(_resort.Funds.BalanceCents));
            Assert.AreEqual((SolvencyState.Sound, 0), (business.Solvency.State, business.Solvency.DaysShort));
            Assert.Greater(_resort.Funds.BalanceCents, 0);
            Assert.AreEqual((2, 0), (business.Goal.Days, business.GoalMetOnDay));
        }
    }
}

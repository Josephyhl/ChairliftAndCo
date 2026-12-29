using System;
using System.Linq;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Saves;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Steps 12.9 and 12.10: what a difficulty costs, one ledger for all resorts of a company, and that ledger saved to the cent.</summary>
    public sealed class CompanyFinanceTests
    {
        static readonly LedgerSource Lodge = new LedgerSource(LedgerSourceKind.Facility, 1, "Base Lodge");

        [Test]
        public void NormalIsTheApprovedEconomy_ToTheLastFigure()
        {
            string Figures(EconomySettings e) => string.Join(" ", e.Lifts.LowerTerminalDollars, e.Lifts.CrewPerHour, e.Trails.GradingPerSquareMeter, e.Facilities.Sum(f => f.BuildDollars + f.Levels.Sum(l => l.UpgradeDollars + l.FixedDollars + l.RunningDollars)),
                e.OverheadDollars, e.WageDollars, e.IngredientDollars, e.Snowmaking.CentsPerCubicMeter, e.Grooming.Kinds.Sum(k => k.Dollars + k.NightDollars), e.Region.Market.StartingDemand, e.Region.Market.MatureDemand,
                e.Passes.SalesPerDay, e.Financing.DailyInterest, e.Financing.OverdraftInterest, e.Financing.GraceDays, e.StartingCashDollars, e.Region.Season.FirstYear);
            Assert.AreEqual(Figures(new EconomySettings()), Figures(CompanyEconomy.Of(GameDifficulty.Normal, SandboxOptions.Default, 2026)));
            Assert.AreEqual(1999, CompanyEconomy.Of(GameDifficulty.Normal, SandboxOptions.Default, 1999).Region.Season.FirstYear);
        }

        [TestCase(GameDifficulty.Easy, 0.8, 0.8, 1.2)]
        [TestCase(GameDifficulty.Hard, 1.2, 1.15, 0.9)]
        public void ADifficultyScalesBuildingBillsAndGuests_AndNothingElse(GameDifficulty difficulty, double building, double bills, double guests)
        {
            EconomySettings normal = new EconomySettings(), e = CompanyEconomy.Of(difficulty, SandboxOptions.Default, 2026);
            e.Validate();
            Assert.AreEqual(normal.Lifts.LowerTerminalDollars * building, e.Lifts.LowerTerminalDollars, 1e-9);
            Assert.AreEqual(normal.Trails.GradingPerSquareMeter * building, e.Trails.GradingPerSquareMeter, 1e-9);
            Assert.AreEqual(normal.Facilities[0].BuildDollars * building, e.Facilities[0].BuildDollars, 0.5);
            Assert.AreEqual(normal.Snowmaking.Levels[0].DollarsPer100Meters * building, e.Snowmaking.Levels[0].DollarsPer100Meters, 0.5);
            Assert.AreEqual(normal.OverheadDollars * bills, e.OverheadDollars, 0.5);
            Assert.AreEqual(normal.Snowmaking.CentsPerCubicMeter * bills, e.Snowmaking.CentsPerCubicMeter, 1e-9);
            Assert.AreEqual(normal.Region.Market.StartingDemand * guests, e.Region.Market.StartingDemand, 1e-9);
            Assert.AreEqual(normal.Region.Market.MatureDemand * guests, e.Region.Market.MatureDemand, 1e-9);
            Assert.AreEqual(Math.Sign(1.0 - building), Math.Sign(normal.Financing.DailyInterest - e.Financing.DailyInterest), "easy borrows cheaper, hard dearer");

            Assert.AreEqual(normal.ReferencePrices.TicketDollars, e.ReferencePrices.TicketDollars);
            Assert.AreEqual(normal.Weather.ClosingSnowCm, e.Weather.ClosingSnowCm);
            Assert.IsNull(StateDiff.First(normal.Snow, e.Snow));
        }

        [Test]
        public void ASandboxBuildsForNothing_AndTakesItsOwnFigures()
        {
            var e = CompanyEconomy.Of(GameDifficulty.Sandbox, new SandboxOptions { OperatingCost = 0.5, Demand = SandboxOptions.MostDemand, StormsClose = false }, 2030);
            e.Validate();
            Assert.AreEqual(0.0, e.Lifts.LowerTerminalDollars + e.Trails.BaseDollars + e.Facilities.Sum(f => f.BuildDollars) + e.Grooming.Kinds.Sum(k => k.Dollars));
            Assert.AreEqual(3_000, e.OverheadDollars);
            Assert.AreEqual(750.0, e.Region.Market.StartingDemand);
            Assert.LessOrEqual(e.Region.Market.MatureDemand, e.Region.Market.DailyCap);
            Assert.AreEqual(double.MaxValue, e.Weather.ClosingSnowCm);
            Assert.Throws<ArgumentException>(() => CompanyEconomy.Of(GameDifficulty.Sandbox, new SandboxOptions { OperatingCost = 9.0, Demand = 1.0 }, 2026));
        }

        [Test]
        public void TwoResortsShareTheCash_AndEachKeepsItsOwnResult()
        {
            var funds = new Funds(100_000);
            var ledger = funds.Ledger;
            Assert.IsTrue(ledger.Post(LedgerCategory.Tickets, 7_500, Lodge, "Ticket", ledger.Today("ticket:7")));
            Assert.IsTrue(ledger.Post(LedgerCategory.Construction, 2_000_000, Lodge, "Built", "build:1"));
            Assert.AreEqual(500, new Bank(funds).Borrow(500));

            ledger.Resort = 2;
            Assert.IsNull(ledger.Find(ledger.Today("ticket:7")), "guest 7 here is somebody else");
            Assert.AreEqual(0, ledger.BookOf(Lodge), "and so is building 1");
            Assert.IsTrue(ledger.Post(LedgerCategory.Tickets, 9_000, Lodge, "Ticket", ledger.Today("ticket:7")));
            Assert.IsFalse(ledger.Post(LedgerCategory.Tickets, 9_000, Lodge, "Ticket", ledger.Today("ticket:7")));
            Assert.IsTrue(ledger.Post(LedgerCategory.Overhead, 1_000, LedgerSource.Resort, "Overhead", ledger.Today("overhead")));
            new Bank(funds).CloseDay(0.0);
            ledger.Resort = 1;
            int entries = ledger.Entries.Count;
            new Bank(funds).CloseDay(0.0);
            Assert.AreEqual(entries, ledger.Entries.Count, "the company's loan costs its interest once a day, however many resorts close");

            FinancialReport first = FinancialReport.Of(ledger, 1, 1, 1), second = FinancialReport.Of(ledger, 1, 1, 2), bank = FinancialReport.Of(ledger, 1, 1, 0), all = FinancialReport.Of(ledger, 1, 1);
            Assert.AreEqual((7_500L, 0L, 2_000_000L), (first.RevenueCents, first.ExpenseCents, first.CapitalCents));
            Assert.AreEqual((9_000L, 1_000L, 0L), (second.RevenueCents, second.ExpenseCents, second.CapitalCents));
            Assert.AreEqual(all.NetResultCents, first.NetResultCents + second.NetResultCents + bank.NetResultCents);
            Assert.AreEqual(all.NetCashCents, first.NetCashCents + second.NetCashCents + bank.NetCashCents);
            foreach (var report in new[] { first, second, bank, all }) Assert.IsNull(report.Check());
            Assert.AreEqual(ledger.CashCents, all.ClosingCashCents);
            Assert.IsNull(ledger.Check());
        }

        [Test]
        public void ASavedLedger_IsTheSameToTheCent_AndStillRefusesWhatWasPaid()
        {
            var ledger = new Ledger(Money.Cents(50_000));
            for (int day = 1; day <= 3; day++)
            {
                if (day > 1) ledger.StartDay(day);
                for (int guest = 1; guest <= 40; guest++) ledger.Post(LedgerCategory.Tickets, 7_500 + guest, Lodge, "Ticket: Base Lodge", ledger.Today("ticket:" + guest), guest * 1.1);
                ledger.Post(LedgerCategory.Construction, 123_456, Lodge, "Größer – 大", null);
                ledger.Resort = 2;
                ledger.Post(LedgerCategory.Overhead, 600_001, LedgerSource.Resort, "Overhead", ledger.Today("overhead"));
                ledger.Resort = 1;
            }

            Assert.IsTrue(ledger.Reverse("d2:ticket:5", "refund"));
            Assert.IsFalse(ledger.Post(LedgerCategory.Tickets, 1, Lodge, "again", "d2:ticket:6"));

            var state = StateFormat.Read<LedgerState>(StateFormat.Write(ledger.Capture().ToState()));
            var back = new Ledger();
            back.Posted += _ => Assert.Fail("nothing happens again when a game is loaded");
            back.Restore(state);
            Assert.IsNull(back.Check());
            Assert.IsNull(StateDiff.First(ledger.Capture().ToState(), back.Capture().ToState()));
            Assert.AreEqual((ledger.CashCents, ledger.ProfitCents, ledger.AssetsCents, ledger.BookOf(Lodge), ledger.CashInCents, ledger.CashOutCents), (back.CashCents, back.ProfitCents, back.AssetsCents, back.BookOf(Lodge), back.CashInCents, back.CashOutCents));
            for (int i = 0; i < ledger.Entries.Count; i++) Assert.AreEqual(ledger.Entries[i].ToString() + ledger.Entries[i].Key + ledger.Entries[i].BalanceAfterCents, back.Entries[i].ToString() + back.Entries[i].Key + back.Entries[i].BalanceAfterCents);

            Assert.Throws<InvalidOperationException>(() => back.Restore(state));
            state.Keys = state.Keys.Take(20).ToArray();
            Assert.Throws<ArgumentException>(() => new Ledger().Restore(state));
        }

        [Test]
        public void ALedgerThatCannotBe_IsRefused()
        {
            var ledger = new Ledger(0);
            ledger.Post(LedgerCategory.Tickets, 100, Lodge, "Ticket", "a");
            ledger.Post(LedgerCategory.Tickets, 100, Lodge, "Ticket", "b");
            void Refused(Action<LedgerState> change)
            {
                var state = ledger.Capture().ToState();
                change(state);
                Assert.Throws<ArgumentException>(() => new Ledger().Restore(state));
            }

            Refused(s => s.Keys[2] = (byte)'a');
            Refused(s => s.Days[1] = 9);
            Refused(s => s.Days[0] = 0);
            Refused(s => s.Cents[0] = 0);
            Refused(s => s.Categories[0] = 200);
            Refused(s => s.Resorts = new int[1]);
        }
    }
}

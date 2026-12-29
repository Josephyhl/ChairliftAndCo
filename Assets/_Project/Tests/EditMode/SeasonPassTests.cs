using System;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Seasons;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 8.4: a season pass is cash once and revenue a day at a time, to the last cent; what makes passes sell; how often
    /// holders come; and how a season ends.
    /// </summary>
    public sealed class SeasonPassTests
    {
        static readonly ResortOffer Starter = new ResortOffer(1, 1_200, 3, 2);

        static EconomySettings Economy(Action<SeasonPassSettings> change = null)
        {
            var economy = new EconomySettings();
            change?.Invoke(economy.Passes);
            return economy;
        }

        static PriceList Prices(long ticket = 75, long pass = 450) => new PriceList { TicketDollars = ticket, PassDollars = pass };

        static SeasonCalendar Days(int length) => new SeasonCalendar(SeasonSettings.OfLength(length));

        [TestCase(60)]
        [TestCase(126)]
        [TestCase(128)]
        public void APass_IsCashOnce_AndEarnedInEqualParts_ToTheLastCent(int length)
        {
            var economy = Economy();
            var passes = new SeasonPasses(economy.Passes, 11, Days(length));
            var ledger = new Ledger(1_000_00);
            long sold = 0;
            for (int day = 1; day <= length; day++)
            {
                if (day > 1) ledger.StartDay(day);
                long cash = ledger.CashCents;
                int before = passes.Sold;
                var prices = Prices(75, 457); // not a multiple of the days left: the rounding must come out too
                int visits = passes.OpenDay(day, Starter, prices, 75, economy, ledger);
                Assert.LessOrEqual(visits, passes.Holders);
                Assert.AreEqual(passes.SoldToday, passes.Sold - before);
                Assert.AreEqual(cash + passes.SoldToday * 457_00, ledger.CashCents, "cash the moment a pass is sold");
                Assert.AreEqual(sold, ledger.ProfitCents, "and nothing earned by selling it");
                Assert.Throws<InvalidOperationException>(() => passes.OpenDay(day, Starter, prices, 75, economy, ledger), "a day sells once");

                long earned = passes.CloseDay(day, ledger);
                sold += earned;
                Assert.AreEqual(0, passes.CloseDay(day, ledger), "a day is earned once");
                Assert.AreEqual(sold, ledger.ProfitCents);
                Assert.AreEqual(cash + passes.SoldToday * 457_00, ledger.CashCents, "earning moves no cash");
                Assert.IsNull(ledger.Check());
            }

            Assert.Greater(passes.Sold, 50);
            Assert.AreEqual(passes.Sold * 457_00L, sold, "by the season's end every cent is earned");
            Assert.AreEqual(0, ledger.DeferredPassCents);
            Assert.AreEqual(passes.Sold, ledger.Entries.Count(e => e.Category == LedgerCategory.PassSales), "one entry for each pass");
            Assert.AreEqual(0, ledger.DuplicatesRefused);
        }

        [Test]
        public void OnePass_EarnsTheSameEveryDay_ButForTheRounding()
        {
            var economy = Economy(p => { p.SalesPerDay = 1.0; p.InheritedHolders = 0; });
            var passes = new SeasonPasses(economy.Passes, 3, Days(7));
            var ledger = new Ledger();
            passes.OpenDay(1, Starter, Prices(75, 100), 75, economy, ledger);
            int first = passes.SoldToday;
            Assert.Greater(first, 0);
            economy.Passes.SalesPerDay = 0.0;
            var earned = new long[7];
            for (int day = 1; day <= 7; day++)
            {
                if (day > 1)
                {
                    ledger.StartDay(day);
                    passes.OpenDay(day, Starter, Prices(75, 100), 75, economy, ledger);
                }

                earned[day - 1] = passes.CloseDay(day, ledger);
            }

            Assert.AreEqual(first * 100_00L, earned.Sum());
            Assert.LessOrEqual(earned.Max() - earned.Min(), first, "$100 over 7 days: 1,428 or 1,429 cents a day");
        }

        [Test]
        public void Sales_FollowThePrice_TheTicket_TheReputation_AndTheDaysLeft()
        {
            var economy = Economy();
            double Sales(long ticket = 75, long pass = 450, double reputation = 75, int day = 1, ResortOffer? offer = null) =>
                new SeasonPasses(economy.Passes, 1, Days(60)).Forecast(day, offer ?? Starter, Prices(ticket, pass), reputation, economy).Sales;

            Assert.AreEqual(3.0, Sales(), 1e-9);
            Assert.Less(Sales(pass: 600), Sales());
            Assert.Greater(Sales(pass: 350), Sales());
            Assert.Less(Sales(ticket: 50), Sales(), "cheap day tickets make a pass less worthwhile");
            Assert.AreEqual(0.0, Sales(ticket: 0), "and free entry worthless");
            Assert.Less(Sales(ticket: 150, pass: 900), Sales(), "a resort few can afford sells few passes");
            Assert.Greater(Sales(reputation: 90), Sales());
            Assert.AreEqual(1.5, Sales(day: 31), 1e-9, "half the season left, half the buyers");
            Assert.AreEqual(0.0, Sales(offer: new ResortOffer(0, 0, 0, 0)), "nothing to ski");

            // No price of a pass makes more than about its fair one by much: raising both prices without end does not pay.
            Assert.Less(Sales(ticket: 220, pass: 1_320) * 1_320, Sales() * 450);
            Assert.AreEqual(6.0, new SeasonPasses(economy.Passes, 1).Forecast(1, Starter, Prices(), 75, economy).DaysToPayBack);
        }

        /// <summary>Step 10.13: the day a winter opens is the player's.</summary>
        [Test]
        public void WhoeverOpensLater_SellsFewerPasses_AndTheyEarnUntilTheEnd()
        {
            var economy = Economy();
            var calendar = new SeasonCalendar();
            PassForecast On(int month, int day) => new SeasonPasses(economy.Passes, 1, calendar).Forecast(calendar.DayOn(new DateTime(month > 6 ? 2026 : 2027, month, day)).Value, Starter, Prices(), 75, economy);
            Assert.AreEqual(3.0, On(11, 5).Sales, 1e-9, "a longer winter than most is worth no more");
            Assert.AreEqual(3.0 * 126 / 130, On(11, 26).Sales, 1e-9);
            Assert.AreEqual(3.0 * 59 / 130, On(2, 1).Sales, 1e-9);

            // The second winter opens on its 90th day: that is when the old passes make way for the renewed ones.
            var passes = new SeasonPasses(economy.Passes, 1, calendar);
            var ledger = new Ledger();
            passes.OpenDay(1, Starter, Prices(), 75, economy, ledger);
            int opening = calendar.FirstDayOf(2) + 89, left = calendar.DaysLeftAfter(opening) + 1;
            Assert.AreEqual((3.0 + passes.Holders * 0.6) * left / 130, passes.Forecast(opening, Starter, Prices(), 75, economy).Sales, 1e-9);
            ledger.StartDay(opening);
            Close(1, opening - 1);
            Assert.AreEqual(0, ledger.DeferredPassCents);
            passes.OpenDay(opening, Starter, Prices(), 75, economy, ledger);
            Assert.AreEqual(passes.SoldToday, passes.Holders);
            Close(opening, opening + left / 2);
            Assert.That(ledger.DeferredPassCents, Is.InRange(passes.SoldToday * 450_00L * 0.4, passes.SoldToday * 450_00L * 0.6));
            Close(opening + left / 2 + 1, calendar.LastDayOf(2));
            Assert.AreEqual(0, ledger.DeferredPassCents, "every cent of them");

            void Close(int from, int to)
            {
                for (int day = from; day <= to; day++) passes.CloseDay(day, ledger);
            }
        }

        [Test]
        public void Holders_ComeOnTheirShareOfDays_TheSameEveryTime()
        {
            var economy = Economy(p => p.SalesPerDay = 0.0);
            int[] Visits()
            {
                var passes = new SeasonPasses(economy.Passes, 77);
                var ledger = new Ledger();
                return Enumerable.Range(1, 60).Select(d => passes.OpenDay(d, Starter, Prices(), 75, economy, ledger)).ToArray();
            }

            var visits = Visits();
            Assert.AreEqual(14.0, visits.Average(), 0.01, "35 % of the 40 the resort came with");
            CollectionAssert.AreEqual(visits, Visits());
            var idle = new SeasonPasses(economy.Passes, 77);
            Assert.AreEqual(0, idle.OpenDay(1, new ResortOffer(0, 0, 0, 0), Prices(), 75, economy, new Ledger()), "nobody comes to a closed hill");
        }

        [Test]
        public void ANewSeason_EndsOldPasses_AndSomeHoldersBuyAgain()
        {
            var economy = Economy(p => { p.SalesPerDay = 0.0; p.InheritedHolders = 100; });
            var passes = new SeasonPasses(economy.Passes, 5, Days(5));
            var ledger = new Ledger();
            for (int day = 1; day <= 5; day++)
            {
                if (day > 1) ledger.StartDay(day);
                passes.OpenDay(day, Starter, Prices(), 75, economy, ledger);
                Assert.AreEqual(0, passes.CloseDay(day, ledger), "passes the resort came with were earned by others");
            }

            Assert.AreEqual((100, 0), (passes.Holders, passes.Sold));
            ledger.StartDay(6);
            Assert.AreEqual(60.0, passes.Forecast(6, Starter, Prices(), 75, economy).Sales, 1e-9);
            passes.OpenDay(6, Starter, Prices(), 75, economy, ledger);
            Assert.AreEqual((60, 60), (passes.Holders, passes.Sold), "three in five buy the next season");
            Assert.AreEqual(60 * 450_00L, ledger.CashCents);
            Assert.AreEqual(60 * 90_00L, passes.CloseDay(6, ledger));
            Assert.IsNull(ledger.Check());

            // At a price nobody likes, most stay away.
            var dear = new SeasonPasses(economy.Passes, 5, Days(5));
            for (int day = 1; day <= 5; day++) dear.OpenDay(day, Starter, Prices(), 75, economy, new Ledger());
            Assert.Less(dear.Forecast(6, Starter, Prices(75, 1_200), 75, economy).Sales, 20.0);
        }
    }
}

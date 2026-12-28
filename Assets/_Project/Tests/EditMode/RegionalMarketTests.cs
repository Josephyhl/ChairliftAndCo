using System;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Seasons;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 9.4: what the region has to give. 250 guests a day to start with, passholders included; more for a better resort, but less
    /// and less more; never above 3,000 on any day; and the people who want to come told apart from those who are expected.
    /// </summary>
    public sealed class RegionalMarketTests
    {
        static readonly EconomySettings Economy = new EconomySettings();
        static readonly ResortOffer Starter = new ResortOffer(1, 1_200, 3, 2);
        static readonly PriceList Usual = new PriceList();

        static PassForecast Passes(int holders, DemandModifiers? modifiers = null, ResortOffer? offer = null)
        {
            var economy = new EconomySettings { Passes = new SeasonPassSettings { InheritedHolders = holders, SalesPerDay = 0.0 } };
            return new SeasonPasses(economy.Passes, 1).Forecast(1, offer ?? Starter, Usual, 75, economy, modifiers);
        }

        [Test]
        public void TheStartingResort_Draws250_PassholdersIncluded()
        {
            foreach (int holders in new[] { 0, 40, 200 })
            {
                var f = DemandModel.Forecast(Starter, Usual, 75, Economy, passes: Passes(holders));
                Assert.AreEqual(250.0, f.Baseline, 1e-9);
                Assert.AreEqual(250.0, f.Total, 1e-9, holders + " holders: the same people, some of them with a pass");
                Assert.AreEqual(holders * 0.35, f.PassBaseline, 1e-9);
            }

            Assert.AreEqual(0.0, DemandModel.Forecast(new ResortOffer(0, 0, 0, 0), Usual, 75, Economy, passes: Passes(40, offer: new ResortOffer(0, 0, 0, 0))).Total, "nobody comes to a closed hill");
            Assert.AreEqual(250.0 / 1_500.0, Economy.Region.Market.Penetration(250), 1e-12);
        }

        [Test]
        public void MoreToSki_BringsMore_ButLessAndLessMore()
        {
            var market = Economy.Region.Market;
            Assert.AreEqual((0.0, 0.0), (market.DemandAt(0.0), market.DemandAt(-1.0)));
            Assert.AreEqual(250.0, market.DemandAt(1.0), 1e-9);
            double last = market.DemandAt(1.0), step = double.PositiveInfinity;
            for (int k = 2; k <= 40; k++)
            {
                double demand = market.DemandAt(k);
                Assert.Greater(demand, last);
                Assert.Less(demand - last, step, "each step brings less than the one before");
                Assert.Less(demand, market.MatureDemand);
                (step, last) = (demand - last, demand);
            }

            Assert.Greater(market.DemandAt(20.0), 1_400.0);
            Assert.Less(market.DemandAt(0.5), 125.0, "and half a resort less than half of the guests");
        }

        [Test]
        public void TheTicketPrice_MovesDayGuests_NotPassholders()
        {
            var passes = Passes(200);
            var usual = DemandModel.Forecast(Starter, Usual, 75, Economy, passes: passes);
            var dear = DemandModel.Forecast(Starter, new PriceList { TicketDollars = 150 }, 75, Economy, passes: passes);
            Assert.Less(dear.Expected, usual.Expected);
            Assert.AreEqual(usual.PassVisits, dear.PassVisits);
            Assert.AreEqual(usual.Baseline, dear.Baseline, "how many like the resort is one thing, who pays the price another");
            Assert.AreEqual(dear.Expected + 70.0, dear.Total, 1e-9);
        }

        [Test]
        public void NoDay_BringsMoreThanTheCap_WithEverythingInItsFavor()
        {
            var huge = new ResortOffer(20, 50_000, 60, 5);
            var feast = new DemandModifiers(2.2, 1.6);
            foreach (int holders in new[] { 0, 1_500, 4_000 })
            {
                var passes = Passes(holders, feast, huge);
                var f = DemandModel.Forecast(huge, new PriceList { TicketDollars = 0 }, 100, Economy, feast, passes, 1_400.0);
                Assert.Greater(f.Expected + f.PassVisits, 3_000.0);
                Assert.AreEqual(3_000.0, f.Total);
                foreach (int day in Enumerable.Range(1, 40))
                {
                    var economy = new EconomySettings { Passes = new SeasonPassSettings { InheritedHolders = holders, SalesPerDay = 0.0 } };
                    int visits = new SeasonPasses(economy.Passes, 5).OpenDay(day, huge, Usual, 100, economy, new Ledger(), feast, 6.0, DemandModel.Swing(5, day, Economy.Demand));
                    int all = visits + DemandModel.Visitors(f, 5, day, Economy.Demand, visits);
                    Assert.LessOrEqual(all, 3_000, "day " + day);
                    Assert.Greater(all, 2_990);
                }
            }
        }

        [Test]
        public void ADay_IsWithinFivePercent_ForDayGuestsAndPassholdersAlike()
        {
            var swings = Enumerable.Range(1, 400).Select(d => DemandModel.Swing(77, d, Economy.Demand)).ToList();
            Assert.That(swings.Min(), Is.InRange(0.95, 0.97));
            Assert.That(swings.Max(), Is.InRange(1.03, 1.05));
            Assert.AreEqual(1.0, swings.Average(), 0.003);
            CollectionAssert.AreEqual(swings, Enumerable.Range(1, 400).Select(d => DemandModel.Swing(77, d, Economy.Demand)));
        }

        [Test]
        public void AResortTwiceAsSoughtAfter_SellsTwiceThePasses()
        {
            var passes = new SeasonPasses(Economy.Passes, 1);
            double one = passes.Forecast(1, Starter, Usual, 75, Economy).Sales;
            Assert.AreEqual(2.0 * one, passes.Forecast(1, Starter, Usual, 75, Economy, crowd: 2.0).Sales, 1e-9);
        }

        [Test]
        public void EveryMap_HasAMarketOfItsOwn()
        {
            var big = new EconomySettings { Region = new ResortRegion { Name = "Elsewhere", Market = new RegionalMarket { StartingDemand = 800, MatureDemand = 6_000, DailyCap = 9_000 } } };
            big.Validate();
            Assert.AreEqual(800.0, DemandModel.Forecast(Starter, Usual, 75, big).Total, 1e-9);
            Assert.Throws<ArgumentException>(() => new RegionalMarket { MatureDemand = 200 }.Validate());
            Assert.Throws<ArgumentException>(() => new RegionalMarket { DailyCap = 1_000 }.Validate());
            Assert.Throws<ArgumentException>(() => new RegionalMarket { Growth = 0.5 }.Validate());
        }
    }
}

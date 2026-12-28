using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Randomness;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 8.3: how many visitors come, from what is open, the ticket price and the reputation, each factor on its own; who they
    /// are and what they bring; and the same day coming out the same every time.
    /// </summary>
    public sealed class DemandTests
    {
        static readonly EconomySettings Economy = new EconomySettings();
        static readonly ResortOffer Starter = new ResortOffer(1, 1_200, 3, 2);

        static DemandForecast At(long ticket, double reputation = 75.0, ResortOffer? offer = null, DemandModifiers? modifiers = null) =>
            DemandModel.Forecast(offer ?? Starter, new PriceList { TicketDollars = ticket }, reputation, Economy, modifiers);

        [Test]
        public void HigherPrices_BringFewerVisitors_ByTheElasticity()
        {
            Assert.AreEqual(1.0, At(75).PriceFactor, 1e-12, "the reference price neither draws nor deters");
            Assert.AreEqual(Math.Pow(100.0 / 75.0, -1.3), At(100).PriceFactor, 1e-12);
            double last = double.PositiveInfinity;
            for (long price = 0; price <= 300; price += 5)
            {
                double expected = At(price).Expected;
                Assert.LessOrEqual(expected, last, "$" + price);
                last = expected;
            }

            Assert.AreEqual(2.0, At(0).PriceFactor, "a free day has the most");
            Assert.AreEqual(2.0, At(20).PriceFactor, "a very low price draws no more than that");
            Assert.AreEqual(0.25, At(300).PriceFactor, "a very high one still leaves some");

            // The elasticity is a setting: none, and the price does not matter.
            var rigid = new EconomySettings { Demand = new DemandSettings { PriceElasticity = 0.0 } };
            Assert.AreEqual(DemandModel.Forecast(Starter, new PriceList { TicketDollars = 75 }, 75, rigid).Expected, DemandModel.Forecast(Starter, new PriceList { TicketDollars = 150 }, 75, rigid).Expected);
            Assert.AreEqual(At(75).Expected - At(120).Expected, At(120).PricedOut, 1e-9, "who stays away for the price is counted");
        }

        [Test]
        public void MoreToSki_AndABetterReputation_BringMoreVisitors()
        {
            double starter = At(75).Expected;
            Assert.That(starter, Is.InRange(100.0, 130.0), "a starting resort fills its lodge, not its parking lot");
            Assert.Greater(At(75, offer: new ResortOffer(1, 1_200, 4, 2)).Expected, starter, "a new run");
            Assert.Greater(At(75, offer: new ResortOffer(2, 2_400, 4, 2)).Expected, At(75, offer: new ResortOffer(1, 1_200, 4, 2)).Expected, "a second lift");
            Assert.Greater(At(75, offer: new ResortOffer(1, 2_400, 3, 2)).Expected, starter, "a faster lift");
            Assert.Greater(At(75, offer: new ResortOffer(1, 1_200, 3, 3)).Expected, starter, "something for experts too");
            Assert.AreEqual(0.0, At(75, offer: new ResortOffer(0, 0, 0, 0)).Expected, "nothing to ski: nobody comes");

            Assert.Greater(At(75, 85).Expected, starter);
            Assert.Less(At(75, 60).Expected, starter);
            Assert.AreEqual(1.15, At(75, 85).ReputationFactor, 1e-12);
            Assert.AreEqual(0.3, At(75, 0).ReputationFactor);
            Assert.AreEqual(1.0, DemandModifiers.Neutral.Factor, "weather and calendar are neutral until they exist");
            Assert.AreEqual(1.5 * starter, At(75, modifiers: new DemandModifiers(1.5, 1.0)).Expected, 1e-9, "and are ready for them");
        }

        [Test]
        public void ADay_VariesALittle_ByItsSeedAndDate_NotByThePrice()
        {
            var forecast = At(75);
            var days = Enumerable.Range(1, 60).Select(d => DemandModel.Visitors(forecast, 1234, d, Economy.Demand)).ToList();
            CollectionAssert.AreEqual(days, Enumerable.Range(1, 60).Select(d => DemandModel.Visitors(forecast, 1234, d, Economy.Demand)), "the same every time");
            Assert.Greater(days.Distinct().Count(), 5);
            Assert.That(days.Average(), Is.EqualTo(forecast.Expected).Within(0.02 * forecast.Expected));
            Assert.IsTrue(days.All(n => Math.Abs(n - forecast.Expected) <= 0.08 * forecast.Expected + 0.5));
            for (int d = 1; d <= 20; d++)
            {
                double swing = DemandModel.Visitors(forecast, 7, d, Economy.Demand) / forecast.Expected;
                Assert.AreEqual(swing, DemandModel.Visitors(At(50), 7, d, Economy.Demand) / At(50).Expected, 0.01, "day " + d + " is as busy at either price");
            }
        }

        [Test]
        public void Reputation_MovesPartWay_TowardWhatGuestsThought()
        {
            var r = new Reputation(Economy.Demand);
            Assert.AreEqual(75.0, r.Score);
            Assert.AreEqual(75.0 + 0.25 * (91.0 - 75.0), r.EndDay(new[] { 90.0, 92.0 }), 1e-9);
            double before = r.Score;
            Assert.AreEqual(before, r.EndDay(Array.Empty<double>()), "an empty day says nothing");
            for (int d = 0; d < 40; d++) r.EndDay(new[] { 30.0 });
            Assert.AreEqual(30.0, r.Score, 0.1);
        }

        [Test]
        public void TheDaysGuests_KnowThePrice_AndCanPayIt()
        {
            foreach (long ticket in new[] { 0L, 75L, 180L })
            {
                var roster = new GuestRoster(99);
                roster.Generate(new VisitorDay(300, 100, ticket, 40, 75));
                Assert.AreEqual(300, roster.Guests.Count(g => g.Admission == GuestAdmission.DayTicket));
                Assert.AreEqual(100, roster.Guests.Count(g => g.Admission == GuestAdmission.SeasonPass));
                foreach (var g in roster.Guests)
                    Assert.GreaterOrEqual(g.Budget, (g.Admission == GuestAdmission.DayTicket ? ticket : 0) + (g.NeedsRental ? 40 : 0), g.ToString());

                // Passholders are the local kind: their own gear, little to spend.
                Assert.Greater(roster.Guests.Count(g => g.Admission == GuestAdmission.SeasonPass && g.OwnsGear), 85);
                Assert.AreEqual(0, roster.Guests.Count(g => g.Admission == GuestAdmission.SeasonPass && g.Profile == GuestProfileKind.FirstTimer));
            }

            // What a day guest has left for gear and food does not shrink with the ticket price.
            double Left(long ticket)
            {
                var roster = new GuestRoster(99);
                return roster.Generate(new VisitorDay(400, 0, ticket, 40, 75)).Average(g => g.Budget - ticket);
            }

            Assert.AreEqual(Left(75), Left(150), 1.0);
            Assert.Greater(Left(40), Left(75), "a cheap ticket leaves more for lunch");
        }

        [Test]
        public void EachDay_HasItsOwnGuests_TheFirstTheGamesOwn()
        {
            Assert.AreEqual(4711, DeterministicRandom.DaySeed(4711, 1));
            var seeds = new HashSet<int>(Enumerable.Range(1, 100).Select(d => DeterministicRandom.DaySeed(4711, d)));
            Assert.AreEqual(100, seeds.Count);
            Assert.AreEqual(DeterministicRandom.DaySeed(4711, 8), DeterministicRandom.DaySeed(4711, 8));
            Assert.AreEqual(GuestRoster.Create(5, 3).Budget, new GuestRoster(5).Generate(3)[2].Budget, "guests without a day plan are as before");
        }
    }
}

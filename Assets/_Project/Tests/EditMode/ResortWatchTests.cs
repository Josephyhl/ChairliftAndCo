using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>What the alerts say about a shortage holds until enough was done about it and no longer, and the kitchens' orders stay within the cash (M11 fixes, D107).</summary>
    public class ResortWatchTests
    {
        EconomyLab _lab;
        UiContext _ui;

        void Open(double visitors, long cash = 1_000_000)
        {
            _lab = new EconomyLab(7, visitors, cash);
            var r = _lab.Resort;
            _ui = new UiContext { Business = _lab.Business, Traffic = r.Traffic, Clock = r.Clock, Guests = r.Guests, Trails = r.Trails, Lifts = r.Lifts, Buildings = r.Facilities };
        }

        [TearDown]
        public void TearDown() => _lab?.Dispose();

        Alert Told(string key)
        {
            var found = new List<Alert>();
            ResortWatch.Look(_ui, found);
            return found.SingleOrDefault(a => a.Key == key);
        }

        FacilityPlacementTool Tool => _lab.Resort.Facilities;

        [Test]
        public void YesterdaysShortages_GoOnceEnoughWasBuilt_AndComeBackWithoutIt()
        {
            Open(3.0);
            _lab.Business.RunDay(6000);
            TestContext.WriteLine(_lab.Business.LastDay.Visitors.Describe() + "\n" + Tool.Rentals.Describe() + "\n" + Tool.TicketWindows.Describe() + "\n" + Tool.Parking.Describe() + "\n" + Tool.Restaurants.Describe());
            foreach (string key in new[] { "lost-gear", "lost-ticket", "lost-parking" }) Assert.IsNotNull(Told(key), key);
            int without = _lab.Business.LastDay.Visitors.Lost.Single(l => l.Key == "no rental sets left").Value;
            Assert.Greater(without, 30, "more than the lodge gets with its next size");

            // Another counter helps those who gave up in the line, but thirty sets are not enough for all who found none.
            var lodge = _lab.Site(FacilityKind.Lodge);
            _lab.Enlarge(lodge);
            Assert.IsNull(Told("lost-ticket"), "the larger lodge has another ticket window");
            Assert.AreEqual(Kit.Number(without) + " guests got no rental gear", Told("lost-gear")?.Title);

            var shops = new List<FacilitySite>();
            while (shops.Count * 120 + 30 < without)
            {
                Assert.IsNotNull(Told("lost-gear"), shops.Count + " shops are not enough");
                shops.Add(_lab.Build(FacilityKind.RentalShop));
            }

            Assert.IsNull(Told("lost-gear"), "a set for everybody who went without");
            Tool.SetOpen(shops[0], false);
            Assert.IsNotNull(Told("lost-gear"), "a shop that stays closed is no help");
            Tool.SetOpen(shops[0], true);
            Assert.IsNull(Told("lost-gear"));
            Assert.IsTrue(Tool.Sell(shops[0]));
            Assert.IsNotNull(Told("lost-gear"), "nor is one that was sold");

            Assert.Less(Tool.Parking.TurnedAwayFull, 200, "one more lot is enough");
            _lab.Build(FacilityKind.ParkingLot);
            Assert.IsNull(Told("lost-parking"));
        }

        [Test]
        public void ADeskWithoutGear_IsNoShortage_WhileAnotherHasSome()
        {
            Open(1.0);
            Assert.IsTrue(_lab.Business.OpenDay());
            string key = "sets-" + _lab.Site(FacilityKind.Lodge).Id;
            for (int i = 0; i < 60 && Told(key) == null; i++) _lab.Resort.Traffic.AdvanceTicks(2_000);
            Assert.IsNotNull(Told(key), "the lodge runs dry on an ordinary day");
            Assert.AreEqual(0, Tool.Rentals.Available);

            _lab.Build(FacilityKind.RentalShop);
            Assert.Greater(Tool.Rentals.Available, 0);
            Assert.IsNull(Told(key), "whoever comes now gets a set at the shop");
        }

        [Test]
        public void AHungryDay_IsPutRightByMoreMeals_OrByAnotherRestaurant()
        {
            Open(1.0);
            _lab.Business.RunDay(6000);
            var lodge = Tool.Restaurants.All.Single();
            string key = "hungry-" + lodge.Site.Id;
            Assert.AreEqual(lodge.Prepared, lodge.Sold, "sold out");
            StringAssert.Contains("Prepare more meals", Told(key)?.Detail);
            int more = (lodge.LeftHungry + 9) / 10 * 10;
            Tool.AdjustMeals(lodge, more - 10);
            Assert.IsNotNull(Told(key), "not enough for all");
            Tool.AdjustMeals(lodge, 10);
            Assert.IsNull(Told(key));
            Tool.AdjustMeals(lodge, -more);
            Assert.IsNotNull(Told(key), "taken back");
            for (int meals = 0; meals < lodge.LeftHungry; meals += 60) _lab.Build(FacilityKind.Restaurant);
            Assert.IsNull(Told(key), "others cook for them");
        }

        [Test]
        public void ALineThatWasTooLong_AsksForSeats_UntilThereAreMore()
        {
            Open(1.0);
            _lab.Business.FixedWeather = _ => new DayWeather(-9, -4, 70, windKmh: 35, gustKmh: 55);
            Assert.IsTrue(_lab.Business.OpenDay());
            Assert.IsNotNull(_lab.Business.LastDay, "a day closed by the storm is over at once");

            // A lunch with ten guests more than there are seats, and food for all of them.
            var restaurants = Tool.Restaurants;
            var lodge = restaurants.All.Single();
            Tool.AdjustMeals(lodge, 900);
            restaurants.OpenDay(_lab.Funds);
            for (int id = 1; id <= lodge.Seats + 10; id++) restaurants.Visit(id, new[] { new RestaurantChoice(lodge, 10.0) }, 0.0, patienceSeconds: 60.0);
            restaurants.Advance(120.0);
            restaurants.CloseDay(120.0);
            Assert.GreaterOrEqual(lodge.LeftHungry, 10);

            string key = "hungry-" + lodge.Site.Id;
            Assert.AreEqual("The line at Base Lodge was too long yesterday. Another restaurant or a larger one would help.", Told(key)?.Detail);
            _lab.Build(FacilityKind.Restaurant);
            Assert.IsNull(Told(key));
        }

        [Test]
        public void MealsOrdered_AreNeverMoreThanTheCashCanPayFor()
        {
            Open(1.0, 50_000);
            var lodge = Tool.Restaurants.All.Single();
            Assert.AreEqual((100, 700L), (lodge.MealsPerDay, Tool.FoodDollars), "seven dollars of food a meal");
            Assert.AreEqual(7_100, Tool.AdjustMeals(lodge, 7_000));
            Assert.AreEqual(7_100, Tool.AdjustMeals(lodge, 100), "$50,400 for food is more than there is");
            Assert.AreEqual("Base Lodge can't prepare more: the food of the next day would cost $50,400, and you have $50,000", Tool.LastMessage);
            Assert.IsNull(Tool.MealsBlocker(lodge, 40));
            Assert.IsNull(StatusPanel.OpenBlocker(_ui));

            // The cash is spent on something else: the day waits until fewer are ordered, and does not open by itself either.
            _lab.Business.AutoContinue = true;
            Assert.IsTrue(_lab.Business.OpensByItself);
            Assert.IsTrue(_lab.Funds.TrySpend(45_000, "A lift"));
            Assert.AreEqual("The meals ordered cost $49,700, and you have $5,000: prepare fewer at Base Lodge.", StatusPanel.OpenBlocker(_ui));
            Assert.IsFalse(_lab.Business.OpensByItself);
            Assert.AreEqual(700, Tool.AdjustMeals(lodge, -6_400), "fewer are always possible");
            Assert.IsNull(StatusPanel.OpenBlocker(_ui));
        }

        [Test]
        public void TheUsualMeals_AreARunningCost_OwedEvenWithoutCash()
        {
            Open(1.0, 50_000);
            var lodge = Tool.Restaurants.All.Single();
            _lab.Funds.Charge(LedgerCategory.Overhead, 50_100, LedgerSource.Resort, "A bill larger than the cash");
            Assert.IsNull(StatusPanel.OpenBlocker(_ui), "the day opens as it always did");
            Assert.AreEqual(100, Tool.AdjustMeals(lodge, 10), "but not with more of them");
            Assert.AreEqual(90, Tool.AdjustMeals(lodge, -10));
            _lab.Business.EnterSandbox();
            Assert.AreEqual(100_090, Tool.AdjustMeals(lodge, 100_000), "the sandbox pays for everything");
        }
    }
}

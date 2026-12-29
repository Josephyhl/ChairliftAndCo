using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The central economic balance (Step 8.0): one price list and one table of costs, read by everything that moves money, so a
    /// changed figure changes the game everywhere and no price is kept twice.
    /// </summary>
    public class EconomySettingsTests
    {
        [Test]
        public void TheDefaults_AreTheDesignsReferenceFigures_AndValid()
        {
            var e = new EconomySettings();
            e.Validate();
            Assert.AreEqual(50_000, e.StartingCashDollars);
            Assert.AreEqual(Funds.DefaultStartingCash, e.StartingCashDollars);
            Assert.AreEqual(75, e.ReferencePrices.TicketDollars);
            Assert.AreEqual(40, e.ReferencePrices.RentalDollars);
            Assert.AreEqual(20, e.ReferencePrices.MealDollars);
            Assert.AreEqual(7, e.IngredientDollars);
            foreach (var spec in FacilityCatalog.All) Assert.Greater(e.Of(spec.Kind).BuildDollars, 0, spec.Name);
        }

        [Test]
        public void InvalidFigures_AreRefused_ByNameAndByTheFundsThatWouldUseThem()
        {
            Refused(e => e.StartingCashDollars = -1);
            Refused(e => e.ReferencePrices.MealDollars = -1);
            Refused(e => e.ReferencePrices.TicketDollars = 0);
            Refused(e => e.ReferencePrices = null);
            Refused(e => e.IngredientDollars = -1);
            Refused(e => e.Facilities = new FacilityCost[2]);
            Refused(e => e.Of(FacilityKind.Restaurant).BuildDollars = -1);
            Refused(e => e.Of(FacilityKind.Restaurant).At(2).RunningDollars = -1);
            Refused(e => e.Of(FacilityKind.Lodge).Levels = new FacilityLevel[0]);
            Refused(e => e.WageDollars = -1);
            Refused(e => e.Lifts.RopePerMeterDollars = double.NaN);
            Refused(e => e.Trails.GradingPerSquareMeter = -0.1);
        }

        static void Refused(Action<EconomySettings> change)
        {
            var e = new EconomySettings();
            change(e);
            Assert.Throws<ArgumentException>(() => new Funds(1000, false, e));
        }

        [Test]
        public void AChangedFigure_IsWhatEveryServiceCharges()
        {
            var e = new EconomySettings { IngredientDollars = 9 };
            e.WageDollars = 90;
            e.Of(FacilityKind.Lodge).At(1).FixedDollars = 100;
            e.Of(FacilityKind.Lodge).At(1).RunningDollars = 200;
            var funds = new Funds(10_000, false, e);
            var plan = new FacilityPlan();
            plan.PlaceStarter(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.Lodge), new MapPoint(1000, 1000), 180), "Base Lodge");
            var food = new Restaurants();
            food.Sync(plan);
            food.All[0].MealsPerDay = 10;
            food.OpenDay(funds);
            Assert.AreEqual(10_000 - 10 * 9, funds.Balance);
            var ops = new FacilityOperationsSettings();
            OperatingExpenses.ChargeFacilities(plan, funds, ops, food.Settings, 0.0);
            Assert.AreEqual(10_000 - 10 * 9 - 300 - 90 * FacilityStaffing.Total(plan, ops, food.Settings), funds.Balance, "the lodge's day: fixed, running and ten people's wages");

            // The guest pays the price it was quoted, whatever the reference is.
            food.Visit(1, new List<RestaurantChoice> { new RestaurantChoice(food.All[0], 0.0) }, 0.0, double.NaN, 26);
            var served = food.Advance(food.Settings.OrderSeconds).Single(x => x.Kind == MealEventKind.Served);
            Assert.AreEqual(26, served.Dollars);
            Assert.AreEqual(26, funds.Received);
        }

        [Test]
        public void GuestsPlanWithOnePriceList_TheSameObjectTheirNeedsRead()
        {
            var prices = new PriceList { TicketDollars = 90, RentalDollars = 30, MealDollars = 15 };
            var needs = new GuestNeedsSettings { Prices = prices };
            Assert.AreEqual(90, needs.TicketDollars);
            needs.MealDollars = 18;
            Assert.AreEqual(18, prices.MealDollars, "not a second copy");
            var copy = prices.Copy();
            copy.TicketDollars = 1;
            Assert.AreEqual(90, prices.TicketDollars, "a copy is its own list");
        }

        [Test]
        public void NoOtherCoreClass_KeepsAPriceOfItsOwn()
        {
            // A "…Dollars { get; set; } = <number>" anywhere outside the economy settings and the tables they hold (construction, and snowmaking
            // since Step 10.5) would be a second source for a price or cost. What a difficulty changes of them is in one table too (Step 12.9).
            var allowed = new[] { "EconomySettings.cs", "LiftCost.cs", "TrailCost.cs", "SnowmakingSettings.cs", "Difficulty.cs" };
            var own = new Regex(@"Dollars\s*\{\s*get;[^}]*\}\s*=\s*[\d_]+");
            var found = Directory.GetFiles(Path.Combine(Application.dataPath, "_Project/Core"), "*.cs", SearchOption.AllDirectories)
                .Where(f => !allowed.Contains(Path.GetFileName(f)) && own.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();
            CollectionAssert.IsEmpty(found);
        }
    }
}

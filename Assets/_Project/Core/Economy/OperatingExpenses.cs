using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// What running the resort costs each day, charged automatically (Steps 8.7 and 8.8): the player builds, enlarges, prices,
    /// opens and closes; wages and routine costs follow. Fixed costs are owed at opening, whatever happens that day; what
    /// depends on use is owed at closing. Every charge has its own key, so asking twice for the same day charges once, and asking
    /// again at closing charges only what was built or enlarged meanwhile.
    /// </summary>
    public static class OperatingExpenses
    {
        static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Charges each facility its day (Step 8.7): wages, energy and upkeep in one amount by its kind and size; a closed one its
        /// fixed part only (Step 8.8). At closing a building enlarged meanwhile owes the difference.
        /// </summary>
        /// <param name="shut">The whole resort stays closed (Step 9.8): every building owes its fixed part only.</param>
        /// <param name="preseason">Before the season's opening: closed as well, and only <see cref="EconomySettings.PreseasonCostShare"/> of that is owed (D116).</param>
        public static void ChargeFacilities(FacilityPlan plan, Funds funds, FacilityOperationsSettings ops, RestaurantSettings food, double seconds, bool shut = false, bool preseason = false)
        {
            foreach (var site in plan.Sites)
            {
                string key = "operations:" + Id(site.Id) + ":";
                var day = FacilityUpgrades.DayCost(site, funds.Settings, ops, food);
                bool open = site.IsOpen && !shut && !preseason;
                long owed = Money.Cents(open ? day.Open : preseason ? funds.Settings.BeforeOpening(day.Closed) : day.Closed);
                for (int level = 1; level <= site.Level; level++) owed -= funds.Ledger.Find(funds.Ledger.Today(key + Id(level)))?.Cents ?? 0;
                if (owed <= 0) continue;
                funds.Charge(LedgerCategory.FacilityOperations, Money.Dollars(owed), LedgerSource.Of(site),
                    site.Name + (open ? ": the day's wages, energy and upkeep" : ": closed, upkeep only"), funds.Ledger.Today(key + Id(site.Level)), seconds);
            }
        }

        /// <summary>The upkeep of every lift and trail, running or not, and the resort's own fixed costs (Step 8.8).</summary>
        /// <param name="preseason">Before the season's opening only <see cref="EconomySettings.PreseasonCostShare"/> of all of it is owed (Step 10.13, D116).</param>
        public static void ChargeUpkeep(IEnumerable<BuiltLift> lifts, IEnumerable<BuiltTrail> trails, Funds funds, double seconds, bool preseason = false)
        {
            var ledger = funds.Ledger;
            long Owed(long dollars) => preseason ? funds.Settings.BeforeOpening(dollars) : dollars;
            foreach (var lift in lifts)
                if (ledger.Find(ledger.Today("lift upkeep:" + Id(lift.Id))) == null)
                    funds.Charge(LedgerCategory.LiftMaintenance, Owed(lift.Quote.DailyUpkeep), LedgerSource.Lift(lift.Id, lift.Name), lift.Name + ": inspection and service", ledger.Today("lift upkeep:" + Id(lift.Id)), seconds);
            foreach (var trail in trails)
                if (ledger.Find(ledger.Today("trail upkeep:" + Id(trail.Id))) == null)
                    funds.Charge(LedgerCategory.TrailMaintenance, Owed(trail.Quote.DailyMaintenance), LedgerSource.Trail(trail.Id, trail.Name), trail.Name + ": fences, signs and patrol", ledger.Today("trail upkeep:" + Id(trail.Id)), seconds);
            if (ledger.Find(ledger.Today("overhead")) == null)
                funds.Charge(LedgerCategory.Overhead, Owed(funds.Settings.OverheadDollars), LedgerSource.Resort,
                    preseason ? "Administration, insurance and access road before the opening" : "Administration, insurance and access road", ledger.Today("overhead"), seconds);
        }

        /// <summary>
        /// Last night's grooming of the trails that open this morning (Step 8.8), by area. Every open trail is groomed until the owner
        /// chooses trail by trail (Step 10.8); a trail no open lift reaches is left alone and costs nothing.
        /// </summary>
        public static void ChargeGrooming(IEnumerable<BuiltTrail> trails, ICollection<int> open, Funds funds, double seconds)
        {
            foreach (var trail in trails)
                if (open.Contains(trail.Id))
                    funds.Charge(LedgerCategory.Grooming, trail.Quote.NightlyGrooming, LedgerSource.Trail(trail.Id, trail.Name), trail.Name + ": groomed overnight", funds.Ledger.Today("grooming:" + Id(trail.Id)), seconds);
        }

        /// <summary>Electricity and crew of every lift for the time its rope ran today (Step 8.8); at closing. A lift left closed costs nothing here.</summary>
        public static void ChargeLiftRunning(IEnumerable<BuiltLift> lifts, Funds funds, double seconds)
        {
            foreach (var lift in lifts)
            {
                double hours = lift.Operation.RunningSeconds / 3600.0;
                if (!(hours > 0.0)) continue;
                funds.Charge(LedgerCategory.LiftEnergy, (long)Math.Round(hours * lift.Quote.HourlyRunning, MidpointRounding.AwayFromZero), LedgerSource.Lift(lift.Id, lift.Name),
                    string.Format(CultureInfo.InvariantCulture, "{0}: {1:0.0} h of electricity and crew", lift.Name, hours), funds.Ledger.Today("lift running:" + Id(lift.Id)), seconds);
            }
        }
    }
}

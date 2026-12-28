using System.Globalization;
using ChairliftCo.Core.Buildings;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// What running the resort costs each day, charged automatically (Step 8.7): the player builds, enlarges and prices; wages
    /// and routine costs follow. Every charge has its own key, so asking twice for the same day charges once.
    /// </summary>
    public static class OperatingExpenses
    {
        /// <summary>
        /// Charges each facility its day (Step 8.7): wages, energy and upkeep in one amount by its kind and size. Called at opening
        /// and again at closing, when only what was built or enlarged meanwhile is still owed: its day, or the difference.
        /// </summary>
        public static void ChargeFacilities(FacilityPlan plan, Funds funds, FacilityOperationsSettings ops, RestaurantSettings food, double seconds)
        {
            foreach (var site in plan.Sites)
            {
                string key = "operations:" + site.Id.ToString(CultureInfo.InvariantCulture) + ":";
                long owed = Money.Cents(FacilityUpgrades.DayCost(site, funds.Settings, ops, food).Open);
                for (int level = 1; level <= site.Level; level++) owed -= funds.Ledger.Find(funds.Ledger.Today(key + level.ToString(CultureInfo.InvariantCulture)))?.Cents ?? 0;
                if (owed <= 0) continue;
                funds.Charge(LedgerCategory.FacilityOperations, Money.Dollars(owed), LedgerSource.Of(site), site.Name + ": the day's wages, energy and upkeep",
                    funds.Ledger.Today(key + site.Level.ToString(CultureInfo.InvariantCulture)), seconds);
            }
        }
    }
}

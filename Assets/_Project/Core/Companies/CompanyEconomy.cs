using System;
using System.Linq;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Companies
{
    /// <summary>
    /// What a difficulty does to the approved economy (Step 12.9): the same settings with their figures scaled, so every quote, report and
    /// tooltip shows what is really paid. Normal is the economy as it stands. The weather, the snow and the reference prices are the same for
    /// everyone.
    /// </summary>
    public static class CompanyEconomy
    {
        public static EconomySettings Of(GameDifficulty difficulty, SandboxOptions sandbox, int firstYear)
        {
            var preset = DifficultyPreset.Of(difficulty);
            var economy = new EconomySettings { StartingCashDollars = preset.StartingCashDollars };
            economy.Region.Season.FirstYear = firstYear;
            if (difficulty == GameDifficulty.Normal) return economy;

            if (preset.Adjustable && sandbox.Problem() != null) throw new ArgumentException(sandbox.Problem(), nameof(sandbox));
            ScaleConstruction(economy, preset.ConstructionCost);
            ScaleOperations(economy, preset.Adjustable ? sandbox.OperatingCost : preset.OperatingCost);
            ScaleDemand(economy, preset.Adjustable ? sandbox.Demand : preset.Demand);
            economy.Financing.DailyInterest = preset.LoanInterest;
            economy.Financing.OverdraftInterest = preset.OverdraftInterest;
            economy.Financing.GraceDays = preset.GraceDays;
            if (preset.Adjustable && !sandbox.StormsClose) economy.Weather.ClosingSnowCm = economy.Weather.ClosingRainMm = double.MaxValue;
            return economy;
        }

        static void ScaleConstruction(EconomySettings e, double by)
        {
            e.Lifts.LowerTerminalDollars *= by;
            e.Lifts.UpperTerminalDollars *= by;
            e.Lifts.TowerDollars *= by;
            e.Lifts.TowerPerMeterDollars *= by;
            e.Lifts.RopePerMeterDollars *= by;
            e.Lifts.ChairPerSeatDollars *= by;
            e.Lifts.CabinPerSeatDollars *= by;
            e.Lifts.ClearingPerTree *= by;
            e.Trails.BaseDollars *= by;
            e.Trails.GradingPerSquareMeter *= by;
            e.Trails.ClearingPerTree *= by;
            foreach (var f in e.Facilities)
            {
                f.BuildDollars = Whole(f.BuildDollars, by);
                foreach (var level in f.Levels) level.UpgradeDollars = Whole(level.UpgradeDollars, by);
            }
            foreach (var level in e.Snowmaking.Levels) level.DollarsPer100Meters = Whole(level.DollarsPer100Meters, by);
            foreach (var size in e.Snowmaking.Reservoirs) size.UpgradeDollars = Whole(size.UpgradeDollars, by);
            foreach (var cat in e.Grooming.Kinds) cat.Dollars = Whole(cat.Dollars, by);
        }

        static void ScaleOperations(EconomySettings e, double by)
        {
            e.Lifts.UpkeepPerRopeMeterPerDay *= by;
            e.Lifts.UpkeepPerChairPerDay *= by;
            e.Lifts.UpkeepPerCabinPerDay *= by;
            e.Lifts.CrewPerHour *= by;
            e.Lifts.DrivePerHour *= by;
            e.Lifts.PowerPerSeatPerHour *= by;
            e.Trails.MaintenancePerSquareMeterPerDay *= by;
            e.Trails.GroomingPerSquareMeterPerNight *= by;
            foreach (var level in e.Facilities.SelectMany(f => f.Levels))
            {
                level.FixedDollars = Whole(level.FixedDollars, by);
                level.RunningDollars = Whole(level.RunningDollars, by);
            }
            e.WageDollars = Whole(e.WageDollars, by);
            e.OverheadDollars = Whole(e.OverheadDollars, by);
            e.IngredientDollars = Whole(e.IngredientDollars, by);
            e.RentalUpkeepDollars = Whole(e.RentalUpkeepDollars, by);
            e.Snowmaking.ElectricityCents *= by;
            e.Snowmaking.WaterCents *= by;
            e.Snowmaking.MaintenanceCents *= by;
            e.Snowmaking.LabourCents *= by;
            foreach (var cat in e.Grooming.Kinds) cat.NightDollars = Whole(cat.NightDollars, by);
        }

        /// <summary>More or fewer people in the region, and passes sold in step with them; never more than the resort can hold on a day.</summary>
        static void ScaleDemand(EconomySettings e, double by)
        {
            var market = e.Region.Market;
            market.StartingDemand *= by;
            market.MatureDemand = Math.Min(market.MatureDemand * by, market.DailyCap);
            e.Passes.SalesPerDay *= by;
        }

        static long Whole(long dollars, double by) => (long)Math.Round(dollars * by, MidpointRounding.AwayFromZero);
    }
}

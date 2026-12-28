using System;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Weather;

namespace ChairliftCo.Core.Seasons
{
    /// <summary>
    /// What belongs to a map's place in the world and not to the player's resort (M9, D97): when its ski season runs,
    /// which days are busy there and how many skiers live around it. Each map has its own; the first one is a hill in southern New Hampshire like Crotched Mountain.
    /// </summary>
    public sealed class ResortRegion
    {
        public string Name { get; set; } = "Southern New Hampshire";

        public SeasonSettings Season { get; set; } = new SeasonSettings();

        /// <summary>How busy the days of the week and the holidays are (Step 9.5).</summary>
        public DemandCalendar BusyDays { get; set; } = new DemandCalendar();

        /// <summary>How many skiers there are to win (Step 9.4).</summary>
        public RegionalMarket Market { get; set; } = new RegionalMarket();

        /// <summary>What the weather is like there (Step 9.7).</summary>
        public ClimateSettings Climate { get; set; } = new ClimateSettings();

        /// <summary>What they look for in a resort (Step 9.6).</summary>
        public AppealSettings Appeal { get; set; } = new AppealSettings();

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("A region needs a name.");
            if (Season == null) throw new ArgumentException("A region needs a season.");
            Season.Validate();
            if (BusyDays == null) throw new ArgumentException("A region needs its busy days.");
            BusyDays.Validate();
            if (Market == null) throw new ArgumentException("A region needs a market.");
            Market.Validate();
            if (Appeal == null) throw new ArgumentException("A region needs to know what its skiers look for.");
            Appeal.Validate();
            if (Climate == null) throw new ArgumentException("A region needs a climate.");
            Climate.Validate();
        }
    }
}

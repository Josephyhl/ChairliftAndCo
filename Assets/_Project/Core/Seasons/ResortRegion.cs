using System;

namespace ChairliftCo.Core.Seasons
{
    /// <summary>
    /// What belongs to a map's place in the world and not to the player's resort (M9, D97): when its ski season runs. Each map
    /// has its own; the first one is a hill in southern New Hampshire like Crotched Mountain.
    /// </summary>
    public sealed class ResortRegion
    {
        public string Name { get; set; } = "Southern New Hampshire";

        public SeasonSettings Season { get; set; } = new SeasonSettings();

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("A region needs a name.");
            if (Season == null) throw new ArgumentException("A region needs a season.");
            Season.Validate();
        }
    }
}

using System;
using System.Linq;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Vegetation;

namespace ChairliftCo.Runtime.Simulation
{
    /// <summary>The whole resort as a saved game keeps it (Steps 12.3–12.5), taken between two ticks and put back into a scene that is empty.</summary>
    public sealed partial class ResortBusiness
    {
        /// <summary>Everything about this resort but its name and region, which are the company's. Takes no time and changes nothing the next tick would not.</summary>
        public ResortState Capture()
        {
            var day = traffic.Capture(); // first: whoever was on something taken down is seen to
            var mountain = Operations;
            var ground = traffic.Terrain;
            var forest = ground.GetComponent<ForestView>();
            return new ResortState
            {
                Id = Funds.Ledger.Resort,
                Ground = new GroundState { Seed = ground.Seed, GeneratorVersion = ground.Mountain?.GeneratorVersion ?? 0, Checksum = ground.HeightField.ComputeChecksum() },
                Clearings = forest != null ? forest.Clearings.Select(ClearingState.Of).ToArray() : Array.Empty<ClearingState>(),
                Trails = traffic.TrailTool.Network.Capture(),
                Lifts = traffic.LiftTool.Lifts.Capture(),
                Buildings = traffic.FacilityTool.Capture(),
                Mountain = mountain?.Capture(),
                Traffic = day,
                Business = new BusinessState
                {
                    Open = Phase == DayPhase.Open, SeasonOver = SeasonEnded != null, Watching = _watching, OpensNext = autoContinue, SandboxUsed = _sandboxUsed, OpenedOn = _openedOn, GoalMetOnDay = GoalMetOnDay,
                    Forecast = TodaysForecast?.Capture(),
                    Economy = EconomyState.Of(Prices, Posted, Reputation, Awareness, _solvency, Passes, _assets, _days, Appeals),
                },
            };
        }

        /// <summary>
        /// Puts a saved resort back. The company's economy and ledger must be there already, and nothing else: no day, no trail, no lift. Nothing is
        /// paid, felled, opened or announced again. Throws when the state does not fit together or the ground has changed; the scene is then of no
        /// more use.
        /// </summary>
        public void Restore(ResortState s)
        {
            if (_days.Count > 0 || Phase != DayPhase.Planning || traffic.TrailTool.Network.Count > 0) throw new InvalidOperationException("There is a resort already.");
            Hold();
            var ground = traffic.Terrain;
            var forest = ground.GetComponent<ForestView>();
            if (forest != null) forest.Restore(s.Clearings.Select(c => c.ToZone()));
            if (ground.Query == null) ground.Generate();
            if (ground.HeightField.ComputeChecksum() != s.Ground.Checksum) throw new ArgumentException("The ground is not the one the resort was built on.");
            traffic.LiftTool.Restore(s.Lifts);
            traffic.TrailTool.Restore(s.Trails);
            traffic.FacilityTool.Restore(s.Buildings);

            var b = s.Business;
            var e = b.Economy;
            var region = Economy.Region;
            _prices = e.Prices.ToPrices();
            Posted = e.Posted?.ToPrices();
            if (Posted != null)
            {
                guests.Settings.Needs.Prices = Posted;
                guests.Settings.Needs.ReferencePrices = Economy.ReferencePrices;
            }

            Reputation.Restore(e.Reputation, e.ReputationChange);
            Awareness.Restore(e.Demand, e.DemandChange);
            _solvency.Restore(e.Solvency, e.DaysShort);
            Passes.Restore(e.Passes);
            _assets.Restore(e.Assets);
            _days.AddRange(e.Days.Select(d => d.ToDay(Funds.Ledger)));
            _appeals = e.Measures.Select(m => ResortAppeal.Of(m.ToMeasures(), region.Appeal, region.Market)).ToList();
            TodaysForecast = b.Forecast != null ? DemandForecast.Of(b.Forecast) : null;
            (_openedOn, GoalMetOnDay, _sandboxUsed, _watching, autoContinue) = (b.OpenedOn, b.GoalMetOnDay, b.SandboxUsed, b.Watching, b.OpensNext);
            Phase = b.Open ? DayPhase.Open : DayPhase.Planning;
            if (b.SeasonOver) SeasonEnded = SummaryOf(Calendar.SeasonOf(Day - 1));

            if (s.Mountain != null && BuildOperations())
            {
                _operations.Restore(s.Mountain);
                _operations.GuestsHere = b.Open;
                traffic.Mountain = _operations;
            }

            traffic.Restore(s.Traffic);
            if (b.Open) traffic.SetWind(GustsOf(WeatherOn(Day)), Economy.LiftWind);
        }
    }
}

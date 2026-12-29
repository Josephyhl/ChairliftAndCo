using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Weather;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// The business of a resort besides its ledger (Step 12.4): prices, what people think and know of it, its passes, what its buildings
    /// are worth, and the days gone by. A day's financial report is not here: it is read from the ledger again.
    /// </summary>
    [Serializable]
    public sealed class EconomyState
    {
        public PricesState Prices;

        /// <summary>The prices the last day was opened with; none before the first.</summary>
        public PricesState? Posted;

        public double Reputation, ReputationChange, Demand, DemandChange;
        public SolvencyState Solvency;
        public int DaysShort;
        public PassesState Passes;
        public AssetsState Assets;
        public DayState[] Days;

        /// <summary>What the resort offered at the start, and on the evening of every day since.</summary>
        public MeasuresState[] Measures;

        public static EconomyState Of(PriceList prices, PriceList posted, Reputation reputation, Awareness awareness, Solvency solvency, SeasonPasses passes, AssetRegister assets, IEnumerable<BusinessDay> days,
            IEnumerable<ResortAppeal> appeals) => new EconomyState
        {
            Prices = PricesState.Of(prices), Posted = posted != null ? PricesState.Of(posted) : (PricesState?)null, Reputation = reputation.Score, ReputationChange = reputation.LastChange,
            Demand = awareness.Demand, DemandChange = awareness.LastChange, Solvency = solvency.State, DaysShort = solvency.DaysShort, Passes = passes.Capture(), Assets = assets.Capture(),
            Days = days.Select(DayState.Of).ToArray(), Measures = appeals.Select(a => MeasuresState.Of(a.Measures)).ToArray(),
        };

        [Serializable]
        public struct PricesState
        {
            public long Ticket, Pass, Rental, Meal, Parking;

            public static PricesState Of(PriceList p) => new PricesState { Ticket = p.TicketDollars, Pass = p.PassDollars, Rental = p.RentalDollars, Meal = p.MealDollars, Parking = p.ParkingDollars };
            public PriceList ToPrices() => new PriceList { TicketDollars = Ticket, PassDollars = Pass, RentalDollars = Rental, MealDollars = Meal, ParkingDollars = Parking };
        }

        [Serializable]
        public sealed class PassesState
        {
            public int Holders, SoldToday, SoldNumber, OpenedDay, ClosedDay, Season;

            /// <summary>Passes sold on one day: how many, first and last day they earn, price in cents.</summary>
            public (int, int, int, long)[] Batches;
        }

        [Serializable]
        public sealed class AssetsState
        {
            /// <summary>Entries of the ledger looked at, and the last day worn off.</summary>
            public int Read, Day;

            public AssetState[] Assets;
        }

        [Serializable]
        public struct AssetState
        {
            public LedgerSourceKind Kind;
            public int Id, Entry, LifeDays, Days;
            public string Name;
            public long Cost, Written;
        }

        [Serializable]
        public sealed class ForecastState
        {
            public int Lifts, Runs, Difficulties, Cap;
            public double RidersPerHour, Baseline, PassBaseline, PassVisits, PriceFactor, RenterFactor, ExtrasFactor, Reputation, ReputationFactor, Calendar, Weather;
            public long PriceDollars;
        }

        [Serializable]
        public struct VisitorsState
        {
            public int Visitors, Admitted, DayTickets, PassVisits, LostTotal, Recovered, Runs, Meals, MealsTooDear, MealsOverBudget, MealsMissed;
            public double AverageSatisfaction, AverageLiftWaitSeconds;

            /// <summary>Why guests were lost, and how many.</summary>
            public (string, int)[] Lost;
        }

        [Serializable]
        public struct WeatherState
        {
            public int MinC, MaxC, SnowCm, RainMm, WindKmh, GustKmh;
            public double Cloud, GustHour, GustHours;
            public WeatherSpell Spell;
        }

        [Serializable]
        public struct ImpactState
        {
            public WeatherClosure Closure;
            public double Snow, Rain, Cold, Wind, Powder;
            public int PowderCm;
        }

        [Serializable]
        public sealed class DayState
        {
            public int Day, PassesSold, Passholders;
            public PricesState Prices;
            public ForecastState Forecast;
            public VisitorsState Visitors;
            public WeatherState Weather;
            public ImpactState Impact;
            public DayClosure Closure;
            public double Reputation, HeldHours, SlowHours;

            public static DayState Of(BusinessDay d) => new DayState
            {
                Day = d.Day, PassesSold = d.PassesSold, Passholders = d.Passholders, Prices = PricesState.Of(d.Prices), Forecast = d.Forecast.Capture(), Visitors = d.Visitors.Capture(), Closure = d.Closure,
                Reputation = d.Reputation, HeldHours = d.HeldHours, SlowHours = d.SlowHours,
                Weather = new WeatherState
                {
                    MinC = d.Weather.MinC, MaxC = d.Weather.MaxC, SnowCm = d.Weather.SnowCm, RainMm = d.Weather.RainMm, WindKmh = d.Weather.WindKmh, GustKmh = d.Weather.GustKmh,
                    Cloud = d.Weather.Cloud, GustHour = d.Weather.GustHour, GustHours = d.Weather.GustHours, Spell = d.Weather.Spell,
                },
                Impact = new ImpactState { Closure = d.Impact.Closure, Snow = d.Impact.Snow, Rain = d.Impact.Rain, Cold = d.Impact.Cold, Wind = d.Impact.Wind, Powder = d.Impact.Powder, PowderCm = d.Impact.PowderCm },
            };

            /// <param name="resort">Whose report to read from the ledger; null for the whole company's.</param>
            public BusinessDay ToDay(Ledger ledger, int? resort = null) =>
                new BusinessDay(Day, Prices.ToPrices(), DemandForecast.Of(Forecast), VisitorStats.Of(Visitors), Reputation, PassesSold, Passholders, FinancialReport.Of(ledger, Day, Day, resort))
                {
                    Weather = new DayWeather(Weather.MinC, Weather.MaxC, Weather.SnowCm, Weather.RainMm, Weather.WindKmh, Weather.GustKmh, Weather.Cloud, Weather.GustHour, Weather.GustHours, Weather.Spell),
                    Impact = new WeatherImpact(Impact.Closure, Impact.Snow, Impact.Rain, Impact.Cold, Impact.Wind, Impact.Powder, Impact.PowderCm),
                    Closure = Closure, HeldHours = HeldHours, SlowHours = SlowHours,
                };
        }

        [Serializable]
        public struct MeasuresState
        {
            public double Hectares, Kilometers, VerticalMeters, RidersPerHour, Network;
            public double[] LevelHectares;
            public int Lifts, Runs, TicketServers, Seats, RentalSets, ParkingSpaces;

            public static MeasuresState Of(ResortMeasures m) => new MeasuresState
            {
                Hectares = m.Hectares, Kilometers = m.Kilometers, VerticalMeters = m.VerticalMeters, RidersPerHour = m.RidersPerHour, Network = m.Network, LevelHectares = (double[])m.LevelHectares.Clone(),
                Lifts = m.Lifts, Runs = m.Runs, TicketServers = m.TicketServers, Seats = m.Seats, RentalSets = m.RentalSets, ParkingSpaces = m.ParkingSpaces,
            };

            public ResortMeasures ToMeasures() => new ResortMeasures
            {
                Hectares = Hectares, Kilometers = Kilometers, VerticalMeters = VerticalMeters, RidersPerHour = RidersPerHour, Network = Network, LevelHectares = (double[])LevelHectares.Clone(),
                Lifts = Lifts, Runs = Runs, TicketServers = TicketServers, Seats = Seats, RentalSets = RentalSets, ParkingSpaces = ParkingSpaces,
            };
        }
    }

    public sealed partial class DemandForecast
    {
        public EconomyState.ForecastState Capture() => new EconomyState.ForecastState
        {
            Lifts = Offer.Lifts, RidersPerHour = Offer.RidersPerHour, Runs = Offer.Runs, Difficulties = Offer.Difficulties, Baseline = Baseline, PassBaseline = PassBaseline, PassVisits = PassVisits, Cap = Cap,
            PriceDollars = PriceDollars, PriceFactor = PriceFactor, RenterFactor = RenterFactor, ExtrasFactor = ExtrasFactor, Reputation = Reputation, ReputationFactor = ReputationFactor,
            Calendar = Modifiers.Calendar, Weather = Modifiers.Weather,
        };

        public static DemandForecast Of(EconomyState.ForecastState s) => new DemandForecast(new ResortOffer(s.Lifts, s.RidersPerHour, s.Runs, s.Difficulties), s.Baseline, s.PassBaseline, s.PassVisits, s.Cap,
            s.PriceDollars, s.PriceFactor, s.RenterFactor, s.ExtrasFactor, s.Reputation, s.ReputationFactor, new DemandModifiers(s.Calendar, s.Weather));
    }

    public sealed partial class Reputation
    {
        public void Restore(double score, double lastChange) => (Score, LastChange) = (score, lastChange);
    }

    public sealed partial class Awareness
    {
        public void Restore(double demand, double lastChange) => (Demand, LastChange) = (demand, lastChange);
    }

    public sealed partial class Solvency
    {
        public void Restore(SolvencyState state, int daysShort) => (State, DaysShort) = (state, daysShort);
    }

    public sealed partial class AssetRegister
    {
        public EconomyState.AssetsState Capture() => new EconomyState.AssetsState
        {
            Read = _read, Day = _day,
            Assets = _assets.Select(a => new EconomyState.AssetState { Kind = a.Source.Kind, Id = a.Source.Id, Name = a.Source.Name, Entry = a.Entry, LifeDays = a.LifeDays, Days = a.Days, Cost = a.Cost, Written = a.Written }).ToArray(),
        };

        public void Restore(EconomyState.AssetsState s)
        {
            (_read, _day) = (s.Read, s.Day);
            _assets.Clear();
            foreach (var a in s.Assets)
            {
                if (a.LifeDays < 1 || a.Days < 0 || a.Written < 0 || a.Written > a.Cost) throw new ArgumentException(a.Name + " cannot be worth that.");
                _assets.Add(new Asset { Source = new LedgerSource(a.Kind, a.Id, a.Name), Entry = a.Entry, Cost = a.Cost, Written = a.Written, LifeDays = a.LifeDays, Days = a.Days });
            }
        }
    }

    public sealed partial class SeasonPasses
    {
        public EconomyState.PassesState Capture() => new EconomyState.PassesState
        {
            Holders = Holders, SoldToday = SoldToday, SoldNumber = _soldNumber, OpenedDay = _openedDay, ClosedDay = _closedDay, Season = _season,
            Batches = _batches.Select(b => (b.Count, b.FirstDay, b.LastDay, b.PriceCents)).ToArray(),
        };

        public void Restore(EconomyState.PassesState s)
        {
            (Holders, SoldToday, _soldNumber, _openedDay, _closedDay, _season) = (s.Holders, s.SoldToday, s.SoldNumber, s.OpenedDay, s.ClosedDay, s.Season);
            _batches.Clear();
            _batches.AddRange(s.Batches.Select(b => new Batch { Count = b.Item1, FirstDay = b.Item2, LastDay = b.Item3, PriceCents = b.Item4 }));
        }
    }
}

namespace ChairliftCo.Core.Guests
{
    public sealed partial class VisitorStats
    {
        internal Economy.EconomyState.VisitorsState Capture() => new Economy.EconomyState.VisitorsState
        {
            Visitors = Visitors, Admitted = Admitted, DayTickets = DayTickets, PassVisits = PassVisits, LostTotal = LostTotal, Recovered = Recovered, Runs = Runs, Meals = Meals, MealsTooDear = MealsTooDear,
            MealsOverBudget = MealsOverBudget, MealsMissed = MealsMissed, AverageSatisfaction = AverageSatisfaction, AverageLiftWaitSeconds = AverageLiftWaitSeconds, Lost = Lost.Select(l => (l.Key, l.Value)).ToArray(),
        };

        /// <summary>Without the opinions: they have gone into the reputation on the evening itself.</summary>
        internal static VisitorStats Of(Economy.EconomyState.VisitorsState s) => new VisitorStats
        {
            Visitors = s.Visitors, Admitted = s.Admitted, DayTickets = s.DayTickets, PassVisits = s.PassVisits, LostTotal = s.LostTotal, Recovered = s.Recovered, Runs = s.Runs, Meals = s.Meals, MealsTooDear = s.MealsTooDear,
            MealsOverBudget = s.MealsOverBudget, MealsMissed = s.MealsMissed, AverageSatisfaction = s.AverageSatisfaction, AverageLiftWaitSeconds = s.AverageLiftWaitSeconds,
            Lost = s.Lost.Select(l => new KeyValuePair<string, int>(l.Item1, l.Item2)).ToList(), Opinions = Array.Empty<double>(),
        };
    }
}

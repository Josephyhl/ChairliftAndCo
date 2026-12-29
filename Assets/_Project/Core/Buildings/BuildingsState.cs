using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// The buildings of a resort and all that goes on in them at one moment (Steps 12.3–12.5): who stands in which line since when, whose
    /// set, seat, meal and parking space is whose, and the day's figures. Buildings are named by their ids.
    /// </summary>
    [Serializable]
    public sealed class BuildingsState
    {
        public SiteState[] Sites;

        /// <summary>Torn down, but guests still have their sets or cars, or the day's tickets were sold there.</summary>
        public SiteState[] Former;

        public int NextId;
        public int[] Named;
        public TicketsState Tickets;
        public RentalsState Rentals;
        public ParkingState Parking;
        public RestaurantsState Restaurants;

        [Serializable]
        public struct SiteState
        {
            public int Id, Level;
            public string Name;
            public FacilityKind Kind;
            public double East, North, FacingDegrees;
            public bool Starter, IsOpen, OpensNext;
            public int Seats, KitchenStations, TicketServers, RentalCounters, RentalSets, ParkingSpaces;
        }

        [Serializable]
        public struct QueueState
        {
            /// <summary>Guest, joined at, patience in seconds; in their order.</summary>
            public (int, double, double)[] Line;

            /// <summary>Guest, started at, ends at, waited.</summary>
            public (int, double, double, double)[] Busy;

            public int Servers, Served, Abandoned, Unavailable, Started;
            public double Clock, TotalWaitSeconds, LongestWaitSeconds;
        }

        [Serializable]
        public sealed class TicketsState
        {
            public PointState[] Points;

            /// <summary>Guest, kind, dollars, seconds, building.</summary>
            public (int, AdmissionKind, long, double, int)[] Records;

            /// <summary>Building, guests admitted there.</summary>
            public (int, int)[] AdmittedAt;

            /// <summary>Guest, joined at, patience, price: their window closed and they look for another.</summary>
            public (int, double, double, long)[] Displaced;

            public int GaveUp, ServersWhenGivenUp, PaidVisits, PassesScanned;
            public long TicketRevenue;
        }

        [Serializable]
        public struct PointState
        {
            public int Site, Servers;
            public bool IsOpen;
            public QueueState Queue;

            /// <summary>Guest, price.</summary>
            public (int, long)[] Prices;
        }

        [Serializable]
        public sealed class RentalsState
        {
            public DeskState[] Desks;

            /// <summary>Guest, price.</summary>
            public (int, long)[] Prices;

            /// <summary>Guest, building.</summary>
            public (int, int)[] RentedFrom;

            /// <summary>Guest, patience.</summary>
            public (int, double)[] Patience;

            /// <summary>Guest, joined at, patience.</summary>
            public (int, double, double)[] Displaced;

            public int[] Redirected, RentedToday;
            public int Rented, Returned, GaveUp, CountersWhenGivenUp;
            public long Revenue;
        }

        [Serializable]
        public struct DeskState
        {
            public int Site, Sets, Available, Counters, RentedToday, Returned;
            public long Revenue, UpkeepCost;
            public bool IsOpen;
            public QueueState Queue;
        }

        [Serializable]
        public sealed class ParkingState
        {
            public LotState[] Lots;
            public int ParkedToday, SentToAnotherLot, TurnedAwayFull;
            public long Revenue;
        }

        [Serializable]
        public struct LotState
        {
            public int Site, Spaces, ParkedToday, SentElsewhere;
            public long Revenue;
            public bool IsOpen;

            /// <summary>Whose cars.</summary>
            public int[] Cars;
        }

        [Serializable]
        public sealed class RestaurantsState
        {
            public RestaurantState[] All;
            public EventState[] Pending;
            public double Now;
            public bool DayOpen;
            public int SeatsWhenGivenUp;
        }

        [Serializable]
        public struct RestaurantState
        {
            public int Site;
            public int[] GuestAtSeat;

            /// <summary>Guest, since, walk in seconds, patience, price.</summary>
            public (int, double, double, double, long)[] Line;

            /// <summary>Guest, done eating at.</summary>
            public (int, double)[] EndsAt;

            /// <summary>Guest, meal ready at, waited, price.</summary>
            public (int, double, double, long)[] Handover;

            public double[] StationFree;
            public int UsualMeals, MealsPerDay, Served, Prepared, Sold, Wasted, SentElsewhere, LeftHungry;
            public long IngredientDollars, MealRevenue, FoodBought;
            public double LongestWaitSeconds;
            public bool IsOpen;
        }

        [Serializable]
        public struct EventState
        {
            public MealEventKind Kind;
            public int Guest, Site;
            public double Seconds, WaitedSeconds;
            public long Dollars;
        }

        public static BuildingsState Of(FacilityPlan plan, TicketWindows tickets, Rentals rentals, Parking parking, Restaurants restaurants)
        {
            var sites = new Dictionary<int, FacilitySite>();
            int Id(FacilitySite site)
            {
                if (site == null) return 0;
                sites[site.Id] = site;
                return site.Id;
            }

            var state = plan.Capture();
            state.Tickets = tickets.Capture(Id);
            state.Rentals = rentals.Capture(Id);
            state.Parking = parking.Capture(Id);
            state.Restaurants = restaurants.Capture(Id);
            state.Former = sites.Values.Where(s => plan.Find(s.Id) == null).Select(s => s.Capture()).ToArray();
            return state;
        }

        /// <summary>Puts everything back into a plan and services that are still empty. Throws when a building is named that there is none of.</summary>
        public void Restore(FacilityPlan plan, TicketWindows tickets, Rentals rentals, Parking parking, Restaurants restaurants, Funds funds)
        {
            plan.Restore(this);
            var former = Former.Select(FacilitySite.Of).ToDictionary(s => s.Id);
            FacilitySite Site(int id) => id == 0 ? null : plan.Find(id) ?? (former.TryGetValue(id, out var site) ? site : throw new ArgumentException("There is no building " + id + "."));
            tickets.Restore(Tickets, Site);
            rentals.Restore(Rentals, Site);
            parking.Restore(Parking, Site);
            restaurants.Restore(Restaurants, Site, funds);
        }

        /// <summary>By key: nobody goes through these tables in the order they were filled.</summary>
        internal static (int, T)[] Rows<T>(Dictionary<int, T> table) => table.OrderBy(row => row.Key).Select(row => (row.Key, row.Value)).ToArray();

        internal static int[] Rows(HashSet<int> set) => set.OrderBy(id => id).ToArray();

        internal static void Fill<T>(Dictionary<int, T> table, (int, T)[] rows)
        {
            table.Clear();
            foreach (var (key, value) in rows) table.Add(key, value);
        }
    }

    public sealed partial class FacilitySite
    {
        internal BuildingsState.SiteState Capture() => new BuildingsState.SiteState
        {
            Id = Id, Level = Level, Name = Name, Kind = Kind, East = Footprint.Center.East, North = Footprint.Center.North, FacingDegrees = Footprint.FacingDegrees,
            Starter = Starter, IsOpen = IsOpen, OpensNext = OpensNext, Seats = Added.Seats, KitchenStations = Added.KitchenStations, TicketServers = Added.TicketServers,
            RentalCounters = Added.RentalCounters, RentalSets = Added.RentalSets, ParkingSpaces = Added.ParkingSpaces,
        };

        internal static FacilitySite Of(BuildingsState.SiteState s) => new FacilitySite(s.Id, s.Name, new FacilityFootprint(FacilityCatalog.Get(s.Kind), new MapPoint(s.East, s.North), s.FacingDegrees), s.Starter)
        {
            Level = s.Level, IsOpen = s.IsOpen, OpensNext = s.OpensNext, Added = new FacilityCapacity(s.Seats, s.KitchenStations, s.TicketServers, s.RentalCounters, s.RentalSets, s.ParkingSpaces),
        };
    }

    public sealed partial class FacilityPlan
    {
        internal BuildingsState Capture() => new BuildingsState { Sites = _sites.Select(s => s.Capture()).ToArray(), NextId = _nextId, Named = (int[])_named.Clone() };

        internal void Restore(BuildingsState s)
        {
            _sites.Clear();
            foreach (var site in s.Sites)
            {
                if (site.Id >= s.NextId || Find(site.Id) != null) throw new ArgumentException("Two buildings have the number " + site.Id + ".");
                _sites.Add(FacilitySite.Of(site));
            }

            _nextId = s.NextId;
            Array.Copy(s.Named, _named, _named.Length);
            Version++;
        }
    }

    public sealed partial class ServiceQueue
    {
        internal BuildingsState.QueueState Capture() => new BuildingsState.QueueState
        {
            Line = _line.ToArray(), Busy = _busy.ToArray(), Servers = _servers, Served = Served, Abandoned = Abandoned, Unavailable = Unavailable, Started = Started,
            Clock = _clock, TotalWaitSeconds = TotalWaitSeconds, LongestWaitSeconds = LongestWaitSeconds,
        };

        internal void Restore(BuildingsState.QueueState s)
        {
            _line.Clear();
            _line.AddRange(s.Line);
            _busy.Clear();
            _busy.AddRange(s.Busy);
            (Servers, Served, Abandoned, Unavailable, Started) = (s.Servers, s.Served, s.Abandoned, s.Unavailable, s.Started);
            (_clock, TotalWaitSeconds, LongestWaitSeconds) = (s.Clock, s.TotalWaitSeconds, s.LongestWaitSeconds);
        }
    }

    public sealed partial class TicketPoint
    {
        internal BuildingsState.PointState Capture(Func<FacilitySite, int> id) =>
            new BuildingsState.PointState { Site = id(Site), Servers = _servers, IsOpen = IsOpen, Queue = Queue.Capture(), Prices = BuildingsState.Rows(Prices) };

        internal static TicketPoint Of(BuildingsState.PointState s, Func<int, FacilitySite> site, FacilityOperationsSettings ops)
        {
            var point = new TicketPoint(site(s.Site), s.Servers, ops) { IsOpen = s.IsOpen };
            point.Queue.Restore(s.Queue);
            BuildingsState.Fill(point.Prices, s.Prices);
            return point;
        }
    }

    public sealed partial class TicketWindows
    {
        internal BuildingsState.TicketsState Capture(Func<FacilitySite, int> id) => new BuildingsState.TicketsState
        {
            Points = _points.Select(p => p.Capture(id)).ToArray(),
            Records = _records.Select(r => (r.GuestId, r.Kind, r.Dollars, r.Seconds, id(r.Window))).ToArray(),
            AdmittedAt = BuildingsState.Rows(_admittedAt), Displaced = _displaced.ToArray(),
            GaveUp = GaveUp, ServersWhenGivenUp = ServersWhenGivenUp, PaidVisits = PaidVisits, PassesScanned = PassesScanned, TicketRevenue = TicketRevenue,
        };

        internal void Restore(BuildingsState.TicketsState s, Func<int, FacilitySite> site)
        {
            _points.Clear();
            _points.AddRange(s.Points.Select(p => TicketPoint.Of(p, site, Operations)));
            _windows.Clear();
            _windows.AddRange(_points.Where(p => p.IsOpen).Select(p => p.Site));
            _records.Clear();
            _byGuest.Clear();
            foreach (var (guest, kind, dollars, seconds, window) in s.Records)
            {
                var record = new AdmissionRecord(_records.Count + 1, guest, kind, dollars, seconds, site(window));
                _records.Add(record);
                _byGuest.Add(guest, record);
            }

            BuildingsState.Fill(_admittedAt, s.AdmittedAt);
            _displaced.Clear();
            _displaced.AddRange(s.Displaced);
            (GaveUp, ServersWhenGivenUp, PaidVisits, PassesScanned, TicketRevenue) = (s.GaveUp, s.ServersWhenGivenUp, s.PaidVisits, s.PassesScanned, s.TicketRevenue);
            _planVersion = -1;
        }
    }

    public sealed partial class RentalDesk
    {
        internal BuildingsState.DeskState Capture(Func<FacilitySite, int> id) => new BuildingsState.DeskState
        {
            Site = id(Site), Sets = Sets, Available = Available, Counters = _counters, RentedToday = RentedToday, Returned = Returned, Revenue = Revenue, UpkeepCost = UpkeepCost, IsOpen = IsOpen, Queue = Queue.Capture(),
        };

        internal static RentalDesk Of(BuildingsState.DeskState s, Func<int, FacilitySite> site, FacilityOperationsSettings ops)
        {
            var desk = new RentalDesk(site(s.Site), s.Sets, s.Counters, ops)
            {
                Available = s.Available, RentedToday = s.RentedToday, Returned = s.Returned, Revenue = s.Revenue, UpkeepCost = s.UpkeepCost, IsOpen = s.IsOpen,
            };
            desk.Queue.Restore(s.Queue);
            return desk;
        }
    }

    public sealed partial class Rentals
    {
        internal BuildingsState.RentalsState Capture(Func<FacilitySite, int> id) => new BuildingsState.RentalsState
        {
            Desks = _desks.Select(d => d.Capture(id)).ToArray(), Prices = BuildingsState.Rows(_prices), RentedFrom = _rentedFrom.OrderBy(r => r.Key).Select(r => (r.Key, id(r.Value.Site))).ToArray(),
            Patience = BuildingsState.Rows(_patience), Displaced = _displaced.ToArray(), Redirected = BuildingsState.Rows(_redirected), RentedToday = BuildingsState.Rows(_rentedToday),
            Rented = RentedToday, Returned = Returned, GaveUp = GaveUp, CountersWhenGivenUp = CountersWhenGivenUp, Revenue = Revenue,
        };

        internal void Restore(BuildingsState.RentalsState s, Func<int, FacilitySite> site)
        {
            _desks.Clear();
            _desks.AddRange(s.Desks.Select(d => RentalDesk.Of(d, site, Operations)));
            BuildingsState.Fill(_prices, s.Prices);
            BuildingsState.Fill(_patience, s.Patience);
            _rentedFrom.Clear();
            foreach (var (guest, desk) in s.RentedFrom) _rentedFrom.Add(guest, Of(desk) ?? throw new ArgumentException("Guest " + guest + " has a set from nowhere."));
            _displaced.Clear();
            _displaced.AddRange(s.Displaced);
            _redirected.Clear();
            _redirected.UnionWith(s.Redirected);
            _rentedToday.Clear();
            _rentedToday.UnionWith(s.RentedToday);
            (RentedToday, Returned, GaveUp, CountersWhenGivenUp, Revenue) = (s.Rented, s.Returned, s.GaveUp, s.CountersWhenGivenUp, s.Revenue);
            _planVersion = -1;
        }
    }

    public sealed partial class ParkingLotSpaces
    {
        internal BuildingsState.LotState Capture(Func<FacilitySite, int> id) =>
            new BuildingsState.LotState { Site = id(Site), Spaces = Spaces, ParkedToday = ParkedToday, SentElsewhere = SentElsewhere, Revenue = Revenue, IsOpen = IsOpen, Cars = BuildingsState.Rows(_cars) };

        internal static ParkingLotSpaces Of(BuildingsState.LotState s, Func<int, FacilitySite> site)
        {
            var lot = new ParkingLotSpaces(site(s.Site), s.Spaces) { ParkedToday = s.ParkedToday, SentElsewhere = s.SentElsewhere, Revenue = s.Revenue, IsOpen = s.IsOpen };
            lot._cars.UnionWith(s.Cars);
            return lot;
        }
    }

    public sealed partial class Parking
    {
        internal BuildingsState.ParkingState Capture(Func<FacilitySite, int> id) => new BuildingsState.ParkingState
        {
            Lots = _lots.Select(l => l.Capture(id)).ToArray(), ParkedToday = ParkedToday, SentToAnotherLot = SentToAnotherLot, TurnedAwayFull = TurnedAwayFull, Revenue = Revenue,
        };

        internal void Restore(BuildingsState.ParkingState s, Func<int, FacilitySite> site)
        {
            _lots.Clear();
            _carOf.Clear();
            foreach (var saved in s.Lots)
            {
                var lot = ParkingLotSpaces.Of(saved, site);
                _lots.Add(lot);
                foreach (int guest in saved.Cars) _carOf.Add(guest, lot);
            }

            (ParkedToday, SentToAnotherLot, TurnedAwayFull, Revenue) = (s.ParkedToday, s.SentToAnotherLot, s.TurnedAwayFull, s.Revenue);
            _planVersion = -1;
        }
    }

    public sealed partial class DiningRoom
    {
        internal int[] Capture() => (int[])_guestAt.Clone();

        internal static DiningRoom Of(FacilitySite site, int[] guestAt)
        {
            var room = new DiningRoom(site);
            if (room.Seats < guestAt.Length) throw new ArgumentException(site.Name + " has " + room.Seats + " seats, not " + guestAt.Length + ".");
            for (int seat = 0; seat < guestAt.Length; seat++)
            {
                room._guestAt[seat] = guestAt[seat];
                if (guestAt[seat] != 0) room._seatOf.Add(guestAt[seat], seat);
            }

            return room;
        }
    }

    public sealed partial class DiningRoomSet
    {
        internal void Restore(IEnumerable<DiningRoom> rooms)
        {
            _rooms.Clear();
            _rooms.AddRange(rooms);
            _planVersion = -1;
        }
    }

    public sealed partial class Restaurant
    {
        internal BuildingsState.RestaurantState Capture(Func<FacilitySite, int> id) => new BuildingsState.RestaurantState
        {
            Site = id(Site), GuestAtSeat = Room.Capture(), Line = _line.Select(w => (w.GuestId, w.Since, w.WalkSeconds, w.Patience, w.Dollars)).ToArray(), EndsAt = BuildingsState.Rows(_endsAt),
            Handover = _handover.OrderBy(h => h.Key).Select(h => (h.Key, h.Value.at, h.Value.waited, h.Value.dollars)).ToArray(), StationFree = (double[])_stationFree.Clone(),
            UsualMeals = _defaultMeals, MealsPerDay = _mealsPerDay, Served = Served, Prepared = Prepared, Sold = Sold, Wasted = Wasted, SentElsewhere = SentElsewhere, LeftHungry = LeftHungry,
            IngredientDollars = _ingredientDollars, MealRevenue = MealRevenue, FoodBought = FoodBought, LongestWaitSeconds = LongestWaitSeconds, IsOpen = IsOpen,
        };

        internal static Restaurant Of(BuildingsState.RestaurantState s, Func<int, FacilitySite> site)
        {
            var r = new Restaurant(DiningRoom.Of(site(s.Site), s.GuestAtSeat), s.UsualMeals, s.StationFree.Length)
            {
                _mealsPerDay = s.MealsPerDay, _ingredientDollars = s.IngredientDollars, _stationFree = (double[])s.StationFree.Clone(), Served = s.Served, Prepared = s.Prepared, Sold = s.Sold, Wasted = s.Wasted,
                SentElsewhere = s.SentElsewhere, LeftHungry = s.LeftHungry, MealRevenue = s.MealRevenue, FoodBought = s.FoodBought, LongestWaitSeconds = s.LongestWaitSeconds, IsOpen = s.IsOpen,
            };
            foreach (var (guest, since, walk, patience, dollars) in s.Line) r._line.Add(new InLineEntry(guest, since, walk, patience, dollars));
            BuildingsState.Fill(r._endsAt, s.EndsAt);
            foreach (var (guest, at, waited, dollars) in s.Handover) r._handover.Add(guest, (at, waited, dollars));
            return r;
        }
    }

    public sealed partial class Restaurants
    {
        internal BuildingsState.RestaurantsState Capture(Func<FacilitySite, int> id) => new BuildingsState.RestaurantsState
        {
            All = _all.Select(r => r.Capture(id)).ToArray(), Now = _now, DayOpen = DayOpen, SeatsWhenGivenUp = SeatsWhenGivenUp,
            Pending = _pending.Select(e => new BuildingsState.EventState { Kind = e.Kind, Guest = e.GuestId, Site = id(e.Restaurant?.Site), Seconds = e.Seconds, WaitedSeconds = e.WaitedSeconds, Dollars = e.Dollars }).ToArray(),
        };

        internal void Restore(BuildingsState.RestaurantsState s, Func<int, FacilitySite> site, Funds funds)
        {
            _all.Clear();
            _all.AddRange(s.All.Select(r => Restaurant.Of(r, site)));
            _rooms.Restore(_all.Select(r => r.Room));
            _pending.Clear();
            foreach (var e in s.Pending)
            {
                // One torn down since is not among the others, but its guests have yet to hear of it.
                var of = e.Site == 0 ? null : Of(e.Site) ?? new Restaurant(new DiningRoom(site(e.Site)), 0, 1);
                _pending.Add(new MealEvent(e.Kind, e.Guest, of, e.Seconds, e.WaitedSeconds, e.Dollars));
            }

            (_now, DayOpen, SeatsWhenGivenUp) = (s.Now, s.DayOpen, s.SeatsWhenGivenUp);
            _funds = funds;
        }
    }
}

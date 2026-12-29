using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Runtime.Guests
{
    /// <summary>What a saved game keeps of the guests' day (Step 12.5). All that is worked out from the resort is worked out again.</summary>
    public sealed partial class GuestTraffic
    {
        /// <summary>
        /// The day as it is at the end of the last tick. If a trail or a lift was taken down since, whoever was on it is seen to first, as the
        /// next tick would begin with: the saved day and this one go on alike.
        /// </summary>
        public TrafficState Capture()
        {
            var roster = guests.Roster;
            if (!DayEnded && !DayOver)
            {
                SyncRoutes();
                if (LiftsCarryGuests) SyncLifts(roster, LiftSeconds);
            }

            var routes = new List<GuestRoute>();
            var numbers = new Dictionary<GuestRoute, int>();
            int RouteOf(GuestRoute route)
            {
                if (numbers.TryGetValue(route, out int n)) return n;
                routes.Add(route);
                return numbers[route] = routes.Count - 1;
            }

            var former = new SortedDictionary<int, string>();
            int LiftOf(BuiltLift lift)
            {
                if (lift == null) return 0;
                if (!ReferenceEquals(liftTool.Lifts.Find(lift.Id), lift)) former[lift.Id] = lift.Name;
                return lift.Id;
            }

            // A building that was sold a moment ago is named only where somebody has yet to hear of it, and that is with the buildings.
            int Here(FacilitySite site) => site != null && facilityTool.Plan.Find(site.Id) != null ? site.Id : 0;
            static (int, T)[] Sorted<T>(Dictionary<int, T> of) => of.OrderBy(p => p.Key).Select(p => (p.Key, p.Value)).ToArray();

            var state = new TrafficState
            {
                Guests = GuestsState.Of(roster, _requests),
                DayByDay = DayByDay, DayEnded = DayEnded, DayOver = DayOver, LiftTimeSet = _liftTimeSet, FoodDayOpened = _foodDayOpened, FoodDayClosed = _foodDayClosed,
                Standstill = _suspended == null ? Standstill.None : _suspended == AllHeld ? Standstill.LiftsHeld : Standstill.TrailsClosed,
                Ticks = Movement.TickCount, OpenedAtHours = _openedAtHours, LiftTimeOffset = _liftTimeOffset, ServiceSeconds = _serviceSeconds, LastBaseArrival = _lastBaseArrival,
                MealsServed = MealsServed, SentToAnotherRestaurant = SentToAnotherRestaurant, LeftHungry = LeftHungry, GaveUpWaiting = GaveUpWaiting, ClosureReroutes = ClosureReroutes, Recoveries = Recoveries,
                CompletedRuns = CompletedRuns, CompletedLoops = CompletedLoops, LeftTheTrails = LeftTheTrails, LiftChoices = LiftChoices, LeftForAnotherLift = LeftForAnotherLift, ImpatientChoices = ImpatientChoices,
                ConnectorTrips = ConnectorTrips, NoWayDown = NoWayDown, ForcedDescents = ForcedDescents, ChosenDescents = ChosenDescents,
                Movers = Movement.Capture(RouteOf),
                Rides = Sorted(_rides), Loops = Sorted(_loops), JoinedAt = Sorted(_joinedAt), Leaving = Sorted(_leaving),
                Departures = _departures.Select(d => d.Capture()).ToArray(),
                Services = _completed.Select(c => new TrafficState.ServiceState { Kind = c.Kind, GuestId = c.GuestId, Site = Here(c.Site), Seconds = c.Seconds, WaitedSeconds = c.WaitedSeconds, Dollars = c.Dollars }).ToArray(),
                Visits = _visits.OrderBy(v => v.Key).Select(v => new TrafficState.VisitState { GuestId = v.Key, Steps = v.Value.Steps.Select(s => (s.Stage, s.Seconds, s.Detail)).ToArray() }).ToArray(),
                Meals = _meals.OrderBy(m => m.Key).Select(m => new TrafficState.MealState
                {
                    GuestId = m.Key, TopLift = LiftOf(m.Value.Top), Restaurant = Here(m.Value.Restaurant?.Site), At = m.Value.At != null ? PlaceState.Of(m.Value.At) : (PlaceState?)null,
                    StandingAt = m.Value.StandingAt is MapPoint p ? (p.East, p.North) : ((double, double)?)null, AfterDescent = m.Value.AfterDescent, Tried = m.Value.Tried.Select(r => Here(r.Site)).Where(id => id != 0).OrderBy(id => id).ToArray(),
                }).ToArray(),
            };

            // In the order of their guests, so that the same day always gives the same save.
            state.Descents = _descents.Select(d => (Route: RouteOf(d.Key), d.Value)).OrderBy(d => d.Route).Select(d => d.Value.Capture(d.Route, LiftOf)).ToArray();
            state.Trips = _trips.Select(t => (Route: RouteOf(t.Key), t.Value)).OrderBy(t => t.Route).Select(t => new TrafficState.TripState
            {
                Route = t.Route, At = t.Value.Legs.IndexOf(t.Value.Current), ToLift = LiftOf(t.Value.ToLift), AfterDescent = t.Value.AfterDescent, HomeReason = t.Value.Reason,
                Legs = t.Value.Legs.Select(l => new TrafficState.LegState { Route = RouteOf(l.Route), Pieces = PieceState.Of(l.Pieces), Trails = l.TrailIds?.ToArray() }).ToArray(),
            }).ToArray();
            state.Routes = routes.Select(r => r.Capture()).ToArray();
            state.FormerLifts = former.Select(f => (f.Key, f.Value)).ToArray();
            return state;
        }

        /// <summary>
        /// A saved day in place of this one. The trails, lifts, buildings and the snow must be back already; whoever is on a lift, in a line or at a
        /// table is with them. Throws when something named is not there.
        /// </summary>
        public void Restore(TrafficState s)
        {
            var trails = trailTool.Network;
            _requests.Clear();
            var roster = guests.Restore(s.Guests, trails, _requests);
            GuestRoute[] routes = s.Routes.Select(r => GuestRoute.Of(r, terrain.Query.HeightAt)).ToArray();
            var former = s.FormerLifts.ToDictionary(f => f.Item1, f => BuiltLift.Former(f.Item1, f.Item2));
            BuiltLift LiftOf(int id) => id == 0 ? null : former.TryGetValue(id, out var gone) ? gone : liftTool.Lifts.Find(id) ?? throw new ArgumentException("There is no lift " + id + ".");
            Restaurant RestaurantOf(int id) => id == 0 ? null : facilityTool.Restaurants.Of(id) ?? throw new ArgumentException("There is no restaurant " + id + ".");
            void Fill<T>(Dictionary<int, T> into, (int, T)[] from)
            {
                into.Clear();
                foreach (var (guest, value) in from) into.Add(guest, value);
            }

            _movement = null;
            Movement.Restore(s.Ticks, s.Movers, routes, roster);
            (DayByDay, DayEnded, DayOver, _liftTimeSet, _foodDayOpened, _foodDayClosed) = (s.DayByDay, s.DayEnded, s.DayOver, s.LiftTimeSet, s.FoodDayOpened, s.FoodDayClosed);
            _suspended = s.Standstill == Standstill.None ? null : s.Standstill == Standstill.LiftsHeld ? AllHeld : AllClosed;
            (_openedAtHours, _liftTimeOffset, _serviceSeconds, _lastBaseArrival) = (s.OpenedAtHours, s.LiftTimeOffset, s.ServiceSeconds, s.LastBaseArrival);
            (MealsServed, SentToAnotherRestaurant, LeftHungry, GaveUpWaiting, ClosureReroutes, Recoveries) = (s.MealsServed, s.SentToAnotherRestaurant, s.LeftHungry, s.GaveUpWaiting, s.ClosureReroutes, s.Recoveries);
            (CompletedRuns, CompletedLoops, LeftTheTrails, LiftChoices, LeftForAnotherLift, ImpatientChoices) = (s.CompletedRuns, s.CompletedLoops, s.LeftTheTrails, s.LiftChoices, s.LeftForAnotherLift, s.ImpatientChoices);
            (ConnectorTrips, NoWayDown, ForcedDescents, ChosenDescents) = (s.ConnectorTrips, s.NoWayDown, s.ForcedDescents, s.ChosenDescents);
            Fill(_rides, s.Rides);
            Fill(_loops, s.Loops);
            Fill(_joinedAt, s.JoinedAt);
            Fill(_leaving, s.Leaving);
            _departures.Clear();
            _departures.AddRange(s.Departures.Select(GuestDeparture.Of));
            _completed.Clear();
            _completed.AddRange(s.Services.Select(c => new CompletedService(c.Kind, c.GuestId, c.Site == 0 ? null : facilityTool.Plan.Find(c.Site), c.Seconds, c.Dollars, c.WaitedSeconds)));
            _visits.Clear();
            foreach (var v in s.Visits)
            {
                var visit = _visits[v.GuestId] = new GuestVisit();
                foreach (var (stage, seconds, detail) in v.Steps) visit.Add(stage, seconds, detail);
            }

            _descents.Clear();
            foreach (var d in s.Descents) _descents.Add(routes[d.Route], GuestDescent.Of(d, routes[d.Route], trails, LiftOf));
            _trips.Clear();
            foreach (var t in s.Trips)
            {
                var trip = new GuestTrip(LiftOf(t.ToLift), t.AfterDescent, t.Legs.Select(l => new TripLeg(routes[l.Route], PieceState.ToEdges(l.Pieces)?.ToList(), l.Trails?.ToList())).ToList(), t.HomeReason);
                for (int i = 0; i < t.At; i++) trip.Advance();
                _trips.Add(routes[t.Route], trip);
            }

            _meals.Clear();
            foreach (var m in s.Meals)
            {
                var stop = new MealStop
                {
                    At = m.At?.ToNode(Graph), Top = LiftOf(m.TopLift), StandingAt = m.StandingAt is (double east, double north) ? new MapPoint(east, north) : (MapPoint?)null, AfterDescent = m.AfterDescent,
                    Restaurant = RestaurantOf(m.Restaurant),
                };
                foreach (int id in m.Tried)
                    if (facilityTool.Restaurants.Of(id) is Restaurant tried) stop.Tried.Add(tried);
                _meals.Add(m.GuestId, stop);
            }

            _arrivals.Clear();
            _arrivalOrder.Clear();
            _arrivalRosterCount = -1; // the next to come are looked up again
            _runsStamp = _returnStamp = -1;
            _snowSeen.Clear();
            _leastPatience = _mostPatience = double.NaN;
            LastLiftChoice = null;
            LastChoice = null;
            SyncRoutes(); // so that a trail taken down before the next tick is missed
            if (LiftsCarryGuests && !DayEnded && !DayOver) SyncLifts(roster, LiftSeconds);
        }
    }
}

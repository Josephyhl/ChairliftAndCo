using System;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Guests
{
    /// <summary>
    /// The day on the mountain at the end of a tick (Step 12.5): who is under way on which route and how far, where it leads and what comes
    /// after it, who has gone, and the day's figures. Lifts, trails and buildings are named by their ids, routes by their place in
    /// <see cref="Routes"/>.
    /// </summary>
    [Serializable]
    public sealed class TrafficState
    {
        public GuestsState Guests;
        public bool DayByDay, DayEnded, DayOver, LiftTimeSet, FoodDayOpened, FoodDayClosed;
        public Standstill Standstill;
        public long Ticks;
        public double OpenedAtHours, LiftTimeOffset, ServiceSeconds, LastBaseArrival;

        public int MealsServed, SentToAnotherRestaurant, LeftHungry, GaveUpWaiting, ClosureReroutes, Recoveries, CompletedRuns, CompletedLoops, LeftTheTrails, LiftChoices, LeftForAnotherLift,
            ImpatientChoices, ConnectorTrips, NoWayDown, ForcedDescents, ChosenDescents;

        public RouteState[] Routes;
        public GuestsState.MoverState[] Movers;
        public DescentState[] Descents;
        public TripState[] Trips;
        public MealState[] Meals;

        /// <summary>By guest: rides, loops, when it joined its line, and why it is on its way home.</summary>
        public (int, int)[] Rides, Loops;
        public (int, double)[] JoinedAt;
        public (int, string)[] Leaving;

        public GuestsState.DepartureState[] Departures;
        public ServiceState[] Services;
        public VisitState[] Visits;

        /// <summary>Lifts taken down while somebody was on the way to them.</summary>
        public (int, string)[] FormerLifts;

        [Serializable]
        public struct RouteState
        {
            /// <summary>East and north; the heights are the ground's.</summary>
            public (double, double)[] Points;

            public int TrailId;
            public double WidthMeters;
            public bool HasElevation;
        }

        /// <summary>A run down from a lift, to the line of another (or none: the base).</summary>
        [Serializable]
        public struct DescentState
        {
            public int Route, FromLift, ToLift;

            /// <summary>Trail, from and to, in meters along it.</summary>
            public (int, double, double)[] Legs;
        }

        /// <summary>A way on foot and over connectors to a lift (or none: home).</summary>
        [Serializable]
        public struct TripState
        {
            /// <summary>The route it is keyed by, and which of the legs that is.</summary>
            public int Route, At;

            public int ToLift;
            public bool AfterDescent;
            public string HomeReason;
            public LegState[] Legs;
        }

        [Serializable]
        public struct LegState
        {
            public int Route;

            /// <summary>The trail skied; none on foot.</summary>
            public PieceState[] Pieces;

            public int[] Trails;
        }

        [Serializable]
        public struct MealState
        {
            public int GuestId, TopLift, Restaurant;
            public PlaceState? At;
            public (double, double)? StandingAt;
            public bool AfterDescent;
            public int[] Tried;
        }

        [Serializable]
        public struct ServiceState
        {
            public ServiceKind Kind;
            public int GuestId, Site;
            public double Seconds, WaitedSeconds;
            public long Dollars;
        }

        [Serializable]
        public struct VisitState
        {
            public int GuestId;
            public (GuestVisitStage, double, string)[] Steps;
        }
    }

    /// <summary>Why nothing takes the guests up.</summary>
    public enum Standstill : byte
    {
        None,
        LiftsHeld,
        TrailsClosed,
    }

    public sealed partial class GuestRoute
    {
        public TrafficState.RouteState Capture() => new TrafficState.RouteState { Points = _points.Select(p => (p.East, p.North)).ToArray(), TrailId = TrailId, WidthMeters = WidthMeters, HasElevation = HasElevation };

        public static GuestRoute Of(TrafficState.RouteState s, Func<MapPoint, double> height)
        {
            var points = s.Points.Select(p => new MapPoint(p.Item1, p.Item2)).ToArray();
            return new GuestRoute(points, s.TrailId, s.WidthMeters, s.HasElevation ? points.Select(height).ToArray() : null);
        }
    }

    public sealed partial class GuestDescent
    {
        public TrafficState.DescentState Capture(int route, Func<BuiltLift, int> idOf) => new TrafficState.DescentState
        {
            Route = route, FromLift = idOf(FromLift), ToLift = idOf(ToLift), Legs = Legs.Select(l => (l.Trail.Id, l.FromMeters, l.ToMeters)).ToArray(),
        };

        public static GuestDescent Of(TrafficState.DescentState s, GuestRoute route, TrailNetwork trails, Func<int, BuiltLift> lift) => new GuestDescent(lift(s.FromLift),
            s.Legs.Select(l => new DescentLeg(trails.Find(l.Item1) ?? throw new ArgumentException("There is no trail " + l.Item1 + "."), l.Item2, l.Item3)).ToArray(), lift(s.ToLift), route);
    }
}

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Guests
{
    /// <summary>
    /// Guests skiing the built trails (Step 5.3). Every simulation tick of the linked clock it sends the
    /// next expected guest from the roster to the top of each trail that has room (one departure per
    /// <see cref="DepartureSpacingSeconds"/>, at most <see cref="GuestsPerTrail"/> on a trail) and moves
    /// everyone by distance along the trail's centerline (<see cref="GuestMovement"/>), so arrival times
    /// do not depend on the frame rate. Each guest carves its own seeded S-turns inside the trail (Step 5.4,
    /// <see cref="GuestTurns"/>: never closer than the edge margin to the trail's edge). Every frame it
    /// draws the figures between the last two ticks on the trail surface, facing along their own line,
    /// pitched with the slope and leaning into each turn.
    /// Once a lift is built, lifts carry the guests (Steps 5.7–5.9): guests queue at a lift's entry in the
    /// order they arrive (<see cref="LiftQueue"/>), board from the front one per seat as chairs pass the load
    /// point, ride, unload at the top and ski down a run from the top station (<see cref="GuestDescents"/>:
    /// along merges, down forks they choose) to the queue of the lift at its bottom. Lifts carrying guests
    /// advance on the same ticks, so boardings and arrivals do not depend on the frame rate. Where a descent ends
    /// (a lift's bottom station or the base) the guest chooses the lift to queue for next (Step 6.5,
    /// <see cref="LiftChooser"/>): the one there or another within walking distance, by the runs from its top,
    /// the walk and the expected wait, and walks to it if it is elsewhere. Until arrivals exist (6.8), expected
    /// guests appear at the base one at a time (one per <see cref="DepartureSpacingSeconds"/> divided by the open
    /// lifts) and choose a lift the same way; a guest with no lift to choose goes back to the expected pool.
    /// Without a lift, guests ski each built trail from its top and go back to the expected
    /// pool at the bottom (the development loop of 5.3). Speeds follow the pitch of each guest's line and its skill
    /// (Step 5.5, <see cref="GuestPace"/>): routes carry the terrain's elevation, every guest leaves the top
    /// at its slowest speed and stays within its skill's minimum and maximum; with speed by terrain off,
    /// everyone skis at one fixed speed. Guests keep their distance to whoever is in their way, on any trail
    /// (Step 5.6, <see cref="GuestSpacing"/>), and ski past where their turns carry them apart. At the end of every tick each
    /// guest at the resort grows hungrier and tires or recovers by what it is doing (Step 6.6, <see cref="GuestNeeds"/>) and
    /// asks for admission, rental, a meal or a rest when due; the requests are logged in order and nothing is charged.
    /// Every experience moves the guest's satisfaction with a reason (Step 6.7, <see cref="GuestSatisfaction"/>): finished
    /// runs add; waits beyond comfort (at boarding), impatient choices, long walks, forced descents, no way down, unaffordable
    /// wants and time hungry or tired deduct.
    /// With timed arrivals (Step 6.8, on by default) guests come at their own time of the operating day and are admitted
    /// only if they can afford admission and some lift they can ski from is open (else turned away with the reason); where
    /// they would choose a lift they go home instead once the day is over, they are exhausted or unhappy: walking or skiing
    /// to the base, riding a lift with a way home, or brought back by staff when there is none. A closed lift's queue is
    /// drained at once, each guest choosing again from its bottom station; riders aboard unload as usual. Every departure is
    /// recorded with its reason and the day it had (<see cref="GuestDeparture"/>).
    /// With timed arrivals and the facility tool linked, restaurants serve (Step 7.4, <see cref="Restaurants"/>): they open with
    /// the day (food prepared, staff paid) and close with it (the rest wasted). A hungry guest with a meal it can pay for, at a
    /// place a restaurant's walking path reaches (the base, a lift's bottom or top station), goes to eat instead of choosing a
    /// lift or run: it sits down at the nearest restaurant with food and a free seat (passing full ones), or waits in line at
    /// the nearest with food, and comes back to that place after the meal and the walk. Food gone everywhere, a wait for a
    /// seat too long or a restaurant closing on its line sends it back hungry with a bad review.
    /// Admission goes through a ticket window (Step 7.5, <see cref="TicketWindows"/>): an admitted day guest buys its ticket
    /// (paid once, kept if it leaves early) and a passholder has its pass scanned, one admission record each; without a
    /// ticket window nobody is admitted. A guest without its own gear rents a set at a rental desk on admission (Step 7.6,
    /// <see cref="Rentals"/>), paying once, and returns it to the same desk when it leaves; when every desk is out of sets,
    /// guests who need one are turned away. Guests come by car (Step 7.7, <see cref="Parking"/>): an arriving guest parks at the
    /// lot nearest the base with a free space, going on to another lot of the resort when that one is full; when every lot
    /// is full it is turned away with a bad review. Leaving frees its space.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)] // after SimulationClockDriver advanced the clock this frame
    [AddComponentMenu("Chairlift & Co./Guest Traffic")]
    public sealed partial class GuestTraffic : MonoBehaviour
    {
        public const float DefaultSpeedMetersPerSecond = 8f;
        public const int DefaultGuestsPerTrail = 12;
        public const float DefaultDepartureSpacingSeconds = 4f;

        /// <summary>The trail surface floats this far above the terrain (TrailRibbon); feet stand on it.</summary>
        public const float SurfaceLiftMeters = 0.08f;

        [SerializeField] SimulationClockDriver clock;
        [SerializeField] ResortGuests guests;
        [SerializeField] TrailDrawingTool trailTool;
        [Tooltip("The built lifts guests queue for and ride (Steps 5.7–5.9); without lifts guests ski each trail from its top.")]
        [SerializeField] LiftPlacementTool liftTool;
        [Tooltip("The built facilities whose restaurants serve hungry guests (Step 7.4); optional.")]
        [SerializeField] FacilityPlacementTool facilityTool;
        [SerializeField] TerrainView terrain;
        [Tooltip("Material for the guest figures (the faceted vertex-color shader).")]
        [SerializeField] Material material;
        [Tooltip("Fixed speed for every guest when speed by terrain is off.")]
        [SerializeField, Min(0.5f)] float speedMetersPerSecond = DefaultSpeedMetersPerSecond;
        [Tooltip("Speed by pitch and skill within each skill's limits (Step 5.5); off = the fixed speed.")]
        [SerializeField] bool speedByTerrain = true;
        [Tooltip("Guests keep their distance to the guest ahead and give way at merges (Step 5.6); off = they ski through each other.")]
        [SerializeField] bool spacingEnabled = true;
        [SerializeField, Min(0)] int guestsPerTrail = DefaultGuestsPerTrail;
        [SerializeField, Min(0.1f)] float departureSpacingSeconds = DefaultDepartureSpacingSeconds;
        [Tooltip("S-turns inside the trail (Step 5.4); off = straight down the centerline.")]
        [SerializeField] bool turnsEnabled = true;
        [Tooltip("A board behind each lift's bottom station with its current wait (Step 6.5b).")]
        [SerializeField] bool waitBoards = true;
        [Tooltip("Guests arrive at their own times, are admitted or turned away and go home (Step 6.8); off = the development loop: everyone as fast as spacing allows, never leaving.")]
        [SerializeField] bool timedArrivals = true;

        readonly Dictionary<BuiltTrail, GuestRoute> _routes = new Dictionary<BuiltTrail, GuestRoute>();
        readonly Dictionary<GuestRoute, double> _lastDeparture = new Dictionary<GuestRoute, double>();
        readonly Dictionary<GuestRoute, int> _onRoute = new Dictionary<GuestRoute, int>();
        readonly List<GuestArrival> _arrivals = new List<GuestArrival>();
        readonly List<GuestRequest> _requests = new List<GuestRequest>();
        readonly Dictionary<LiftOperation, BuiltLift> _liftOf = new Dictionary<LiftOperation, BuiltLift>();
        readonly Dictionary<GuestRoute, GuestDescent> _descents = new Dictionary<GuestRoute, GuestDescent>();
        readonly Dictionary<GuestRoute, GuestTrip> _trips = new Dictionary<GuestRoute, GuestTrip>();
        readonly Dictionary<(int node, GuestSkill skill), SortedDictionary<int, LiftApproach>> _approaches = new Dictionary<(int node, GuestSkill skill), SortedDictionary<int, LiftApproach>>();
        double _lastBaseArrival = double.NegativeInfinity;
        readonly Dictionary<int, int> _rides = new Dictionary<int, int>();
        readonly Dictionary<int, double> _joinedAt = new Dictionary<int, double>();
        readonly List<GuestDeparture> _departures = new List<GuestDeparture>();
        readonly Dictionary<int, string> _leaving = new Dictionary<int, string>();
        readonly Dictionary<(int node, GuestSkill skill), LiftApproach> _toBase = new Dictionary<(int node, GuestSkill skill), LiftApproach>();
        readonly Dictionary<(int lift, GuestSkill skill), List<RunOption>> _homeOptions = new Dictionary<(int lift, GuestSkill skill), List<RunOption>>();
        readonly List<Guest> _arrivalOrder = new List<Guest>();
        int _nextArrival, _arrivalRosterCount = -1;
        long _homeStamp = -1;
        ResortDaySettings _day;
        readonly Dictionary<int, int> _loops = new Dictionary<int, int>();
        readonly List<BuiltLift> _liftScratch = new List<BuiltLift>();
        readonly ResortGraphCache _graphs = new ResortGraphCache();
        readonly Dictionary<int, List<RunOption>> _optionsFromTop = new Dictionary<int, List<RunOption>>();
        long _optionsStamp = -1;
        int _approachesVersion = -1;
        Riders _riders;
        GuestMovement _movement;
        GuestFiguresView _view;
        LiftWaitBoards _boards;
        double _liftTimeOffset;
        bool _liftTimeSet;
        readonly Dictionary<int, MealStop> _meals = new Dictionary<int, MealStop>();
        readonly Dictionary<(int lift, bool upper), List<RestaurantChoice>> _restaurantsAt = new Dictionary<(int lift, bool upper), List<RestaurantChoice>>();
        (int plan, int lifts) _restaurantsKey = (-1, -1);
        bool _foodDayOpened, _foodDayClosed;
        readonly Dictionary<int, GuestVisit> _visits = new Dictionary<int, GuestVisit>();
        readonly List<CompletedService> _completed = new List<CompletedService>();
        double _serviceSeconds;

        public SimulationClockDriver Clock { get => clock; set => clock = value; }
        public ResortGuests Guests { get => guests; set => guests = value; }
        public TrailDrawingTool TrailTool { get => trailTool; set => trailTool = value; }
        public LiftPlacementTool LiftTool { get => liftTool; set => liftTool = value; }
        public FacilityPlacementTool FacilityTool { get => facilityTool; set => facilityTool = value; }

        /// <summary>The restaurants guests eat at (Step 7.4): the facility tool's, or null without one.</summary>
        public Restaurants Restaurants => facilityTool != null ? facilityTool.Restaurants : null;

        /// <summary>Guests who sat down to a meal today.</summary>
        public int MealsServed { get; private set; }

        /// <summary>Guests who found a restaurant full and went on to another with a free seat (or waited in line at the nearest).</summary>
        public int SentToAnotherRestaurant { get; private set; }

        /// <summary>Guests who looked for a meal and went back hungry (sold out, waited too long, closed).</summary>
        public int LeftHungry { get; private set; }

        /// <summary>The ticket windows guests are admitted at (Step 7.5): the facility tool's, or null without one.</summary>
        public TicketWindows TicketWindows => facilityTool != null ? facilityTool.TicketWindows : null;

        /// <summary>The rental desks guests rent their sets at (Step 7.6): the facility tool's, or null without one.</summary>
        public Rentals Rentals => facilityTool != null ? facilityTool.Rentals : null;

        /// <summary>The parking lots guests park at (Step 7.7): the facility tool's, or null without one.</summary>
        public Parking Parking => facilityTool != null ? facilityTool.Parking : null;

        /// <summary>Every service completed today, in order (Step 7.8): tickets, pass scans, rentals, returns and meals; the paid ones are in the ledger (<see cref="ServiceLedger"/>).</summary>
        public IReadOnlyList<CompletedService> CompletedServices => _completed;

        /// <summary>The guest's visit so far (Step 7.8), or null before it arrived.</summary>
        public GuestVisit VisitOf(int guestId) => _visits.TryGetValue(guestId, out var v) ? v : null;

        /// <summary>The simulation time the service lines were last run to (Step 7.8).</summary>
        public double ServiceSeconds => _serviceSeconds;

        /// <summary>Guests who gave up in a ticket or rental line, or found no set anywhere, and went home (Step 7.8).</summary>
        public int GaveUpWaiting { get; private set; }

        double _leastPatience = double.NaN, _mostPatience = double.NaN;

        /// <summary>
        /// How long <paramref name="guest"/> waits in a line whose waits run from <paramref name="least"/> to <paramref name="most"/>
        /// (Step 7.8 balancing): its own patience placed within the guests' range (every profile's least to most).
        /// </summary>
        public double WaitFor(Guest guest, double least, double most)
        {
            if (double.IsNaN(_leastPatience))
            {
                var profiles = guests != null ? guests.Roster.Settings.Profiles : GuestProfile.Defaults();
                _leastPatience = double.PositiveInfinity;
                _mostPatience = double.NegativeInfinity;
                foreach (var p in profiles)
                {
                    _leastPatience = System.Math.Min(_leastPatience, p.MinPatienceSeconds);
                    _mostPatience = System.Math.Max(_mostPatience, p.MaxPatienceSeconds);
                }
            }

            return ServicePatience.Of(guest.PatienceSeconds, _leastPatience, _mostPatience, least, most);
        }

        double TicketPatience(Guest g) => WaitFor(g, TicketWindows.Operations.TicketMinWaitSeconds, TicketWindows.Operations.TicketMaxWaitSeconds);
        double RentalPatience(Guest g) => WaitFor(g, Rentals.Operations.RentalMinWaitSeconds, Rentals.Operations.RentalMaxWaitSeconds);
        double MealPatience(Guest g) => WaitFor(g, Restaurants.Settings.MinWaitSeconds, Restaurants.Settings.MaxWaitSeconds);

        void Log(Guest guest, GuestVisitStage stage, double seconds, string detail = null)
        {
            if (!timedArrivals || facilityTool == null) return;
            if (!_visits.TryGetValue(guest.Id, out var visit)) _visits[guest.Id] = visit = new GuestVisit();
            visit.Add(stage, seconds, detail);
        }

        /// <summary>Where the guest is eating or waiting to eat, or null.</summary>
        public Restaurant EatingAt(int guestId) => _meals.TryGetValue(guestId, out var stop) ? stop.Restaurant : null;
        public TerrainView Terrain { get => terrain; set => terrain = value; }
        public Material Material { get => material; set => material = value; }
        public float SpeedMetersPerSecond { get => speedMetersPerSecond; set => speedMetersPerSecond = Mathf.Max(0.5f, value); }
        public int GuestsPerTrail { get => guestsPerTrail; set => guestsPerTrail = Mathf.Max(0, value); }
        public float DepartureSpacingSeconds { get => departureSpacingSeconds; set => departureSpacingSeconds = Mathf.Max(0.1f, value); }
        public bool TurnsEnabled { get => turnsEnabled; set => turnsEnabled = value; }
        public bool SpeedByTerrain { get => speedByTerrain; set => speedByTerrain = value; }

        /// <summary>Timed arrivals, admission and departures (Step 6.8); off = the development loop.</summary>
        public bool TimedArrivals { get => timedArrivals; set => timedArrivals = value; }

        /// <summary>The operating day and when guests leave (Step 6.8).</summary>
        public ResortDaySettings Day
        {
            get => _day ??= new ResortDaySettings();
            set => _day = value;
        }

        /// <summary>Every departure so far (turned away, left, recovered), in order.</summary>
        public IReadOnlyList<GuestDeparture> Departures => _departures;

        /// <summary>Guests taken out of a closed lift's queue to choose again (Step 6.8).</summary>
        public int ClosureReroutes { get; private set; }

        /// <summary>Guests brought back to the base by staff: no way home they could take (Step 6.8).</summary>
        public int Recoveries { get; private set; }

        /// <summary>Whether the guest is heading home, and why (null when not).</summary>
        public string LeavingReason(int guestId) => _leaving.TryGetValue(guestId, out var r) ? r : null;

        /// <summary>Every guest counted once: expected, at the resort, turned away, left or recovered (Step 6.8).</summary>
        public GuestAccount Account() => guests != null ? GuestAccount.Of(guests.Roster, _departures) : new GuestAccount();

        /// <summary>Whether lift wait boards are drawn (Step 6.5b).</summary>
        public bool WaitBoardsEnabled
        {
            get => waitBoards;
            set
            {
                waitBoards = value;
                if (value) return;
                _boards?.Destroy();
                _boards = null;
            }
        }

        /// <summary>The lift wait boards, once drawn (null before the first frame or when off).</summary>
        public LiftWaitBoards WaitBoards => _boards;

        public bool SpacingEnabled
        {
            get => spacingEnabled;
            set
            {
                spacingEnabled = value;
                if (_movement != null) _movement.Spacing = value ? _movement.Spacing ?? new GuestSpacing() : null;
            }
        }

        /// <summary>The movement state, created with the clock's tick length on first use.</summary>
        public GuestMovement Movement => _movement ??= new GuestMovement(clock != null ? clock.Clock.TickDurationSeconds : 0.1)
        {
            Spacing = spacingEnabled ? new GuestSpacing() : null,
        };

        /// <summary>Guests who finished a run so far.</summary>
        public int CompletedRuns { get; private set; }

        /// <summary>Whether lifts carry the guests (any lift built), rather than the trail loop.</summary>
        public bool LiftsCarryGuests => liftTool != null && liftTool.Lifts.Count > 0;

        /// <summary>Descents that ended in a lift's queue: a ride and a run back to a lift (Step 5.9).</summary>
        public int CompletedLoops { get; private set; }

        /// <summary>Loops guest <paramref name="guestId"/> completed.</summary>
        public int LoopsOf(int guestId) => _loops.TryGetValue(guestId, out int n) ? n : 0;

        /// <summary>Descents (or walks to a lift that closed) after which no lift could be chosen: the guest went back to the expected pool.</summary>
        public int LeftTheTrails { get; private set; }

        /// <summary>Lifts chosen at the base or where a descent ended (Step 6.5).</summary>
        public int LiftChoices { get; private set; }

        /// <summary>Lift choices that left the lift the guest stood at for another one (Step 6.5).</summary>
        public int LeftForAnotherLift { get; private set; }

        /// <summary>Lift choices where every line the guest could ski from was beyond its patience (Step 6.5).</summary>
        public int ImpatientChoices { get; private set; }

        /// <summary>Trips to a lift that ski a connector trail on the way (Step 6.5a).</summary>
        public int ConnectorTrips { get; private set; }

        /// <summary>The latest lift choice that chose a lift, or null.</summary>
        public LiftChoice LastLiftChoice { get; private set; }

        /// <summary>Guests on their way to a lift's queue now (walking, or skiing a connector).</summary>
        public int TripCount => _trips.Count;

        /// <summary>Guests walking to a lift now.</summary>
        public int WalkingCount
        {
            get
            {
                int n = 0;
                foreach (var trip in _trips.Values) if (!trip.Current.Skis) n++;
                return n;
            }
        }

        /// <summary>The lift a guest on its way along <paramref name="route"/> is heading for, or null (not a trip to a lift).</summary>
        public BuiltLift TripTo(GuestRoute route) => route != null && _trips.TryGetValue(route, out var t) ? t.ToLift : null;

        /// <summary>Whether <paramref name="route"/> is a walk to a lift (rather than a descent or a connector).</summary>
        public bool IsWalk(GuestRoute route) => route != null && _trips.TryGetValue(route, out var t) && !t.Current.Skis;

        /// <summary>Guests who unloaded at a top station with no way down from it (back to the expected pool).</summary>
        public int NoWayDown { get; private set; }

        /// <summary>Descents taken although none was suitable for the guest's skill (Step 6.4).</summary>
        public int ForcedDescents { get; private set; }

        /// <summary>Ways down chosen at top stations (Step 6.4).</summary>
        public int ChosenDescents { get; private set; }

        /// <summary>The latest run choice of any guest, or null.</summary>
        public RunChoice LastChoice { get; private set; }

        /// <summary>
        /// "Runs      312 chosen · 0 forced · last: guest 12 (intermediate) Ridgeline → Pine Hollow to Lift 1 bottom
        /// station (best of 9 suitable; 4 too hard)", or null before lifts carry guests.
        /// </summary>
        public string ChoiceLine()
        {
            if (!LiftsCarryGuests) return null;
            string last = "";
            if (LastChoice != null)
            {
                var guest = guests != null ? guests.Roster.Find(LastChoice.GuestId) : null;
                last = string.Format(CultureInfo.InvariantCulture, " · last: guest {0}{1} {2}", LastChoice.GuestId,
                    guest != null ? " (" + guest.Skill.ToString().ToLowerInvariant() + ")" : "", LastChoice.Describe(trailTool != null ? trailTool.Network : null));
            }

            return string.Format(CultureInfo.InvariantCulture, "Runs      {0} chosen · {1} forced{2}", ChosenDescents, ForcedDescents, last);
        }

        /// <summary>The resort graph of the built trails and lifts (Step 6.2), rebuilt only when they change.</summary>
        public ResortGraph Graph
        {
            get
            {
                var forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
                var pad = forest != null && forest.StarterSites != null ? forest.StarterSites.Base.Pad : (MapRect?)null;
                return _graphs.Get(trailTool != null ? trailTool.Network : null, liftTool != null ? liftTool.Lifts : null, pad);
            }
        }

        ResortGraph _openGraph;
        (int Graph, int Open) _openKey;

        /// <summary>Goes up whenever <see cref="OpenGraph"/> has become another one: what was found in the old one no longer holds.</summary>
        int _routesVersion;

        /// <summary><see cref="Graph"/> without the trails that are closed now, for want of snow or by the player (Step 10.9): where guests may go.</summary>
        public ResortGraph OpenGraph
        {
            get
            {
                var graph = Graph;
                var now = (_graphs.Version, Mountain?.OpenVersion ?? -1);
                if (_openGraph != null && now == _openKey) return _openGraph;
                _openKey = now;
                _routesVersion++;
                bool closed = false;
                if (Mountain != null) foreach (var trail in Mountain.Snow.Trails) closed |= !trail.IsOpen;
                return _openGraph = closed ? graph.Without(id => !Mountain.IsOpen(id)) : graph;
            }
        }

        /// <summary>
        /// The ways down from a lift's top station (Step 6.4) by trails that are open, listed once until a trail or lift opens or closes. With real snow
        /// those that end where nothing leads back to the base are left out (Step 10.9).
        /// </summary>
        public IReadOnlyList<RunOption> OptionsFromTop(int liftId)
        {
            var graph = OpenGraph;
            long stamp = Mountain != null ? LiftStamp(out _) : _routesVersion;
            if (_optionsStamp != stamp)
            {
                _optionsFromTop.Clear();
                _snowSeen.Clear();
                _optionsStamp = stamp;
            }

            if (!_optionsFromTop.TryGetValue(liftId, out var options))
            {
                _optionsFromTop[liftId] = options = WaysDown(graph, liftId);
                if (Mountain != null)
                {
                    var reach = ReachWith(graph, l => l.Operation.IsOpen);
                    options.RemoveAll(o => !reach.Returns(o.Destination));
                }
            }

            SeeTheSnow(liftId, options);
            return options;
        }

        /// <summary>The same with every trail that stands, closed or not, wherever it leads.</summary>
        public IReadOnlyList<RunOption> AllOptionsFromTop(int liftId)
        {
            var graph = Graph;
            if (Mountain == null) return OptionsFromTop(liftId);
            if (_allOptionsVersion != _graphs.Version)
            {
                _allOptions.Clear();
                _allOptionsVersion = _graphs.Version;
            }

            return _allOptions.TryGetValue(liftId, out var options) ? options : _allOptions[liftId] = WaysDown(graph, liftId);
        }

        readonly Dictionary<int, List<RunOption>> _allOptions = new Dictionary<int, List<RunOption>>();
        int _allOptionsVersion = -1;

        List<RunOption> WaysDown(ResortGraph graph, int liftId) => RunOptions.From(graph, graph.LiftTop(liftId), trailTool != null ? trailTool.Network : null);

        readonly Dictionary<int, int> _snowSeen = new Dictionary<int, int>();

        /// <summary>What the snow adds to each way down from a lift, looked at again when it has changed: once an hour at most (Step 10.4).</summary>
        void SeeTheSnow(int liftId, IReadOnlyList<RunOption> options)
        {
            if (Mountain == null) return;
            int now = Mountain.SnowVersion;
            if (_snowSeen.TryGetValue(liftId, out var seen) && seen == now) return;
            _snowSeen[liftId] = now;
            double weight = Mountain.Snow.Settings.ChoiceWeight;
            foreach (var option in options)
            {
                option.SnowAppeal ??= new double[4];
                for (int skill = 0; skill < 4; skill++) option.SnowAppeal[skill] = weight * Mountain.Snow.Opinion(option.Pieces, (GuestSkill)skill).Liking;
            }
        }

        /// <summary>A guest came down: the snow has one run more on it, and the guest has an opinion of it.</summary>
        void OnTheSnow(Guest guest, RunOption way, double seconds)
        {
            if (Mountain == null || way == null) return;
            var (liking, main) = Mountain.Snow.Opinion(way.Pieces, guest.Skill);
            guest.Satisfaction.Add(SatisfactionDriver.Snow, Mountain.Snow.Settings.RunPoints * liking, seconds, SnowWords(main) + " on " + way.HardestTrailName);
            Mountain.Snow.Ski(way.Pieces);
        }

        static string SnowWords(SnowCondition condition) => condition switch
        {
            SnowCondition.Powder => "powder",
            SnowCondition.Groomed => "groomed snow",
            SnowCondition.Hardpack => "hard snow",
            SnowCondition.Icy => "ice",
            SnowCondition.Slush => "slush",
            SnowCondition.ThinCover => "too little snow",
            _ => "moguls",
        };

        /// <summary>
        /// The quickest way for a guest of <paramref name="skill"/> from <paramref name="from"/> to each lift's queue without
        /// riding — on foot and along connectors it can ski (Steps 6.5, 6.5a) — by lift id, found once per graph.
        /// </summary>
        public IReadOnlyDictionary<int, LiftApproach> ApproachesFrom(ResortNode from, GuestSkill skill)
        {
            var graph = OpenGraph;
            if (_approachesVersion != _routesVersion)
            {
                _approaches.Clear();
                _approachesVersion = _routesVersion;
            }

            if (from == null) return new SortedDictionary<int, LiftApproach>();
            if (!_approaches.TryGetValue((from.Index, skill), out var ways))
            {
                ways = LiftApproaches.From(graph, from, trailTool != null ? trailTool.Network : null, skill);
                _approaches[(from.Index, skill)] = ways;
            }

            return ways;
        }

        /// <summary>
        /// Guests on their way to <paramref name="lift"/>'s queue — skiing a descent that ends there, or walking and skiing
        /// connectors there — who will get there within <paramref name="withinSeconds"/> at their current speed (Step 6.5).
        /// </summary>
        public int HeadingTo(BuiltLift lift, double withinSeconds)
        {
            if (lift == null || _movement == null || !(withinSeconds > 0.0)) return 0;
            int n = 0;
            foreach (var p in _movement.Moving)
            {
                double left = p.Route.LengthMeters - p.DistanceMeters;
                BuiltLift to = null;
                if (_descents.TryGetValue(p.Route, out var d)) to = d.ToLift;
                else if (_trips.TryGetValue(p.Route, out var trip))
                {
                    to = trip.ToLift;
                    left += trip.MetersAfterCurrent;
                }

                if (!ReferenceEquals(to, lift)) continue;
                double eta = left / System.Math.Max(0.5, p.SpeedMetersPerSecond);
                if (eta <= withinSeconds) n++;
            }

            return n;
        }

        /// <summary><see cref="HeadingTo"/> for several lifts at once, looking at every moving guest only once (Step 13.6).</summary>
        void CountHeading(List<BuiltLift> lifts, List<double> within)
        {
            _heading.Clear();
            bool any = false;
            for (int i = 0; i < lifts.Count; i++)
            {
                _heading.Add(0);
                any |= within[i] > 0.0;
            }

            if (!any || _movement == null) return;
            for (int k = 0; k < _movement.MovingCount; k++)
            {
                var route = _movement.OnItsWay(k, out double left, out double speed);
                BuiltLift to = null;
                if (_descents.TryGetValue(route, out var d)) to = d.ToLift;
                else if (_trips.TryGetValue(route, out var trip))
                {
                    to = trip.ToLift;
                    left += trip.MetersAfterCurrent;
                }

                if (to == null) continue;
                for (int i = 0; i < lifts.Count; i++)
                {
                    if (!ReferenceEquals(to, lifts[i])) continue;
                    if (within[i] > 0.0 && left / System.Math.Max(0.5, speed) <= within[i]) _heading[i]++;
                    break;
                }
            }
        }

        readonly List<int> _heading = new List<int>();
        readonly List<double> _within = new List<double>();
        readonly List<BuiltLift> _choosable = new List<BuiltLift>();

        /// <summary>
        /// The lifts <paramref name="guest"/> could queue for from <paramref name="from"/> (the base or a lift's bottom
        /// station) — every lift it can get to on foot or along connectors it can ski, or with <paramref name="dropOff"/>
        /// every lift with no way there — with their expected waits once there, and its choice among them (Steps 6.5,
        /// 6.5a). Null without lifts. Choosing changes nothing: the guest's history counts the choice only once it is acted on.
        /// </summary>
        public LiftChoice ChooseLift(Guest guest, ResortNode from, bool dropOff = false)
        {
            if (guest == null || !LiftsCarryGuests || (from == null && !dropOff)) return null;
            var ways = dropOff ? null : ApproachesFrom(from, guest.Skill);
            var candidates = new List<LiftCandidate>();
            var lifts = _choosable;
            lifts.Clear();
            lifts.AddRange(liftTool.Lifts.Lifts);
            lifts.Sort((a, b) => a.Id.CompareTo(b.Id));
            _within.Clear();
            foreach (var l in lifts) _within.Add(!dropOff && ways.TryGetValue(l.Id, out var w) ? w.Seconds : 0.0);
            CountHeading(lifts, _within);
            for (int i = 0; i < lifts.Count; i++)
            {
                var lift = lifts[i];
                LiftApproach way = null;
                if (!dropOff && !ways.TryGetValue(lift.Id, out way)) continue;
                var op = lift.Operation;
                candidates.Add(new LiftCandidate(lift.Id, lift.Name, way != null ? way.WalkMeters : 0.0, TakesGuests(lift), op.Queue.Count,
                    _heading[i], op.SeatsPerChair, op.IntervalSeconds, op.RideSeconds,
                    OptionsFromTop(lift.Id), way?.Path, way != null ? way.SkiSeconds : 0.0, way?.Note));
            }

            var roster = guests != null ? guests.Roster : null;
            return LiftChooser.Choose(guest, candidates, roster != null ? roster.Seed : 0, guest.History.LiftChoices + 1, from);
        }

        /// <summary>The descent guest's route belongs to, or null (a trail-loop run).</summary>
        public GuestDescent DescentOf(GuestRoute route) => route != null && _descents.TryGetValue(route, out var d) ? d : null;

        /// <summary>Simulation time the lifts are advanced to at the end of the last tick.</summary>
        public double LiftSeconds => _liftTimeOffset + (_movement != null ? _movement.ElapsedSeconds : 0.0);

        /// <summary>Every request guests made (Step 6.6), in the order made: within a tick by guest id.</summary>
        public IReadOnlyList<GuestRequest> Requests => _requests;

        /// <summary>Requests of <paramref name="kind"/> made so far, with <paramref name="status"/> when given.</summary>
        public int RequestCount(GuestRequestKind kind, GuestRequestStatus? status = null)
        {
            int n = 0;
            foreach (var r in _requests)
                if (r.Kind == kind && (status == null || r.Status == status)) n++;
            return n;
        }

        /// <summary>Dollars guests intend to spend on pending requests of <paramref name="kind"/> (none of it charged yet).</summary>
        public long IntendedDollars(GuestRequestKind kind)
        {
            long total = 0;
            foreach (var r in _requests)
                if (r.Kind == kind && r.Intended) total += r.Dollars;
            return total;
        }

        /// <summary>Arrivals of the last <see cref="AdvanceTicks"/>, in order.</summary>
        public IReadOnlyList<GuestArrival> LastArrivals => _arrivals;

        public GuestFiguresView View => _view;

        void Update()
        {
            if (clock == null) return;
            double began = Time.realtimeSinceStartupAsDouble;
            AdvanceTicks(clock.LastStepTicks);
            clock.TicksTook(clock.LastStepTicks, Time.realtimeSinceStartupAsDouble - began);
            DrawFrame(clock.Clock.InterpolationAlpha);
        }

        void OnDisable()
        {
            _view?.Destroy();
            _view = null;
            _boards?.Destroy();
            _boards = null;
        }

        void OnDestroy()
        {
            foreach (var op in _liftOf.Keys)
                if (ReferenceEquals(op.Riders, _riders)) op.Riders = null;
            _liftOf.Clear();
        }

        /// <summary>Whether operating days are opened and closed one by one (<see cref="StartDay"/>, Step 8.3); otherwise the first day just runs.</summary>
        public bool DayByDay { get; private set; }

        /// <summary>Between days: nothing moves until the next <see cref="StartDay"/>.</summary>
        public bool DayEnded { get; private set; }

        /// <summary>
        /// Whether the day is done (Step 8.3): past closing and every guest gone home. Time stops at that very tick, so a day is as
        /// long at any speed and frame rate.
        /// </summary>
        public bool DayOver { get; private set; }

        /// <summary>The part of its day the resort is in (Step 9.3).</summary>
        public OperatingStage Stage => DayEnded ? OperatingStage.Planning : Day.StageAt(LiftSeconds);

        /// <summary>Holds everything between two days (the planning period): no guests, no time passing.</summary>
        public void EndDay()
        {
            DayByDay = true;
            DayEnded = true;
            if (liftTool == null) return;
            foreach (var lift in liftTool.Lifts.Lifts) lift.Operation.ClearWind();
        }

        /// <summary>The gusts by seconds after opening, km/h, and what lifts do in them (Step 9.8); null for a day without wind.</summary>
        public System.Func<double, double> GustAt { get; private set; }

        LiftWindSettings _windSettings;
        string _suspended, _nothingRuns;
        long _runsStamp = -1, _returnStamp = -1;
        readonly HashSet<int> _returning = new HashSet<int>();

        /// <summary>The wind of the day about to start; it stays until the next.</summary>
        public void SetWind(System.Func<double, double> gustAt, LiftWindSettings settings)
        {
            GustAt = settings != null ? gustAt : null;
            _windSettings = settings;
        }

        /// <summary>Nobody new is let in: every lift guests could use is on wind hold (Step 9.8), or every trail is closed (Step 10.9). It ends by itself.</summary>
        public bool AdmissionsSuspended => _suspended != null;

        /// <summary>Whether that is for want of an open trail.</summary>
        public bool SuspendedForSnow => ReferenceEquals(_suspended, AllClosed);

        const string AllHeld = "every lift was on wind hold", AllClosed = "every trail was closed";

        /// <summary>Every lift follows the wind at the start of a tick; when none is left that guests could use, whoever waits for a ticket or gear is sent home.</summary>
        void FeelTheWind(GuestRoster roster, double seconds, double tickSeconds)
        {
            if (GustAt != null)
            {
                double gust = GustAt(seconds), counts = seconds < Day.CloseSeconds ? tickSeconds : 0.0;
                foreach (var lift in liftTool.Lifts.Lifts) lift.Operation.FeelWind(_windSettings, gust, seconds, counts);
            }

            string suspended = NothingRuns();
            if (suspended != null && _suspended == null && roster != null && facilityTool != null)
            {
                foreach (var guest in roster.Guests)
                {
                    if (guest.State != GuestState.InService || _meals.ContainsKey(guest.Id)) continue; // whoever eats may finish
                    bool ticket = facilityTool.TicketWindows.Of(guest.Id) != null;
                    facilityTool.TicketWindows.Drop(guest.Id);
                    facilityTool.Rentals.Drop(guest.Id);
                    NotServed(roster, guest, ticket ? GuestRequestKind.Rental : GuestRequestKind.Ticket, seconds, suspended);
                }
            }

            _suspended = suspended;
        }

        /// <summary>Why no lift takes guests that would on a calm day with snow; null as long as one does, and at a resort that has none to offer.</summary>
        string NothingRuns()
        {
            long stamp = LiftStamp(out bool held);
            if (!held && Mountain == null) return null;
            if (stamp == _runsStamp) return _nothingRuns;
            _runsStamp = stamp;
            if (LiftsRunning().Count > 0) return _nothingRuns = null;
            return _nothingRuns = held && LiftsInUse().Count > 0 ? AllHeld : AllTrailsClosed ? AllClosed : null;
        }

        /// <summary>Whether there would be skiing if the trails were not closed, and there is none (Step 10.9).</summary>
        public bool AllTrailsClosed => Mountain != null && LiftsInUse().Count == 0 && LiftsWhere(l => l.Operation.IsOpen, true).Count > 0;

        /// <summary>While it stays the same, so does what can be reached with the lifts and trails that are open.</summary>
        long LiftStamp(out bool held)
        {
            _ = OpenGraph;
            held = false;
            long stamp = _routesVersion;
            if (liftTool == null) return stamp;
            foreach (var lift in liftTool.Lifts.Lifts)
            {
                var state = lift.Operation.State;
                held |= state == LiftState.WindHold;
                stamp = unchecked(stamp * 31 + (int)state);
            }

            return stamp;
        }

        /// <summary>
        /// Whether a lift takes guests now: it runs, and there is an open way from its top back to the base, if need be with another lift that runs
        /// (Step 10.9). Whoever is up there already still gets down.
        /// </summary>
        public bool TakesGuests(BuiltLift lift)
        {
            if (lift.Operation.State != LiftState.Open) return false;
            if (Mountain == null) return true;
            long stamp = LiftStamp(out _);
            if (stamp != _returnStamp)
            {
                _returnStamp = stamp;
                _returning.Clear();
                var reach = ReachWith(OpenGraph, l => l.Operation.State == LiftState.Open);
                foreach (var l in liftTool.Lifts.Lifts) if (LeadsBack(l, OpenGraph, reach, OptionsFromTop(l.Id))) _returning.Add(l.Id);
            }

            return _returning.Contains(lift.Id);
        }

        ResortReach ReachWith(ResortGraph graph, System.Func<BuiltLift, bool> runs) =>
            ResortReach.FromBase(graph, e => e.Kind != ResortEdgeKind.Lift || liftTool.Lifts.Find(e.LiftId) is BuiltLift lift && runs(lift));

        /// <summary>Whether there is a way down from a lift, and with real snow also back to the base.</summary>
        bool LeadsBack(BuiltLift lift, ResortGraph graph, ResortReach reach, IReadOnlyList<RunOption> waysDown) =>
            waysDown.Count > 0 && (Mountain == null || reach.Returns(graph.LiftTop(lift.Id)));

        /// <summary>The mountain whose snow the guests ski (M10); its hours pass with the ticks of the day. Null: always groomed.</summary>
        public MountainOperations Mountain { get; set; }

        double _openedAtHours;

        /// <summary>
        /// Starts an operating day at opening (Step 8.3) with the roster's guests, all still expected: time counts from 0 again for
        /// the lifts, the services and the guests, and every figure of the day before is cleared. Trails, lifts, buildings and what
        /// the owner set stay as they are. Yesterday's guests must have left.
        /// </summary>
        public void StartDay()
        {
            var roster = guests != null ? guests.Roster : null;
            if (roster != null && roster.Present > 0) throw new System.InvalidOperationException(roster.Present + " guests are still at the resort.");
            DayByDay = true;
            DayEnded = DayOver = false;
            _openedAtHours = Mountain?.Hours ?? 0.0;
            _suspended = null;
            _runsStamp = _returnStamp = -1;
            _movement = null; // its time starts at 0 again
            _snowSeen.Clear();
            _liftTimeOffset = 0.0;
            _liftTimeSet = true;
            _serviceSeconds = 0.0;
            _lastBaseArrival = double.NegativeInfinity;
            _lastDeparture.Clear();
            _onRoute.Clear();
            _descents.Clear();
            _trips.Clear();
            _arrivals.Clear();
            _requests.Clear();
            _departures.Clear();
            _leaving.Clear();
            _joinedAt.Clear();
            _rides.Clear();
            _loops.Clear();
            _meals.Clear();
            _visits.Clear();
            _completed.Clear();
            _arrivalOrder.Clear();
            _nextArrival = 0;
            _arrivalRosterCount = -1;
            _foodDayOpened = _foodDayClosed = false;
            _leastPatience = _mostPatience = double.NaN;
            LastLiftChoice = null;
            LastChoice = null;
            MealsServed = SentToAnotherRestaurant = LeftHungry = GaveUpWaiting = ClosureReroutes = Recoveries = 0;
            CompletedRuns = CompletedLoops = LeftTheTrails = LiftChoices = LeftForAnotherLift = ImpatientChoices = ConnectorTrips = 0;
            NoWayDown = ForcedDescents = ChosenDescents = 0;
            if (liftTool != null)
                foreach (var lift in liftTool.Lifts.Lifts) lift.Operation.StartDay();
            if (facilityTool == null) return;
            facilityTool.TicketWindows.StartDay();
            facilityTool.Rentals.StartDay();
            facilityTool.Parking.StartDay();
            facilityTool.Restaurants.StartDay();
        }

        /// <summary>
        /// Night staff bring everyone still at the resort home (Step 8.3): off a lift left stopped, out of a line or off a run, each
        /// a recovery with its bad review. Returns how many. A day normally ends without it.
        /// </summary>
        public int SendEveryoneHome(string reason)
        {
            var roster = guests != null ? guests.Roster : null;
            if (roster == null || roster.Present == 0) return 0;
            double now = LiftSeconds;
            if (liftTool != null)
            {
                foreach (var lift in liftTool.Lifts.Lifts)
                {
                    lift.Operation.Queue.Clear();
                    lift.Operation.ClearRiders();
                }
            }

            Movement.StopWhere(r => true);
            _descents.Clear();
            _trips.Clear();
            int n = 0;
            foreach (var guest in roster.Guests)
            {
                if (!GuestNeeds.Present(guest.State)) continue;
                if (_meals.Remove(guest.Id)) Restaurants?.Drop(guest.Id);
                if (facilityTool != null)
                {
                    facilityTool.TicketWindows.Drop(guest.Id);
                    facilityTool.Rentals.Drop(guest.Id);
                }

                Recover(roster, guest, "the mountain", now, reason);
                n++;
            }

            return n;
        }

        /// <summary>After closing: whether everyone has gone; at night staff bring home whoever has not.</summary>
        bool EndOfDay(GuestRoster roster, double seconds)
        {
            if (roster != null && roster.Present > 0)
            {
                if (seconds < Day.NightSeconds) return false;
                SendEveryoneHome("still on the mountain at " + Day.TimeOfDay(Day.NightSeconds));
            }

            DayOver = true;
            return true;
        }

        /// <summary>The day's guests in numbers (Step 8.3): who came, got in, did not and why, and what they thought.</summary>
        public VisitorStats Visitors()
        {
            var windows = TicketWindows;
            return VisitorStats.Of(guests.Roster, _departures, id => windows?.Of(id)?.Paid);
        }

        /// <summary>
        /// What is open to ski (Step 8.3): lifts guests can use, what they carry, and the runs and difficulties from their tops. What
        /// draws visitors.
        /// </summary>
        public ResortOffer Offer()
        {
            if (!LiftsCarryGuests) return default;
            int lifts = 0;
            double riders = 0.0;
            foreach (var lift in LiftsInUse())
            {
                lifts++;
                riders += lift.Capacity.IdealRidersPerHour;
            }

            int runs = 0;
            var levels = new HashSet<DifficultyLevel>();
            foreach (int id in OpenTrails())
            {
                var trail = trailTool.Network.Find(id);
                if (trail.IsConnector) continue;
                runs++;
                levels.Add(trail.Difficulty.Level);
            }

            return new ResortOffer(lifts, riders, runs, levels.Count);
        }

        /// <summary>
        /// The open lifts guests can use: they can get to its queue from the base, on foot, by trails or by riding other open lifts, and
        /// there is a way down from its top. A lift out in the forest without one draws nobody.
        /// </summary>
        /// <param name="ifAllRan">As if every lift and trail that stands were open (Step 9.6).</param>
        public List<BuiltLift> LiftsInUse(bool ifAllRan = false) => LiftsWhere(l => ifAllRan || l.Operation.IsOpen, ifAllRan);

        /// <summary>Those of them that take guests at this moment: a lift on wind hold does not, nor one that only it leads to (Step 9.8).</summary>
        public List<BuiltLift> LiftsRunning() => LiftsWhere(l => l.Operation.State == LiftState.Open);

        List<BuiltLift> LiftsWhere(System.Func<BuiltLift, bool> runs, bool allTrails = false)
        {
            var used = new List<BuiltLift>();
            if (!LiftsCarryGuests) return used;
            var graph = allTrails ? Graph : OpenGraph;
            var reach = ReachWith(graph, runs);
            foreach (var lift in liftTool.Lifts.Lifts)
            {
                var bottom = graph.LiftBottom(lift.Id);
                if (runs(lift) && bottom != null && reach.Reaches(bottom) && LeadsBack(lift, graph, reach, allTrails ? AllOptionsFromTop(lift.Id) : OptionsFromTop(lift.Id))) used.Add(lift);
            }

            return used;
        }

        /// <summary>
        /// Measures what the resort has to offer (Step 9.6): everything that stands and that guests could get to, or only what is open. The buildings
        /// that are closed count when everything does.
        /// </summary>
        public ResortMeasures Measure(bool ifAllRan)
        {
            var lifts = LiftsInUse(ifAllRan).Select(l => new LiftTerrain(l, (ifAllRan ? AllOptionsFromTop(l.Id) : OptionsFromTop(l.Id)).SelectMany(o => o.TrailIds).Distinct().ToList()));
            var tool = FacilityTool;
            var sites = tool != null ? tool.Plan.Sites.Where(s => ifAllRan || (DayEnded ? s.OpensNext : s.IsOpen)) : null;
            return ResortMeasures.Of(lifts, trailTool != null ? trailTool.Network : null, sites, tool != null ? tool.TicketWindows.Operations : null, tool != null ? tool.Restaurants.Settings : null);
        }

        /// <summary>What <see cref="Measure"/> depends on: while it stays the same, so do the measures.</summary>
        public long MeasureStamp()
        {
            if (!LiftsCarryGuests) return -1;
            _ = OpenGraph;
            long stamp = _routesVersion;
            void Mix(long v) => stamp = unchecked(stamp * 1_000_003 + v);
            foreach (var lift in liftTool.Lifts.Lifts) Mix(2 * lift.Id + (lift.Operation.IsOpen ? 1 : 0));
            if (trailTool != null) foreach (var trail in trailTool.Network.Trails) Mix(trail.Id);
            if (FacilityTool != null) foreach (var site in FacilityTool.Plan.Sites) Mix(8 * (64 * site.Id + site.Level) + (site.IsOpen ? 1 : 0) + (site.OpensNext ? 2 : 0) + (DayEnded ? 4 : 0));
            return stamp;
        }

        /// <summary>The trails skiable from the top of a lift in use, connectors included: those groomed for the day (Step 8.8).</summary>
        public HashSet<int> OpenTrails()
        {
            var open = new HashSet<int>();
            if (!LiftsCarryGuests || trailTool == null) return open;
            foreach (var lift in LiftsInUse())
            {
                foreach (var option in OptionsFromTop(lift.Id))
                foreach (int id in option.TrailIds)
                    if (trailTool.Network.Find(id) != null)
                        open.Add(id);
            }

            return open;
        }

        /// <summary>
        /// Runs <paramref name="ticks"/> simulation ticks. Each tick: the lifts run to the tick's end (boarding
        /// from the queues, unloading onto descents), expected guests join lift queues (or, without lifts, leave
        /// trail tops), guests move, and those reaching the end of their route join the next lift's queue or
        /// go back to the expected pool, in order of arrival.
        /// </summary>
        public void AdvanceTicks(long ticks)
        {
            _arrivals.Clear();
            if (ticks <= 0 || DayEnded || DayOver) return;
            SyncRoutes();
            var movement = Movement;
            var roster = guests != null ? guests.Roster : null;
            if (!_liftTimeSet)
            {
                // Lift time = the clock's time at the end of each tick (the lifts were built on the clock's time).
                double clockSeconds = clock != null ? clock.Clock.ElapsedSeconds : 0.0;
                _liftTimeOffset = System.Math.Max(0.0, clockSeconds - ticks * movement.TickSeconds) - movement.ElapsedSeconds;
                _liftTimeSet = true;
            }

            for (long t = 0; t < ticks; t++)
            {
                double tickEnd = _liftTimeOffset + movement.ElapsedSeconds + movement.TickSeconds;
                TickLaps.Start();
                if (DayByDay) Mountain?.RunTo(_openedAtHours + tickEnd / 3600.0);
                TickLaps.Lap(0);
                bool lifts = LiftsCarryGuests;
                if (lifts)
                {
                    SyncLifts(roster, tickEnd - movement.TickSeconds);
                    FeelTheWind(roster, tickEnd - movement.TickSeconds, movement.TickSeconds);
                    if (roster != null) DrainClosedQueues(roster, tickEnd - movement.TickSeconds);
                    foreach (var lift in liftTool.Lifts.Lifts) lift.Operation.AdvanceTo(tickEnd);
                    TickLaps.Lap(1);
                    if (roster != null)
                    {
                        if (timedArrivals) AdvanceRestaurants(roster, tickEnd - movement.TickSeconds);
                        TickLaps.Lap(2);
                        if (timedArrivals) ArriveOnTime(roster, tickEnd);
                        else ArriveAtBase(roster, tickEnd);
                    }
                }
                else if (roster != null && DayByDay && timedArrivals && liftTool != null) ArriveOnTime(roster, tickEnd); // nothing to ski: turned away
                else if (roster != null) Depart(roster, movement.ElapsedSeconds);

                TickLaps.Lap(3);
                // Ticket and rental lines run every tick, lifts or not, so nobody waits in one forever (Step 7.8).
                if (roster != null && timedArrivals && facilityTool != null) AdvanceServices(roster, tickEnd);
                TickLaps.Lap(4);

                int before = _arrivals.Count;
                movement.Tick(_arrivals);
                // Same tick: in order of arrival time, then guest id, so queue order never depends on processing order.
                if (_arrivals.Count - before > 1)
                    _arrivals.Sort(before, _arrivals.Count - before, ArrivalOrder.Instance);
                for (int i = before; i < _arrivals.Count; i++) Arrive(roster, _arrivals[i]);
                TickLaps.Lap(11);
                if (roster != null) AdvanceNeeds(roster, _liftTimeOffset + movement.ElapsedSeconds, movement.TickSeconds);
                TickLaps.Lap(12);
                if (DayByDay && tickEnd >= Day.CloseSeconds && EndOfDay(roster, tickEnd)) break;
            }

            if (facilityTool != null) facilityTool.Funds.Ledger.At(LiftSeconds); // what is built now is dated now (Step 8.1)
        }

        /// <summary>
        /// Every guest at the resort spent the tick in its state: needs move on and due requests are made, by guest id; a want
        /// the budget does not cover and time hungry or tired deduct satisfaction (Step 6.7).
        /// </summary>
        void AdvanceNeeds(GuestRoster roster, double now, double tickSeconds)
        {
            if (roster.Present == 0) return;
            var settings = roster.Settings.Needs;
            var mood = roster.Settings.Satisfaction;
            foreach (var guest in roster.Guests)
            {
                int before = _requests.Count;
                if (guest.Needs.Advance(now, tickSeconds, settings, _requests) > 0)
                    for (int i = before; i < _requests.Count; i++) guest.Satisfaction.OverBudget(_requests[i], guest.Needs.BudgetLeft, mood);
                if (GuestNeeds.Present(guest.State)) guest.Satisfaction.Needs(guest.Needs, now, tickSeconds, mood);
            }
        }

        /// <summary>
        /// An admitted guest (Step 7.5): it asks for its ticket and rental now. Without facilities that is all; with them (Step
        /// 7.8) it parks, a passholder has its pass scanned at once and a day guest joins the ticket line with the shortest wait,
        /// then a renter the rental line, and only then heads for the slopes (<see cref="AdvanceServices"/>).
        /// </summary>
        void Admit(GuestRoster roster, Guest guest, double seconds)
        {
            int before = _requests.Count;
            if (guest.Needs.Advance(seconds, 0.0, roster.Settings.Needs, _requests) > 0)
                for (int i = before; i < _requests.Count; i++) guest.Satisfaction.OverBudget(_requests[i], guest.Needs.BudgetLeft, roster.Settings.Satisfaction);
            var windows = TicketWindows;
            if (windows == null) return;
            Log(guest, GuestVisitStage.Arrived, seconds, "by car");
            long fee = roster.Settings.Needs.Prices.ParkingDollars;
            var lot = facilityTool.Parking.Park(guest.Id, fee, facilityTool.Funds, seconds);
            Log(guest, GuestVisitStage.Parked, seconds, lot != null ? lot.Name : "nowhere");
            if (lot != null && fee > 0) _completed.Add(new CompletedService(ServiceKind.Parking, guest.Id, lot.Site, seconds, fee, 0.0));
            roster.SetState(guest.Id, GuestState.InService);
            if (guest.Admission == GuestAdmission.SeasonPass)
            {
                // Passholders scan at the gate: no line, nothing to pay.
                var record = windows.Admit(guest.Id, AdmissionKind.SeasonPass, 0, seconds, facilityTool.Funds);
                Log(guest, GuestVisitStage.Pass, seconds, record?.Window?.Name);
                _completed.Add(new CompletedService(ServiceKind.PassScan, guest.Id, record?.Window, seconds, 0, 0.0));
                AfterTicket(roster, guest, seconds);
                return;
            }

            var ticket = guest.Needs.Latest(GuestRequestKind.Ticket);
            long price = ticket != null ? ticket.Dollars : roster.Settings.Needs.TicketDollars;
            if (windows.Join(guest.Id, seconds, price, TicketPatience(guest)) == null) NotServed(roster, guest, GuestRequestKind.Ticket, seconds, "no ticket window");
        }

        /// <summary>With its ticket: a renter joins the rental line with the shortest wait (none with a set: it goes home), others ski.</summary>
        void AfterTicket(GuestRoster roster, Guest guest, double seconds)
        {
            var rentals = Rentals;
            if (guest.NeedsRental && rentals != null)
            {
                var rental = guest.Needs.Latest(GuestRequestKind.Rental);
                if (rentals.Join(guest.Id, seconds, rental != null ? rental.Dollars : roster.Settings.Needs.RentalDollars, RentalPatience(guest)) == null)
                    NotServed(roster, guest, GuestRequestKind.Rental, seconds, rentals.Desks.Count == 0 ? "no rental desk" : "no rental sets left");
                return;
            }

            StartSkiing(roster, guest, seconds);
        }

        /// <summary>Through its services: from the base it chooses a lift and walks there, or goes home when it has none or the day is over.</summary>
        void StartSkiing(GuestRoster roster, Guest guest, double seconds)
        {
            string reason = LeavingNow(guest, seconds);
            if (reason == null && !LiftsCarryGuests) reason = "no lift to ski";
            if (reason == null)
            {
                var graph = Graph;
                bool dropOff = graph.OutOf(graph.Base).Count == 0;
                var choice = ChooseLift(guest, graph.Base, dropOff);
                if (Go(roster, guest, choice, dropOff ? (MapPoint?)null : graph.Base.Point, seconds, afterDescent: false)) return;
                reason = NothingRuns() ?? "nothing to ski" + (choice != null ? " (" + choice.Describe() + ")" : "");
            }

            Depart(roster, guest, DepartureKind.Left, reason, seconds);
        }

        /// <summary>
        /// The guest goes home without the service it waited for (Step 7.8): that request and any it has not reached yet are
        /// unserved (nothing charged for them), a bad review, and it leaves from the base.
        /// </summary>
        void NotServed(GuestRoster roster, Guest guest, GuestRequestKind kind, double seconds, string reason)
        {
            foreach (var k in new[] { kind, GuestRequestKind.Rental })
            {
                var request = guest.Needs.Latest(k);
                if (request != null && request.Status == GuestRequestStatus.Pending) guest.Needs.Unserved(request);
            }

            GaveUpWaiting++;
            guest.Satisfaction.Unserved(seconds, reason, roster.Settings.Satisfaction);
            Log(guest, GuestVisitStage.GaveUp, seconds, reason);
            Depart(roster, guest, DepartureKind.Left, reason, seconds);
        }

        /// <summary>
        /// Runs the ticket lines, then the rental lines, to <paramref name="now"/> (Step 7.8). A sale or fitting is served and paid
        /// at the second it completes and the guest moves on from then; a guest who waited the longest, or whose service point
        /// closed with nowhere else to go, goes home unserved.
        /// </summary>
        void AdvanceServices(GuestRoster roster, double now)
        {
            _serviceSeconds = now;
            var windows = TicketWindows;
            if (windows == null) return;
            var mood = roster.Settings.Satisfaction;
            foreach (var e in windows.Advance(now, facilityTool.Funds))
            {
                var guest = roster.Find(e.GuestId);
                if (guest == null || guest.State == GuestState.Departed) continue;
                string at = e.Site != null ? e.Site.Name : "the ticket window";
                if (e.Kind == PointEventKind.Served)
                {
                    var ticket = guest.Needs.Latest(GuestRequestKind.Ticket);
                    if (ticket != null && ticket.Status == GuestRequestStatus.Pending) guest.Needs.Serve(ticket);
                    guest.Satisfaction.Waited(e.Seconds, e.WaitedSeconds, TicketPatience(guest), "a ticket at " + at, mood);
                    Log(guest, GuestVisitStage.Ticket, e.Seconds, string.Format(CultureInfo.InvariantCulture, "{0} (waited {1}, {2})", at, ServiceQueue.Wait(e.WaitedSeconds), Funds.Format(e.Dollars)));
                    _completed.Add(new CompletedService(ServiceKind.DayTicket, guest.Id, e.Site, e.Seconds, e.Dollars, e.WaitedSeconds));
                    AfterTicket(roster, guest, e.Seconds);
                    continue;
                }

                if (e.Kind == PointEventKind.Abandoned) guest.Satisfaction.Waited(e.Seconds, e.WaitedSeconds, TicketPatience(guest), "a ticket at " + at, mood);
                NotServed(roster, guest, GuestRequestKind.Ticket, e.Seconds, e.Kind == PointEventKind.Abandoned
                    ? "gave up waiting " + GuestSatisfaction.Duration(e.WaitedSeconds) + " for a ticket at " + at
                    : "its ticket window closed");
            }

            var rentals = Rentals;
            if (rentals == null) return;
            foreach (var e in rentals.Advance(now, facilityTool.Funds))
            {
                var guest = roster.Find(e.GuestId);
                if (guest == null || guest.State == GuestState.Departed) continue;
                string at = e.Site != null ? e.Site.Name : "the rental desk";
                if (e.Kind == PointEventKind.Served)
                {
                    var rental = guest.Needs.Latest(GuestRequestKind.Rental);
                    if (rental != null && rental.Status == GuestRequestStatus.Pending) guest.Needs.Serve(rental);
                    guest.Satisfaction.Waited(e.Seconds, e.WaitedSeconds, RentalPatience(guest), "rental gear at " + at, mood);
                    Log(guest, GuestVisitStage.Rental, e.Seconds, string.Format(CultureInfo.InvariantCulture, "{0} (waited {1}, {2})", at, ServiceQueue.Wait(e.WaitedSeconds), Funds.Format(e.Dollars)));
                    _completed.Add(new CompletedService(ServiceKind.Rental, guest.Id, e.Site, e.Seconds, e.Dollars, e.WaitedSeconds));
                    StartSkiing(roster, guest, e.Seconds);
                    continue;
                }

                if (e.Kind == PointEventKind.Abandoned) guest.Satisfaction.Waited(e.Seconds, e.WaitedSeconds, RentalPatience(guest), "rental gear at " + at, mood);
                NotServed(roster, guest, GuestRequestKind.Rental, e.Seconds, e.Kind switch
                {
                    PointEventKind.Abandoned => "gave up waiting " + GuestSatisfaction.Duration(e.WaitedSeconds) + " for rental gear at " + at,
                    PointEventKind.NothingLeft => "no rental sets left (" + at + " ran out)",
                    _ => "its rental desk closed",
                });
            }
        }

        void Arrive(GuestRoster roster, GuestArrival arrival)
        {
            var guest = roster?.Find(arrival.GuestId);
            double seconds = _liftTimeOffset + arrival.ArrivalSeconds;
            if (_trips.TryGetValue(arrival.Route, out var trip))
            {
                _trips.Remove(arrival.Route);
                if (guest == null) return;
                if (trip.Current.Skis) Mountain?.Snow.Ski(trip.Current.Pieces);
                if (trip.Advance())
                {
                    BeginLeg(roster, guest, trip);
                    return;
                }

                if (trip.Home)
                {
                    Depart(roster, guest, DepartureKind.Left, trip.Reason, seconds);
                    return;
                }

                var to = trip.ToLift;
                bool built = LiftsCarryGuests && ReferenceEquals(liftTool.Lifts.Find(to.Id), to);
                if (built && TakesGuests(to))
                {
                    JoinQueue(roster, guest.Id, to, seconds, trip.AfterDescent);
                    return;
                }

                // The lift stopped boarding or was removed on the way: choose again from its bottom station.
                if (built) guest.Satisfaction.Add(SatisfactionDriver.Closures, -Day.ClosurePoints, seconds, to.Name + WhyNot(to) + " while it was on its way");
                Continue(roster, guest, built ? Graph.LiftBottom(to.Id) : null, arrival.Route.End, seconds, trip.AfterDescent);
                return;
            }

            CompletedRuns++;
            if (_descents.TryGetValue(arrival.Route, out var descent))
            {
                _descents.Remove(arrival.Route);
                var run = guest?.History.LastChoice?.Chosen;
                if (guest != null) Log(guest, GuestVisitStage.Run, seconds, run?.Option.Describe(trailTool != null ? trailTool.Network : null));
                if (run != null)
                {
                    guest.Satisfaction.Run(seconds, run.Option.Describe(trailTool != null ? trailTool.Network : null), run.Preference, run.Novelty, guest.Variety, roster.Settings.Satisfaction);
                    OnTheSnow(guest, run.Option, seconds);
                }

                if (guest != null && LiftsCarryGuests)
                {
                    // Where the descent ended: the bottom station of the lift it leads to, or the base.
                    var lift = descent.ToLift;
                    var graph = Graph;
                    var at = lift == null ? graph.Base : ReferenceEquals(liftTool.Lifts.Find(lift.Id), lift) ? graph.LiftBottom(lift.Id) : null;
                    Continue(roster, guest, at, arrival.Route.End, seconds, afterDescent: true);
                    return;
                }

                LeftTheTrails++;
            }
            else Leave(arrival.Route);

            if (guest != null) roster.SetState(guest.Id, GuestState.Expected);
        }

        /// <summary>One stretch of a trip to a lift: a walk, or skiing connector trails (with the trails it uses).</summary>
        sealed class TripLeg
        {
            public TripLeg(GuestRoute route, List<ResortEdge> skied, List<int> trailIds)
            {
                Route = route;
                Pieces = skied;
                TrailIds = trailIds;
            }

            public GuestRoute Route { get; }
            public bool Skis => Pieces != null;

            /// <summary>The pieces of trail skied; null on foot.</summary>
            public List<ResortEdge> Pieces { get; }

            public List<int> TrailIds { get; }
        }

        /// <summary>
        /// A guest on its way to a lift's queue (Steps 6.5, 6.5a): legs walked or skied one after another, and whether
        /// the trip follows a descent (joining the queue then completes a loop).
        /// </summary>
        sealed class GuestTrip
        {
            int _at;

            public GuestTrip(BuiltLift toLift, bool afterDescent, List<TripLeg> legs, string homeReason = null)
            {
                ToLift = toLift;
                AfterDescent = afterDescent;
                Legs = legs;
                Reason = homeReason;
            }

            /// <summary>The lift whose queue the trip ends at, or null for a trip home to the base (Step 6.8).</summary>
            public BuiltLift ToLift { get; }

            /// <summary>A trip home: the guest departs at its end.</summary>
            public bool Home => ToLift == null;

            /// <summary>Why the guest is going home (trips home only).</summary>
            public string Reason { get; }
            public bool AfterDescent { get; }
            public List<TripLeg> Legs { get; }
            public TripLeg Current => Legs[_at];

            /// <summary>Moves on to the next leg; false when the current one was the last.</summary>
            public bool Advance()
            {
                if (_at + 1 >= Legs.Count) return false;
                _at++;
                return true;
            }

            /// <summary>Meters of the legs after the current one.</summary>
            public double MetersAfterCurrent
            {
                get
                {
                    double m = 0.0;
                    for (int i = _at + 1; i < Legs.Count; i++) m += Legs[i].Route.LengthMeters;
                    return m;
                }
            }

            public bool Uses(int trailId)
            {
                for (int i = _at; i < Legs.Count; i++)
                    if (Legs[i].TrailIds != null && Legs[i].TrailIds.Contains(trailId)) return true;
                return false;
            }
        }

        /// <summary>Legs shorter than this are skipped (a guest already at the queue joins it at once).</summary>
        public const double MinWalkMeters = 1.0;

        /// <summary>Chooses a lift for <paramref name="guest"/> from <paramref name="from"/> and sends it there; false when it has none to choose.</summary>
        bool ChooseAndGo(GuestRoster roster, Guest guest, ResortNode from, MapPoint? standingAt, double seconds, bool afterDescent, bool dropOff = false) =>
            Go(roster, guest, ChooseLift(guest, from, dropOff), standingAt, seconds, afterDescent);

        /// <summary>Acts on a lift choice: records it, deducts for impatience and a long walk, and sends the guest to the chosen queue; false when nothing was chosen.</summary>
        bool Go(GuestRoster roster, Guest guest, LiftChoice choice, MapPoint? standingAt, double seconds, bool afterDescent)
        {
            if (choice?.Chosen == null) return false;
            guest.History.Record(choice);
            LiftChoices++;
            LastLiftChoice = choice;
            if (choice.LeftTheLiftHere) LeftForAnotherLift++;
            var candidate = choice.Chosen.Candidate;
            var mood = roster.Settings.Satisfaction;
            if (choice.Impatient)
            {
                ImpatientChoices++;
                guest.Satisfaction.Impatient(seconds, candidate.Name, candidate.WaitSeconds, guest.PatienceSeconds, mood);
            }

            guest.Satisfaction.Walked(seconds, candidate.WalkMeters, candidate.Name, mood);
            SendTo(roster, guest, liftTool.Lifts.Find(candidate.LiftId), candidate.Path, standingAt, seconds, afterDescent);
            return true;
        }

        /// <summary>Sends the guest along <paramref name="path"/> to <paramref name="lift"/>'s queue: joins at once when already there.</summary>
        void SendTo(GuestRoster roster, Guest guest, BuiltLift lift, ResortPath path, MapPoint? standingAt, double seconds, bool afterDescent)
        {
            var legs = TripLegs(standingAt, path, lift);
            if (legs.Count == 0)
            {
                JoinQueue(roster, guest.Id, lift, seconds, afterDescent);
                return;
            }

            if (legs.Exists(l => l.Skis)) ConnectorTrips++;
            BeginLeg(roster, guest, new GuestTrip(lift, afterDescent, legs));
        }

        /// <summary>
        /// A guest at a place where it would choose a lift (a lift's bottom station or the base, <paramref name="at"/>): with timed
        /// arrivals it goes home when the day is over, it is exhausted or unhappy, or no lift suits it; otherwise it chooses
        /// a lift and goes there. In the development loop a guest with no lift to choose goes back to the expected pool.
        /// </summary>
        void Continue(GuestRoster roster, Guest guest, ResortNode at, MapPoint? standingAt, double seconds, bool afterDescent)
        {
            if (!timedArrivals)
            {
                if (at != null && ChooseAndGo(roster, guest, at, standingAt, seconds, afterDescent)) return;
                LeftTheTrails++;
                roster.SetState(guest.Id, GuestState.Expected);
                return;
            }

            at ??= Graph.Base; // where it stood went with its lift: on from the base
            string reason = LeavingNow(guest, seconds);
            if (reason == null)
            {
                if (GoEat(roster, guest, at, null, standingAt, seconds, afterDescent)) return;
                var choice = ChooseLift(guest, at);
                if (Go(roster, guest, choice, standingAt, seconds, afterDescent)) return;
                reason = NothingRuns() ?? "nothing to ski from " + at.Name + (choice != null ? " (" + choice.Describe() + ")" : "");
            }

            GoHome(roster, guest, at, standingAt, seconds, reason);
        }

        /// <summary>The reason the guest is heading home (remembered once decided), or null.</summary>
        string LeavingNow(Guest guest, double seconds)
        {
            if (_leaving.TryGetValue(guest.Id, out var reason)) return reason;
            reason = Day.LeavingReason(guest, seconds);
            if (reason != null) _leaving[guest.Id] = reason;
            return reason;
        }

        /// <summary>
        /// Sends a leaving guest home from <paramref name="at"/>: departs at the base; walks and skis there when it can; else rides
        /// the open lift with the quickest way home it can ski (it takes that way down at the top); else staff bring it back.
        /// </summary>
        void GoHome(GuestRoster roster, Guest guest, ResortNode at, MapPoint? standingAt, double seconds, string reason)
        {
            _leaving[guest.Id] = reason;
            if (at.Kind == ResortNodeKind.Base)
            {
                Depart(roster, guest, DepartureKind.Left, reason, seconds);
                return;
            }

            var home = ToBase(at, guest.Skill);
            if (home == null)
            {
                var (lift, way) = HomeLift(guest, at);
                if (lift != null)
                {
                    SendTo(roster, guest, lift, way.Path, standingAt, seconds, afterDescent: false);
                    return;
                }

                // The trails that closed behind it are the only way home left (Step 10.9): it may still take them.
                if (!ReferenceEquals(Graph, OpenGraph)) home = LiftApproaches.ToBase(Graph, at, trailTool != null ? trailTool.Network : null, guest.Skill);
            }

            if (home != null)
            {
                var legs = TripLegs(standingAt, home.Path, null);
                if (legs.Count == 0) Depart(roster, guest, DepartureKind.Left, reason, seconds);
                else BeginLeg(roster, guest, new GuestTrip(null, false, legs, reason));
                return;
            }

            Recover(roster, guest, at.Name, seconds, reason);
        }

        /// <summary>The quickest way back to the base from <paramref name="from"/> without riding, or null (found once per graph).</summary>
        public LiftApproach ToBase(ResortNode from, GuestSkill skill)
        {
            if (from == null) return null;
            SyncHomeCaches();
            if (!_toBase.TryGetValue((from.Index, skill), out var way))
            {
                way = LiftApproaches.ToBase(OpenGraph, from, trailTool != null ? trailTool.Network : null, skill);
                _toBase[(from.Index, skill)] = way;
            }

            return way;
        }

        /// <summary>
        /// The ways down from <paramref name="liftId"/>'s top that <paramref name="guest"/> can ski and that end at the base or
        /// at a lift bottom with a way to the base on foot or skis (Step 6.8), found once per graph and skill.
        /// </summary>
        public IReadOnlyList<RunOption> HomeOptions(Guest guest, int liftId)
        {
            SyncHomeCaches();
            if (_homeOptions.TryGetValue((liftId, guest.Skill), out var list)) return list;
            list = new List<RunOption>();
            foreach (var option in OptionsFromTop(liftId))
            {
                if (RunChooser.Rejection(guest, option) != null) continue;
                var end = option.Destination;
                if (end.Kind == ResortNodeKind.Base || end.Kind == ResortNodeKind.LiftBottom && ToBase(end, guest.Skill) != null) list.Add(option);
            }

            _homeOptions[(liftId, guest.Skill)] = list;
            return list;
        }

        void SyncHomeCaches()
        {
            long stamp = LiftStamp(out _);
            if (_homeStamp == stamp) return;
            _toBase.Clear();
            _homeOptions.Clear();
            _homeStamp = stamp;
        }

        /// <summary>The open lift reachable from <paramref name="from"/> with a way home from its top, quickest to ride (walk, wait and ride), ties by id.</summary>
        (BuiltLift lift, LiftApproach way) HomeLift(Guest guest, ResortNode from)
        {
            if (!LiftsCarryGuests) return (null, null);
            var ways = ApproachesFrom(from, guest.Skill);
            BuiltLift best = null;
            LiftApproach bestWay = null;
            double bestSeconds = double.PositiveInfinity;
            foreach (var lift in liftTool.Lifts.Lifts)
            {
                var op = lift.Operation;
                if (!TakesGuests(lift) || !ways.TryGetValue(lift.Id, out var way) || HomeOptions(guest, lift.Id).Count == 0) continue;
                double t = way.Seconds + LiftWaits.Seconds(op.Queue.Count, op.SeatsPerChair, op.IntervalSeconds) + op.RideSeconds;
                if (t < bestSeconds - 1e-9 || System.Math.Abs(t - bestSeconds) <= 1e-9 && best != null && lift.Id < best.Id)
                {
                    best = lift;
                    bestWay = way;
                    bestSeconds = t;
                }
            }

            return (best, bestWay);
        }

        /// <summary>Staff bring the guest back to the base: a recovery and an unresolved route at <paramref name="where"/>.</summary>
        void Recover(GuestRoster roster, Guest guest, string where, double seconds, string reason)
        {
            Recoveries++;
            guest.Satisfaction.Add(SatisfactionDriver.Recovery, -Day.RecoveryPoints, seconds, "no way to the base from " + where + ": brought back by staff");
            Depart(roster, guest, DepartureKind.Recovered, reason, seconds, where);
        }

        /// <summary>The guest leaves the resort; its departure is recorded with the day it had.</summary>
        void Depart(GuestRoster roster, Guest guest, DepartureKind kind, string reason, double seconds, string where = null)
        {
            _leaving.Remove(guest.Id);
            _joinedAt.Remove(guest.Id);
            var desk = Rentals?.Return(guest.Id, facilityTool.Funds, seconds); // the set goes back to its desk: no second sale, but it is tuned
            if (desk != null)
            {
                Log(guest, GuestVisitStage.Returned, seconds, desk.Name);
                _completed.Add(new CompletedService(ServiceKind.RentalReturn, guest.Id, desk.Site, seconds, 0, 0.0));
            }

            Parking?.Leave(guest.Id); // its car drives off
            if (_visits.ContainsKey(guest.Id)) Log(guest, GuestVisitStage.Departed, seconds, kind.ToString().ToLowerInvariant() + ": " + reason);
            roster.SetState(guest.Id, GuestState.Departed);
            _departures.Add(new GuestDeparture(guest, seconds, kind, reason, where));
        }

        /// <summary>
        /// Timed arrivals (Step 6.8): every expected guest whose arrival time has come, in arrival order, is admitted if it can
        /// afford admission and some lift it can ski from is open — it then chooses a lift from the base and walks there — and
        /// is turned away with the reason otherwise.
        /// </summary>
        void ArriveOnTime(GuestRoster roster, double seconds)
        {
            if (_arrivalRosterCount != roster.Count)
            {
                _arrivalOrder.Clear();
                foreach (var g in roster.Guests)
                    if (g.State == GuestState.Expected && !g.Needs.Arrived) _arrivalOrder.Add(g);
                _arrivalOrder.Sort((a, b) => a.ArrivalSeconds != b.ArrivalSeconds ? a.ArrivalSeconds.CompareTo(b.ArrivalSeconds) : a.Id.CompareTo(b.Id));
                _nextArrival = 0;
                _arrivalRosterCount = roster.Count;
            }

            while (_nextArrival < _arrivalOrder.Count && _arrivalOrder[_nextArrival].ArrivalSeconds <= seconds)
            {
                var guest = _arrivalOrder[_nextArrival++];
                if (guest.State != GuestState.Expected || guest.Needs.Arrived) continue;
                string refused = Day.TooLate(seconds) ?? _suspended;
                var parking = Parking;
                if (refused == null && parking != null && !parking.HasSpace)
                {
                    // It came by car and found nowhere to leave it: turned away before anything else, with a bad review.
                    refused = parking.HasOpenLot ? "every parking lot was full" : "no parking lot";
                    if (parking.HasOpenLot)
                    {
                        parking.TurnedAway();
                        guest.Satisfaction.ParkingFull(seconds, roster.Settings.Satisfaction);
                    }
                }

                refused ??= ResortDaySettings.Unaffordable(guest, roster.Settings.Needs);
                var windows = TicketWindows;
                if (refused == null && windows != null && windows.Windows.Count == 0) refused = "no ticket window";
                var rentals = Rentals;
                if (refused == null && guest.NeedsRental && rentals != null && rentals.Available == 0)
                    refused = rentals.Desks.Count == 0 ? "no rental desk" : "no rental sets left";
                LiftChoice choice = null;
                if (refused == null)
                {
                    var graph = Graph;
                    bool dropOff = graph.OutOf(graph.Base).Count == 0;
                    choice = ChooseLift(guest, graph.Base, dropOff);
                    if (windows != null && choice?.Chosen != null)
                    {
                        // With facilities (Step 7.8) it parks and goes through its services first; it chooses again after them.
                        Admit(roster, guest, seconds);
                        continue;
                    }

                    if (Go(roster, guest, choice, dropOff ? (MapPoint?)null : graph.Base.Point, seconds, afterDescent: false))
                    {
                        Admit(roster, guest, seconds);
                        continue;
                    }

                    refused = "nothing to ski" + (choice != null ? " (" + choice.Describe() + ")" : "");
                }

                Depart(roster, guest, DepartureKind.TurnedAway, refused, seconds);
            }
        }

        static string WhyNot(BuiltLift lift) => lift.Operation.State switch
        {
            LiftState.WindHold => " went on wind hold",
            LiftState.Open => " had no open way back to the base any more",
            _ => " closed",
        };

        /// <summary>
        /// Guests queued for a lift that closed (Step 6.8) leave its queue in queue order, each counted once, and choose again from
        /// its bottom station (or go home); riders aboard unload as usual.
        /// </summary>
        void DrainClosedQueues(GuestRoster roster, double seconds)
        {
            foreach (var lift in liftTool.Lifts.Lifts)
            {
                var op = lift.Operation;
                if (op.Queue.Count == 0 || op.State == LiftState.Stopped || TakesGuests(lift)) continue;
                var drained = new List<int>();
                op.Queue.Clear(drained);
                var at = Graph.LiftBottom(lift.Id);
                var entry = GuestDescents.EntryOf(lift);
                foreach (int id in drained)
                {
                    var guest = roster.Find(id);
                    if (guest == null) continue;
                    double waited = _joinedAt.Remove(id, out double joined) ? System.Math.Max(0.0, seconds - joined) : 0.0;
                    guest.History.RecordWait(waited);
                    ClosureReroutes++;
                    guest.Satisfaction.Add(SatisfactionDriver.Closures, -Day.ClosurePoints, seconds,
                        lift.Name + WhyNot(lift) + " while it queued (after " + GuestSatisfaction.Duration(waited) + ")");
                    Continue(roster, guest, at, entry, seconds, afterDescent: false);
                }
            }
        }

        /// <summary>Starts the trip's current leg: walking at walking speed, or skiing the connector with the guest's own turns and pace.</summary>
        void BeginLeg(GuestRoster roster, Guest guest, GuestTrip trip)
        {
            var leg = trip.Current;
            if (leg.Skis)
            {
                var turns = turnsEnabled ? GuestTurns.For(roster.Seed, guest.Id, guest.Skill, leg.Route.WidthMeters) : GuestTurns.None;
                var pace = speedByTerrain ? GuestPace.For(roster.Seed, guest.Id, guest.Skill) : null;
                Movement.Begin(guest.Id, leg.Route, pace != null ? pace.MinMetersPerSecond : speedMetersPerSecond, 0.0, turns, pace);
                roster.SetState(guest.Id, GuestState.Skiing);
            }
            else
            {
                Movement.Begin(guest.Id, leg.Route, LiftChooser.WalkMetersPerSecond, 0.0, GuestTurns.None);
                roster.SetState(guest.Id, GuestState.Walking);
            }

            _trips[leg.Route] = trip;
        }

        void JoinQueue(GuestRoster roster, int guestId, BuiltLift lift, double seconds, bool loop)
        {
            lift.Operation.Queue.Join(guestId, seconds);
            _joinedAt[guestId] = seconds;
            roster.SetState(guestId, GuestState.Queueing);
            if (!loop) return;
            CompletedLoops++;
            _loops[guestId] = LoopsOf(guestId) + 1;
        }

        /// <summary>
        /// The legs from where the guest stands along <paramref name="path"/> to <paramref name="lift"/>'s queue entry: each
        /// run of walk edges one straight-line walk through the places on the way (the base pad's center, other stations),
        /// each run of trail edges one ski along those trails (Step 6.5a). Empty when the guest is already there.
        /// </summary>
        List<TripLeg> TripLegs(MapPoint? standingAt, ResortPath path, BuiltLift lift)
        {
            var legs = new List<TripLeg>();
            var entry = GuestDescents.EntryOf(lift);
            var at = standingAt ?? path?.From.Point;
            var query = terrain != null ? terrain.Query : null;
            var trails = trailTool != null ? trailTool.Network : null;
            int i = 0, n = path != null ? path.Edges.Count : 0;
            while (i < n)
            {
                bool skis = path.Edges[i].Kind == ResortEdgeKind.Trail;
                int j = i;
                while (j < n && (path.Edges[j].Kind == ResortEdgeKind.Trail) == skis) j++;
                bool last = j == n;
                GuestRoute route;
                List<int> ids = null;
                List<ResortEdge> pieces = null;
                if (skis)
                {
                    pieces = new List<ResortEdge>();
                    for (int k = i; k < j; k++) pieces.Add(path.Edges[k]);
                    var stretches = GuestDescents.LegsOf(pieces, trails);
                    if (stretches == null) return new List<TripLeg>();
                    ids = new List<int>();
                    foreach (var s in stretches) ids.Add(s.Trail.Id);
                    route = GuestDescents.RouteThrough(at.HasValue ? new[] { at.Value } : null, stretches, last ? entry : null, query);
                }
                else
                {
                    var points = new List<MapPoint>();
                    if (at.HasValue) points.Add(at.Value);
                    for (int k = i; k < j - 1; k++) points.Add(path.Edges[k].To.Point);
                    points.Add(last && entry.HasValue ? entry.Value : path.Edges[j - 1].To.Point);
                    route = Line(points, query);
                }

                i = j;
                if (route == null) continue;
                at = route.End;
                if (route.LengthMeters >= MinWalkMeters) legs.Add(new TripLeg(route, pieces, ids));
            }

            // Already at the chosen lift's station but standing away from its entry (no edges to follow): walk up to it.
            if (legs.Count == 0 && path != null && at.HasValue && entry.HasValue)
            {
                var route = Line(new List<MapPoint> { at.Value, entry.Value }, query);
                if (route != null && route.LengthMeters >= MinWalkMeters) legs.Add(new TripLeg(route, null, null));
            }

            return legs;
        }

        static GuestRoute Line(List<MapPoint> points, ChairliftCo.Core.Terrain.TerrainQuery query)
        {
            double meters = 0.0;
            for (int i = 1; i < points.Count; i++)
                meters += System.Math.Sqrt((points[i].East - points[i - 1].East) * (points[i].East - points[i - 1].East) + (points[i].North - points[i - 1].North) * (points[i].North - points[i - 1].North));
            if (points.Count < 2 || meters < 1e-6) return null;
            double[] heights = null;
            if (query != null)
            {
                heights = new double[points.Count];
                for (int i = 0; i < heights.Length; i++) heights[i] = query.HeightAt(points[i]);
            }

            return new GuestRoute(points, 0, 0.0, heights);
        }

        sealed class ArrivalOrder : IComparer<GuestArrival>
        {
            public static readonly ArrivalOrder Instance = new ArrivalOrder();

            public int Compare(GuestArrival a, GuestArrival b)
            {
                int c = a.ArrivalSeconds.CompareTo(b.ArrivalSeconds);
                return c != 0 ? c : a.GuestId.CompareTo(b.GuestId);
            }
        }

        /// <summary>
        /// Hooks guests onto new lifts; guests queued for removed lifts go back to the expected pool, or with timed arrivals
        /// choose again as if at the base (Step 6.8).
        /// </summary>
        void SyncLifts(GuestRoster roster, double seconds)
        {
            _riders ??= new Riders(this);
            var network = liftTool.Lifts;
            foreach (var lift in network.Lifts)
            {
                if (_liftOf.ContainsKey(lift.Operation)) continue;
                _liftOf[lift.Operation] = lift;
                lift.Operation.Riders = _riders;
            }

            if (_liftOf.Count == network.Count) return;
            _liftScratch.Clear();
            foreach (var lift in _liftOf.Values)
                if (!ReferenceEquals(network.Find(lift.Id), lift)) _liftScratch.Add(lift);
            foreach (var lift in _liftScratch)
            {
                _liftOf.Remove(lift.Operation);
                if (ReferenceEquals(lift.Operation.Riders, _riders)) lift.Operation.Riders = null;
                var removed = new List<int>();
                lift.Operation.Queue.Clear(removed);
                foreach (int id in removed)
                {
                    var guest = roster?.Find(id);
                    if (guest == null) continue;
                    _joinedAt.Remove(id);
                    if (!timedArrivals)
                    {
                        roster.SetState(id, GuestState.Expected);
                        continue;
                    }

                    guest.Satisfaction.Add(SatisfactionDriver.Closures, -Day.ClosurePoints, seconds, lift.Name + " was removed while it queued");
                    Continue(roster, guest, null, GuestDescents.EntryOf(lift), seconds, afterDescent: false);
                }
            }
        }

        /// <summary>
        /// Development arrivals (until 6.8): one expected guest at a time appears at the base and chooses a lift
        /// (Step 6.5) — the first by id with a lift it can ski down from — then walks to its queue; one arrival per
        /// spacing divided by the open lifts with a way down. When no lift is within walking distance of the base,
        /// guests are dropped off at the lift they choose.
        /// </summary>
        void ArriveAtBase(GuestRoster roster, double seconds)
        {
            if (roster.CountIn(GuestState.Expected) == 0) return;
            int open = 0;
            foreach (var lift in liftTool.Lifts.Lifts)
                if (TakesGuests(lift) && OptionsFromTop(lift.Id).Count > 0) open++;
            if (open == 0 || seconds - _lastBaseArrival < departureSpacingSeconds / open - 1e-9) return;
            _lastBaseArrival = seconds;
            var graph = Graph;
            bool dropOff = graph.OutOf(graph.Base).Count == 0;
            var start = dropOff ? (MapPoint?)null : graph.Base.Point;
            foreach (var guest in roster.Guests)
            {
                if (guest.State != GuestState.Expected || Movement.IsMoving(guest.Id)) continue;
                if (ChooseAndGo(roster, guest, graph.Base, start, seconds, afterDescent: false, dropOff)) return;
            }
        }

        void Boarded(LiftOperation op, LiftRider rider)
        {
            var roster = guests != null ? guests.Roster : null;
            var guest = roster?.Find(rider.GuestId);
            if (guest == null) return;
            roster.SetState(rider.GuestId, GuestState.Riding);
            if (_liftOf.TryGetValue(op, out var boarded)) Log(guest, GuestVisitStage.Boarded, rider.Seconds, boarded.Name);
            if (_joinedAt.Remove(guest.Id, out double joined) && _liftOf.TryGetValue(op, out var lift))
            {
                guest.History.RecordWait(rider.Seconds - joined);
                guest.Satisfaction.Waited(rider.Seconds, rider.Seconds - joined, guest.PatienceSeconds, lift.Name, roster.Settings.Satisfaction);
            }
        }

        void Unloaded(LiftOperation op, LiftRider rider)
        {
            var roster = guests != null ? guests.Roster : null;
            var guest = roster?.Find(rider.GuestId);
            if (guest == null || !_liftOf.TryGetValue(op, out var lift)) return;
            int ride = _rides.TryGetValue(guest.Id, out int n) ? n + 1 : 1;
            _rides[guest.Id] = ride;
            if (timedArrivals && LeavingNow(guest, rider.Seconds) == null && GoEat(roster, guest, Graph.LiftTop(lift.Id), lift, null, rider.Seconds, false)) return;
            SkiDown(roster, guest, lift, ride, rider.Seconds);
        }

        /// <summary>A hungry guest with a meal it can still pay for (pending).</summary>
        bool WantsMeal(Guest guest)
        {
            if (!guest.Needs.Hungry || Restaurants == null) return false;
            var meal = guest.Needs.Latest(GuestRequestKind.Meal);
            return meal != null && meal.Status == GuestRequestStatus.Pending;
        }

        /// <summary>The ways down among <paramref name="options"/> the guest can ski that end where a restaurant can be reached on foot.</summary>
        List<RunOption> FoodOptions(Guest guest, IReadOnlyList<RunOption> options)
        {
            var list = new List<RunOption>();
            foreach (var option in options)
                if (RunChooser.Rejection(guest, option) == null && RestaurantsFrom(option.Destination).Count > 0)
                    list.Add(option);
            return list;
        }

        /// <summary>A guest at <paramref name="lift"/>'s top chooses a way down and skis it (or is stranded).</summary>
        void SkiDown(GuestRoster roster, Guest guest, BuiltLift lift, int ride, double seconds)
        {
            var trails = trailTool != null ? trailTool.Network : null;
            var options = OptionsFromTop(lift.Id);
            if (options.Count == 0) options = AllOptionsFromTop(lift.Id); // the last trail, or the lift that leads back, closed while it was in the air: it may still ski down
            if (timedArrivals && LeavingNow(guest, seconds) != null)
            {
                var home = HomeOptions(guest, lift.Id);
                if (home.Count > 0) options = home; // heading home: a way down that leads there
            }
            else if (timedArrivals && WantsMeal(guest))
            {
                var food = FoodOptions(guest, options);
                if (food.Count > 0) options = food; // hungry: a way down to somewhere it can eat (Step 7.8 balancing)
            }

            var choice = RunChooser.Choose(guest, options, roster.Seed, ride, Graph.LiftTop(lift.Id));
            var descent = choice != null ? GuestDescents.FromOption(lift, choice.Chosen.Option, trails, liftTool.Lifts, terrain != null ? terrain.Query : null) : null;
            if (descent == null)
            {
                NoWayDown++;
                guest.Satisfaction.NoWayDown(seconds, lift.Name, roster.Settings.Satisfaction);
                if (timedArrivals) Recover(roster, guest, Graph.LiftTop(lift.Id)?.Name ?? lift.Name + " top station", seconds, "no way down from the top of " + lift.Name);
                else roster.SetState(guest.Id, GuestState.Expected);
                return;
            }

            guest.History.Record(choice);
            ChosenDescents++;
            LastChoice = choice;
            if (choice.Forced)
            {
                ForcedDescents++;
                guest.Satisfaction.ForcedRun(seconds, choice.Chosen.Option.Describe(trails), guest.Skill, roster.Settings.Satisfaction);
            }

            var route = descent.Route;
            var turns = turnsEnabled ? GuestTurns.For(roster.Seed, guest.Id, guest.Skill, route.WidthMeters) : GuestTurns.None;
            var pace = speedByTerrain ? GuestPace.For(roster.Seed, guest.Id, guest.Skill) : null;
            Movement.Begin(guest.Id, route, pace != null ? pace.MinMetersPerSecond : speedMetersPerSecond, 0.0, turns, pace);
            _descents[route] = descent;
            roster.SetState(guest.Id, GuestState.Skiing);
        }

        /// <summary>Where a guest went to eat from, and where it is eating (Step 7.4).</summary>
        sealed class MealStop
        {
            public ResortNode At;
            public BuiltLift Top;
            public MapPoint? StandingAt;
            public bool AfterDescent;
            public Restaurant Restaurant;

            /// <summary>Restaurants it has already tried this time (Step 7.8 balancing): it tries each at most once.</summary>
            public readonly HashSet<Restaurant> Tried = new HashSet<Restaurant>();
        }

        /// <summary>
        /// The restaurants reachable on foot from <paramref name="at"/> (the base, a lift's bottom or top station) by their walking
        /// paths (Step 7.3), with the walk; one with a path to the base also serves the lifts whose bottom stations are at the base
        /// (M8 gate). Found once per plan and lift network.
        /// </summary>
        public IReadOnlyList<RestaurantChoice> RestaurantsFrom(ResortNode at)
        {
            var restaurants = Restaurants;
            if (at == null || restaurants == null || restaurants.All.Count == 0) return System.Array.Empty<RestaurantChoice>();
            var key = (facilityTool.Plan.Version, liftTool != null ? liftTool.Lifts.Count : 0);
            if (!key.Equals(_restaurantsKey))
            {
                _restaurantsAt.Clear();
                foreach (var r in restaurants.All)
                {
                    if (!r.Site.IsOpen) continue;
                    var paths = facilityTool.PathsOf(r.Site);
                    foreach (var path in paths) Add((path.LiftId, path.Upper), r, path.LengthMeters);
                    var atBase = paths.Find(p => p.ToBase);
                    if (atBase.ToName == null || liftTool == null) continue;
                    foreach (var lift in liftTool.Lifts.Lifts) // back from a run, at a lift by the base
                    {
                        var bottom = Graph.LiftBottom(lift.Id);
                        if (bottom == null || !Graph.Walks(bottom, Graph.Base) || paths.Exists(p => p.LiftId == lift.Id && !p.Upper)) continue;
                        Add((lift.Id, false), r, new FacilityPath(atBase.From, bottom.Point, bottom.Name, lift.Id, false).LengthMeters);
                    }
                }

                _restaurantsKey = key;
            }

            (int, bool) at_ = at.Kind switch
            {
                ResortNodeKind.Base => (0, false),
                ResortNodeKind.LiftBottom => (at.LiftId, false),
                ResortNodeKind.LiftTop => (at.LiftId, true),
                _ => (-1, false),
            };
            return _restaurantsAt.TryGetValue(at_, out var found) ? found : (IReadOnlyList<RestaurantChoice>)System.Array.Empty<RestaurantChoice>();

            void Add((int lift, bool upper) place, Restaurant r, double walkMeters)
            {
                if (!_restaurantsAt.TryGetValue(place, out var list)) _restaurantsAt[place] = list = new List<RestaurantChoice>();
                list.Add(new RestaurantChoice(r, walkMeters));
            }
        }

        /// <summary>
        /// A hungry guest with a pending meal it can pay for, at <paramref name="at"/>, looks for a meal among the restaurants within
        /// reach (Step 7.4): seated or in line it is in service until the meal is over (true); food gone everywhere sends it on
        /// hungry with a bad review (false), as does no restaurant in reach (without the review).
        /// </summary>
        bool GoEat(GuestRoster roster, Guest guest, ResortNode at, BuiltLift top, MapPoint? standingAt, double seconds, bool afterDescent)
        {
            if (!guest.Needs.Hungry) return false;
            var meal = guest.Needs.Latest(GuestRequestKind.Meal);
            if (meal == null || meal.Status != GuestRequestStatus.Pending) return false;
            var choices = RestaurantsFrom(at);
            if (choices.Count == 0) return false;
            var visit = Restaurants.Visit(guest.Id, choices, seconds, MealPatience(guest), meal.Dollars);
            if (visit.PassedFull.Count > 0) SentToAnotherRestaurant++;
            switch (visit.Outcome)
            {
                case MealOutcome.Seated:
                    MealsServed++; // served (and paid) at the handover, a moment later
                    break;
                case MealOutcome.Queued:
                    break;
                case MealOutcome.SoldOut:
                    guest.Needs.Unserved(meal);
                    LeftHungry++;
                    guest.Satisfaction.Unserved(seconds, visit.Restaurant.Name + " had sold out", roster.Settings.Satisfaction);
                    return false;
                default:
                    return false;
            }

            var stop = new MealStop { At = at, Top = top, StandingAt = standingAt, AfterDescent = afterDescent, Restaurant = visit.Restaurant };
            stop.Tried.Add(visit.Restaurant);
            _meals[guest.Id] = stop;
            roster.SetState(guest.Id, GuestState.InService);
            return true;
        }

        /// <summary>
        /// Restaurants open with the first tick of the day and close at its end (Step 7.4); every tick meals end, lines move into
        /// freed seats and guests give up, each guest coming back to where it went to eat from.
        /// </summary>
        void AdvanceRestaurants(GuestRoster roster, double seconds)
        {
            var restaurants = Restaurants;
            if (restaurants == null) return;
            if (!_foodDayOpened)
            {
                _foodDayOpened = true;
                restaurants.OpenDay(facilityTool.Funds, seconds);
            }

            var events = restaurants.Advance(seconds);
            if (!_foodDayClosed && seconds >= Day.CloseSeconds)
            {
                _foodDayClosed = true;
                events.AddRange(restaurants.CloseDay(seconds));
            }

            foreach (var e in events) MealChanged(roster, e);
        }

        void MealChanged(GuestRoster roster, MealEvent e)
        {
            var guest = roster.Find(e.GuestId);
            if (guest == null || !_meals.TryGetValue(e.GuestId, out var stop)) return;
            var meal = guest.Needs.Latest(GuestRequestKind.Meal);
            if (e.Kind == MealEventKind.Seated)
            {
                MealsServed++;
                return;
            }

            if (e.Kind == MealEventKind.Served)
            {
                // The kitchen hands the meal over and it is paid (Step 7.8).
                if (meal != null && meal.Status == GuestRequestStatus.Pending) guest.Needs.Serve(meal);
                Log(guest, GuestVisitStage.Meal, e.Seconds, e.Restaurant.Name);
                _completed.Add(new CompletedService(ServiceKind.Meal, guest.Id, e.Restaurant.Site, e.Seconds, e.Dollars, e.WaitedSeconds));
                return;
            }

            if (e.Hungry) Log(guest, GuestVisitStage.GaveUp, e.Seconds, e.Reason);
            if (e.Hungry && meal != null && meal.Status == GuestRequestStatus.Pending && TryAnotherRestaurant(roster, guest, stop, e.Seconds)) return;

            if (e.Hungry)
            {
                if (meal != null && meal.Status == GuestRequestStatus.Pending) guest.Needs.Unserved(meal);
                LeftHungry++;
                guest.Satisfaction.Unserved(e.Seconds, e.Reason, roster.Settings.Satisfaction);
            }

            // Back where it went to eat from: on with its day.
            _meals.Remove(e.GuestId);
            if (stop.Top != null && ReferenceEquals(liftTool.Lifts.Find(stop.Top.Id), stop.Top))
            {
                SkiDown(roster, guest, stop.Top, _rides.TryGetValue(guest.Id, out int ride) ? ride : 1, e.Seconds);
                return;
            }

            Continue(roster, guest, stop.Top != null ? null : stop.At, stop.StandingAt, e.Seconds, stop.AfterDescent);
        }

        /// <summary>
        /// A guest who gave up on a restaurant's line (or found it sold out or closing) tries another restaurant it can reach
        /// from where it went to eat, one it has not tried (Step 7.8 balancing); true when it is seated or in line there.
        /// </summary>
        bool TryAnotherRestaurant(GuestRoster roster, Guest guest, MealStop stop, double seconds)
        {
            var others = new List<RestaurantChoice>();
            foreach (var c in RestaurantsFrom(stop.At))
                if (!stop.Tried.Contains(c.Restaurant) && c.Restaurant.IsOpen && c.Restaurant.Left > 0)
                    others.Add(c);
            if (others.Count == 0) return false;
            var visit = Restaurants.Visit(guest.Id, others, seconds, MealPatience(guest), guest.Needs.Latest(GuestRequestKind.Meal).Dollars);
            if (visit.Outcome != MealOutcome.Seated && visit.Outcome != MealOutcome.Queued) return false;
            SentToAnotherRestaurant++;
            if (visit.Outcome == MealOutcome.Seated) MealsServed++;
            stop.Restaurant = visit.Restaurant;
            stop.Tried.Add(visit.Restaurant);
            return true;
        }

        sealed class Riders : ILiftRiders
        {
            readonly GuestTraffic _owner;
            public Riders(GuestTraffic owner) => _owner = owner;
            public void Boarded(LiftOperation lift, LiftRider rider) => _owner.Boarded(lift, rider);
            public void Unloaded(LiftOperation lift, LiftRider rider) => _owner.Unloaded(lift, rider);
        }

        /// <summary>Draws every moving guest at <paramref name="alpha"/> between the last two ticks (0–1).</summary>
        public void DrawFrame(double alpha)
        {
            DrawWaitBoards();
            if (guests == null || terrain == null || terrain.Query == null || _movement == null) return;
            _view ??= new GuestFiguresView(material, transform);
            var roster = guests.Roster;
            _view.BeginFrame();
            var camera = Camera.main;
            var eye = camera != null ? camera.transform.position : (Vector3?)null;
            foreach (var progress in _movement.Moving)
            {
                var guest = roster.Find(progress.GuestId);
                if (guest == null) continue;
                double at = progress.InterpolatedDistance(alpha), shift = progress.InterpolatedShift(alpha);
                _view.Show(guest, PoseAt(progress.Route, at, progress.SpeedMetersPerSecond, progress.Turns, shift, eye));
            }

            if (liftTool != null)
            {
                foreach (var lift in liftTool.Lifts.Lifts)
                {
                    var queue = lift.Operation.Queue;
                    for (int i = 0; i < queue.Count; i++)
                    {
                        var guest = roster.Find(queue[i].GuestId);
                        if (guest == null) continue;
                        var pose = QueuePose(lift, i);
                        pose.FromAfar = eye.HasValue && IsFar(pose.Position, eye.Value);
                        _view.Show(guest, pose);
                    }
                }
            }

            _view.EndFrame();
        }

        /// <summary>Brings the lift wait boards up to date (Step 6.5b): one per lift, with the wait for a guest joining now.</summary>
        void DrawWaitBoards()
        {
            if (!waitBoards || liftTool == null || terrain == null || terrain.Query == null) return;
            _boards ??= new LiftWaitBoards(transform, trailTool != null ? trailTool.SignTextMaterial : null);
            _boards.Sync(liftTool.Lifts.Lifts, lift => LiftWaitBoards.WaitText(lift.Operation), terrain.Query);
        }

        /// <summary>Guests in a queue stand in lanes of this many, back from the entry.</summary>
        public const int QueueLaneLength = 8;

        public const double QueuePitchMeters = 1.1;
        public const double QueueLaneGapMeters = 1.4;

        /// <summary>
        /// Where the guest <paramref name="place"/> places from the front of <paramref name="lift"/>'s queue
        /// stands: back from the entry anchor in lanes of <see cref="QueueLaneLength"/> that switch back away
        /// from the station, facing the way the entry faces. The next cabinful of a gondola is on its way onto the
        /// deck and into the cabin instead (<see cref="CabinBoarding"/>).
        /// </summary>
        public GuestPose QueuePose(BuiltLift lift, int place)
        {
            var query = terrain.Query;
            if (CabinBoarding.OnDeck(lift, place) && place < lift.Operation.Queue.Count)
                return CabinBoarding.Pose(lift, place, LanePoint(lift, place, out _), lift.Operation.Queue[place].JoinedSeconds, query);
            var point = QueuePoint(lift, place, out double heading);
            var world = query.Field.Frame.MapToWorld(point, query.HeightAt(point) + SurfaceLiftMeters);
            return new GuestPose(new Vector3((float)world.X, (float)world.Y, (float)world.Z), (float)heading);
        }

        /// <summary>Where on the map the guest <paramref name="place"/> places from the front of the queue stands, and its heading (degrees).</summary>
        public MapPoint QueuePoint(BuiltLift lift, int place, out double heading)
        {
            int deck = CabinBoarding.DeckPlaces(lift);
            var lane = LanePoint(lift, place < deck ? place : place - deck, out heading);
            return place < deck ? CabinBoarding.DeckSpot(lift, place) : lane;
        }

        static MapPoint LanePoint(BuiltLift lift, int place, out double heading)
        {
            var station = lift.Report.LowerStation;
            var entry = station?.Find(StationAnchorKind.Entry);
            var center = lift.Lower.Center;
            var p = entry.HasValue ? entry.Value.Point : center;
            double fe = entry.HasValue ? entry.Value.FacingEast : 0.0, fn = entry.HasValue ? entry.Value.FacingNorth : 1.0;
            double se = fn, sn = -fe; // to the right of the facing
            if (se * (p.East - center.East) + sn * (p.North - center.North) < 0.0)
            {
                se = -se;
                sn = -sn;
            }

            int lane = place / QueueLaneLength, k = place % QueueLaneLength;
            if ((lane & 1) == 1) k = QueueLaneLength - 1 - k;
            double back = k * QueuePitchMeters, side = lane * QueueLaneGapMeters;
            heading = System.Math.Atan2(fe, fn) * 180.0 / System.Math.PI;
            return new MapPoint(p.East - fe * back + se * side, p.North - fn * back + sn * side);
        }

        /// <summary>
        /// Where the guest is on the map now (Step 6.9): on its line down a run or walk, or its place in a queue; null when riding,
        /// expected or gone.
        /// </summary>
        public MapPoint? PositionOf(int guestId)
        {
            if (_movement != null && _movement.TryGetProgress(guestId, out var p)) return p.InterpolatedPoint(1.0);
            if (liftTool == null) return null;
            foreach (var lift in liftTool.Lifts.Lifts)
            {
                int at = lift.Operation.Queue.PositionOf(guestId);
                if (at >= 0) return QueuePoint(lift, at, out _);
            }

            return null;
        }

        /// <summary>The guest skiing, walking or queueing nearest <paramref name="point"/> within <paramref name="maxMeters"/>, or null; ties by id (Step 6.9).</summary>
        public Guest NearestGuest(MapPoint point, double maxMeters)
        {
            var roster = guests != null ? guests.Roster : null;
            if (roster == null) return null;
            Guest best = null;
            double bestMeters = maxMeters;
            foreach (var guest in roster.Guests)
            {
                if (guest.State != GuestState.Skiing && guest.State != GuestState.Walking && guest.State != GuestState.Queueing) continue;
                var at = PositionOf(guest.Id);
                if (!at.HasValue) continue;
                double m = System.Math.Sqrt((at.Value.East - point.East) * (at.Value.East - point.East) + (at.Value.North - point.North) * (at.Value.North - point.North));
                if (m < bestMeters - 1e-9 || best == null && m <= bestMeters)
                {
                    best = guest;
                    bestMeters = m;
                }
            }

            return best;
        }

        /// <summary>
        /// What the guest is doing now and where it is heading (Step 6.9): "queueing for Lift 2 (4th of 12; joined 9:42)" and
        /// "Lift 2 top station"; "skiing a run (62 % of 1840 m)" and "Lift 1 bottom station"; "walking home (120 m to go)" and "the base".
        /// </summary>
        public (string now, string heading) Whereabouts(Guest guest)
        {
            var day = Day;
            var graph = LiftsCarryGuests ? Graph : null;
            switch (guest.State)
            {
                case GuestState.Expected:
                    return timedArrivals && !guest.Needs.Arrived
                        ? (T("expected at {0}", day.TimeOfDay(guest.ArrivalSeconds)), T("the base"))
                        : ("in the expected pool (development loop)", "—");
                case GuestState.Departed:
                    for (int i = _departures.Count - 1; i >= 0; i--)
                        if (_departures[i].GuestId == guest.Id)
                            return (IsChinese ? T("gone at {0}: {1}", day.TimeOfDay(_departures[i].Seconds), Retell(_departures[i].Reason)) : "gone: " + _departures[i].Describe(day), T("home"));
                    return (T("gone"), T("home"));
                case GuestState.Queueing:
                    foreach (var lift in liftTool.Lifts.Lifts)
                    {
                        var queue = lift.Operation.Queue;
                        int at = queue.PositionOf(guest.Id);
                        if (at < 0) continue;
                        string name = Named(lift.Name), place = Ordinal(at + 1);
                        return (_joinedAt.TryGetValue(guest.Id, out double j) ? T("queueing for {0} ({1} of {2}; joined {3})", name, place, queue.Count, day.TimeOfDay(j)) : T("queueing for {0} ({1} of {2})", name, place, queue.Count),
                            Retell(graph?.LiftTop(lift.Id)?.Name ?? LiftStationReach.StationName(lift, true)));
                    }

                    break;
                case GuestState.Riding:
                    foreach (var lift in liftTool.Lifts.Lifts)
                    {
                        var op = lift.Operation;
                        for (int c = 0; c < op.Chairs.Count; c++)
                        for (int seat = 0; seat < op.SeatsPerChair; seat++)
                            if (op.GuestOnSeat(c, seat) == guest.Id)
                                return (lift.Preset.Carrier == LiftCarrier.Cabin ? T("riding {0} (cabin {1})", Named(lift.Name), c + 1) : T("riding {0} (chair {1})", Named(lift.Name), c + 1),
                                    Retell(graph?.LiftTop(lift.Id)?.Name ?? LiftStationReach.StationName(lift, true)));
                    }

                    break;
                case GuestState.InService:
                {
                    var eating = EatingAt(guest.Id);
                    if (eating != null)
                        return (eating.IsSeated(guest.Id) ? T("eating at {0}", Named(eating.Name)) : T("in line for a meal at {0}", Named(eating.Name)), T("back to the slopes"));
                    var point = TicketWindows?.InLineAt(guest.Id);
                    if (point != null)
                        return (point.Queue.IsWaiting(guest.Id) ? T("in line for a ticket at {0} ({1} waiting)", Named(point.Name), point.Queue.Waiting) : T("buying a ticket at {0} ({1} waiting)", Named(point.Name), point.Queue.Waiting),
                            T("the rental desk or the slopes"));
                    var desk = Rentals?.InLineAt(guest.Id);
                    if (desk != null)
                        return (desk.Queue.IsWaiting(guest.Id) ? T("in line for rental gear at {0} ({1} waiting)", Named(desk.Name), desk.Queue.Waiting) : T("being fitted at {0} ({1} waiting)", Named(desk.Name), desk.Queue.Waiting),
                            T("the slopes"));
                    break;
                }
                case GuestState.Skiing:
                case GuestState.Walking:
                    if (_movement == null || !_movement.TryGetProgress(guest.Id, out var p)) break;
                    double left = System.Math.Max(0.0, p.Route.LengthMeters - p.DistanceMeters);
                    bool walks = guest.State == GuestState.Walking;
                    if (_descents.TryGetValue(p.Route, out var descent))
                        return (T("skiing a run ({0:0} % of {1:0} m)", 100.0 * p.DistanceMeters / System.Math.Max(1e-6, p.Route.LengthMeters), p.Route.LengthMeters),
                            descent.ToLift == null ? T("the base") : Retell(graph?.LiftBottom(descent.ToLift.Id)?.Name ?? LiftStationReach.StationName(descent.ToLift, false)));
                    if (_trips.TryGetValue(p.Route, out var trip))
                    {
                        left += trip.MetersAfterCurrent;
                        if (trip.Home) return (walks ? T("walking home ({0:0} m to go)", left) : T("skiing home ({0:0} m to go)", left), T("the base"));
                        string lift = Named(trip.ToLift.Name);
                        return (walks ? T("walking to {0} ({1:0} m to go)", lift, left) : T("skiing to {0} ({1:0} m to go)", lift, left), T("{0} queue", lift));
                    }

                    return ("skiing a trail (development loop)", "the end of the trail");
            }

            return (T(guest.State.ToString().ToLowerInvariant() + "|a guest"), "—");
        }

        /// <summary>
        /// The guest inspector's lines (Step 6.9): who it is, what it is doing and where it is heading, why it is leaving, its last
        /// decision with every alternative weighed (and the other kind of decision, briefly), its needs, its satisfaction with the
        /// latest deductions, and its departure.
        /// </summary>
        public List<string> InspectGuest(int guestId)
        {
            var lines = new List<string>();
            var guest = guests != null ? guests.Roster.Find(guestId) : null;
            if (guest == null) return lines;
            var trails = trailTool != null ? trailTool.Network : null;
            lines.Add(GuestInspection.Profile(guest));
            var (now, heading) = Whereabouts(guest);
            lines.Add("Now       " + now);
            lines.Add("Heading   " + heading);
            string leaving = LeavingReason(guest.Id);
            if (leaving != null && guest.State != GuestState.Departed) lines.Add("Leaving   " + leaving);

            var history = guest.History;
            var lift = GuestInspection.LiftAlternatives(history.LastLiftChoice);
            var run = GuestInspection.RunAlternatives(history.LastChoice, trails);
            var (last, other) = history.LastDecision == GuestDecision.Run ? (run, lift) : (lift, run);
            if (last.Count > 0)
            {
                lines.Add("Decided   " + last[0]);
                for (int i = 1; i < last.Count; i++) lines.Add(last[i]);
            }
            else lines.Add("Decided   nothing yet");

            if (other.Count > 0) lines.Add("Before    " + other[0]);
            lines.Add("Needs     " + guest.Needs.Describe());
            var visit = VisitOf(guest.Id);
            if (visit != null) lines.Add("Visit     " + visit.Describe());
            lines.Add("Mood      " + guest.Satisfaction.Explain());
            int shown = 0;
            var events = guest.Satisfaction.Events;
            for (int i = events.Count - 1; i >= 0 && shown < 3; i--)
            {
                if (events[i].Points >= 0.0) continue;
                lines.Add("  " + GuestSatisfaction.Points(events[i].Points) + " " + events[i].Reason + " at " + Day.TimeOfDay(events[i].Seconds));
                shown++;
            }

            return lines;
        }

        static string Ordinal(int n)
        {
            if (IsChinese) return n.ToString(CultureInfo.InvariantCulture);
            int tens = n % 100;
            string suffix = tens >= 11 && tens <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
            return n.ToString(CultureInfo.InvariantCulture) + suffix;
        }

        /// <summary>From this far a guest is some five pixels high: how it leans cannot be seen.</summary>
        const float PlainPoseMeters = 400f;

        static bool IsFar(Vector3 place, Vector3 eye) => (place - eye).sqrMagnitude > PlainPoseMeters * PlainPoseMeters;

        /// <summary>
        /// The figure pose <paramref name="distanceMeters"/> down <paramref name="route"/> on the guest's own line
        /// (its <paramref name="turns"/>, stepped aside by <paramref name="shiftMeters"/> to pass): on the trail
        /// surface, facing along the line, pitched by the descent along it and leaning by its radius.
        /// </summary>
        /// <param name="seenFrom">Where it is looked at from, if known: from beyond <see cref="PlainPoseMeters"/> it only faces the way it goes,
        /// upright (Step 13.5).</param>
        public GuestPose PoseAt(GuestRoute route, double distanceMeters, double speed, GuestTurns turns = null, double shiftMeters = 0.0, Vector3? seenFrom = null)
        {
            turns ??= GuestTurns.None;
            var query = terrain.Query;
            var frame = query.Field.Frame;
            var point = turns.PointOn(route, distanceMeters, shiftMeters);
            var world = frame.MapToWorld(point, query.HeightAt(point) + SurfaceLiftMeters);

            var feet = new Vector3((float)world.X, (float)world.Y, (float)world.Z);
            if (seenFrom.HasValue && IsFar(feet, seenFrom.Value)) return new GuestPose(feet, (float)turns.HeadingOn(route, distanceMeters)) { FromAfar = true };

            // Pitch: the descent along the guest's line over ± 2 m of centerline (positive downhill tips it forward).
            const double half = 2.0;
            double from = System.Math.Max(0.0, distanceMeters - half), to = System.Math.Min(route.LengthMeters, distanceMeters + half);
            double pitch = 0.0;
            if (to - from > 1e-6)
            {
                var a = turns.PointOn(route, from, shiftMeters);
                var b = turns.PointOn(route, to, shiftMeters);
                double run = System.Math.Sqrt((b.East - a.East) * (b.East - a.East) + (b.North - a.North) * (b.North - a.North));
                double drop = query.HeightAt(a) - query.HeightAt(b);
                if (run > 1e-6) pitch = System.Math.Atan2(drop, run) * 180.0 / System.Math.PI;
            }

            double lean = GuestLean.Degrees(speed, turns.TurnRadiusOn(route, distanceMeters));
            return new GuestPose(feet, (float)turns.HeadingOn(route, distanceMeters), (float)pitch, (float)lean);
        }

        /// <summary>
        /// One line for the panel about lifts carrying guests: "Lifts     12 queueing · 20 riding · 37 loops ·
        /// mean wait 34 s"; null without a lift.
        /// </summary>
        public string LiftStatusLine()
        {
            if (!LiftsCarryGuests) return null;
            int queueing = 0, riding = 0, boarded = 0;
            double waited = 0.0;
            foreach (var lift in liftTool.Lifts.Lifts)
            {
                var op = lift.Operation;
                queueing += op.Queue.Count;
                boarded += op.Queue.TotalBoarded;
                waited += op.Queue.TotalWaitSeconds;
                for (int c = 0; c < op.Chairs.Count; c++)
                for (int s = 0; s < op.SeatsPerChair; s++)
                    if (op.GuestOnSeat(c, s) > 0) riding++;
            }

            string line = string.Format(CultureInfo.InvariantCulture, "Lifts     {0} queueing · {1} riding · {2} loop{3}",
                queueing, riding, CompletedLoops, CompletedLoops == 1 ? "" : "s");
            if (boarded > 0) line += string.Format(CultureInfo.InvariantCulture, " · mean wait {0:0} s", waited / boarded);
            return line;
        }

        /// <summary>
        /// "Waits     Lift 1 ~45 s (12 in line) · Lift 2 ~3 s · Lift 3 closed": the expected wait of a guest joining each
        /// queue now (Step 6.5); null without a lift.
        /// </summary>
        public string WaitLine()
        {
            if (!LiftsCarryGuests) return null;
            var parts = new List<string>();
            foreach (var lift in liftTool.Lifts.Lifts)
            {
                var op = lift.Operation;
                if (op.State != LiftState.Open)
                {
                    parts.Add(lift.Name + " " + op.State.ToString().ToLowerInvariant());
                    continue;
                }

                string part = lift.Name + " " + LiftWaits.Label(LiftWaits.Seconds(op.Queue.Count, op.SeatsPerChair, op.IntervalSeconds));
                if (op.Queue.Count > 0) part += " (" + op.Queue.Count.ToString(CultureInfo.InvariantCulture) + " in line)";
                parts.Add(part);
            }

            return "Waits     " + string.Join(" · ", parts);
        }

        /// <summary>
        /// "Lift picks 120 · 14 for another lift · 0 over patience · 3 walking · last: guest 12 (advanced, patience 6 min) Lift 2:
        /// walk 211 m · ~5 s wait · 1850 m run (best of 3 lifts; here ~3 min)"; null without a lift.
        /// </summary>
        public string LiftChoiceLine()
        {
            if (!LiftsCarryGuests) return null;
            string last = "";
            if (LastLiftChoice != null)
            {
                var guest = guests != null ? guests.Roster.Find(LastLiftChoice.GuestId) : null;
                last = string.Format(CultureInfo.InvariantCulture, " · last: guest {0}{1} {2}", LastLiftChoice.GuestId,
                    guest != null ? string.Format(CultureInfo.InvariantCulture, " ({0}, patience {1:0} min)", guest.Skill.ToString().ToLowerInvariant(), guest.PatienceSeconds / 60.0) : "",
                    LastLiftChoice.Describe());
            }

            return string.Format(CultureInfo.InvariantCulture, "Lift picks {0} · {1} for another lift · {2} over patience · {3} walking · {4} by connector{5}",
                LiftChoices, LeftForAnotherLift, ImpatientChoices, WalkingCount, ConnectorTrips, last);
        }

        /// <summary>
        /// "Needs     hunger 38 % · energy 71 % · 12 hungry · 3 tired · asked 41 tickets $3,075 · 30 rentals $1,200 · 9 meals $180 ·
        /// 2 rests · 4 over budget · nothing charged" (Step 6.6): the mean needs of the guests at the resort and the requests so far;
        /// null before anyone arrived.
        /// </summary>
        public string NeedsLine()
        {
            var roster = guests != null ? guests.Roster : null;
            if (roster == null || (roster.Present == 0 && _requests.Count == 0)) return null;
            double hunger = 0.0, energy = 0.0;
            int present = 0, hungry = 0, tired = 0;
            foreach (var guest in roster.Guests)
            {
                if (!GuestNeeds.Present(guest.State)) continue;
                present++;
                hunger += guest.Needs.Hunger;
                energy += guest.Needs.Energy;
                if (guest.Needs.Hungry) hungry++;
                if (guest.Needs.Tired) tired++;
            }

            string line = present > 0
                ? string.Format(CultureInfo.InvariantCulture, "Needs     hunger {0:0} % · energy {1:0} % · {2} hungry · {3} tired", 100.0 * hunger / present, 100.0 * energy / present, hungry, tired)
                : "Needs     nobody at the resort";
            line += string.Format(CultureInfo.InvariantCulture, " · asked {0} ticket{1} {2} · {3} rental{4} {5} · {6} meal{7} {8} · {9} rest{10}",
                RequestCount(GuestRequestKind.Ticket, GuestRequestStatus.Pending), RequestCount(GuestRequestKind.Ticket, GuestRequestStatus.Pending) == 1 ? "" : "s", Funds.Format(IntendedDollars(GuestRequestKind.Ticket)),
                RequestCount(GuestRequestKind.Rental, GuestRequestStatus.Pending), RequestCount(GuestRequestKind.Rental, GuestRequestStatus.Pending) == 1 ? "" : "s", Funds.Format(IntendedDollars(GuestRequestKind.Rental)),
                RequestCount(GuestRequestKind.Meal, GuestRequestStatus.Pending), RequestCount(GuestRequestKind.Meal, GuestRequestStatus.Pending) == 1 ? "" : "s", Funds.Format(IntendedDollars(GuestRequestKind.Meal)),
                RequestCount(GuestRequestKind.Rest), RequestCount(GuestRequestKind.Rest) == 1 ? "" : "s");
            int over = 0;
            foreach (var r in _requests)
                if (r.Status == GuestRequestStatus.OverBudget) over++;
            if (over > 0) line += string.Format(CultureInfo.InvariantCulture, " · {0} over budget", over);
            int dear = RequestCount(GuestRequestKind.Meal, GuestRequestStatus.TooDear);
            if (dear > 0) line += string.Format(CultureInfo.InvariantCulture, " · {0} found lunch too dear", dear);
            long paid = 0;
            foreach (var r in _requests)
                if (r.Status == GuestRequestStatus.Served) paid += r.Dollars;
            return line + (paid > 0 ? " · " + Funds.Format(paid) + " paid for services" : " · nothing charged");
        }

        /// <summary>"Rentals   22 rented $880 · 18 out · 4 returned · 42 of 60 sets available · Base Lodge 42/60" (Step 7.6); null without the facility tool.</summary>
        public string RentalsLine()
        {
            var rentals = Rentals;
            return rentals == null ? null : "Rentals   " + rentals.Describe();
        }

        /// <summary>"Parking   97 parked · 3 to another lot · 2 turned away (full) · 303 of 400 spaces free · Base Lot 303/400" (Step 7.7); null without the facility tool.</summary>
        public string ParkingLine()
        {
            var parking = Parking;
            return parking == null ? null : "Parking   " + parking.Describe();
        }

        /// <summary>"Tickets   46 tickets sold $3,450 · 38 passes scanned · Base Lodge 84" (Step 7.5); null without ticket windows.</summary>
        public string TicketsLine()
        {
            var windows = TicketWindows;
            return windows == null ? null : "Tickets   " + windows.Describe();
        }

        /// <summary>
        /// "Meals     61 served · 3 to another restaurant · 2 left hungry · 2 restaurants · 100 meals · 61 sold · 39 left · …"
        /// (Step 7.4); null without restaurants.
        /// </summary>
        public string MealsLine()
        {
            var restaurants = Restaurants;
            if (restaurants == null || restaurants.All.Count == 0) return null;
            return string.Format(CultureInfo.InvariantCulture, "Meals     {0} served · {1} to another restaurant · {2} left hungry · {3} · food earned {4}",
                MealsServed, SentToAnotherRestaurant, LeftHungry, restaurants.Describe(), Funds.Format(restaurants.FoodResult));
        }

        /// <summary>
        /// "Mood      mean 81 (start 70) · 3 below 50 · runs +612.4 · new runs +80.2 · waits −84.0 (31) · hunger −40.0 (20)"
        /// (Step 6.7): the mean satisfaction of the guests at the resort, how many are unhappy, and each driver's total over
        /// every guest who arrived; null before anyone arrived.
        /// </summary>
        public string MoodLine()
        {
            var roster = guests != null ? guests.Roster : null;
            if (roster == null) return null;
            var totals = new double[GuestSatisfaction.DriverCount];
            var counts = new int[GuestSatisfaction.DriverCount];
            double sum = 0.0;
            int present = 0, unhappy = 0, arrived = 0;
            foreach (var guest in roster.Guests)
            {
                if (!guest.Needs.Arrived) continue;
                arrived++;
                var mood = guest.Satisfaction;
                for (int d = 0; d < totals.Length; d++)
                {
                    totals[d] += mood.Total((SatisfactionDriver)d);
                    counts[d] += mood.Count((SatisfactionDriver)d);
                }

                if (!GuestNeeds.Present(guest.State)) continue;
                present++;
                sum += mood.Score;
                if (mood.Score < UnhappyBelow) unhappy++;
            }

            if (arrived == 0) return null;
            string line = present > 0
                ? string.Format(CultureInfo.InvariantCulture, "Mood      mean {0:0} (start {1:0}) · {2} below {3:0}", sum / present, roster.Settings.Satisfaction.Start, unhappy, UnhappyBelow)
                : "Mood      nobody at the resort";
            for (int d = 0; d < totals.Length; d++)
            {
                if (counts[d] == 0) continue;
                line += " · " + GuestSatisfaction.Label((SatisfactionDriver)d) + " " + GuestSatisfaction.Points(totals[d]);
                if (totals[d] < 0.0) line += " (" + counts[d].ToString(CultureInfo.InvariantCulture) + ")";
            }

            return line;
        }

        /// <summary>
        /// "Day       11:42 (lifts 9:00–16:00) · 62 arrived · 8 turned away · 3 left · 0 recovered · 54 here · 30 expected ·
        /// last: guest 12 left at 11:40: exhausted (energy 14 %) · …" (Step 6.8); the development loop says so; null without guests.
        /// </summary>
        public string DayLine()
        {
            var roster = guests != null ? guests.Roster : null;
            if (roster == null) return null;
            if (!timedArrivals) return "Day       development loop: guests arrive as fast as spacing allows and never leave";
            var day = Day;
            var a = Account();
            int arrived = 0;
            foreach (var g in roster.Guests) if (g.Needs.Arrived) arrived++;
            string line = string.Format(CultureInfo.InvariantCulture, "Day       {0} (lifts {1}–{2}) · {3} arrived · {4} turned away · {5} left · {6} recovered · {7} here · {8} expected",
                day.TimeOfDay(LiftSeconds), day.TimeOfDay(0.0), day.TimeOfDay(day.CloseSeconds), arrived, a.TurnedAway, a.Left, a.Recovered, a.Present, a.Expected);
            if (ClosureReroutes > 0) line += string.Format(CultureInfo.InvariantCulture, " · {0} rerouted from closed lifts", ClosureReroutes);
            return _departures.Count > 0 ? line + " · last: " + _departures[_departures.Count - 1].Describe(day) : line;
        }

        /// <summary>Guests below this satisfaction count as unhappy on the panel.</summary>
        public const double UnhappyBelow = 50.0;

        /// <summary>One line for the panel: how many are skiing on how many trails, runs finished, how many give way and their mean speed.</summary>
        public string StatusLine()
        {
            int moving = _movement != null ? _movement.MovingCount : 0;
            int trails = trailTool != null ? trailTool.BuiltTrails.Count : 0;
            string line = string.Format(CultureInfo.InvariantCulture, "Skiing    {0} guest{1} on {2} trail{3} · {4} run{5} finished",
                moving, moving == 1 ? "" : "s", trails, trails == 1 ? "" : "s", CompletedRuns, CompletedRuns == 1 ? "" : "s");
            if (moving == 0) return line;
            double sum = 0.0;
            foreach (var progress in _movement.Moving) sum += progress.SpeedMetersPerSecond;
            int giving = _movement.GivingWayCount;
            if (giving > 0) line += string.Format(CultureInfo.InvariantCulture, " · {0} giving way", giving);
            return line + string.Format(CultureInfo.InvariantCulture, " · mean {0:0} km/h", 3.6 * sum / moving);
        }

        void Depart(GuestRoster roster, double now)
        {
            if (guestsPerTrail <= 0) return;
            foreach (var route in _routes.Values)
            {
                _onRoute.TryGetValue(route, out int count);
                if (count >= guestsPerTrail) continue;
                if (_lastDeparture.TryGetValue(route, out double last) && now - last < departureSpacingSeconds - 1e-9) continue;
                var guest = NextExpected(roster);
                if (guest == null) return;
                var turns = turnsEnabled ? GuestTurns.For(roster.Seed, guest.Id, guest.Skill, route.WidthMeters) : GuestTurns.None;
                var pace = speedByTerrain ? GuestPace.For(roster.Seed, guest.Id, guest.Skill) : null;
                Movement.Begin(guest.Id, route, pace != null ? pace.MinMetersPerSecond : speedMetersPerSecond, 0.0, turns, pace);
                roster.SetState(guest.Id, GuestState.Skiing);
                _onRoute[route] = count + 1;
                _lastDeparture[route] = now;
            }
        }

        Guest NextExpected(GuestRoster roster)
        {
            if (roster.CountIn(GuestState.Expected) == 0) return null;
            foreach (var guest in roster.Guests)
                if (guest.State == GuestState.Expected && !Movement.IsMoving(guest.Id)) return guest;
            return null;
        }

        void Leave(GuestRoute route)
        {
            if (_onRoute.TryGetValue(route, out int count)) _onRoute[route] = System.Math.Max(0, count - 1);
        }

        /// <summary>Routes for the trails built now; guests on removed trails go back to the expected pool.</summary>
        void SyncRoutes()
        {
            var trails = trailTool != null ? trailTool.BuiltTrails : null;
            if (trails != null && trails.Count == _routes.Count)
            {
                // Nothing built or removed since: nearly every time this is asked.
                bool same = true;
                for (int i = 0; i < trails.Count && same; i++) same = _routes.ContainsKey(trails[i]);
                if (same) return;
            }

            var current = new HashSet<BuiltTrail>();
            if (trails != null)
            {
                foreach (var trail in trails)
                {
                    current.Add(trail);
                    if (!_routes.ContainsKey(trail) && trail.Centerline != null && trail.Centerline.Count >= 2)
                        _routes[trail] = GuestRoute.FromTrail(trail, terrain != null ? terrain.Query : null);
                }
            }

            var gone = new List<BuiltTrail>();
            foreach (var trail in _routes.Keys)
                if (!current.Contains(trail)) gone.Add(trail);
            if (gone.Count == 0) return;

            var goneRoutes = new HashSet<GuestRoute>();
            var goneIds = new HashSet<int>();
            foreach (var trail in gone)
            {
                goneRoutes.Add(_routes[trail]);
                goneIds.Add(trail.Id);
                _routes.Remove(trail);
            }

            // Descents over a removed trail end too.
            foreach (var pair in _descents)
            {
                foreach (int id in goneIds)
                {
                    if (!pair.Value.Uses(id)) continue;
                    goneRoutes.Add(pair.Key);
                    break;
                }
            }

            // So do trips to a lift that ski a removed connector (Step 6.5a).
            foreach (var pair in _trips)
            {
                foreach (int id in goneIds)
                {
                    if (!pair.Value.Uses(id)) continue;
                    goneRoutes.Add(pair.Key);
                    break;
                }
            }

            var roster = guests != null ? guests.Roster : null;
            foreach (int id in Movement.StopWhere(goneRoutes.Contains))
            {
                var guest = roster?.Find(id);
                if (guest == null) continue;
                if (timedArrivals && LiftsCarryGuests) Recover(roster, guest, "a removed trail", LiftSeconds, "the trail it was on was removed");
                else roster.SetState(id, GuestState.Expected);
            }
            foreach (var route in goneRoutes)
            {
                _descents.Remove(route);
                _trips.Remove(route);
                _onRoute.Remove(route);
                _lastDeparture.Remove(route);
            }
        }
    }
}

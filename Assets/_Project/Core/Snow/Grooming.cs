using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Snow
{
    /// <summary>Stretches of a trail one snowcat grooms in a night, both ends included.</summary>
    [Serializable]
    public struct GroomingJob
    {
        public int TrailId, From, To;
    }

    /// <summary>One snowcat and its work of the night. Its id, kind and jobs are all there is to store; the way it takes follows from them.</summary>
    public sealed class Snowcat
    {
        internal Snowcat(int id, GroomerKind kind)
        {
            Id = id;
            Kind = kind;
        }

        public int Id { get; }
        public GroomerKind Kind { get; }
        public List<GroomingJob> Jobs { get; } = new List<GroomingJob>();
        internal SnowcatRoute Route;

        /// <summary>Hours at which it drives out and is back tonight; none when it stays in.</summary>
        public (double Out, double Back)? Shift => Route == null ? ((double, double)?)null : (Route.StartsAt, Route.EndsAt);
    }

    /// <summary>What the next night's grooming comes to as things are now.</summary>
    public readonly struct GroomingOutlook
    {
        public GroomingOutlook(IReadOnlyList<TrailSnow> trails, double squareMeters, IReadOnlyList<Snowcat> crew, long dollars, IReadOnlyList<TrailSnow> leftOver)
        {
            Trails = trails;
            SquareMeters = squareMeters;
            Crew = crew;
            Dollars = dollars;
            LeftOver = leftOver;
        }

        /// <summary>The trails that are due, the first in line first, and the ground they have.</summary>
        public IReadOnlyList<TrailSnow> Trails { get; }

        public double SquareMeters { get; }

        /// <summary>The snowcats that go out for them, and what their night costs.</summary>
        public IReadOnlyList<Snowcat> Crew { get; }

        public long Dollars { get; }

        /// <summary>Those the night is too short for, wholly or in part.</summary>
        public IReadOnlyList<TrailSnow> LeftOver { get; }
    }

    /// <summary>
    /// The snowcats and their nights (Step 10.7). In the evening the trails that are due are put in line by the player's priorities and by need, and
    /// handed to the snowcats as far as their night reaches; the cheapest ones that manage it go out. Each drives a real way: from the garage along the
    /// trails, up and down in passes. A stretch is groomed once the last pass has gone over it.
    /// </summary>
    public sealed class Grooming
    {
        readonly MountainSnow _snow;
        readonly List<Snowcat> _fleet = new List<Snowcat>();
        double _owedCents;
        int _owedNights;

        internal Grooming(GroomingSettings settings, MountainSnow snow)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _snow = snow;
            foreach (var kind in settings.FleetAtStart) Add(kind);
        }

        public GroomingSettings Settings { get; }
        public IReadOnlyList<Snowcat> Fleet => _fleet;

        /// <summary>What the whole fleet grooms in a night.</summary>
        public double SquareMetersPerNight => _fleet.Sum(cat => Settings.Of(cat.Kind).SquareMetersPerNight);

        /// <summary>Ground that was due last evening and for which no snowcat had time.</summary>
        public double LeftOverSquareMeters { get; private set; }

        /// <summary>Trails the fleet had no time for last evening.</summary>
        public IReadOnlyList<int> LeftOver => _leftOver;

        readonly List<int> _leftOver = new List<int>();
        ResortGraph _routedOn;

        // The fleet

        /// <summary>Buys a snowcat; false when the garage is full or the cash does not suffice.</summary>
        public bool Buy(GroomerKind kind, Funds funds)
        {
            var spec = Settings.Of(kind);
            int id = NextId;
            if (_fleet.Count >= Settings.MostSnowcats || !funds.TrySpend(spec.Dollars, NameOf(id, kind), LedgerCategory.Construction, SourceOf(id, kind), "snowcat:" + id.ToString(CultureInfo.InvariantCulture))) return false;
            _fleet.Add(new Snowcat(id, kind));
            return true;
        }

        /// <summary>A snowcat that is there already, unpaid: what a resort is taken over with.</summary>
        public Snowcat Add(GroomerKind kind, int id = 0)
        {
            var cat = new Snowcat(id > 0 ? id : NextId, kind);
            _fleet.Add(cat);
            return cat;
        }

        int NextId => _fleet.Count == 0 ? 1 : _fleet[_fleet.Count - 1].Id + 1;

        public string NameOf(int id, GroomerKind kind) => "Snowcat " + id.ToString(CultureInfo.InvariantCulture) + " (" + Settings.Of(kind).Name.ToLowerInvariant() + ")";

        static LedgerSource SourceOf(int id, GroomerKind kind) => new LedgerSource(LedgerSourceKind.Snowcat, id, "Snowcat " + id.ToString(CultureInfo.InvariantCulture));

        // The evening's plan

        /// <summary>
        /// How much better those who ski a trail would like it groomed, -1 to 1: what a snowcat can do about it, by the skill the trail is made for. Too
        /// little snow and slush it cannot help.
        /// </summary>
        public double Need(TrailSnow trail)
        {
            var skill = (GuestSkill)Math.Clamp((int)trail.Trail.Difficulty.Level, 0, 3);
            double sum = 0.0;
            for (int i = 0; i < trail.Segments.Count; i++)
            {
                if (trail[i].DepthCm < Settings.LeastSnowCm) continue;
                var condition = trail.ConditionOf(i, _snow.Settings);
                if (condition != SnowCondition.ThinCover && condition != SnowCondition.Slush) sum -= _snow.Settings.Liking[(int)skill, (int)condition] * trail.Segments[i].AreaSquareMeters;
            }

            return sum / trail.AreaSquareMeters;
        }

        /// <summary>How urgently a trail is due in a night, more than 0 when it is.</summary>
        double Due(TrailSnow trail, int night)
        {
            int since = night - trail.Care.GroomedNight, every = trail.Care.Grooming switch { GroomingPolicy.Daily => 1, GroomingPolicy.EverySecondDay => 2, GroomingPolicy.EveryThirdDay => 3, _ => 0 };
            if (every > 0) return since >= every ? 1.0 + Math.Min(since - every, 30) * 0.1 : 0.0;
            if (trail.Care.Grooming != GroomingPolicy.Automatic || !trail.IsOpen) return 0.0;
            double need = Need(trail);
            return need >= Settings.AutomaticFrom ? need : 0.0;
        }

        /// <summary>The trails that would be groomed on a night if it began now, the first in line first, and the ground they have.</summary>
        public List<(TrailSnow Trail, double SquareMeters)> LineFor(int night) =>
            _snow.Trails.Select(t => (Trail: t, Due: Due(t, night), Area: AreaOf(t))).Where(t => t.Due > 0.0 && t.Area > 0.0)
                .OrderBy(t => t.Trail.Care.Groomers).ThenByDescending(t => t.Due).ThenBy(t => t.Trail.Trail.Id).Select(t => (t.Trail, t.Area)).ToList();

        double AreaOf(TrailSnow trail)
        {
            double area = 0.0;
            for (int i = 0; i < trail.Segments.Count; i++) if (trail[i].DepthCm >= Settings.LeastSnowCm) area += trail.Segments[i].AreaSquareMeters;
            return area;
        }

        /// <summary>The cheapest snowcats that manage so much ground together, or all of them.</summary>
        public List<Snowcat> CrewFor(double squareMeters)
        {
            if (!(squareMeters > 0.0)) return new List<Snowcat>();
            List<Snowcat> best = null;
            double bestCost = 0.0;
            for (int set = 1; set < 1 << _fleet.Count; set++)
            {
                var crew = new List<Snowcat>();
                double area = 0.0, cost = 0.0;
                for (int i = 0; i < _fleet.Count; i++)
                {
                    if ((set >> i & 1) == 0) continue;
                    crew.Add(_fleet[i]);
                    area += Settings.Of(_fleet[i].Kind).SquareMetersPerNight;
                    cost += Settings.Of(_fleet[i].Kind).NightDollars;
                }

                if (area < squareMeters || best != null && cost >= bestCost) continue;
                best = crew;
                bestCost = cost;
            }

            return best ?? new List<Snowcat>(_fleet);
        }

        /// <summary>What a night would come to if it began now.</summary>
        internal GroomingOutlook Ahead(int night)
        {
            var line = LineFor(night);
            double area = line.Sum(t => t.SquareMeters), left;
            var crew = CrewFor(area);
            left = crew.Sum(cat => Settings.Of(cat.Kind).SquareMetersPerNight);
            var over = new List<TrailSnow>();
            foreach (var (trail, meters) in line) if ((left -= meters) < 0.0) over.Add(trail);
            return new GroomingOutlook(line.Select(t => t.Trail).ToList(), area, crew, crew.Sum(cat => Settings.Of(cat.Kind).NightDollars), over);
        }

        /// <summary>
        /// Hands out the work of a night, the first in line first; a snowcat that is full leaves the rest of a trail to the next. All but the last finish the
        /// stretch they are on, so that a crew that manages the ground together leaves nothing over.
        /// </summary>
        internal void Plan(int night, double startsAt, ResortGraph graph, TrailNetwork trails, MapPoint garage)
        {
            foreach (var cat in _fleet)
            {
                cat.Jobs.Clear();
                cat.Route = null;
            }

            foreach (var trail in _snow.Trails) Array.Clear(trail.Groomed, 0, trail.Groomed.Length);
            _leftOver.Clear();
            LeftOverSquareMeters = 0.0;
            var line = LineFor(night);
            var crew = CrewFor(line.Sum(t => t.SquareMeters));
            int at = 0;
            double left = crew.Count > 0 ? Settings.Of(crew[0].Kind).SquareMetersPerNight : 0.0;
            foreach (var (trail, _) in line)
            {
                int from = -1;
                bool all = true;
                void Close(int to)
                {
                    if (from >= 0) crew[at].Jobs.Add(new GroomingJob { TrailId = trail.Trail.Id, From = from, To = to });
                    from = -1;
                }

                for (int i = 0; i < trail.Segments.Count; i++)
                {
                    double area = trail.Segments[i].AreaSquareMeters;
                    if (trail[i].DepthCm < Settings.LeastSnowCm)
                    {
                        if (at < crew.Count) Close(i - 1);
                        continue;
                    }

                    while (at < crew.Count && (at + 1 < crew.Count ? left <= 0.0 : left < area))
                    {
                        Close(i - 1);
                        at++;
                        left = at < crew.Count ? Settings.Of(crew[at].Kind).SquareMetersPerNight : 0.0;
                    }

                    if (at >= crew.Count)
                    {
                        LeftOverSquareMeters += area;
                        all = false;
                        continue;
                    }

                    if (from < 0) from = i;
                    left -= area;
                }

                if (at < crew.Count) Close(trail.Segments.Count - 1);
                if (all) trail.Care.GroomedNight = night;
                else _leftOver.Add(trail.Trail.Id);
            }

            Route(startsAt, graph, trails, garage);
            foreach (var cat in _fleet)
            {
                if (cat.Route == null) continue;
                _owedCents += Settings.Of(cat.Kind).NightDollars * 100.0;
                _owedNights++;
            }
        }

        /// <summary>Works out the ways of the snowcats from their jobs: after the plan, and after a stored game is loaded in the night.</summary>
        internal void Route(double startsAt, ResortGraph graph, TrailNetwork trails, MapPoint garage)
        {
            _routedOn = graph;
            var ways = new SnowcatWays(graph, trails);
            for (int i = 0; i < _fleet.Count; i++)
            {
                var cat = _fleet[i];
                cat.Route = cat.Jobs.Count == 0 ? null : SnowcatRoute.Of(cat, Settings, _snow, ways, Parking(garage, i), startsAt);
            }
        }

        /// <summary>Something was built or taken down while the snowcats are out: they go on by the ways there are now, as they would in a game that is loaded.</summary>
        internal void KeepToTheWays(double hours, Func<ResortGraph> graph, TrailNetwork trails, MapPoint garage)
        {
            var way = _fleet.Find(cat => cat.Route != null)?.Route;
            if (way == null || !_fleet.Exists(cat => cat.Route != null && cat.Route.EndsAt > hours)) return;
            var now = graph();
            if (!ReferenceEquals(now, _routedOn)) Route(way.StartsAt, now, trails, garage);
        }

        /// <summary>Where the n-th snowcat stands: in a row to the south of the garage's corner.</summary>
        static MapPoint Parking(MapPoint garage, int index) => new MapPoint(garage.East, garage.North - 7.0 * index);

        /// <summary>An hour of the night is over: every stretch the last pass has gone over by then is groomed.</summary>
        internal void Work(double until, NightLog night)
        {
            foreach (var cat in _fleet)
            {
                if (cat.Route == null) continue;
                foreach (var (trailId, segment, at) in cat.Route.Done)
                {
                    if (at > until) break;
                    var trail = _snow.Of(trailId);
                    if (trail == null || segment >= trail.Segments.Count || trail.Groomed[segment]) continue;
                    trail.Groomed[segment] = true;
                    if (trail[segment].DepthCm < Settings.LeastSnowCm) continue;
                    trail.Packs[segment].Groom(_snow.Settings);
                    trail.GroomedAt[segment] = at;
                    if (night != null && !night.Groomed.Contains(trailId)) night.Groomed.Add(trailId);
                }
            }
        }

        /// <summary>How much of a stretch has been done tonight, 0–1.</summary>
        internal double ShareDone(TrailSnow trail, int segment, double hours)
        {
            if (trail.Groomed[segment]) return 1.0;
            foreach (var cat in _fleet)
                if (cat.Route != null && cat.Route.ShareOf(trail.Trail.Id, segment, hours) is double share && share > 0.0) return Math.Min(share, 0.99);
            return 0.0;
        }

        /// <summary>The fleet as it is seen at an hour.</summary>
        internal List<GroomerView> Look(double hours, MapPoint garage)
        {
            var list = new List<GroomerView>();
            for (int i = 0; i < _fleet.Count; i++)
                list.Add(_fleet[i].Route == null || hours < _fleet[i].Route.StartsAt || hours >= _fleet[i].Route.EndsAt
                    ? new GroomerView(_fleet[i].Id, _fleet[i].Kind, GroomerActivity.Parked, Parking(garage, i), 90.0, 0, _fleet[i].Route != null && hours >= _fleet[i].Route.EndsAt ? 1.0 : 0.0)
                    : _fleet[i].Route.At(hours));
            return list;
        }

        /// <summary>Pays for the nights since the last time: every snowcat that went out, whatever the trail.</summary>
        internal void Pay(Funds funds, double seconds)
        {
            long dollars = (long)Math.Round(_owedCents / 100.0);
            if (dollars <= 0 || !funds.Charge(LedgerCategory.Grooming, dollars, LedgerSource.Resort, "Grooming overnight: " + _owedNights.ToString(CultureInfo.InvariantCulture) + (_owedNights == 1 ? " snowcat" : " snowcats") + " with fuel, driver and service", funds.Ledger.Today("grooming"), seconds)) return;
            _owedCents = 0.0;
            _owedNights = 0;
        }

        /// <summary>Owed for nights not paid yet, cents.</summary>
        public double OwedCents => _owedCents;

        internal (double Cents, int Nights) Owed => (_owedCents, _owedNights);

        /// <summary>The fleet, its jobs and what is owed; the ways are worked out afterwards (<see cref="Route"/>).</summary>
        internal void Restore(MountainState state)
        {
            _fleet.Clear();
            foreach (var cat in state.Fleet) Add(cat.Kind, cat.Id).Jobs.AddRange(cat.Jobs);
            _leftOver.Clear();
            _leftOver.AddRange(state.LeftOver);
            (LeftOverSquareMeters, _owedCents, _owedNights) = (state.LeftOverSquareMeters, state.GroomingOwedCents, state.GroomingOwedNights);
        }

        internal void StartSeason()
        {
            foreach (var cat in _fleet)
            {
                cat.Jobs.Clear();
                cat.Route = null;
            }

            foreach (var trail in _snow.Trails)
            {
                Array.Clear(trail.Groomed, 0, trail.Groomed.Length);
                trail.Care.GroomedNight = -1000;
            }

            _leftOver.Clear();
            LeftOverSquareMeters = _owedCents = 0.0;
            _owedNights = 0;
        }
    }
}

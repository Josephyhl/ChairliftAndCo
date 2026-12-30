using System;
using System.Collections.Generic;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Sky;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;

namespace ChairliftCo.Core.Snow
{
    /// <summary>The weather of the date <paramref name="daysBefore"/> days before operating day <paramref name="day"/>.</summary>
    public delegate DayWeather WeatherOfDay(int day, int daysBefore = 0);

    /// <summary>
    /// The mountain through day and night (M10): it knows the time, takes the snow from hour to hour and is what the art looks at. Time is counted in
    /// hours since the midnight before operating day 1, 24 to an operating day. Work is done at every full hour and only there, so it comes to the
    /// same whether the hours pass at real time, at 100× or in one leap (<see cref="RunTo"/>). An hour's work: the weather, then the snow guns, then the snowcats.
    /// </summary>
    public sealed partial class MountainOperations : IMountainConditions
    {
        readonly Funds _funds;
        readonly TrailNetwork _trails;
        readonly Func<ResortGraph> _graph;
        readonly MapPoint _garage;
        readonly TerrainQuery _terrain;
        readonly SeasonCalendar _calendar;
        readonly WeatherOfDay _weather;
        int _worked;
        SnowSegmentView[] _view = Array.Empty<SnowSegmentView>();
        readonly List<SnowmakerView> _guns = new List<SnowmakerView>();
        readonly ReservoirView[] _reservoirs;
        readonly HashSet<int> _open = new HashSet<int>();
        int _openVersion;
        (int, bool, int) _gunsSeen = (-1, false, 0);

        /// <param name="funds">What the work on the snow is paid from; its settings have every rule and price.</param>
        /// <param name="graph">How the trails hang together now.</param>
        /// <param name="garage">The corner of the yard the snowcats park in.</param>
        /// <param name="baseMeters">The height of the base, for which the weather is told.</param>
        /// <param name="opensAtHour">The time of day at which an operating day begins.</param>
        /// <param name="reservoirAt">Where the reservoir lies; without a place there is water, but nothing to see of it.</param>
        public MountainOperations(Funds funds, TrailNetwork trails, Func<ResortGraph> graph, MapPoint garage, TerrainQuery terrain, double baseMeters, SeasonCalendar calendar, WeatherOfDay weather, double opensAtHour = 9.0, MapPoint? reservoirAt = null)
        {
            _funds = funds ?? throw new ArgumentNullException(nameof(funds));
            _trails = trails ?? throw new ArgumentNullException(nameof(trails));
            _graph = graph ?? throw new ArgumentNullException(nameof(graph));
            _garage = garage;
            _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            _calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
            _weather = weather ?? throw new ArgumentNullException(nameof(weather));
            OpensAtHour = opensAtHour;
            Snow = new MountainSnow(funds.Settings.Snow, terrain, baseMeters, funds.Settings.Snowmaking.AtFirst);
            Snowmaking = new Snowmaking(funds.Settings.Snowmaking, Snow);
            Grooming = new Grooming(funds.Settings.Grooming, Snow);
            _trails.Changed += Follow;
            _reservoirs = new ReservoirView[reservoirAt.HasValue ? 1 : 0];
            if (!(reservoirAt is MapPoint at)) return;
            var ground = terrain.SlopeAt(at, StarterSites.ReservoirRadiusMeters);
            _reservoirs[0] = new ReservoirView(1, 1, at, ground.HasAspect ? (ground.AspectDegrees + 180.0) % 360.0 : 0.0, 1.0);
        }

        public MountainSnow Snow { get; }
        public Snowmaking Snowmaking { get; }
        public Grooming Grooming { get; }
        public double OpensAtHour { get; }

        /// <summary>Whether guests are on the mountain: from the opening of an operating day to its accounts. A day the resort stays shut is like a night.</summary>
        public bool GuestsHere { get; set; }

        /// <summary>What has been done to the snow since the last evening.</summary>
        public NightLog Night { get; private set; } = new NightLog();

        /// <summary>Now, in hours since the midnight before operating day 1.</summary>
        public double Hours { get; private set; }

        /// <summary>The operating day whose date it is now: the night after midnight belongs to the next one.</summary>
        public int Day => DayAt(Hours);

        static int DayAt(double hours) => (int)Math.Floor(hours / 24.0) + 1;

        /// <summary>The hour at which operating day <paramref name="day"/> opens.</summary>
        public double OpeningOf(int day) => (day - 1) * 24.0 + OpensAtHour;

        /// <summary>
        /// A winter begins with the morning of <paramref name="firstDay"/>. The snow of the last one is gone; what lies there now is what the weather
        /// of the weeks before has left, much or nothing. Nobody has worked on it yet.
        /// </summary>
        public void StartSeason(int firstDay)
        {
            Snow.Follow(_trails.Trails);
            Snow.Clear();
            int opens = (int)Math.Floor(OpensAtHour);
            for (int before = WeatherSequence.DaysBefore; before >= 0; before--)
                for (int hour = 0; hour < (before > 0 ? 24 : opens); hour++) Snow.Step(AirOf(_weather(firstDay, before), _calendar.DateOf(firstDay).AddDays(-before), hour));
            Snowmaking.StartSeason();
            Grooming.StartSeason();
            Assess();
            Night = new NightLog();
            Hours = OpeningOf(firstDay);
            _worked = (firstDay - 1) * 24 + opens;
        }

        /// <summary>Lets time pass up to <paramref name="hours"/>: the work of every full hour on the way is done. Earlier times are ignored.</summary>
        public void RunTo(double hours)
        {
            if (!(hours > Hours)) return;
            while (_worked + 1 <= hours + 1e-9)
            {
                Hours = _worked + 1;
                Work(_worked);
                _worked++;
            }

            Hours = hours;
        }

        /// <summary>The work of the hour that begins at <paramref name="hour"/>.</summary>
        void Work(int hour)
        {
            int day = DayAt(hour);
            var weather = _weather(day);
            if (hour % 24 == Snowmaking.EveningHour) Night = new NightLog();
            var air = AirOf(weather, _calendar.DateOf(day), hour % 24);
            Snow.Step(air);
            Night.SnowfallCm += air.SnowCm;
            Snowmaking.Work(hour, weather.MinC, weather.MaxC, IsSkied, CashCents, Night);
            Grooming.KeepToTheWays(hour, _graph, _trails, _garage);
            Grooming.Work(hour + 1, Night);
            if ((hour + 1) % 24 == Grooming.Settings.StartsAtHour)
            {
                double owed = Grooming.OwedCents;
                Grooming.Plan(day, hour + 1, _graph(), _trails, _garage);
                Night.GroomingCents += Grooming.OwedCents - owed;
            }

            Assess();
            Snow.Touch();
        }

        /// <summary>Looks at which trails have enough snow. It is done every hour by itself; between two looks a trail stays as it is.</summary>
        public void Assess()
        {
            foreach (var trail in Snow.Trails)
            {
                bool enough = trail.ThinnestCm >= LeastToOpenCm(trail);
                if (enough == trail.HasSnowToOpen) continue;
                trail.HasSnowToOpen = enough;
                Night.Turned(trail.Trail.Id, enough);
            }
        }

        /// <summary>The depth a trail needs at its thinnest to be open: a little more to open again while guests are here.</summary>
        public double LeastToOpenCm(TrailSnow trail) => trail.Need.MinimumCm + (GuestsHere && !trail.HasSnowToOpen ? Snow.Settings.ReopensAboveCm : 0.0);

        /// <summary>Whether guests may ski a trail (Step 10.9): it has enough snow and the player does not keep it closed.</summary>
        public bool IsOpen(int trailId) => Snow.Of(trailId)?.IsOpen ?? true;

        /// <summary>Goes up whenever a trail has opened or closed, so that routes are looked for again only then.</summary>
        public int OpenVersion
        {
            get
            {
                int open = 0;
                bool same = true;
                foreach (var trail in Snow.Trails)
                {
                    if (!trail.IsOpen) continue;
                    open++;
                    same &= _open.Contains(trail.Trail.Id);
                }

                if (same && open == _open.Count) return _openVersion;
                _open.Clear();
                foreach (var trail in Snow.Trails) if (trail.IsOpen) _open.Add(trail.Trail.Id);
                return ++_openVersion;
            }
        }

        /// <summary>Whether guests ski a trail now: its snow guns wait until the lifts have closed.</summary>
        bool IsSkied(TrailSnow trail) => GuestsHere && IsSkied(trail, _worked);

        /// <summary>The same for any hour of a day the resort opens.</summary>
        bool IsSkied(TrailSnow trail, int hour) => hour % 24 >= (int)OpensAtHour && hour % 24 < Snowmaking.EveningHour && trail.IsOpen;

        /// <summary>Whether guests are to be expected on an operating day, for looking ahead: on others the snow guns need not wait for the evening.</summary>
        public Func<int, bool> Opens { get; set; } = _ => true;

        /// <summary>What the snow guns will do in the next 24 hours if the days are as <paramref name="expected"/> (by operating day, at the base).</summary>
        public SnowmakingEstimate SnowmakingAhead(Func<int, (double MinC, double MaxC)> expected, IDictionary<int, SnowBill> byTrail = null) =>
            Snowmaking.Estimate(_worked, 24, hour => expected(DayAt(hour)), (trail, hour) => IsSkied(trail, hour) && Opens(DayAt(hour)), CashCents, byTrail);

        /// <summary>What the snowcats will do the next time they go out, as things are now.</summary>
        public GroomingOutlook GroomingAhead() => Grooming.Ahead(DayAt(Hours + 24 - Grooming.Settings.StartsAtHour));

        /// <summary>Cash that is not owed for snow already made; infinite in the sandbox.</summary>
        double CashCents
        {
            get
            {
                if (_funds.Unlimited) return double.PositiveInfinity;
                double owed = 0.0;
                foreach (var bill in Snowmaking.Bills.Values) owed += bill.Cents(Snowmaking.Settings);
                return _funds.BalanceCents - owed;
            }
        }

        /// <summary>Pays for the work since the last time: in the morning for the night, at closing for the day.</summary>
        /// <param name="seconds">Service time of the entries.</param>
        public void Pay(string part, double seconds)
        {
            Snowmaking.Pay(_funds, part, seconds);
            Grooming.Pay(_funds, seconds);
        }

        /// <summary>The weather of an hour of a day at the height of the base: snow and rain fall evenly through the day.</summary>
        static HourAir AirOf(DayWeather weather, DateTime date, int hour)
        {
            double middle = hour + 0.5, sun = Math.Max(0.0, Math.Sin(Daylight.On(date).SunElevationDegrees(middle) * Math.PI / 180.0));
            return new HourAir(weather.TemperatureAt(middle), weather.SnowCm / 24.0, weather.RainMm / 24.0, sun * (1.0 - 0.75 * weather.Cloud));
        }

        void Follow(TrailNetwork trails)
        {
            Snow.Follow(trails.Trails);
            Assess();
        }

        /// <summary>Lets go of the trails; a resort that is taken down does not listen any more.</summary>
        public void Dispose() => _trails.Changed -= Follow;

        // What the art sees (D109).

        public int SnowVersion => Snow.Version;
        public DateTime Date => _calendar.DateOf(Day);
        public double HourOfDay => Hours % 24.0;
        public Daylight Daylight => Daylight.On(Date);
        public DayWeather Weather => _weather(Day);

        public IReadOnlyList<SnowSegmentView> SegmentsOf(int trailId)
        {
            var trail = Snow.Of(trailId);
            if (trail == null) return Array.Empty<SnowSegmentView>();
            if (_view.Length != trail.Segments.Count) _view = new SnowSegmentView[trail.Segments.Count];
            for (int i = 0; i < _view.Length; i++)
            {
                var segment = trail.Segments[i];
                var pack = trail[i];
                _view[i] = new SnowSegmentView(trailId, i, segment.FromMeters, segment.ToMeters, trail.ConditionOf(i, Snow.Settings), pack.NaturalCm, pack.MadeCm, pack.Bumps, Grooming.ShareDone(trail, i, Hours), trail.Care.Guns[i] > 0);
            }

            return _view;
        }

        public double NaturalDepthCm(MapPoint point) => Snow.Ground(point).DepthCm;
        public double NaturalCover(MapPoint point) => Snow.NaturalCover(point);

        HourAir AirAt(double elevationMeters) =>
            new HourAir(Weather.TemperatureAt(HourOfDay), Weather.SnowCm / 24.0, Weather.RainMm / 24.0).Higher(elevationMeters - Snow.BaseMeters, Snow.Settings);

        public double TemperatureAt(double elevationMeters) => AirAt(elevationMeters).TemperatureC;
        public double SnowfallCmPerHour(double elevationMeters) => AirAt(elevationMeters).SnowCm;
        public double RainMmPerHour(double elevationMeters) => AirAt(elevationMeters).RainMm;
        /// <summary>A gun for each stretch that has one, on the left and the right edge of the trail in turn.</summary>
        public IReadOnlyList<SnowmakerView> Snowmakers
        {
            get
            {
                var now = (Snow.Version, GuestsHere, OpenVersion);
                if (now == _gunsSeen) return _guns;
                _gunsSeen = now;
                _guns.Clear();
                foreach (var trail in Snow.Trails)
                    for (int i = 0; i < trail.Segments.Count; i++)
                    {
                        if (trail.Care.Guns[i] == 0) continue;
                        double middle = 0.5 * (trail.Segments[i].FromMeters + trail.Segments[i].ToMeters), side = i % 2 == 0 ? 1.0 : -1.0, off = 0.5 * trail.Trail.WidthMeters + 1.5;
                        MapPoint a = ResortGraph.PointAlong(trail.Trail.Centerline, middle - 5.0), b = ResortGraph.PointAlong(trail.Trail.Centerline, middle + 5.0), at = trail.Segments[i].Middle;
                        double length = Math.Max(1e-6, ResortGraph.Distance(a, b)), east = side * (b.North - a.North) / length, north = -side * (b.East - a.East) / length;
                        _guns.Add(new SnowmakerView(trail.Trail.Id * 1000 + i, trail.Trail.Id, i, trail.Care.Guns[i], new MapPoint(at.East + off * east, at.North + off * north),
                            (Math.Atan2(-east, -north) * 180.0 / Math.PI + 360.0) % 360.0, IsSkied(trail) ? 0.0 : trail.Making[i]));
                    }

                return _guns;
            }
        }

        public IReadOnlyList<GroomerView> Groomers
        {
            get
            {
                Grooming.KeepToTheWays(Hours, _graph, _trails, _garage);
                return Grooming.Look(Hours, _garage);
            }
        }

        public IReadOnlyList<ReservoirView> Reservoirs
        {
            get
            {
                for (int i = 0; i < _reservoirs.Length; i++)
                    _reservoirs[i] = new ReservoirView(_reservoirs[i].Id, Snowmaking.ReservoirLevel + 1, _reservoirs[i].Position, _reservoirs[i].FacingDegrees, Snowmaking.WaterCubicMeters / Snowmaking.Size.CubicMeters);
                return _reservoirs;
            }
        }
    }
}

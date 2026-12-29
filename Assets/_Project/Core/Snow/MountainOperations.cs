using System;
using System.Collections.Generic;
using ChairliftCo.Core.Economy;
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
    /// same whether the hours pass at real time, at 100× or in one leap (<see cref="RunTo"/>).
    /// </summary>
    public sealed class MountainOperations : IMountainConditions
    {
        readonly EconomySettings _economy;
        readonly TrailNetwork _trails;
        readonly TerrainQuery _terrain;
        readonly SeasonCalendar _calendar;
        readonly WeatherOfDay _weather;
        int _worked;
        SnowSegmentView[] _view = Array.Empty<SnowSegmentView>();

        /// <param name="baseMeters">The height of the base, for which the weather is told.</param>
        /// <param name="opensAtHour">The time of day at which an operating day begins.</param>
        public MountainOperations(EconomySettings economy, TrailNetwork trails, TerrainQuery terrain, double baseMeters, SeasonCalendar calendar, WeatherOfDay weather, double opensAtHour = 9.0)
        {
            _economy = economy ?? throw new ArgumentNullException(nameof(economy));
            _trails = trails ?? throw new ArgumentNullException(nameof(trails));
            _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            _calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
            _weather = weather ?? throw new ArgumentNullException(nameof(weather));
            OpensAtHour = opensAtHour;
            Snow = new MountainSnow(economy.Snow, terrain, baseMeters);
            _trails.Changed += Follow;
        }

        public MountainSnow Snow { get; }
        public double OpensAtHour { get; }

        /// <summary>Now, in hours since the midnight before operating day 1.</summary>
        public double Hours { get; private set; }

        /// <summary>The operating day whose date it is now: the night after midnight belongs to the next one.</summary>
        public int Day => DayAt(Hours);

        static int DayAt(double hours) => (int)Math.Floor(hours / 24.0) + 1;

        /// <summary>The hour at which operating day <paramref name="day"/> opens.</summary>
        public double OpeningOf(int day) => (day - 1) * 24.0 + OpensAtHour;

        /// <summary>
        /// A winter begins with the morning of <paramref name="firstDay"/>. The snow of the last one is gone; what lies there now is what the weather
        /// of the weeks before has left, much or nothing.
        /// </summary>
        public void StartSeason(int firstDay)
        {
            Snow.Follow(_trails.Trails);
            Snow.Clear();
            for (int before = WeatherSequence.DaysBefore; before > 0; before--)
                for (int hour = 0; hour < 24; hour++) Snow.Step(AirOf(_weather(firstDay, before), _calendar.DateOf(firstDay).AddDays(-before), hour));
            Hours = _worked = (firstDay - 1) * 24;
            RunTo(OpeningOf(firstDay));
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
            Snow.Step(AirOf(_weather(day), _calendar.DateOf(day), hour % 24));
        }

        /// <summary>The weather of an hour of a day at the height of the base: snow and rain fall evenly through the day.</summary>
        static HourAir AirOf(DayWeather weather, DateTime date, int hour)
        {
            double middle = hour + 0.5, sun = Math.Max(0.0, Math.Sin(Daylight.On(date).SunElevationDegrees(middle) * Math.PI / 180.0));
            return new HourAir(weather.TemperatureAt(middle), weather.SnowCm / 24.0, weather.RainMm / 24.0, sun * (1.0 - 0.75 * weather.Cloud));
        }

        void Follow(TrailNetwork trails) => Snow.Follow(trails.Trails);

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
                _view[i] = new SnowSegmentView(trailId, i, segment.FromMeters, segment.ToMeters, trail.ConditionOf(i, Snow.Settings), pack.NaturalCm, pack.MadeCm, pack.Bumps, 0.0, false);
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
        public IReadOnlyList<SnowmakerView> Snowmakers => Array.Empty<SnowmakerView>();
        public IReadOnlyList<GroomerView> Groomers => Array.Empty<GroomerView>();
    }
}

using System;
using System.Collections.Generic;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Sky;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;

namespace ChairliftCo.Runtime.Showcase
{
    /// <summary>
    /// The mountain behind the main menu as the winter's stage sees it (12B.2): deep snow, groomed everywhere, with the hour and the weather
    /// of the picture that shows. Nothing is simulated; the snow never changes, so it is worked out once for each trail.
    /// </summary>
    public sealed class ShowcaseMountain : IMountainConditions
    {
        const double SegmentMeters = 50.0, DepthCm = 70.0;

        readonly TrailNetwork _trails;
        readonly Dictionary<int, SnowSegmentView[]> _segments = new Dictionary<int, SnowSegmentView[]>();

        public ShowcaseMountain(TrailNetwork trails) => _trails = trails ?? throw new ArgumentNullException(nameof(trails));

        /// <summary>In the holidays, when the sun is low and the light at its best.</summary>
        public DateTime Date { get; } = new DateTime(2026, 12, 27);

        public double HourOfDay { get; set; } = 10.0;
        public DayWeather Weather { get; set; } = new DayWeather(-12, -4, cloud: 0.25);
        public int SnowVersion => _trails.Count;
        public Daylight Daylight => Daylight.On(Date);

        public IReadOnlyList<SnowSegmentView> SegmentsOf(int trailId)
        {
            if (_segments.TryGetValue(trailId, out var known)) return known;
            var trail = _trails.Find(trailId);
            if (trail == null) return Array.Empty<SnowSegmentView>();
            double length = ResortGraph.Length(trail.Centerline);
            var segments = new SnowSegmentView[Math.Max(1, (int)Math.Round(length / SegmentMeters))];
            for (int i = 0; i < segments.Length; i++)
                segments[i] = new SnowSegmentView(trailId, i, length * i / segments.Length, length * (i + 1) / segments.Length, SnowCondition.Groomed, DepthCm, 0.0, 0.0, 0.0, false);
            return _segments[trailId] = segments;
        }

        public double NaturalDepthCm(MapPoint point) => DepthCm;
        public double NaturalCover(MapPoint point) => 1.0;
        public double TemperatureAt(double elevationMeters) => Weather.TemperatureAt(HourOfDay);
        public double SnowfallCmPerHour(double elevationMeters) => Weather.SnowCm / 24.0;
        public double RainMmPerHour(double elevationMeters) => 0.0;
        public IReadOnlyList<SnowmakerView> Snowmakers => Array.Empty<SnowmakerView>();
        public IReadOnlyList<GroomerView> Groomers => Array.Empty<GroomerView>();
        public IReadOnlyList<ReservoirView> Reservoirs => Array.Empty<ReservoirView>();
    }
}

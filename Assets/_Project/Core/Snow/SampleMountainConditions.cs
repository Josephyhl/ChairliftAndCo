using System;
using System.Collections.Generic;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Sky;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;

namespace ChairliftCo.Core.Snow
{
    /// <summary>
    /// A made-up mountain behind <see cref="IMountainConditions"/>, for art to be built and looked at without the simulation: every condition
    /// in turn along each trail, snow guns beside the first trail and one snowcat going up and down it at night. Everything can be set.
    /// </summary>
    public sealed class SampleMountainConditions : IMountainConditions
    {
        const double SegmentMeters = 50.0, NightFrom = 18.0, NightHours = 8.0;

        readonly TrailNetwork _trails;
        readonly Func<MapPoint, double> _heightAt;
        readonly double _snowLineMeters;

        /// <param name="heightAt">Height of the ground above sea level.</param>
        /// <param name="snowLineMeters">Below it natural snow thins out over 150 m of height.</param>
        public SampleMountainConditions(TrailNetwork trails, Func<MapPoint, double> heightAt, double snowLineMeters = 420.0)
        {
            _trails = trails ?? throw new ArgumentNullException(nameof(trails));
            _heightAt = heightAt ?? throw new ArgumentNullException(nameof(heightAt));
            _snowLineMeters = snowLineMeters;
        }

        public DateTime Date { get; set; } = new DateTime(2026, 12, 12);
        public double HourOfDay { get; set; } = 10.0;
        public DayWeather Weather { get; set; } = new DayWeather(-12, -4, snowCm: 6, cloud: 0.6);

        /// <summary>One condition everywhere; null shows them all.</summary>
        public SnowCondition? Everywhere { get; set; }

        /// <summary>How much snow there is against the sample's usual.</summary>
        public double Depth { get; set; } = 1.0;

        public int SnowVersion => (_trails.Count * 8 + (Everywhere.HasValue ? (int)Everywhere.Value : 7)) * 1024 + (int)(100.0 * Depth) + (NightShare >= 1.0 ? 0 : 1 + (int)(24.0 * NightShare));
        public Daylight Daylight => Daylight.On(Date);

        /// <summary>How much of the night's work is done; everything until the next evening.</summary>
        double NightShare => HourOfDay >= NightFrom || HourOfDay < NightFrom + NightHours - 24.0 ? ((HourOfDay - NightFrom + 24.0) % 24.0) / NightHours : 1.0;

        public IReadOnlyList<SnowSegmentView> SegmentsOf(int trailId)
        {
            var trail = _trails.Find(trailId);
            if (trail == null) return Array.Empty<SnowSegmentView>();
            double length = LengthOf(trail);
            var segments = new SnowSegmentView[Math.Max(1, (int)Math.Round(length / SegmentMeters))];
            bool first = trail == First;
            for (int i = 0; i < segments.Length; i++)
            {
                double from = length * i / segments.Length, to = length * (i + 1) / segments.Length;
                var condition = Everywhere ?? (SnowCondition)((i + trailId) % 7);
                double natural = NaturalDepthCm(ResortGraph.PointAlong(trail.Centerline, 0.5 * (from + to)));
                segments[i] = new SnowSegmentView(trailId, i, from, to, condition, condition == SnowCondition.ThinCover ? 4.0 * Depth : natural, first ? 20.0 * Depth : 0.0,
                    condition == SnowCondition.Moguls ? 1.0 : 0.0, first ? Math.Clamp(NightShare * segments.Length - i, 0.0, 1.0) : 0.0, first);
            }

            return segments;
        }

        public double NaturalDepthCm(MapPoint point) => 40.0 * Depth * Math.Clamp((_heightAt(point) - _snowLineMeters) / 150.0 + 1.0, 0.0, 1.5);
        public double NaturalCover(MapPoint point) => Math.Clamp(NaturalDepthCm(point) / 12.0, 0.0, 1.0);
        public double TemperatureAt(double elevationMeters) => Weather.TemperatureAt(HourOfDay) - 0.0065 * (elevationMeters - 320.0);
        public double SnowfallCmPerHour(double elevationMeters) => Weather.SnowCm / 24.0;
        public double RainMmPerHour(double elevationMeters) => Weather.RainMm / 24.0;

        public IReadOnlyList<SnowmakerView> Snowmakers
        {
            get
            {
                var guns = new List<SnowmakerView>();
                if (First is not BuiltTrail trail) return guns;
                bool night = NightShare < 1.0;
                foreach (var s in SegmentsOf(trail.Id))
                {
                    var (at, heading) = On(trail, 0.5 * (s.FromMeters + s.ToMeters));
                    double right = (heading + 90.0) * Math.PI / 180.0, half = 0.5 * trail.WidthMeters;
                    guns.Add(new SnowmakerView(trail.Id * 1000 + s.Index, trail.Id, s.Index, 1 + s.Index % 3, new MapPoint(at.East + half * Math.Sin(right), at.North + half * Math.Cos(right)),
                        (heading + 270.0) % 360.0, night && s.Index % 4 != 3 ? 1.0 : 0.0));
                }

                return guns;
            }
        }

        public IReadOnlyList<GroomerView> Groomers
        {
            get
            {
                if (First is not BuiltTrail trail) return Array.Empty<GroomerView>();
                double done = Math.Clamp(NightShare, 0.0, 1.0);
                var (at, heading) = On(trail, LengthOf(trail) * done);
                return new[] { new GroomerView(1, GroomerKind.Used, done < 1.0 ? GroomerActivity.Grooming : GroomerActivity.Parked, at, heading, done < 1.0 ? trail.Id : 0, done) };
            }
        }

        public IReadOnlyList<ReservoirView> Reservoirs => Array.Empty<ReservoirView>();

        BuiltTrail First => _trails.Count > 0 ? _trails.Trails[0] : null;

        static double LengthOf(BuiltTrail trail) => ResortGraph.Length(trail.Centerline);

        static (MapPoint At, double Heading) On(BuiltTrail trail, double meters)
        {
            var a = ResortGraph.PointAlong(trail.Centerline, Math.Max(0.0, meters - 1.0));
            var b = ResortGraph.PointAlong(trail.Centerline, meters + 1.0);
            return (ResortGraph.PointAlong(trail.Centerline, meters), (Math.Atan2(b.East - a.East, b.North - a.North) * 180.0 / Math.PI + 360.0) % 360.0);
        }
    }
}

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Sky;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;
using UnityEngine;

namespace ChairliftCo.Runtime.Winter.Preview
{
    /// <summary>
    /// Made-up mountains to look at the art with (M10 art, 10.10), beside <see cref="SampleMountainConditions"/>: whole situations of a
    /// season instead of every condition at once. Always the same for the same resort, hour and scenario. Editor only; no player has it.
    /// </summary>
    public sealed class WinterScenario : IMountainConditions
    {
        /// <summary>The look of one segment.</summary>
        public delegate (SnowCondition Condition, double Natural, double Made) Look(BuiltTrail trail, int index, int count, double height);

        readonly TrailNetwork _trails;
        readonly Func<MapPoint, double> _heightAt;
        readonly Dictionary<int, SnowSegmentView[]> _segments = new Dictionary<int, SnowSegmentView[]>();
        readonly List<SnowmakerView> _guns = new List<SnowmakerView>();
        readonly List<GroomerView> _groomers = new List<GroomerView>();
        int _touched, _bakedVersion = -1, _bakedGuns = -1;
        double _groomersAt = -1.0;

        public WinterScenario(string name, TrailNetwork trails, Func<MapPoint, double> heightAt)
        {
            Name = name;
            _trails = trails;
            _heightAt = heightAt;
        }

        public string Name { get; }
        public DateTime Date { get; set; } = new DateTime(2027, 1, 14);
        public double HourOfDay { get; set; } = 10.5;
        public DayWeather Weather { get; set; } = new DayWeather(-14, -6, cloud: 0.15);

        /// <summary>Below this height there is no natural snow; it reaches its full depth <see cref="Band"/> meters higher.</summary>
        public double SnowLine { get; set; } = 100.0;

        public double Band { get; set; } = 140.0;
        public double FullDepthCm { get; set; } = 110.0;

        /// <summary>What the trails look like; groomed and deep unless set.</summary>
        public Look Trail { get; set; } = (_, __, ___, ____) => (SnowCondition.Groomed, 60.0, 30.0);

        /// <summary>Trails with snowmaking, by their place in the network; null for none.</summary>
        public int[] GunTrails { get; set; }

        /// <summary>Whether those guns run.</summary>
        public bool GunsRunning { get; set; }

        /// <summary>Trails groomed this night, one snowcat each; null for none.</summary>
        public int[] GroomedTrails { get; set; }

        const double NightFrom = 20.0, NightHours = 6.0;

        double Night => GroomedTrails == null ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((HourOfDay - NightFrom + 24.0) % 24.0) / NightHours));

        public int SnowVersion => 1000 * _touched + _trails.Count * 100000 + (int)(24.0 * Night);

        /// <summary>Says that something about the snow was set anew.</summary>
        public void Touch() => _touched++;

        public IReadOnlyList<ReservoirView> Reservoirs { get; set; } = Array.Empty<ReservoirView>();
        public Daylight Daylight => Daylight.On(Date);
        public double TemperatureAt(double elevationMeters) => Weather.TemperatureAt(HourOfDay) - 0.0065 * (elevationMeters - 320.0);
        public double SnowfallCmPerHour(double elevationMeters) => Weather.SnowCm / 24.0;
        public double RainMmPerHour(double elevationMeters) => Weather.RainMm / 24.0;

        public double NaturalDepthCm(MapPoint point)
        {
            // Snow lies deeper in some places than in others: a slow swell of ±20 m on the line.
            double swell = 20.0 * Math.Sin(point.East / 173.0 + 1.3) * Math.Sin(point.North / 141.0 + 0.4) + 9.0 * Math.Sin(point.East / 61.0) * Math.Cos(point.North / 53.0);
            double t = Math.Max(0.0, Math.Min(1.0, (_heightAt(point) + swell - SnowLine) / Band));
            return FullDepthCm * t * t * (3.0 - 2.0 * t);
        }

        public double NaturalCover(MapPoint point) => Math.Min(1.0, NaturalDepthCm(point) / 24.0);

        public IReadOnlyList<SnowSegmentView> SegmentsOf(int trailId)
        {
            if (_bakedVersion != SnowVersion)
            {
                _segments.Clear();
                _bakedVersion = SnowVersion;
            }

            if (_segments.TryGetValue(trailId, out var known)) return known;
            var trail = _trails.Find(trailId);
            if (trail == null) return Array.Empty<SnowSegmentView>();
            double length = ResortGraph.Length(trail.Centerline);
            var segments = new SnowSegmentView[Math.Max(1, (int)Math.Round(length / 50.0))];
            bool groomed = GroomedTrails != null && Array.IndexOf(GroomedTrails, IndexOf(trail)) >= 0;
            for (int i = 0; i < segments.Length; i++)
            {
                double from = length * i / segments.Length, to = length * (i + 1) / segments.Length;
                var (condition, natural, made) = Trail(trail, i, segments.Length, _heightAt(ResortGraph.PointAlong(trail.Centerline, 0.5 * (from + to))));
                double tonight = groomed ? Share(trail, i, segments.Length) : 0.0;
                segments[i] = new SnowSegmentView(trailId, i, from, to, tonight >= 1.0 ? SnowCondition.Groomed : condition, natural, made, condition == SnowCondition.Moguls && tonight < 1.0 ? 1.0 : 0.0, tonight, HasGuns(trail));
            }

            return _segments[trailId] = segments;
        }

        int IndexOf(BuiltTrail trail)
        {
            for (int i = 0; i < _trails.Count; i++)
                if (_trails.Trails[i] == trail) return i;
            return -1;
        }

        bool HasGuns(BuiltTrail trail) => GunTrails != null && Array.IndexOf(GunTrails, IndexOf(trail)) >= 0;

        public IReadOnlyList<SnowmakerView> Snowmakers
        {
            get
            {
                int key = 2 * _touched + (GunsRunning ? 1 : 0) + 100000 * _trails.Count;
                if (_bakedGuns == key) return _guns;
                _bakedGuns = key;
                _guns.Clear();
                for (int k = 0; GunTrails != null && k < GunTrails.Length; k++)
                {
                    if (GunTrails[k] >= _trails.Count) continue;
                    var trail = _trails.Trails[GunTrails[k]];
                    double length = ResortGraph.Length(trail.Centerline), half = 0.5 * trail.WidthMeters + 1.5;
                    int level = 1 + k % 3, count = Math.Max(1, (int)(length / (30.0 + 14.0 * level)));
                    for (int i = 0; i < count; i++)
                    {
                        var (at, heading) = On(trail, length * (i + 0.5) / count);
                        double side = i % 2 == 0 ? 90.0 : -90.0, out_ = (heading + side) * Math.PI / 180.0;
                        // Across the trail and a little down it, as crews set them.
                        double aim = (heading + side + 180.0 - Math.Sign(side) * -35.0 + 720.0) % 360.0;
                        _guns.Add(new SnowmakerView(trail.Id * 1000 + i, trail.Id, Math.Min((int)(length * (i + 0.5) / count / 50.0), 254), level,
                            new MapPoint(at.East + half * Math.Sin(out_), at.North + half * Math.Cos(out_)), aim, GunsRunning ? 0.7 + 0.3 * (i % 3) / 2.0 : 0.0));
                    }
                }

                return _guns;
            }
        }

        static int Passes(BuiltTrail trail, GroomerKind kind) => Math.Max(1, (int)Math.Ceiling(trail.WidthMeters / (EquipmentMeshes.Cat(kind).Tiller - 0.5)));

        static GroomerKind KindOn(int k) => (GroomerKind)(2 - k % 3);

        // A snowcat goes down and up its trail, one swath beside the other, until the whole width is done.
        double Share(BuiltTrail trail, int index, int count)
        {
            int passes = Passes(trail, KindOn(Array.IndexOf(GroomedTrails, IndexOf(trail)))), done = (int)(Night * passes);
            double into = Night * passes - done, here = (index + 0.5) / count;
            return Math.Min(1.0, (done + (done >= passes ? 0.0 : (done % 2 == 0 ? into > here : 1.0 - into < here) ? 1.0 : 0.0)) / passes);
        }

        public IReadOnlyList<GroomerView> Groomers
        {
            get
            {
                if (_groomersAt == HourOfDay + 100.0 * _touched) return _groomers;
                _groomersAt = HourOfDay + 100.0 * _touched;
                _groomers.Clear();
                for (int k = 0; GroomedTrails != null && k < GroomedTrails.Length; k++)
                {
                    if (GroomedTrails[k] >= _trails.Count) continue;
                    var trail = _trails.Trails[GroomedTrails[k]];
                    var kind = KindOn(k);
                    int passes = Passes(trail, kind);
                    double length = ResortGraph.Length(trail.Centerline), way = Math.Min(Night, 0.99999) * passes, into = way - Math.Floor(way);
                    bool down = (int)way % 2 == 0;
                    var (at, heading) = On(trail, length * (down ? into : 1.0 - into));
                    double right = (heading + 90.0) * Math.PI / 180.0, aside = trail.WidthMeters * (((int)way + 0.5) / passes - 0.5);
                    bool work = Night > 0.0 && Night < 1.0;
                    _groomers.Add(new GroomerView(1 + k, kind, work ? GroomerActivity.Grooming : GroomerActivity.Parked, new MapPoint(at.East + aside * Math.Sin(right), at.North + aside * Math.Cos(right)),
                        down ? heading : (heading + 180.0) % 360.0, work ? trail.Id : 0, Night));
                }

                return _groomers;
            }
        }

        /// <summary>A place on a trail and its heading there, for equipment and for cameras.</summary>
        public static (MapPoint At, double Heading) On(BuiltTrail trail, double meters)
        {
            var a = ResortGraph.PointAlong(trail.Centerline, Math.Max(0.0, meters - 6.0));
            var b = ResortGraph.PointAlong(trail.Centerline, meters + 6.0);
            return (ResortGraph.PointAlong(trail.Centerline, meters), (Math.Atan2(b.East - a.East, b.North - a.North) * 180.0 / Math.PI + 360.0) % 360.0);
        }

        // ---- The scenarios ----

        /// <summary>Every situation the art has to stand up to, in the order of the season.</summary>
        public static List<WinterScenario> All(TrailNetwork trails, Func<MapPoint, double> heightAt)
        {
            WinterScenario New(string name) => new WinterScenario(name, trails, heightAt);
            var midwinter = new DateTime(2027, 1, 14);
            return new List<WinterScenario>
            {
                new WinterScenario("early-november", trails, heightAt)
                {
                    Date = new DateTime(2026, 11, 5), HourOfDay = 10.5, Weather = new DayWeather(-3, 6, cloud: 0.25), SnowLine = 520.0, Band = 170.0, FullDepthCm = 38.0,
                    Trail = (_, i, __, h) => (SnowCondition.ThinCover, h < 540.0 ? 0.0 : 0.16 * (h - 540.0), 0.0),
                },
                new WinterScenario("snowmaking-in-grass", trails, heightAt)
                {
                    Date = new DateTime(2026, 11, 22), HourOfDay = 10.0, Weather = new DayWeather(-9, -1, cloud: 0.2), SnowLine = 540.0, Band = 160.0, FullDepthCm = 40.0,
                    GunTrails = new[] { 0, 9, 15, 20, 10, 1 },
                    Trail = (t, i, n, h) => Made(t.Id - 1) ? ((SnowCondition)(i % 5 == 3 ? 0 : 1), 0.0, 55.0) : (SnowCondition.ThinCover, h < 550.0 ? 0.0 : 0.16 * (h - 550.0), 0.0),
                },
                new WinterScenario("midwinter", trails, heightAt)
                {
                    Date = midwinter, HourOfDay = 10.5,
                    Trail = (t, i, _, __) => (t.WidthMeters < 17.0 && t.Id % 2 == 0 ? SnowCondition.Moguls : i % 7 == 5 ? SnowCondition.Hardpack : SnowCondition.Groomed, 80.0, 25.0),
                },
                new WinterScenario("spring", trails, heightAt)
                {
                    Date = new DateTime(2027, 3, 26), HourOfDay = 13.5, Weather = new DayWeather(0, 9, cloud: 0.35), SnowLine = 385.0, Band = 210.0, FullDepthCm = 90.0,
                    Trail = (t, i, _, h) => (h < 395.0 && i % 3 == 1 ? SnowCondition.ThinCover : h < 500.0 ? SnowCondition.Slush : SnowCondition.Hardpack, Math.Max(0.0, 0.25 * (h - 380.0)), 16.0),
                },
                new WinterScenario("seven-conditions", trails, heightAt)
                {
                    Date = midwinter, HourOfDay = 10.0,
                    Trail = (t, i, _, __) => ((SnowCondition)((i / 2 + t.Id) % 7), (i / 2 + t.Id) % 7 == 5 ? 5.0 : 60.0, 0.0),
                },
                new WinterScenario("guns-at-dusk", trails, heightAt)
                {
                    Date = new DateTime(2026, 11, 26), HourOfDay = 16.9, Weather = new DayWeather(-11, -4, windKmh: 9, gustKmh: 16, cloud: 0.3), SnowLine = 500.0, Band = 160.0, FullDepthCm = 40.0,
                    GunTrails = new[] { 0, 9, 15, 20, 10, 1 }, GunsRunning = true,
                    Trail = (t, i, n, h) => Made(t.Id - 1) ? (i % 4 == 1 ? SnowCondition.Powder : SnowCondition.Groomed, 0.0, 32.0) : (SnowCondition.ThinCover, h < 520.0 ? 0.0 : 6.0, 0.0),
                },
                new WinterScenario("groomers-at-night", trails, heightAt)
                {
                    Date = midwinter, HourOfDay = 21.4, GroomedTrails = new[] { 9, 0, 15, 20, 10 },
                    Trail = (t, i, _, __) => (i % 3 == 0 ? SnowCondition.Powder : SnowCondition.Hardpack, 80.0, 20.0),
                },
                Falling(New("snow-light"), new DayWeather(-9, -4, snowCm: 4, windKmh: 8, gustKmh: 14, cloud: 0.75)),
                Falling(New("snow-moderate"), new DayWeather(-9, -4, snowCm: 11, windKmh: 14, gustKmh: 25, cloud: 0.9)),
                Falling(New("snow-heavy"), new DayWeather(-9, -4, snowCm: 26, windKmh: 24, gustKmh: 42, cloud: 1.0)),
                Falling(New("snowstorm"), new DayWeather(-13, -8, snowCm: 48, windKmh: 55, gustKmh: 95, cloud: 1.0)),
                Falling(New("rain-light"), new DayWeather(2, 6, rainMm: 5, windKmh: 10, gustKmh: 18, cloud: 0.85), 440.0),
                Falling(New("rain-heavy"), new DayWeather(3, 7, rainMm: 24, windKmh: 26, gustKmh: 55, cloud: 1.0), 440.0),
            };
        }

        static bool Made(int trail) => trail == 0 || trail == 9 || trail == 15 || trail == 20 || trail == 10 || trail == 1;

        static WinterScenario Falling(WinterScenario s, DayWeather weather, double snowLine = 100.0)
        {
            s.Date = new DateTime(2027, 2, 6);
            s.HourOfDay = 11.0;
            s.Weather = weather;
            s.SnowLine = snowLine;
            if (snowLine > 200.0) s.FullDepthCm = 70.0;
            s.Trail = (t, i, _, __) => weather.RainMm > 0 ? (i % 3 == 0 ? SnowCondition.Slush : SnowCondition.Hardpack, 20.0, 20.0) : (i % 2 == 0 || weather.SnowCm > 20 ? SnowCondition.Powder : SnowCondition.Groomed, 80.0, 0.0);
            return s;
        }
    }
}
#endif

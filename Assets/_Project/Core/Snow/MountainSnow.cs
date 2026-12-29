using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Snow
{
    /// <summary>
    /// All the snow there is (Steps 10.1 and 10.2). Open ground is alike wherever it lies as high and faces the sun as much, so a small table by
    /// height and exposure stands for the whole mountain. Each trail has stretches of its own, which take over the snow that lies there when it is
    /// built and from then on also feel the guests, the guns and the snowcats. It moves on in whole hours and never by itself.
    /// </summary>
    public sealed class MountainSnow
    {
        const double BandMeters = 25.0;

        static readonly double[] Exposures = { -1.0, -0.5, 0.0, 0.5, 1.0 };

        readonly SnowSettings _settings;
        readonly TerrainQuery _terrain;
        readonly SortedDictionary<int, TrailSnow> _trails = new SortedDictionary<int, TrailSnow>();
        readonly double _lowest;
        readonly SnowPack[,] _ground;

        /// <param name="baseMeters">The height the weather is told for.</param>
        public MountainSnow(SnowSettings settings, TerrainQuery terrain, double baseMeters)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _settings.Validate();
            _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            BaseMeters = baseMeters;
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            var field = terrain.Field;
            for (int i = 0; i < field.SampleCount; i++)
            {
                low = Math.Min(low, field.GetAtIndex(i));
                high = Math.Max(high, field.GetAtIndex(i));
            }

            _lowest = low;
            _ground = new SnowPack[(int)Math.Ceiling((high - low) / BandMeters) + 1, Exposures.Length];
        }

        public SnowSettings Settings => _settings;
        public double BaseMeters { get; }

        /// <summary>The trails' snow, by trail id.</summary>
        public IReadOnlyCollection<TrailSnow> Trails => _trails.Values;

        public TrailSnow Of(int trailId) => _trails.TryGetValue(trailId, out var trail) ? trail : null;

        /// <summary>Goes up whenever snow has changed or a trail has come or gone.</summary>
        public int Version { get; private set; }

        /// <summary>What has melted and what skis have carried off the trails since the start of the winter, cubic meters of water.</summary>
        public double MeltedCubicMeters { get; private set; }

        public double WornCubicMeters { get; private set; }

        /// <summary>What has fallen on the trails.</summary>
        public double FallenCubicMeters { get; private set; }

        /// <summary>
        /// Takes in what was built and lets go of what is gone. A new trail inherits the natural snow on its ground, nothing more: it can be built
        /// long before there is enough to ski on.
        /// </summary>
        public void Follow(IReadOnlyList<BuiltTrail> trails)
        {
            if (Same(trails)) return;
            var kept = new HashSet<int>();
            foreach (var trail in trails)
            {
                kept.Add(trail.Id);
                if (_trails.TryGetValue(trail.Id, out var known) && ReferenceEquals(known.Trail, trail)) continue;
                var snow = new TrailSnow(trail, _terrain, _settings);
                for (int i = 0; i < snow.Packs.Length; i++) snow.Packs[i] = Ground(snow.Segments[i].ElevationMeters, snow.Segments[i].Exposure);
                _trails[trail.Id] = snow;
            }

            foreach (int id in new List<int>(_trails.Keys)) if (!kept.Contains(id)) _trails.Remove(id);
            Version++;
        }

        bool Same(IReadOnlyList<BuiltTrail> trails)
        {
            if (trails.Count != _trails.Count) return false;
            for (int i = 0; i < trails.Count; i++)
                if (!_trails.TryGetValue(trails[i].Id, out var known) || !ReferenceEquals(known.Trail, trails[i])) return false;
            return true;
        }

        /// <summary>One hour: first the runs since the last one, then the weather, told for the height of the base.</summary>
        public void Step(in HourAir air)
        {
            foreach (var trail in _trails.Values)
            {
                for (int i = 0; i < trail.Packs.Length; i++)
                {
                    var segment = trail.Segments[i];
                    double cubic = segment.AreaSquareMeters / 1000.0;
                    if (trail.Runs[i] > 0)
                    {
                        WornCubicMeters += cubic * trail.Packs[i].Ski(trail.Runs[i], trail.Trail.WidthMeters, segment.SlopeDegrees, trail.ConditionOf(i, _settings), _settings);
                        trail.Runs[i] = 0;
                    }

                    var here = air.Higher(segment.ElevationMeters - BaseMeters, _settings);
                    FallenCubicMeters += cubic * here.SnowCm * _settings.LooseMmPerCm;
                    MeltedCubicMeters += cubic * trail.Packs[i].Weather(here, segment.Exposure, _settings);
                }
            }

            for (int band = 0; band < _ground.GetLength(0); band++)
            {
                var here = air.Higher(_lowest + band * BandMeters - BaseMeters, _settings);
                for (int e = 0; e < Exposures.Length; e++) _ground[band, e].Weather(here, Exposures[e], _settings);
            }

            Version++;
        }

        /// <summary>The summer has taken all of it.</summary>
        public void Clear()
        {
            Array.Clear(_ground, 0, _ground.Length);
            foreach (var trail in _trails.Values)
            {
                Array.Clear(trail.Packs, 0, trail.Packs.Length);
                Array.Clear(trail.Runs, 0, trail.Runs.Length);
                for (int i = 0; i < trail.GroomedAt.Length; i++) trail.GroomedAt[i] = TrailSnow.Never;
            }

            MeltedCubicMeters = WornCubicMeters = FallenCubicMeters = 0.0;
            Version++;
        }

        /// <summary>A guest has skied along a trail; it shows with the next step.</summary>
        public void Ski(int trailId, double fromMeters, double toMeters) => Of(trailId)?.Ski(fromMeters, toMeters);

        /// <summary>The natural snow on open ground.</summary>
        public SnowPack Ground(MapPoint point) => Ground(_terrain.HeightAt(point), SnowSegment.ExposureOf(_terrain.SlopeAt(point, 20.0)));

        public double NaturalCover(MapPoint point) => Math.Clamp(Ground(point).DepthCm / _settings.CoversGroundCm, 0.0, 1.0);

        /// <summary>Between the heights and exposures of the table.</summary>
        public SnowPack Ground(double elevationMeters, double exposure)
        {
            double b = Math.Clamp((elevationMeters - _lowest) / BandMeters, 0.0, _ground.GetLength(0) - 1.0);
            double e = Math.Clamp((exposure + 1.0) * 0.5 * (Exposures.Length - 1), 0.0, Exposures.Length - 1.0);
            int b0 = Math.Min((int)b, _ground.GetLength(0) - 1), b1 = Math.Min(b0 + 1, _ground.GetLength(0) - 1);
            int e0 = Math.Min((int)e, Exposures.Length - 1), e1 = Math.Min(e0 + 1, Exposures.Length - 1);
            return Between(Between(_ground[b0, e0], _ground[b0, e1], e - e0), Between(_ground[b1, e0], _ground[b1, e1], e - e0), b - b0);
        }

        static SnowPack Between(in SnowPack a, in SnowPack b, double t)
        {
            double Mix(double x, double y) => x + (y - x) * t;
            return new SnowPack
            {
                NaturalCm = Mix(a.NaturalCm, b.NaturalCm), LooseCm = Mix(a.LooseCm, b.LooseCm), MadeCm = Mix(a.MadeCm, b.MadeCm),
                Wet = Mix(a.Wet, b.Wet), Ice = Mix(a.Ice, b.Ice), Bumps = Mix(a.Bumps, b.Bumps), Corduroy = Mix(a.Corduroy, b.Corduroy),
            };
        }
    }
}

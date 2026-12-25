using System;

namespace ChairliftCo.Core.Spatial
{
    /// <summary>
    /// Units and coordinate frames of the landscape. All lengths are meters.
    /// </summary>
    /// <remarks>
    /// <para><b>World space</b> (<see cref="WorldPosition"/>): X east, Y up, Z north. Y is elevation above
    /// sea level. The square map is centered on the world origin, so world X and Z span
    /// [-<see cref="HalfSizeMeters"/>, +<see cref="HalfSizeMeters"/>].</para>
    /// <para><b>Map space</b> (<see cref="MapPoint"/>): meters east and north of the south-west corner,
    /// both in [0, <see cref="SizeMeters"/>]. Map space has no elevation.</para>
    /// <para><b>Grid space</b> (<see cref="GridPoint"/>, <see cref="GridCoord"/>): sample units.
    /// Sample (c, r) lies at map (c × spacing, r × spacing). There are <see cref="SamplesPerSide"/>
    /// samples per side, including both edges, stored row-major from the south-west corner:
    /// index = row × SamplesPerSide + column.</para>
    /// <para>Conversions are affine and use doubles. A world → map → world round trip is exact to
    /// about 1e-12 m inside the map; grid conversions are exact when the spacing is a power of two
    /// (the 4 m default). Unity's float <c>Vector3</c> carries roughly 0.1 mm near the map edge.</para>
    /// </remarks>
    public sealed class MapFrame
    {
        public const double DefaultSizeMeters = 2000.0;
        public const double DefaultSampleSpacingMeters = 4.0;
        public const double DefaultMinElevationMeters = 400.0;
        public const double DefaultMaxElevationMeters = 1100.0;

        /// <summary>Largest samples-per-side whose square still fits an <see cref="int"/> index.</summary>
        public const int MaxSamplesPerSide = 46340;

        /// <summary>The proposed gameplay default: 2,000 m square, 4 m samples, 400–1,100 m elevation.</summary>
        public static MapFrame Default { get; } = new MapFrame();

        public MapFrame(
            double sizeMeters = DefaultSizeMeters,
            double sampleSpacingMeters = DefaultSampleSpacingMeters,
            double minElevationMeters = DefaultMinElevationMeters,
            double maxElevationMeters = DefaultMaxElevationMeters)
        {
            RequirePositiveFinite(sizeMeters, nameof(sizeMeters));
            RequirePositiveFinite(sampleSpacingMeters, nameof(sampleSpacingMeters));

            double intervals = Math.Round(sizeMeters / sampleSpacingMeters);
            if (intervals < 1 || Math.Abs(intervals * sampleSpacingMeters - sizeMeters) > 1e-9 * sizeMeters)
            {
                throw new ArgumentException(
                    $"Map size {sizeMeters} m must be a whole multiple of the sample spacing {sampleSpacingMeters} m.",
                    nameof(sampleSpacingMeters));
            }

            if (intervals + 1 > MaxSamplesPerSide)
            {
                throw new ArgumentException($"At most {MaxSamplesPerSide} samples per side are supported.",
                    nameof(sampleSpacingMeters));
            }

            if (double.IsNaN(minElevationMeters) || double.IsInfinity(minElevationMeters) ||
                double.IsNaN(maxElevationMeters) || double.IsInfinity(maxElevationMeters) ||
                minElevationMeters >= maxElevationMeters)
            {
                throw new ArgumentException("Elevation range must be finite with minimum below maximum.",
                    nameof(minElevationMeters));
            }

            SizeMeters = sizeMeters;
            SampleSpacingMeters = sampleSpacingMeters;
            MinElevationMeters = minElevationMeters;
            MaxElevationMeters = maxElevationMeters;
            HalfSizeMeters = sizeMeters / 2.0;
            IntervalsPerSide = (int)intervals;
            SamplesPerSide = IntervalsPerSide + 1;
        }

        public double SizeMeters { get; }
        public double HalfSizeMeters { get; }
        public double SampleSpacingMeters { get; }
        public double MinElevationMeters { get; }
        public double MaxElevationMeters { get; }

        /// <summary>Sample intervals along one side (500 for the default map).</summary>
        public int IntervalsPerSide { get; }

        /// <summary>Samples along one side, both edges included (501 for the default map).</summary>
        public int SamplesPerSide { get; }

        public int SampleCount => SamplesPerSide * SamplesPerSide;

        // World <-> map

        /// <summary>Drops elevation and shifts from the centered world origin to the south-west corner.</summary>
        public MapPoint WorldToMap(WorldPosition world) =>
            new MapPoint(world.X + HalfSizeMeters, world.Z + HalfSizeMeters);

        public WorldPosition MapToWorld(MapPoint map, double elevationMeters) =>
            new WorldPosition(map.East - HalfSizeMeters, elevationMeters, map.North - HalfSizeMeters);

        // Map <-> grid

        public GridPoint MapToGrid(MapPoint map) =>
            new GridPoint(map.East / SampleSpacingMeters, map.North / SampleSpacingMeters);

        public MapPoint GridToMap(GridPoint grid) =>
            new MapPoint(grid.Column * SampleSpacingMeters, grid.Row * SampleSpacingMeters);

        /// <summary>Map position of an existing sample.</summary>
        public MapPoint SampleToMap(GridCoord sample)
        {
            RequireValidSample(sample);
            return new MapPoint(sample.Column * SampleSpacingMeters, sample.Row * SampleSpacingMeters);
        }

        /// <summary>Nearest sample to a point inside the map. Exact halves round toward the north-east.</summary>
        public GridCoord NearestSample(MapPoint map)
        {
            if (!Contains(map))
            {
                throw new ArgumentOutOfRangeException(nameof(map), map, "Point lies outside the map.");
            }

            return new GridCoord(NearestIndex(map.East), NearestIndex(map.North));
        }

        // Sample storage

        public int ToIndex(GridCoord sample)
        {
            RequireValidSample(sample);
            return sample.Row * SamplesPerSide + sample.Column;
        }

        public GridCoord FromIndex(int index)
        {
            if (index < 0 || index >= SampleCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, $"Index must be in [0, {SampleCount}).");
            }

            return new GridCoord(index % SamplesPerSide, index / SamplesPerSide);
        }

        // Bounds

        /// <summary>True for finite points on or inside the map edges.</summary>
        public bool Contains(MapPoint map) =>
            IsWithin(map.East, 0.0, SizeMeters) && IsWithin(map.North, 0.0, SizeMeters);

        public bool Contains(WorldPosition world) => Contains(WorldToMap(world));

        public bool IsValidSample(GridCoord sample) =>
            sample.Column >= 0 && sample.Column < SamplesPerSide &&
            sample.Row >= 0 && sample.Row < SamplesPerSide;

        public bool IsWithinElevationRange(double elevationMeters) =>
            IsWithin(elevationMeters, MinElevationMeters, MaxElevationMeters);

        int NearestIndex(double meters)
        {
            int index = (int)Math.Floor(meters / SampleSpacingMeters + 0.5);
            return index > IntervalsPerSide ? IntervalsPerSide : index;
        }

        void RequireValidSample(GridCoord sample)
        {
            if (!IsValidSample(sample))
            {
                throw new ArgumentOutOfRangeException(nameof(sample), sample,
                    $"Sample must have column and row in [0, {SamplesPerSide}).");
            }
        }

        static bool IsWithin(double value, double min, double max) =>
            !double.IsNaN(value) && value >= min && value <= max;

        static void RequirePositiveFinite(double value, string paramName)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0.0)
            {
                throw new ArgumentOutOfRangeException(paramName, value, "Must be a positive, finite number of meters.");
            }
        }
    }
}

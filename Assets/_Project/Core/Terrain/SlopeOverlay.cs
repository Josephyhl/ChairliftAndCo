using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>
    /// Provisional slope bands (design doc, trail difficulty): below 10°, 10–20°, 20–30° and 30° or more.
    /// Each band includes its lower bound. Trail rating (M3) will apply these over a 30 m rolling window;
    /// the overlay shows the terrain itself.
    /// </summary>
    public enum SlopeBand
    {
        /// <summary>Below 10° — green circle terrain.</summary>
        Gentle = 0,

        /// <summary>10° to below 20° — blue square terrain.</summary>
        Moderate = 1,

        /// <summary>20° to below 30° — black diamond terrain.</summary>
        Steep = 2,

        /// <summary>30° or more — double diamond terrain.</summary>
        Extreme = 3,
    }

    public static class SlopeBands
    {
        public const double ModerateFromDegrees = 10.0;
        public const double SteepFromDegrees = 20.0;
        public const double ExtremeFromDegrees = 30.0;

        public static SlopeBand Classify(double inclinationDegrees)
        {
            if (double.IsNaN(inclinationDegrees)) throw new ArgumentOutOfRangeException(nameof(inclinationDegrees), "Inclination is NaN.");
            if (inclinationDegrees >= ExtremeFromDegrees) return SlopeBand.Extreme;
            if (inclinationDegrees >= SteepFromDegrees) return SlopeBand.Steep;
            if (inclinationDegrees >= ModerateFromDegrees) return SlopeBand.Moderate;
            return SlopeBand.Gentle;
        }

        public static string Label(SlopeBand band)
        {
            switch (band)
            {
                case SlopeBand.Gentle: return "green circle (< 10°)";
                case SlopeBand.Moderate: return "blue square (10–20°)";
                case SlopeBand.Steep: return "black diamond (20–30°)";
                default: return "double diamond (≥ 30°)";
            }
        }
    }

    /// <summary>
    /// Slope of every sample of a height field, measured with <see cref="TerrainQuery.SlopeAt(MapPoint, double)"/>
    /// at the sample's position over one window. The display overlay colors each mesh vertex from this map,
    /// so what is drawn at a sample is exactly the query result for that sample.
    /// </summary>
    public sealed class SlopeOverlayMap
    {
        readonly float[] _degrees;
        readonly SlopeBand[] _bands;

        SlopeOverlayMap(MapFrame frame, double windowMeters, float[] degrees, SlopeBand[] bands)
        {
            Frame = frame;
            WindowMeters = windowMeters;
            _degrees = degrees;
            _bands = bands;
        }

        public MapFrame Frame { get; }
        public double WindowMeters { get; }

        public static SlopeOverlayMap Compute(TerrainQuery query, double windowMeters)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            var frame = query.Field.Frame;
            var degrees = new float[frame.SampleCount];
            var bands = new SlopeBand[frame.SampleCount];
            for (int i = 0; i < degrees.Length; i++)
            {
                var slope = query.SlopeAt(frame.SampleToMap(frame.FromIndex(i)), windowMeters);
                degrees[i] = (float)slope.InclinationDegrees;
                bands[i] = SlopeBands.Classify(slope.InclinationDegrees);
            }

            return new SlopeOverlayMap(frame, windowMeters, degrees, bands);
        }

        public float DegreesAt(GridCoord sample) => _degrees[Frame.ToIndex(sample)];
        public float DegreesAtIndex(int index) => _degrees[index];
        public SlopeBand BandAt(GridCoord sample) => _bands[Frame.ToIndex(sample)];
        public SlopeBand BandAtIndex(int index) => _bands[index];

        /// <summary>Number of samples in each band, indexed by <see cref="SlopeBand"/>.</summary>
        public int[] CountByBand()
        {
            var counts = new int[4];
            foreach (var band in _bands) counts[(int)band]++;
            return counts;
        }
    }

    /// <summary>What the inspection panel shows for a point: the point itself and its nearest sample.</summary>
    public readonly struct TerrainInspection
    {
        internal TerrainInspection(MapPoint point, double heightAtPoint, GridCoord sample, MapPoint samplePoint,
            double sampleElevation, SlopeSample slope, SlopeBand band)
        {
            Point = point;
            HeightAtPoint = heightAtPoint;
            Sample = sample;
            SamplePoint = samplePoint;
            SampleElevation = sampleElevation;
            Slope = slope;
            Band = band;
        }

        public MapPoint Point { get; }

        /// <summary>Surface height at <see cref="Point"/> (on the rendered triangles).</summary>
        public double HeightAtPoint { get; }

        /// <summary>The nearest sample; slope, aspect and band are reported for it, as the overlay draws them.</summary>
        public GridCoord Sample { get; }

        public MapPoint SamplePoint { get; }
        public double SampleElevation { get; }
        public SlopeSample Slope { get; }
        public SlopeBand Band { get; }
    }

    public static class TerrainInspector
    {
        /// <summary>Inspects <paramref name="point"/> with slope measured over <paramref name="windowMeters"/>.</summary>
        public static TerrainInspection Inspect(TerrainQuery query, MapPoint point, double windowMeters)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            var frame = query.Field.Frame;
            double height = query.HeightAt(point); // validates the point
            var sample = frame.NearestSample(point);
            var samplePoint = frame.SampleToMap(sample);
            var slope = query.SlopeAt(samplePoint, windowMeters);
            return new TerrainInspection(point, height, sample, samplePoint, query.Field[sample], slope,
                SlopeBands.Classify(slope.InclinationDegrees));
        }
    }
}

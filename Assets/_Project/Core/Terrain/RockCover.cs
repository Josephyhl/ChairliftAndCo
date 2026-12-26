using System;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>Where snow gives way to exposed rock: a slope threshold with a soft band around it.</summary>
    public readonly struct RockSettings
    {
        public const double DefaultThresholdDegrees = 32.0;
        public const double DefaultBlendDegrees = 4.0;

        public RockSettings(double thresholdDegrees, double blendDegrees = DefaultBlendDegrees)
        {
            if (!(thresholdDegrees >= 0.0 && thresholdDegrees <= 90.0))
                throw new ArgumentOutOfRangeException(nameof(thresholdDegrees), thresholdDegrees, "Must be between 0 and 90 degrees.");
            if (!(blendDegrees >= 0.0 && blendDegrees <= 30.0))
                throw new ArgumentOutOfRangeException(nameof(blendDegrees), blendDegrees, "Must be between 0 and 30 degrees.");
            ThresholdDegrees = thresholdDegrees;
            BlendDegrees = blendDegrees;
        }

        public static RockSettings Default => new RockSettings(DefaultThresholdDegrees);

        /// <summary>Slope at which a sample is half rock; steeper is more rock.</summary>
        public double ThresholdDegrees { get; }

        /// <summary>Width of the snow-to-rock band, centered on the threshold (0 = hard edge).</summary>
        public double BlendDegrees { get; }

        /// <summary>
        /// Rock weight 0–1 for a slope: 0 below threshold − blend/2, 1 at and above threshold + blend/2,
        /// smoothstep between (exactly 0.5 at the threshold). With no blend: 1 at or above the threshold.
        /// </summary>
        public double WeightAt(double inclinationDegrees)
        {
            if (BlendDegrees <= 0.0) return inclinationDegrees >= ThresholdDegrees ? 1.0 : 0.0;
            double t = (inclinationDegrees - (ThresholdDegrees - 0.5 * BlendDegrees)) / BlendDegrees;
            if (t <= 0.0) return 0.0;
            if (t >= 1.0) return 1.0;
            return t * t * (3.0 - 2.0 * t);
        }
    }

    /// <summary>
    /// Rock weight of every sample, from the same slopes the overlay shows. A sample counts as rock when
    /// its weight is at least 0.5, i.e. its slope is at or above the threshold, so coverage at threshold
    /// t is exactly the share of samples at least t steep — raising the threshold never adds rock.
    /// </summary>
    public sealed class RockCover
    {
        readonly float[] _weights;

        RockCover(SlopeOverlayMap slopes, RockSettings settings, float[] weights, int rockSamples)
        {
            Slopes = slopes;
            Settings = settings;
            _weights = weights;
            RockSamples = rockSamples;
        }

        public SlopeOverlayMap Slopes { get; }
        public RockSettings Settings { get; }

        /// <summary>Samples whose weight is at least 0.5 (slope ≥ threshold).</summary>
        public int RockSamples { get; }

        /// <summary>Share (0–1) of samples that are rock.</summary>
        public double Coverage => (double)RockSamples / _weights.Length;

        public static RockCover Compute(SlopeOverlayMap slopes, RockSettings settings)
        {
            if (slopes == null) throw new ArgumentNullException(nameof(slopes));
            int count = slopes.Frame.SampleCount;
            var weights = new float[count];
            int rock = 0;
            for (int i = 0; i < count; i++)
            {
                double degrees = slopes.DegreesAtIndex(i);
                weights[i] = (float)settings.WeightAt(degrees);
                if (degrees >= settings.ThresholdDegrees) rock++;
            }

            return new RockCover(slopes, settings, weights, rock);
        }

        public float WeightAtIndex(int index) => _weights[index];

        public float WeightAt(Spatial.GridCoord sample) => _weights[Slopes.Frame.ToIndex(sample)];

        public bool IsRock(Spatial.GridCoord sample) => Slopes.DegreesAt(sample) >= Settings.ThresholdDegrees;
    }
}

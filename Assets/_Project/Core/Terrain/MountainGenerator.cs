using System;
using System.Collections.Generic;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>Adjustable inputs of <see cref="MountainGenerator"/>. All values are proposed gameplay defaults.</summary>
    public sealed class MountainSettings
    {
        public const int DefaultSeed = 20261225;

        public int Seed { get; set; } = DefaultSeed;

        /// <summary>Southern share of the map kept as a gentle base apron (0.25 = the southern 500 m).</summary>
        public double BaseApronFraction { get; set; } = 0.25;

        /// <summary>Rise of the apron from the south edge (at the frame's minimum elevation) to its northern edge.</summary>
        public double BaseRiseMeters { get; set; } = 50.0;

        /// <summary>The summit elevation is drawn from [min, max).</summary>
        public double PeakElevationMinMeters { get; set; } = 1060.0;

        public double PeakElevationMaxMeters { get; set; } = 1090.0;

        /// <summary>
        /// Approximate largest height of surface detail (bumps, knolls, gullies) added on the slopes, in
        /// meters. 0 turns detail off and reproduces the generator version 1 landforms.
        /// </summary>
        public double DetailAmplitudeMeters { get; set; } = 15.0;

        /// <summary>Wavelength of the coarsest detail octave; each further octave halves it.</summary>
        public double DetailWavelengthMeters { get; set; } = 256.0;

        /// <summary>Number of detail octaves (each with half the wavelength and amplitude of the previous).</summary>
        public int DetailOctaves { get; set; } = 3;
    }

    /// <summary>A generated mountain and the layout facts later steps rely on.</summary>
    public sealed class GeneratedMountain
    {
        internal GeneratedMountain(HeightField field, int seed, MapPoint summit, double peakElevation,
            IReadOnlyList<MapPoint> ridgeEnds, IReadOnlyList<MapPoint> valleyEnds)
        {
            Field = field;
            Seed = seed;
            Summit = summit;
            PeakElevationMeters = peakElevation;
            RidgeEnds = ridgeEnds;
            ValleyEnds = valleyEnds;
        }

        public HeightField Field { get; }
        public int Seed { get; }
        public int GeneratorVersion => MountainGenerator.Version;

        /// <summary>Planned summit position (the highest sample lies on or next to it).</summary>
        public MapPoint Summit { get; }

        /// <summary>Elevation of the highest sample.</summary>
        public double PeakElevationMeters { get; }

        /// <summary>Southern end of each ridge; ridges run from <see cref="Summit"/> to these points.</summary>
        public IReadOnlyList<MapPoint> RidgeEnds { get; }

        /// <summary>Southern end of each valley between neighboring ridges.</summary>
        public IReadOnlyList<MapPoint> ValleyEnds { get; }

        public int RidgeCount => RidgeEnds.Count;
    }

    /// <summary>
    /// Generates the large landforms of the mountain from a seed: a summit massif in the north,
    /// two or three ridges radiating south with valleys between them, and a gentle base apron
    /// along the southern edge, plus bounded surface detail on the slopes.
    /// </summary>
    /// <remarks>
    /// Reproducibility: the same seed, settings, frame and <see cref="Version"/> give bit-identical
    /// heights. Randomness comes only from <see cref="DeterministicRandom"/> on the terrain stream, and
    /// the height formula uses only +, −, ×, ÷ and square root, which IEEE 754 defines exactly, so the
    /// result does not depend on the platform's sin/exp implementations. Change <see cref="Version"/>
    /// whenever the output for an existing seed changes.
    /// </remarks>
    public static class MountainGenerator
    {
        /// <summary>1: landforms only (Step 1.3). 2: adds bounded surface detail (Step 1.4).</summary>
        public const int Version = 2;

        sealed class Feature
        {
            public double StartU, StartV, EndU, EndV, HalfWidth, Strength, EndFactor;
        }

        public static GeneratedMountain Generate(MapFrame frame, MountainSettings settings)
        {
            if (frame == null) throw new ArgumentNullException(nameof(frame));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            Validate(frame, settings);

            var random = DeterministicRandom.ForStream(settings.Seed, RandomStreams.Terrain);
            double apron = settings.BaseApronFraction;

            // Layout in unit map coordinates: u east, v north, both 0..1.
            double summitU = 0.5 + random.Range(-0.08, 0.08);
            double summitV = 0.80 + random.Range(-0.04, 0.04);
            double peak = random.Range(settings.PeakElevationMinMeters, settings.PeakElevationMaxMeters);
            int ridgeCount = random.Range(2, 4);

            var ridges = new List<Feature>();
            var ridgeEnds = new List<MapPoint>();
            double endV = apron + 0.08;
            for (int k = 0; k < ridgeCount; k++)
            {
                // Spread ridge ends evenly across the south, then jitter.
                double slot = (k + 0.5) / ridgeCount;
                double endU = 0.12 + 0.76 * slot + random.Range(-0.05, 0.05);
                ridges.Add(new Feature
                {
                    StartU = summitU, StartV = summitV,
                    EndU = endU, EndV = endV + random.Range(-0.03, 0.03),
                    HalfWidth = random.Range(0.10, 0.14),
                    Strength = random.Range(0.25, 0.35),
                    EndFactor = 0.25,
                });
                ridgeEnds.Add(new MapPoint(endU * frame.SizeMeters, ridges[k].EndV * frame.SizeMeters));
            }

            var valleys = new List<Feature>();
            var valleyEnds = new List<MapPoint>();
            for (int k = 0; k + 1 < ridgeCount; k++)
            {
                double endU = 0.5 * (ridges[k].EndU + ridges[k + 1].EndU);
                double valleyEndV = apron + 0.02;
                valleys.Add(new Feature
                {
                    // Start a little below the summit so the peak itself is not carved.
                    StartU = summitU + 0.35 * (endU - summitU), StartV = summitV - 0.12,
                    EndU = endU, EndV = valleyEndV,
                    HalfWidth = random.Range(0.07, 0.10),
                    Strength = random.Range(0.12, 0.18),
                    EndFactor = 0.6,
                });
                valleyEnds.Add(new MapPoint(endU * frame.SizeMeters, valleyEndV * frame.SizeMeters));
            }

            // Drawn after the layout so the layout of a seed is the same with or without detail.
            var noise = new ValueNoise(random.NextULong());

            // Pass 1: relief (0..~1.5) masked so mountain forms fade out over the apron.
            int n = frame.SamplesPerSide;
            var relief = new double[frame.SampleCount];
            double maxRelief = 0.0;
            for (int r = 0; r < n; r++)
            {
                double v = (double)r / frame.IntervalsPerSide;
                double mask = SmoothStep(apron - 0.05, apron + 0.10, v);
                for (int c = 0; c < n; c++)
                {
                    double u = (double)c / frame.IntervalsPerSide;
                    double value = 0.0;
                    if (mask > 0.0)
                    {
                        double du = u - summitU;
                        double dv = v - summitV;
                        value += Bump(Math.Sqrt(du * du + dv * dv) / 0.75);             // summit massif
                        value += 0.35 * SmoothStep(apron, summitV, v);                  // regional rise to the north

                        // Ridges meet at the summit; take the strongest instead of summing so they
                        // do not stack into a spike there.
                        double ridgeValue = 0.0;
                        foreach (var ridge in ridges)
                        {
                            double contribution = Segment(ridge, u, v);
                            if (contribution > ridgeValue) ridgeValue = contribution;
                        }

                        value += ridgeValue;
                        foreach (var valley in valleys) value -= Segment(valley, u, v);
                        value = value > 0.0 ? value * mask : 0.0;
                    }

                    relief[r * n + c] = value;
                    if (value > maxRelief) maxRelief = value;
                }
            }

            // Pass 1b: surface detail, in relief units (amplitude converted with the landform scale).
            // The weight w = relief / (relief + A) is 0 where relief is 0 (apron, valley floors) and
            // approaches 1 on the slopes; since A·w ≤ relief, detail can never push relief below 0,
            // so no clamping kink appears. Octave amplitudes sum to 1, so |detail| ≤ A everywhere.
            int peakIndex = 0;
            double baseTop = frame.MinElevationMeters + settings.BaseRiseMeters;
            if (settings.DetailAmplitudeMeters > 0.0 && maxRelief > 0.0)
            {
                double amplitude = settings.DetailAmplitudeMeters * maxRelief / (peak - baseTop);
                double sampleSpacing = frame.SampleSpacingMeters;
                double octaveNorm = 1.0 - Pow2(-settings.DetailOctaves); // Σ 2^-(k+1)
                maxRelief = 0.0;
                for (int r = 0; r < n; r++)
                {
                    double y = r * sampleSpacing;
                    for (int c = 0; c < n; c++)
                    {
                        int index = r * n + c;
                        double value = relief[index];
                        if (value > 0.0)
                        {
                            double x = c * sampleSpacing;
                            double detail = 0.0;
                            double wavelength = settings.DetailWavelengthMeters;
                            double weight = 0.5;
                            for (int k = 0; k < settings.DetailOctaves; k++)
                            {
                                // Offset each octave so their lattices do not line up.
                                detail += weight * noise.Sample(x / wavelength + 17.0 * k, y / wavelength + 31.0 * k);
                                wavelength *= 0.5;
                                weight *= 0.5;
                            }

                            value += amplitude * (value / (value + amplitude)) * (detail / octaveNorm);
                            relief[index] = value;
                        }

                        if (value > maxRelief)
                        {
                            maxRelief = value;
                            peakIndex = index;
                        }
                    }
                }
            }
            else
            {
                for (int i = 0; i < relief.Length; i++)
                {
                    if (relief[i] > relief[peakIndex]) peakIndex = i;
                }
            }

            // Pass 2: elevation = apron base + scaled relief; the highest sample lands exactly on the peak.
            double scale = maxRelief > 0.0 ? (peak - baseTop) / maxRelief : 0.0;
            var field = new HeightField(frame, (float)frame.MinElevationMeters);
            for (int r = 0; r < n; r++)
            {
                double v = (double)r / frame.IntervalsPerSide;
                // Rises smoothly across the apron and levels off beyond it (no grade kink at its edge).
                double baseLevel = frame.MinElevationMeters + settings.BaseRiseMeters * SmoothStep(0.0, apron * 1.4, v);
                for (int c = 0; c < n; c++)
                {
                    int index = r * n + c;
                    double h = baseLevel + scale * relief[index];
                    if (h < frame.MinElevationMeters) h = frame.MinElevationMeters;
                    if (h > frame.MaxElevationMeters) h = frame.MaxElevationMeters;
                    field.SetAtIndex(index, (float)h);
                }
            }

            return new GeneratedMountain(field, settings.Seed,
                new MapPoint(summitU * frame.SizeMeters, summitV * frame.SizeMeters),
                field.GetAtIndex(peakIndex), ridgeEnds, valleyEnds);
        }

        /// <summary>Smooth bump: 1 at t = 0, falling to 0 at |t| ≥ 1 with zero slope at both ends.</summary>
        static double Bump(double t)
        {
            if (t >= 1.0) return 0.0;
            double s = 1.0 - t * t;
            return s * s;
        }

        static double Pow2(int exponent)
        {
            double value = 1.0;
            for (int i = 0; i < (exponent < 0 ? -exponent : exponent); i++) value *= 2.0;
            return exponent < 0 ? 1.0 / value : value;
        }

        static double SmoothStep(double edge0, double edge1, double x)
        {
            double t = (x - edge0) / (edge1 - edge0);
            if (t <= 0.0) return 0.0;
            if (t >= 1.0) return 1.0;
            return t * t * (3.0 - 2.0 * t);
        }

        /// <summary>Contribution of a ridge or valley line: a bump across the line, tapering along it.</summary>
        static double Segment(Feature f, double u, double v)
        {
            double ax = f.EndU - f.StartU;
            double ay = f.EndV - f.StartV;
            double lengthSquared = ax * ax + ay * ay;
            double s = ((u - f.StartU) * ax + (v - f.StartV) * ay) / lengthSquared;
            if (s < 0.0) s = 0.0;
            if (s > 1.0) s = 1.0;

            double dx = u - (f.StartU + s * ax);
            double dy = v - (f.StartV + s * ay);
            double across = Bump(Math.Sqrt(dx * dx + dy * dy) / f.HalfWidth);
            double along = 1.0 - (1.0 - f.EndFactor) * s;
            return f.Strength * across * along;
        }

        static void Validate(MapFrame frame, MountainSettings s)
        {
            if (!(s.BaseApronFraction > 0.05 && s.BaseApronFraction < 0.5))
                throw new ArgumentOutOfRangeException(nameof(s.BaseApronFraction), s.BaseApronFraction, "Must be between 0.05 and 0.5.");
            if (!(s.BaseRiseMeters >= 0.0))
                throw new ArgumentOutOfRangeException(nameof(s.BaseRiseMeters), s.BaseRiseMeters, "Must be zero or positive.");
            if (!(s.PeakElevationMinMeters < s.PeakElevationMaxMeters) ||
                s.PeakElevationMaxMeters > frame.MaxElevationMeters ||
                s.PeakElevationMinMeters <= frame.MinElevationMeters + s.BaseRiseMeters)
                throw new ArgumentOutOfRangeException(nameof(s.PeakElevationMaxMeters),
                    "Peak range must lie above the base apron and within the frame's elevation range.");
            if (!(s.DetailAmplitudeMeters >= 0.0 && s.DetailAmplitudeMeters <= 50.0))
                throw new ArgumentOutOfRangeException(nameof(s.DetailAmplitudeMeters), s.DetailAmplitudeMeters, "Must be between 0 and 50 m.");
            if (!(s.DetailWavelengthMeters >= 4.0 * frame.SampleSpacingMeters && s.DetailWavelengthMeters <= frame.SizeMeters))
                throw new ArgumentOutOfRangeException(nameof(s.DetailWavelengthMeters), s.DetailWavelengthMeters,
                    "Must be at least four sample spacings and at most the map size.");
            if (s.DetailOctaves < 1 || s.DetailOctaves > 6 ||
                s.DetailWavelengthMeters / Pow2(s.DetailOctaves - 1) < 2.0 * frame.SampleSpacingMeters)
                throw new ArgumentOutOfRangeException(nameof(s.DetailOctaves), s.DetailOctaves,
                    "Must be 1–6, and the finest octave's wavelength must be at least two sample spacings.");
        }
    }
}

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
        public double PeakElevationMinMeters { get; set; } = 940.0;

        public double PeakElevationMaxMeters { get; set; } = 970.0;

        /// <summary>
        /// Approximate largest height of surface detail (bumps, knolls, gullies) added on the slopes, in
        /// meters. 0 turns detail off and reproduces the generator version 1 landforms.
        /// </summary>
        public double DetailAmplitudeMeters { get; set; } = 15.0;

        /// <summary>Wavelength of the coarsest detail octave; each further octave halves it.</summary>
        public double DetailWavelengthMeters { get; set; } = 256.0;

        /// <summary>Number of detail octaves (each with half the wavelength and amplitude of the previous).</summary>
        public int DetailOctaves { get; set; } = 3;

        /// <summary>
        /// Level a pad on the base apron for the starter lodge, lower station and lot. False reproduces the
        /// generator version 2 terrain (and, with no detail, version 1).
        /// </summary>
        public bool ReserveBase { get; set; } = true;

        public BaseSiteSettings Base { get; set; } = new BaseSiteSettings();
    }

    /// <summary>A generated mountain and the layout facts later steps rely on.</summary>
    public sealed class GeneratedMountain
    {
        internal GeneratedMountain(HeightField field, int seed, MapPoint summit, double peakElevation,
            IReadOnlyList<MapPoint> ridgeEnds, IReadOnlyList<MapPoint> valleyEnds, BaseSite baseSite,
            int generatorVersion = MountainGenerator.Version, bool isDemo = false)
        {
            GeneratorVersion = generatorVersion;
            IsDemo = isDemo;
            BaseSite = baseSite;
            Field = field;
            Seed = seed;
            Summit = summit;
            PeakElevationMeters = peakElevation;
            RidgeEnds = ridgeEnds;
            ValleyEnds = valleyEnds;
        }

        public HeightField Field { get; }
        public int Seed { get; }

        /// <summary>Version of the generator that made the field: <see cref="MountainGenerator.Version"/>, or <see cref="DemoMountain.Version"/> for the demo map.</summary>
        public int GeneratorVersion { get; }

        /// <summary>True for the hand-modeled demo mountain (<see cref="DemoMountain"/>), false for a seeded mountain.</summary>
        public bool IsDemo { get; }

        /// <summary>Planned summit position (the highest sample lies on or next to it).</summary>
        public MapPoint Summit { get; }

        /// <summary>Elevation of the highest sample.</summary>
        public double PeakElevationMeters { get; }

        /// <summary>Southern end of each ridge; ridges run from <see cref="Summit"/> to these points.</summary>
        public IReadOnlyList<MapPoint> RidgeEnds { get; }

        /// <summary>Southern end of each valley between neighboring ridges.</summary>
        public IReadOnlyList<MapPoint> ValleyEnds { get; }

        public int RidgeCount => RidgeEnds.Count;

        /// <summary>The reserved base area, or null when <see cref="MountainSettings.ReserveBase"/> is false.</summary>
        public BaseSite BaseSite { get; }

        /// <summary>Gentle ground kept for the reservoir (M10): the demo map has one, a seeded mountain none.</summary>
        public MapPoint? ReservoirAt => IsDemo ? DemoMountain.ReservoirAt : (MapPoint?)null;
    }

    /// <summary>
    /// Generates the large landforms of the mountain from a seed: a summit massif in the north,
    /// two or three ridges radiating south with valleys between them, and a gentle base apron
    /// along the southern edge, bounded surface detail on the slopes and a level base pad.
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
        /// <summary>
        /// 1: landforms only (Step 1.3). 2: adds bounded surface detail (Step 1.4).
        /// 3: adds the reserved base pad (Step 1.5).
        /// 4: peak 940–970 m (was 1,060–1,090), summit further north, valleys fade in below the summit
        /// (M1 gate: a downhill corridor without double-diamond terrain).
        /// 5: level ground for a very large parking lot below the base pad; the pad is as high as the middle of it all.
        /// </summary>
        public const int Version = 5;

        sealed class Feature
        {
            public double StartU, StartV, EndU, EndV, HalfWidth, Strength, EndFactor, FadeIn;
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
            double summitV = 0.90 + random.Range(-0.02, 0.02);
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
                    // Start well below the summit (and fade in, see Segment) so no step forms under the peak.
                    StartU = summitU + 0.35 * (endU - summitU), StartV = summitV - 0.20,
                    EndU = endU, EndV = valleyEndV,
                    HalfWidth = random.Range(0.07, 0.10),
                    Strength = random.Range(0.12, 0.18),
                    EndFactor = 0.6,
                    FadeIn = 0.3,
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

            var baseSite = settings.ReserveBase
                ? ReserveBase(frame, settings.Base, field, summitU * frame.SizeMeters, (apron - 0.05) * frame.SizeMeters, valleyEnds)
                : null;

            return new GeneratedMountain(field, settings.Seed,
                new MapPoint(summitU * frame.SizeMeters, summitV * frame.SizeMeters),
                field.GetAtIndex(peakIndex), ridgeEnds, valleyEnds, baseSite);
        }

        /// <summary>
        /// Levels the base pad (see <see cref="LevelPad"/>) with the lower station at the foot of the valley closest
        /// to the summit's east position, where runs come back down. The pad's north edge sits where the mountain
        /// begins to rise out of the apron.
        /// </summary>
        static BaseSite ReserveBase(MapFrame frame, BaseSiteSettings s, HeightField field, double summitEast, double northEdge,
            IReadOnlyList<MapPoint> valleyEnds)
        {
            double centerEast = summitEast;
            double best = double.MaxValue;
            foreach (var end in valleyEnds)
            {
                double d = Math.Abs(end.East - summitEast);
                if (d < best)
                {
                    best = d;
                    centerEast = end.East;
                }
            }

            return LevelPad(frame, s, field, centerEast, northEdge, layout => layout.Whole.Center);
        }

        /// <summary>
        /// Levels the base pad and the ground below it with the lower station centered on <paramref name="stationEast"/> and
        /// the pad's north edge at <paramref name="northEdge"/>, shifting everything east or west if it would not fit in the map.
        /// On the level ground every sample is set to the pad elevation (the height at the sample nearest
        /// <paramref name="reference"/>: the middle of it all cuts and fills the least); across
        /// the blend ring the terrain eases back to its natural height with a smoothstep, wide enough to add at most
        /// MaxBlendGrade. Heights stay between the pad elevation and the natural height, so elevation limits hold.
        /// </summary>
        internal static BaseSite LevelPad(MapFrame frame, BaseSiteSettings s, HeightField field, double stationEast, double northEdge, Func<BaseSite.Layout, MapPoint> reference)
        {
            double centerEast = stationEast;

            // Keep the pad and its narrowest blend ring inside the map: shift the whole row if needed.
            var plan = BaseSite.Plan(s, centerEast, northEdge);
            var whole = plan.Whole;
            if (whole.WidthEast + 2.0 * s.MinBlendMeters > frame.SizeMeters || whole.MinNorth < s.MinBlendMeters)
                throw new ArgumentOutOfRangeException(nameof(MountainSettings.Base), "The base pad does not fit on the base apron.");
            double shift = 0.0;
            if (whole.MinEast < s.MinBlendMeters) shift = s.MinBlendMeters - whole.MinEast;
            else if (whole.MaxEast > frame.SizeMeters - s.MinBlendMeters) shift = frame.SizeMeters - s.MinBlendMeters - whole.MaxEast;
            if (shift != 0.0) plan = BaseSite.Plan(s, centerEast + shift, northEdge);

            float padElevation = field[frame.NearestSample(reference(plan))];
            double Away(MapPoint p) => Math.Min(plan.Pad.DistanceTo(p), plan.LowerGround.DistanceTo(p));

            int n = frame.SamplesPerSide;
            double spacing = frame.SampleSpacingMeters;
            double maxDelta = 0.0;
            for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                var point = new MapPoint(c * spacing, r * spacing);
                if (Away(point) > 0.0) continue;
                double delta = Math.Abs(field[new GridCoord(c, r)] - padElevation);
                if (delta > maxDelta) maxDelta = delta;
            }

            // Smoothstep's steepest slope is 1.5 / width, applied to at most maxDelta of height change.
            double blend = Math.Max(s.MinBlendMeters, 1.5 * maxDelta / s.MaxBlendGrade);
            for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                var point = new MapPoint(c * spacing, r * spacing);
                double d = Away(point);
                if (d >= blend) continue;
                var sample = new GridCoord(c, r);
                if (d == 0.0)
                {
                    field[sample] = padElevation;
                    continue;
                }

                double weight = 1.0 - SmoothStep(0.0, blend, d);
                double h = field[sample];
                field[sample] = (float)(h + (padElevation - h) * weight);
            }

            return new BaseSite(plan.Pad, plan.LowerGround, padElevation, blend, plan.Station, plan.Lodge, plan.Lot);
        }

        /// <summary>Smooth bump: 1 at t = 0, falling to 0 at |t| ≥ 1 with zero slope at both ends.</summary>
        internal static double Bump(double t)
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

        internal static double SmoothStep(double edge0, double edge1, double x)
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
            if (f.FadeIn > 0.0) along *= SmoothStep(0.0, f.FadeIn, s); // valleys deepen gradually from their head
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
            if (s.Base == null) throw new ArgumentNullException(nameof(s.Base));
            BaseSite.Validate(s.Base);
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

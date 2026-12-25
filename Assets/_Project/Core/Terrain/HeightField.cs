using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>
    /// The sampled terrain: one elevation (meters above sea level) per <see cref="MapFrame"/> sample,
    /// stored row-major in the frame's index order. This is the simulation's terrain; display meshes
    /// are derived from it and never written back.
    /// </summary>
    /// <remarks>Heights are stored as <see cref="float"/> (about 0.1 mm resolution at 1,100 m).</remarks>
    public sealed class HeightField
    {
        readonly float[] _heights;

        public HeightField(MapFrame frame, float initialElevationMeters)
        {
            Frame = frame ?? throw new ArgumentNullException(nameof(frame));
            RequireFinite(initialElevationMeters);
            _heights = new float[frame.SampleCount];
            Fill(initialElevationMeters);
        }

        /// <summary>
        /// Development fixture: a flat field at one elevation. Stands in for generated terrain until
        /// Step 1.3 (seeded peaks, ridges and valleys).
        /// </summary>
        public static HeightField Flat(MapFrame frame, float elevationMeters) => new HeightField(frame, elevationMeters);

        public MapFrame Frame { get; }

        public int SampleCount => _heights.Length;

        public float this[GridCoord sample]
        {
            get => _heights[Frame.ToIndex(sample)];
            set
            {
                RequireFinite(value);
                _heights[Frame.ToIndex(sample)] = value;
            }
        }

        public float GetAtIndex(int index) => _heights[index];

        public void SetAtIndex(int index, float elevationMeters)
        {
            RequireFinite(elevationMeters);
            _heights[index] = elevationMeters;
        }

        public void Fill(float elevationMeters)
        {
            RequireFinite(elevationMeters);
            for (int i = 0; i < _heights.Length; i++)
            {
                _heights[i] = elevationMeters;
            }
        }

        /// <summary>
        /// FNV-1a 64-bit hash of every height's bit pattern, in index order. Equal checksums mean
        /// bit-identical terrain (barring a hash collision).
        /// </summary>
        public ulong ComputeChecksum()
        {
            unchecked
            {
                ulong hash = 14695981039346656037UL;
                foreach (float height in _heights)
                {
                    int bits = BitConverter.SingleToInt32Bits(height);
                    for (int shift = 0; shift < 32; shift += 8)
                    {
                        hash ^= (byte)(bits >> shift);
                        hash *= 1099511628211UL;
                    }
                }

                return hash;
            }
        }

        /// <summary>World position of a sample, including its elevation.</summary>
        public WorldPosition SampleWorldPosition(GridCoord sample) =>
            Frame.MapToWorld(Frame.SampleToMap(sample), this[sample]);

        /// <summary>
        /// Surface normal at a sample from the height gradient: central differences inside the map,
        /// one-sided differences on its edges. Exact for planar terrain. Neighbors are read across
        /// chunk boundaries, so adjacent display chunks get identical edge normals.
        /// </summary>
        public Vector3d NormalAt(GridCoord sample)
        {
            int last = Frame.IntervalsPerSide;
            int c = sample.Column;
            int r = sample.Row;
            double spacing = Frame.SampleSpacingMeters;

            int west = c > 0 ? c - 1 : c;
            int east = c < last ? c + 1 : c;
            int south = r > 0 ? r - 1 : r;
            int north = r < last ? r + 1 : r;

            double dhdx = (this[new GridCoord(east, r)] - (double)this[new GridCoord(west, r)]) / ((east - west) * spacing);
            double dhdz = (this[new GridCoord(c, north)] - (double)this[new GridCoord(c, south)]) / ((north - south) * spacing);

            return new Vector3d(-dhdx, 1.0, -dhdz).Normalized();
        }

        static void RequireFinite(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Elevation must be finite.");
            }
        }
    }
}

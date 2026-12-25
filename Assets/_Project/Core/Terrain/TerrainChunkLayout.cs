using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>
    /// One display chunk: a rectangle of sample intervals. Its vertices are the samples from
    /// (FirstColumn, FirstRow) to (FirstColumn + Columns, FirstRow + Rows) inclusive, so neighboring
    /// chunks share their boundary row or column of samples.
    /// </summary>
    public readonly struct TerrainChunk : IEquatable<TerrainChunk>
    {
        public readonly int ChunkX;
        public readonly int ChunkZ;
        public readonly int FirstColumn;
        public readonly int FirstRow;
        public readonly int Columns;
        public readonly int Rows;

        public TerrainChunk(int chunkX, int chunkZ, int firstColumn, int firstRow, int columns, int rows)
        {
            ChunkX = chunkX;
            ChunkZ = chunkZ;
            FirstColumn = firstColumn;
            FirstRow = firstRow;
            Columns = columns;
            Rows = rows;
        }

        public int LastColumn => FirstColumn + Columns;
        public int LastRow => FirstRow + Rows;
        public int VertexColumns => Columns + 1;
        public int VertexRows => Rows + 1;
        public int VertexCount => VertexColumns * VertexRows;
        public int TriangleCount => Columns * Rows * 2;

        public bool Equals(TerrainChunk other) =>
            ChunkX == other.ChunkX && ChunkZ == other.ChunkZ && FirstColumn == other.FirstColumn &&
            FirstRow == other.FirstRow && Columns == other.Columns && Rows == other.Rows;

        public override bool Equals(object obj) => obj is TerrainChunk other && Equals(other);
        public override int GetHashCode() => (ChunkX, ChunkZ, FirstColumn, FirstRow, Columns, Rows).GetHashCode();
        public override string ToString() => $"Chunk({ChunkX}, {ChunkZ})";
    }

    /// <summary>
    /// Splits a <see cref="MapFrame"/>'s sample grid into display chunks of up to
    /// <see cref="ChunkIntervals"/> × <see cref="ChunkIntervals"/> intervals. When the grid does not
    /// divide evenly, the last chunk in each direction is smaller.
    /// </summary>
    public sealed class TerrainChunkLayout
    {
        /// <summary>50 intervals: 10 × 10 chunks of 51 × 51 vertices on the default map.</summary>
        public const int DefaultChunkIntervals = 50;

        /// <summary>Largest chunk whose vertices still fit a 16-bit index buffer (255 × 255 = 65,025).</summary>
        public const int MaxChunkIntervals = 254;

        readonly TerrainChunk[] _chunks;

        public TerrainChunkLayout(MapFrame frame, int chunkIntervals = DefaultChunkIntervals)
        {
            Frame = frame ?? throw new ArgumentNullException(nameof(frame));
            if (chunkIntervals < 1 || chunkIntervals > MaxChunkIntervals)
            {
                throw new ArgumentOutOfRangeException(nameof(chunkIntervals), chunkIntervals,
                    $"Chunk size must be between 1 and {MaxChunkIntervals} intervals.");
            }

            ChunkIntervals = chunkIntervals;
            ChunksPerSide = (frame.IntervalsPerSide + chunkIntervals - 1) / chunkIntervals;

            _chunks = new TerrainChunk[ChunksPerSide * ChunksPerSide];
            for (int z = 0; z < ChunksPerSide; z++)
            {
                for (int x = 0; x < ChunksPerSide; x++)
                {
                    int firstColumn = x * chunkIntervals;
                    int firstRow = z * chunkIntervals;
                    _chunks[z * ChunksPerSide + x] = new TerrainChunk(x, z, firstColumn, firstRow,
                        Math.Min(chunkIntervals, frame.IntervalsPerSide - firstColumn),
                        Math.Min(chunkIntervals, frame.IntervalsPerSide - firstRow));
                }
            }
        }

        public MapFrame Frame { get; }
        public int ChunkIntervals { get; }
        public int ChunksPerSide { get; }
        public int ChunkCount => _chunks.Length;

        /// <summary>Chunks in row-major order from the south-west corner.</summary>
        public IReadOnlyList<TerrainChunk> Chunks => _chunks;

        public TerrainChunk GetChunk(int chunkX, int chunkZ)
        {
            if (chunkX < 0 || chunkX >= ChunksPerSide || chunkZ < 0 || chunkZ >= ChunksPerSide)
            {
                throw new ArgumentOutOfRangeException(nameof(chunkX), $"Chunk ({chunkX}, {chunkZ}) is outside the layout.");
            }

            return _chunks[chunkZ * ChunksPerSide + chunkX];
        }
    }
}

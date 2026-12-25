using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>
    /// Engine-free display geometry for one chunk. Arrays use the layout Unity's <c>Mesh</c> expects:
    /// positions and normals are interleaved x, y, z floats; triangles are vertex indices.
    /// </summary>
    public sealed class ChunkMeshData
    {
        internal ChunkMeshData(TerrainChunk chunk, WorldPosition origin, float[] positions, float[] normals, int[] triangles)
        {
            Chunk = chunk;
            Origin = origin;
            Positions = positions;
            Normals = normals;
            Triangles = triangles;
        }

        public TerrainChunk Chunk { get; }

        /// <summary>World position of the chunk's south-west sample at elevation 0. Positions are relative to it.</summary>
        public WorldPosition Origin { get; }

        /// <summary>Chunk-local vertex positions (x, y, z per vertex). Y is the absolute elevation.</summary>
        public float[] Positions { get; }

        /// <summary>Unit surface normals (x, y, z per vertex), computed from the full height field.</summary>
        public float[] Normals { get; }

        /// <summary>Three vertex indices per triangle, clockwise when seen from above (Unity front faces).</summary>
        public int[] Triangles { get; }

        public int VertexCount => Positions.Length / 3;

        /// <summary>Vertex index of the sample at (column, row) offsets inside the chunk.</summary>
        public int VertexIndex(int columnOffset, int rowOffset) => rowOffset * Chunk.VertexColumns + columnOffset;

        public Vector3d LocalPosition(int vertex) =>
            new Vector3d(Positions[vertex * 3], Positions[vertex * 3 + 1], Positions[vertex * 3 + 2]);

        public Vector3d Normal(int vertex) =>
            new Vector3d(Normals[vertex * 3], Normals[vertex * 3 + 1], Normals[vertex * 3 + 2]);

        /// <summary>World position of a vertex (origin + local position).</summary>
        public WorldPosition WorldPositionOf(int vertex)
        {
            var local = LocalPosition(vertex);
            return new WorldPosition(Origin.X + local.X, local.Y, Origin.Z + local.Z);
        }
    }

    /// <summary>Builds <see cref="ChunkMeshData"/> from a <see cref="HeightField"/>.</summary>
    public static class ChunkMeshBuilder
    {
        /// <remarks>
        /// Vertices are row-major inside the chunk (row offset × VertexColumns + column offset). Each
        /// quad a(i, j), b(i+1, j), c(i, j+1), d(i+1, j+1) becomes triangles (a, c, b) and (c, d, b),
        /// whose cross product points up, i.e. clockwise from above.
        /// </remarks>
        public static ChunkMeshData Build(HeightField field, TerrainChunk chunk)
        {
            if (field == null)
            {
                throw new ArgumentNullException(nameof(field));
            }

            var frame = field.Frame;
            if (!frame.IsValidSample(new GridCoord(chunk.FirstColumn, chunk.FirstRow)) ||
                !frame.IsValidSample(new GridCoord(chunk.LastColumn, chunk.LastRow)) ||
                chunk.Columns < 1 || chunk.Rows < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(chunk), chunk, "Chunk lies outside the height field.");
            }

            var originSample = new GridCoord(chunk.FirstColumn, chunk.FirstRow);
            var originMap = frame.SampleToMap(originSample);
            var origin = frame.MapToWorld(originMap, 0.0);

            var positions = new float[chunk.VertexCount * 3];
            var normals = new float[chunk.VertexCount * 3];
            int v = 0;
            for (int j = 0; j <= chunk.Rows; j++)
            {
                for (int i = 0; i <= chunk.Columns; i++, v++)
                {
                    var sample = new GridCoord(chunk.FirstColumn + i, chunk.FirstRow + j);
                    var world = field.SampleWorldPosition(sample);
                    positions[v * 3] = (float)(world.X - origin.X);
                    positions[v * 3 + 1] = (float)world.Y;
                    positions[v * 3 + 2] = (float)(world.Z - origin.Z);

                    var normal = field.NormalAt(sample);
                    normals[v * 3] = (float)normal.X;
                    normals[v * 3 + 1] = (float)normal.Y;
                    normals[v * 3 + 2] = (float)normal.Z;
                }
            }

            var triangles = new int[chunk.TriangleCount * 3];
            int t = 0;
            int stride = chunk.VertexColumns;
            for (int j = 0; j < chunk.Rows; j++)
            {
                for (int i = 0; i < chunk.Columns; i++)
                {
                    int a = j * stride + i;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;

                    triangles[t++] = a;
                    triangles[t++] = c;
                    triangles[t++] = b;

                    triangles[t++] = c;
                    triangles[t++] = d;
                    triangles[t++] = b;
                }
            }

            return new ChunkMeshData(chunk, origin, positions, normals, triangles);
        }
    }
}

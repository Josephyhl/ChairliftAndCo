using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 1.2: sampled grid dimensions, chunk layout, winding, indices and shared edges.</summary>
    public class TerrainMeshTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        /// <summary>A tilted plane: 0.1 m rise per meter east, 0.05 per meter north.</summary>
        static HeightField TiltedPlane(MapFrame frame)
        {
            var field = new HeightField(frame, 0f);
            for (int index = 0; index < field.SampleCount; index++)
            {
                var map = frame.SampleToMap(frame.FromIndex(index));
                field.SetAtIndex(index, (float)(400.0 + 0.1 * map.East + 0.05 * map.North));
            }

            return field;
        }

        /// <summary>Uneven terrain, so shared-edge checks cannot pass by symmetry.</summary>
        static HeightField Bumpy(MapFrame frame)
        {
            var field = new HeightField(frame, 0f);
            for (int index = 0; index < field.SampleCount; index++)
            {
                var map = frame.SampleToMap(frame.FromIndex(index));
                field.SetAtIndex(index, (float)(600.0 + 80.0 * Math.Sin(map.East * 0.013) * Math.Cos(map.North * 0.009) + 0.02 * map.North));
            }

            return field;
        }

        // Grid

        [Test]
        public void FlatFixture_HasOneSamplePerGridPoint()
        {
            var field = HeightField.Flat(Frame, 400f);

            Assert.AreEqual(251_001, field.SampleCount);
            for (int i = 0; i < field.SampleCount; i++)
            {
                if (field.GetAtIndex(i) != 400f)
                {
                    Assert.Fail($"Sample {i} is {field.GetAtIndex(i)}");
                }
            }
        }

        [Test]
        public void HeightField_IndexerAndIndexAgree()
        {
            var field = HeightField.Flat(Frame, 400f);
            var sample = new GridCoord(17, 233);

            field[sample] = 812.5f;

            Assert.AreEqual(812.5f, field.GetAtIndex(Frame.ToIndex(sample)));
            Assert.AreEqual(new WorldPosition(17 * 4 - 1000, 812.5, 233 * 4 - 1000), field.SampleWorldPosition(sample));
        }

        [Test]
        public void HeightField_RejectsInvalidValuesAndSamples()
        {
            var field = HeightField.Flat(Frame, 400f);

            Assert.Throws<ArgumentOutOfRangeException>(() => field[new GridCoord(0, 0)] = float.NaN);
            Assert.Throws<ArgumentOutOfRangeException>(() => field.SetAtIndex(0, float.PositiveInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = field[new GridCoord(501, 0)]);
            Assert.Throws<ArgumentOutOfRangeException>(() => HeightField.Flat(Frame, float.NaN));
        }

        // Layout

        [Test]
        public void DefaultLayout_IsTenByTenChunksOf51Vertices()
        {
            var layout = new TerrainChunkLayout(Frame);

            Assert.AreEqual(10, layout.ChunksPerSide);
            Assert.AreEqual(100, layout.ChunkCount);
            foreach (var chunk in layout.Chunks)
            {
                Assert.AreEqual(50, chunk.Columns);
                Assert.AreEqual(50, chunk.Rows);
                Assert.AreEqual(51 * 51, chunk.VertexCount);
                Assert.AreEqual(5000, chunk.TriangleCount);
            }
        }

        [TestCase(50)]
        [TestCase(64)] // 500 = 7 * 64 + 52: last chunk is smaller
        [TestCase(254)]
        [TestCase(1)]
        public void Layout_CoversEveryIntervalExactlyOnce(int chunkIntervals)
        {
            var layout = new TerrainChunkLayout(Frame, chunkIntervals);
            var covered = new int[Frame.IntervalsPerSide, Frame.IntervalsPerSide];

            foreach (var chunk in layout.Chunks)
            {
                for (int r = chunk.FirstRow; r < chunk.LastRow; r++)
                for (int c = chunk.FirstColumn; c < chunk.LastColumn; c++)
                {
                    covered[c, r]++;
                }
            }

            foreach (int count in covered)
            {
                Assert.AreEqual(1, count);
            }

            var last = layout.GetChunk(layout.ChunksPerSide - 1, layout.ChunksPerSide - 1);
            Assert.AreEqual(Frame.IntervalsPerSide, last.LastColumn);
            Assert.AreEqual(Frame.IntervalsPerSide, last.LastRow);
        }

        [Test]
        public void Layout_UnevenSplitShrinksLastChunk()
        {
            var layout = new TerrainChunkLayout(Frame, 64);

            Assert.AreEqual(8, layout.ChunksPerSide);
            Assert.AreEqual(64, layout.GetChunk(6, 0).Columns);
            Assert.AreEqual(52, layout.GetChunk(7, 0).Columns);
            Assert.AreEqual(53 * 65, layout.GetChunk(7, 0).VertexCount);
        }

        [Test]
        public void Layout_RejectsInvalidChunkSizes()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainChunkLayout(Frame, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainChunkLayout(Frame, TerrainChunkLayout.MaxChunkIntervals + 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainChunkLayout(Frame).GetChunk(10, 0));
        }

        // Mesh data

        [Test]
        public void ChunkMesh_HasExpectedDimensionsAndValidIndices()
        {
            var field = Bumpy(Frame);
            foreach (var chunk in new TerrainChunkLayout(Frame, 64).Chunks)
            {
                var data = ChunkMeshBuilder.Build(field, chunk);

                Assert.AreEqual(chunk.VertexCount, data.VertexCount, chunk.ToString());
                Assert.AreEqual(chunk.VertexCount * 3, data.Normals.Length);
                Assert.AreEqual(chunk.TriangleCount * 3, data.Triangles.Length);
                Assert.LessOrEqual(data.VertexCount, ushort.MaxValue, "Fits a 16-bit index buffer.");
                Assert.IsTrue(data.Triangles.All(i => i >= 0 && i < data.VertexCount), chunk.ToString());

                var used = new HashSet<int>(data.Triangles);
                Assert.AreEqual(data.VertexCount, used.Count, "Every vertex belongs to a triangle.");
            }
        }

        [Test]
        public void ChunkMesh_TrianglesFaceUpAndAreNotDegenerate()
        {
            foreach (var field in new[] { HeightField.Flat(Frame, 400f), TiltedPlane(Frame), Bumpy(Frame) })
            {
                var data = ChunkMeshBuilder.Build(field, new TerrainChunkLayout(Frame).GetChunk(3, 7));
                for (int t = 0; t < data.Triangles.Length; t += 3)
                {
                    var a = data.LocalPosition(data.Triangles[t]);
                    var b = data.LocalPosition(data.Triangles[t + 1]);
                    var c = data.LocalPosition(data.Triangles[t + 2]);
                    var cross = Vector3d.Cross(b - a, c - a);

                    if (cross.Y <= 0)
                    {
                        Assert.Fail($"Triangle {t / 3} winds the wrong way: normal {cross}");
                    }

                    Assert.AreEqual(16.0, cross.Y, 1e-9, "Each triangle covers half a 4 m x 4 m cell: projected cross product = 2 x 8 m².");
                }
            }
        }

        [Test]
        public void ChunkMesh_FirstQuadUsesDocumentedOrder()
        {
            var data = ChunkMeshBuilder.Build(HeightField.Flat(Frame, 400f), new TerrainChunkLayout(Frame).GetChunk(0, 0));

            // a = (0,0) -> 0, b = (1,0) -> 1, c = (0,1) -> 51, d = (1,1) -> 52
            CollectionAssert.AreEqual(new[] { 0, 51, 1, 51, 52, 1 }, data.Triangles.Take(6).ToArray());
        }

        [Test]
        public void ChunkMesh_VerticesMatchHeightFieldSamples()
        {
            var field = Bumpy(Frame);
            var layout = new TerrainChunkLayout(Frame);
            var chunk = layout.GetChunk(9, 4);
            var data = ChunkMeshBuilder.Build(field, chunk);

            Assert.AreEqual(new WorldPosition(9 * 200 - 1000, 0, 4 * 200 - 1000), data.Origin);
            for (int j = 0; j <= chunk.Rows; j++)
            for (int i = 0; i <= chunk.Columns; i++)
            {
                var sample = new GridCoord(chunk.FirstColumn + i, chunk.FirstRow + j);
                var expected = field.SampleWorldPosition(sample);
                var actual = data.WorldPositionOf(data.VertexIndex(i, j));
                Assert.AreEqual(expected.X, actual.X);
                Assert.AreEqual((float)expected.Y, (float)actual.Y);
                Assert.AreEqual(expected.Z, actual.Z);
            }
        }

        [Test]
        public void AdjacentChunks_ShareIdenticalEdgeVertices()
        {
            var field = Bumpy(Frame);
            var layout = new TerrainChunkLayout(Frame, 64);
            var meshes = layout.Chunks.ToDictionary(c => (c.ChunkX, c.ChunkZ), c => ChunkMeshBuilder.Build(field, c));
            int checkedPairs = 0;

            foreach (var chunk in layout.Chunks)
            {
                var data = meshes[(chunk.ChunkX, chunk.ChunkZ)];

                if (chunk.ChunkX + 1 < layout.ChunksPerSide)
                {
                    var east = meshes[(chunk.ChunkX + 1, chunk.ChunkZ)];
                    for (int j = 0; j <= chunk.Rows; j++)
                    {
                        AssertSameVertex(data, data.VertexIndex(chunk.Columns, j), east, east.VertexIndex(0, j));
                    }

                    checkedPairs++;
                }

                if (chunk.ChunkZ + 1 < layout.ChunksPerSide)
                {
                    var north = meshes[(chunk.ChunkX, chunk.ChunkZ + 1)];
                    for (int i = 0; i <= chunk.Columns; i++)
                    {
                        AssertSameVertex(data, data.VertexIndex(i, chunk.Rows), north, north.VertexIndex(i, 0));
                    }

                    checkedPairs++;
                }
            }

            Assert.AreEqual(2 * 8 * 7, checkedPairs);
        }

        static void AssertSameVertex(ChunkMeshData a, int va, ChunkMeshData b, int vb)
        {
            var pa = a.WorldPositionOf(va);
            var pb = b.WorldPositionOf(vb);
            if (pa != pb || a.Normal(va) != b.Normal(vb))
            {
                Assert.Fail($"{a.Chunk} vertex {va} {pa} n{a.Normal(va)} differs from {b.Chunk} vertex {vb} {pb} n{b.Normal(vb)}");
            }
        }

        // Normals

        [Test]
        public void Normals_FlatTerrainPointsStraightUp()
        {
            var data = ChunkMeshBuilder.Build(HeightField.Flat(Frame, 400f), new TerrainChunkLayout(Frame).GetChunk(0, 0));
            for (int v = 0; v < data.VertexCount; v++)
            {
                Assert.AreEqual(Vector3d.Up, data.Normal(v));
            }
        }

        [Test]
        public void Normals_TiltedPlaneIsExactEverywhereIncludingMapEdges()
        {
            var field = TiltedPlane(Frame);
            var expected = new Vector3d(-0.1, 1, -0.05).Normalized();

            foreach (var sample in new[] { new GridCoord(0, 0), new GridCoord(500, 500), new GridCoord(250, 0), new GridCoord(37, 412) })
            {
                var n = field.NormalAt(sample);
                Assert.AreEqual(expected.X, n.X, 1e-4, sample.ToString());
                Assert.AreEqual(expected.Y, n.Y, 1e-4, sample.ToString());
                Assert.AreEqual(expected.Z, n.Z, 1e-4, sample.ToString());
            }
        }

        [Test]
        public void Build_RejectsChunkOutsideField()
        {
            var field = HeightField.Flat(Frame, 400f);
            Assert.Throws<ArgumentOutOfRangeException>(() => ChunkMeshBuilder.Build(field, new TerrainChunk(0, 0, 480, 0, 50, 50)));
            Assert.Throws<ArgumentNullException>(() => ChunkMeshBuilder.Build(null, new TerrainChunk(0, 0, 0, 0, 1, 1)));
        }
    }
}

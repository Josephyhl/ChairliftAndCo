using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Terrain;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Unity side of Step 1.2: Mesh conversion and chunk objects.</summary>
    public class TerrainViewTests
    {
        GameObject _go;

        [SetUp]
        public void SetUp() => _go = new GameObject("TerrainViewTest");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_go);

        [Test]
        public void MeshFactory_CopiesGeometryWith16BitIndices()
        {
            var field = HeightField.Flat(MapFrame.Default, 400f);
            var data = ChunkMeshBuilder.Build(field, new TerrainChunkLayout(MapFrame.Default).GetChunk(2, 5));

            var mesh = TerrainMeshFactory.CreateMesh(data);
            try
            {
                Assert.AreEqual(2601, mesh.vertexCount);
                Assert.AreEqual(IndexFormat.UInt16, mesh.indexFormat);
                CollectionAssert.AreEqual(data.Triangles, mesh.triangles);
                Assert.AreEqual(new Vector3(0, 400, 0), mesh.vertices[0]);
                Assert.AreEqual(new Vector3(200, 400, 200), mesh.vertices[2600]);
                Assert.AreEqual(new Vector3(100, 400, 100), mesh.bounds.center);
                Assert.AreEqual(new Vector3(200, 0, 200), mesh.bounds.size);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void UnityRecalculatedNormals_AgreeThatTrianglesFaceUp()
        {
            var data = ChunkMeshBuilder.Build(HeightField.Flat(MapFrame.Default, 400f), new TerrainChunkLayout(MapFrame.Default).GetChunk(0, 0));
            var mesh = TerrainMeshFactory.CreateMesh(data);
            try
            {
                mesh.RecalculateNormals();
                Assert.IsTrue(mesh.normals.All(n => Vector3.Dot(n, Vector3.up) > 0.999f),
                    "Unity treats the triangles as front-facing from above.");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Build_CreatesOneUnsavedChildPerChunkAtItsOrigin()
        {
            var view = _go.AddComponent<TerrainView>();

            view.Build(HeightField.Flat(MapFrame.Default, 400f));

            Assert.AreEqual(100, view.ChunkObjects.Count);
            Assert.AreEqual(100, _go.transform.childCount);
            var chunk = view.ChunkObjects.Single(c => c.name == "Chunk 9,4");
            Assert.AreEqual(new Vector3(800, 0, -200), chunk.transform.position);
            Assert.AreEqual(HideFlags.DontSave, chunk.hideFlags);
            Assert.AreEqual(2601, chunk.GetComponent<MeshFilter>().sharedMesh.vertexCount);
            Assert.IsNotNull(chunk.GetComponent<MeshRenderer>());
        }

        [Test]
        public void Rebuild_ReplacesChunksWithoutDuplicates()
        {
            var view = _go.AddComponent<TerrainView>();

            view.Build(HeightField.Flat(MapFrame.Default, 400f));
            view.Build(HeightField.Flat(MapFrame.Default, 500f));

            Assert.AreEqual(100, _go.transform.childCount);
            Assert.AreEqual(500f, view.ChunkObjects[0].GetComponent<MeshFilter>().sharedMesh.vertices[0].y);

            view.Clear();
            Assert.AreEqual(0, _go.transform.childCount);
        }
    }
}

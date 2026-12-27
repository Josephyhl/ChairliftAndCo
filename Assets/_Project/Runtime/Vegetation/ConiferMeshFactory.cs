using ChairliftCo.Core.Vegetation;
using UnityEngine;

namespace ChairliftCo.Runtime.Vegetation
{
    /// <summary>Converts Core <see cref="ConiferMesh"/> data into Unity meshes.</summary>
    public static class ConiferMeshFactory
    {
        /// <summary>Shader for conifers and other flat, vertex-colored props.</summary>
        public const string ShaderName = "ChairliftCo/Faceted Vertex Color";

        public static Mesh CreateMesh(ConiferMesh data)
        {
            int count = data.VertexCount;
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var colors = new Color[count];
            for (int v = 0; v < count; v++)
            {
                int k = 3 * v;
                vertices[v] = new Vector3(data.Positions[k], data.Positions[k + 1], data.Positions[k + 2]);
                normals[v] = new Vector3(data.Normals[k], data.Normals[k + 1], data.Normals[k + 2]);
                colors[v] = new Color(data.Colors[k], data.Colors[k + 1], data.Colors[k + 2], 1f);
            }

            var mesh = new Mesh { name = $"Conifer {data.Variant} ({data.Form})" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);

            // Snow on the boughs is marked in the second UV set: seen from far off, the shader lets it sink into the
            // dark of the forest, where it would otherwise blend with the needles to a flat gray.
            var marks = new Vector2[count];
            for (int t = 0; t < data.TriangleCount; t++)
                if (data.TriangleParts[t] == ConiferPart.Snow)
                    for (int c = 0; c < 3; c++) marks[data.Triangles[3 * t + c]] = new Vector2(0f, -1f);
            mesh.SetUVs(1, marks);
            mesh.SetTriangles(data.Triangles, 0, calculateBounds: true);
            return mesh;
        }
    }
}

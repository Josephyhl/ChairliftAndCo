using System;
using System.Linq;
using ChairliftCo.Core.Vegetation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 2.3: original conifer variations (mesh data).</summary>
    public class ConiferGeneratorTests
    {
        static ConiferMesh[] Library => ConiferGenerator.StandardVariations().ToArray();

        static (float x, float y, float z) P(ConiferMesh m, int v) => (m.Positions[3 * v], m.Positions[3 * v + 1], m.Positions[3 * v + 2]);

        [Test]
        public void Library_HasSixReproducibleVariationsCyclingThreeForms()
        {
            var a = Library;
            Assert.AreEqual(ConiferGenerator.StandardVariationCount, a.Length);
            for (int v = 0; v < a.Length; v++)
            {
                Assert.AreEqual(v, a[v].Variant);
                Assert.AreEqual((ConiferForm)(v % 3), a[v].Form);
                var again = ConiferGenerator.Generate(v);
                CollectionAssert.AreEqual(a[v].Positions, again.Positions, $"variant {v} positions");
                CollectionAssert.AreEqual(a[v].Colors, again.Colors, $"variant {v} colors");
                CollectionAssert.AreEqual(a[v].Triangles, again.Triangles, $"variant {v} triangles");
            }

            for (int i = 0; i < a.Length; i++)
            for (int j = i + 1; j < a.Length; j++)
            {
                Assert.IsFalse(a[i].Positions.SequenceEqual(a[j].Positions), $"variants {i} and {j} differ");
            }
        }

        [Test]
        public void Meshes_AreLowPolyFlatShadedAndStandOnTheOrigin()
        {
            foreach (var m in Library)
            {
                Assert.That(m.TriangleCount, Is.InRange(60, ConiferGenerator.MaxTriangles), $"variant {m.Variant}");
                Assert.AreEqual(3 * m.TriangleCount, m.VertexCount, "one vertex per triangle corner (flat shading)");
                Assert.AreEqual(m.TriangleCount, m.TriangleParts.Length);

                float minY = float.MaxValue, maxY = float.MinValue;
                for (int v = 0; v < m.VertexCount; v++)
                {
                    minY = Math.Min(minY, P(m, v).y);
                    maxY = Math.Max(maxY, P(m, v).y);
                }

                Assert.AreEqual(0.0, minY, 1e-6, "trunk base on the ground");
                Assert.AreEqual(m.HeightMeters, maxY, 1e-4, "tip at the reported height");
                Assert.That(m.HeightMeters, Is.InRange(9.0, 16.0));
                Assert.That(m.CanopyRadiusMeters, Is.InRange(1.5, 5.0));
            }
        }

        [Test]
        public void FromAfar_ATreeKeepsItsOutlineWithAFewTriangles()
        {
            foreach (var full in Library)
            {
                var simple = ConiferGenerator.GenerateDistant(full.Variant);
                Assert.That(simple.TriangleCount, Is.InRange(12, Math.Min(30, full.TriangleCount / 4)), $"variant {full.Variant}");
                Assert.AreEqual(full.Form, simple.Form);
                Assert.AreEqual(full.HeightMeters, simple.HeightMeters, 1e-9);
                Assert.AreEqual(full.HeightMeters, Enumerable.Range(0, simple.VertexCount).Max(v => P(simple, v).y), 0.02 * full.HeightMeters, "as tall");
                Assert.That(simple.CanopyRadiusMeters, Is.InRange(0.65 * full.CanopyRadiusMeters, 1.02 * full.CanopyRadiusMeters), "about as wide");
                Assert.AreEqual(simple.VertexCount, simple.Snowy.Length);
                Assert.AreEqual(full.VertexCount, full.Snowy.Length);
                for (int t = 0; t < full.TriangleCount; t++)
                    Assert.AreEqual(full.TriangleParts[t] == ConiferPart.Snow, full.Snowy[full.Triangles[3 * t]], "what thaws of the full tree is its snow");
                Assert.IsTrue(simple.Snowy.Any(s => s), "it thaws too");
                CollectionAssert.AreEqual(simple.Positions, ConiferGenerator.GenerateDistant(full.Variant).Positions, "reproducible");
            }
        }

        [Test]
        public void Faces_PointOutwardAndNormalsMatchTheWinding()
        {
            foreach (var m in Library)
            {
                for (int t = 0; t < m.TriangleCount; t++)
                {
                    int i0 = m.Triangles[3 * t], i1 = m.Triangles[3 * t + 1], i2 = m.Triangles[3 * t + 2];
                    var (ax, ay, az) = P(m, i0);
                    var (bx, by, bz) = P(m, i1);
                    var (cx, cy, cz) = P(m, i2);
                    // Unity's front face for (p0, p1, p2) faces cross(p1 − p0, p2 − p0).
                    double nx = (by - ay) * (cz - az) - (bz - az) * (cy - ay);
                    double ny = (bz - az) * (cx - ax) - (bx - ax) * (cz - az);
                    double nz = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
                    double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    Assert.That(length, Is.GreaterThan(1e-6), $"variant {m.Variant} triangle {t} degenerate");
                    nx /= length; ny /= length; nz /= length;

                    for (int k = 0; k < 3; k++)
                    {
                        int v = m.Triangles[3 * t + k];
                        Assert.AreEqual(nx, m.Normals[3 * v], 1e-4);
                        Assert.AreEqual(ny, m.Normals[3 * v + 1], 1e-4);
                        Assert.AreEqual(nz, m.Normals[3 * v + 2], 1e-4);
                    }

                    double ex = (ax + bx + cx) / 3.0, ez = (az + bz + cz) / 3.0; // away from the trunk axis
                    switch (m.TriangleParts[t])
                    {
                        case ConiferPart.Underside:
                            Assert.That(ny, Is.LessThan(0.0), $"variant {m.Variant} triangle {t}: underside faces down");
                            break;
                        case ConiferPart.Snow:
                            Assert.That(ny, Is.GreaterThan(0.0), $"variant {m.Variant} triangle {t}: snow faces up");
                            break;
                        default:
                            Assert.That(nx * ex + nz * ez, Is.GreaterThan(-1e-4), $"variant {m.Variant} triangle {t}: faces outward");
                            break;
                    }
                }
            }
        }

        [Test]
        public void Colors_AreDarkEvergreenWithSnowAndBrownTrunk()
        {
            foreach (var m in Library)
            {
                for (int t = 0; t < m.TriangleCount; t++)
                {
                    int v = m.Triangles[3 * t];
                    float r = m.Colors[3 * v], g = m.Colors[3 * v + 1], b = m.Colors[3 * v + 2];
                    switch (m.TriangleParts[t])
                    {
                        case ConiferPart.Foliage:
                            Assert.That(g, Is.GreaterThan(r).And.GreaterThan(b), "green");
                            Assert.That(0.2126 * r + 0.7152 * g + 0.0722 * b, Is.LessThan(0.2), "dark");
                            break;
                        case ConiferPart.Snow:
                            Assert.That(Math.Min(r, Math.Min(g, b)), Is.GreaterThan(0.8f));
                            break;
                        case ConiferPart.Trunk:
                            Assert.That(r, Is.GreaterThan(g).And.GreaterThan(b), "brown");
                            break;
                    }
                }
            }
        }

        [Test]
        public void Forms_HaveDistinctProportions()
        {
            var a = Library;
            foreach (var m in a)
            {
                double lowestFoliage = Enumerable.Range(0, m.TriangleCount)
                    .Where(t => m.TriangleParts[t] != ConiferPart.Trunk)
                    .SelectMany(t => Enumerable.Range(0, 3).Select(k => (double)P(m, m.Triangles[3 * t + k]).y))
                    .Min();
                double slenderness = m.HeightMeters / (2.0 * m.CanopyRadiusMeters);
                TestContext.WriteLine($"variant {m.Variant} {m.Form}: {m.HeightMeters:0.0} m tall, canopy radius {m.CanopyRadiusMeters:0.0} m, " +
                    $"{m.Tiers} tiers, {m.TriangleCount} triangles, foliage from {lowestFoliage:0.0} m, slenderness {slenderness:0.00}");

                switch (m.Form)
                {
                    case ConiferForm.Slender:
                        Assert.That(m.Tiers, Is.GreaterThanOrEqualTo(5));
                        Assert.That(slenderness, Is.GreaterThan(2.0));
                        break;
                    case ConiferForm.Broad:
                        Assert.That(m.Tiers, Is.InRange(3, 4));
                        Assert.That(slenderness, Is.LessThan(1.8));
                        break;
                    case ConiferForm.Windswept:
                        Assert.That(lowestFoliage, Is.GreaterThan(0.25 * m.HeightMeters), "bare lower trunk");
                        break;
                }
            }

            Assert.That(a.Where(m => m.Form == ConiferForm.Slender).Min(m => m.HeightMeters),
                Is.GreaterThan(a.Where(m => m.Form == ConiferForm.Broad).Max(m => m.HeightMeters)), "slender trees are the tallest");
        }

        [Test]
        public void Canopy_NarrowsTowardTheTip()
        {
            foreach (var m in Library)
            {
                double lower = 0, upper = 0, mid = m.HeightMeters * 0.65;
                for (int v = 0; v < m.VertexCount; v++)
                {
                    var (x, y, z) = P(m, v);
                    double r = Math.Sqrt(x * x + z * z);
                    if (y < mid) lower = Math.Max(lower, r);
                    else upper = Math.Max(upper, r);
                }

                Assert.That(upper, Is.LessThan(0.8 * lower), $"variant {m.Variant}");
            }
        }
    }
}

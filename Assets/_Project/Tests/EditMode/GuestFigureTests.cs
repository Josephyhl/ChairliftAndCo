using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 5.2 acceptance: miniature skiers and snowboarders — inspect silhouettes in motion.</summary>
    public class GuestFigureTests
    {
        static IEnumerable<Vector3> VerticesOf(Mesh mesh, Color color)
        {
            var v = mesh.vertices;
            var c = mesh.colors;
            for (int i = 0; i < v.Length; i++)
                if (Mathf.Abs(c[i].r - color.r) < 1e-3f && Mathf.Abs(c[i].g - color.g) < 1e-3f && Mathf.Abs(c[i].b - color.b) < 1e-3f)
                    yield return v[i];
        }

        static Vector3 Extent(IEnumerable<Vector3> points)
        {
            var list = points.ToList();
            return new Vector3(list.Max(p => p.x) - list.Min(p => p.x), list.Max(p => p.y) - list.Min(p => p.y), list.Max(p => p.z) - list.Min(p => p.z));
        }

        [Test]
        public void Figures_AreMiniaturePeople_StandingOnTheSnow()
        {
            foreach (var equipment in new[] { GuestEquipment.Skis, GuestEquipment.Snowboard })
            {
                var mesh = GuestFigureFactory.Create(equipment, 0);
                try
                {
                    var b = mesh.bounds;
                    TestContext.WriteLine($"{equipment}: {mesh.vertexCount} vertices, {mesh.triangles.Length / 3} triangles, bounds {b.min} – {b.max}");
                    Assert.AreEqual(1.73f, b.max.y, 0.03f, equipment + ": about 1.7 m tall, crouched");
                    Assert.GreaterOrEqual(b.min.y, -0.03f, equipment + ": nothing below the snow");
                    Assert.LessOrEqual(b.min.y, 0.001f, equipment + ": on the snow");
                    Assert.Less(mesh.triangles.Length / 3, 1500, "cheap enough for a hundred-odd guests on screen (one shared mesh each kind)");

                    // Every face points outward: its winding agrees with its normal.
                    var v = mesh.vertices;
                    var n = mesh.normals;
                    var t = mesh.triangles;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        var geometric = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                        Assert.Greater(Vector3.Dot(geometric, n[t[i]]), 0f, $"{equipment} triangle {i / 3}");
                    }
                }
                finally
                {
                    Object.DestroyImmediate(mesh);
                }
            }
        }

        [Test]
        public void SkierAndSnowboarder_HaveDistinctSilhouettes()
        {
            var skier = GuestFigureFactory.Create(GuestEquipment.Skis, 2);
            var boarder = GuestFigureFactory.Create(GuestEquipment.Snowboard, 2);
            try
            {
                var jacket = GuestFigureFactory.Jacket(2);

                // Skier: two skis along the line of travel, poles, shoulders square to the direction of travel.
                Assert.GreaterOrEqual(skier.bounds.size.z, GuestFigureFactory.SkiLengthMeters - 0.01f);
                var skierGear = VerticesOf(skier, GuestFigureFactory.GearColor).Where(p => p.y < 0.05f).ToList();
                Assert.IsTrue(skierGear.Any(p => p.x > 0.05f) && skierGear.Any(p => p.x < -0.05f), "a ski on each side");
                Assert.IsFalse(skierGear.Any(p => Mathf.Abs(p.x) < 0.05f), "a gap between the skis");
                Assert.Greater(VerticesOf(skier, GuestFigureFactory.PoleColor).Count(), 0, "poles");
                var skierTorso = Extent(VerticesOf(skier, jacket));
                Assert.Greater(skierTorso.x, skierTorso.z, "skier faces the way it goes: shoulders across");

                // Snowboarder: one board under both feet, no poles, standing sideways.
                Assert.AreEqual(GuestFigureFactory.BoardLengthMeters, boarder.bounds.size.z, 0.15f);
                var board = VerticesOf(boarder, GuestFigureFactory.GearColor).Where(p => p.y < 0.05f).ToList();
                Assert.IsTrue(board.Any(p => Mathf.Abs(p.x) < 0.01f) || board.Min(p => p.x) < 0f && board.Max(p => p.x) > 0f, "one board across the middle");
                Assert.AreEqual(0, VerticesOf(boarder, GuestFigureFactory.PoleColor).Count(), "no poles");
                var boarderTorso = Extent(VerticesOf(boarder, jacket));
                Assert.Greater(boarderTorso.z, boarderTorso.x, "snowboarder stands sideways: shoulders along the board");

                // Seen from the front (onto X–Y) the skier is narrow; seen from the side the board is long.
                Assert.Less(skier.bounds.size.x, 0.8f);
                Assert.Less(boarder.bounds.size.x, 0.5f);
            }
            finally
            {
                Object.DestroyImmediate(skier);
                Object.DestroyImmediate(boarder);
            }
        }

        [Test]
        public void Figures_AreRounded_AndDetailed()
        {
            foreach (var equipment in new[] { GuestEquipment.Skis, GuestEquipment.Snowboard })
            {
                var mesh = GuestFigureFactory.Create(equipment, 3);
                try
                {
                    // Rounded (owner A5): the helmet's normals spread smoothly over many directions, not six box faces.
                    var v = mesh.vertices;
                    var n = mesh.normals;
                    var c = mesh.colors;
                    var helmet = GuestFigureFactory.HelmetColor;
                    var directions = new HashSet<Vector3Int>();
                    for (int i = 0; i < v.Length; i++)
                        if (Mathf.Abs(c[i].r - helmet.r) < 1e-3f && Mathf.Abs(c[i].g - helmet.g) < 1e-3f && Mathf.Abs(c[i].b - helmet.b) < 1e-3f)
                            directions.Add(Vector3Int.RoundToInt(n[i] * 4f));
                    Assert.Greater(directions.Count, 20, equipment + ": round helmet");

                    // Detail: boots, bindings, gloves, goggle lens, and a darker jacket trim.
                    foreach (var part in new[] { GuestFigureFactory.BootColor, GuestFigureFactory.BindingColor, GuestFigureFactory.GloveColor, GuestFigureFactory.GogglesColor, GuestFigureFactory.FaceColor })
                        Assert.Greater(VerticesOf(mesh, part).Count(), 0, $"{equipment}: part {part}");
                    var jacket = GuestFigureFactory.Jacket(3);
                    var trim = new Color(jacket.r * 0.72f, jacket.g * 0.72f, jacket.b * 0.72f);
                    Assert.Greater(VerticesOf(mesh, trim).Count(), 0, equipment + ": jacket hem and collar");
                }
                finally
                {
                    Object.DestroyImmediate(mesh);
                }
            }

            // Skis turn up at the tip.
            var skier = GuestFigureFactory.Create(GuestEquipment.Skis, 0);
            try
            {
                var front = VerticesOf(skier, GuestFigureFactory.GearColor).Where(p => p.z > 0.8f).ToList();
                Assert.Greater(front.Count, 0);
                Assert.Greater(front.Max(p => p.y), 0.06f, "upturned ski tips");
            }
            finally
            {
                Object.DestroyImmediate(skier);
            }
        }

        [Test]
        public void Jackets_AreBright_Distinct_AndUsedOnTheFigure()
        {
            Assert.AreEqual(8, GuestFigureFactory.Jackets.Length);
            for (int i = 0; i < GuestFigureFactory.Jackets.Length; i++)
            {
                Color.RGBToHSV(GuestFigureFactory.Jackets[i], out float h, out float s, out float value);
                Assert.Greater(s, 0.6f, $"jacket {i} saturated");
                Assert.Greater(value, 0.6f, $"jacket {i} bright");
                for (int j = 0; j < i; j++)
                {
                    var a = GuestFigureFactory.Jackets[i];
                    var b = GuestFigureFactory.Jackets[j];
                    float d = Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
                    Assert.Greater(d, 0.3f, $"jackets {i} and {j} tell apart");
                }

                var mesh = GuestFigureFactory.Create(i % 2 == 0 ? GuestEquipment.Skis : GuestEquipment.Snowboard, i);
                Assert.Greater(VerticesOf(mesh, GuestFigureFactory.Jackets[i]).Count(), 0, $"jacket {i} worn");
                Object.DestroyImmediate(mesh);
            }

            Assert.AreEqual(GuestFigureFactory.Jackets[1], GuestFigureFactory.Jacket(9), "indices wrap");
            Assert.AreEqual(GuestFigureFactory.Jackets[7], GuestFigureFactory.Jacket(-1));
        }

        [Test]
        public void Lean_BalancesTheTurn_AndIsCapped()
        {
            Assert.AreEqual(0.0, GuestLean.Degrees(10, double.PositiveInfinity));
            Assert.AreEqual(0.0, GuestLean.Degrees(10, 0));
            Assert.AreEqual(0.0, GuestLean.Degrees(0, 15));
            Assert.AreEqual(0.0, GuestLean.Degrees(double.NaN, 15));
            Assert.AreEqual(Math.Atan(100 / (9.81 * 20)) * 180 / Math.PI, GuestLean.Degrees(10, 20), 1e-9);
            Assert.AreEqual(-GuestLean.Degrees(10, 20), GuestLean.Degrees(10, -20), 1e-12, "left turns lean left");
            Assert.Greater(GuestLean.Degrees(12, 20), GuestLean.Degrees(8, 20), "faster leans more");
            Assert.Greater(GuestLean.Degrees(8, 10), GuestLean.Degrees(8, 30), "tighter leans more");
            Assert.AreEqual(GuestLean.MaxDegrees, GuestLean.Degrees(25, 5), 1e-12, "capped");
        }

        [Test]
        public void View_DrawsRosterGuests_InMotion_WithSharedMeshes()
        {
            var material = new Material(Shader.Find(GuestFigureFactory.ShaderName));
            var view = new GuestFiguresView(material);
            try
            {
                var roster = new GuestRoster(MountainSettings.DefaultSeed);
                roster.Generate(40);

                // An S-turn down a 20° slope: x = A sin(2π z / L); guests spaced along it, moving for 3 s.
                const float amplitude = 6f, wavelength = 40f, speed = 9f, slope = 20f;
                for (int frame = 0; frame < 30; frame++)
                {
                    view.BeginFrame();
                    foreach (var guest in roster.Guests)
                    {
                        float along = guest.Id * 3f + frame * 0.1f * speed;
                        var pose = SPose(along, amplitude, wavelength, speed, slope);
                        view.Show(guest, pose);
                        var figure = view.Figure(guest.Id).transform;
                        Assert.AreEqual(pose.Position, figure.position, "feet on the path");

                        // Leaning into the turn: the head is off the travel line toward the turn's center.
                        var head = figure.TransformPoint(new Vector3(0f, 1.6f, 0f)) - figure.position;
                        var right = Quaternion.Euler(0f, pose.HeadingDegrees, 0f) * Vector3.right;
                        float side = Vector3.Dot(head, right);
                        if (Mathf.Abs(pose.LeanDegrees) > 5f) Assert.AreEqual(Mathf.Sign(pose.LeanDegrees), Mathf.Sign(side), $"guest {guest.Id} frame {frame}: leans into the turn");
                        Assert.Greater(head.y, 1.6f * Mathf.Cos((float)GuestLean.MaxDegrees * Mathf.Deg2Rad) - 0.6f, "still upright enough to read as a person");
                    }

                    view.EndFrame();
                    Assert.AreEqual(40, view.ShownCount);
                }

                int kinds = roster.Guests.Select(g => (g.Equipment, g.Jacket)).Distinct().Count();
                Assert.AreEqual(kinds, view.MeshCount, "one mesh per equipment and jacket, shared");
                Assert.LessOrEqual(view.MeshCount, 16);
                Assert.AreSame(view.Figure(1).GetComponent<MeshFilter>().sharedMesh, view.MeshFor(roster.Guests[0]));

                // Guests not shown in a frame are hidden, and their objects go to whoever is shown next (Step 13.2).
                view.BeginFrame();
                view.Show(roster.Guests[0], new GuestPose(Vector3.zero, 0f));
                view.EndFrame();
                Assert.IsTrue(view.Figure(1).activeSelf);
                Assert.IsNull(view.Figure(2), "it has no figure while it is not seen");
                Assert.AreEqual(1, view.ShownCount);
                Assert.AreEqual(2, view.Root.GetComponentsInChildren<Transform>(false).Length, "the others are hidden");

                // Three days' worth of other guests, forty at a time: no new objects, each in its own clothes.
                var others = new GuestRoster(MountainSettings.DefaultSeed + 1);
                others.Generate(160);
                for (int from = 40; from < 160; from += 40)
                {
                    view.BeginFrame();
                    for (int i = from; i < from + 40; i++) view.Show(others.Guests[i], new GuestPose(new Vector3(i, 0f, 0f), 30f, 10f, 5f));
                    view.EndFrame();
                    Assert.AreEqual(40, view.ShownCount);
                    for (int i = from; i < from + 40; i++)
                    {
                        var figure = view.Figure(others.Guests[i].Id);
                        Assert.IsTrue(figure.activeSelf);
                        Assert.AreSame(view.MeshFor(others.Guests[i]), figure.GetComponent<MeshFilter>().sharedMesh, "nothing left of who had it before");
                        Assert.AreEqual(new Vector3(i, 0f, 0f), figure.transform.position);
                    }
                }

                // From afar a guest is a tenth of the triangles, as tall, in the same colors; close again it is itself.
                var one = others.Guests[159];
                view.BeginFrame();
                view.Show(one, new GuestPose(Vector3.zero, 0f) { FromAfar = true });
                view.EndFrame();
                Mesh simple = view.Figure(one.Id).GetComponent<MeshFilter>().sharedMesh, whole = view.MeshFor(one);
                Assert.AreNotSame(whole, simple);
                Assert.Less(simple.triangles.Length * 8, whole.triangles.Length);
                Assert.AreEqual(whole.bounds.max.y, simple.bounds.max.y, 0.06f);
                CollectionAssert.IsSubsetOf(simple.colors.Distinct(), whole.colors.Distinct().ToList());
                view.BeginFrame();
                view.Show(one, new GuestPose(Vector3.zero, 0f));
                view.EndFrame();
                Assert.AreSame(whole, view.Figure(one.Id).GetComponent<MeshFilter>().sharedMesh);
                Assert.AreEqual(80, view.ObjectCount, "one lot shown, one lot let go in the same frame, however many come");
                Assert.AreEqual(81, view.Root.GetComponentsInChildren<Transform>(true).Length);
            }
            finally
            {
                view.Destroy();
                Object.DestroyImmediate(material);
            }
        }

        /// <summary>A pose on x = A sin(2π z / L) at distance <paramref name="along"/> (approximately z) down a slope.</summary>
        internal static GuestPose SPose(float along, float amplitude, float wavelength, float speed, float slopeDegrees)
        {
            float k = 2f * Mathf.PI / wavelength;
            float z = along;
            float x = amplitude * Mathf.Sin(k * z);
            float dx = amplitude * k * Mathf.Cos(k * z);
            float ddx = -amplitude * k * k * Mathf.Sin(k * z);
            float y = -z * Mathf.Tan(slopeDegrees * Mathf.Deg2Rad);
            float heading = Mathf.Atan2(dx, 1f) * Mathf.Rad2Deg;
            // Signed curvature of the path seen from above; positive bends to the right of travel (+x side when heading +z).
            float curvature = ddx / Mathf.Pow(1f + dx * dx, 1.5f);
            double radius = Mathf.Abs(curvature) < 1e-6f ? double.PositiveInfinity : 1.0 / curvature;
            return new GuestPose(new Vector3(x, y, z), heading, slopeDegrees, (float)GuestLean.Degrees(speed, radius));
        }
    }
}

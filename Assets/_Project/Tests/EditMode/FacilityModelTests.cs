using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The buildings of the five facilities (D75, owner A12): their meshes, and how they stand on the map.</summary>
    public class FacilityModelTests
    {
        static readonly FacilityKind[] Kinds = (FacilityKind[])Enum.GetValues(typeof(FacilityKind));

        GameObject _terrainObject;
        TerrainView _view;
        ForestView _forest;
        Material _material;
        FacilityModels _models;
        readonly List<Mesh> _meshes = new List<Mesh>();

        [TearDown]
        public void TearDown()
        {
            _models?.Destroy();
            _models = null;
            foreach (var mesh in _meshes) Object.DestroyImmediate(mesh);
            _meshes.Clear();
            if (_terrainObject != null) Object.DestroyImmediate(_terrainObject);
            if (_material != null) Object.DestroyImmediate(_material);
        }

        FacilityMeshes.Parts Meshes(FacilityKind kind)
        {
            var pair = FacilityMeshes.Create(kind);
            _meshes.Add(pair.Solid);
            _meshes.Add(pair.Detail);
            if (pair.Yard != null) _meshes.Add(pair.Yard);
            return pair;
        }

        void Map()
        {
            _material = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = true };
            _terrainObject = new GameObject("Terrain (facility model test)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _forest = _terrainObject.AddComponent<ForestView>();
            var serialized = new SerializedObject(_forest);
            serialized.FindProperty("material").objectReferenceValue = _material;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _forest.Terrain = _view;
            _view.Generate();
            _models = new FacilityModels(_terrainObject.transform, _material, _view);
        }

        static IEnumerable<Mesh> All(FacilityMeshes.Parts parts) => new[] { parts.Solid, parts.Detail, parts.Yard }.Where(m => m != null);

        static FacilityFootprint At(FacilityKind kind, MapPoint center, double facing) => new FacilityFootprint(FacilityCatalog.Get(kind), center, facing);

        // Meshes

        [Test]
        public void EveryBuilding_FillsItsFootprint_StaysInsideIt_AndKeepsItsWayInClear()
        {
            foreach (var kind in Kinds)
            {
                var spec = FacilityCatalog.Get(kind);
                float halfWide = (float)spec.WidthMeters / 2f, halfDeep = (float)spec.DepthMeters / 2f, entrance = (float)spec.EntranceWidthMeters / 2f;
                var pair = Meshes(kind);
                var points = All(pair).SelectMany(m => m.vertices).ToArray();
                var low = new Vector3(points.Min(p => p.x), points.Min(p => p.y), points.Min(p => p.z));
                var high = new Vector3(points.Max(p => p.x), points.Max(p => p.y), points.Max(p => p.z));
                TestContext.WriteLine($"{kind}: {low} to {high}, {string.Join(" + ", All(pair).Select(m => m.triangles.Length / 3))} triangles");

                Assert.Less(Mathf.Abs(low.x), halfWide + 0.75f, $"{kind}: left side (eaves may reach a little over)");
                Assert.Less(high.x, halfWide + 0.75f, $"{kind}: right side");
                Assert.Less(-low.z, halfDeep + 0.75f, $"{kind}: back");
                Assert.Less(high.z, halfDeep + (float)spec.ApproachMeters * 0.5f, $"{kind}: steps and tubs stay near the front");
                Assert.Greater(high.x - low.x, 1.7f * halfWide, $"{kind}: as wide as its footprint");
                Assert.Greater(high.z - low.z, 1.7f * halfDeep, $"{kind}: as deep as its footprint");
                Assert.Greater(high.y, 4f, $"{kind}: stands up");

                // Nothing knee-high or taller stands in front of the entrance.
                int inTheWay = points.Count(p => Mathf.Abs(p.x) < entrance - 0.3f && p.z > halfDeep && p.y > 0.6f && p.y < 2.3f);
                Assert.AreEqual(0, inTheWay, $"{kind}: the way in is clear");
            }
        }

        [Test]
        public void EveryBuilding_IsItsOwnShape_WithSoundMeshes_WithinTheBudget()
        {
            var seen = new HashSet<int>();
            foreach (var kind in Kinds)
            {
                var pair = Meshes(kind);
                foreach (var mesh in All(pair))
                {
                    Assert.AreEqual(1, mesh.subMeshCount);
                    Assert.AreEqual(mesh.vertexCount, mesh.normals.Length, $"{kind}: a normal at every point");
                    Assert.AreEqual(mesh.vertexCount, mesh.colors.Length, $"{kind}: a color at every point");
                    Assert.IsTrue(mesh.vertices.All(p => !float.IsNaN(p.x + p.y + p.z) && !float.IsInfinity(p.x + p.y + p.z)), $"{kind}: no broken points");
                    Assert.IsTrue(mesh.normals.All(n => Mathf.Abs(n.magnitude - 1f) < 0.01f), $"{kind}: unit normals");
                    Assert.IsTrue(seen.Add(mesh.vertexCount), $"{kind}: not a copy of another building");
                }

                int triangles = All(pair).Sum(m => m.triangles.Length) / 3;
                Assert.Less(triangles, kind == FacilityKind.ParkingLot ? 140_000 : 125_000, kind.ToString());
                Assert.AreEqual(kind != FacilityKind.ParkingLot, pair.Yard != null, $"{kind}: the lot lies on the ground as a whole");
                if (pair.Yard != null) Assert.AreEqual(pair.Yard.vertexCount, pair.YardFeet.Length, $"{kind}: every point stands somewhere");
                Assert.AreEqual(kind == FacilityKind.Lodge || kind == FacilityKind.Restaurant, pair.Smoke.HasValue, $"{kind}: a fire burns where people sit and eat");
                if (pair.Smoke.HasValue) Assert.Greater(pair.Smoke.Value.y, 8f, $"{kind}: smoke leaves above the roof");
            }
        }

        [Test]
        public void Meshes_AreTheSameEveryTime()
        {
            foreach (var kind in Kinds)
            {
                var a = Meshes(kind);
                var b = Meshes(kind);
                CollectionAssert.AreEqual(a.Solid.vertices, b.Solid.vertices, kind.ToString());
                CollectionAssert.AreEqual(a.Detail.colors, b.Detail.colors, kind.ToString());
                CollectionAssert.AreEqual(a.YardFeet, b.YardFeet, kind.ToString());
            }
        }

        [Test]
        public void ParkingLot_HasFourHundredPlaces_InsideIt_ApartFromEachOther_WithCarsThatFit()
        {
            var stalls = FacilityMeshes.Stalls();
            Assert.AreEqual(400, stalls.Count, "a very large lot");
            var spec = FacilityCatalog.Get(FacilityKind.ParkingLot);
            var places = stalls.Select(s => new OrientedRect(new MapPoint(s.X, s.Z), 1, 0, 5.0, 2.7)).ToList();
            for (int i = 0; i < stalls.Count; i++)
            {
                Assert.Less(Mathf.Abs(stalls[i].X) + 2.5f, spec.WidthMeters / 2 - 1.5, "between the snowbanks");
                Assert.Less(Mathf.Abs(stalls[i].Z) + 1.35f, spec.DepthMeters / 2 - 5.0, "an aisle at both ends");
                Assert.Greater(Mathf.Abs(stalls[i].X) - 2.5f, 2.4f, "the way for guests stays free");
                for (int j = i + 1; j < stalls.Count; j++)
                    Assert.IsTrue(Mathf.Abs(stalls[i].X - stalls[j].X) > 4.99f || Mathf.Abs(stalls[i].Z - stalls[j].Z) > 2.69f, $"places {i} and {j} overlap");
            }

            int most = 0;
            for (int kind = 0; kind < 10; kind++)
            {
                var car = FacilityMeshes.CreateCar(kind);
                _meshes.Add(car);
                Assert.Less(car.bounds.size.x, 2.45f, $"car {kind} fits between the lines");
                Assert.Less(car.bounds.size.z, 5.6f, $"car {kind} fits in length");
                Assert.Greater(car.bounds.min.y, -0.05f, $"car {kind} stands on its wheels");
                most = Mathf.Max(most, car.triangles.Length / 3);
            }

            TestContext.WriteLine($"cars up to {most} triangles");
            Assert.Less(most, 2_500);
        }

        // On the map

        [Test]
        public void Placed_StandsAtItsEntrance_SharesItsMeshes_PacksTheSnow_AndGivesItBack()
        {
            Map();
            var plan = new FacilityPlan();
            var query = _view.Query;
            // Beside the base, on natural ground.
            var pad = _forest.StarterSites.Base.Pad;
            var spot = new MapPoint(pad.MinEast - 90, pad.MaxNorth + 60);
            var first = plan.Place(At(FacilityKind.Restaurant, spot, 30));
            var second = plan.Place(At(FacilityKind.Restaurant, new MapPoint(spot.East - 60, spot.North), 180));
            _models.ShowPlaced(plan.Sites, query);
            Assert.AreEqual(2, _models.PlacedCount);

            var a = _models.BuildingOf(first);
            var b = _models.BuildingOf(second);
            Assert.AreEqual(30f, a.transform.eulerAngles.y, 0.01f, "its front looks where the footprint faces");
            Assert.AreSame(a.GetComponentInChildren<MeshFilter>().sharedMesh, b.GetComponentInChildren<MeshFilter>().sharedMesh, "one mesh for all restaurants");
            Assert.AreEqual(0, _models.Root.GetComponentsInChildren<Collider>(true).Length, "nothing gets in the pointer's way");
            var ground = MapFrame.Default.MapToWorld(first.Footprint.Entrance, query.HeightAt(first.Footprint.Entrance));
            Assert.GreaterOrEqual(a.transform.position.y, (float)ground.Y - 0.01f, "never below its doorstep");
            Assert.AreEqual((float)MapFrame.Default.MapToWorld(first.Footprint.Center, FacilityModels.LevelOf(first.Footprint, query)).Y, a.transform.position.y, 0.01f);

            CollectionAssert.IsSubsetOf(plan.Sites.Select(FacilityModels.ZoneName), _view.Groomed.Names, "packed snow around it");
            _view.Groomed.Refresh();
            Assert.Greater(_view.Groomed.Map.InsideAt(first.Footprint.ApproachPoint), 2.0, "and in front of the door");

            // Showing the same plan again changes nothing.
            _models.ShowPlaced(plan.Sites, query);
            Assert.AreSame(a, _models.BuildingOf(first));

            var names = plan.Sites.Select(FacilityModels.ZoneName).ToList();
            plan.RemoveLast();
            plan.RemoveLast();
            _models.ShowPlaced(plan.Sites, query);
            Assert.AreEqual(0, _models.PlacedCount);
            Assert.IsEmpty(names.Intersect(_view.Groomed.Names), "the loose snow is back");
        }

        [Test]
        public void Surroundings_StandOnTheSnow_WhereTheGroundFallsAway_AndShareOneMeshOnLevelGround()
        {
            Map();
            var query = _view.Query;
            var plan = new FacilityPlan();
            var level = plan.Place(At(FacilityKind.Lodge, _forest.StarterSites.Base.Lodge.Center, 180));
            var level2 = plan.Place(At(FacilityKind.Lodge, new MapPoint(_forest.StarterSites.Base.Lodge.Center.East, _forest.StarterSites.Base.Lodge.Center.North - 10), 180));
            var sloping = plan.Place(At(FacilityKind.Lodge, new MapPoint(675, 460), 90)); // about as uneven as a lodge may stand
            _models.ShowPlaced(plan.Sites, query);
            Mesh Yard(FacilitySite site) => _models.BuildingOf(site).transform.Find("Surroundings").GetComponent<MeshFilter>().sharedMesh;
            Assert.AreSame(Yard(level), Yard(level2), "nothing to fit on level ground");
            Assert.AreNotSame(Yard(level), Yard(sloping));

            var parts = Meshes(FacilityKind.Lodge);
            var building = _models.BuildingOf(sloping).transform;
            var rest = parts.Yard.vertices;
            var laid = Yard(sloping).vertices;
            double worst = 0, moved = 0;
            for (int i = 0; i < rest.Length; i += 7)
            {
                Assert.AreEqual(rest[i].x, laid[i].x, 1e-4f, "moved straight up or down");
                var foot = building.TransformPoint(new Vector3(parts.YardFeet[i].x, 0f, parts.YardFeet[i].y));
                var at = new MapPoint(foot.x + MapFrame.Default.SizeMeters / 2, foot.z + MapFrame.Default.SizeMeters / 2);
                double ground = MapFrame.Default.MapToWorld(at, query.HeightAt(at)).Y - building.position.y;
                worst = Math.Max(worst, Math.Abs(laid[i].y - rest[i].y - ground));
                moved = Math.Max(moved, Math.Abs(ground));
            }

            TestContext.WriteLine($"moved by up to {moved:0.00} m, at most {worst:0.00} m off the ground");
            Assert.Greater(moved, 1.5, "the site is uneven");
            Assert.Less(worst, 0.12, "everything stands on the snow");
        }

        [Test]
        public void Candidate_FollowsThePointer_InTheKindsShape_RedWhereItCannotStand()
        {
            Map();
            var query = _view.Query;
            var center = _forest.StarterSites.Base.Pad.Center;
            _models.ShowCandidate(At(FacilityKind.Lodge, center, 180), true, query);
            var lodge = _models.Candidate;
            Assert.IsNotNull(lodge);
            var renderer = lodge.GetComponentInChildren<MeshRenderer>();
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            var fits = block.GetColor("_Tint");
            _models.ShowCandidate(At(FacilityKind.Lodge, center, 180), false, query);
            renderer.GetPropertyBlock(block);
            var refused = block.GetColor("_Tint");
            Assert.Greater(refused.r / refused.b, 2f * fits.r / fits.b, "red where it cannot stand");

            var from = lodge.transform.position;
            _models.ShowCandidate(At(FacilityKind.Lodge, new MapPoint(center.East + 20, center.North), 180), true, query);
            Assert.AreSame(lodge, _models.Candidate, "the same building moves along");
            Assert.AreEqual(20f, (_models.Candidate.transform.position - from).magnitude, 0.01f);

            _models.ShowCandidate(At(FacilityKind.TicketOffice, center, 0), true, query);
            Assert.AreNotSame(lodge, _models.Candidate);
            Assert.AreEqual(0, _models.PlacedCount, "a preview is not placed");
            _models.ShowCandidate(null, false, query);
            Assert.IsNull(_models.Candidate);
        }

        [Test]
        public void ParkingLot_LiesOnTheGround_WithItsCars()
        {
            Map();
            var query = _view.Query;
            // On the open apron, which falls away from the mountain: the lot has to follow it.
            var pad = _forest.StarterSites.Base.Pad;
            var plan = new FacilityPlan();
            var level = plan.Place(new FacilityDraft(FacilityKind.ParkingLot).At(_forest.StarterSites.Base.ParkingLot.Center, _forest.StarterSites.Base));
            var sloping = plan.Place(At(FacilityKind.ParkingLot, new MapPoint(pad.MaxEast + 260, 180), 90));
            _models.ShowPlaced(plan.Sites, query);
            foreach (var site in new[] { level, sloping })
            {
                var lot = _models.BuildingOf(site);
                var frame = MapFrame.Default;
                var cars = lot.transform.Find("Cars");
                Assert.That(cars.childCount, Is.InRange(80, 220), "some of the places are taken");
                double worst = 0;
                foreach (Transform car in cars)
                {
                    var p = car.position;
                    var under = query.HeightAt(new MapPoint(p.x + frame.SizeMeters / 2, p.z + frame.SizeMeters / 2));
                    worst = Math.Max(worst, Math.Abs(p.y - frame.MapToWorld(site.Footprint.Center, under).Y));
                }

                TestContext.WriteLine($"{site.Name}: {cars.childCount} cars, at most {worst:0.00} m off the ground");
                Assert.Less(worst, 0.25, "cars stand on the ground");
                var mesh = lot.GetComponentInChildren<MeshFilter>().sharedMesh;
                Assert.Greater(mesh.bounds.size.y, 8f);
            }

            var one = _models.BuildingOf(level).GetComponentInChildren<MeshFilter>().sharedMesh;
            Assert.AreNotSame(one, _models.BuildingOf(sloping).GetComponentInChildren<MeshFilter>().sharedMesh, "each lot is laid on its own ground");
        }

        [Test]
        public void Smoke_RisesFromTheChimney_AndDependsOnlyOnTheTime()
        {
            Map();
            var plan = new FacilityPlan();
            var site = plan.Place(At(FacilityKind.Lodge, _forest.StarterSites.Base.Lodge.Center, 180));
            _models.ShowPlaced(plan.Sites, _view.Query);
            var smoke = _models.BuildingOf(site).transform.Find("Smoke");
            Assert.Greater(smoke.childCount, 5);
            Vector3[] Where(double seconds)
            {
                _models.Animate(seconds);
                return smoke.Cast<Transform>().Select(p => p.localPosition).ToArray();
            }

            var now = Where(12.3);
            Assert.IsTrue(now.All(p => p.y >= 0f && p.y < 8f && p.magnitude < 12f), "it stays over the chimney");
            CollectionAssert.AreNotEqual(now, Where(12.8), "it moves");
            CollectionAssert.AreEqual(now, Where(12.3));
        }

        [Test]
        public void TheBaseLodge_StandsAsABuildingFromTheStart_WithTheToolOff()
        {
            Map();
            var cameraObject = new GameObject("Camera (facility model test)");
            try
            {
                var tool = _terrainObject.AddComponent<FacilityPlacementTool>();
                tool.Terrain = _view;
                tool.ViewCamera = cameraObject.AddComponent<Camera>();
                tool.UpdateVisuals();
                Assert.IsFalse(tool.IsActive);
                Assert.AreEqual(2, tool.Models.PlacedCount, "the Base Lodge and the Base Lot (7.7)");
                var lodge = tool.Models.BuildingOf(tool.Plan.Sites[0]);
                Assert.AreEqual(StarterFacilities.LodgeName, lodge.name);
                Assert.AreEqual("Lodge", lodge.transform.Find("Building").GetComponent<MeshFilter>().sharedMesh.name);
                var level = _forest.StarterSites.Base.PadElevationMeters;
                Assert.AreEqual(MapFrame.Default.MapToWorld(tool.Plan.Sites[0].Footprint.Center, level).Y, lodge.transform.position.y, 0.01, "on the level pad");
                Assert.AreEqual(0, tool.View.PlacedShown, "no outline round a finished building");

                // A new map gets a lodge of its own.
                _view.Generate();
                tool.UpdateVisuals();
                Assert.IsTrue(lodge == null, "the old one is gone");
                Assert.AreEqual(2, tool.Models.PlacedCount, "the Base Lodge and the Base Lot (7.7)");
                CollectionAssert.Contains(_view.Groomed.Names, FacilityModels.ZoneName(tool.Plan.Sites[0]));
                tool.DestroyVisuals();
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }

        [Test]
        public void Destroy_LeavesNothingBehind()
        {
            Map();
            int meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            var plan = new FacilityPlan();
            plan.Place(At(FacilityKind.ParkingLot, _forest.StarterSites.Base.ParkingLot.Center, 90));
            plan.Place(At(FacilityKind.Lodge, _forest.StarterSites.Base.Lodge.Center, 180));
            _models.ShowPlaced(plan.Sites, _view.Query);
            _models.ShowCandidate(At(FacilityKind.RentalShop, new MapPoint(600, 200), 0), true, _view.Query);
            var root = _models.Root;
            Assert.Greater(Resources.FindObjectsOfTypeAll<Mesh>().Length, meshes);
            _models.Destroy();
            _models = null;
            Assert.IsTrue(root == null);
            Assert.AreEqual(meshes, Resources.FindObjectsOfTypeAll<Mesh>().Length, "no meshes are left");
        }
    }
}

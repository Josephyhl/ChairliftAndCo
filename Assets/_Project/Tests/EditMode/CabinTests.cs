using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Guests;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>D73 (owner A11): the gondola's cabins, how they pass their stations and how guests get into them.</summary>
    public class CabinTests
    {
        [Test]
        public void Cabin_IsClosed_HangsOverTheSnow_AndOpensItsDoorsOutward()
        {
            var accent = LiftModel.AccentOf(LiftPreset.Gondola);
            var closed = CabinMeshFactory.Create(accent, doorsOpen: false);
            var open = CabinMeshFactory.Create(accent, doorsOpen: true);
            try
            {
                var b = closed.bounds;
                Assert.That(b.min.y, Is.InRange(-CabinMeshFactory.DepthMeters - 0.1f, -CabinMeshFactory.DepthMeters + 0.01f), "hangs as deep as it says");
                Assert.Less(-b.min.y, LiftDisplayLine.LowestRopeMeters + CabinMeshFactory.RopeRaiseMeters, "clears the snow under the lowest rope of a station");
                Assert.LessOrEqual(Mathf.Max(b.max.x, -b.min.x), CabinMeshFactory.HalfWidth + 0.05f);
                Assert.LessOrEqual(b.max.z, CabinMeshFactory.HalfLength + 0.05f);
                Assert.Greater(open.bounds.max.x, b.max.x + 0.03f, "the leaves slide along the door side");
                Assert.AreEqual(b.min.x, open.bounds.min.x, 1e-4f, "nothing opens toward the towers");
            }
            finally
            {
                Object.DestroyImmediate(closed);
                Object.DestroyImmediate(open);
            }
        }

        [Test]
        public void CabinRiders_ShowBehindTheGlass_OneMoreForEachRider()
        {
            Assert.IsNull(CabinMeshFactory.CreateRiders(8, 0));
            int before = 0;
            for (int riders = 1; riders <= 8; riders++)
            {
                var mesh = CabinMeshFactory.CreateRiders(8, riders);
                Assert.Greater(mesh.vertexCount, before, riders + " riders");
                before = mesh.vertexCount;
                var b = mesh.bounds;
                Assert.Greater(b.min.y, -2.7f, "in the band of windows");
                Assert.Less(b.max.y, -1.6f, "in the band of windows");
                Assert.LessOrEqual(Mathf.Max(b.max.x, -b.min.x), CabinMeshFactory.HalfWidth + 0.03f);
                Assert.LessOrEqual(Mathf.Max(b.max.z, -b.min.z), CabinMeshFactory.HalfLength + 0.03f);
                Object.DestroyImmediate(mesh);
            }

            var full = CabinMeshFactory.CreateRiders(8, 8);
            var crowded = CabinMeshFactory.CreateRiders(8, 12);
            Assert.AreEqual(full.vertexCount, crowded.vertexCount, "never more than its seats");
            Object.DestroyImmediate(full);
            Object.DestroyImmediate(crowded);
        }

        [Test]
        public void Gondola_OpensItsDoorsInTheStations_AndGuestsWalkInBeforeTheCabinTakesThem()
        {
            var demo = new DemoResortFixture(guests: 20);
            try
            {
                var lift = demo.Lifts.Lifts.Lifts.Single(l => l.Preset == LiftPreset.Gondola);
                int index = demo.Lifts.Lifts.Lifts.ToList().IndexOf(lift);
                demo.Lifts.UpdateBuiltVisuals();
                var op = lift.Operation;
                var query = demo.View.Query;
                var station = lift.Report.LowerStation.Value;
                double interval = op.Chairs.HeadwaySeconds;
                op.Riders = new NobodyListens(); // guests board from the queue

                // Start just after a cabin has left, with a cabinful and more in line.
                double start = op.Seconds + CabinBoarding.SecondsToCabin(op) + 0.01;
                op.AdvanceTo(start);
                for (int i = 0; i < 12; i++) op.Queue.Join(5000 + i, start);
                Assert.AreEqual(8, CabinBoarding.DeckPlaces(lift));
                Assert.IsTrue(CabinBoarding.OnDeck(lift, 7));
                Assert.IsFalse(CabinBoarding.OnDeck(lift, 8));

                var frame = query.Field.Frame;
                Vector3 World(MapPoint p) { var w = frame.MapToWorld(p, query.HeightAt(p)); return new Vector3((float)w.X, (float)w.Y, (float)w.Z); }
                var center = World(station.Center);
                var before = new Dictionary<int, Vector3>();
                const double dt = 0.05;
                for (double t = start; t < start + interval - 0.1; t += dt)
                {
                    op.AdvanceTo(t);
                    for (int place = 0; place < 8; place++)
                    {
                        var at = demo.Traffic.QueuePose(lift, place).Position;
                        if (before.TryGetValue(place, out var last)) Assert.Less(Vector3.Distance(at, last), 5.0f * (float)dt + 0.12f, $"place {place} at {t - start:0.00} s: walks, does not jump");
                        before[place] = at;
                        var flat = at - center;
                        flat.y = 0f;
                        if (op.Chairs.HeadwaySeconds - (t - start) > 2.5) Assert.Greater(flat.magnitude, 3.9f, $"place {place} at {t - start:0.00} s: keeps clear of the turning cabins");
                    }
                }

                // At the moment they board they all stand where their cabin is drawn.
                demo.Lifts.BuiltView(index).ShowChairsAtTravel(lift.Chairs, demo.Lifts.LiftMaterial, frame, op.TravelMeters, op.RidersOnChair);
                var view = demo.Lifts.BuiltView(index);
                var load = World(station.Find(StationAnchorKind.Load).Value.Point);
                int nearest = Enumerable.Range(0, lift.Chairs.Count).OrderBy(i => Flat(view.Chair(i).transform.position - load)).First();
                Assert.IsTrue(view.DoorsOpen(nearest), "doors open at the platform");
                Assert.AreSame(view.CarrierMesh(lift.Preset, doorsOpen: true), view.Chair(nearest).GetComponent<MeshFilter>().sharedMesh);
                for (int place = 0; place < 8; place++)
                    Assert.Less(Flat(demo.Traffic.QueuePose(lift, place).Position - view.Chair(nearest).transform.position), 0.6f, $"place {place} is in the cabin");

                int away = Enumerable.Range(0, lift.Chairs.Count).Count(i => !view.DoorsOpen(i));
                Assert.Greater(away, lift.Chairs.Count - 9, "doors are closed out on the line");
                for (int i = 0; i < lift.Chairs.Count; i++)
                    if (Flat(view.Chair(i).transform.position - center) is var d && d > 40f && Flat(view.Chair(i).transform.position - World(lift.Upper.Center)) > 40f)
                        Assert.IsFalse(view.DoorsOpen(i), $"cabin {i}: closed on the line");

                // The rest have moved up; the first of them are the next on the deck.
                op.AdvanceTo(start + interval + 0.05);
                Assert.AreEqual(4, op.Queue.Count, "eight boarded together");
                Assert.AreEqual(5008, op.Queue[0].GuestId);
                op.Queue.Clear();
            }
            finally
            {
                demo.Dispose();
            }
        }

        sealed class NobodyListens : ILiftRiders
        {
            public void Boarded(LiftOperation lift, LiftRider rider) { }
            public void Unloaded(LiftOperation lift, LiftRider rider) { }
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        [Test]
        public void ChairLifts_KeepTheirLanes()
        {
            var demo = new DemoResortFixture(guests: 5);
            try
            {
                foreach (var lift in demo.Lifts.Lifts.Lifts)
                {
                    if (lift.Preset.Carrier == LiftCarrier.Cabin) continue;
                    Assert.AreEqual(0, CabinBoarding.DeckPlaces(lift), lift.Name);
                    var entry = lift.Report.LowerStation.Value.Find(StationAnchorKind.Entry).Value.Point;
                    var first = demo.Traffic.QueuePoint(lift, 0, out _);
                    Assert.AreEqual(entry.East, first.East, 1e-9);
                    Assert.AreEqual(entry.North, first.North, 1e-9);
                }
            }
            finally
            {
                demo.Dispose();
            }
        }
    }
}

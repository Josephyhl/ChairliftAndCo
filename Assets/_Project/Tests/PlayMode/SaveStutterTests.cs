using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>What the player feels of a save (M12.11): the frames around automatic saves at 100× in the real scene with a crowd at its one lift. Run by name.</summary>
    [Explicit("Minutes long: run by name.")]
    public class SaveStutterTests
    {
        [UnityTest, Timeout(600_000)]
        public IEnumerator FramesWhileSaving([Values(250, 1_000, 3_000)] int crowd)
        {
            string folder = Path.Combine(Application.temporaryCachePath, "stutter-" + Guid.NewGuid().ToString("N"));
            Campaign.DataFolder = folder;
            var title = new GameObject("Title").AddComponent<Campaign>();
            title.StartNew(new NewCompany { ResortName = "Crowded", Difficulty = GameDifficulty.Sandbox, Seed = 7 });
            Campaign campaign = null;
            while ((campaign = Object.FindAnyObjectByType<Campaign>()) == null || campaign == title || campaign.Loading != null) yield return null;
            var b = campaign.GetComponent<ResortBusiness>();
            b.FixedWeather = _ => new DayWeather(-9, -4, snowCm: 14);
            for (int day = 0; day < 20 && !b.CanOpenSeason; day++) b.WaitADay();
            var facilities = b.Traffic.FacilityTool;
            b.Economy.Facilities[(int)FacilityKind.ParkingLot].Levels[1].Adds = new FacilityCapacity(parkingSpaces: 3_000);
            b.Economy.Facilities[(int)FacilityKind.Lodge].Levels[1].Adds = new FacilityCapacity(seats: 800, kitchenStations: 60, ticketServers: 80, rentalCounters: 80, rentalSets: 3_000);
            foreach (var kind in new[] { FacilityKind.ParkingLot, FacilityKind.Lodge }) Assert.IsTrue(facilities.TryUpgrade(facilities.Plan.Sites.First(s => s.Kind == kind)), facilities.LastMessage);
            b.SetTicketPrice(20);
            double low = 0.0, high = crowd * 4.0;
            for (int i = 0; i < 30; i++) // just as well known as so many visitors take
            {
                double middle = (low + high) / 2.0;
                b.Awareness.Restore(middle, 0.0);
                if (b.Forecast().Total < crowd) low = middle;
                else high = middle;
            }

            Assert.IsTrue(b.OpenSeason());
            while (b.Traffic.ServiceSeconds < 2.0 * 3600) b.Traffic.AdvanceTicks(600);
            b.Clock.SetSpeed(100.0);
            for (int i = 0; i < 30; i++) yield return null;

            var plain = new List<double>();
            for (int i = 0; i < 60; i++)
            {
                yield return null;
                plain.Add(Time.unscaledDeltaTime * 1000.0);
            }

            var first = new List<double>();
            var during = new List<double>();
            var whole = new List<double>();
            for (int i = 0; i < 8; i++)
            {
                float asked = Time.realtimeSinceStartup;
                var save = campaign.SaveAutomatically();
                yield return null;
                yield return null; // the frame in which the game was written down is told by the next one
                first.Add(Time.unscaledDeltaTime * 1000.0);
                while (!save.IsDone)
                {
                    yield return null;
                    during.Add(Time.unscaledDeltaTime * 1000.0);
                }

                Assert.IsTrue(save.Succeeded, save.Message);
                whole.Add((Time.realtimeSinceStartup - asked) * 1000.0);
                for (int f = 0; f < 10; f++) yield return null;
            }

            double Middle(List<double> all) => all.Count == 0 ? 0 : all.OrderBy(x => x).ElementAt(all.Count / 2);
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "FRAMES|visitors {0}, here {9}|frame {1:0.0} ms, longest {2:0.0}|the frame of the save {3:0.0}, longest {4:0.0}|frames while it is written {5:0.0}, longest {6:0.0}|until it is on the disk {7:0}|{8:0} KB",
                b.Guests.Roster.Count, Middle(plain), plain.Max(), Middle(first), first.Max(), Middle(during), during.DefaultIfEmpty().Max(), Middle(whole), campaign.Latest.SizeBytes / 1024.0, b.Guests.Roster.Present);

            var old = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("After " + crowd));
            yield return SceneManager.UnloadSceneAsync(old);
            Campaign.DataFolder = null;
            Directory.Delete(folder, true);
        }
    }
}

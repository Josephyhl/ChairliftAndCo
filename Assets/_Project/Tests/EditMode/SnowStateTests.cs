using System;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>What a saved game keeps of the mountain (M10 for M12): with it the winter goes on as if it had never been left.</summary>
    public sealed class SnowStateTests
    {
        /// <summary>Frost and thaw, snow and rain in turn, always the same.</summary>
        static DayWeather Changing(int day) => new DayWeather(-9 + day * 5 % 11, -4 + day * 5 % 11, snowCm: day % 5 == 0 ? 6 : 0, rainMm: day % 7 == 3 ? 8 : 0);

        static SnowLab Resort()
        {
            var economy = new Core.Economy.EconomySettings();
            economy.Snowmaking.AtFirst = SnowTarget.Standard;
            var lab = new SnowLab(Changing, economy: economy);
            var (green, black, bare) = (lab.Snow.Of(lab.Trail(300).Id), lab.Snow.Of(lab.Trail(400, level: DifficultyLevel.Black).Id), lab.Trail(700));
            lab.Mountain.Snowmaking.Put(green, green.Segments.Select(s => s.Index), 1);
            lab.Mountain.Snowmaking.Put(black, black.Segments.Select(s => s.Index).Take(5), 2);
            return lab;
        }

        /// <summary>Every field of it, to the last digit unless told otherwise.</summary>
        static string Told(object value, string format = "R") => value switch
        {
            null => "none",
            double number => number.ToString(format, CultureInfo.InvariantCulture),
            Array list => "[" + string.Join(",", list.Cast<object>().Select(item => Told(item, format))) + "]",
            _ when value.GetType().IsPrimitive || value is Enum => value.ToString(),
            _ => "{" + string.Join(",", value.GetType().GetFields().Select(field => field.Name + ":" + Told(field.GetValue(value), format))) + "}",
        };

        static string Now(SnowLab lab) => Told(lab.Mountain.Capture());

        /// <summary>Guests, work and bills of so many hours.</summary>
        static void Go(SnowLab lab, int hours)
        {
            for (int h = 0; h < hours; h++)
            {
                int hour = (int)lab.Mountain.HourOfDay;
                lab.Mountain.GuestsHere = hour >= 9 && hour < 16;
                if (lab.Mountain.GuestsHere) foreach (var trail in lab.Snow.Trails) for (int run = 0; run < 12 + 6 * trail.Trail.Id; run++) lab.Snow.Ski(trail.Trail.Id, 0, 400 + 20 * run);
                lab.Mountain.RunTo(lab.Mountain.Hours + 1.0);
                if (lab.Mountain.Day > lab.Funds.Ledger.Day) lab.Funds.Ledger.StartDay(lab.Mountain.Day);
                if (hour == 8 || hour == 16) lab.Mountain.Pay(hour == 8 ? "night" : "day", 0);
            }
        }

        [TestCase(0, TestName = "On the first morning")]
        [TestCase(12 * 24 + 4, TestName = "With guests on the snow")]
        [TestCase(12 * 24 + 11, TestName = "In the evening, with the snowcats out")]
        [TestCase(17 * 24 + 18, TestName = "After midnight")]
        public void AStoredMountain_GoesOnAsIfItHadNeverBeenLeft(int hours)
        {
            var first = Resort();
            first.Mountain.StartSeason(1);
            var easy = first.Snow.Trails.First();
            (easy.Care.Target, easy.Care.Snowmaking, easy.Care.Grooming) = (SnowTarget.Maximum, CarePriority.High, GroomingPolicy.Daily);
            first.Mountain.Snowmaking.DailyLimitDollars = 900;
            Assert.IsTrue(first.Mountain.Grooming.Buy(GroomerKind.Standard, first.Funds) && first.Mountain.Snowmaking.Enlarge(first.Funds));
            Go(first, hours);

            Assert.AreEqual(first.Mountain.HourOfDay == 20.0, first.Mountain.Groomers.Any(cat => cat.Activity != GroomerActivity.Parked), "the case is what its name says");

            var stored = first.Mountain.Capture();
            var second = Resort();
            second.Mountain.Restore(stored);
            Assert.AreEqual(Told(stored), Now(second));
            Assert.AreEqual(first.Mountain.Groomers, second.Mountain.Groomers, "the snowcats are where they were");
            Assert.AreEqual(first.Mountain.Snowmakers, second.Mountain.Snowmakers);

            var (paidBefore, version) = (first.Funds.Entries.Count, second.Mountain.SnowVersion);
            Go(first, 10 * 24);
            Go(second, 10 * 24);
            Assert.AreEqual(Now(first), Now(second));
            Assert.AreEqual(first.Funds.Entries.Skip(paidBefore).Select(e => (e.Category, e.Cents, e.Description)), second.Funds.Entries.Select(e => (e.Category, e.Cents, e.Description)));
            Assert.Greater(second.Funds.Entries.Count, 10, "there was work to pay for");
            Assert.Greater(second.Mountain.SnowVersion, version);
        }

        [Test]
        public void AStoredMountain_StaysAsItWas_AndFitsOnlyItsOwnTrails()
        {
            var lab = Resort();
            lab.Mountain.StartSeason(1);
            Go(lab, 60);
            var state = lab.Mountain.Capture();
            string stored = Told(state);
            Assert.AreEqual(Told(state, "G12"), Told(JsonUtility.FromJson<MountainState>(JsonUtility.ToJson(state)), "G12"), "any serializer can write it; Unity's own rounds the last digits");

            Go(lab, 60);
            lab.Snow.Trails.First().Care.Guns[0] = 3;
            Assert.AreEqual(stored, Told(state));

            var other = new SnowLab(Changing);
            other.Trail(300, length: 300);
            Assert.Throws<ArgumentException>(() => other.Mountain.Restore(state));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>A plain slope with trails on it and a weather to choose: the mountain without a resort (M10).</summary>
    sealed class SnowLab
    {
        /// <summary>300 m at the bottom, 30 % to the south, or to the north.</summary>
        public SnowLab(Func<int, DayWeather> weather = null, bool south = true, EconomySettings economy = null, long cash = 1_000_000)
        {
            _south = south;
            Weather = weather ?? (_ => Frost);
            var field = new HeightField(new MapFrame(sizeMeters: 1000.0, sampleSpacingMeters: 10.0), 300f);
            for (int i = 0; i < field.SampleCount; i++)
            {
                double north = field.Frame.SampleToMap(field.Frame.FromIndex(i)).North;
                field.SetAtIndex(i, (float)(300.0 + 0.3 * (south ? north : 1000.0 - north)));
            }

            Terrain = new TerrainQuery(field);
            Economy = economy ?? new EconomySettings();
            Funds = new Funds(cash, settings: Economy);
            Calendar = new SeasonCalendar(Economy.Region.Season);
            Mountain = new MountainOperations(Funds, Trails, () => ResortGraph.Build(Trails, null, new MapRect(440, 40, 560, 100)), new MapPoint(420, 60), Terrain, 300.0, Calendar, (day, before) => Weather(day - before), reservoirAt: new MapPoint(800, 200));
        }

        public static readonly DayWeather Frost = new DayWeather(-12, -6);

        public Func<int, DayWeather> Weather;
        public TrailNetwork Trails { get; } = new TrailNetwork();
        public TerrainQuery Terrain { get; }
        public EconomySettings Economy { get; }
        public Funds Funds { get; }
        public SeasonCalendar Calendar { get; }
        public MountainOperations Mountain { get; }
        public MountainSnow Snow => Mountain.Snow;

        readonly bool _south;

        /// <summary>A straight trail down the slope at <paramref name="east"/>, from 570 to 390 m; further along it is as many meters lower.</summary>
        public BuiltTrail Trail(double east = 500, double width = 24, DifficultyLevel level = DifficultyLevel.Green, double length = 600)
        {
            var line = new List<MapPoint>();
            for (double along = 0; along <= length + 1e-6; along += 2.0) line.Add(new MapPoint(east, _south ? 900 - along : 100 + along));
            var trail = new BuiltTrail(Trails.NextId, line, line, width, default, 0, difficulty: new DifficultyRating(level, level, DifficultyFactor.Pitch, 17, 50, width, 0, 90, 10));
            Trails.Add(trail);
            return trail;
        }

        /// <summary>Lets whole days pass from the season's first morning on.</summary>
        public SnowLab Days(int days)
        {
            Mountain.RunTo(Mountain.Hours + 24.0 * days);
            return this;
        }
    }

    /// <summary>How snow falls, lies, melts, freezes and wears (Steps 10.1–10.4).</summary>
    public sealed class SnowTests
    {
        static readonly SnowSettings S = new SnowSettings();

        static SnowPack Pack(double natural = 0, double loose = 0, double made = 0, double wet = 0, double ice = 0, double bumps = 0, double corduroy = 0) =>
            new SnowPack { NaturalCm = natural, LooseCm = loose, MadeCm = made, Wet = wet, Ice = ice, Bumps = bumps, Corduroy = corduroy };

        static SnowPack After(SnowPack pack, HourAir air, int hours, double exposure = 0)
        {
            for (int i = 0; i < hours; i++) pack.Weather(air, exposure, S);
            return pack;
        }

        // 10.1 The model

        [Test]
        public void ATrail_HasStretchesOfAbout50Meters_ThatAddUpToIt()
        {
            var lab = new SnowLab();
            var trail = lab.Trail();
            var snow = lab.Snow.Of(trail.Id);
            Assert.AreEqual(12, snow.Segments.Count);
            Assert.AreEqual((0.0, 600.0), (snow.Segments[0].FromMeters, snow.Segments[11].ToMeters));
            Assert.AreEqual(600 * Math.Sqrt(1.09) * 24, snow.AreaSquareMeters, 1.0);
            Assert.Greater(snow.Segments[0].ElevationMeters, snow.Segments[11].ElevationMeters + 150.0, "from the top");
            Assert.AreEqual(16.7, snow.Segments[5].SlopeDegrees, 0.2);
            Assert.That(snow.Segments[5].Exposure, Is.InRange(0.45, 0.6), "it looks south");
        }

        [Test]
        public void TheSameSeedAndSteps_GiveTheSameSnow_HoweverTimeIsCut()
        {
            DayWeather Changing(int day) => new DayWeather(-9 + (day + 30) % 11, 1 + (day + 30) % 11, snowCm: day % 4 == 0 ? 12 : 0, rainMm: day % 9 == 5 ? 10 : 0, cloud: (day + 30) % 3 / 3.0);
            var (leap, minutes) = (new SnowLab(Changing), new SnowLab(Changing));
            foreach (var lab in new[] { leap, minutes })
            {
                lab.Trail();
                lab.Mountain.StartSeason(1);
            }

            leap.Days(20);
            for (int i = 1; i <= 20 * 24 * 60; i++) minutes.Mountain.RunTo(minutes.Mountain.OpeningOf(1) + i / 60.0);
            Assert.AreEqual(leap.Snow.Version, minutes.Snow.Version, "a step an hour, no more");
            for (int i = 0; i < 12; i++) Assert.AreEqual(leap.Snow.Of(1)[i], minutes.Snow.Of(1)[i]);
            Assert.AreEqual(leap.Snow.Ground(new MapPoint(200, 800)), minutes.Snow.Ground(new MapPoint(200, 800)));
        }

        [Test]
        public void NoWaterIsLost_ThatDoesNotMeltOrWearOff()
        {
            var lab = new SnowLab(day => new DayWeather(-8 + (day + 30) % 9, 1 + (day + 30) % 9, snowCm: day % 3 == 0 ? 15 : 0, rainMm: day % 7 == 1 ? 8 : 0));
            var trail = lab.Trail();
            lab.Mountain.StartSeason(1);
            double start = lab.Snow.Of(trail.Id).WaterCubicMeters(S) - lab.Snow.FallenCubicMeters + lab.Snow.MeltedCubicMeters;
            Assert.AreEqual(0.0, start, 1e-6);
            for (int day = 0; day < 30; day++)
            {
                for (int i = 0; i < 300; i++) lab.Snow.Ski(trail.Id, 0, 600);
                lab.Days(1);
                foreach (var pack in Enumerable.Range(0, 12).Select(i => lab.Snow.Of(trail.Id)[i]))
                    Assert.IsTrue(pack.NaturalCm >= 0 && pack.LooseCm >= 0 && pack.LooseCm <= pack.NaturalCm + 1e-9 && pack.MadeCm >= 0 && pack.Wet >= 0 && pack.Wet <= 1 && pack.Ice >= 0 && pack.Ice <= 1, "day " + day);
            }

            Assert.Greater(lab.Snow.WornCubicMeters, 0.0);
            Assert.AreEqual(lab.Snow.FallenCubicMeters - lab.Snow.MeltedCubicMeters - lab.Snow.WornCubicMeters, lab.Snow.Of(trail.Id).WaterCubicMeters(S), 1e-6);
        }

        // 10.2 Weather

        [Test]
        public void HigherUp_ItIsColder_SnowsMore_AndRainTurnsToSnow()
        {
            var valley = new HourAir(1.0, 1.0, 2.0);
            var summit = valley.Higher(300, S);
            Assert.AreEqual(-0.95, summit.TemperatureC, 1e-9);
            Assert.AreEqual(1.3 + 1.6, summit.SnowCm, 1e-9);
            Assert.AreEqual(0.0, summit.RainMm);
        }

        [Test]
        public void NewSnow_SettlesToLessThanHalf_WithoutLosingWater()
        {
            var fresh = After(default, new HourAir(-8, 2.0), 10);
            Assert.Greater(fresh.DepthCm, 17.0);
            var later = After(fresh, new HourAir(-8), 24 * 10);
            Assert.That(later.DepthCm / 20.0, Is.InRange(0.4, 0.55));
            Assert.AreEqual(fresh.WaterMm(S), later.WaterMm(S), 1e-9);
        }

        [Test]
        public void MachineMadeSnow_OutlastsTheSameDepthOfNaturalSnow()
        {
            int Hours(SnowPack pack)
            {
                int n = 0;
                while (pack.DepthCm > 0.0 && n < 10_000) { pack.Weather(new HourAir(4.0), 0, S); n++; }
                return n;
            }

            Assert.Greater(Hours(Pack(made: 30)), 2 * Hours(Pack(natural: 30)));
        }

        [Test]
        public void SunAndWarmth_MeltMore_OnSouthernSlopes_LowDown()
        {
            DayWeather Spring(int day) => day < 1 ? new DayWeather(-8, -3, snowCm: 8) : new DayWeather(-4, 7, cloud: 0.1);
            var march = new EconomySettings();
            march.Region.Season = new SeasonSettings { Opens = DateRule.On(3, 10), Closes = DateRule.On(3, 31) };
            var (south, north) = (new SnowLab(Spring, economy: march), new SnowLab(Spring, south: false, economy: march));
            foreach (var lab in new[] { south, north })
            {
                lab.Trail();
                lab.Mountain.StartSeason(1);
                lab.Days(6);
            }

            var s = south.Snow.Of(1);
            Assert.Greater(s[0].DepthCm, s[11].DepthCm + 5.0, "it stays longer at the top");
            Assert.Greater(north.Snow.Of(1).AverageCm, south.Snow.Of(1).AverageCm + 3.0);
        }

        [Test]
        public void ANewTrail_InheritsTheSnowOnItsGround_AndMayStartBare()
        {
            var lab = new SnowLab(day => new DayWeather(-6, 5, snowCm: 5));
            lab.Mountain.StartSeason(1);
            lab.Days(5);
            var trail = lab.Trail();
            var snow = lab.Snow.Of(trail.Id);
            Assert.Greater(snow[0].DepthCm, snow[11].DepthCm);
            for (int i = 0; i < 12; i++)
            {
                Assert.AreEqual(lab.Snow.Ground(snow.Segments[i].Middle).NaturalCm, snow[i].NaturalCm, 0.5);
                Assert.AreEqual(0.0, snow[i].MadeCm);
            }

            var bare = new SnowLab(day => new DayWeather(3, 12));
            bare.Mountain.StartSeason(1);
            Assert.AreEqual(0.0, bare.Snow.Of(bare.Trail().Id).DeepestCm);
            Assert.AreEqual(0.0, bare.Snow.NaturalCover(new MapPoint(500, 900)));
        }

        // 10.3 Conditions

        [Test]
        public void ConditionsFollowFromWhatHappens()
        {
            var cold = new HourAir(-6);
            SnowCondition Of(SnowPack p) => p.Condition(20, S);
            var snowed = After(Pack(natural: 40), new HourAir(-6, 1.0), 12);
            Assert.AreEqual(SnowCondition.Powder, Of(snowed), "after snowfall");

            var groomed = snowed;
            groomed.Groom(S);
            Assert.AreEqual(SnowCondition.Groomed, Of(groomed), "after the snowcat");

            var skied = groomed;
            for (int i = 0; i < 8; i++) skied.Ski(100, 24, 10, Of(skied), S);
            Assert.AreEqual(SnowCondition.Hardpack, Of(skied), "after a busy day");

            var bumpy = skied;
            for (int i = 0; i < 40; i++) bumpy.Ski(100, 24, 18, Of(bumpy), S);
            Assert.AreEqual(SnowCondition.Moguls, Of(bumpy), "after days without a snowcat");
            var flat = skied;
            for (int i = 0; i < 40; i++) flat.Ski(100, 24, 5, Of(flat), S);
            Assert.AreEqual(SnowCondition.Hardpack, Of(flat), "on gentle ground no bumps form");

            var thaw = After(groomed, new HourAir(5, sun: 0.5), 5);
            Assert.AreEqual(SnowCondition.Slush, Of(thaw), "in warmth");
            Assert.AreEqual(SnowCondition.Slush, Of(After(groomed, new HourAir(2, rainMm: 1), 3)), "in rain");
            var frozen = After(thaw, cold, 12);
            Assert.AreEqual(SnowCondition.Icy, Of(frozen), "thawed and frozen again");
            frozen.Groom(S);
            Assert.AreEqual(SnowCondition.Groomed, Of(frozen), "the snowcat breaks the ice up");
            Assert.AreEqual(SnowCondition.ThinCover, Of(Pack(natural: 12, loose: 12)), "thin comes before powder");
        }

        // 10.4 Wear

        [Test]
        public void BusyAndNarrowTrails_WearFaster_AndSnowMakesUpForIt()
        {
            SnowPack Worn(int runs, double width, double slope = 12, SnowCondition condition = SnowCondition.Groomed)
            {
                var pack = Pack(natural: 60, corduroy: 1);
                pack.Ski(runs, width, slope, condition, S);
                return pack;
            }

            double Loss(SnowPack p) => 60.0 - p.DepthCm;
            Assert.AreEqual(2.0, Loss(Worn(1000, 24)) / Loss(Worn(500, 24)), 0.05);
            Assert.AreEqual(2.0, Loss(Worn(500, 12)) / Loss(Worn(500, 24)), 0.05);
            Assert.Greater(Loss(Worn(500, 24, condition: SnowCondition.Slush)), Loss(Worn(500, 24)));
            Assert.Less(Loss(Worn(500, 24, condition: SnowCondition.Powder)), Loss(Worn(500, 24)));
            Assert.That(Loss(Worn(1000, 24)), Is.InRange(0.3, 1.5), "a busy day takes about a centimeter");
            Assert.AreEqual(0.0, Worn(900, 24).Corduroy, 1e-9);
            var skied = Worn(1000, 24);
            var snowed = After(skied, new HourAir(-6, 1.0), 10);
            Assert.Greater(snowed.DepthCm, 60.0);
        }

        [Test]
        public void RunsCount_OnTheStretchesTheyCross_AndShowWithTheNextHour()
        {
            var lab = new SnowLab(day => new DayWeather(-9, -5, snowCm: day < 1 ? 8 : 0));
            var trail = lab.Trail();
            lab.Mountain.StartSeason(1);
            var snow = lab.Snow.Of(trail.Id);
            for (int i = 0; i < 500; i++) lab.Snow.Ski(trail.Id, 310, 600);
            Assert.AreEqual((0, 500), (snow.RunsWaiting(5), snow.RunsWaiting(6)));
            double untouched = snow[5].DepthCm, before = snow[6].DepthCm;
            lab.Mountain.RunTo(lab.Mountain.Hours + 0.5);
            Assert.AreEqual(before, snow[6].DepthCm);
            lab.Mountain.RunTo(lab.Mountain.Hours + 0.5);
            Assert.AreEqual(0, snow.RunsWaiting(6));
            Assert.Greater(before - snow[6].DepthCm, untouched - snow[5].DepthCm + 0.2);
            lab.Snow.Ski(99, 0, 600); // no such trail: nothing happens
        }

        [Test]
        public void EverySkill_HasItsOwnOpinionOfTheSnow_AndNobodyMindsAGroomedTrail()
        {
            var lab = new SnowLab();
            var trail = lab.Trail();
            var snow = lab.Snow.Of(trail.Id);
            var way = ResortGraph.Build(lab.Trails, null).PiecesOf(trail.Id);
            double Of(GuestSkill skill, SnowPack pack, int stretches = 12)
            {
                for (int i = 0; i < 12; i++) snow.Put(i, i < stretches ? pack : Pack(natural: 60, corduroy: 1));
                return lab.Snow.Opinion(way, skill).Liking;
            }

            foreach (GuestSkill skill in Enum.GetValues(typeof(GuestSkill)))
            {
                Assert.AreEqual(0.0, Of(skill, Pack(natural: 60, corduroy: 1)), 1e-9);
                double ice = Of(skill, Pack(natural: 60, ice: 1));
                Assert.Less(ice, -0.5);
                Assert.AreEqual(ice / 2, Of(skill, Pack(natural: 60, ice: 1), stretches: 6), 1e-9, "half of the way");
                Assert.Less(Of(skill, Pack(natural: 15, corduroy: 1)), -0.7, "between minimum and fair");
                Assert.That(Of(skill, Pack(natural: 22, corduroy: 1)), Is.InRange(-0.3, -0.05), "between fair and good");
            }

            var (powder, bumps) = (Pack(natural: 60, loose: 20), Pack(natural: 60, bumps: 1));
            Assert.IsTrue(Of(GuestSkill.Expert, powder) > 0.5 && Of(GuestSkill.Expert, bumps) > 0.3);
            Assert.IsTrue(Of(GuestSkill.Beginner, powder) < 0.0 && Of(GuestSkill.Beginner, bumps) < -0.5);
            Of(GuestSkill.Expert, bumps);
            Assert.AreEqual(SnowCondition.Moguls, lab.Snow.Opinion(way, GuestSkill.Expert).Main);
        }
    }
}

using System;
using System.Collections.Generic;
using ChairliftCo.Core.Sky;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Weather;

namespace ChairliftCo.Core.Snow
{
    /// <summary>What the surface of a stretch of trail is like to ski on (M10).</summary>
    public enum SnowCondition
    {
        Powder,
        Groomed,
        Hardpack,
        Icy,
        Slush,

        /// <summary>Too little snow, whatever its surface.</summary>
        ThinCover,
        Moguls,
    }

    /// <summary>
    /// What the mountain is like right now, for whatever draws it (M10, D109): the one contract between the simulation and the art. It is
    /// read-only, needs no engine and is cheap enough to ask every frame. Snow changes at most once a simulated hour and then
    /// <see cref="SnowVersion"/> does too; the hour, the weather and the equipment move on all the time.
    /// </summary>
    public interface IMountainConditions
    {
        /// <summary>Changes whenever the snow of a trail or of the mountain has, and when a trail is built or given up.</summary>
        int SnowVersion { get; }

        /// <summary>The snow of a trail in stretches of about 50 m, top first; none for an unknown trail.</summary>
        IReadOnlyList<SnowSegmentView> SegmentsOf(int trailId);

        /// <summary>Settled natural snow on ground nobody makes snow on, centimeters.</summary>
        double NaturalDepthCm(MapPoint point);

        /// <summary>How much of that ground is white: 0 bare, 1 covered.</summary>
        double NaturalCover(MapPoint point);

        DateTime Date { get; }

        /// <summary>Time of day, 0–24; it runs through the night.</summary>
        double HourOfDay { get; }

        /// <summary>The sun of <see cref="Date"/>.</summary>
        Daylight Daylight { get; }

        /// <summary>The weather of <see cref="Date"/>.</summary>
        DayWeather Weather { get; }

        /// <summary>Air temperature now at a height above sea level.</summary>
        double TemperatureAt(double elevationMeters);

        /// <summary>What falls now at a height above sea level.</summary>
        double SnowfallCmPerHour(double elevationMeters);

        double RainMmPerHour(double elevationMeters);

        /// <summary>Every snow gun, running or not, in the order of their ids.</summary>
        IReadOnlyList<SnowmakerView> Snowmakers { get; }

        /// <summary>The whole fleet, at work or parked, in the order of their ids.</summary>
        IReadOnlyList<GroomerView> Groomers { get; }

        /// <summary>The reservoirs snow is made from; none on a mountain without a place for one.</summary>
        IReadOnlyList<ReservoirView> Reservoirs { get; }
    }

    /// <summary>One stretch of a trail as it is now.</summary>
    public readonly struct SnowSegmentView
    {
        public SnowSegmentView(int trailId, int index, double fromMeters, double toMeters, SnowCondition condition, double naturalCm, double madeCm, double moguls, double groomedTonight, bool hasSnowmaking)
        {
            TrailId = trailId;
            Index = index;
            FromMeters = fromMeters;
            ToMeters = toMeters;
            Condition = condition;
            NaturalCm = naturalCm;
            MadeCm = madeCm;
            Moguls = moguls;
            GroomedTonight = groomedTonight;
            HasSnowmaking = hasSnowmaking;
        }

        public int TrailId { get; }

        /// <summary>Which stretch of the trail, from 0 at the top. It stays the same as long as the trail stands.</summary>
        public int Index { get; }

        /// <summary>Where it begins and ends along the centerline, horizontal meters from the trail's start.</summary>
        public double FromMeters { get; }

        public double ToMeters { get; }
        public SnowCondition Condition { get; }
        public double NaturalCm { get; }
        public double MadeCm { get; }
        public double DepthCm => NaturalCm + MadeCm;

        /// <summary>How far bumps have formed: 0 none, 1 fully grown.</summary>
        public double Moguls { get; }

        /// <summary>How much of it the snowcats have done this night, 0–1.</summary>
        public double GroomedTonight { get; }

        public bool HasSnowmaking { get; }
    }

    /// <summary>One snow gun beside a trail.</summary>
    public readonly struct SnowmakerView
    {
        public SnowmakerView(int id, int trailId, int segmentIndex, int level, MapPoint position, double directionDegrees, double output)
        {
            Id = id;
            TrailId = trailId;
            SegmentIndex = segmentIndex;
            Level = level;
            Position = position;
            DirectionDegrees = directionDegrees;
            Output = output;
        }

        /// <summary>Stays the same as long as the gun stands.</summary>
        public int Id { get; }

        public int TrailId { get; }
        public int SegmentIndex { get; }

        /// <summary>1–3.</summary>
        public int Level { get; }

        /// <summary>At the edge of the trail.</summary>
        public MapPoint Position { get; }

        /// <summary>Where it throws its snow: across the trail, 0 = north, clockwise.</summary>
        public double DirectionDegrees { get; }

        /// <summary>0 off, 1 all it can in full cold.</summary>
        public double Output { get; }

        public bool IsRunning => Output > 0.0;
    }

    public enum GroomerKind
    {
        Used,
        Standard,
        Advanced,
    }

    public enum GroomerActivity
    {
        Parked,

        /// <summary>On its way to a trail or home, the tiller up.</summary>
        Driving,
        Grooming,
    }

    /// <summary>One snowcat.</summary>
    public readonly struct GroomerView
    {
        public GroomerView(int id, GroomerKind kind, GroomerActivity activity, MapPoint position, double headingDegrees, int trailId, double progress)
        {
            Id = id;
            Kind = kind;
            Activity = activity;
            Position = position;
            HeadingDegrees = headingDegrees;
            TrailId = trailId;
            Progress = progress;
        }

        public int Id { get; }
        public GroomerKind Kind { get; }
        public GroomerActivity Activity { get; }
        public MapPoint Position { get; }

        /// <summary>Where it drives: 0 = north, clockwise.</summary>
        public double HeadingDegrees { get; }

        /// <summary>The trail it grooms or drives to; 0 when parked or on its way home.</summary>
        public int TrailId { get; }

        /// <summary>How much of its night's work is done, 0–1.</summary>
        public double Progress { get; }
    }

    /// <summary>A reservoir on the ground as it is: nothing is dug for it.</summary>
    public readonly struct ReservoirView
    {
        public ReservoirView(int id, int size, MapPoint position, double facingDegrees, double level)
        {
            Id = id;
            Size = size;
            Position = position;
            FacingDegrees = facingDegrees;
            Level = level;
        }

        public int Id { get; }

        /// <summary>1 small, 2 medium, 3 large.</summary>
        public int Size { get; }

        /// <summary>Its middle; the same for every size.</summary>
        public MapPoint Position { get; }

        /// <summary>Uphill, where the pump house stands: 0 = north, clockwise.</summary>
        public double FacingDegrees { get; }

        /// <summary>How full it is, 0–1.</summary>
        public double Level { get; }
    }
}

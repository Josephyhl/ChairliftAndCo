using System;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>
    /// Where the chairs of a detachable lift are drawn (D73). In the simulation every chair moves at line speed all the
    /// way round; a real express or gondola lets go of the fast rope in its stations and creeps past the platform, close
    /// behind the one before. So the drawn chair slows down to walking pace in each station and runs a few percent
    /// faster between them. It is at the load and the unload point exactly when the simulation says so, keeps its order,
    /// and takes the same time for a lap. Only the picture changes: boarding, rides, capacity and costs never read this.
    /// </summary>
    public sealed class LiftDisplayPace
    {
        /// <summary>About how fast chairs pass the platform, m/s.</summary>
        public const double StationMetersPerSecond = 1.3;

        /// <summary>Chairs brake and pick up speed over the outer half of the station's straight part.</summary>
        const double RampShare = 0.5;

        const double StepMeters = 0.5;

        readonly double _lap, _load, _unload;
        readonly double _up, _level, _upperTurn, _lowerTurn, _slowness;

        // Running total of the time a chair takes (in line-speed meters) from the load point to load + i × step.
        readonly double[] _time;
        readonly double _step, _timeToUnload;

        LiftDisplayPace(LiftCapacity capacity, double levelMeters)
        {
            var set = capacity.Chairs;
            var loop = set.Loop;
            _lap = loop.LengthMeters;
            _load = capacity.LoadDistanceMeters;
            _unload = capacity.UnloadDistanceMeters;
            _up = loop.UpStrandMeters;
            _upperTurn = loop.UpperTurnMeters;
            _lowerTurn = loop.LowerTurnMeters;
            _level = Math.Max(0.5, Math.Min(levelMeters, 0.25 * Math.Min(_up, loop.DownStrandMeters)));
            _slowness = Math.Max(1.0, set.LineSpeedMetersPerSecond / StationMetersPerSecond);

            int n = Math.Max(8, (int)Math.Ceiling(_lap / StepMeters));
            _step = _lap / n;
            _time = new double[n + 1];
            for (int i = 0; i < n; i++) _time[i + 1] = _time[i] + _step * (1.0 + (_slowness - 1.0) * SlowAt(_load + (i + 0.5) * _step));
            _timeToUnload = TimeTo(_unload - _load);
        }

        /// <summary>The pace of a built lift whose rope runs level for <paramref name="levelMeters"/> in front of each terminal; null for fixed-grip lifts.</summary>
        public static LiftDisplayPace For(LiftCapacity capacity, double levelMeters)
        {
            if (capacity == null) throw new ArgumentNullException(nameof(capacity));
            return capacity.Chairs.Preset.Detachable ? new LiftDisplayPace(capacity, levelMeters) : null;
        }

        /// <summary>Where along the loop a chair is drawn that the simulation has at <paramref name="distanceMeters"/>.</summary>
        public double Drawn(double distanceMeters)
        {
            double s = Wrap(distanceMeters - _load), ride = _unload - _load;
            double time = s <= ride
                ? _timeToUnload * (s / ride)
                : _timeToUnload + (_time[_time.Length - 1] - _timeToUnload) * ((s - ride) / (_lap - ride));

            int low = 0, high = _time.Length - 1;
            while (high - low > 1)
            {
                int middle = (low + high) / 2;
                if (_time[middle] <= time) low = middle;
                else high = middle;
            }

            double part = (time - _time[low]) / (_time[high] - _time[low]);
            return Wrap(_load + (low + part) * _step);
        }

        /// <summary>How far a chair drawn at <paramref name="distanceMeters"/> has slowed down: 0 on the line, 1 at the platform.</summary>
        public double SlowAt(double distanceMeters)
        {
            double d = Wrap(distanceMeters);
            // Meters into each station, measured from its mouth.
            double upper = Math.Min(d - (_up - _level), _up + _upperTurn + _level - d);
            double lower = d < _up ? _level - d : d - (_lap - _lowerTurn - _level);
            double t = Math.Max(upper, lower) / (_level * RampShare);
            t = Math.Max(0.0, Math.Min(1.0, t));
            return t * t * (3.0 - 2.0 * t);
        }

        double TimeTo(double meters)
        {
            double at = Math.Max(0.0, Math.Min(_time.Length - 1, meters / _step));
            int i = Math.Min((int)at, _time.Length - 2);
            return _time[i] + (_time[i + 1] - _time[i]) * (at - i);
        }

        double Wrap(double d)
        {
            d %= _lap;
            return d < 0.0 ? d + _lap : d;
        }
    }
}

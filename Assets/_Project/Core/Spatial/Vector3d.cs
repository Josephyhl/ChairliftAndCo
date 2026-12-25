using System;
using System.Globalization;

namespace ChairliftCo.Core.Spatial
{
    /// <summary>
    /// Minimal double-precision vector for engine-free Core code (directions, normals, offsets).
    /// Same axes as <see cref="WorldPosition"/>: X east, Y up, Z north.
    /// </summary>
    public readonly struct Vector3d : IEquatable<Vector3d>
    {
        public static readonly Vector3d Zero = new Vector3d(0, 0, 0);
        public static readonly Vector3d Up = new Vector3d(0, 1, 0);

        public readonly double X;
        public readonly double Y;
        public readonly double Z;

        public Vector3d(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

        /// <summary>Unit vector in the same direction. Throws for a zero vector.</summary>
        public Vector3d Normalized()
        {
            double length = Length;
            if (length == 0.0 || double.IsNaN(length))
            {
                throw new InvalidOperationException("Cannot normalize a zero or NaN vector.");
            }

            return new Vector3d(X / length, Y / length, Z / length);
        }

        public static Vector3d operator +(Vector3d a, Vector3d b) => new Vector3d(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector3d operator -(Vector3d a, Vector3d b) => new Vector3d(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vector3d operator *(Vector3d a, double s) => new Vector3d(a.X * s, a.Y * s, a.Z * s);

        public static double Dot(Vector3d a, Vector3d b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        /// <summary>Same formula as Unity's <c>Vector3.Cross</c>.</summary>
        public static Vector3d Cross(Vector3d a, Vector3d b) =>
            new Vector3d(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        public bool Equals(Vector3d other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        public override bool Equals(object obj) => obj is Vector3d other && Equals(other);
        public override int GetHashCode() => (X, Y, Z).GetHashCode();
        public static bool operator ==(Vector3d a, Vector3d b) => a.Equals(b);
        public static bool operator !=(Vector3d a, Vector3d b) => !a.Equals(b);

        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "({0:0.#####}, {1:0.#####}, {2:0.#####})", X, Y, Z);
    }
}

using System;
using System.Globalization;

namespace DanCI.Structural.Steel.Geometry
{
    /// <summary>
    /// Point du repere global de la charpente, en <b>millimetres</b>.
    /// X suit la longueur du batiment, Y la portee, Z la verticale. L'origine est le pied du
    /// poteau gauche du premier portique. La conversion en pieds Revit se fait uniquement
    /// dans la couche Revit, avec <c>UnitConverter</c>.
    /// </summary>
    public readonly struct Point3 : IEquatable<Point3>
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public Point3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vector3 operator -(Point3 a, Point3 b)
        {
            return new Vector3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        }

        public static Point3 operator +(Point3 p, Vector3 v)
        {
            return new Point3(p.X + v.X, p.Y + v.Y, p.Z + v.Z);
        }

        public double DistanceTo(Point3 other)
        {
            return (other - this).Length;
        }

        public bool IsAlmostEqualTo(Point3 other, double toleranceMm = 0.01)
        {
            return DistanceTo(other) <= toleranceMm;
        }

        public bool Equals(Point3 other)
        {
            return X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);
        }

        public override bool Equals(object obj)
        {
            return obj is Point3 other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(X, Y, Z);
        }

        /// <summary>Forme canonique au dixieme de millimetre, utilisee par les signatures.</summary>
        public string ToCanonicalString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0};{1:0.0};{2:0.0}",
                Round(X), Round(Y), Round(Z));
        }

        private static double Round(double value)
        {
            double r = Math.Round(value, 1, MidpointRounding.AwayFromZero);
            return r == 0.0 ? 0.0 : r; // supprime le -0.0
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:0.#}, {1:0.#}, {2:0.#})", X, Y, Z);
        }
    }

    /// <summary>Vecteur du repere global, en millimetres (ou sans dimension s'il est unitaire).</summary>
    public readonly struct Vector3
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }

        public Vector3(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static readonly Vector3 UnitX = new Vector3(1, 0, 0);
        public static readonly Vector3 UnitY = new Vector3(0, 1, 0);
        public static readonly Vector3 UnitZ = new Vector3(0, 0, 1);

        public double Length
        {
            get { return Math.Sqrt(X * X + Y * Y + Z * Z); }
        }

        public Vector3 Normalize()
        {
            double l = Length;
            if (l < 1e-12) throw new InvalidOperationException("Vecteur nul : direction indefinie.");
            return new Vector3(X / l, Y / l, Z / l);
        }

        public static Vector3 operator *(Vector3 v, double k)
        {
            return new Vector3(v.X * k, v.Y * k, v.Z * k);
        }

        public static Vector3 operator -(Vector3 v)
        {
            return new Vector3(-v.X, -v.Y, -v.Z);
        }

        public double Dot(Vector3 other)
        {
            return X * other.X + Y * other.Y + Z * other.Z;
        }

        public Vector3 Cross(Vector3 o)
        {
            return new Vector3(Y * o.Z - Z * o.Y, Z * o.X - X * o.Z, X * o.Y - Y * o.X);
        }

        public string ToCanonicalString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0000};{1:0.0000};{2:0.0000}",
                Clean(X), Clean(Y), Clean(Z));
        }

        private static double Clean(double value)
        {
            double r = Math.Round(value, 4, MidpointRounding.AwayFromZero);
            return r == 0.0 ? 0.0 : r;
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "[{0:0.###}, {1:0.###}, {2:0.###}]", X, Y, Z);
        }
    }
}

using System.Collections.Generic;
using ChairliftCo.Core.Guests;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;

namespace ChairliftCo.Runtime.Guests
{
    /// <summary>
    /// Builds placeholder low-poly guests (Step 5.2): a skier (two skis, poles, parallel stance facing the
    /// way it travels) and a snowboarder (one board, sideways stance facing its right, arms out for balance),
    /// both crouched as when sliding, about 1.7 m tall, in a bright jacket over dark pants, helmet and
    /// goggles. Rounded low-poly shapes (owner A5): capsule limbs, ellipsoid body, helmet, boots and
    /// gloves with smooth normals; jacket hem and collar in a darker shade, goggle lens and strap, bindings,
    /// upturned ski tips, pole baskets, a board with rounded nose and tail. Vertex colors for the
    /// vertex-color shader. Figure space: origin on the snow under the feet, +Z the direction of
    /// travel, +Y up, +X to the right of travel.
    /// </summary>
    public static class GuestFigureFactory
    {
        /// <summary>Shader used for guests (the same flat vertex-color shader as conifers and chairs).</summary>
        public const string ShaderName = ConiferMeshFactory.ShaderName;

        /// <summary>Bright jackets (design: reserve bright jackets for moving guests), indexed by <see cref="Guest.Jacket"/>.</summary>
        public static readonly Color[] Jackets =
        {
            new Color(0.86f, 0.16f, 0.14f), // red
            new Color(0.96f, 0.50f, 0.10f), // orange
            new Color(0.98f, 0.82f, 0.12f), // yellow
            new Color(0.50f, 0.80f, 0.18f), // lime
            new Color(0.10f, 0.70f, 0.66f), // teal
            new Color(0.16f, 0.40f, 0.90f), // blue
            new Color(0.88f, 0.20f, 0.62f), // magenta
            new Color(0.52f, 0.26f, 0.84f), // purple
        };

        public static readonly Color PantsColor = new Color(0.13f, 0.15f, 0.22f);
        public static readonly Color HelmetColor = new Color(0.12f, 0.13f, 0.16f);
        public static readonly Color GogglesColor = new Color(0.95f, 0.62f, 0.16f);
        public static readonly Color FaceColor = new Color(0.92f, 0.76f, 0.62f);
        public static readonly Color GloveColor = new Color(0.08f, 0.08f, 0.10f);
        public static readonly Color GearColor = new Color(0.20f, 0.22f, 0.27f);
        public static readonly Color PoleColor = new Color(0.62f, 0.64f, 0.68f);
        public static readonly Color BootColor = new Color(0.16f, 0.17f, 0.2f);
        public static readonly Color BindingColor = new Color(0.3f, 0.32f, 0.36f);

        public const float SkiLengthMeters = 1.65f;
        public const float BoardLengthMeters = 1.55f;

        /// <summary>The jacket color for an index (wraps around the palette).</summary>
        public static Color Jacket(int index) => Jackets[((index % Jackets.Length) + Jackets.Length) % Jackets.Length];

        /// <summary>A guest's figure: a skier or a snowboarder in the jacket at <paramref name="jacket"/>.</summary>
        public static Mesh Create(GuestEquipment equipment, int jacket)
        {
            var b = new Builder();
            var color = Jacket(jacket);
            if (equipment == GuestEquipment.Snowboard) Snowboarder(b, color);
            else Skier(b, color);
            return b.ToMesh($"{equipment} ({jacket % Jackets.Length})");
        }

        /// <summary>The same guest for where it is a few pixels high (Step 13.4): a jacket, legs, a helmet and what it stands on, a tenth of the triangles.</summary>
        public static Mesh CreateDistant(GuestEquipment equipment, int jacket)
        {
            var b = new Builder();
            var color = Jacket(jacket);
            if (equipment == GuestEquipment.Snowboard)
            {
                b.Box(new Vector3(0f, 0.02f, 0f), new Vector3(0.27f, 0.04f, BoardLengthMeters), Quaternion.identity, GearColor);
                b.Box(new Vector3(0.05f, 0.5f, 0f), new Vector3(0.2f, 0.92f, 0.5f), Quaternion.identity, PantsColor);
                b.Box(new Vector3(0.1f, 1.22f, 0.01f), new Vector3(0.18f, 0.16f, 1.05f), Quaternion.identity, color); // both arms out
                b.Ellipsoid(new Vector3(0.06f, 1.2f, 0.015f), new Vector3(0.16f, 0.3f, 0.23f), Quaternion.identity, color, 3, 6);
                b.Ellipsoid(new Vector3(0.15f, 1.59f, 0.06f), new Vector3(0.125f, 0.13f, 0.125f), Quaternion.identity, HelmetColor, 3, 6);
            }
            else
            {
                for (int s = -1; s <= 1; s += 2) b.Box(new Vector3(0.12f * s, 0.02f, 0.04f), new Vector3(0.085f, 0.04f, SkiLengthMeters), Quaternion.identity, GearColor);
                b.Box(new Vector3(0f, 0.55f, 0.05f), new Vector3(0.34f, 0.9f, 0.22f), Quaternion.identity, PantsColor);
                b.Box(new Vector3(0f, 1.2f, 0.27f), new Vector3(0.64f, 0.14f, 0.3f), Quaternion.Euler(-25f, 0f, 0f), color); // both arms, poles in front
                b.Ellipsoid(new Vector3(0f, 1.22f, 0.065f), new Vector3(0.22f, 0.3f, 0.15f), Quaternion.Euler(20f, 0f, 0f), color, 3, 6);
                b.Ellipsoid(new Vector3(0f, 1.61f, 0.2f), new Vector3(0.12f, 0.13f, 0.13f), Quaternion.identity, HelmetColor, 3, 6);
            }

            return b.ToMesh($"{equipment} ({jacket % Jackets.Length}) from afar");
        }

        static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);

        static void Skier(Builder b, Color jacket)
        {
            var trim = Shade(jacket, 0.72f);
            for (int s = -1; s <= 1; s += 2)
            {
                float x = 0.12f * s;
                // Ski: thin plank with a tip turned up at the front and a slight kick at the tail.
                b.Box(new Vector3(x, 0.012f, 0.02f), new Vector3(0.085f, 0.024f, SkiLengthMeters - 0.22f), Quaternion.identity, GearColor);
                b.Box(new Vector3(x, 0.035f, 0.02f + (SkiLengthMeters - 0.22f) / 2f + 0.07f), new Vector3(0.085f, 0.022f, 0.17f), Quaternion.Euler(-24f, 0f, 0f), GearColor);
                b.Box(new Vector3(x, 0.022f, 0.02f - (SkiLengthMeters - 0.22f) / 2f - 0.04f), new Vector3(0.085f, 0.022f, 0.1f), Quaternion.Euler(12f, 0f, 0f), GearColor);
                b.Box(new Vector3(x, 0.035f, 0.02f), new Vector3(0.07f, 0.03f, 0.2f), Quaternion.identity, BindingColor); // binding
                b.Ellipsoid(new Vector3(x, 0.12f, 0.03f), new Vector3(0.068f, 0.1f, 0.15f), Quaternion.identity, BootColor, 4, 8); // boot
                var ankle = new Vector3(x, 0.2f, 0.03f);
                var knee = new Vector3(x, 0.58f, 0.18f);
                var hip = new Vector3(0.1f * s, 0.95f, -0.02f);
                b.Capsule(ankle, knee, 0.076f, PantsColor);
                b.Capsule(knee, hip, 0.095f, PantsColor);
                var shoulder = new Vector3(0.21f * s, 1.4f, 0.11f);
                var elbow = new Vector3(0.27f * s, 1.17f, 0.27f);
                var hand = new Vector3(0.28f * s, 1.05f, 0.49f);
                b.Capsule(shoulder, elbow, 0.066f, jacket);
                b.Capsule(elbow, hand, 0.06f, jacket);
                b.Ellipsoid(hand, new Vector3(0.05f, 0.055f, 0.06f), Quaternion.identity, GloveColor, 4, 6);
                var tip = new Vector3(0.33f * s, 0.03f, 0.11f);
                b.Capsule(hand + new Vector3(0f, 0.06f, 0f), tip, 0.011f, PoleColor, 4, 1); // pole, grip above the glove
                b.Ellipsoid(Vector3.Lerp(tip, hand, 0.08f), new Vector3(0.045f, 0.008f, 0.045f), Quaternion.identity, GearColor, 2, 6); // basket
            }

            b.Ellipsoid(new Vector3(0f, 0.97f, -0.02f), new Vector3(0.17f, 0.11f, 0.13f), Quaternion.identity, PantsColor); // hips
            var torsoRot = Quaternion.FromToRotation(Vector3.up, new Vector3(0f, 0.48f, 0.17f).normalized);
            b.Ellipsoid(new Vector3(0f, 1.22f, 0.065f), new Vector3(0.2f, 0.28f, 0.135f), torsoRot, jacket); // jacket body
            b.Ellipsoid(new Vector3(0f, 1.02f, -0.005f), new Vector3(0.19f, 0.06f, 0.13f), torsoRot, trim, 4, 10); // jacket hem
            b.Ellipsoid(new Vector3(0f, 1.44f, 0.15f), new Vector3(0.09f, 0.05f, 0.08f), torsoRot, trim, 4, 8); // collar
            Head(b, new Vector3(0f, 1.6f, 0.2f), Quaternion.identity);
        }

        static void Snowboarder(Builder b, Color jacket)
        {
            var trim = Shade(jacket, 0.72f);
            // Board with rounded nose and tail; regular stance: left foot forward (+Z), body and face toward +X.
            float half = BoardLengthMeters / 2f;
            b.Box(new Vector3(0f, 0.012f, 0f), new Vector3(0.27f, 0.024f, BoardLengthMeters - 0.3f), Quaternion.identity, GearColor);
            b.Ellipsoid(new Vector3(0f, 0.03f, half - 0.15f), new Vector3(0.135f, 0.014f, 0.15f), Quaternion.Euler(-14f, 0f, 0f), GearColor, 3, 10); // nose
            b.Ellipsoid(new Vector3(0f, 0.03f, -half + 0.15f), new Vector3(0.135f, 0.014f, 0.15f), Quaternion.Euler(14f, 0f, 0f), GearColor, 3, 10); // tail
            for (int f = -1; f <= 1; f += 2)
            {
                float z = 0.26f * f;
                b.Box(new Vector3(-0.07f, 0.12f, z), new Vector3(0.03f, 0.18f, 0.14f), Quaternion.Euler(0f, 0f, 12f), BindingColor); // highback
                b.Box(new Vector3(0f, 0.035f, z), new Vector3(0.24f, 0.03f, 0.14f), Quaternion.identity, BindingColor); // binding plate
                b.Ellipsoid(new Vector3(0.02f, 0.11f, z), new Vector3(0.14f, 0.09f, 0.07f), Quaternion.identity, BootColor, 4, 8); // boot, across the board
                var ankle = new Vector3(0f, 0.2f, z);
                var knee = new Vector3(0.16f, 0.56f, z * 0.95f);
                var hip = new Vector3(0f, 0.93f, z * 0.5f);
                b.Capsule(ankle, knee, 0.082f, PantsColor); // baggier than ski pants
                b.Capsule(knee, hip, 0.1f, PantsColor);
                var shoulder = new Vector3(0.1f, 1.39f, 0.18f * f);
                var hand = f > 0 ? new Vector3(0.18f, 1.06f, 0.52f) : new Vector3(0.1f, 1.08f, -0.5f);
                var elbow = (shoulder + hand) * 0.5f + new Vector3(0.06f, 0f, 0f);
                b.Capsule(shoulder, elbow, 0.068f, jacket);
                b.Capsule(elbow, hand, 0.062f, jacket);
                b.Ellipsoid(hand, new Vector3(0.06f, 0.06f, 0.06f), Quaternion.identity, GloveColor, 4, 6); // mittens
            }

            b.Ellipsoid(new Vector3(0f, 0.96f, 0f), new Vector3(0.12f, 0.11f, 0.19f), Quaternion.identity, PantsColor); // hips
            var torsoRot = Quaternion.FromToRotation(Vector3.up, new Vector3(0.12f, 0.48f, 0.03f).normalized);
            b.Ellipsoid(new Vector3(0.06f, 1.2f, 0.015f), new Vector3(0.14f, 0.29f, 0.21f), torsoRot, jacket); // jacket body, longer cut
            b.Ellipsoid(new Vector3(0.015f, 0.98f, 0.005f), new Vector3(0.135f, 0.06f, 0.2f), torsoRot, trim, 4, 10); // hem
            b.Ellipsoid(new Vector3(0.11f, 1.43f, 0.03f), new Vector3(0.08f, 0.05f, 0.09f), torsoRot, trim, 4, 8); // collar
            // Facing +X turned 40° toward +Z: Euler(0, -40, 0) maps +X to (cos 40°, 0, sin 40°).
            Head(b, new Vector3(0.15f, 1.58f, 0.06f), Quaternion.Euler(0f, -40f, 0f) * Quaternion.Euler(0f, 90f, 0f));
        }

        /// <summary>Round helmet with goggles and strap, a bit of face below, looking along +Z (rotated by <paramref name="facing"/>).</summary>
        static void Head(Builder b, Vector3 center, Quaternion facing)
        {
            b.Ellipsoid(center + facing * new Vector3(0f, -0.06f, 0.035f), new Vector3(0.075f, 0.07f, 0.075f), facing, FaceColor, 4, 8); // face and chin
            b.Ellipsoid(center + facing * new Vector3(0f, 0.025f, -0.01f), new Vector3(0.118f, 0.115f, 0.13f), facing, HelmetColor); // helmet
            b.Ellipsoid(center + facing * new Vector3(0f, 0.0f, -0.005f), new Vector3(0.125f, 0.03f, 0.135f), facing, GloveColor, 2, 10); // goggle strap
            b.Ellipsoid(center + facing * new Vector3(0f, 0.0f, 0.1f), new Vector3(0.085f, 0.036f, 0.04f), facing, GogglesColor, 3, 8); // lens
        }

        /// <summary>Collects boxes (flat) and ellipsoids and capsules (smooth, rounded) into one vertex-colored mesh.</summary>
        sealed class Builder
        {
            readonly List<Vector3> _v = new List<Vector3>();
            readonly List<Vector3> _n = new List<Vector3>();
            readonly List<Color> _c = new List<Color>();
            readonly List<int> _t = new List<int>();

            public void Box(Vector3 center, Vector3 size, Quaternion rotation, Color color)
            {
                var half = size * 0.5f;
                var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
                for (int a = 0; a < 3; a++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var normal = axes[a] * sign;
                    var u = axes[(a + 1) % 3];
                    var w = axes[(a + 2) % 3];
                    var faceCenter = Vector3.Scale(normal, half);
                    var du = Vector3.Scale(u, half);
                    var dw = Vector3.Scale(w, half);
                    var p0 = faceCenter - du - dw;
                    var p1 = faceCenter + du - dw;
                    var p2 = faceCenter + du + dw;
                    var p3 = faceCenter - du + dw;
                    bool outward = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), normal) > 0f;
                    int i = _v.Count;
                    foreach (var p in new[] { p0, p1, p2, p3 })
                    {
                        _v.Add(center + rotation * p);
                        _n.Add(rotation * normal);
                        _c.Add(color);
                    }

                    // Unity's front face: Cross(b - a, c - a) points out of the face.
                    if (outward)
                    {
                        _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
                        _t.Add(i); _t.Add(i + 2); _t.Add(i + 3);
                    }
                    else
                    {
                        _t.Add(i); _t.Add(i + 2); _t.Add(i + 1);
                        _t.Add(i); _t.Add(i + 3); _t.Add(i + 2);
                    }
                }
            }

            /// <summary>An ellipsoid with smooth normals: <paramref name="lat"/> rings by <paramref name="lon"/> segments.</summary>
            public void Ellipsoid(Vector3 center, Vector3 radii, Quaternion rotation, Color color, int lat = 6, int lon = 10)
            {
                int start = _v.Count;
                for (int j = 0; j <= lat; j++)
                {
                    float phi = Mathf.PI * j / lat - Mathf.PI / 2f;
                    for (int i = 0; i <= lon; i++)
                    {
                        float theta = 2f * Mathf.PI * i / lon;
                        var unit = new Vector3(Mathf.Cos(phi) * Mathf.Cos(theta), Mathf.Sin(phi), Mathf.Cos(phi) * Mathf.Sin(theta));
                        _v.Add(center + rotation * Vector3.Scale(unit, radii));
                        _n.Add((rotation * new Vector3(unit.x / radii.x, unit.y / radii.y, unit.z / radii.z)).normalized);
                        _c.Add(color);
                    }
                }

                Grid(start, lat, lon);
            }

            /// <summary>A capsule from <paramref name="a"/> to <paramref name="b"/> of <paramref name="radius"/>: a tube with round ends, smooth normals.</summary>
            public void Capsule(Vector3 a, Vector3 b, float radius, Color color, int sides = 7, int capRings = 2)
            {
                var axis = b - a;
                float half = axis.magnitude * 0.5f;
                var rotation = Quaternion.FromToRotation(Vector3.up, axis.normalized);
                var center = (a + b) * 0.5f;
                int start = _v.Count;
                int rows = 2 * capRings + 1; // rings: lower cap (incl. pole) … equator twice … upper cap (incl. pole)
                for (int j = 0; j <= rows; j++)
                {
                    bool upper = j > capRings;
                    int k = upper ? j - 1 : j; // 0 … 2·capRings
                    float phi = Mathf.PI * k / (2 * capRings) - Mathf.PI / 2f;
                    float offset = upper ? half : -half;
                    for (int i = 0; i <= sides; i++)
                    {
                        float theta = 2f * Mathf.PI * i / sides;
                        var dir = new Vector3(Mathf.Cos(phi) * Mathf.Cos(theta), Mathf.Sin(phi), Mathf.Cos(phi) * Mathf.Sin(theta));
                        _v.Add(center + rotation * (dir * radius + Vector3.up * offset));
                        _n.Add(rotation * dir);
                        _c.Add(color);
                    }
                }

                Grid(start, rows, sides);
            }

            /// <summary>Triangles over a (rows + 1) × (cols + 1) vertex grid, each wound to face along its vertices' normals.</summary>
            void Grid(int start, int rows, int cols)
            {
                for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    int a = start + j * (cols + 1) + i, b = a + 1, c = a + cols + 1, d = c + 1;
                    Triangle(a, c, b);
                    Triangle(b, c, d);
                }
            }

            void Triangle(int a, int b, int c)
            {
                var cross = Vector3.Cross(_v[b] - _v[a], _v[c] - _v[a]);
                if (cross.sqrMagnitude < 1e-14f) return; // collapsed at a pole
                if (Vector3.Dot(cross, _n[a] + _n[b] + _n[c]) > 0f) { _t.Add(a); _t.Add(b); _t.Add(c); }
                else { _t.Add(a); _t.Add(c); _t.Add(b); }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = "Guest " + name, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(_v);
                mesh.SetNormals(_n);
                mesh.SetColors(_c);
                mesh.SetTriangles(_t, 0, calculateBounds: true);
                return mesh;
            }
        }
    }
}

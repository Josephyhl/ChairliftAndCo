using System.Collections.Generic;
using ChairliftCo.Core.Snow;
using ChairliftCo.Runtime.Construction;
using UnityEngine;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// Snow guns and groomers in simple shapes (M10 art, 10.3 and 10.4), original designs of this game. Everything looks along +Z,
    /// stands on y = 0 and is in meters. Meshes are made once and shared by everything that shows them; vertex colors are linear and
    /// one material (Faceted Vertex Color) draws them all.
    /// </summary>
    public static class EquipmentMeshes
    {
        static readonly Color Iron = new Color(0.040f, 0.046f, 0.058f), Steel = new Color(0.30f, 0.33f, 0.38f), Rubber = new Color(0.030f, 0.031f, 0.036f),
            White = new Color(0.72f, 0.74f, 0.76f), Glass = new Color(0.050f, 0.085f, 0.130f, 0.80f), Brass = new Color(0.42f, 0.30f, 0.12f),
            Lamp = new Color(1.00f, 0.88f, 0.60f, 0.05f), Beacon = new Color(1.00f, 0.42f, 0.06f, 0.10f), TailLight = new Color(0.62f, 0.03f, 0.02f, 0.35f);

        static readonly Dictionary<string, Mesh> Made = new Dictionary<string, Mesh>();

        static Mesh Get(string name, System.Action<PropMeshBuilder> draw)
        {
            if (Made.TryGetValue(name, out var mesh) && mesh != null) return mesh;
            var m = new PropMeshBuilder();
            draw(m);
            return Made[name] = m.ToMesh(name);
        }

        static void In(PropMeshBuilder m, Vector3 at, Quaternion turn, System.Action draw)
        {
            var before = m.Transform;
            m.Transform = before * Matrix4x4.TRS(at, turn, Vector3.one);
            draw();
            m.Transform = before;
        }

        // ---- Snow guns ----

        /// <summary>Guns stand a little larger than life, to be found from the management camera.</summary>
        public const float GunScale = 1.3f;

        /// <summary>A gun's measures: where its barrel sits, how steeply it aims, and how strong its mist is.</summary>
        public readonly struct GunShape
        {
            public GunShape(float height, float pitch, float radius, float length, float throwMeters, Color accent)
            {
                Head = new Vector3(0f, height, 0f);
                Pitch = pitch;
                Radius = radius;
                Length = length;
                ThrowMeters = throwMeters;
                Accent = accent;
            }

            /// <summary>Middle of the barrel above the ground.</summary>
            public Vector3 Head { get; }

            public float Pitch { get; }
            public float Radius { get; }
            public float Length { get; }

            /// <summary>How far the mist flies at full output.</summary>
            public float ThrowMeters { get; }

            public Color Accent { get; }
            public Quaternion Aim => Quaternion.Euler(-Pitch, 0f, 0f);

            /// <summary>The barrel's mouth, where the mist begins.</summary>
            public Vector3 Mouth => Head + Aim * new Vector3(0f, 0f, 0.55f * Length);
        }

        static readonly GunShape[] Guns =
        {
            new GunShape(1.75f, 24f, 0.40f, 0.95f, 15f, new Color(0.62f, 0.40f, 0.07f)),  // ochre
            new GunShape(2.55f, 28f, 0.60f, 1.45f, 22f, new Color(0.60f, 0.155f, 0.045f)), // rust red
            new GunShape(4.70f, 32f, 0.70f, 1.75f, 30f, new Color(0.045f, 0.26f, 0.36f)),  // petrol
        };

        public static GunShape Gun(int level) => Guns[Mathf.Clamp(level, 1, 3) - 1];

        /// <summary>Frame, barrel, nozzles and pump of a gun of <paramref name="level"/> 1–3.</summary>
        public static Mesh GunBody(int level) => Get("Snow Gun " + level, m =>
        {
            var g = Gun(level);
            if (level == 1) Tripod(m, g);
            else if (level == 2) Cradle(m, g);
            else Tower(m, g);
            In(m, g.Head, g.Aim, () => Barrel(m, g, level));
        });

        static void Barrel(PropMeshBuilder m, GunShape g, int level)
        {
            int sides = level == 1 ? 12 : 16;
            float r = g.Radius, half = g.Length / 2f;
            // The drum opens to the front in rings: intake, drum, nozzle collar.
            var turn = Quaternion.Euler(90f, 0f, 0f); // the turned form's axis lies along +Z
            In(m, Vector3.zero, turn, () =>
            {
                m.Turned(Vector3.zero, new[] { new Vector2(1.16f * r, -half), new Vector2(1.16f * r, -half + 0.10f), new Vector2(r, -half + 0.24f), new Vector2(r, 0.55f * half) }, sides, g.Accent);
                m.Turned(Vector3.zero, new[] { new Vector2(r, 0.55f * half), new Vector2(1.13f * r, 0.62f * half), new Vector2(1.13f * r, half), new Vector2(0.92f * r, half) }, sides, level == 3 ? White : Steel);
                m.Turned(Vector3.zero, new[] { new Vector2(0.92f * r, half), new Vector2(0.84f * r, -half + 0.12f) }, sides, Iron); // seen from inside
                m.Turned(Vector3.zero, new[] { new Vector2(0.92f * r, -half + 0.12f), new Vector2(1.16f * r, -half) }, sides, Steel);
            });
            for (int i = 0; i < sides; i++)
            {
                float a = 2f * Mathf.PI * i / sides;
                var out_ = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                m.Box(out_ * (1.04f * r) + Vector3.forward * (half + 0.03f), new Vector3(0.055f, 0.055f, 0.08f) * (0.7f + r), level == 1 ? Brass : Iron);
            }

            // Motor behind, held by three spokes; the fan turns in front of it.
            m.Tube(new Vector3(0f, 0f, -half - 0.02f), new Vector3(0f, 0f, -half + 0.34f * g.Length), 0.34f * r, 0.26f * r, 10, Steel);
            for (int i = 0; i < 3; i++)
            {
                float a = 2f * Mathf.PI * (i + 0.25f) / 3f;
                m.Tube(new Vector3(0f, 0f, -half + 0.05f), new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * r + Vector3.forward * (-half + 0.05f), 0.03f, 0.03f, 5, Steel, false);
            }

            if (level < 2) return;
            // Second ring of nozzles and the compressor on top.
            m.Box(new Vector3(0f, r + 0.17f, -0.12f * g.Length), new Vector3(0.62f * r, 0.26f, 0.52f * g.Length), level == 3 ? White : Iron, 0.04f);
            if (level == 3) m.Box(new Vector3(0f, r + 0.34f, -0.02f * g.Length), new Vector3(0.10f, 0.10f, 0.10f), Beacon, 0.02f);
        }

        static void Tripod(PropMeshBuilder m, GunShape g)
        {
            // A welded sledge frame on two skis, a hand crank and a coiled hose.
            foreach (float side in new[] { -1f, 1f })
            {
                m.Box(new Vector3(side * 0.46f, 0.05f, 0f), new Vector3(0.12f, 0.07f, 1.7f), Iron, 0.02f);
                m.Tube(new Vector3(side * 0.46f, 0.08f, 0.55f), new Vector3(side * 0.36f, g.Head.y - 0.12f, 0.02f), 0.035f, 0.035f, 6, Steel);
                m.Tube(new Vector3(side * 0.46f, 0.08f, -0.60f), new Vector3(side * 0.36f, g.Head.y - 0.12f, -0.02f), 0.035f, 0.035f, 6, Steel);
                m.Box(new Vector3(side * 0.44f, g.Head.y, 0f), new Vector3(0.05f, 0.34f, 0.22f), Steel, 0.01f);
            }

            m.Tube(new Vector3(-0.46f, 0.12f, -0.55f), new Vector3(0.46f, 0.12f, -0.55f), 0.03f, 0.03f, 6, Steel);
            m.Tube(new Vector3(-0.46f, 0.12f, 0.50f), new Vector3(0.46f, 0.12f, 0.50f), 0.03f, 0.03f, 6, Steel);
            m.Box(new Vector3(0f, 0.36f, -0.30f), new Vector3(0.50f, 0.46f, 0.42f), g.Accent, 0.04f); // pump
            m.Pipe(PropMeshBuilder.Curve(4, new Vector3(0.10f, 0.50f, -0.12f), new Vector3(0.22f, 0.85f, 0.10f), new Vector3(0.10f, 1.35f, 0.18f)), 0.035f, 5, Rubber);
        }

        static void Cradle(PropMeshBuilder m, GunShape g)
        {
            // A three-wheeled carriage with a turntable, fork and control cabinet.
            foreach (float side in new[] { -1f, 1f })
            {
                m.Tube(new Vector3(side * 0.78f - 0.12f, 0.36f, -0.55f), new Vector3(side * 0.78f + 0.12f, 0.36f, -0.55f), 0.36f, 0.36f, 12, Rubber);
                m.Tube(new Vector3(side * 0.78f - 0.13f, 0.36f, -0.55f), new Vector3(side * 0.78f + 0.13f, 0.36f, -0.55f), 0.17f, 0.17f, 8, Steel);
                m.Tube(new Vector3(side * 0.62f, 0.42f, -0.55f), new Vector3(0f, 0.55f, 0.95f), 0.06f, 0.06f, 6, Steel);
                m.Box(new Vector3(side * (g.Radius + 0.10f), 0.5f * (1.05f + g.Head.y), 0f), new Vector3(0.10f, g.Head.y - 0.95f + 0.25f, 0.30f), g.Accent, 0.03f);
            }

            m.Tube(new Vector3(-0.07f, 0.24f, 1.0f), new Vector3(0.07f, 0.24f, 1.0f), 0.24f, 0.24f, 10, Rubber);
            m.Tube(new Vector3(0f, 0.45f, 0.95f), new Vector3(0f, 0.55f, 1.75f), 0.045f, 0.045f, 6, Steel); // draw bar
            m.Tube(new Vector3(0f, 0.42f, 0f), new Vector3(0f, 1.05f, 0f), 0.26f, 0.20f, 10, Iron);
            m.Box(new Vector3(0f, 1.06f, 0f), new Vector3(2f * g.Radius + 0.32f, 0.14f, 0.42f), g.Accent, 0.03f);
            m.Box(new Vector3(0f, 0.95f, -0.62f), new Vector3(0.72f, 0.86f, 0.42f), White, 0.04f); // cabinet
            m.Box(new Vector3(0f, 1.06f, -0.845f), new Vector3(0.46f, 0.36f, 0.03f), Iron);
            m.Pipe(PropMeshBuilder.Curve(4, new Vector3(0.30f, 0.80f, -0.42f), new Vector3(0.62f, 1.25f, -0.35f), new Vector3(0.46f, g.Head.y - 0.55f, -0.20f)), 0.05f, 6, Rubber);
        }

        static void Tower(PropMeshBuilder m, GunShape g)
        {
            // A fixed mast on a base plate with a swivel head, a lifting arm, cabinet and weather sensor.
            m.Box(new Vector3(0f, 0.10f, 0f), new Vector3(1.7f, 0.34f, 1.7f), Shade(Steel, 0.75f), 0.06f);
            m.Tube(new Vector3(0f, 0.25f, 0f), new Vector3(0f, g.Head.y - 0.95f, 0f), 0.20f, 0.155f, 10, White);
            m.Tube(new Vector3(0f, g.Head.y - 1.25f, 0f), new Vector3(0f, g.Head.y - 0.80f, 0f), 0.27f, 0.27f, 12, g.Accent);
            m.Box(new Vector3(0f, g.Head.y - 0.80f, 0f), new Vector3(2f * g.Radius + 0.36f, 0.16f, 0.46f), g.Accent, 0.03f);
            foreach (float side in new[] { -1f, 1f })
                m.Box(new Vector3(side * (g.Radius + 0.12f), g.Head.y - 0.32f, 0f), new Vector3(0.12f, 1.05f, 0.34f), g.Accent, 0.03f);
            m.Tube(new Vector3(0f, 1.5f, -0.18f), new Vector3(0f, g.Head.y - 0.55f, -0.62f), 0.06f, 0.06f, 6, Steel);
            m.Box(new Vector3(0f, 1.18f, -0.44f), new Vector3(0.86f, 1.40f, 0.52f), White, 0.05f);
            m.Box(new Vector3(0f, 1.42f, -0.715f), new Vector3(0.56f, 0.34f, 0.03f), g.Accent);
            m.Tube(new Vector3(0.36f, 1.85f, -0.44f), new Vector3(0.36f, 3.05f, -0.44f), 0.03f, 0.03f, 5, Steel);
            m.Box(new Vector3(0.36f, 3.10f, -0.44f), new Vector3(0.26f, 0.12f, 0.12f), White, 0.02f);
            m.Pipe(PropMeshBuilder.Curve(4, new Vector3(-0.24f, 0.35f, 0.10f), new Vector3(-0.34f, 1.8f, 0.16f), new Vector3(-0.26f, g.Head.y - 1.2f, 0.12f)), 0.06f, 6, Rubber);
        }

        /// <summary>The fan inside the barrel, turning about +Z; its place is the middle of the barrel.</summary>
        public static Mesh GunFan(int level) => Get("Snow Gun Fan " + level, m =>
        {
            var g = Gun(level);
            int blades = level == 1 ? 4 : 6;
            m.Tube(new Vector3(0f, 0f, -0.05f), new Vector3(0f, 0f, 0.06f), 0.20f * g.Radius, 0.13f * g.Radius, 8, White);
            for (int i = 0; i < blades; i++)
                In(m, Vector3.zero, Quaternion.Euler(0f, 0f, 360f * i / blades), () =>
                    m.Box(new Vector3(0.50f * g.Radius, 0f, 0f), new Vector3(0.66f * g.Radius, 0.30f * g.Radius, 0.025f), Steel, 0f, Quaternion.Euler(32f, 0f, 0f)));
        });

        /// <summary>A tarpaulin over the barrel of a gun out of use.</summary>
        public static Mesh GunCover(int level) => Get("Snow Gun Cover " + level, m =>
        {
            var g = Gun(level);
            var cloth = new Color(0.115f, 0.135f, 0.125f);
            float r = 1.22f * g.Radius, half = 0.60f * g.Length;
            var rings = new List<Vector3[]>();
            foreach (var (z, wide) in new[] { (-half, 0.72f), (-0.82f * half, 1.02f), (0f, 1.0f), (0.78f * half, 1.05f), (half, 0.74f) })
            {
                var ring = new Vector3[10];
                for (int i = 0; i < ring.Length; i++)
                {
                    float a = 2f * Mathf.PI * i / ring.Length;
                    float y = Mathf.Sin(a) * r * wide;
                    ring[i] = g.Head + g.Aim * new Vector3(Mathf.Cos(a) * r * wide * (y < 0f ? 0.94f : 1f), y < 0f ? 1.35f * y : y, z);
                }

                rings.Add(ring);
            }

            m.Loft(rings, (r_, i) => Shade(cloth, 0.85f + 0.3f * ((i * 7 + r_ * 3) % 5) / 4f), cloth);
            m.Tube(g.Head + g.Aim * new Vector3(-r, -0.2f, 0f), g.Head + g.Aim * new Vector3(r, -0.2f, 0f), 0.03f, 0.03f, 5, Beacon);
        });

        /// <summary>The lamp that tells a gun's state from afar, on top of its barrel: green at work, red out of use.</summary>
        public static Mesh GunLamp(bool running) => Get(running ? "Snow Gun Lamp On" : "Snow Gun Lamp Out", m =>
            m.Box(Vector3.zero, new Vector3(0.20f, 0.20f, 0.20f), running ? new Color(0.18f, 1.0f, 0.42f, 0.10f) : new Color(0.90f, 0.05f, 0.03f, 0.10f), 0.05f));

        /// <summary>A gun from afar: barrel, post and foot in under a hundred triangles.</summary>
        public static Mesh GunFar(int level) => Get("Snow Gun Far " + level, m =>
        {
            var g = Gun(level);
            In(m, g.Head, g.Aim, () => m.Tube(new Vector3(0f, 0f, -g.Length / 2f), new Vector3(0f, 0f, g.Length / 2f), 1.1f * g.Radius, 1.05f * g.Radius, 8, g.Accent));
            m.Box(new Vector3(0f, 0.45f * g.Head.y, 0f), new Vector3(level == 3 ? 0.4f : 0.7f, 0.9f * g.Head.y, 0.4f), level == 1 ? Steel : White);
            m.Box(new Vector3(0f, 0.12f, 0f), new Vector3(1.2f, 0.24f, 1.4f), Iron);
        });

        // ---- Groomers ----

        /// <summary>A groomer's measures and colors.</summary>
        public readonly struct CatShape
        {
            public CatShape(float length, float width, float track, float height, float tiller, Color paint, Color trim)
            {
                Length = length;
                Width = width;
                Track = track;
                Height = height;
                Tiller = tiller;
                Paint = paint;
                Trim = trim;
            }

            /// <summary>Of the tracks on the ground.</summary>
            public float Length { get; }

            /// <summary>Over the tracks.</summary>
            public float Width { get; }

            public float Track { get; }
            public float Height { get; }

            /// <summary>Width of the tiller: the corduroy it leaves.</summary>
            public float Tiller { get; }

            public Color Paint { get; }
            public Color Trim { get; }
        }

        static readonly CatShape[] Cats =
        {
            new CatShape(3.7f, 3.3f, 0.85f, 2.55f, 3.8f, new Color(0.50f, 0.345f, 0.10f), new Color(0.17f, 0.155f, 0.14f)), // faded mustard
            new CatShape(4.5f, 4.1f, 1.10f, 2.95f, 4.8f, new Color(0.62f, 0.115f, 0.035f), new Color(0.070f, 0.075f, 0.085f)), // signal red
            new CatShape(5.2f, 4.7f, 1.35f, 3.20f, 5.6f, new Color(0.035f, 0.125f, 0.30f), new Color(0.70f, 0.72f, 0.74f)), // deep blue and silver
        };

        public static CatShape Cat(GroomerKind kind) => Cats[Mathf.Clamp((int)kind, 0, 2)];

        /// <summary>Hull, cabin, engine deck, lamps and running gear.</summary>
        public static Mesh CatBody(GroomerKind kind) => Get("Groomer " + kind, m =>
        {
            var c = Cat(kind);
            float half = c.Width / 2f, inner = half - c.Track, l = c.Length / 2f, deck = 0.36f * c.Height;
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (half - c.Track / 2f);
                // The belt: a loop of rubber around the wheels.
                var loop = new List<Vector3[]>();
                foreach (float w in new[] { -0.5f, 0.5f }) loop.Add(Belt(c, x + w * 0.92f * c.Track));
                m.Loft(loop, (_, __) => Rubber, Rubber);
                int wheels = kind == GroomerKind.Used ? 4 : 5;
                for (int i = 0; i < wheels; i++)
                {
                    float z = Mathf.Lerp(-0.72f * l, 0.72f * l, i / (wheels - 1f));
                    m.Tube(new Vector3(x + side * 0.40f * c.Track, 0.30f, z), new Vector3(x + side * 0.485f * c.Track, 0.30f, z), 0.22f, 0.20f, 10, Steel);
                }

                m.Box(new Vector3(side * (half - 0.45f * c.Track), deck + 0.03f, -0.05f * l), new Vector3(0.82f * c.Track, 0.07f, 1.55f * l), c.Trim, 0.02f); // fender
            }

            // Hull and engine deck.
            m.Box(new Vector3(0f, 0.62f * deck + 0.10f, 0f), new Vector3(2f * inner - 0.06f, 0.75f * deck, 1.84f * l), c.Trim, 0.06f);
            m.Box(new Vector3(0f, deck + 0.20f, -0.48f * l), new Vector3(0.62f * c.Width, 0.46f, 1.0f * l), c.Paint, 0.08f);
            m.Box(new Vector3(0f, deck + 0.48f, -0.62f * l), new Vector3(0.40f * c.Width, 0.22f, 0.55f * l), c.Trim, 0.05f);
            m.Box(new Vector3(0f, deck + 0.10f, 0.76f * l), new Vector3(0.56f * c.Width, 0.30f, 0.44f * l), c.Paint, 0.08f); // nose
            Cabin(m, c, kind, deck, l);
            // Exhaust, mirrors, ladder.
            m.Tube(new Vector3(0.24f * c.Width, deck + 0.40f, -0.40f * l), new Vector3(0.24f * c.Width, c.Height * 0.86f, -0.44f * l), 0.06f, 0.055f, 7, Steel);
            foreach (float side in new[] { -1f, 1f })
            {
                m.Box(new Vector3(side * 0.36f * c.Width, 0.68f * c.Height, 0.42f * l), new Vector3(0.05f, 0.30f, 0.16f), Iron, 0.01f);
                m.Box(new Vector3(side * 0.18f * c.Width, deck + 0.16f, 0.985f * l), new Vector3(0.24f, 0.14f, 0.05f), Lamp, 0.02f);
                m.Box(new Vector3(side * 0.26f * c.Width, deck + 0.28f, -0.985f * l), new Vector3(0.18f, 0.10f, 0.05f), TailLight, 0.01f);
            }

            if (kind == GroomerKind.Used)
            {
                m.Box(new Vector3(-0.10f * c.Width, deck + 0.44f, -0.52f * l), new Vector3(0.42f, 0.03f, 0.50f), new Color(0.23f, 0.09f, 0.04f)); // a rusty patch
                return;
            }

            // A light bar on the roof, and a crane-like winch mast on the big one.
            for (int i = 0; i < 4; i++) m.Box(new Vector3((i - 1.5f) * 0.12f * c.Width, c.Height + 0.10f, 0.36f * l), new Vector3(0.20f, 0.12f, 0.10f), Lamp, 0.02f);
            if (kind != GroomerKind.Advanced) return;
            m.Tube(new Vector3(-0.28f * c.Width, deck + 0.35f, -0.70f * l), new Vector3(-0.28f * c.Width, deck + 0.75f, -0.70f * l), 0.24f, 0.24f, 10, Steel);
            m.Tube(new Vector3(-0.28f * c.Width, deck + 0.75f, -0.70f * l), new Vector3(-0.20f * c.Width, c.Height + 0.55f, 0.05f * l), 0.07f, 0.05f, 6, c.Trim);
            m.Box(new Vector3(0f, deck + 0.44f, -0.12f * l), new Vector3(0.63f * c.Width, 0.05f, 0.10f), c.Trim);
        });

        static Vector3[] Belt(CatShape c, float x)
        {
            float l = c.Length / 2f, high = 0.30f * c.Height;
            // A flat foot, raised noses front and back, a sagging return run.
            var outline = new[]
            {
                (0.70f * l, 0.0f), (0.90f * l, 0.10f), (1.03f * l, 0.45f * high), (0.98f * l, 0.85f * high), (0.82f * l, high), (0f, 0.94f * high),
                (-0.82f * l, high), (-0.98f * l, 0.85f * high), (-1.03f * l, 0.45f * high), (-0.90f * l, 0.10f), (-0.70f * l, 0.0f), (0f, 0.0f),
            };
            var ring = new Vector3[outline.Length];
            for (int i = 0; i < ring.Length; i++) ring[i] = new Vector3(x, outline[i].Item2, outline[i].Item1);
            return ring;
        }

        static void Cabin(PropMeshBuilder m, CatShape c, GroomerKind kind, float deck, float l)
        {
            // Raked glass all round between slim posts, on a painted waist, under a flat roof.
            float wide = (kind == GroomerKind.Used ? 0.50f : 0.56f) * c.Width, front = 0.62f * l, back = -0.02f * l, sill = deck + 0.50f, top = c.Height - 0.10f, rake = kind == GroomerKind.Used ? 0.14f : 0.34f;
            float h = wide / 2f;
            m.Box(new Vector3(0f, 0.5f * (deck + sill), 0.5f * (front + back)), new Vector3(wide, sill - deck + 0.10f, front - back), c.Paint, 0.05f);
            Vector3 P(float side, float y, bool ahead) => new Vector3(side * Mathf.Lerp(h, 0.90f * h, y), Mathf.Lerp(sill, top, y), ahead ? front - rake * y : back);
            var low = Glass;
            var high = new Color(0.120f, 0.200f, 0.300f, 0.80f);
            m.Face(new Vector3(0f, rake, top - sill).normalized, new[] { low, low, high, high }, P(-1f, 0f, true), P(1f, 0f, true), P(1f, 1f, true), P(-1f, 1f, true));
            m.Face(Vector3.back, new[] { low, low, high, high }, P(-1f, 0f, false), P(1f, 0f, false), P(1f, 1f, false), P(-1f, 1f, false));
            foreach (float side in new[] { -1f, 1f })
            {
                m.Face(new Vector3(side, 0.1f, 0f).normalized, new[] { low, low, high, high }, P(side, 0f, true), P(side, 0f, false), P(side, 1f, false), P(side, 1f, true));
                m.Tube(P(side, 0f, true), P(side, 1f, true), 0.055f, 0.05f, 5, c.Trim, false);
                m.Tube(P(side, 0f, false), P(side, 1f, false), 0.055f, 0.05f, 5, c.Trim, false);
                var a = Vector3.Lerp(P(side, 0f, true), P(side, 0f, false), 0.52f);
                m.Tube(a, Vector3.Lerp(P(side, 1f, true), P(side, 1f, false), 0.52f), 0.04f, 0.04f, 5, c.Trim, false);
            }

            m.Box(new Vector3(0f, top + 0.06f, 0.5f * (front - rake + back) + 0.02f), new Vector3(0.96f * wide, 0.15f, front - rake - back + 0.20f), kind == GroomerKind.Advanced ? c.Trim : c.Paint, 0.05f);
            m.Tube(new Vector3(0f, top + 0.12f, back + 0.18f), new Vector3(0f, top + 0.30f, back + 0.18f), 0.09f, 0.08f, 8, Beacon);
        }

        /// <summary>Cross bars of one run of both belts; moved along by less than <see cref="CleatSpacing"/> they seem to roll.</summary>
        public static Mesh CatCleats(GroomerKind kind, bool upper) => Get("Groomer Cleats " + kind + (upper ? " Upper" : " Lower"), m =>
        {
            var c = Cat(kind);
            float reach = (upper ? 0.78f : 0.66f) * c.Length / 2f, y = upper ? 0.30f * c.Height * 0.97f + 0.02f : 0.012f;
            foreach (float side in new[] { -1f, 1f })
                for (float z = -reach; z <= reach; z += CleatSpacing)
                    m.Box(new Vector3(side * (c.Width - c.Track) / 2f, y, z), new Vector3(c.Track, 0.07f, 0.075f), Steel);
        });

        public const float CleatSpacing = 0.36f;

        /// <summary>The front blade about its hinge (see <see cref="BladeHinge"/>).</summary>
        public static Mesh CatBlade(GroomerKind kind) => Get("Groomer Blade " + kind, m =>
        {
            var c = Cat(kind);
            float half = (c.Width + 0.35f) / 2f, high = 0.34f * c.Height;
            // A curved sheet in three panels, the outer two turned in.
            foreach (float side in new[] { -1f, 0f, 1f })
            {
                float from = side == 0f ? -0.6f * half : side * 0.6f * half, to = side == 0f ? 0.6f * half : side * half, swing = side == 0f ? 0f : 0.34f;
                var rings = new List<Vector3[]>();
                foreach (var (x, z) in new[] { (from, 0f), (to, swing) })
                {
                    var ring = new Vector3[8];
                    for (int i = 0; i < 4; i++)
                    {
                        float t = i / 3f, curve = 0.62f + z - 0.24f * Mathf.Sin(Mathf.PI * t) + 0.05f * t;
                        ring[i] = new Vector3(x, t * high, curve);
                        ring[7 - i] = new Vector3(x, t * high, curve - 0.07f);
                    }

                    rings.Add(ring);
                }

                m.Loft(rings, (_, i) => i < 3 ? Shade(c.Paint, 0.92f) : Shade(Steel, 0.7f), c.Paint);
            }

            m.Box(new Vector3(0f, 0.02f, 0.62f), new Vector3(1.2f * half, 0.10f, 0.08f), Steel);
            foreach (float side in new[] { -1f, 1f }) m.Tube(new Vector3(side * 0.24f * c.Width, 0.02f, 0f), new Vector3(side * 0.30f * c.Width, 0.32f * high, 0.50f), 0.07f, 0.06f, 6, Steel);
        });

        public static Vector3 BladeHinge(GroomerKind kind)
        {
            var c = Cat(kind);
            return new Vector3(0f, 0.14f * c.Height, 0.5f * c.Length + 0.05f);
        }

        /// <summary>The rear tiller with its comb, about its hinge (see <see cref="TillerHinge"/>).</summary>
        public static Mesh CatTiller(GroomerKind kind) => Get("Groomer Tiller " + kind, m =>
        {
            var c = Cat(kind);
            float y = -0.10f * c.Height;
            foreach (float side in new[] { -1f, 1f }) m.Tube(new Vector3(side * 0.20f * c.Width, 0.05f, 0f), new Vector3(side * 0.16f * c.Tiller, y + 0.18f, -0.95f), 0.07f, 0.06f, 6, Steel);
            m.Tube(new Vector3(0f, 0.30f, 0f), new Vector3(0f, y + 0.36f, -0.90f), 0.05f, 0.05f, 6, Iron);
            m.Box(new Vector3(0f, y + 0.16f, -1.05f), new Vector3(c.Tiller, 0.34f, 0.52f), kind == GroomerKind.Used ? c.Trim : c.Paint, 0.08f);
            m.Box(new Vector3(0f, y + 0.05f, -1.38f), new Vector3(0.99f * c.Tiller, 0.10f, 0.34f), Iron, 0.03f);
            int teeth = Mathf.RoundToInt(c.Tiller / 0.28f);
            for (int i = 0; i < teeth; i++) m.Box(new Vector3((i + 0.5f - teeth / 2f) * 0.28f, y - 0.01f, -1.62f), new Vector3(0.12f, 0.05f, 0.26f), Rubber);
            foreach (float side in new[] { -1f, 1f }) m.Box(new Vector3(side * 0.49f * c.Tiller, y + 0.20f, -1.20f), new Vector3(0.10f, 0.42f, 0.80f), c.Trim, 0.03f);
        });

        public static Vector3 TillerHinge(GroomerKind kind)
        {
            var c = Cat(kind);
            return new Vector3(0f, 0.16f * c.Height, -0.5f * c.Length);
        }

        static Color Shade(Color c, float factor) => new Color(c.r * factor, c.g * factor, c.b * factor, c.a);
    }
}

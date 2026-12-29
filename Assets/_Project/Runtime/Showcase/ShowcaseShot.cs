using ChairliftCo.Core.Weather;
using UnityEngine;

namespace ChairliftCo.Runtime.Showcase
{
    /// <summary>Where the camera is: what it looks at (map meters), from which side, how steeply, how far away and how far above the ground.</summary>
    public readonly struct ShowcaseView
    {
        public ShowcaseView(float east, float north, float yaw, float pitch, float distance, float up = 0f)
        {
            East = east;
            North = north;
            Yaw = yaw;
            Pitch = pitch;
            Distance = distance;
            Up = up;
        }

        public readonly float East, North, Yaw, Pitch, Distance, Up;

        public static ShowcaseView Lerp(in ShowcaseView a, in ShowcaseView b, float t) => new ShowcaseView(Mathf.Lerp(a.East, b.East, t), Mathf.Lerp(a.North, b.North, t),
            Mathf.LerpAngle(a.Yaw, b.Yaw, t), Mathf.Lerp(a.Pitch, b.Pitch, t), Mathf.Lerp(a.Distance, b.Distance, t), Mathf.Lerp(a.Up, b.Up, t));
    }

    /// <summary>One slow drift of the camera over the showcase, with its hour and weather.</summary>
    public sealed class ShowcaseShot
    {
        public string Name;
        public ShowcaseView From, To;
        public float Seconds = 22f;
        public double Hour;
        public DayWeather Weather;

        /// <summary>The sun is going: the picture changes through dusk instead of snow light.</summary>
        public bool Evening;

        /// <summary>
        /// The five pictures behind the menu, in order. The menu stands at the left, so what matters is right of the middle. The first one opens
        /// the game; its middle is also the still picture of those who want no motion.
        /// </summary>
        public static readonly ShowcaseShot[] All =
        {
            new ShowcaseShot
            {
                Name = "mountain", Hour = 9.6, Weather = new DayWeather(-12, -4, cloud: 0.3),
                From = new ShowcaseView(800f, 1000f, -4f, 17f, 1420f), To = new ShowcaseView(840f, 1020f, 4f, 16f, 1300f),
            },
            new ShowcaseShot
            {
                Name = "lift line", Hour = 10.8, Weather = new DayWeather(-14, -6, snowCm: 3, cloud: 0.4),
                From = new ShowcaseView(728f, 640f, -22f, 9f, 85f, 12f), To = new ShowcaseView(698f, 800f, -20f, 8f, 85f, 12f),
            },
            new ShowcaseShot
            {
                Name = "groomed trail", Hour = 13.2, Weather = new DayWeather(-10, -3, cloud: 0.2),
                From = new ShowcaseView(830f, 760f, 12f, 13f, 62f, 3f), To = new ShowcaseView(828f, 800f, 4f, 13f, 60f, 3f),
            },
            new ShowcaseShot
            {
                Name = "base lodge", Hour = 14.6, Weather = new DayWeather(-11, -4, snowCm: 4, cloud: 0.5),
                From = new ShowcaseView(1166f, 416f, -38f, 13f, 122f, 5f), To = new ShowcaseView(1172f, 418f, -24f, 12f, 110f, 5f),
            },
            new ShowcaseShot
            {
                Name = "sunset", Hour = 16.15, Weather = new DayWeather(-13, -5, cloud: 0.25), Evening = true, Seconds = 26f,
                From = new ShowcaseView(1090f, 620f, -26f, 11f, 620f, 30f), To = new ShowcaseView(1060f, 680f, -16f, 10f, 660f, 40f),
            },
        };
    }
}

using System.Collections;
using System.Linq;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace ChairliftCo.Tests.PlayMode
{
    // The snow in the interface (M10).
    public partial class ResortUiPlayModeTests
    {
        /// <summary>Plenty of snow before the season and frost from then on.</summary>
        static void Snowy(ResortBusiness business) => business.FixedWeather = day => day < 1 ? new DayWeather(-8, -3, snowCm: 12) : new DayWeather(-9, -4);

        [UnityTest]
        public IEnumerator TheSnow_IsOnTheMap_AndOnTheTrailsCard()
        {
            yield return Load(Snowy);
            var context = _ui.Context;
            var snow = context.Operations.Snow;
            Click(ButtonSaying("Map"));
            yield return Refreshed();
            foreach (var (button, text) in new[] { ("Snow", Words.Condition(snow.Trails.First().MainCondition(snow.Settings))), ("Snow depth", "cm at its thinnest") })
            {
                Click(Root.Query<Label>().Build().Where(l => l.text == button && Showing(l)).Select(l => Up<Button>(l)).First(b => b != null));
                yield return Refreshed();
                Assert.AreEqual(snow.Trails.Sum(t => t.Segments.Count), context.Views.Colored.Count, "every stretch has its color");
                Assert.AreEqual(snow.Trails.Count, context.Views.Signs.Count);
                StringAssert.Contains(text, context.Views.Signs.Single(s => s.Text == snow.Trails.First().Trail.Name).Small);
            }

            var trail = snow.Trails.First();
            context.Visit(trail.Trail);
            yield return Refreshed();
            CollectionAssert.Contains(Texts("fact__value"), Words.Condition(trail.MainCondition(snow.Settings)));
            CollectionAssert.Contains(Texts("fact__value"), Kit.Of("{0:0}–{1:0} cm", trail.ThinnestCm, trail.DeepestCm));
            yield return Leave();
        }
    }
}

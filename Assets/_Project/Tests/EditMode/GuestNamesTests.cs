using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Guests' names (D96) are looks only: they follow from the seed and the number and touch nothing the simulation uses.</summary>
    public class GuestNamesTests
    {
        const int Seed = MountainSettings.DefaultSeed;

        [Test]
        public void ANameStaysWithItsGuest_AndOtherMountainsHaveOtherGuests()
        {
            var names = Enumerable.Range(1, 1000).Select(id => GuestNames.Of(Seed, id)).ToList();
            CollectionAssert.AreEqual(names, Enumerable.Range(1, 1000).Select(id => GuestNames.Of(Seed, id)));
            Assert.IsTrue(names.All(n => n.Split(' ').Length == 2 && n.Split(' ').All(p => p.Length > 1)), "a first and a last name");
            Assert.Greater(names.Take(200).Distinct().Count(), 180, "a day's guests can be told apart");
            Assert.Less(names.Zip(Enumerable.Range(1, 1000).Select(id => GuestNames.Of(Seed + 1, id)), (a, b) => a == b).Count(same => same), 20);
            Assert.DoesNotThrow(() => GuestNames.Of(int.MinValue, int.MinValue));
        }

        [Test]
        public void AskingForNames_ChangesNoGuest()
        {
            ulong Sum(bool ask)
            {
                var roster = new GuestRoster(Seed);
                for (int i = 0; i < 40; i++)
                {
                    roster.Generate(1);
                    if (ask) GuestNames.Of(roster.Seed, i + 1);
                }

                return roster.Checksum();
            }

            Assert.AreEqual(Sum(false), Sum(true));
        }
    }
}

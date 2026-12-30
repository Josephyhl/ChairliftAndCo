using ChairliftCo.Core.Languages;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>The tests read what the game says in English, whatever the computer speaks or was chosen on it (D128).</summary>
    [SetUpFixture]
    public class TestsReadEnglish
    {
        [OneTimeSetUp]
        public void Pin()
        {
            UiOptions.Pinned = Language.English;
            Speech.Speak(Language.English);
        }

        [OneTimeTearDown]
        public void Unpin() => UiOptions.Pinned = null;
    }
}

using System;
using System.Collections;
using UnityEngine;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>Waiting by the clock on the wall: in batch mode a frame may take less than a millisecond, so counting frames says nothing about time.</summary>
    static class Wait
    {
        /// <summary>Until it is so, or until too long has passed; what follows then says what is missing.</summary>
        public static IEnumerator Until(Func<bool> done, float seconds = 20f)
        {
            for (float end = Time.realtimeSinceStartup + seconds; !done() && Time.realtimeSinceStartup < end;) yield return null;
        }
    }
}

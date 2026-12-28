using System;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Calls the interface once more after the camera and the lifts have moved, so that what it draws over the world sits on it.</summary>
    [DefaultExecutionOrder(300)]
    public sealed class AfterCamera : MonoBehaviour
    {
        public Action Step;

        void LateUpdate() => Step?.Invoke();
    }
}

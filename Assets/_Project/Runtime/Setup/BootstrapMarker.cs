using UnityEngine;

namespace ChairliftCo.Runtime.Setup
{
    /// <summary>
    /// Stable identity for objects owned by the bootstrap scene setup.
    /// The setup finds its objects by <see cref="Id"/>, never by name, so renaming
    /// or moving them does not cause duplicates.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class BootstrapMarker : MonoBehaviour
    {
        [SerializeField] string id;

        public string Id => id;

        public void Assign(string value) => id = value;
    }
}

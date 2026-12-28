using ChairliftCo.Core.Economy;
using UnityEngine;

namespace ChairliftCo.Runtime.Simulation
{
    /// <summary>
    /// The resort's cash for this session (Step 3.9): <see cref="Funds"/> created on first use from the
    /// starting cash and sandbox setting. Construction tools spend from it. Not saved yet (saving is M10).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Resort Funds")]
    public sealed class ResortFunds : MonoBehaviour
    {
        [Tooltip("Cash at the start of a game, whole dollars; -1 uses the economy's starting cash (design default $50,000).")]
        [SerializeField, Min(-1)] long startingCashOverride = -1;

        [Tooltip("Sandbox: construction is never refused for lack of money.")]
        [SerializeField] bool sandbox;

        Funds _funds;
        EconomySettings _economy;

        /// <summary>The balance of this game: prices and costs (Step 8.0); defaults unless set. Takes effect at the next <see cref="ResetFunds"/>.</summary>
        public EconomySettings Economy
        {
            get => _economy ??= new EconomySettings();
            set => _economy = value;
        }

        public long StartingCash
        {
            get => startingCashOverride >= 0 ? startingCashOverride : Economy.StartingCashDollars;
            set => startingCashOverride = System.Math.Max(0, value);
        }

        public bool Sandbox
        {
            get => _funds != null ? _funds.Unlimited : sandbox;
            set
            {
                sandbox = value;
                if (_funds != null) _funds.Unlimited = value;
            }
        }

        /// <summary>The cash, created on first access.</summary>
        public Funds Funds => _funds ??= new Funds(StartingCash, sandbox, Economy);

        /// <summary>Starts over with the starting cash (and the current sandbox setting).</summary>
        public void ResetFunds() => _funds = new Funds(StartingCash, sandbox, Economy);
    }
}

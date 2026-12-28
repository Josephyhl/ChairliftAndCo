using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>What a facility is (Step 7.1). The base lodge combines several services; the others offer one each.</summary>
    public enum FacilityKind
    {
        Lodge,
        TicketOffice,
        RentalShop,
        Restaurant,
        ParkingLot,
    }

    /// <summary>
    /// A facility's footprint and entrance (Step 7.1): <see cref="WidthMeters"/> along the entrance side and
    /// <see cref="DepthMeters"/> from the entrance side to the back, an entrance of <see cref="EntranceWidthMeters"/>
    /// in the middle of the entrance side, and an approach of <see cref="ApproachMeters"/> in front of it that guests
    /// cross to get in.
    /// </summary>
    public sealed class FacilitySpec
    {
        public FacilitySpec(FacilityKind kind, string name, double widthMeters, double depthMeters, double entranceWidthMeters, double approachMeters, string services,
            int seats = 0)
        {
            if (seats < 0) throw new ArgumentOutOfRangeException(nameof(seats), "Seats cannot be negative.");
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A facility needs a name.", nameof(name));
            if (!(widthMeters > 0.0) || !(depthMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(widthMeters), "Footprint sizes must be positive.");
            if (!(entranceWidthMeters > 0.0) || entranceWidthMeters > widthMeters) throw new ArgumentOutOfRangeException(nameof(entranceWidthMeters), "The entrance must be positive and fit the entrance side.");
            if (!(approachMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(approachMeters), "The approach must be positive.");
            Kind = kind;
            Name = name;
            WidthMeters = widthMeters;
            DepthMeters = depthMeters;
            EntranceWidthMeters = entranceWidthMeters;
            ApproachMeters = approachMeters;
            Services = services ?? "";
            Seats = seats;
        }

        public FacilityKind Kind { get; }
        public string Name { get; }

        /// <summary>Along the entrance side.</summary>
        public double WidthMeters { get; }

        /// <summary>From the entrance side to the back.</summary>
        public double DepthMeters { get; }

        public double EntranceWidthMeters { get; }

        /// <summary>The clear ground in front of the entrance that guests cross to get in.</summary>
        public double ApproachMeters { get; }

        /// <summary>What it offers, in words ("ticket window · rental desk · kitchen · dining room").</summary>
        public string Services { get; }

        public double AreaSquareMeters => WidthMeters * DepthMeters;

        /// <summary>Dining-room seats (Step 7.3): the restaurant's real limit; 0 for a facility without one.</summary>
        public int Seats { get; }

        public bool HasDiningRoom => Seats > 0;
    }

    /// <summary>
    /// The facilities that can be placed (Step 7.1), in the order [C] cycles through them. The lodge and the parking lot keep
    /// the sizes reserved at the base (Step 1.5: 32 × 20 m; the lot 180 × 80 m, its gate in the
    /// short side toward the lodge, since the owner asked for a very large one there, A12); the others are provisional defaults. What
    /// they cost to build and run is in <see cref="ChairliftCo.Core.Economy.EconomySettings"/> (Step 8.0).
    /// </summary>
    public static class FacilityCatalog
    {
        static readonly FacilitySpec[] Specs =
        {
            new FacilitySpec(FacilityKind.Lodge, "Lodge", 32.0, 20.0, 6.0, 8.0, "ticket window · rental desk · kitchen · dining room", 96),
            new FacilitySpec(FacilityKind.TicketOffice, "Ticket office", 8.0, 6.0, 3.0, 6.0, "ticket windows"),
            new FacilitySpec(FacilityKind.RentalShop, "Rental shop", 16.0, 12.0, 4.0, 6.0, "rental counter and racks"),
            new FacilitySpec(FacilityKind.Restaurant, "Restaurant", 24.0, 16.0, 4.0, 8.0, "kitchen · dining room", 64),
            new FacilitySpec(FacilityKind.ParkingLot, "Parking lot", 80.0, 180.0, 12.0, 6.0, "car spaces; guests walk out through the gate"),
        };

        public static IReadOnlyList<FacilitySpec> All => Specs;

        public static int Count => Specs.Length;

        public static FacilitySpec Get(FacilityKind kind)
        {
            int i = (int)kind;
            if (i < 0 || i >= Specs.Length) throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown facility kind.");
            return Specs[i];
        }
    }
}

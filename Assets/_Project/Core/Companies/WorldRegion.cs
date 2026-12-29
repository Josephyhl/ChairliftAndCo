using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Companies
{
    /// <summary>
    /// A part of the world where a resort can stand (M12.1). Worlds, regions and resorts are named by ids that never change; names and texts may.
    /// There is one so far. More are added to <see cref="All"/>, and nothing else may count on there being one.
    /// </summary>
    public sealed class WorldRegion
    {
        WorldRegion(string id, string name, string worldId, string worldName, int x, int y)
        {
            Id = id;
            Name = name;
            WorldId = worldId;
            WorldName = worldName;
            X = x;
            Y = y;
        }

        public string Id { get; }
        public string Name { get; }
        public string WorldId { get; }
        public string WorldName { get; }

        /// <summary>Place among the world's regions, columns to the east and rows to the north.</summary>
        public int X { get; }

        public int Y { get; }

        /// <summary>A sentence or two for the player.</summary>
        public string About { get; private set; } = "";

        /// <summary>What a new company finds here, a line each.</summary>
        public IReadOnlyList<string> StartsWith { get; private set; } = Array.Empty<string>();

        public const string NewEnglandId = "new-england";

        public static IReadOnlyList<WorldRegion> All { get; } = new[]
        {
            new WorldRegion(NewEnglandId, "New England", "north-america", "North America", 0, 0)
            {
                About = "Low, wooded mountains in southern New Hampshire. Winters are cold but fickle: snow, rain and wind all come, and the big cities are close.",
                StartsWith = new[]
                {
                    "One double chairlift", "Three trails, two of them with a snow gun", "A base lodge with tickets, rental and a restaurant", "A parking lot",
                    "Forty season pass holders", "From November 1 to get ready; you choose the opening day",
                },
            },
        };

        /// <summary>The region with this id, or null.</summary>
        public static WorldRegion Find(string id)
        {
            foreach (var region in All)
                if (region.Id == id)
                    return region;
            return null;
        }
    }
}

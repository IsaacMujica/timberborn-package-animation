using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace PackageAnimation
{
    /// <summary>Which mod's door a building gets.</summary>
    internal static class DoorChooser
    {
        /// <summary>
        /// A door that names the building beats one for a kind of building, which beats one for all. Then the higher Priority wins, then the Id, so that
        /// the order in which mods load never changes a town.
        /// </summary>
        internal static PackageAnimationDoorSpec Choose(IEnumerable<PackageAnimationDoorSpec> doors, string building, ICollection<string> specs, ICollection<string> materials)
        {
            return doors.Where(door => materials.Contains(door.Doorway) && Allows(door, building, specs))
                .OrderByDescending(Closeness).ThenByDescending(door => door.Priority).ThenBy(door => door.Id, StringComparer.Ordinal).FirstOrDefault();
        }

        /// <summary>One of the names is this building's, with or without its faction.</summary>
        internal static bool Covers(ImmutableArray<string> names, string building) => Names(names).Any(name => Same(name, building));

        private static int Closeness(PackageAnimationDoorSpec door) => Names(door.Buildings).Any() ? 2 : string.IsNullOrEmpty(door.WithSpec) ? 0 : 1;

        private static bool Allows(PackageAnimationDoorSpec door, string building, ICollection<string> specs)
        {
            if (Covers(door.Except, building)) return false;
            if (Names(door.Buildings).Any() && !Covers(door.Buildings, building)) return false;
            return string.IsNullOrEmpty(door.WithSpec) || specs.Contains(door.WithSpec);
        }

        private static IEnumerable<string> Names(ImmutableArray<string> names) => names.IsDefault ? Enumerable.Empty<string>() : names;

        private static bool Same(string name, string building) =>
            building == name || building.Length > name.Length && building[name.Length] == '.' && building.StartsWith(name, StringComparison.Ordinal);
    }
}

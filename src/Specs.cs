using System.Collections.Immutable;
using Timberborn.BlueprintSystem;
using UnityEngine;

namespace PackageAnimation
{
    /// <summary>Moving parts of a building, written in the building's own blueprint. docs/MODDERS.md explains each line.</summary>
    public record PackageAnimationPartsSpec : ComponentSpec
    {
        [Serialize] public ImmutableArray<PackageAnimationPartSpec> Parts { get; init; }

        /// <summary>Seconds of game time. 0.25 when left out.</summary>
        [Serialize] public float? Opens { get; init; }

        /// <summary>Seconds of game time. 0.5 when left out.</summary>
        [Serialize] public float? Closes { get; init; }

        /// <summary>Seconds of real time between the end of the reason and the way back. 1 when left out.</summary>
        [Serialize] public float? Waits { get; init; }

        [Serialize] public string OpenSound { get; init; }

        [Serialize] public string CloseSound { get; init; }
    }

    /// <summary>
    /// The same in a file of its own, for buildings it names. The game skips such a file when this package is missing, so a mod can use the package without needing it.
    /// </summary>
    public record PackageAnimationBuildingsSpec : PackageAnimationPartsSpec
    {
        /// <summary>Building names, with the faction (Lodge.Folktails) or without it (Lodge).</summary>
        [Serialize] public ImmutableArray<string> Buildings { get; init; }
    }

    /// <summary>One part: a node of a model, and what it does when its reason to move is there.</summary>
    public record PackageAnimationPartSpec
    {
        /// <summary>The name of the node in the model.</summary>
        [Serialize] public string Node { get; init; }

        /// <summary>
        /// There or not: Passing, Inside, Working, Powered, Night, Always, Finished, Signal, Drought, Badtide, Warning.
        /// With every level in between: Stock, Charge, Output, Residents, Workers, Growth, Flow, Wind.
        /// Passing when left out. A door and an added part take it from their own When.
        /// </summary>
        [Serialize] public string When { get; init; }

        /// <summary>Degrees around the part's own origin: X, Y, Z.</summary>
        [Serialize] public Vector3 Turn { get; init; }

        /// <summary>Tiles.</summary>
        [Serialize] public Vector3 Slide { get; init; }

        /// <summary>How much of the part is gone at the end, 0 to 1 for each direction, towards its own origin.</summary>
        [Serialize] public Vector3 Shrink { get; init; }

        /// <summary>The part starts to move at this level, 0 to 1. 0 when left out.</summary>
        [Serialize] public float? From { get; init; }

        /// <summary>The part is fully moved at this level, 0 to 1. 1 when left out. The same as From: it moves all the way when that level is reached.</summary>
        [Serialize] public float? To { get; init; }

        /// <summary>Moves while the reason is NOT there.</summary>
        [Serialize] public bool Not { get; init; }

        /// <summary>Swing goes there and back, Round always the same way. Once and stay when left out.</summary>
        [Serialize] public string Repeats { get; init; }

        /// <summary>Seconds for one swing or one round. 1 when left out.</summary>
        [Serialize] public float? Every { get; init; }

        /// <summary>
        /// The clock it follows at high game speed. Game: a beaver uses it. Calm: it goes with a part that the game turns. Normal: never faster.
        /// When left out: Game for Passing and Inside, Calm for Working, Normal for all others.
        /// </summary>
        [Serialize] public string Pace { get; init; }
    }

    /// <summary>Where an added part stands on its building.</summary>
    public record PackageAnimationPlaceSpec
    {
        /// <summary>Tiles from the corner of the building: X to the right, Y up from its floor, Z to the back. With On: from that part's own origin.</summary>
        [Serialize] public Vector3 At { get; init; }

        /// <summary>Degrees around X, Y, Z.</summary>
        [Serialize] public Vector3 Turned { get; init; }

        /// <summary>1 when left out.</summary>
        [Serialize] public float? Size { get; init; }

        /// <summary>A part of the building's own model that this one rides on, such as a wheel that the game turns.</summary>
        [Serialize] public string On { get; init; }
    }

    /// <summary>A new moving part for buildings that already exist. One file for each model.</summary>
    public record PackageAnimationAddedPartsSpec : PackageAnimationBuildingsSpec
    {
        /// <summary>Starts with the name of the mod: MyMod.OvenHatch.</summary>
        [Serialize] public string Id { get; init; }

        /// <summary>The .timbermesh, without its ending.</summary>
        [Serialize] public string Model { get; init; }

        [Serialize] public ImmutableArray<PackageAnimationPlaceSpec> Places { get; init; }

        /// <summary>The reason to move, for every part that does not name its own.</summary>
        [Serialize] public string When { get; init; }
    }

    /// <summary>A door for buildings that already stand there with a dark doorway. A mod gives one file for each style.</summary>
    public record PackageAnimationDoorSpec : ComponentSpec
    {
        /// <summary>Starts with the name of the mod: MyMod.OakDoor.Folktails.</summary>
        [Serialize] public string Id { get; init; }

        /// <summary>The material the doorway is made of, with the faction: WindowsAtlas.Folktails.</summary>
        [Serialize] public string Doorway { get; init; }

        /// <summary>Building names, with the faction (Lodge.Folktails) or without it (Lodge). All buildings with such a doorway when left out.</summary>
        [Serialize] public ImmutableArray<string> Buildings { get; init; }

        /// <summary>Buildings that never get this door.</summary>
        [Serialize] public ImmutableArray<string> Except { get; init; }

        /// <summary>Only buildings that have this part in their blueprint: DwellingSpec for homes.</summary>
        [Serialize] public string WithSpec { get; init; }

        /// <summary>The .timbermesh, without its ending. It stands on the floor in the middle of the doorway and looks to -Z.</summary>
        [Serialize] public string Model { get; init; }

        /// <summary>The doorway the model was drawn for, in tiles. The model is stretched to each real doorway.</summary>
        [Serialize] public float Width { get; init; }

        [Serialize] public float Height { get; init; }

        [Serialize] public ImmutableArray<PackageAnimationPartSpec> Parts { get; init; }

        /// <summary>The reason to open, for every part that does not name its own. Passing when left out.</summary>
        [Serialize] public string When { get; init; }

        [Serialize] public float? Opens { get; init; }

        [Serialize] public float? Closes { get; init; }

        [Serialize] public float? Waits { get; init; }

        [Serialize] public string OpenSound { get; init; }

        [Serialize] public string CloseSound { get; init; }

        /// <summary>When two mods bring a door for the same building, the higher number wins.</summary>
        [Serialize] public int Priority { get; init; }
    }
}

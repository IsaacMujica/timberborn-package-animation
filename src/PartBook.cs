using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Timberborn.BlueprintSystem;
using UnityEngine;

namespace PackageAnimation
{
    /// <summary>What one part does, ready to use.</summary>
    internal sealed class PartPlan
    {
        internal Reason When;
        internal Vector3 Turn, Slide, Shrink;
        internal float Opens, Closes, Waits, From, To = 1f, Every = 1f;
        internal bool Not;
        internal Repeat Repeats;
        internal Pace Pace;

        /// <summary>It shows nothing a player needs, so it may stand still when time is short.</summary>
        internal bool OnlyDecorates => Pace == Pace.Normal && Repeats != Repeat.No && !When.HasLevel();

        internal bool ShowsValue => Pace == Pace.Normal && When.HasLevel();

        /// <summary>It stands at a level, as a gauge does. With movement switched off it still tells the truth, but without moving there.</summary>
        internal bool Tells => When.HasLevel() && Repeats == Repeat.No;

        internal string OpenSound, CloseSound;

        internal bool SameTime(PartPlan other) => When == other.When && Opens == other.Opens && Closes == other.Closes && Waits == other.Waits
                                                  && OpenSound == other.OpenSound && CloseSound == other.CloseSound
                                                  && From == other.From && To == other.To && Every == other.Every && Not == other.Not && Repeats == other.Repeats && Pace == other.Pace;
    }

    /// <summary>
    /// The door files of all mods. Without any, nothing here looks at a building's model: the package does nothing until a mod asks for something.
    /// </summary>
    public sealed class PartBook
    {
        // Parts travel from the model to each building by their name, because the game copies objects and keeps only what it knows.
        private const string Mark = "PackageAnimation.Part.";
        private const string Still = "Still";

        private readonly ISpecService _specs;
        private readonly List<PartPlan> _plans = new List<PartPlan>();
        private ImmutableArray<PackageAnimationDoorSpec> _doors;
        private ImmutableArray<PackageAnimationBuildingsSpec> _files;
        private ImmutableArray<PackageAnimationAddedPartsSpec> _added;

        public PartBook(ISpecService specs) => _specs = specs;

        internal ImmutableArray<PackageAnimationDoorSpec> Doors => _doors.IsDefault ? _doors = Read() : _doors;

        private ImmutableArray<PackageAnimationBuildingsSpec> Files => _files.IsDefault ? _files = _specs.GetSpecs<PackageAnimationBuildingsSpec>().ToImmutableArray() : _files;

        internal ImmutableArray<PackageAnimationAddedPartsSpec> Added => _added.IsDefault ? _added = ReadAdded() : _added;

        /// <summary>Some file wants to change the models of buildings.</summary>
        internal bool ChangesModels => Doors.Length > 0 || Added.Length > 0;

        /// <summary>For the log: the buildings that got a part, by the Id of its file.</summary>
        internal readonly Dictionary<string, HashSet<string>> Placed = new Dictionary<string, HashSet<string>>();

        /// <summary>For the log: how many buildings got a door.</summary>
        internal readonly Dictionary<string, string> Fitted = new Dictionary<string, string>();

        /// <summary>The name of an added part that carries its plan. A plan of null stands still.</summary>
        internal string NameFor(PartPlan plan)
        {
            if (plan == null) return Mark + Still;
            _plans.Add(plan);
            return Mark + (_plans.Count - 1);
        }

        internal bool IsAdded(string name, out PartPlan plan)
        {
            plan = null;
            if (!name.StartsWith(Mark, StringComparison.Ordinal)) return false;
            if (int.TryParse(name.Substring(Mark.Length), out var number) && number >= 0 && number < _plans.Count) plan = _plans[number];
            return true;
        }

        /// <summary>All parts a building names itself, or that a file names for it. The building's own lines come last, so they win.</summary>
        internal Dictionary<string, PartPlan> PlansFor(string building, PackageAnimationPartsSpec own)
        {
            var plans = new Dictionary<string, PartPlan>();
            foreach (var file in Files.Where(file => DoorChooser.Covers(file.Buildings, building))) AddPlans(file, building, plans);
            AddPlans(own, building, plans);
            return plans;
        }

        /// <summary>The building brings a door of its own, so it never gets an added one.</summary>
        internal bool HasOwnDoor(string building, PackageAnimationPartsSpec own) => PlansFor(building, own).Values.Any(plan => plan.When == Reason.Passing);

        private static void AddPlans(PackageAnimationPartsSpec spec, string owner, Dictionary<string, PartPlan> plans)
        {
            if (spec == null || spec.Parts.IsDefault) return;
            foreach (var part in spec.Parts)
            {
                if (string.IsNullOrEmpty(part.Node)) Log.Once($"{owner}: a part has no Node, so it is left out");
                else plans[part.Node] = Plan(part, owner, null, spec.Opens, spec.Closes, spec.Waits, spec.OpenSound, spec.CloseSound);
            }
        }

        internal PartPlan Plan(PackageAnimationPartSpec part, PackageAnimationDoorSpec door) =>
            Plan(part, door.Id, door.When, door.Opens, door.Closes, door.Waits, door.OpenSound, door.CloseSound);

        internal PartPlan Plan(PackageAnimationPartSpec part, PackageAnimationAddedPartsSpec added) =>
            Plan(part, added.Id, added.When, added.Opens, added.Closes, added.Waits, added.OpenSound, added.CloseSound);

        private static PartPlan Plan(PackageAnimationPartSpec part, string owner, string when, float? opens, float? closes, float? waits, string openSound, string closeSound)
        {
            var reason = ReasonOf(string.IsNullOrEmpty(part.When) ? when : part.When, owner);
            return new PartPlan
            {
                When = reason,
                Pace = PaceOf(part.Pace, reason, owner),
                Turn = part.Turn,
                Slide = part.Slide,
                Shrink = part.Shrink,
                Opens = Math.Clamp(opens ?? .25f, 0f, 60f),
                Closes = Math.Clamp(closes ?? .5f, 0f, 60f),
                Waits = Math.Clamp(waits ?? 1f, .25f, 60f),
                OpenSound = openSound,
                CloseSound = closeSound,
                From = Math.Clamp(part.From ?? 0f, 0f, 1f),
                To = Math.Clamp(part.To ?? 1f, 0f, 1f),
                Not = part.Not,
                Repeats = RepeatOf(part.Repeats, owner),
                Every = Math.Clamp(part.Every ?? 1f, .1f, 600f)
            };
        }

        private static Reason ReasonOf(string text, string owner)
        {
            if (string.IsNullOrEmpty(text)) return Reason.Passing;
            if (Enum.TryParse(text, false, out Reason reason) && Enum.IsDefined(typeof(Reason), reason)) return reason;
            Log.Once($"{owner}: \"{text}\" is no reason to move. Use {string.Join(", ", Enum.GetNames(typeof(Reason)))}. It uses Passing now");
            return Reason.Passing;
        }

        private static Pace PaceOf(string text, Reason reason, string owner)
        {
            if (!string.IsNullOrEmpty(text))
            {
                if (Enum.TryParse(text, false, out Pace pace) && Enum.IsDefined(typeof(Pace), pace)) return pace;
                Log.Once($"{owner}: \"{text}\" is no pace. Use Game, Calm or Normal. It uses the usual one now");
            }

            // The game's own workshops follow the calm clock.
            return reason == Reason.Passing || reason == Reason.Inside ? Pace.Game : reason == Reason.Working ? Pace.Calm : Pace.Normal;
        }

        private static Repeat RepeatOf(string text, string owner)
        {
            if (string.IsNullOrEmpty(text)) return Repeat.No;
            if (Enum.TryParse(text, false, out Repeat repeat) && Enum.IsDefined(typeof(Repeat), repeat)) return repeat;
            Log.Once($"{owner}: \"{text}\" is no way to repeat. Use Swing or Round. It moves once now");
            return Repeat.No;
        }

        private ImmutableArray<PackageAnimationAddedPartsSpec> ReadAdded()
        {
            var all = new Dictionary<string, PackageAnimationAddedPartsSpec>();
            foreach (var added in _specs.GetSpecs<PackageAnimationAddedPartsSpec>())
            {
                var wrong = Wrong(added);
                if (wrong != null) Log.Problem($"the part \"{added.Id}\" is left out: {wrong}");
                else if (!all.TryAdd(added.Id, added)) Log.Problem($"two parts have the Id \"{added.Id}\", the second one is left out");
            }

            return all.Values.OrderBy(added => added.Id, StringComparer.Ordinal).ToImmutableArray();
        }

        internal static string Wrong(PackageAnimationAddedPartsSpec added)
        {
            if (string.IsNullOrEmpty(added.Id)) return "it has no Id";
            if (string.IsNullOrEmpty(added.Model)) return "it has no Model";
            if (added.Buildings.IsDefaultOrEmpty) return "it names no Buildings";
            if (added.Places.IsDefaultOrEmpty) return "it has no Places";
            if (added.Places.Any(place => place.Size is { } size && !(size > 0f))) return "Size must be more than 0";
            return added.Parts.IsDefaultOrEmpty || added.Parts.Any(part => string.IsNullOrEmpty(part.Node)) ? "Parts is missing, or a part has no Node" : null;
        }

        private ImmutableArray<PackageAnimationDoorSpec> Read()
        {
            var doors = new Dictionary<string, PackageAnimationDoorSpec>();
            foreach (var door in _specs.GetSpecs<PackageAnimationDoorSpec>())
            {
                var wrong = Wrong(door);
                if (wrong != null) Log.Problem($"the door \"{door.Id}\" is left out: {wrong}");
                else if (!doors.TryAdd(door.Id, door)) Log.Problem($"two doors have the Id \"{door.Id}\", the second one is left out");
            }

            return doors.Values.OrderBy(door => door.Id, StringComparer.Ordinal).ToImmutableArray();
        }

        internal static string Wrong(PackageAnimationDoorSpec door)
        {
            if (string.IsNullOrEmpty(door.Id)) return "it has no Id";
            if (string.IsNullOrEmpty(door.Doorway)) return "it has no Doorway, the material of the dark opening";
            if (string.IsNullOrEmpty(door.Model)) return "it has no Model";
            if (!(door.Width > 0f && door.Height > 0f)) return "Width and Height must be more than 0";
            return door.Parts.IsDefault || door.Parts.Any(part => string.IsNullOrEmpty(part.Node)) ? "Parts is missing, or a part has no Node" : null;
        }
    }
}

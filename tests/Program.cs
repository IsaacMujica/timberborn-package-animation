using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Newtonsoft.Json.Linq;
using PackageAnimation;
using Timberborn.BlueprintSystem;
using Timberborn.Timbermesh;
using Numbers = System.Numerics;

// Usage: Tests <game Managed folder> <build output> <folder with the game's Blueprints> <folder with stock building models> <doors.tsv> [mod folder that brings doors] [how many buildings get one, 78 when left out]
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = Path.Combine(args[0], name.Name + ".dll");
    var unity = Path.Combine(typeof(Checks).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(one => one.Key == "Unity").Value, name.Name + ".dll");
    if (name.Name.StartsWith("UnityEngine") && File.Exists(unity))
    {
        // The package gives engine methods a body, which .NET refuses. Reading and writing it with Cecil leaves the bodies out.
        using var module = Mono.Cecil.AssemblyDefinition.ReadAssembly(unity);
        // .NET makes these marks when it reads the game's model classes, so their constructors must do nothing instead of failing.
        foreach (var make in module.MainModule.Types.Where(type => type.Namespace == "JetBrains.Annotations").SelectMany(type => type.Methods).Where(one => one.IsConstructor))
        {
            make.Body = new Mono.Cecil.Cil.MethodBody(make);
            make.Body.GetILProcessor().Emit(Mono.Cecil.Cil.OpCodes.Ret);
        }

        var clean = new MemoryStream();
        module.Write(clean);
        clean.Position = 0;
        return context.LoadFromStream(clean);
    }

    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
return new Checks(args).Run();

internal sealed class Checks
{
    private readonly string _built, _blueprints, _models, _known, _mod;
    private readonly int _expected;
    private int _failed;

    internal Checks(string[] args)
    {
        _built = args[1];
        _blueprints = args[2];
        _models = args[3];
        _known = args[4];
        _mod = args.Length > 5 ? args[5] : null;
        _expected = args.Length > 6 ? int.Parse(args[6]) : 78;
    }

    private void Check(string what, Func<bool> test)
    {
        bool ok;
        try { ok = test(); } catch (Exception error) { ok = false; Console.WriteLine(error); }
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + what);
        if (!ok) _failed++;
    }

    internal int Run()
    {
        Doorways();
        Choosing();
        Files();
        Moving();
        Levelling();
        Repeating();
        AddedFiles();
        Pacing();
        Seeing();
        Alone();
        if (_mod != null) Mod();
        Tones();
        Console.WriteLine(_failed == 0 ? "All passed" : _failed + " failed");
        return _failed;
    }

    private sealed record Building(string Name, Doorway? Door, HashSet<string> Specs, HashSet<string> Materials);

    private List<Building> _buildings;

    private List<Building> Buildings()
    {
        if (_buildings != null) return _buildings;
        _buildings = new List<Building>();
        var files = Directory.GetFiles(Path.Combine(_blueprints, "Buildings"), "*.blueprint.json", SearchOption.AllDirectories).ToDictionary(file => Path.GetFileName(file).Replace(".blueprint.json", ""));
        foreach (var file in Directory.GetFiles(_models, "*.Model.timbermesh").OrderBy(file => file, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file).Replace(".Model.timbermesh", "").Replace(".ConstructionStageFinal", "");      // a Wonder's finished look is its last building stage
            if (!files.TryGetValue(name, out var blueprint)) continue;
            var all = JObject.Parse(File.ReadAllText(blueprint));
            if (all["BlockObjectSpec"]?["Entrance"] is not JObject entrance || !(bool)entrance["HasEntrance"]) continue;
            using var stream = File.OpenRead(file);
            var model = TimbermeshReader.ReadFromStream(stream);
            var materials = model.Nodes.SelectMany(node => node.Meshes).Select(mesh => mesh.Material).ToHashSet();
            var at = entrance["Coordinates"];
            var door = ModelReader.FindDoorway(model.Nodes, "WindowsAtlas." + name.Split('.').Last(), new Numbers.Vector3((float)at["X"] + .5f, (float)at["Z"] - (float)all["BlockObjectSpec"]["BaseZ"], (float)at["Y"] + 1));
            _buildings.Add(new Building(name, door, all.Properties().Select(one => one.Name).ToHashSet(), materials));
        }

        return _buildings;
    }

    private void Doorways()
    {
        var known = File.ReadAllLines(_known).Skip(1).Select(line => line.Split('\t')).ToDictionary(line => line[0]);
        var found = Buildings().Where(one => one.Door != null).ToDictionary(one => one.Name, one => one.Door.Value);
        // Two dark panels at an entrance that beavers don't go through as a door: a door style leaves them out by name.
        var extra = found.Keys.Where(name => !known.ContainsKey(name)).ToList();
        Console.WriteLine($"      {Buildings().Count} models with an entrance, {found.Count} doorways. Not in the list: {string.Join(", ", extra)}. Missing: {string.Join(", ", known.Keys.Where(name => !found.ContainsKey(name)))}");
        Check("finds the 78 known doorways", () => known.Count == 78 && known.Keys.All(found.ContainsKey));
        Check("finds nothing else but the ones that styles leave out", () => extra.All(name => name.StartsWith("Motivatorium.") || name.StartsWith("Airlock.")));
        Check("sizes and places agree with the measured ones", () =>
        {
            var wrong = known.Values.Where(line =>
            {
                var door = found[line[0]];
                var n = line.Skip(1).Select(float.Parse).ToArray();
                return Math.Abs(door.Height - n[1]) > .02f || Math.Abs(door.Floor.Y - n[3]) > .02f
                       || (n[5] == 0 && (Math.Abs(door.Width - n[0]) > .02f || Math.Abs(door.Floor.X - door.Width / 2 - n[2]) > .02f || Math.Abs(door.Floor.Z - n[4]) > .03f));
            }).Select(line => $"{line[0]} {found[line[0]].Floor} {found[line[0]].Outward} {found[line[0]].Width} {found[line[0]].Height}").ToList();
            wrong.ForEach(Console.WriteLine);
            return wrong.Count == 0;
        });
        Check("turned doorways look out at an angle", () => new[] { "WaterPump.Folktails", "DeepWaterPump.IronTeeth" }.All(name => Math.Abs(Math.Abs(found[name].Outward.X) - .55f) < .12f));
        // A plain copy of a model wakes its animations without the game's services, and the game stops.
        Check("the package never copies a game object", () =>
        {
            using var package = Mono.Cecil.AssemblyDefinition.ReadAssembly(Directory.GetFiles(_built, "PackageAnimation.dll", SearchOption.AllDirectories).First());
            var calls = package.MainModule.GetMemberReferences().Select(one => one.Name).ToList();
            return calls.Count > 50 && !calls.Contains("Instantiate");
        });
        Check("no doorway in an empty model", () => DoorwayFinder.Find(new List<Numbers.Vector3>(), new List<Numbers.Vector2>(), default) == null);
    }

    private static PackageAnimationDoorSpec Door(string id, string[] buildings = null, string[] except = null, string with = null, int priority = 0) => new()
    {
        Id = id, Doorway = "W", Model = "m", Width = 1, Height = 1, Priority = priority, WithSpec = with,
        Buildings = buildings?.ToImmutableArray() ?? default, Except = except?.ToImmutableArray() ?? default,
        Parts = ImmutableArray.Create(new PackageAnimationPartSpec { Node = "a" })
    };

    private void Choosing()
    {
        string Pick(string building, params PackageAnimationDoorSpec[] doors) => DoorChooser.Choose(doors, building, new[] { "DwellingSpec" }, new[] { "W" })?.Id;
        Check("no door without a door file", () => Pick("Lodge.Folktails") == null);
        Check("a named building beats a kind, a kind beats all", () =>
            Pick("Lodge.Folktails", Door("all", priority: 9), Door("kind", with: "DwellingSpec", priority: 5), Door("named", new[] { "Lodge" })) == "named"
            && Pick("Lodge.Folktails", Door("all", priority: 9), Door("kind", with: "DwellingSpec")) == "kind");
        Check("names with and without faction, never half a name", () =>
            Pick("Lodge.Folktails", Door("a", new[] { "Lodge.Folktails" })) == "a" && Pick("LodgeX.Folktails", Door("a", new[] { "Lodge" })) == null && Pick("Lodge.IronTeeth", Door("a", new[] { "Lodge.Folktails" })) == null);
        Check("exceptions, priority, and the same choice in any order", () =>
            Pick("Lodge.Folktails", Door("a", except: new[] { "Lodge" })) == null && Pick("Lodge.Folktails", Door("a"), Door("b", priority: 1)) == "b"
            && Pick("Lodge.Folktails", Door("b"), Door("a")) == "a" && Pick("Lodge.Folktails", Door("a"), Door("b")) == "a");
        Check("only for a doorway of its own material", () => DoorChooser.Choose(new[] { Door("a") }, "Lodge", Array.Empty<string>(), new[] { "Other" }) == null);
        Check("door files with a mistake are named", () => PartBook.Wrong(Door("a")) == null && PartBook.Wrong(Door("")) != null && PartBook.Wrong(Door("a") with { Width = 0 }) != null && PartBook.Wrong(Door("a") with { Parts = default }) != null);
    }

    private sealed class Book : ISpecService
    {
        internal object[] Specs = Array.Empty<object>();
        public Blueprint GetBlueprint(string path) => throw new NotSupportedException();
        public T GetSingleSpec<T>() where T : ComponentSpec => Specs.OfType<T>().Single();
        // The game finds a spec by its exact class.
        public IEnumerable<T> GetSpecs<T>() where T : ComponentSpec => Specs.Where(one => one.GetType() == typeof(T)).Cast<T>();
    }

    private void Files()
    {
        static ImmutableArray<PackageAnimationPartSpec> Parts(string when, params string[] nodes) => nodes.Select(node => new PackageAnimationPartSpec { Node = node, When = when }).ToImmutableArray();
        var book = new PartBook(new Book { Specs = new object[]
        {
            new PackageAnimationBuildingsSpec { Buildings = ImmutableArray.Create("My.Cottage"), Parts = Parts(null, "Leaf", "Lid") },
            new PackageAnimationBuildingsSpec { Buildings = ImmutableArray.Create("My.Mill.Folktails"), Parts = Parts("Working", "Lid") },
            new PackageAnimationBuildingsSpec { Parts = Parts(null, "Leaf") }
        } });
        Check("a file of its own reaches only the buildings it names", () => book.PlansFor("My.Cottage.IronTeeth", null).Count == 2 && book.PlansFor("My.Mill.Folktails", null).Count == 1 && book.PlansFor("My.Mill.IronTeeth", null).Count == 0 && book.PlansFor("Lodge.Folktails", null).Count == 0);
        Check("the building's own line wins over a file", () => book.PlansFor("My.Cottage.Folktails", new PackageAnimationPartsSpec { Parts = Parts("Night", "Lid") }) is { Count: 2 } both && both["Lid"].When == Reason.Night && both["Leaf"].When == Reason.Passing);
        Check("only a part that moves for someone who passes is a door of its own", () => book.HasOwnDoor("My.Cottage.Folktails", null) && !book.HasOwnDoor("My.Mill.Folktails", null) && !book.HasOwnDoor("Lodge.Folktails", null)
            && book.HasOwnDoor("Lodge.Folktails", new PackageAnimationPartsSpec { Parts = Parts("Passing", "Leaf") }));
    }

    private void Moving()
    {
        Check("opens, waits, closes", () =>
        {
            var mover = new Mover();
            mover.Ask(0, 1);
            mover.Step(.125f, .25f, .5f);
            var half = mover.At;
            mover.Step(.2f, .25f, .5f);
            mover.Forget(.99f);
            var open = mover.At == 1 && mover.Resting && mover.Wanted;
            mover.Forget(1f);
            mover.Step(.25f, .25f, .5f);
            var closing = mover.At;
            mover.Step(9, .25f, .5f);
            return half == .5f && open && closing == .5f && mover.At == 0 && mover.Resting;
        });
        Check("turns round when someone comes while it closes", () =>
        {
            var mover = new Mover();
            mover.Ask(0, 1);
            mover.Snap();
            mover.Forget(2);
            mover.Step(.25f, .25f, .5f);
            mover.Ask(2, 1);
            mover.Step(.125f, .25f, .5f);
            return mover.At == 1f;
        });
        Check("no time between ends means at once", () =>
        {
            var mover = new Mover();
            mover.Ask(0, 1);
            mover.Step(0, 0, 0);
            return mover.At == 1;
        });
        Check("a paused game moves nothing", () =>
        {
            var mover = new Mover();
            mover.Ask(0, 1);
            mover.Step(0, .25f, .5f);
            return mover.At == 0;
        });
    }

    private void Levelling()
    {
        Check("a gauge goes to a level, stays there asleep, and goes back down", () =>
        {
            var mover = new Mover();
            mover.Follow(.5f);
            mover.Step(.1f, .5f, 1f);
            var rising = mover.At;
            mover.Step(9, .5f, 1f);
            var there = mover.At == .5f && mover.Resting;
            mover.Follow(.25f);
            mover.Step(.1f, .5f, 1f);
            var falling = mover.At;
            mover.Step(9, .5f, 1f);
            return Math.Abs(rising - .2f) < 1e-5f && there && Math.Abs(falling - .4f) < 1e-5f && mover.At == .25f;
        });
        Check("a drop more or less doesn't wake a gauge, and nonsense is empty", () =>
        {
            var mover = new Mover();
            mover.Follow(.5f);
            mover.Snap();
            mover.Follow(.5004f);
            var still = mover.Resting;
            mover.Follow(float.NaN);
            var none = mover.Goal == 0f;
            mover.Follow(7);
            return still && none && mover.Goal == 1f;
        });
        Check("between two levels, and over a line", () => Levels.Between(.5f, 0, 1) == .5f && Levels.Between(.5f, .25f, .75f) == .5f && Levels.Between(.1f, .25f, .75f) == 0 && Levels.Between(.9f, .25f, .75f) == 1
            && Levels.Between(.98f, .99f, .99f) == 0 && Levels.Between(1, .99f, .99f) == 1 && Levels.Between(0, 0, 0) == 0 && Levels.Between(1, 0, 1) == 1 && Levels.Share(3, 0) == 0 && Levels.Share(1, 4) == .25f);
        Check("the eight levels are levels, the eleven others are not", () => Enum.GetValues<Reason>().Count(one => one.HasLevel()) == 8 && Enum.GetValues<Reason>().Length == 19 && !Reason.Warning.HasLevel() && Reason.Stock.HasLevel());
    }

    private void Repeating()
    {
        Check("a swing starts at rest, is out half way, and is back", () =>
        {
            var wave = new Wave();
            var start = wave.Swung;
            wave.Step(1, 2);
            var half = wave.Swung;
            wave.Step(1, 2);
            return start == 0 && Math.Abs(half - 1) < 1e-5f && wave.Phase == 0 && Math.Abs(wave.Swung) < 1e-5f;
        });
        Check("a wheel ends its round and stops, and a paused game stops it where it is", () =>
        {
            var wave = new Wave();
            wave.Step(3.5f, 1);
            wave.Step(0, 1);
            var on = wave.Phase == .5f && wave.Finish(.25f, 1) && wave.Phase == .75f;
            return on && !wave.Finish(.5f, 1) && wave.Phase == 0 && !wave.Finish(.5f, 1);
        });
    }

    private void AddedFiles()
    {
        var said = new List<string>();
        Log.Listener = said.Add;
        var part = new PackageAnimationPartSpec { Node = "Lid" };
        PackageAnimationAddedPartsSpec One(string id, params PackageAnimationPartSpec[] parts) => new()
        {
            Id = id, Model = "m", When = "Stock", Buildings = ImmutableArray.Create("Tank"), Places = ImmutableArray.Create(new PackageAnimationPlaceSpec()), Parts = parts.ToImmutableArray()
        };
        Check("added parts with a mistake are named", () => PartBook.Wrong(One("a", part)) == null && PartBook.Wrong(One("", part)) != null && PartBook.Wrong(One("a", part) with { Buildings = default }) != null
            && PartBook.Wrong(One("a", part) with { Places = default }) != null && PartBook.Wrong(One("a")) != null && PartBook.Wrong(One("a", part) with { Model = null }) != null
            && PartBook.Wrong(One("a", part) with { Places = ImmutableArray.Create(new PackageAnimationPlaceSpec { Size = 0 }) }) != null);
        var book = new PartBook(new Book { Specs = new object[] { One("b", part), One("a", part), One("a", part with { Node = "Other" }), One("", part) } });
        Check("only good files count, each Id once, in the same order", () => book.Added.Select(one => one.Id).SequenceEqual(new[] { "a", "b" }) && book.ChangesModels && book.Doors.Length == 0 && said.Count == 2);
        Check("an added part never counts as a part of the building's own model", () => book.PlansFor("Tank.Folktails", null).Count == 0 && !book.HasOwnDoor("Tank.Folktails", null));
        Check("a part takes its reason from the file, or names its own", () => book.Plan(part, book.Added[0]).When == Reason.Stock && book.Plan(part with { When = "Wind" }, book.Added[0]).When == Reason.Wind);
        Check("nothing to add, nothing to change", () => !new PartBook(new Book()).ChangesModels);
        Check("a file from version 0.1 behaves as before", () => book.Plan(part, Door("d")) is { When: Reason.Passing, From: 0, To: 1, Not: false, Repeats: Repeat.No, Opens: .25f, Closes: .5f, Waits: 1 });
        Check("repeat and its limits", () => book.Plan(part with { Repeats = "Swing", Every = 0 }, Door("d")) is { Repeats: Repeat.Swing, Every: .1f } && book.Plan(part with { Repeats = "Sideways" }, Door("d")).Repeats == Repeat.No && said.Last().Contains("Sideways"));
        Log.Listener = null;
    }

    private void Pacing()
    {
        Check("at x7 only the game's clock runs seven times as fast", () =>
        {
            var clock = new Clock(0, .07f, 7, 1 / MathF.Sqrt(7), true);
            return clock.Fast && clock.Seconds(Pace.Game) == .07f && Math.Abs(clock.Seconds(Pace.Normal) - .01f) < 1e-6f && Math.Abs(clock.Seconds(Pace.Calm) - .07f / MathF.Sqrt(7)) < 1e-6f;
        });
        Check("x3 is not fast, and at x1 all clocks agree", () => !new Clock(0, .03f, 3, .5f, true).Fast && new Clock(0, .01f, 1, 1, true) is var one && one.Seconds(Pace.Game) == .01f && one.Seconds(Pace.Calm) == .01f && one.Seconds(Pace.Normal) == .01f);
        Check("a paused game stops every clock", () => new Clock(0, 0, 0, 0, true) is var none && none.Seconds(Pace.Game) == 0 && none.Seconds(Pace.Calm) == 0 && none.Seconds(Pace.Normal) == 0 && !none.Fast);
        Check("with the calm rule off everything follows the game", () => new Clock(0, .07f, 7, .4f, false) is var all && !all.Fast && all.Seconds(Pace.Normal) == .07f && all.Seconds(Pace.Calm) == .07f);
        var said = new List<string>();
        Log.Listener = said.Add;
        var book = new PartBook(new Book());
        PartPlan Plan(string when, string pace = null, string repeats = null) => book.Plan(new PackageAnimationPartSpec { Node = "a", When = when, Pace = pace, Repeats = repeats }, Door("d"));
        Check("each reason has its usual pace, a file can choose another", () => Plan(null).Pace == Pace.Game && Plan("Inside").Pace == Pace.Game && Plan("Working").Pace == Pace.Calm && Plan("Stock").Pace == Pace.Normal && Plan("Night").Pace == Pace.Normal
            && Plan("Working", "Game").Pace == Pace.Game && Plan("Night", "Slow").Pace == Pace.Normal && said.Single().Contains("Slow"));
        Check("only what repeats at the normal pace and shows no level is a decoration", () => Plan("Always", null, "Round").OnlyDecorates && !Plan("Night").OnlyDecorates && !Plan("Wind", null, "Round").OnlyDecorates && Plan("Wind", null, "Round").ShowsValue && !Plan("Inside", null, "Swing").OnlyDecorates && !Plan(null).ShowsValue);
        Log.Listener = null;
        Check("too much work lets parts rest, little work brings them back one by one", () =>
        {
            var budget = new Budget();
            var now = 0f;
            void Run(float share, int frames) { for (var i = 0; i < frames; i++) budget.Note(now += .02f, share * .02f, .02f, 80); }
            Run(.015f, 500);
            var fine = budget.Resting == 0;
            Run(.05f, 60);
            var some = budget.Resting;
            Run(.05f, 2000);
            var all = budget.Resting == 80;
            Run(.001f, 200);
            var back = budget.Resting;
            Run(.001f, 4000);
            return fine && some > 0 && some < 80 && all && back > 60 && back < 80 && budget.Resting == 0;
        });
    }

    private void Seeing()
    {
        // The game's camera: 16:9, looking down the Z axis.
        static Eye Camera(float fov = 45) => new(default, Numbers.Vector3.UnitZ, Numbers.Vector3.UnitY, 1 / MathF.Tan(fov * MathF.PI / 360) / (16f / 9), 1 / MathF.Tan(fov * MathF.PI / 360));
        Seen At(float x, float y, float z, Seen before = Seen.Beside, float smallest = .01f, float size = .68f) => Camera().Look(new Numbers.Vector3(x, y, z), size, smallest, before);
        Check("in the middle, at the edges, outside, behind", () =>
            At(0, 0, 32) == Seen.Well && At(0, 13, 32) == Seen.Well && At(23, 0, 32) == Seen.Well && At(0, 18, 32) == Seen.Beside && At(30, 0, 32) == Seen.Beside && At(0, 0, -5) == Seen.Beside);
        Check("right is right: a camera that is turned", () =>
        {
            var eye = new Eye(default, Numbers.Vector3.UnitX, Numbers.Vector3.UnitY, 1.36f, 2.41f);
            return eye.Look(new Numbers.Vector3(32, 0, 20), .68f, .01f, Seen.Well) == Seen.Well && eye.Look(new Numbers.Vector3(0, 0, 32), .68f, .01f, Seen.Well) == Seen.Beside;
        });
        Check("too far is too small, a larger part is seen from farther", () => At(0, 0, 150) == Seen.TooSmall && At(0, 0, 150, size: 4) == Seen.Well);
        Check("no flicker on the line", () =>
        {
            var line = .68f * 2.41421f / 2 / .01f;
            return At(0, 0, line * .97f, Seen.Well) == Seen.Well && At(0, 0, line * .97f, Seen.TooSmall) == Seen.TooSmall && At(0, 0, line * .88f, Seen.TooSmall) == Seen.Well;
        });
        Console.WriteLine($"      a door of .68 tiles stops at {.68f * 2.41421f / 2 / .01f:0} tiles with a 45 degree camera");
    }

    /// <summary>The package is a download of its own: it asks for no other mod of ours, holds no door, and names none.</summary>
    private void Alone()
    {
        var folder = Path.Combine(_built, "PackageAnimation");
        var manifest = JObject.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")));
        Check("requires no other mod", () => manifest["RequiredMods"] is not JArray { Count: > 0 });
        Check("only Mod Settings is optional", () => manifest["OptionalMods"]!.Select(one => (string)one["Id"]).SequenceEqual(new[] { "eMka.ModSettings" }));
        Check("brings no model and no blueprint", () => !Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Any(file => file.EndsWith(".timbermesh") || file.Contains(".blueprint")));
        Check("names no other mod of ours, in any file", () => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).All(file =>
        {
            var bytes = File.ReadAllBytes(file);
            var text = System.Text.Encoding.Latin1.GetString(bytes) + System.Text.Encoding.Unicode.GetString(bytes) + System.Text.Encoding.Unicode.GetString(bytes.Skip(1).ToArray());
            return new[] { "BetterAnimations", "Better Animations", "BeaverKit", "Beaver Kit" }.All(name => !text.Contains(name));
        }));
        Check("the code refers only to the game, Unity and .NET", () =>
        {
            using var module = Mono.Cecil.AssemblyDefinition.ReadAssembly(Path.Combine(folder, "PackageAnimation.dll"));
            var other = module.MainModule.AssemblyReferences.Select(one => one.Name).Where(name => !name.StartsWith("Timberborn.") && !name.StartsWith("UnityEngine") && !name.StartsWith("System") && name != "netstandard" && name != "Bindito.Core").ToList();
            other.ForEach(Console.WriteLine);
            return other.Count == 0;
        });
        Check("beavers far away are looked at in one of eight frames, and doors open exactly as before", Rounds);
        Check("a station's door opens for who changes ways there, not for who stays in the tube", () =>
        {
            const int road = 0, tube = 2;
            // A path as the game notes it: each step has a kind, written at its start or at its end.
            bool At(int[] steps, int corner, bool atStart)
            {
                int Kind(int i) => atStart ? steps[Math.Min(i, steps.Length - 1)] : steps[Math.Max(i - 1, 0)];
                return Crossing.UsesDoor(Kind(corner - 1), Kind(corner), Kind(corner + 1), road);
            }

            return new[] { true, false }.All(atStart => At(new[] { road, road, tube, tube, tube }, 2, atStart) && At(new[] { tube, tube, tube, road, road }, 3, atStart)
                && !At(new[] { tube, tube, tube, tube, tube, tube }, 3, atStart) && At(new[] { road, road, road, road, road }, 2, atStart));
        });
        Check("no station is missed by the fast look, and most other tiles are passed over", () =>
        {
            var dice = new Random(7);
            var marks = new StationMarks();
            var real = Enumerable.Range(0, 40).Select(_ => (X: dice.Next(256), Z: dice.Next(256))).ToHashSet();
            if (marks.Any || marks.Maybe(3, 3)) return false;
            foreach (var one in real) marks.Add(one.X, one.Z);
            var maybe = 0;
            for (var x = 0; x < 256; x++) for (var z = 0; z < 256; z++) maybe += marks.Maybe(x, z) ? 1 : 0;
            var all = marks.Any && real.All(one => marks.Maybe(one.X, one.Z)) && maybe <= 40 * 16;
            marks.Clear();
            return all && !marks.Any && real.All(one => !marks.Maybe(one.X, one.Z));
        });
        Check("the timer adds up frames, ticks and builds, and tells only what is new", () =>
        {
            var work = new Work();
            long Ago(double ms) => Work.Now - (long)(ms * System.Diagnostics.Stopwatch.Frequency / 1000);
            work.Add(Job.Paths, Ago(4));
            work.Add(Job.Build, Ago(2));
            var first = work.New(Ago(10));
            work.Add(Job.Frame, Ago(10));
            var second = work.New(Work.Now);
            work.Add(Job.Show, Ago(5));
            var fine = Math.Abs(first - .016f) < .002f && second < .002f && Math.Abs(work.All - 16) < 2 && Math.Abs(work[Job.Show] - 5) < 1;
            work.Clear();
            return fine && work.All == 0 && work.New(Work.Now) < .001f;
        });
        Check("only reads where a beaver walks, and never changes it", () =>
        {
            using var module = Mono.Cecil.AssemblyDefinition.ReadAssembly(Path.Combine(folder, "PackageAnimation.dll"));
            var used = module.MainModule.GetMemberReferences().Where(one => new[] { "Timberborn.WalkingSystem", "Timberborn.CharacterMovementSystem", "Timberborn.Navigation", "Timberborn.CharacterNavigation" }
                .Contains(one.DeclaringType.Scope.Name)).Select(one => one.Name).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToList();
            var fine = new[] { "GetDefaultGroupId", "Stopped", "add_StartedNewPath", "get_GroupId", "get_PathCorners", "get_Position", "remove_StartedNewPath" };
            used.Except(fine).ToList().ForEach(Console.WriteLine);
            return used.Contains("get_PathCorners") && used.All(fine.Contains);
        });
        Check("five English texts, the four older ones also in Spanish, none empty", () =>
        {
            var texts = new[] { "enUS", "esES" }.Select(one => File.ReadAllLines(Path.Combine(folder, "Localizations", one + ".csv")).Skip(1).Where(line => line.Length > 0).ToDictionary(line => line.Split(',')[0], line => line.Substring(line.IndexOf(',') + 1).Trim(',', '"', ' '))).ToList();
            return texts[0].Count == 5 && texts[1].Count == 4 && texts[1].Keys.All(texts[0].ContainsKey) && texts.All(one => one.Values.All(text => text.Length > 5)) && texts[1].All(one => texts[0][one.Key] != one.Value);
        });
        Check("without a door file no stock building gets a door", () => Buildings().All(one => DoorChooser.Choose(Array.Empty<PackageAnimationDoorSpec>(), one.Name, one.Specs, one.Materials) == null));
    }

    private sealed class Beaver : IWalks
    {
        public int Spot { get; set; } = -1;
        public bool Far { get; set; }
        internal readonly List<(int Door, bool Was, float Next, bool Arrives)> Passes = new();
        internal float At, Speed, End;

        internal Beaver Twin() => new() { At = At, Speed = Speed, End = End };
    }

    /// <summary>Beavers on one long street of doors, looked at the old way and the new way, with the camera jumping about.</summary>
    private static bool Rounds()
    {
        const int doors = 60, frames = 6000;
        var dice = new Random(11);
        var seen = new bool[doors];
        float time = 0;
        long oldLooks = 0, newLooks = 0, opened = 0;
        HashSet<(int, int)> one = new(), two = new();
        After Look(Beaver b, int id, HashSet<(int, int)> open, ref long looks)
        {
            looks++;
            if (b.At >= b.End) b.Passes.Clear();
            for (var i = b.Passes.Count - 1; i >= 0; i--)
            {
                var pass = b.Passes[i];
                if (time < pass.Next) continue;
                var away = Math.Abs(b.At - pass.Door * 10);
                if (away <= 1f)
                {
                    pass.Was = true;
                    if (seen[pass.Door]) open.Add((id, pass.Door));
                }
                else if (pass.Was && away > 1.4f)
                {
                    b.Passes.RemoveAt(i);
                    continue;
                }

                pass.Next = time + Math.Max(0f, away - 1f) / 12f;
                b.Passes[i] = pass;
            }

            return b.Passes.Count == 0 ? After.Done : b.Passes.Any(p => seen[p.Door]) ? After.Near : After.Far;
        }

        var before = Enumerable.Range(0, 300).Select(_ => new Beaver()).ToArray();
        var now = before.Select(b => b.Twin()).ToArray();
        var ids = now.Select((b, i) => (b, i)).ToDictionary(p => p.b, p => p.i);
        var rounds = new Rounds<Beaver>(b => Look(b, ids[b], two, ref newLooks), b => b.Passes.Any(p => seen[p.Door]));
        for (var frame = 0; frame < frames; frame++)
        {
            time += .09f * 7;
            for (var i = 0; i < before.Length; i++)
            {
                before[i].At = now[i].At = before[i].At + before[i].Speed * .09f * 7;
                if (before[i].At < before[i].End || dice.Next(6) != 0) continue;
                int from = dice.Next(doors - 1), to = dice.Next(from + 1, doors);
                foreach (var b in new[] { before[i], now[i] })
                {
                    b.At = from * 10;
                    b.End = to * 10;
                    b.Passes.Clear();
                    b.Passes.Add((from, false, 0, false));
                    b.Passes.Add((to, false, 0, true));
                }

                before[i].Speed = now[i].Speed = 2 + (float)dice.NextDouble();
                rounds.Put(now[i], now[i].Passes.Any(p => seen[p.Door]) ? After.Near : After.Far);
            }

            var shown = false;
            if (dice.Next(20) == 0)
            {
                var middle = dice.Next(doors);
                for (var d = 0; d < doors; d++)
                {
                    var sees = Math.Abs(d - middle) < 3;
                    shown |= sees && !seen[d];
                    seen[d] = sees;
                }
            }

            one.Clear();
            two.Clear();
            for (var i = 0; i < before.Length; i++) if (before[i].Passes.Count > 0) Look(before[i], i, one, ref oldLooks);
            rounds.Go(shown);
            opened += one.Count;
            if (!one.SetEquals(two)) return false;
            if (now.Any(b => b.Spot >= 0 && !b.Far && !b.Passes.Any(p => seen[p.Door])) || rounds.Near + rounds.Far != now.Count(b => b.Spot >= 0)) return false;
        }

        Console.WriteLine($"      {opened} door moments the same; {oldLooks} looks before, {newLooks} now");
        rounds.Clear();
        return opened > 1000 && newLooks * 3 < oldLooks && now.All(b => b.Spot == -1);
    }

    /// <summary>A mod that brings doors: every known doorway gets one, and every named part is in its model.</summary>
    private void Mod()
    {
        var files = Directory.GetFiles(_mod, "*.blueprint.json", SearchOption.AllDirectories).ToDictionary(file => file, file => JObject.Parse(File.ReadAllText(file)));
        var own = files.Values.Where(one => one["PackageAnimationBuildingsSpec"] != null).ToList();
        if (own.Count > 0) Check("a file for named buildings holds nothing else, and every model has its parts", () => own.All(one => one.Count == 1 && one["PackageAnimationBuildingsSpec"]!["Buildings"]!.All(building =>
        {
            using var stream = File.OpenRead(Directory.GetFiles(_mod, building + ".Model.timbermesh", SearchOption.AllDirectories).Single());
            var names = TimbermeshReader.ReadFromStream(stream).Nodes.Select(node => node.Name).ToList();
            return one["PackageAnimationBuildingsSpec"]["Parts"]!.All(part => names.Count(name => name == (string)part["Node"]) == 1);
        })));
        var added = files.Values.Select(file => file["PackageAnimationAddedPartsSpec"]).Where(one => one != null).ToList();
        if (added.Count > 0) Check($"{added.Count} added parts: each model has its parts, each building exists, and all stays on the building's own tiles", () => added.All(one =>
        {
            using var stream = File.OpenRead(Path.Combine(_mod, one["Model"] + ".timbermesh"));
            var nodes = TimbermeshReader.ReadFromStream(stream).Nodes.ToList();
            if (!one["Parts"]!.All(part => nodes.Any(node => node.Name == (string)part["Node"]) && Enum.TryParse<Reason>((string)part["When"] ?? (string)one["When"], out _))) return false;
            foreach (var name in one["Buildings"]!.Select(name => (string)name))
            {
                var size = JObject.Parse(File.ReadAllText(Directory.GetFiles(_blueprints, name + ".blueprint.json", SearchOption.AllDirectories).Single()))["BlockObjectSpec"]!["Size"];
                foreach (var place in one["Places"]!)
                {
                    if (place["On"] != null) continue;
                    var turn = Numbers.Matrix4x4.CreateRotationY((float?)place["Turned"]?["Y"] * MathF.PI / 180 ?? 0);
                    foreach (var node in nodes)
                    {
                        var data = node.VertexProperties.First(two => two.Name == "position").Data;
                        for (var i = 0; i < data.Length; i += 12)
                        {
                            var at = Numbers.Vector3.Transform(new Numbers.Vector3(BitConverter.ToSingle(data, i) + node.Position.X, BitConverter.ToSingle(data, i + 4) + node.Position.Y, BitConverter.ToSingle(data, i + 8) + node.Position.Z), turn);
                            float x = at.X + (float)place["At"]!["X"], z = at.Z + (float)place["At"]["Z"];
                            if (x < -.001f || z < -.001f || x > (float)size["X"] + .001f || z > (float)size["Y"] + .001f) { Console.WriteLine($"{one["Id"]} leaves its tiles at {x:0.00} {z:0.00}"); return false; }
                        }
                    }
                }
            }

            return true;
        }));
        if (files.Values.All(one => one["PackageAnimationDoorSpec"] == null)) return;
        static ImmutableArray<string> Names(JToken list) => list is JArray all ? all.Select(one => (string)one).ToImmutableArray() : default;
        var doors = files.Values.Select(file => file["PackageAnimationDoorSpec"]).Where(one => one != null).Select(one => new PackageAnimationDoorSpec
        {
            Id = (string)one["Id"], Doorway = (string)one["Doorway"], Model = (string)one["Model"], Width = (float)one["Width"], Height = (float)one["Height"], WithSpec = (string)one["WithSpec"], When = (string)one["When"],
            Priority = (int?)one["Priority"] ?? 0, Buildings = Names(one["Buildings"]), Except = Names(one["Except"]), Parts = one["Parts"]!.Select(part => new PackageAnimationPartSpec { Node = (string)part["Node"] }).ToImmutableArray()
        }).ToList();
        Check($"{doors.Count} door files without a mistake", () => doors.Count > 0 && doors.All(door => PartBook.Wrong(door) == null) && doors.Select(door => door.Id).Distinct().Count() == doors.Count);
        Check("each model is there and has the named parts", () => doors.All(door =>
        {
            using var stream = File.OpenRead(Path.Combine(_mod, door.Model + ".timbermesh"));
            var names = TimbermeshReader.ReadFromStream(stream).Nodes.Select(node => node.Name).ToHashSet();
            return door.Parts.All(part => names.Contains(part.Node));
        }));
        var chosen = Buildings().Where(one => one.Door != null).ToDictionary(one => one.Name, one => DoorChooser.Choose(doors, one.Name, one.Specs, one.Materials));
        Check($"exactly {_expected} buildings get a door", () => chosen.Count(one => one.Value != null) == _expected && (_expected < 78 || chosen.Where(one => one.Value == null).All(one => one.Key.StartsWith("Motivatorium.") || one.Key.StartsWith("Airlock."))));
        // For drawing the doors in their places outside the game.
        if (Environment.GetEnvironmentVariable("DOORS_TO") is { } to) File.WriteAllText(to, new JObject(chosen.Where(one => one.Value != null).Select(one =>
        {
            var door = Buildings().Single(building => building.Name == one.Key).Door.Value;
            return new JProperty(one.Key, new JObject { ["style"] = one.Value.Id, ["at"] = new JArray(door.Floor.X, door.Floor.Y, door.Floor.Z), ["out"] = new JArray(door.Outward.X, door.Outward.Z), ["size"] = new JArray(door.Width, door.Height) });
        })).ToString());
        foreach (var style in chosen.Where(one => one.Value != null).GroupBy(one => one.Value.Id)) Console.WriteLine($"      {style.Key}: {string.Join(", ", style.Select(one => one.Key.Split('.')[0]))}");
    }

    private void Tones()
    {
        Check("sounds are soft, short and end in silence", () => (from seed in new[] { 1, 2 } from opens in new[] { true, false } from first in new[] { true, false } from sound in new[] { Tunes.Wood(seed, opens, first), Tunes.Roller(seed, opens, first) } select sound).All(sound =>
            sound.Length < Tunes.Rate * .8 && sound.Max(Math.Abs) <= .31f && sound.Max(Math.Abs) > .2f && Math.Abs(sound[^1]) < .001f && !sound.Any(float.IsNaN)));
    }
}

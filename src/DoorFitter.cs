using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Timberborn.AssetSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintPrefabSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Timbermesh;
using Timberborn.TimbermeshDTO;
using UnityEngine;
using Numbers = System.Numerics;

namespace PackageAnimation
{
    /// <summary>Notes where each building has its entrance, and which parts its blueprint has. Only when a mod brings a door.</summary>
    public sealed class EntranceNotes : ISpecToPrefabConverter
    {
        private readonly PartBook _book;
        private readonly Dictionary<string, Note> _notes = new Dictionary<string, Note>();

        public EntranceNotes(PartBook book) => _book = book;

        public bool CanConvert(ComponentSpec spec) => _book.Doors.Length > 0;

        public void Convert(GameObject owner, ComponentSpec spec)
        {
            if (!_notes.TryGetValue(owner.name, out var note)) _notes.Add(owner.name, note = new Note());
            note.Specs.Add(spec.GetType().Name);
            if (spec is PackageAnimationPartsSpec parts) note.Parts = parts;
            if (spec is BlockObjectSpec { Entrance: { HasEntrance: true } } block)
            {
                var at = block.Entrance.Coordinates;
                // A pump reaches below its own floor: its model stands on that floor, not on its lowest block.
                note.Entrance = new Vector3(at.x + .5f, at.z - block.BaseZ, at.y + 1f);
            }
        }

        internal Note For(string building) => _notes.TryGetValue(building, out var note) && note.Entrance.HasValue ? note : null;

        internal sealed class Note
        {
            internal readonly HashSet<string> Specs = new HashSet<string>();

            internal PackageAnimationPartsSpec Parts;

            /// <summary>The middle of the front edge of the building at its entrance, on the floor.</summary>
            internal Vector3? Entrance;
        }
    }

    /// <summary>Puts a door into the dark doorway of a finished building, once for each kind of building, while the game reads its model.</summary>
    public sealed class DoorFitter : IModelPostprocessor
    {
        private const string Finished = "#Finished";

        private readonly PartBook _book;
        private readonly EntranceNotes _notes;
        private readonly IAssetLoader _assets;
        private readonly StaticMeshBuilder _meshes;

        public DoorFitter(PartBook book, EntranceNotes notes, IAssetLoader assets, StaticMeshBuilder meshes)
        {
            _book = book;
            _notes = notes;
            _assets = assets;
            _meshes = meshes;
        }

        public void Postprocess(ImportDetails details)
        {
            if (_book.Doors.Length == 0) return;
            try
            {
                Fit(details);
            }
            catch (Exception error)
            {
                // The building stays as the game made it.
                Log.Problem($"no door for {details.Root.name}: {error}");
            }
        }

        private void Fit(ImportDetails details)
        {
            var building = BuildingOf(details.Root);
            var note = building ? _notes.For(building.name) : null;
            if (note == null || _book.HasOwnDoor(building.name, note.Parts)) return;
            var nodes = details.CreatedObjectsMap.Keys.ToArray();
            var materials = new HashSet<string>(nodes.SelectMany(node => node.Meshes).Select(mesh => mesh.Material));
            var door = DoorChooser.Choose(_book.Doors, building.name, note.Specs, materials);
            if (door == null) return;
            var entrance = details.Root.InverseTransformPoint(building.TransformPoint(note.Entrance.Value));
            var found = ModelReader.FindDoorway(nodes, door.Doorway, new Numbers.Vector3(entrance.x, entrance.y, entrance.z));
            if (found is not { } doorway || !Hang(door, doorway, details.Root)) return;
            _book.Fitted[building.name] = door.Id;
        }

        /// <summary>The building this model belongs to, when the model is its finished look and not a building stage.</summary>
        private static Transform BuildingOf(Transform root)
        {
            for (var at = root; at.parent; at = at.parent)
            {
                if (at.name == Finished) return at.parent;
            }

            return null;
        }

        private bool Hang(PackageAnimationDoorSpec door, Doorway doorway, Transform root)
        {
            var file = _assets.LoadSafe<BinaryData>(door.Model);
            if (!file)
            {
                Log.Once($"{door.Id}: there is no model \"{door.Model}\"");
                return false;
            }

            Model model;
            using (var stream = new MemoryStream(file.Bytes)) model = TimbermeshReader.ReadFromStream(stream);
            foreach (var part in door.Parts.Where(part => model.Nodes.All(node => node.Name != part.Node))) Log.Once($"{door.Id}: its model has no part \"{part.Node}\"");
            var frame = new GameObject("PackageAnimation.Door").transform;
            frame.SetParent(root, false);
            frame.localPosition = new Vector3(doorway.Floor.X, doorway.Floor.Y, doorway.Floor.Z);
            frame.localRotation = Quaternion.LookRotation(new Vector3(-doorway.Outward.X, 0f, -doorway.Outward.Z), Vector3.up);
            var size = new Vector3(doorway.Width / door.Width, doorway.Height / door.Height, 1f);
            foreach (var node in model.Nodes)
            {
                if (node.VertexCount == 0) continue;
                ModelReader.Stretch(node, size.x, size.y);
                var plan = door.Parts.FirstOrDefault(part => part.Node == node.Name);
                var thing = new GameObject(_book.NameFor(plan == null ? null : _book.Plan(plan, door)));
                _meshes.BuildMesh(thing, node);
                thing.transform.SetParent(frame, false);
                thing.transform.localPosition = Vector3.Scale(node.Position.ToVector3(), size);
                thing.transform.localRotation = node.Rotation.ToQuaternion();
            }

            return true;
        }
    }

    /// <summary>Reads and changes models as plain numbers.</summary>
    internal static class ModelReader
    {
        internal static Doorway? FindDoorway(IReadOnlyList<Node> nodes, string material, Numbers.Vector3 entrance)
        {
            var corners = new List<Numbers.Vector3>();
            var pictures = new List<Numbers.Vector2>();
            foreach (var node in nodes)
            {
                if (node.Meshes.All(mesh => mesh.Material != material)) continue;
                float[] places = Values(node, "position"), uv = Values(node, "uv0");
                if (places == null || uv == null) continue;
                var place = PlaceOf(node, nodes);
                foreach (var index in node.Meshes.Where(mesh => mesh.Material == material).SelectMany(mesh => mesh.Indices))
                {
                    corners.Add(Numbers.Vector3.Transform(new Numbers.Vector3(places[3 * index], places[3 * index + 1], places[3 * index + 2]), place));
                    pictures.Add(new Numbers.Vector2(uv[2 * index], uv[2 * index + 1]));
                }
            }

            return DoorwayFinder.Find(corners, pictures, entrance);
        }

        internal static void Stretch(Node node, float x, float y)
        {
            var places = node.VertexProperties.FirstOrDefault(one => one.Name == "position")?.Data;
            if (places == null) return;
            for (var i = 0; i + 11 < places.Length; i += 12)
            {
                BitConverter.TryWriteBytes(new Span<byte>(places, i, 4), BitConverter.ToSingle(places, i) * x);
                BitConverter.TryWriteBytes(new Span<byte>(places, i + 4, 4), BitConverter.ToSingle(places, i + 4) * y);
            }
        }

        private static float[] Values(Node node, string name)
        {
            var data = node.VertexProperties.FirstOrDefault(one => one.Name == name)?.Data;
            if (data == null) return null;
            var values = new float[data.Length / 4];
            Buffer.BlockCopy(data, 0, values, 0, values.Length * 4);
            return values;
        }

        /// <summary>The parent is a number in the model's own list, so the nodes must be in the order of the file.</summary>
        private static Numbers.Matrix4x4 PlaceOf(Node node, IReadOnlyList<Node> nodes)
        {
            var place = Own(node);
            for (var steps = 0; node.Parent >= 0 && node.Parent < nodes.Count && steps < 32; steps++)
            {
                node = nodes[node.Parent];
                place *= Own(node);
            }

            return place;
        }

        private static Numbers.Matrix4x4 Own(Node node) =>
            Numbers.Matrix4x4.CreateScale(node.Scale.X, node.Scale.Y, node.Scale.Z)
            * Numbers.Matrix4x4.CreateFromQuaternion(new Numbers.Quaternion(node.Rotation.X, node.Rotation.Y, node.Rotation.Z, node.Rotation.W))
            * Numbers.Matrix4x4.CreateTranslation(node.Position.X, node.Position.Y, node.Position.Z);
    }
}

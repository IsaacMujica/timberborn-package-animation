using System.Collections.Generic;
using Timberborn.BaseComponentSystem;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.Navigation;
using Timberborn.WalkingSystem;
using UnityEngine;

namespace PackageAnimation
{
    /// <summary>
    /// Knows which beavers are on their way to or from which door. It learns that from the end and the start of a new path, so nothing is
    /// searched, and beavers never wait or change their way.
    /// </summary>
    public sealed class Doors
    {
        internal const float Near = 1f;
        private const float Left = 1.4f, Same = .9f;

        // Faster than any beaver, so that a check is never too late. In tiles for each second of game time.
        private const float Fastest = 12f;

        // The same numbers can differ in their last digit; the small step keeps them on one side of a tile's edge.
        private const float Aside = .013f, Above = .213f;

        // Doors at the end of a path, and those that a path can lead through.
        private readonly Dictionary<Vector3Int, MovingParts> _places = new Dictionary<Vector3Int, MovingParts>(), _ways = new Dictionary<Vector3Int, MovingParts>();
        private readonly StationMarks _stations = new StationMarks();
        private readonly Rounds<DoorWatcher> _rounds;
        private readonly Work _work;
        private readonly int _road;
        private bool _shown;
        private float _time, _now;

        public Doors(Work work, NavMeshGroupService groups)
        {
            _work = work;
            _road = groups.GetDefaultGroupId();
            _rounds = new Rounds<DoorWatcher>(Look, SeesDoor);
        }

        internal int Walkers => _rounds.Near + _rounds.Far;

        /// <summary>The ones that are looked at in every frame.</summary>
        internal int Close => _rounds.Near;

        /// <summary>How many new paths were looked at, and how many corners they had.</summary>
        internal long Paths { get; private set; }

        internal long Corners { get; private set; }

        internal void Add(MovingParts door)
        {
            var places = door.Through ? _ways : _places;
            foreach (var place in door.Ways) places[Tile(place)] = door;
            if (door.Through) Mark(door);
        }

        internal void Remove(MovingParts door)
        {
            if (!door.HasPassing) return;
            var places = door.Through ? _ways : _places;
            var known = false;
            foreach (var place in door.Ways)
            {
                if (!places.TryGetValue(Tile(place), out var other) || other != door) continue;
                places.Remove(Tile(place));
                known = true;
            }

            if (!known || !door.Through) return;
            _stations.Clear();
            foreach (var other in _ways.Values) Mark(other);
        }

        private void Mark(MovingParts station)
        {
            foreach (var place in station.Ways) _stations.Add(Mathf.FloorToInt(place.x + Aside), Mathf.FloorToInt(place.z + Aside));
        }

        internal void Clear()
        {
            _places.Clear();
            _ways.Clear();
            _stations.Clear();
            _rounds.Clear();
            _shown = false;
            Paths = Corners = 0;
        }

        /// <summary>A door came into view.</summary>
        internal void Show() => _shown = true;

        internal void Follow(DoorWatcher walker)
        {
            var start = Work.Now;
            walker.Passes.Clear();
            if (_places.Count + _ways.Count > 0 && Switches.Movement) FindDoors(walker);
            _rounds.Put(walker, walker.Passes.Count == 0 ? After.Done : SeesDoor(walker) ? After.Near : After.Far);
            _work.Add(Job.Paths, start);
        }

        private void FindDoors(DoorWatcher walker)
        {
            var corners = walker.Walker.PathCorners;
            var last = corners.Count - 1;
            if (last < 1) return;
            Paths++;
            Corners += last + 1;
            Note(walker, corners[0].Position, false, false);
            // Between its ends a path only leads through stations and doors in walls.
            if (_stations.Any)
            {
                for (var i = 1; i < last; i++)
                {
                    var place = corners[i].Position;
                    // Places on the map are never below zero, so cutting the fraction off is enough.
                    if (!_stations.Maybe((int)(place.x + Aside), (int)(place.z + Aside))) continue;
                    if (Crossing.UsesDoor(corners[i - 1].GroupId, corners[i].GroupId, corners[i + 1].GroupId, _road)) Note(walker, place, true, false);
                }
            }

            Note(walker, corners[last].Position, false, true);
        }

        private void Note(DoorWatcher walker, Vector3 place, bool between, bool arrives)
        {
            var tile = Tile(place);
            if (!between && _places.TryGetValue(tile, out var door) && (place - door.Inside).sqrMagnitude <= Same * Same) Note(walker, door, arrives);
            // A wall with a door can stand on the same tile, inside a building that is open.
            if (_stations.Any && _ways.TryGetValue(tile, out var way)) Note(walker, way, arrives);
        }

        private static void Note(DoorWatcher walker, MovingParts door, bool arrives)
        {
            if (!Has(walker.Passes, door)) walker.Passes.Add(new Pass { Door = door, Arrives = arrives });
        }

        internal void Watch(float now)
        {
            _time = Time.time;
            _now = now;
            _rounds.Go(_shown);
            _shown = false;
        }

        private After Look(DoorWatcher walker)
        {
            if (walker.Passes.Count > 0 && Check(walker, _time, _now) && walker.Passes.Count > 0) return SeesDoor(walker) ? After.Near : After.Far;
            walker.Passes.Clear();
            return After.Done;
        }

        private static bool SeesDoor(DoorWatcher walker)
        {
            foreach (var pass in walker.Passes)
            {
                if (pass.Door.Seen == Seen.Well) return true;
            }

            return false;
        }

        private static bool Check(DoorWatcher walker, float time, float now)
        {
            if (!walker.Alive || walker.Walker.Stopped()) return false;
            for (var i = walker.Passes.Count - 1; i >= 0; i--)
            {
                var pass = walker.Passes[i];
                if (time < pass.Next) continue;
                if (!pass.Door.OnStage || pass.Arrives && pass.Door.IsInside(walker.Enterer))
                {
                    walker.Passes.RemoveAt(i);
                    continue;
                }

                var away = Vector3.Distance(walker.Transform.position, pass.Door.Gate);
                if (away <= Near)
                {
                    pass.Was = true;
                    if (pass.Door.Seen == Seen.Well) pass.Door.Pass(now);
                }
                else if (pass.Was && away > Left)
                {
                    walker.Passes.RemoveAt(i);
                    continue;
                }

                pass.Next = time + Mathf.Max(0f, away - Near) / Fastest;
                walker.Passes[i] = pass;
            }

            return true;
        }

        private static bool Has(List<Pass> passes, MovingParts door)
        {
            foreach (var pass in passes)
            {
                if (pass.Door == door) return true;
            }

            return false;
        }

        private static Vector3Int Tile(Vector3 place) => Vector3Int.FloorToInt(place + new Vector3(Aside, Above, Aside));
    }

    internal struct Pass
    {
        internal MovingParts Door;
        internal float Next;
        internal bool Was, Arrives;
    }

    /// <summary>On every beaver and bot. It only listens for new paths, and only when the town can have a door.</summary>
    public sealed class DoorWatcher : BaseComponent, IAwakableComponent, IDeletableEntity, IWalks
    {
        private readonly Doors _doors;

        public DoorWatcher(Doors doors) => _doors = doors;

        internal readonly List<Pass> Passes = new List<Pass>(2);

        internal Walker Walker { get; private set; }

        internal Enterer Enterer { get; private set; }

        public int Spot { get; set; } = -1;

        public bool Far { get; set; }

        internal bool Alive { get; private set; } = true;

        public void Awake()
        {
            Walker = GetComponent<Walker>();
            Enterer = GetComponent<Enterer>();
            Walker.StartedNewPath += OnStartedNewPath;
        }

        public void DeleteEntity()
        {
            Alive = false;
            Walker.StartedNewPath -= OnStartedNewPath;
        }

        private void OnStartedNewPath(object sender, StartedNewPathEventArgs e) => _doors.Follow(this);
    }
}

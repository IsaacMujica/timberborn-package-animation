using System.Collections.Generic;
using Timberborn.BaseComponentSystem;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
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

        private readonly Dictionary<Vector3Int, MovingParts> _places = new Dictionary<Vector3Int, MovingParts>();
        private readonly List<DoorWatcher> _walkers = new List<DoorWatcher>();
        private int _through;

        internal int Walkers => _walkers.Count;

        internal void Add(MovingParts door)
        {
            _places[Tile(door.Inside)] = door;
            if (door.Through) _through++;
        }

        internal void Remove(MovingParts door)
        {
            if (!door.HasPassing || !_places.TryGetValue(Tile(door.Inside), out var known) || known != door) return;
            _places.Remove(Tile(door.Inside));
            if (door.Through) _through--;
        }

        internal void Clear()
        {
            _places.Clear();
            _walkers.Clear();
            _through = 0;
        }

        internal void Follow(DoorWatcher walker)
        {
            walker.Passes.Clear();
            if (_places.Count == 0 || !Switches.Movement) return;
            var corners = walker.Walker.PathCorners;
            var last = corners.Count - 1;
            if (last < 1) return;
            // Between its ends a path only leads through stations.
            for (var i = 0; i <= last; i += i == 0 && _through == 0 ? last : 1)
            {
                if (!_places.TryGetValue(Tile(corners[i].Position), out var door) || (i != 0 && i != last && !door.Through)) continue;
                if ((corners[i].Position - door.Inside).sqrMagnitude > Same * Same || Has(walker.Passes, door)) continue;
                walker.Passes.Add(new Pass { Door = door, Arrives = i == last });
            }

            if (walker.Passes.Count == 0 || walker.Watched) return;
            walker.Watched = true;
            _walkers.Add(walker);
        }

        internal void Watch(float now)
        {
            var time = Time.time;
            for (var i = _walkers.Count - 1; i >= 0; i--)
            {
                var walker = _walkers[i];
                if (walker.Passes.Count > 0 && Check(walker, time, now)) continue;
                walker.Watched = false;
                walker.Passes.Clear();
                _walkers[i] = _walkers[_walkers.Count - 1];
                _walkers.RemoveAt(_walkers.Count - 1);
            }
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

        // The same numbers can differ in their last digit; the small step keeps them on one side of a tile's edge.
        private static Vector3Int Tile(Vector3 place) => Vector3Int.FloorToInt(place + new Vector3(.013f, .213f, .013f));
    }

    internal struct Pass
    {
        internal MovingParts Door;
        internal float Next;
        internal bool Was, Arrives;
    }

    /// <summary>On every beaver and bot. It only listens for new paths, and only when the town can have a door.</summary>
    public sealed class DoorWatcher : BaseComponent, IAwakableComponent, IDeletableEntity
    {
        private readonly Doors _doors;

        public DoorWatcher(Doors doors) => _doors = doors;

        internal readonly List<Pass> Passes = new List<Pass>(2);

        internal Walker Walker { get; private set; }

        internal Enterer Enterer { get; private set; }

        internal bool Watched { get; set; }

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

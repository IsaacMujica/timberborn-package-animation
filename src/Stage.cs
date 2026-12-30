using System.Collections.Generic;
using System.Linq;
using Timberborn.CameraSystem;
using Timberborn.SingletonSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Numbers = System.Numerics;

namespace PackageAnimation
{
    /// <summary>
    /// Moves parts. In each frame it looks at an eighth of the buildings to see which are on the screen and large enough, and moves only the ones that
    /// have a reason. A town without moving parts costs nothing here.
    /// </summary>
    public sealed class Stage : IPostLoadableSingleton, IUpdatableSingleton, IUnloadableSingleton
    {
        private const int Turns = 8;

        private readonly PartBook _book;
        private readonly CameraService _camera;
        private readonly TownSigns _town;
        private readonly NonlinearAnimationManager _pace;
        private readonly Doors _doors;
        private readonly List<MovingParts> _all = new List<MovingParts>();
        private readonly List<MovingParts> _busy = new List<MovingParts>();
        private readonly HashSet<string> _plain = new HashSet<string>();
        private readonly List<MovingParts> _calmable = new List<MovingParts>();
        private readonly Budget _budget = new Budget();
        private int _turn, _serial;
        private bool _added = true, _movement = true;

        public Stage(PartBook book, CameraService camera, TownSigns town, NonlinearAnimationManager pace, Doors doors, Work work)
        {
            Work = work;
            _book = book;
            _camera = camera;
            _town = town;
            _pace = pace;
            _doors = doors;
        }

        internal Work Work { get; }

        internal IReadOnlyList<MovingParts> All => _all;

        /// <summary>The town is loaded and runs: a building that gets finished now was built just now.</summary>
        internal bool Running { get; private set; }

        internal string Report => $"{_all.Count} buildings with moving parts: {_all.Count(one => one.Seen == Seen.Well)} on the screen, "
                                  + $"{_all.Count(one => one.Seen == Seen.Beside)} beside it, {_all.Count(one => one.Seen == Seen.TooSmall)} too small to see, "
                                  + $"{_busy.Count} moving or held open, {_budget.Resting} resting, own work {_budget.Share * 100f:0.00}% of a frame, {_doors.Walkers} beavers on their way to a door, {_doors.Close} of them to one on the screen";

        /// <summary>Kinds of buildings without a moving part, so that only the first of each kind is searched.</summary>
        internal bool IsPlain(string building) => _plain.Contains(building);

        internal void NotePlain(string building) => _plain.Add(building);

        public void PostLoad()
        {
            if (_book.Doors.Length > 0) Log.Write($"{_book.Doors.Length} door styles, fitted to {_book.Fitted.Count} kinds of buildings: "
                                                  + string.Join(", ", _book.Fitted.Keys.OrderBy(name => name)));
            foreach (var placed in _book.Placed.OrderBy(one => one.Key)) Log.Write($"{placed.Key} is on {string.Join(", ", placed.Value.OrderBy(name => name))}");
        }

        internal void Add(MovingParts parts)
        {
            if (parts.OnStage) return;
            parts.OnStage = true;
            parts.Serial = _serial++;
            _all.Add(parts);
            if (parts.HasPassing) _doors.Add(parts);
        }

        internal void Remove(MovingParts parts)
        {
            if (!parts.OnStage) return;
            parts.OnStage = false;
            _all.Remove(parts);
            _doors.Remove(parts);
            if (parts.Busy) _busy.Remove(parts);
            parts.Busy = false;
        }

        internal void Wake(MovingParts parts)
        {
            if (parts.Busy || !parts.OnStage || parts.Seen != Seen.Well) return;
            parts.Busy = true;
            parts.Quiet = false;
            _busy.Add(parts);
        }

        public void UpdateSingleton()
        {
            var start = Work.Now;
            // What the load took says nothing about the first frame.
            if (!Running) Work.New(start);
            Running = true;
            if (_all.Count == 0) return;
            Frame(start);
            Work.Add(Job.Frame, start);
            Work.Frames++;
        }

        private void Frame(long start)
        {
            var now = Time.unscaledTime;
            FollowSwitches(now);
            var step = Work.Now;
            Look(now);
            Work.Add(Job.Look, step);
            if (Switches.Movement)
            {
                step = Work.Now;
                _doors.Watch(now);
                Work.Add(Job.Doors, step);
                step = Work.Now;
                Move(now);
                Work.Add(Job.Move, step);
            }

            Save(now, start);
        }

        private void Move(float now)
        {
            var clock = new Clock(now, Time.deltaTime, Time.timeScale, _pace.SpeedMultiplier, Switches.Calm);
            for (var i = _busy.Count - 1; i >= 0; i--)
            {
                var parts = _busy[i];
                if (parts.Seen == Seen.Well && parts.Move(clock)) continue;
                parts.Busy = false;
                _busy[i] = _busy[_busy.Count - 1];
                _busy.RemoveAt(_busy.Count - 1);
            }
        }

        /// <summary>Lets parts rest when the package's own work takes too long.</summary>
        private void Save(float now, long start)
        {
            _calmable.Clear();
            foreach (var parts in _busy)
            {
                if (parts.CanRest) _calmable.Add(parts);
            }

            if (!_budget.Note(now, Work.New(start), Time.unscaledDeltaTime, Switches.Calm ? _calmable.Count : 0)) return;
            var eye = _camera.Transform.position;
            foreach (var parts in _calmable) parts.Away = (parts.Middle - eye).sqrMagnitude;
            // What only decorates comes first, then the gauges, each from far to near.
            _calmable.Sort((one, other) => one.Decorates != other.Decorates ? one.Decorates ? -1 : 1 : other.Away.CompareTo(one.Away));
            for (var i = 0; i < _calmable.Count; i++) _calmable[i].Quiet = i < _budget.Resting;
        }

        private void Look(float now)
        {
            _turn = (_turn + 1) % Turns;
            if (_turn >= _all.Count) return;
            var camera = _camera.Transform;
            var shape = _camera.ProjectionMatrix;
            var eye = new Eye(Plain(camera.position), Plain(camera.forward), Plain(camera.up), shape.m00, shape.m11);
            var smallest = Switches.Smallest / 1000f;
            _town.Read();
            for (var i = _turn; i < _all.Count; i += Turns)
            {
                var parts = _all[i];
                var before = parts.Seen;
                parts.See(eye.Look(parts.Place, parts.Size, smallest, parts.Seen), now, Switches.Movement);
                if (parts.Seen != Seen.Well) continue;
                if (before != Seen.Well && parts.HasPassing) _doors.Show();
                if (Switches.Movement) parts.LookForReasons(now);
                else parts.Tell(now);
            }
        }

        private void FollowSwitches(float now)
        {
            if (_added == Switches.Added && _movement == Switches.Movement) return;
            _added = Switches.Added;
            _movement = Switches.Movement;
            foreach (var parts in _all)
            {
                parts.Redraw();
                if (_movement) continue;
                parts.Rest();
                if (parts.Seen == Seen.Well) parts.Tell(now);
            }

            if (_movement) return;
            foreach (var parts in _busy) parts.Busy = false;
            _busy.Clear();
        }

        public void Unload()
        {
            Running = false;
            _all.Clear();
            _busy.Clear();
            _calmable.Clear();
            _budget.Clear();
            _plain.Clear();
            _doors.Clear();
            Work.Clear();
            Log.Forget();
        }

        private static Numbers.Vector3 Plain(Vector3 v) => new Numbers.Vector3(v.x, v.y, v.z);
    }
}

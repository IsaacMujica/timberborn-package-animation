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
        private readonly IDayNightCycle _day;
        private readonly Doors _doors;
        private readonly List<MovingParts> _all = new List<MovingParts>();
        private readonly List<MovingParts> _busy = new List<MovingParts>();
        private readonly HashSet<string> _plain = new HashSet<string>();
        private int _turn;
        private bool _added = true, _movement = true;

        public Stage(PartBook book, CameraService camera, IDayNightCycle day, Doors doors)
        {
            _book = book;
            _camera = camera;
            _day = day;
            _doors = doors;
        }

        internal IReadOnlyList<MovingParts> All => _all;

        internal string Report => $"{_all.Count} buildings with moving parts: {_all.Count(one => one.Seen == Seen.Well)} on the screen, "
                                  + $"{_all.Count(one => one.Seen == Seen.Beside)} beside it, {_all.Count(one => one.Seen == Seen.TooSmall)} too small to see, "
                                  + $"{_busy.Count} moving or held open, {_doors.Walkers} beavers on their way to a door";

        /// <summary>Kinds of buildings without a moving part, so that only the first of each kind is searched.</summary>
        internal bool IsPlain(string building) => _plain.Contains(building);

        internal void NotePlain(string building) => _plain.Add(building);

        public void PostLoad()
        {
            if (_book.Doors.Length > 0) Log.Write($"{_book.Doors.Length} door styles, fitted to {_book.Fitted.Count} kinds of buildings: "
                                                  + string.Join(", ", _book.Fitted.Keys.OrderBy(name => name)));
        }

        internal void Add(MovingParts parts)
        {
            if (parts.OnStage) return;
            parts.OnStage = true;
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
            _busy.Add(parts);
        }

        public void UpdateSingleton()
        {
            if (_all.Count == 0) return;
            var now = Time.unscaledTime;
            FollowSwitches(now);
            Look(now);
            if (!Switches.Movement) return;
            _doors.Watch(now);
            for (var i = _busy.Count - 1; i >= 0; i--)
            {
                var parts = _busy[i];
                if (parts.Seen == Seen.Well && parts.Move(Time.deltaTime, now)) continue;
                parts.Busy = false;
                _busy[i] = _busy[_busy.Count - 1];
                _busy.RemoveAt(_busy.Count - 1);
            }
        }

        private void Look(float now)
        {
            _turn = (_turn + 1) % Turns;
            if (_turn >= _all.Count) return;
            var camera = _camera.Transform;
            var shape = _camera.ProjectionMatrix;
            var eye = new Eye(Plain(camera.position), Plain(camera.forward), Plain(camera.up), shape.m00, shape.m11);
            var smallest = Switches.Smallest / 1000f;
            var night = _day.IsNighttime;
            for (var i = _turn; i < _all.Count; i += Turns)
            {
                var parts = _all[i];
                parts.See(eye.Look(parts.Place, parts.Size, smallest, parts.Seen), now, night && Switches.Movement);
                if (parts.Seen == Seen.Well && Switches.Movement) parts.LookForReasons(now, night);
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
                if (!_movement) parts.Rest();
            }
        }

        public void Unload()
        {
            _all.Clear();
            _busy.Clear();
            _plain.Clear();
            _doors.Clear();
            Log.Forget();
        }

        private static Numbers.Vector3 Plain(Vector3 v) => new Numbers.Vector3(v.x, v.y, v.z);
    }
}

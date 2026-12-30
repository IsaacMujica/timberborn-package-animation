using System;
using System.Collections.Generic;

namespace PackageAnimation
{
    internal interface IWalks
    {
        /// <summary>Its place in the list, or -1.</summary>
        int Spot { get; set; }

        bool Far { get; set; }
    }

    internal enum After
    {
        Done,
        Near,
        Far
    }

    /// <summary>
    /// Looks at everyone near in each frame and at an eighth of those far away, whose doors nobody can see. Plain, so it also runs outside the game.
    /// </summary>
    internal sealed class Rounds<T> where T : class, IWalks
    {
        internal const int Turns = 8;

        private readonly List<T> _near = new List<T>(), _far = new List<T>();
        private readonly Func<T, After> _look;
        private readonly Func<T, bool> _seen;
        private int _turn;

        internal Rounds(Func<T, After> look, Func<T, bool> seen)
        {
            _look = look;
            _seen = seen;
        }

        internal int Near => _near.Count;

        internal int Far => _far.Count;

        internal void Put(T one, After where)
        {
            if (one.Spot >= 0)
            {
                if (where != After.Done && one.Far == (where == After.Far)) return;
                var from = one.Far ? _far : _near;
                var last = from[from.Count - 1];
                from[one.Spot] = last;
                last.Spot = one.Spot;
                from.RemoveAt(from.Count - 1);
                one.Spot = -1;
            }

            if (where == After.Done) return;
            one.Far = where == After.Far;
            var to = one.Far ? _far : _near;
            one.Spot = to.Count;
            to.Add(one);
        }

        /// <summary>One frame. Shown: a door came into view, so nobody on the way to it may wait for a turn.</summary>
        internal void Go(bool shown)
        {
            if (shown)
            {
                for (var i = _far.Count - 1; i >= 0; i--)
                {
                    if (_seen(_far[i])) Put(_far[i], After.Near);
                }
            }

            _turn = (_turn + 1) % Turns;
            for (var i = _turn; i < _far.Count; i += Turns) Put(_far[i], _look(_far[i]));
            for (var i = _near.Count - 1; i >= 0; i--) Put(_near[i], _look(_near[i]));
        }

        internal void Clear()
        {
            foreach (var one in _near) one.Spot = -1;
            foreach (var one in _far) one.Spot = -1;
            _near.Clear();
            _far.Clear();
        }
    }

    /// <summary>
    /// Says fast that no station is on a tile, which is so for nearly every corner of a path. Every 64th tile shares a mark, so a yes must be looked up.
    /// </summary>
    internal sealed class StationMarks
    {
        private readonly ulong[] _marks = new ulong[64];

        internal bool Any { get; private set; }

        internal bool Maybe(int x, int z) => (_marks[x & 63] & 1UL << (z & 63)) != 0;

        internal void Add(int x, int z)
        {
            _marks[x & 63] |= 1UL << (z & 63);
            Any = true;
        }

        internal void Clear()
        {
            Array.Clear(_marks, 0, _marks.Length);
            Any = false;
        }
    }

    internal static class Crossing
    {
        /// <summary>
        /// Who changes between the road and a tube or a cable goes through the station's door. Who stays in the tube only passes behind it. The game
        /// notes the kind of way at one end of each step, so the kind changes either before this corner or after it.
        /// </summary>
        internal static bool UsesDoor(int before, int here, int after, int road) => before != here || here != after || here == road;
    }
}

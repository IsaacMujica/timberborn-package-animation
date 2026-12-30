using System;

namespace PackageAnimation
{
    /// <summary>Which clock a part follows when the player speeds the game up.</summary>
    internal enum Pace
    {
        /// <summary>As fast as the game, because a beaver does it or waits for it. At high speed a part that moves once jumps to its end.</summary>
        Game,

        /// <summary>The slower clock that the game uses for its own workshops.</summary>
        Calm,

        /// <summary>Always as at normal speed.</summary>
        Normal
    }

    /// <summary>The time that went by in this frame, on each clock. Plain numbers only.</summary>
    internal readonly struct Clock
    {
        // Above this the game shows more than an eye can follow. The sounds stop there too.
        internal const float FastestGame = 3.5f;

        internal readonly float Now;
        internal readonly bool Fast;
        private readonly float _game, _calm, _normal;

        /// <summary>Without the calm rule everything follows the game.</summary>
        internal Clock(float now, float seconds, float speed, float calmer, bool rule)
        {
            Now = now;
            _game = seconds;
            _calm = rule ? seconds * calmer : seconds;
            _normal = !rule ? seconds : speed > 0f ? seconds / speed : 0f;
            Fast = rule && speed > FastestGame;
        }

        internal float Seconds(Pace pace) => pace == Pace.Game ? _game : pace == Pace.Calm ? _calm : _normal;
    }

    /// <summary>
    /// Keeps the package's own work small. When it takes too much of a frame, parts that only decorate stand still, the farthest first, then gauges.
    /// Parts that a beaver uses always move.
    /// </summary>
    internal sealed class Budget
    {
        private const float Most = .02f, Enough = .01f, Every = .5f;

        private float _share, _next;

        /// <summary>How many parts of the list, farthest first, stand still.</summary>
        internal int Resting { get; private set; }

        internal float Share => _share;

        /// <summary>True when the number changed or the list should be looked at again.</summary>
        internal bool Note(float now, float work, float frame, int could)
        {
            if (frame <= 0f) return false;
            _share += (Math.Min(work / frame, 1f) - _share) * .05f;
            if (now < _next) return false;
            _next = now + Every;
            var before = Resting;
            if (_share > Most) Resting += Math.Max(1, could / 8);
            else if (_share < Enough && Resting > 0) Resting--;
            Resting = Math.Clamp(Resting, 0, could);
            return Resting > 0 || before > 0;
        }

        internal void Clear()
        {
            Resting = 0;
            _share = _next = 0f;
        }
    }
}

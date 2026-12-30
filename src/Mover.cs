using System;

namespace PackageAnimation
{
    /// <summary>Where a part is between its two ends: 0 is how the model was drawn, 1 is fully moved. Plain numbers only.</summary>
    internal struct Mover
    {
        private float _until;

        internal float At { get; private set; }

        /// <summary>Where it is going.</summary>
        internal float Goal { get; private set; }

        internal bool Wanted => Goal > 0f;

        internal bool Resting => At == Goal;

        /// <summary>How far along it looks: slow at both ends.</summary>
        internal float Eased => At * At * (3f - 2f * At);

        /// <summary>The reason is there at this moment. Real time, so that a fast game doesn't make doors flutter.</summary>
        internal void Ask(float now, float waits)
        {
            Goal = 1f;
            _until = Math.Max(_until, now + waits);
        }

        /// <summary>Ends the wish once nobody has asked for it for as long as it waits.</summary>
        internal void Forget(float now)
        {
            if (Wanted && now >= _until) Goal = 0f;
        }

        /// <summary>Goes to a level and stays there. In steps of a hundredth, so that a tank that fills drop by drop doesn't keep it awake.</summary>
        internal void Follow(float level) => Goal = float.IsNaN(level) ? 0f : (float)Math.Round(Math.Clamp(level, 0f, 1f), 2);

        internal void Step(float seconds, float opens, float closes)
        {
            var whole = Goal >= At ? opens : closes;
            var step = whole <= 0f ? 1f : seconds / whole;
            At = Goal >= At ? Math.Min(Goal, At + step) : Math.Max(Goal, At - step);
        }

        internal void Snap() => At = Goal;

        internal void Reset() => At = Goal = _until = 0f;
    }
}

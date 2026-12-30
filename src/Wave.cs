using System;

namespace PackageAnimation
{
    internal enum Repeat
    {
        /// <summary>Moves once and stays there.</summary>
        No,

        /// <summary>There and back, over and over.</summary>
        Swing,

        /// <summary>Always the same way, as a wheel. The end must look like the start: a turn of 360 degrees.</summary>
        Round
    }

    /// <summary>A movement that repeats: which part of it has gone by, 0 to 1. Plain numbers only.</summary>
    internal struct Wave
    {
        internal float Phase { get; private set; }

        /// <summary>Between the two ends of a swing: 0 at the start, 1 half way, and 0 again.</summary>
        internal float Swung => .5f - .5f * (float)Math.Cos(2d * Math.PI * Phase);

        internal void Step(float seconds, float every) => Phase = (Phase + Math.Max(0f, seconds) / every) % 1f;

        /// <summary>Goes on to the end of this round and stops there. True while it still moves.</summary>
        internal bool Finish(float seconds, float every)
        {
            if (Phase == 0f) return false;
            var next = Phase + Math.Max(0f, seconds) / every;
            Phase = next >= 1f ? 0f : next;
            return Phase > 0f;
        }

        internal void Start(float phase) => Phase = phase % 1f;
    }
}

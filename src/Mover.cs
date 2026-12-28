using System;

namespace PackageAnimation
{
    /// <summary>Where a part is between its two ends: 0 is how the model was drawn, 1 is fully moved. Plain numbers only.</summary>
    internal struct Mover
    {
        private float _until;

        internal float At { get; private set; }

        internal bool Wanted { get; private set; }

        internal bool Resting => At == (Wanted ? 1f : 0f);

        /// <summary>How far along it looks: slow at both ends.</summary>
        internal float Eased => At * At * (3f - 2f * At);

        /// <summary>The reason is there at this moment. Real time, so that a fast game doesn't make doors flutter.</summary>
        internal void Ask(float now, float waits)
        {
            Wanted = true;
            _until = Math.Max(_until, now + waits);
        }

        /// <summary>Ends the wish once nobody has asked for it for as long as it waits.</summary>
        internal void Forget(float now)
        {
            if (Wanted && now >= _until) Wanted = false;
        }

        internal void Step(float seconds, float opens, float closes)
        {
            var whole = Wanted ? opens : closes;
            var step = whole <= 0f ? 1f : seconds / whole;
            At = Wanted ? Math.Min(1f, At + step) : Math.Max(0f, At - step);
        }

        internal void Snap() => At = Wanted ? 1f : 0f;

        internal void Reset()
        {
            Wanted = false;
            At = _until = 0f;
        }
    }
}

using System;

namespace PackageAnimation
{
    /// <summary>The player's switches. Without Mod Settings everything is on.</summary>
    internal static class Switches
    {
        internal const int UsualSmallest = 10;

        /// <summary>Parts that a mod adds to other buildings, such as doors.</summary>
        internal static bool Added = true;

        internal static bool Movement = true;

        internal static bool Sounds = true;

        /// <summary>At high game speed only what beavers use goes faster. Off: everything does.</summary>
        internal static bool Calm = true;

        /// <summary>In thousandths of the screen's height. A part that looks smaller than this stands still, and an added part is not drawn.</summary>
        internal static int Smallest = UsualSmallest;
    }
}

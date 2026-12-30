using System.Diagnostics;

namespace PackageAnimation
{
    /// <summary>What the package spends its time on.</summary>
    internal enum Job
    {
        /// <summary>Everything it does once in a frame. The next three are parts of it.</summary>
        Frame,

        /// <summary>Which buildings are on the screen, and what the game says about them.</summary>
        Look,

        /// <summary>Which beavers are at a door.</summary>
        Doors,

        /// <summary>How far each part is by now.</summary>
        Move,

        /// <summary>Handing new places to the engine and switching parts on or off. A part of whatever job was busy then.</summary>
        Show,

        /// <summary>The look at a beaver's new path. It happens in the game's tick, not in the frame's work.</summary>
        Paths,

        /// <summary>A building is made, finished, taken away or drawn anew by the game.</summary>
        Build
    }

    /// <summary>Times all of the package's own work. What the engine needs to draw the parts is not in it: only the whole frame shows that.</summary>
    public sealed class Work
    {
        private readonly long[] _spent = new long[7];
        private long _told;

        internal long Frames { get; set; }

        internal static long Now => Stopwatch.GetTimestamp();

        /// <summary>Since the town was loaded, in milliseconds.</summary>
        internal double this[Job job] => _spent[(int)job] * 1000d / Stopwatch.Frequency;

        internal double All => this[Job.Frame] + this[Job.Paths] + this[Job.Build];

        internal void Add(Job job, long start) => _spent[(int)job] += Stopwatch.GetTimestamp() - start;

        /// <summary>The seconds since the last call, of the frame and of the ticks before it.</summary>
        internal float New(long start)
        {
            var all = _spent[(int)Job.Frame] + Stopwatch.GetTimestamp() - start + _spent[(int)Job.Paths] + _spent[(int)Job.Build];
            var fresh = all - _told;
            _told = all;
            return (float)((double)fresh / Stopwatch.Frequency);
        }

        internal void Clear()
        {
            System.Array.Clear(_spent, 0, _spent.Length);
            _told = Frames = 0;
        }
    }
}

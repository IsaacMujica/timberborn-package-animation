using System;
using System.Numerics;

namespace PackageAnimation
{
    internal enum Seen
    {
        /// <summary>On the screen and large enough: it moves.</summary>
        Well,

        /// <summary>Beside or behind the screen: it stands still, and is where it belongs when it comes back.</summary>
        Beside,

        /// <summary>Too small on the screen: it stands still, and a part that a mod added is not drawn.</summary>
        TooSmall
    }

    /// <summary>What the camera sees. One rule for every moving part of every mod, whatever it is. Plain numbers only.</summary>
    internal readonly struct Eye
    {
        // A part on the line would go on and off with each small move of the camera.
        private const float Slack = 1.1f;

        private readonly Vector3 _place, _forward, _right, _up;
        private readonly float _wide, _tall;

        /// <summary>Wide and tall are the first two numbers on the diagonal of the camera's projection.</summary>
        internal Eye(Vector3 place, Vector3 forward, Vector3 up, float wide, float tall)
        {
            _place = place;
            _forward = forward;
            _up = up;
            _right = Vector3.Cross(up, forward);
            _wide = wide;
            _tall = tall;
        }

        /// <summary>The part of the screen's height that something of this size takes.</summary>
        internal float Share(Vector3 thing, float size)
        {
            var away = Vector3.Distance(thing, _place);
            return away <= size ? 1f : size * _tall / (2f * away);
        }

        internal Seen Look(Vector3 thing, float size, float smallest, Seen before)
        {
            var line = before == Seen.TooSmall ? smallest * Slack : smallest;
            if (Share(thing, size) < line) return Seen.TooSmall;
            var way = thing - _place;
            var depth = Vector3.Dot(way, _forward);
            // Twice its size as a margin, so that a part at the edge is already in place.
            var margin = 2f * size;
            if (depth < -margin) return Seen.Beside;
            depth = Math.Max(depth, 0f) + margin;
            return Math.Abs(Vector3.Dot(way, _right)) * _wide > depth + margin * _wide || Math.Abs(Vector3.Dot(way, _up)) * _tall > depth + margin * _tall
                ? Seen.Beside
                : Seen.Well;
        }
    }
}

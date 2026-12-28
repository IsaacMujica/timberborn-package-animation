using System;
using System.Collections.Generic;
using System.Numerics;

namespace PackageAnimation
{
    /// <summary>A dark doorway in a wall. Floor is the middle of its lower edge, Outward looks away from the building.</summary>
    internal readonly struct Doorway
    {
        internal readonly Vector3 Floor, Outward;
        internal readonly float Width, Height;

        internal Doorway(Vector3 floor, Vector3 outward, float width, float height)
        {
            Floor = floor;
            Outward = outward;
            Width = width;
            Height = height;
        }
    }

    /// <summary>
    /// Finds the doorway in a model. The game paints it with the lower left quarter of the window picture, flat in the wall, at the place where beavers
    /// go in. Plain numbers only, so it also runs outside the game.
    /// </summary>
    internal static class DoorwayFinder
    {
        // Sizes in tiles. Dark panels that are no door (hatches, machine openings) are smaller, larger, higher up or beside the entrance.
        private const float Smallest = .35f, Widest = 1f, Lowest = .5f, Tallest = 1f;
        private const float Aside = .2f, AboveFloor = .3f, BesideIfTurned = .35f;
        private const float Straight = -.8f, Turned = -.6f;

        /// <summary>
        /// Corners three by three: each group of three is a triangle in the doorway's material. Entrance is the middle of the building's front
        /// edge at its entrance, on the floor. X goes right, Y up, and the front of a building looks to -Z.
        /// </summary>
        internal static Doorway? Find(IReadOnlyList<Vector3> corners, IReadOnlyList<Vector2> pictures, Vector3 entrance)
        {
            Doorway? best = null;
            var bestOff = float.MaxValue;
            foreach (var panel in Panels(corners, pictures))
            {
                var found = Measure(corners, panel);
                if (found is not { } door || !Fits(door, entrance)) continue;
                var off = Math.Abs(door.Floor.X - entrance.X) + Math.Abs(door.Floor.Y - entrance.Y);
                if (off >= bestOff) continue;
                bestOff = off;
                best = door;
            }

            return best;
        }

        private static bool Fits(Doorway door, Vector3 entrance)
        {
            if (door.Width < Smallest || door.Width > Widest || door.Height < Lowest || door.Height > Tallest) return false;
            if (Math.Abs(door.Floor.Y - entrance.Y) > AboveFloor) return false;
            var aside = Math.Abs(door.Floor.X - entrance.X);
            return door.Outward.Z < Straight ? aside < Aside : door.Outward.Z < Turned && aside < BesideIfTurned;
        }

        private static Doorway? Measure(IReadOnlyList<Vector3> corners, List<int> triangles)
        {
            var normal = Vector3.Zero;
            foreach (var t in triangles) normal += Vector3.Cross(corners[t + 1] - corners[t], corners[t + 2] - corners[t]);
            // A doorway stands upright, and lies in one plane.
            var flat = new Vector3(normal.X, 0, normal.Z);
            if (normal.LengthSquared() < 1e-9f || flat.Length() < .9f * normal.Length()) return null;
            var outward = Vector3.Normalize(flat);
            var right = new Vector3(-outward.Z, 0, outward.X);
            float left = float.MaxValue, end = float.MinValue, low = float.MaxValue, high = float.MinValue, near = float.MinValue, far = float.MaxValue;
            foreach (var t in triangles)
            {
                for (var k = 0; k < 3; k++)
                {
                    var p = corners[t + k];
                    float across = Vector3.Dot(p, right), depth = Vector3.Dot(p, outward);
                    left = Math.Min(left, across);
                    end = Math.Max(end, across);
                    low = Math.Min(low, p.Y);
                    high = Math.Max(high, p.Y);
                    near = Math.Max(near, depth);
                    far = Math.Min(far, depth);
                }
            }

            if (near - far > .15f) return null;
            var floor = right * ((left + end) / 2) + outward * near;
            return new Doorway(new Vector3(floor.X, low, floor.Z), outward, end - left, high - low);
        }

        /// <summary>The triangles with the dark part of the picture, put together where they touch.</summary>
        private static IEnumerable<List<int>> Panels(IReadOnlyList<Vector3> corners, IReadOnlyList<Vector2> pictures)
        {
            var dark = new List<int>();
            for (var t = 0; t + 2 < corners.Count; t += 3)
            {
                var middle = (pictures[t] + pictures[t + 1] + pictures[t + 2]) / 3;
                if (middle.X >= 0 && middle.X < .5f && middle.Y >= 0 && middle.Y < .5f) dark.Add(t);
            }

            var group = new int[dark.Count];
            for (var i = 0; i < group.Length; i++) group[i] = i;
            int Root(int i)
            {
                while (group[i] != i) i = group[i] = group[group[i]];
                return i;
            }

            var seen = new Dictionary<(int, int, int), int>();
            for (var i = 0; i < dark.Count; i++)
            {
                for (var k = 0; k < 3; k++)
                {
                    var p = corners[dark[i] + k];
                    var key = ((int)Math.Round(p.X * 500), (int)Math.Round(p.Y * 500), (int)Math.Round(p.Z * 500));
                    if (seen.TryGetValue(key, out var other)) group[Root(i)] = Root(other);
                    else seen.Add(key, i);
                }
            }

            var panels = new Dictionary<int, List<int>>();
            for (var i = 0; i < dark.Count; i++)
            {
                if (!panels.TryGetValue(Root(i), out var panel)) panels.Add(Root(i), panel = new List<int>());
                panel.Add(dark[i]);
            }

            return panels.Values;
        }
    }
}

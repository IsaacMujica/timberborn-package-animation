using System;

namespace PackageAnimation
{
    /// <summary>Soft door sounds, made from numbers, because a mod can't bring sound files.</summary>
    internal static class Tunes
    {
        internal const int Rate = 44100;

        // How a wooden leaf rings: tone, width against tone, share. A hinge pushes these, and so does the knock against the frame.
        private static readonly double[] WoodTones = { 125, 250, 395, 560, 790, 1240, 1900, 2750 };
        private static readonly double[] WoodWidths = { 1, .5, .5, .33, .3, .22, .18, .16 };

        // How a thin steel slat rings: tones that are no multiples of each other, which is what makes a sound metallic.
        private static readonly double[] SteelTones = { 1, 1.59, 2.41, 3.38, 4.72, 6.1 };

        /// <summary>
        /// A leaf on dry hinges. A hinge sticks and slips many times a second: each slip is a small push on the wood, and their number is the pitch of the
        /// creak. It climbs while the leaf gains speed and falls when it comes to rest. Shutting is a knock against the frame and a short last creak.
        /// A dry hinge crackles, low and uneven; the other one sings, higher and even.
        /// </summary>
        internal static float[] Wood(int seed, bool opens, bool dry)
        {
            double pitch = dry ? .62 : 1.25, song = dry ? .15 : .8;
            var random = new Random(seed);
            var sound = new double[(int)(Rate * (opens ? .72 : .42))];
            var from = opens ? .03 : .07;
            var length = opens ? .56 : .2;
            var slow = pitch * (opens ? 105 : 150) * (.92 + .16 * random.NextDouble());
            var fast = pitch * (opens ? 300 : 95) * (.92 + .16 * random.NextDouble());
            double phase = 0, next = 1, drift = 0;
            for (var i = (int)(from * Rate); i < (from + length) * Rate && i < sound.Length; i++)
            {
                var way = (i / (double)Rate - from) / length;
                var bend = opens ? Math.Pow(Math.Sin(Math.PI * Math.Min(1, way * .82 + .06)), 1.4) : way;
                drift += (random.NextDouble() * 2 - 1 - drift) * .002;
                phase += (slow + (fast - slow) * bend) * (1 + 3 * drift) / Rate;
                if (phase < next) continue;
                next = phase + 1 + (random.NextDouble() - .5) * (1 - song) * .7;
                var force = Math.Pow(Math.Sin(Math.PI * Math.Min(1, way + .02)), .7) * (.65 + .35 * random.NextDouble()) * (opens ? 1 : .28);
                for (var k = 0; k < 14 && i + k < sound.Length; k++) sound[i + k] += force * (1 - k / 14.0) * (k < 7 ? 1 : -.8);
            }

            // The latch before it opens, or the frame when it shuts.
            for (var i = 0; i < Rate * .012; i++) sound[i] += (random.NextDouble() * 2 - 1) * Math.Exp(-i / (Rate * (opens ? .0015 : .004))) * (opens ? .5 : 1.6);
            var rung = Ring(sound, WoodTones, WoodWidths);
            if (!opens)
            {
                var low = 92 + random.Next(16);
                for (var i = 0; i < rung.Length; i++)
                {
                    var t = i / (double)Rate;
                    rung[i] += Math.Sin(2 * Math.PI * low * t * (1 + .25 * Math.Exp(-t * 60))) * Math.Exp(-t * 26) * .9;
                }
            }

            return Finish(rung, .30f);
        }

        /// <summary>A roller of steel slats: each one rings for a moment as it passes the edge of the drum, and the last one hits the stop. Light steel or heavy steel.</summary>
        internal static float[] Roller(int seed, bool opens, bool light)
        {
            double deep = light ? 1 : 1.45, ringing = light ? .8 : 1.6;
            var random = new Random(seed);
            var sound = new double[(int)(Rate * (.42 + .22 * ringing))];
            var ticks = 9 + random.Next(2);
            for (var k = 0; k <= ticks; k++)
            {
                var last = k == ticks;
                var at = (int)(Rate * .3 * Math.Pow((double)k / ticks, opens ? 1.15 : .9));
                var tone = (last ? 430 : 980 + random.Next(260)) / deep;
                var loud = last ? 1 : .34 + .12 * random.NextDouble();
                for (var m = 0; m < SteelTones.Length; m++)
                {
                    var pitch = tone * SteelTones[m] * (.985 + .03 * random.NextDouble());
                    if (pitch > 9000) continue;
                    var share = loud / (1 + .55 * m) * (.7 + .6 * random.NextDouble());
                    var fade = (last ? 17 : 34) / ringing * (1 + .45 * m);
                    // A fading tone, step by step from the two values before it: no sine for each number, so loading a town doesn't wait for it.
                    double turn = 2 * Math.PI * pitch / Rate, keep = Math.Exp(-fade / Rate), twice = 2 * keep * Math.Cos(turn), now = 0, before = -share * Math.Sin(turn) / keep;
                    for (var i = 0; at + i < sound.Length && i < 7 * Rate / fade; i++)
                    {
                        sound[at + i] += now;
                        var then = twice * now - keep * keep * before;
                        before = now;
                        now = then;
                    }
                }

                // The hit itself: a very short scrape, and some weight under the last one.
                for (var i = 0; i < Rate / 60 && at + i < sound.Length; i++)
                {
                    var t = i / (double)Rate;
                    sound[at + i] += (random.NextDouble() * 2 - 1) * Math.Exp(-t * 700) * loud * .8;
                }

                if (!last) continue;
                for (var i = 0; at + i < sound.Length; i++) sound[at + i] += Math.Sin(2 * Math.PI * 130 * i / Rate) * Math.Exp(-i / (double)Rate * 40) * .7;
            }

            return Finish(sound, .24f);
        }

        // Sends a sound through a row of narrow filters (one resonance each) and adds them up.
        private static double[] Ring(double[] sound, double[] tones, double[] widths)
        {
            var all = new double[sound.Length];
            for (var m = 0; m < tones.Length; m++)
            {
                double turn = 2 * Math.PI * tones[m] / Rate, wide = Math.Sin(turn) * widths[m] / 2, b = 1 / (1 + wide);
                double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                for (var i = 0; i < sound.Length; i++)
                {
                    var y = b * (wide * (sound[i] - x2) + 2 * Math.Cos(turn) * y1 - (1 - wide) * y2);
                    x2 = x1;
                    x1 = sound[i];
                    y2 = y1;
                    y1 = y;
                    all[i] += y;
                }
            }

            return all;
        }

        private static float[] Finish(double[] sound, float loudest)
        {
            var top = 1e-9;
            foreach (var one in sound) top = Math.Max(top, Math.Abs(one));
            var end = Rate / 40;
            var done = new float[sound.Length];
            for (var i = 0; i < sound.Length; i++) done[i] = (float)(sound[i] * loudest / top * Math.Min(1, Math.Min((i + 1) / 40.0, (sound.Length - 1 - i) / (double)end)));
            return done;
        }
    }
}

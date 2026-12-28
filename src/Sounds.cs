using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.SingletonSystem;
using Timberborn.SoundSystem;
using UnityEngine;

namespace PackageAnimation
{
    /// <summary>Plays the sounds of parts that are close by. The package brings four; a mod can name any other sound of the game.</summary>
    public sealed class Sounds : IUnloadableSingleton
    {
        // The game picks the volume slider from the first word. It plays one of the clips that begin with the name and _, by chance: two kinds of each, in two variants.
        internal const string WoodOpen = "Environment.PackageAnimation.WoodOpen", WoodClose = "Environment.PackageAnimation.WoodClose";
        internal const string RollerOpen = "Environment.PackageAnimation.RollerOpen", RollerClose = "Environment.PackageAnimation.RollerClose";
        private const float Hearing = 10f, Pause = .12f, FastestGame = 3.5f;
        private const int Variants = 2, Priority = 200;

        private readonly AudioClipService _clips;
        private readonly ISoundSystem _sounds;
        private readonly List<AudioClip> _made = new List<AudioClip>();
        private readonly Dictionary<string, bool> _known = new Dictionary<string, bool>();
        private float _next;

        public Sounds(AudioClipService clips, ISoundSystem sounds)
        {
            _clips = clips;
            _sounds = sounds;
            try
            {
                foreach (var first in new[] { true, false })
                {
                    string wood = first ? "Dry" : "Singing", steel = first ? "Light" : "Heavy";
                    Make(WoodOpen, wood, seed => Tunes.Wood(seed, true, first));
                    Make(WoodClose, wood, seed => Tunes.Wood(seed, false, first));
                    Make(RollerOpen, steel, seed => Tunes.Roller(seed, true, first));
                    Make(RollerClose, steel, seed => Tunes.Roller(seed, false, first));
                }
            }
            catch (Exception error)
            {
                Log.Problem("no door sounds: " + error);
            }
        }

        private void Make(string name, string kind, Func<int, float[]> tune)
        {
            for (var i = 1; i <= Variants; i++)
            {
                var numbers = tune(i);
                var clip = AudioClip.Create($"{name}_{kind}{i}", numbers.Length, 1, Tunes.Rate, false);
                clip.SetData(numbers, 0);
                _made.Add(clip);
                _clips.AddAudioClip(clip.name, clip);
            }
        }

        internal void Play(MovingParts parts, string sound)
        {
            if (string.IsNullOrEmpty(sound) || !Switches.Sounds || Time.timeScale > FastestGame || Time.unscaledTime < _next) return;
            if ((_sounds.ListenerPosition - parts.Middle).sqrMagnitude > Hearing * Hearing || !Known(sound)) return;
            _next = Time.unscaledTime + Pause;
            try
            {
                _sounds.PlaySound3D(parts.GameObject, sound, Priority);
            }
            catch (Exception error)
            {
                Log.Once($"the sound {sound} doesn't play: {error}");
            }
        }

        // The game stops with an error at a sound it doesn't have.
        private bool Known(string sound)
        {
            if (_known.TryGetValue(sound, out var known)) return known;
            known = _clips.GetAudioClipNames(sound).Any();
            _known.Add(sound, known);
            if (!known) Log.Problem($"there is no sound \"{sound}\", so that part is silent");
            return known;
        }

        public void Unload()
        {
            foreach (var clip in _made)
            {
                _clips.RemoveAudioClip(clip.name);
                UnityEngine.Object.Destroy(clip);
            }

            _made.Clear();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockObjectModelSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.CharacterModelSystem;
using Timberborn.Coordinates;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using UnityEngine;
using UnityEngine.Rendering;
using Numbers = System.Numerics;

namespace PackageAnimation
{
    /// <summary>The moving parts of one building. It has no Update of its own: the Stage moves only the buildings that need it.</summary>
    public sealed class MovingParts : BaseComponent, IAwakableComponent, IFinishedStateListener, IDeletableEntity
    {
        // A beaver that sits this close to the door holds it open.
        private const float Seat = 1.3f;

        private readonly PartBook _book;
        private readonly Stage _stage;
        private readonly Sounds _sounds;
        private readonly TownSigns _town;
        private readonly List<Motion> _motions = new List<Motion>();
        private readonly List<Renderer> _added = new List<Renderer>();
        private BlockObjectModelController _models;
        private Enterable _enterable;
        private BuildingSigns _signs;
        private bool _hiddenByGame, _drawn = true;

        public MovingParts(PartBook book, Stage stage, Sounds sounds, TownSigns town)
        {
            _book = book;
            _stage = stage;
            _sounds = sounds;
            _town = town;
        }

        internal Seen Seen { get; private set; } = Seen.Beside;

        internal bool OnStage { get; set; }

        internal bool Busy { get; set; }

        /// <summary>Tells half of the buildings from the other half.</summary>
        internal int Serial { get; set; }

        internal float Away { get; set; }

        /// <summary>Its decorations and gauges stand still for a while, because the frame has no time left.</summary>
        internal bool Quiet { get; set; }

        /// <summary>Has something that moves only to look nice.</summary>
        internal bool Decorates { get; private set; }

        internal bool CanRest { get; private set; }

        internal Vector3 Middle { get; private set; }

        /// <summary>The middle of the parts that move for someone who passes.</summary>
        internal Vector3 Gate { get; private set; }

        internal Vector3 Inside { get; private set; }

        internal float Size { get; private set; }

        internal bool HasPassing { get; private set; }

        /// <summary>Stations and doors in a wall: beavers walk through them on their way and never stop inside.</summary>
        internal bool Through => !_enterable;

        /// <summary>The tiles that tell of a way through the door: where its beavers end up, and for a station also the tile behind its doorstep.</summary>
        internal Vector3[] Ways { get; private set; } = Array.Empty<Vector3>();

        internal Numbers.Vector3 Place { get; private set; }

        internal int Parts => _motions.Sum(motion => motion.Parts.Count);

        internal IEnumerable<string> States => _motions.Select(motion => $"{motion.Plan.When} {motion.Mover.At:0.00}{(motion.Mover.Wanted ? " wanted" : "")}");

        public void Awake()
        {
            var start = Work.Now;
            Prepare();
            _stage.Work.Add(Job.Build, start);
        }

        private void Prepare()
        {
            var name = Name.Replace("(Clone)", "");
            if (_stage.IsPlain(name)) return;
            var plans = _book.PlansFor(name, GetComponent<PackageAnimationPartsSpec>());
            if (plans.Count > 0 || _book.ChangesModels) Collect(plans);
            if (_motions.Count == 0 && _added.Count == 0)
            {
                _stage.NotePlain(name);
                return;
            }

            _models = GetComponent<BlockObjectModelController>();
            _signs = new BuildingSigns(this, _town);
            _enterable = _signs.Enterable;
            if (_models && _added.Count > 0) _models.ModelsUpdated += OnModelsUpdated;
        }

        private void Collect(Dictionary<string, PartPlan> plans)
        {
            var left = new HashSet<string>(plans.Keys);
            foreach (var part in Transform.GetComponentsInChildren<Transform>(true))
            {
                var added = _book.IsAdded(part.name, out var plan);
                if (added && part.TryGetComponent<Renderer>(out var renderer)) _added.Add(renderer);
                if (!added && plans.TryGetValue(part.name, out plan)) left.Remove(part.name);
                if (plan == null) continue;
                var motion = _motions.FirstOrDefault(one => one.Plan.SameTime(plan));
                if (motion == null) _motions.Add(motion = new Motion(plan));
                motion.Parts.Add(new Part(part, plan));
                HasPassing |= plan.When == Reason.Passing;
                Decorates |= plan.OnlyDecorates;
                CanRest |= plan.OnlyDecorates || plan.ShowsValue;
            }

            foreach (var node in left) Log.Once($"{Name}: its model has no part \"{node}\"");
        }

        public void OnEnterFinishedState()
        {
            if (_motions.Count == 0 && _added.Count == 0) return;
            var start = Work.Now;
            Measure();
            if (_stage.Running) _signs.FinishedAt = Time.unscaledTime;
            _stage.Add(this);
            _stage.Work.Add(Job.Build, start);
        }

        public void OnExitFinishedState() => Leave();

        private void Leave()
        {
            var start = Work.Now;
            _stage.Remove(this);
            _stage.Work.Add(Job.Build, start);
        }

        public void DeleteEntity()
        {
            Leave();
            if (_models) _models.ModelsUpdated -= OnModelsUpdated;
        }

        private void Measure()
        {
            var box = Around(_motions.SelectMany(motion => motion.Parts).Select(part => part.Renderer).Concat(_added));
            Middle = box.center;
            Size = Mathf.Max(box.size.x, box.size.y, box.size.z);
            Gate = Around(_motions.Where(motion => motion.Plan.When == Reason.Passing).SelectMany(motion => motion.Parts).Select(part => part.Renderer)).center;
            Place = new Numbers.Vector3(Middle.x, Middle.y, Middle.z);
            var access = GetComponent<BuildingAccessible>();
            // Without an entrance and an inside it is something that beavers walk through, such as a door in a wall.
            var open = !access && Through;
            HasPassing &= access || open;
            if (!HasPassing) return;
            if (open)
            {
                MeasureWay();
                return;
            }

            Inside = access.CalculateAccessFromLocalAccess();
            // The middle of a tubeway station lies on the edge between two tiles, and beavers only cross the first one.
            var block = GetComponent<BlockObject>();
            Ways = Through && block && block.HasEntrance ? new[] { Inside, CoordinateSystem.GridToWorldCentered(block.PositionedEntrance.DoorstepCoordinates) } : new[] { Inside };
        }

        /// <summary>The way through is every tile of the building's lowest level.</summary>
        private void MeasureWay()
        {
            var block = GetComponent<BlockObject>();
            var level = block.CoordinatesAtBaseZ.z;
            Ways = block.PositionedBlocks.GetOccupiedCoordinates().Where(one => one.z == level).Select(CoordinateSystem.GridToWorldCentered).ToArray();
            HasPassing = Ways.Length > 0;
            if (!HasPassing) return;
            Inside = Ways[0];
            // Beavers are measured at their feet. The middle of a tall door would be too far above them.
            Gate = new Vector3(Gate.x, Inside.y, Gate.z);
        }

        private Bounds Around(IEnumerable<Renderer> renderers)
        {
            Bounds? box = null;
            foreach (var renderer in renderers.Where(one => one))
            {
                var all = box ?? renderer.bounds;
                all.Encapsulate(renderer.bounds);
                box = all;
            }

            return box ?? new Bounds(Transform.position, Vector3.one);
        }

        internal bool IsInside(Enterer beaver) => _enterable && beaver && beaver.CurrentBuilding == _enterable;

        /// <summary>Someone is at the door now.</summary>
        internal void Pass(float now)
        {
            foreach (var motion in _motions)
            {
                if (motion.Plan.When == Reason.Passing) motion.Mover.Ask(now, motion.Plan.Waits);
            }

            _stage.Wake(this);
        }

        /// <summary>Asks for every reason that lasts. The Stage calls it a few times a second for buildings that are on the screen.</summary>
        internal void LookForReasons(float now)
        {
            var wake = false;
            foreach (var motion in _motions)
            {
                var level = LevelFor(motion.Plan, now);
                if (motion.Plan.When.HasLevel()) motion.Mover.Follow(level);
                else if (level > 0f) motion.Mover.Ask(now, motion.Plan.Waits);
                wake |= motion.Busy;
            }

            if (wake) _stage.Wake(this);
        }

        private float LevelFor(PartPlan plan, float now)
        {
            if (plan.When == Reason.Passing) return SomeoneSitsInTheDoor() ? 1f : 0f;
            var level = _signs.Level(plan.When, now);
            level = Levels.Between(level, plan.From, plan.To);
            return plan.Not ? 1f - level : level;
        }

        /// <summary>A worker without work sits on the doorstep of most workplaces.</summary>
        private bool SomeoneSitsInTheDoor()
        {
            // At home everyone is out of sight.
            if (!_enterable || _signs.IsHome || _enterable.NumberOfEnterersInside == 0) return false;
            foreach (var one in _enterable.EnterersInside)
            {
                var model = one.GetComponent<CharacterModel>();
                if (model && model.Model && model.Model.gameObject.activeInHierarchy && (model.Position - Gate).sqrMagnitude < Seat * Seat) return true;
            }

            return false;
        }

        /// <summary>One frame. False once everything rests.</summary>
        internal bool Move(Clock clock)
        {
            var busy = false;
            foreach (var motion in _motions)
            {
                if (!motion.Plan.When.HasLevel()) motion.Mover.Forget(clock.Now);
                var from = motion.Mover.At;
                if (motion.Step(clock, Quiet, Serial)) motion.Show(_stage.Work);
                if (from == 0f && motion.Mover.At > 0f) _sounds.Play(this, motion.Plan.OpenSound);
                if (from > 0f && motion.Mover.At == 0f) _sounds.Play(this, motion.Plan.CloseSound);
                busy |= motion.Busy;
            }

            return busy;
        }

        internal void See(Seen seen, float now, bool movement)
        {
            if (seen == Seen) return;
            Seen = seen;
            Quiet = false;
            Redraw();
            if (seen != Seen.Well)
            {
                Rest();
                return;
            }

            // Back in view: everything is where it belongs at once, as if it had moved all the time.
            if (!movement)
            {
                Tell(now);
                return;
            }

            LookForReasons(now);
            foreach (var motion in _motions)
            {
                motion.Snap();
                motion.Show(_stage.Work);
            }
        }

        /// <summary>For a town without movement: gauges stand where they belong.</summary>
        internal void Tell(float now)
        {
            foreach (var motion in _motions.Where(motion => motion.Plan.Tells))
            {
                motion.Mover.Follow(LevelFor(motion.Plan, now));
                if (motion.Mover.Resting) continue;
                motion.Snap();
                motion.Show(_stage.Work);
            }
        }

        /// <summary>As the model was drawn.</summary>
        internal void Rest()
        {
            foreach (var motion in _motions)
            {
                motion.Reset();
                motion.Show(_stage.Work);
            }
        }

        private void OnModelsUpdated(object sender, EventArgs e)
        {
            var start = Work.Now;
            // The game shows a building as a shadow only when a layer above it is cut away, and gives every part a shadow again.
            foreach (var renderer in _added)
            {
                if (!renderer || renderer.shadowCastingMode == ShadowCastingMode.Off) continue;
                _hiddenByGame = renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            Redraw(true);
            _stage.Work.Add(Job.Build, start);
        }

        internal void Redraw(bool always = false)
        {
            var draw = !_hiddenByGame && Switches.Added && Seen != Seen.TooSmall;
            if (draw == _drawn && !always) return;
            _drawn = draw;
            var start = Work.Now;
            foreach (var renderer in _added)
            {
                if (renderer) renderer.forceRenderingOff = !draw;
            }

            _stage.Work.Add(Job.Show, start);
        }

        private sealed class Motion
        {
            internal readonly PartPlan Plan;
            internal readonly List<Part> Parts = new List<Part>();
            internal Mover Mover;

            // Each one starts elsewhere, so that ten workshops don't beat as one. Not the game's own dice, which would change its luck.
            private static readonly System.Random Dice = new System.Random();

            // At high game speed a decoration gets this many new places in a second.
            private const float Steps = 15f;

            private Wave _wave;
            private float _saved;

            internal Motion(PartPlan plan) => Plan = plan;

            /// <summary>Must be looked at in the next frame too.</summary>
            internal bool Busy => !Mover.Resting || Mover.Wanted && (Plan.Repeats != Repeat.No || !Plan.When.HasLevel()) || _wave.Phase > 0f;

            /// <summary>True when something moved.</summary>
            internal bool Step(Clock clock, bool quiet, int serial)
            {
                if (quiet && (Plan.OnlyDecorates || Plan.ShowsValue)) return false;
                var seconds = clock.Seconds(Plan.Pace);
                if (clock.Fast && Plan.OnlyDecorates)
                {
                    if (serial % 2 != 0) return false;
                    _saved += seconds;
                    if (_saved < 1f / Steps) return false;
                    seconds = _saved;
                }

                _saved = 0f;
                var from = Mover.At;
                // At high speed a door would be a blur, so it is open or shut at once.
                if (clock.Fast && seconds > 0f && Plan.Pace == Pace.Game && Plan.Repeats == Repeat.No) Mover.Snap();
                else Mover.Step(seconds, Plan.Opens, Plan.Closes);
                if (Plan.Repeats == Repeat.No) return Mover.At != from;
                var before = _wave.Phase;
                // A wheel in the wind turns faster in a strong one.
                if (Mover.Wanted || Plan.Repeats == Repeat.Swing && Mover.At > 0f) _wave.Step(Plan.Repeats == Repeat.Round ? seconds * Mover.At : seconds, Plan.Every);
                else if (Plan.Repeats == Repeat.Round) _wave.Finish(seconds, Plan.Every);
                else _wave.Start(0f);
                return _wave.Phase != before || Mover.At != from;
            }

            internal void Snap()
            {
                Mover.Snap();
                if (Plan.Repeats != Repeat.No) _wave.Start(Mover.Wanted ? (float)Dice.NextDouble() : 0f);
            }

            internal void Reset()
            {
                Mover.Reset();
                _wave.Start(0f);
            }

            internal void Show(Work work)
            {
                var start = Work.Now;
                var at = Plan.When.HasLevel() ? Mover.At : Mover.Eased;
                if (Plan.Repeats == Repeat.Swing) at *= _wave.Swung;
                if (Plan.Repeats == Repeat.Round) at = _wave.Phase;
                foreach (var part in Parts) part.Show(at);
                work.Add(Job.Show, start);
            }
        }

        private sealed class Part
        {
            internal readonly Renderer Renderer;
            private readonly Transform _part;
            private readonly PartPlan _plan;
            private readonly Vector3 _place, _size;
            private readonly Quaternion _turn;

            internal Part(Transform part, PartPlan plan)
            {
                _part = part;
                _plan = plan;
                _place = part.localPosition;
                _turn = part.localRotation;
                _size = part.localScale;
                Renderer = part.GetComponentInChildren<Renderer>(true);
            }

            internal void Show(float at)
            {
                if (!_part) return;
                if (_plan.Slide != Vector3.zero) _part.localPosition = _place + _turn * _plan.Slide * at;
                if (_plan.Turn != Vector3.zero) _part.localRotation = _turn * Quaternion.Euler(_plan.Turn * at);
                if (_plan.Shrink != Vector3.zero) _part.localScale = Vector3.Scale(_size, Vector3.one - _plan.Shrink * at);
            }
        }
    }
}

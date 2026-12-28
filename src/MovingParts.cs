using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockObjectModelSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.CharacterModelSystem;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.MechanicalSystem;
using Timberborn.Workshops;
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
        private readonly List<Motion> _motions = new List<Motion>();
        private readonly List<Renderer> _added = new List<Renderer>();
        private BlockObjectModelController _models;
        private Enterable _enterable;
        private Workshop _workshop;
        private MechanicalNode _power;
        private bool _hiddenByGame, _drawn = true;

        public MovingParts(PartBook book, Stage stage, Sounds sounds)
        {
            _book = book;
            _stage = stage;
            _sounds = sounds;
        }

        internal Seen Seen { get; private set; } = Seen.Beside;

        internal bool OnStage { get; set; }

        internal bool Busy { get; set; }

        internal Vector3 Middle { get; private set; }

        /// <summary>The middle of the parts that move for someone who passes.</summary>
        internal Vector3 Gate { get; private set; }

        internal Vector3 Inside { get; private set; }

        internal float Size { get; private set; }

        internal bool HasPassing { get; private set; }

        /// <summary>Stations: beavers walk through them on their way and never stop inside.</summary>
        internal bool Through => !_enterable;

        internal Numbers.Vector3 Place { get; private set; }

        internal int Parts => _motions.Sum(motion => motion.Parts.Count);

        internal IEnumerable<string> States => _motions.Select(motion => $"{motion.Plan.When} {motion.Mover.At:0.00}{(motion.Mover.Wanted ? " wanted" : "")}");

        public void Awake()
        {
            var name = Name.Replace("(Clone)", "");
            if (_stage.IsPlain(name)) return;
            var plans = _book.PlansFor(name, GetComponent<PackageAnimationPartsSpec>());
            if (plans.Count > 0 || _book.Doors.Length > 0) Collect(plans);
            if (_motions.Count == 0 && _added.Count == 0)
            {
                _stage.NotePlain(name);
                return;
            }

            _models = GetComponent<BlockObjectModelController>();
            _enterable = GetComponent<Enterable>();
            _workshop = GetComponent<Workshop>();
            _power = GetComponent<MechanicalNode>();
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
            }

            foreach (var node in left) Log.Once($"{Name}: its model has no part \"{node}\"");
        }

        public void OnEnterFinishedState()
        {
            if (_motions.Count == 0 && _added.Count == 0) return;
            Measure();
            _stage.Add(this);
        }

        public void OnExitFinishedState() => _stage.Remove(this);

        public void DeleteEntity()
        {
            _stage.Remove(this);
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
            HasPassing &= access;
            if (HasPassing) Inside = access.CalculateAccessFromLocalAccess();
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
        internal void LookForReasons(float now, bool night)
        {
            var wake = false;
            foreach (var motion in _motions)
            {
                if (IsThere(motion.Plan.When, night)) motion.Mover.Ask(now, motion.Plan.Waits);
                wake |= motion.Mover.Wanted || !motion.Mover.Resting;
            }

            if (wake) _stage.Wake(this);
        }

        private bool IsThere(Reason reason, bool night) => reason switch
        {
            Reason.Passing => SomeoneSitsInTheDoor(),
            Reason.Inside => _enterable && _enterable.NumberOfEnterersInside > 0,
            Reason.Working => _workshop && _workshop.CurrentlyWorking,
            Reason.Powered => _power && _power.ActiveAndPowered,
            Reason.Night => night,
            _ => false
        };

        /// <summary>A worker without work sits on the doorstep of most workplaces.</summary>
        private bool SomeoneSitsInTheDoor()
        {
            if (!_enterable || _enterable.NumberOfEnterersInside == 0) return false;
            foreach (var one in _enterable.EnterersInside)
            {
                var model = one.GetComponent<CharacterModel>();
                if (model && model.Model && model.Model.gameObject.activeInHierarchy && (model.Position - Gate).sqrMagnitude < Seat * Seat) return true;
            }

            return false;
        }

        /// <summary>One frame. False once everything rests.</summary>
        internal bool Move(float seconds, float now)
        {
            var busy = false;
            foreach (var motion in _motions)
            {
                motion.Mover.Forget(now);
                if (!motion.Mover.Resting)
                {
                    var from = motion.Mover.At;
                    motion.Mover.Step(seconds, motion.Plan.Opens, motion.Plan.Closes);
                    if (motion.Mover.At != from) motion.Show();
                    if (from == 0f && motion.Mover.At > 0f) _sounds.Play(this, motion.Plan.OpenSound);
                    if (from > 0f && motion.Mover.At == 0f) _sounds.Play(this, motion.Plan.CloseSound);
                }

                busy |= motion.Mover.Wanted || !motion.Mover.Resting;
            }

            return busy;
        }

        internal void See(Seen seen, float now, bool night)
        {
            if (seen == Seen) return;
            Seen = seen;
            Redraw();
            if (seen != Seen.Well)
            {
                Rest();
                return;
            }

            // Back in view: everything is where it belongs at once, as if it had moved all the time.
            LookForReasons(now, night);
            foreach (var motion in _motions)
            {
                motion.Mover.Snap();
                motion.Show();
            }
        }

        /// <summary>As the model was drawn.</summary>
        internal void Rest()
        {
            foreach (var motion in _motions)
            {
                motion.Mover.Reset();
                motion.Show();
            }
        }

        private void OnModelsUpdated(object sender, EventArgs e)
        {
            // The game shows a building as a shadow only when a layer above it is cut away, and gives every part a shadow again.
            foreach (var renderer in _added)
            {
                if (!renderer || renderer.shadowCastingMode == ShadowCastingMode.Off) continue;
                _hiddenByGame = renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            Redraw(true);
        }

        internal void Redraw(bool always = false)
        {
            var draw = !_hiddenByGame && Switches.Added && Seen != Seen.TooSmall;
            if (draw == _drawn && !always) return;
            _drawn = draw;
            foreach (var renderer in _added)
            {
                if (renderer) renderer.forceRenderingOff = !draw;
            }
        }

        private sealed class Motion
        {
            internal readonly PartPlan Plan;
            internal readonly List<Part> Parts = new List<Part>();
            internal Mover Mover;

            internal Motion(PartPlan plan) => Plan = plan;

            internal void Show()
            {
                var at = Mover.Eased;
                foreach (var part in Parts) part.Show(at);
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

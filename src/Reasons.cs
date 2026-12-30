using System;
using Timberborn.Automation;
using Timberborn.BaseComponentSystem;
using Timberborn.DwellingSystem;
using Timberborn.EnterableSystem;
using Timberborn.HazardousWeatherSystem;
using Timberborn.InventorySystem;
using Timberborn.MechanicalSystem;
using Timberborn.Reproduction;
using Timberborn.Stockpiles;
using Timberborn.TimeSystem;
using Timberborn.WaterBuildings;
using Timberborn.WeatherSystem;
using Timberborn.WindSystem;
using Timberborn.Workshops;
using Timberborn.WorkSystem;
using UnityEngine;

namespace PackageAnimation
{
    internal enum Reason
    {
        Passing, Inside, Working, Powered, Night,
        Always, Finished, Signal, Drought, Badtide, Warning,
        Stock, Charge, Output, Residents, Workers, Growth, Flow, Wind
    }

    internal static class Levels
    {
        /// <summary>These have every position in between. The others are there or not.</summary>
        internal static bool HasLevel(this Reason reason) => reason >= Reason.Stock;

        /// <summary>The share of the way that a part goes, when it moves only between two levels. A part with one line to cross jumps there.</summary>
        internal static float Between(float level, float from, float to) =>
            to <= from ? level >= from && level > 0f ? 1f : 0f : Math.Clamp((level - from) / (to - from), 0f, 1f);

        internal static float Share(float some, float all) => all > 0f ? Math.Clamp(some / all, 0f, 1f) : 0f;
    }

    /// <summary>What is the same for the whole town. Read once for all buildings.</summary>
    public sealed class TownSigns
    {
        private readonly IDayNightCycle _day;
        private readonly WeatherService _weather;
        private readonly HazardousWeatherService _hazards;
        private readonly WindService _wind;

        public TownSigns(IDayNightCycle day, WeatherService weather, HazardousWeatherService hazards, WindService wind)
        {
            _day = day;
            _weather = weather;
            _hazards = hazards;
            _wind = wind;
        }

        internal bool Night { get; private set; }

        internal bool Drought { get; private set; }

        internal bool Badtide { get; private set; }

        internal bool Warning { get; private set; }

        internal float Wind { get; private set; }

        internal void Read()
        {
            var bad = _weather.IsHazardousWeather;
            Night = _day.IsNighttime;
            Drought = bad && _hazards.CurrentCycleHazardousWeather is DroughtWeather;
            Badtide = bad && _hazards.CurrentCycleHazardousWeather is BadtideWeather;
            Warning = !bad && _weather.NextDayIsHazardousWeather();
            Wind = Mathf.Clamp01(_wind.WindStrength);
        }
    }

    /// <summary>What one building says about itself. Only reads.</summary>
    internal sealed class BuildingSigns
    {
        // Long enough to be seen when nothing else holds it.
        private const float FinishedFor = 8f;

        private const float Splash = .02f;

        private readonly TownSigns _town;
        private readonly Enterable _enterable;
        private readonly Workshop _workshop;
        private readonly MechanicalNode _power;
        private readonly Stockpile _stockpile;
        private readonly Inventories _inventories;
        private readonly Dwelling _dwelling;

        internal bool IsHome => _dwelling;
        private readonly Workplace _workplace;
        private readonly BreedingPod _pod;
        private readonly Automatable _input;
        private readonly Automator _automator;
        private readonly ThrottlingValve _throttle;
        private readonly FillValve _fill;
        private bool _filling;

        internal BuildingSigns(BaseComponent building, TownSigns town)
        {
            _town = town;
            _enterable = building.GetComponent<Enterable>();
            _workshop = building.GetComponent<Workshop>();
            _power = building.GetComponent<MechanicalNode>();
            _stockpile = building.GetComponent<Stockpile>();
            _inventories = building.GetComponent<Inventories>();
            _dwelling = building.GetComponent<Dwelling>();
            _workplace = building.GetComponent<Workplace>();
            _pod = building.GetComponent<BreedingPod>();
            _input = building.GetComponent<Automatable>();
            _automator = building.GetComponent<Automator>();
            _throttle = building.GetComponent<ThrottlingValve>();
            _fill = building.GetComponent<FillValve>();
        }

        /// <summary>Real time at which the building was finished while someone played. Not for one that a save brings.</summary>
        internal float? FinishedAt { get; set; }

        internal Enterable Enterable => _enterable;

        internal float Level(Reason reason, float now) => reason switch
        {
            Reason.Inside => One(_enterable && _enterable.NumberOfEnterersInside > 0),
            Reason.Working => One(_workshop && _workshop.CurrentlyWorking),
            Reason.Powered => One(_power && _power.ActiveAndPowered),
            Reason.Night => One(_town.Night),
            Reason.Always => 1f,
            Reason.Finished => One(FinishedAt is { } at && now - at < FinishedFor),
            Reason.Signal => One(_input && _input.State == ConnectionState.On || _automator && _automator.IsTransmitter && _automator.State == AutomatorState.On),
            Reason.Drought => One(_town.Drought),
            Reason.Badtide => One(_town.Badtide),
            Reason.Warning => One(_town.Warning),
            Reason.Stock => Stock(),
            // A paused battery keeps its charge, so not the part of it that its network can use now.
            Reason.Charge => _power && _power.IsBattery ? Mathf.Clamp01(_power.NominalBatteryChargeLevel) : 0f,
            Reason.Output => Output(),
            Reason.Residents => _dwelling ? Levels.Share(_dwelling.NumberOfDwellers, _dwelling.MaxBeavers) : 0f,
            Reason.Workers => _workplace ? Levels.Share(_workplace.NumberOfAssignedWorkers, _workplace.MaxWorkers) : 0f,
            Reason.Growth => _pod ? _pod.CalculateProgress() : 0f,
            Reason.Flow => Flow(),
            Reason.Wind => _town.Wind,
            _ => 0f
        };

        private float Stock()
        {
            if (_stockpile && _stockpile.Inventory) return Levels.Share(_stockpile.Inventory.TotalAmountInStock, _stockpile.Inventory.Capacity);
            if (!_inventories) return 0f;
            int some = 0, all = 0;
            foreach (var inventory in _inventories.EnabledInventories)
            {
                some += inventory.TotalAmountInStock;
                all += inventory.Capacity;
            }

            return Levels.Share(some, all);
        }

        /// <summary>A generator: how much of its power it makes. Any other: how much of the power that its network needs is there.</summary>
        private float Output()
        {
            if (!_power || !_power.Active) return 0f;
            return Mathf.Clamp01(_power.IsGenerator ? _power.OutputMultiplier : _power.PowerEfficiency);
        }

        /// <summary>How far a valve is open.</summary>
        private float Flow()
        {
            if (_throttle) return _throttle.CurrentOutflowLimit is { } limit ? Levels.Share(limit, _throttle.MaxOutflowLimit) : 1f;
            if (!_fill) return 0f;
            // As the valve itself decides it. The water stands close to the target most of the time, so a small step keeps the part from fluttering.
            var signal = _fill.IsAutomated && _fill.IsInputOn;
            var target = signal ? _fill.AutomationTargetHeight : _fill.TargetHeight;
            _filling = !(signal ? _fill.AutomationTargetHeightEnabled : _fill.TargetHeightEnabled)
                       || target > _fill.MinTargetHeight && _fill.ActualHeight < target + (_filling ? Splash : -Splash);
            return One(_filling);
        }

        private static float One(bool there) => there ? 1f : 0f;
    }
}

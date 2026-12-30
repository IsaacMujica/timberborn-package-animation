using Bindito.Core;
using ModSettings.Core;
using Timberborn.Modding;
using Timberborn.SettingsSystem;

namespace PackageAnimation.Settings
{
    public sealed class SettingsConfigurator : Configurator
    {
        protected override void Configure() => Bind<PackageModSettings>().AsSingleton();
    }

    public sealed class PackageModSettings : ModSettingsOwner
    {
        public PackageModSettings(ISettings settings, ModSettingsOwnerRegistry registry, ModRepository repository)
            : base(settings, registry, repository)
        {
        }

        protected override string ModId => "LocalAI.PackageAnimation";

        public override ModSettingsContext ChangeableOn => ModSettingsContext.All;

        // The names of these are the saved keys, so they stay.
        public ModSetting<bool> Added { get; } = Switch(nameof(Added));

        public ModSetting<bool> Movement { get; } = Switch(nameof(Movement));

        public ModSetting<bool> Sounds { get; } = Switch(nameof(Sounds));

        public ModSetting<bool> Calm { get; } = Switch(nameof(Calm));

        public ModSetting<int> Smallest { get; } = new ModSetting<int>(Switches.UsualSmallest, Text(nameof(Smallest)));

        protected override void OnAfterLoad()
        {
            foreach (var setting in new[] { Added, Movement, Sounds, Calm }) setting.ValueChanged += (_, _) => Apply();
            Smallest.ValueChanged += (_, _) => Apply();
            Apply();
        }

        private static ModSetting<bool> Switch(string key) => new ModSetting<bool>(true, Text(key));

        private static ModSettingDescriptor Text(string key) => ModSettingDescriptor.CreateLocalized("PackageAnimation.Setting." + key);

        private void Apply()
        {
            Switches.Added = Added.Value;
            Switches.Movement = Movement.Value;
            Switches.Sounds = Sounds.Value;
            Switches.Calm = Calm.Value;
            Switches.Smallest = System.Math.Clamp(Smallest.Value, 1, 200);
        }
    }
}

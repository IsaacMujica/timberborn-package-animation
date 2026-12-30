using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Bindito.Core;
using Timberborn.BlueprintPrefabSystem;
using Timberborn.Buildings;
using Timberborn.ModManagerScene;
using Timberborn.TemplateInstantiation;
using Timberborn.Timbermesh;
using Timberborn.WalkingSystem;

[assembly: InternalsVisibleTo("PackageAnimation.ModSettings")]
[assembly: InternalsVisibleTo("Tests")]

namespace PackageAnimation
{
    public sealed class ModStarter : IModStarter
    {
        internal static string Folder { get; private set; }

        public void StartMod(IModEnvironment modEnvironment) => Folder = modEnvironment.ModPath;
    }

    [Context("Game")]
    public sealed class PackageAnimationConfigurator : Configurator
    {
        protected override void Configure()
        {
            Bind<Sounds>().AsSingleton();
            Bind<PartBook>().AsSingleton();
            Bind<EntranceNotes>().AsSingleton();
            Bind<Work>().AsSingleton();
            Bind<Doors>().AsSingleton();
            Bind<TownSigns>().AsSingleton();
            Bind<Stage>().AsSingleton();
            Bind<MovingParts>().AsTransient();
            Bind<DoorWatcher>().AsTransient();
            MultiBind<ISpecToPrefabConverter>().ToExisting<EntranceNotes>();
            MultiBind<IModelPostprocessor>().To<DoorFitter>().AsSingleton();
            MultiBind<TemplateModule>().ToProvider(Templates).AsSingleton();
            OptionalModSettings.Install(Install);
        }

        private static TemplateModule Templates()
        {
            var builder = new TemplateModule.Builder();
            builder.AddDecorator<BuildingSpec, MovingParts>();
            builder.AddDecorator<Walker, DoorWatcher>();
            return builder.Build();
        }
    }

    [Context("MainMenu")]
    public sealed class PackageAnimationMenuConfigurator : Configurator
    {
        protected override void Configure() => OptionalModSettings.Install(Install);
    }

    /// <summary>
    /// The settings page needs Mod Settings, which not everyone has. It is a file of its own with the ending .bin, because the game reads
    /// every .dll of a mod and stops at one with something missing.
    /// </summary>
    internal static class OptionalModSettings
    {
        private static bool _tried;
        private static Type _page;

        internal static void Install(Action<IConfigurator> install)
        {
            try
            {
                if (!_tried) _page = Load();
                if (_page != null) install((IConfigurator)Activator.CreateInstance(_page));
            }
            catch (Exception error)
            {
                Log.Problem("no settings page, everything stays on: " + error);
            }
        }

        private static Type Load()
        {
            _tried = true;
            if (Loaded("ModSettings.Core") == null) return null;
            AppDomain.CurrentDomain.AssemblyResolve += (_, wanted) => Loaded(new AssemblyName(wanted.Name).Name);
            return Assembly.Load(File.ReadAllBytes(Path.Combine(ModStarter.Folder, "PackageAnimation.ModSettings.bin"))).GetType("PackageAnimation.Settings.SettingsConfigurator", true);
        }

        private static Assembly Loaded(string name) => AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == name);
    }
}

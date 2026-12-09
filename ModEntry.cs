using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using TransitTweaks.Framework;
using TransitTweaks.Integrations;
using TransitTweaks.Menu;
using TransitTweaks.Patches;

namespace TransitTweaks;

public class ModEntry : Mod
{
    public static ModEntry Instance { get; private set; } = null!;
    public static ModConfig Config { get; private set; } = null!;

    public static string T(string key) => Instance.Helper.Translation.Get(key);

    public static string T(string key, object tokens) => Instance.Helper.Translation.Get(key, tokens);

    public static void Log(string message, LogLevel level = LogLevel.Trace) =>
        Instance.Monitor.Log(message, level);

    public override void Entry(IModHelper helper)
    {
        Instance = this;
        Config = helper.ReadConfig<ModConfig>();
        Config.Renames ??= new List<NameSwap>();
        StopRenames.Migrate(Config.Renames);

        var harmony = new Harmony(ModManifest.UniqueID);
        TransitPatches.Apply(harmony);
        TransitMount.Install(harmony);

        helper.Events.GameLoop.GameLaunched += (_, _) =>
        {
            GenericModConfigMenuIntegration.Register(this, Config, () => helper.WriteConfig(Config));
            CentralStationBridge.TryPatch(harmony);
            MinecartOwnership.Install(harmony);
            MinecartOwnership.Apply();
            TransitMount.InstallStation(harmony);
        };
        helper.Events.GameLoop.UpdateTicked += (_, _) =>
        {
            MenuOpener.OnUpdate();
            RenameEditorMenu.Tick();
        };

        helper.ConsoleCommands.Add(
            "transit_open",
            "Transit Tweaks: open one minecart network from anywhere. Usage: transit_open [networkId] [excludeDestinationId]",
            OpenCommand);
    }

    private void OpenCommand(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            Monitor.Log("Load a save first.", LogLevel.Info);
            return;
        }

        string networkId = args.Length > 0 ? args[0] : "Default";
        string? exclude = args.Length > 1 ? args[1] : null;
        if (!MinecartBuilder.TryQueue(Game1.currentLocation, networkId, exclude))
            Monitor.Log($"Couldn't open network '{networkId}'. It may be unknown or empty.", LogLevel.Info);
    }
}

using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using TransitTweaks.Integrations;

namespace TransitTweaks.Framework;

/// <summary>
/// Decides who draws the minecart list. The bus, the boat, and Central Station are not part of this.
/// </summary>
internal static class MinecartOwnership
{
    public const string Auto = "Auto";
    public const string Ours = "TransitTweaks";
    public const string Theirs = "LeaveMinecarts";

    private const string TravelMenuId = "ringlord174.MinecartTravelMenu";
    private const string BetterMenuId = "Sagittaeri.BetterMinecartMenu";

    private static bool openOurs = true;
    private static bool blockBetterMenu;
    private static bool betterHookReady;
    private static bool? travelMenuHeld;
    private static bool loggedUnknown;
    private static bool loggedTravelMenu;
    private static bool loggedBetterMenu;

    public static void Install(Harmony harmony)
    {
        if (!Loaded(BetterMenuId) || betterHookReady)
            return;

        MethodInfo? postfix = AccessTools.Method("BetterMinecartMenu.Patcher:ShowMineCartMenuPostfix");
        if (postfix == null)
        {
            LogBetterOnce();
            return;
        }

        try
        {
            var hook = new HarmonyMethod(typeof(MinecartOwnership), nameof(AllowBetterMenu));
            hook.priority = (int)Priority.First;
            harmony.Patch(postfix, prefix: hook);
            betterHookReady = true;
        }
        catch (Exception ex)
        {
            LogBetterOnce();
            ModEntry.Log(ex.ToString());
        }
    }

    public static void Apply()
    {
        string mode = Normalize(ModEntry.Config.MinecartMenuOwner);
        bool travelMenu = Loaded(TravelMenuId);
        bool betterMenu = Loaded(BetterMenuId);

        if (mode == Theirs)
        {
            openOurs = false;
            Release();
            return;
        }

        if (mode == Auto)
        {
            openOurs = !travelMenu && !betterMenu;
            Release();
            return;
        }

        bool hooksOk = true;
        if (travelMenu && !SetTravelMenuSuppressed(true))
            hooksOk = false;
        if (betterMenu && !betterHookReady)
        {
            LogBetterOnce();
            hooksOk = false;
        }

        if (!hooksOk)
        {
            openOurs = false;
            Release();
            return;
        }

        blockBetterMenu = betterMenu;
        openOurs = true;
        if (!travelMenu)
            SetTravelMenuSuppressed(false);
    }

    public static bool ShouldOpenOurs()
    {
        Apply();
        return openOurs && ModEntry.Config.Enabled;
    }

    /// <summary>Known values pass through. Anything else is Auto, logged once.</summary>
    public static string Normalize(string? raw)
    {
        if (string.Equals(raw, Ours, StringComparison.OrdinalIgnoreCase))
            return Ours;
        if (string.Equals(raw, Theirs, StringComparison.OrdinalIgnoreCase))
            return Theirs;
        if (string.IsNullOrWhiteSpace(raw) || string.Equals(raw, Auto, StringComparison.OrdinalIgnoreCase))
            return Auto;

        if (!loggedUnknown)
        {
            loggedUnknown = true;
            ModEntry.Log($"Minecart menu owner \"{raw}\" is not a known setting, so Transit Tweaks is using Auto.", LogLevel.Info);
        }

        return Auto;
    }

    /// <summary>False skips Better Minecart Menu's postfix. True lets that menu open.</summary>
    public static bool AllowBetterMenu() => !blockBetterMenu;

    private static void Release()
    {
        blockBetterMenu = false;
        SetTravelMenuSuppressed(false);
    }

    private static bool SetTravelMenuSuppressed(bool suppress)
    {
        if (!Loaded(TravelMenuId))
        {
            travelMenuHeld = false;
            return true;
        }

        if (travelMenuHeld == suppress)
            return true;
        if (!suppress && travelMenuHeld != true)
        {
            travelMenuHeld = false;
            return true;
        }

        try
        {
            var api = ModEntry.Instance.Helper.ModRegistry.GetApi<IMinecartTravelMenuApi>(TravelMenuId);
            if (api == null)
            {
                LogTravelOnce();
                return false;
            }

            api.SuppressMenu(ModEntry.Instance.ModManifest.UniqueID, suppress);
            travelMenuHeld = suppress;
            return true;
        }
        catch (Exception ex)
        {
            LogTravelOnce();
            ModEntry.Log(ex.ToString());
            return false;
        }
    }

    private static bool Loaded(string uniqueId) =>
        ModEntry.Instance.Helper.ModRegistry.IsLoaded(uniqueId);

    private static void LogTravelOnce()
    {
        if (loggedTravelMenu)
            return;
        loggedTravelMenu = true;
        ModEntry.Log("Couldn't ask Minecart Travel Menu to stand down, so Transit Tweaks is leaving minecarts to that mod.", LogLevel.Info);
    }

    private static void LogBetterOnce()
    {
        if (loggedBetterMenu)
            return;
        loggedBetterMenu = true;
        ModEntry.Log("Couldn't keep Better Minecart Menu from opening its own list, so Transit Tweaks is leaving minecarts to that mod.", LogLevel.Info);
    }
}

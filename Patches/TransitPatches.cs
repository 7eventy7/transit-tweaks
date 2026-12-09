using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using TransitTweaks.Framework;

namespace TransitTweaks.Patches;

internal static class TransitPatches
{
    private static bool QueuedMinecart;

    public static void Apply(Harmony harmony)
    {
        harmony.Patch(
            original: AccessTools.Method(typeof(GameLocation), nameof(GameLocation.ShowMineCartMenu)),
            prefix: new HarmonyMethod(typeof(TransitPatches), nameof(ShowMineCartMenu_Prefix)),
            postfix: new HarmonyMethod(typeof(TransitPatches), nameof(ShowMineCartMenu_Postfix)));

        foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(GameLocation)))
        {
            if (method.Name != "createQuestionDialogue")
                continue;
            harmony.Patch(method, postfix: new HarmonyMethod(typeof(TransitPatches), nameof(CreateQuestionDialogue_Postfix)));
        }

        FastTransit.Apply(harmony);
        ModEntry.Log("Patched minecart menus and the vanilla bus ticket prompt.");
    }

    /// <summary>
    /// Skip the vanilla dialogue when this network can be drawn. The postfix still covers
    /// the case where another mod opened its own menu first.
    /// </summary>
    [HarmonyPriority(Priority.First)]
    private static bool ShowMineCartMenu_Prefix(GameLocation __instance, string networkId, string? excludeDestinationId)
    {
        QueuedMinecart = false;
        try
        {
            if (!ModEntry.Config.Enabled || !MinecartOwnership.ShouldOpenOurs())
                return true;
            QueuedMinecart = MinecartBuilder.TryQueue(__instance, networkId, excludeDestinationId);
            if (QueuedMinecart)
                Game1.player.Halt();
            return !QueuedMinecart;
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Transit menu failed, leaving the original minecart menu.\n{ex}", LogLevel.Error);
            return true;
        }
    }

    [HarmonyPriority(Priority.Last)]
    private static void ShowMineCartMenu_Postfix(GameLocation __instance, string networkId, string? excludeDestinationId)
    {
        try
        {
            if (QueuedMinecart || !ModEntry.Config.Enabled || !MinecartOwnership.ShouldOpenOurs())
                return;
            MinecartBuilder.TryQueue(__instance, networkId, excludeDestinationId);
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Transit menu failed, leaving the original minecart menu.\n{ex}", LogLevel.Error);
        }
        finally
        {
            QueuedMinecart = false;
        }
    }

    private static void CreateQuestionDialogue_Postfix(GameLocation __instance)
    {
        try
        {
            VanillaBusBridge.OnQuestionCreated(__instance);
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Vanilla bus menu hook failed.\n{ex}", LogLevel.Error);
        }
    }
}

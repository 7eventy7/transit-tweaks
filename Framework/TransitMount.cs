using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;
using StardewValley.Locations;
using xTile.Dimensions;

namespace TransitTweaks.Framework;

/// <summary>
/// With Transit While Mounted on, ticket tiles open the menu instead of making the player get off.
/// The horse stays where the trip started, and only the player leaves.
/// </summary>
internal static class TransitMount
{
    [ThreadStatic]
    private static Stack<bool>? marks;

    private static int onFoot;

    public static void Install(Harmony harmony)
    {
        PatchCheck(harmony, typeof(GameLocation));
        PatchCheck(harmony, typeof(BusStop));
        PatchCheck(harmony, typeof(BoatTunnel));
        PatchCheck(harmony, typeof(Town));
        PatchCheck(harmony, typeof(Mountain));
        PatchCheck(harmony, typeof(Desert));
        PatchCheck(harmony, typeof(Railroad));
        PatchCheck(harmony, typeof(IslandSouth));

        harmony.Patch(
            AccessTools.Method(typeof(Farmer), nameof(Farmer.isRidingHorse)),
            prefix: new HarmonyMethod(typeof(TransitMount), nameof(PretendOnFoot)) { priority = (int)Priority.First });
        Prefix(harmony, typeof(Town), nameof(Town.checkAction), nameof(TownCart));

        var first = new HarmonyMethod(typeof(TransitMount), nameof(BeforeBusAnswer)) { priority = (int)Priority.First };
        harmony.Patch(AccessTools.Method(typeof(BusStop), nameof(BusStop.answerDialogue)), prefix: first);
        harmony.Patch(
            AccessTools.Method(typeof(Desert), nameof(Desert.answerDialogue)),
            prefix: new HarmonyMethod(typeof(TransitMount), nameof(BeforeDesertAnswer)) { priority = (int)Priority.First });
        Prefix(harmony, typeof(GameLocation), nameof(GameLocation.MinecartWarp), nameof(BeforeMinecartWarp));
        Prefix(harmony, typeof(BoatTunnel), nameof(BoatTunnel.StartDeparture), nameof(BeforeDeparture));
        Prefix(harmony, typeof(IslandSouth), nameof(IslandSouth.Depart), nameof(BeforeDeparture));
    }

    /// <summary>Central Station warps from its own method. Patch that once the mod is loaded.</summary>
    public static void InstallStation(Harmony harmony)
    {
        MethodInfo? picked = AccessTools.Method("Pathoschild.Stardew.CentralStation.ModEntry:OnDestinationPicked");
        if (picked == null)
            return;

        try
        {
            harmony.Patch(picked, prefix: new HarmonyMethod(typeof(TransitMount), nameof(BeforeStationTrip)) { priority = (int)Priority.First });
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Couldn't step off the horse for Central Station trips.\n{ex}", LogLevel.Info);
        }
    }

    public static void BeforeMinecartWarp() => LeaveHorseBehind();

    public static void BeforeDeparture() => LeaveHorseBehind();

    public static void BeforeBusAnswer(BusStop __instance, Response answer)
    {
        if (!Riding(Game1.player) || !IsYes(__instance, answer, "Bus"))
            return;

        NPC pam = Game1.getCharacterFromName("Pam");
        bool noDriver = !Game1.netWorldState.Value.canDriveYourselfToday.Value
            && (!__instance.characters.Contains(pam) || pam.TilePoint.X != 21 || pam.TilePoint.Y != 10);
        if (noDriver || Game1.player.Money < __instance.TicketPrice)
            return;

        LeaveHorseBehind();
    }

    public static void BeforeDesertAnswer(Desert __instance, Response answer)
    {
        if (Riding(Game1.player) && IsYes(__instance, answer, "DesertBus"))
            LeaveHorseBehind();
    }

    /// <summary>Direct station warps. The bus and the boat step off in their own ride methods.</summary>
    public static void BeforeStationTrip(object stop)
    {
        if (!Riding(Game1.player) || stop == null || Game1.currentLocation is BusStop or BoatTunnel)
            return;

        int cost = stop.GetType().GetProperty("Cost")?.GetValue(stop) as int? ?? 0;
        if (Game1.player.Money < cost)
            return;

        LeaveHorseBehind();
    }

    /// <summary>
    /// The bus, the boat, and Central Station dismount when <see cref="Farmer.isRidingHorse"/> is true,
    /// before the shared map check this mod used to patch. For one transit click, answer that question as on foot.
    /// </summary>
    public static void Begin(GameLocation __instance, Location tileLocation, Farmer who)
    {
        bool pretend = Riding(who) && IsTransitTile(__instance, tileLocation);
        if (pretend)
            onFoot++;
        (marks ??= new Stack<bool>()).Push(pretend);
    }

    public static void End()
    {
        if (marks == null || marks.Count == 0)
            return;
        if (marks.Pop() && onFoot > 0)
            onFoot--;
    }

    public static bool PretendOnFoot(ref bool __result)
    {
        if (onFoot <= 0)
            return true;
        __result = false;
        return false;
    }

    public static bool TownCart(Town __instance, Location tileLocation, ref bool __result)
    {
        if (!Riding(Game1.player) || Game1.isFestival())
            return true;

        int index = __instance.getTileIndexAt(tileLocation, "Buildings");
        if (index != 958 && index != 1080 && index != 1081)
            return true;

        var tile = __instance.map.GetLayer("Buildings")?.Tiles[tileLocation];
        if (tile?.TileSheet?.Id != "Landscape")
            return true;

        __instance.ShowMineCartMenu("Default", "Town");
        __result = true;
        return false;
    }

    private static bool IsTransitTile(GameLocation location, Location tile)
    {
        if (location == null)
            return false;

        try
        {
            if (IsTransitAction(location.doesTileHaveProperty(tile.X, tile.Y, "Action", "Buildings"))
                || IsTransitAction(location.doesTileHaveProperty(tile.X, tile.Y, "Action", "Front")))
                return true;

            string? touch = location.doesTileHaveProperty(tile.X, tile.Y, "TouchAction", "Back");
            if (!string.IsNullOrEmpty(touch)
                && (touch.StartsWith("DesertBus", StringComparison.OrdinalIgnoreCase)
                    || touch.StartsWith("LeaveIsland", StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        catch
        {
            return false;
        }

        int index = location.getTileIndexAt(tile, "Buildings");
        if (location is BusStop && index == 1057)
            return true;
        if (location is Mountain && index is 958 or 1080 or 1081)
            return true;
        if (location is not Town || Game1.isFestival() || index is not (958 or 1080 or 1081))
            return false;

        return location.map.GetLayer("Buildings")?.Tiles[tile]?.TileSheet?.Id == "Landscape";
    }

    private static void LeaveHorseBehind()
    {
        if (!ModEntry.Config.AllowMountedMinecarts)
            return;

        Horse? mount = Game1.player?.mount;
        if (mount == null)
            return;

        try
        {
            mount.dismount();
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Couldn't leave the horse behind for this trip.\n{ex}", LogLevel.Warn);
        }
    }

    private static bool Riding(Farmer? who) =>
        ModEntry.Config.AllowMountedMinecarts && who?.mount != null;

    private static bool IsYes(GameLocation location, Response answer, string key)
    {
        if (location.lastQuestionKey == null || location.afterQuestion != null || answer == null)
            return false;
        string question = ArgUtility.SplitBySpaceAndGet(location.lastQuestionKey, 0) + "_" + answer.responseKey;
        return question.Equals(key + "_Yes", StringComparison.Ordinal);
    }

    private static bool IsTransitAction(string? action)
    {
        if (string.IsNullOrWhiteSpace(action))
            return false;

        string[] parts = action.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return false;

        if (parts[0].Equals("MinecartTransport", StringComparison.OrdinalIgnoreCase)
            || parts[0].Equals("CentralStation", StringComparison.OrdinalIgnoreCase)
            || parts[0].Equals("BoatTicket", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!parts[0].Equals("Pathoschild.CentralStation", StringComparison.OrdinalIgnoreCase) || parts.Length < 2)
            return false;

        return parts[1].Equals("TicketBooth", StringComparison.OrdinalIgnoreCase)
            || parts[1].Equals("TicketMachine", StringComparison.OrdinalIgnoreCase);
    }

    private static void PatchCheck(Harmony harmony, Type type)
    {
        try
        {
            MethodInfo? check = AccessTools.Method(type, nameof(GameLocation.checkAction));
            if (check == null)
            {
                ModEntry.Log($"Transit while mounted could not find {type.Name}.checkAction.", LogLevel.Info);
                return;
            }

            var begin = new HarmonyMethod(typeof(TransitMount), nameof(Begin)) { priority = (int)Priority.First };
            var end = new HarmonyMethod(typeof(TransitMount), nameof(End)) { priority = (int)Priority.Last };
            harmony.Patch(check, prefix: begin, postfix: end);
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Transit while mounted could not patch {type.Name}.checkAction.\n{ex}", LogLevel.Info);
        }
    }

    private static void Prefix(Harmony harmony, Type type, string methodName, string patchName)
    {
        try
        {
            MethodInfo? original = AccessTools.Method(type, methodName);
            if (original == null)
            {
                ModEntry.Log($"Transit while mounted could not find {type.Name}.{methodName}.", LogLevel.Info);
                return;
            }

            harmony.Patch(original, prefix: new HarmonyMethod(typeof(TransitMount), patchName));
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Transit while mounted could not patch {type.Name}.{methodName}.\n{ex}", LogLevel.Info);
        }
    }
}

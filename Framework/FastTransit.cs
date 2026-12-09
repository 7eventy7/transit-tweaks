using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;

namespace TransitTweaks.Framework;

/// <summary>
/// After the first bus ride and the first boat ride, later trips skip Pam's walk,
/// Willy's walk, and the driving scene. The first of each still plays.
/// </summary>
internal static class FastTransit
{
    private const string BusMail = "7eventy7.TransitTweaks_RodeTheBus";
    private const string LegacyBusMail = "Garnet.TransitTweaks_RodeTheBus";
    private static bool skipNextArrival;

    private static readonly AccessTools.FieldRef<Desert, TemporaryAnimatedSprite?> DesertDoor =
        AccessTools.FieldRefAccess<Desert, TemporaryAnimatedSprite?>("busDoor");
    private static readonly AccessTools.FieldRef<Desert, Vector2> DesertPosition =
        AccessTools.FieldRefAccess<Desert, Vector2>("busPosition");
    private static readonly AccessTools.FieldRef<Desert, Vector2> DesertMotion =
        AccessTools.FieldRefAccess<Desert, Vector2>("busMotion");
    private static readonly AccessTools.FieldRef<BusStop, TemporaryAnimatedSprite?> BusDoor =
        AccessTools.FieldRefAccess<BusStop, TemporaryAnimatedSprite?>("busDoor");

    public static void Apply(Harmony harmony)
    {
        TryPatch(harmony, typeof(BusStop), nameof(BusStop.answerDialogue), nameof(BusAnswerPrefix));
        TryPatch(harmony, typeof(Desert), nameof(Desert.answerDialogue), nameof(DesertAnswerPrefix));
        TryPatch(harmony, typeof(BusStop), "busLeftToDesert", nameof(BusLeftPostfix), prefix: false);
        TryPatch(harmony, typeof(Desert), "resetLocalState", nameof(DesertArrivedPostfix), prefix: false);
        TryPatch(harmony, typeof(BusStop), "resetLocalState", nameof(BusArrivedPostfix), prefix: false);
        TryPatch(harmony, typeof(BoatTunnel), nameof(BoatTunnel.StartDeparture), nameof(BoatDepartPrefix));
        TryPatch(harmony, typeof(IslandSouth), nameof(IslandSouth.Depart), nameof(IslandDepartPrefix));
    }

    private static void TryPatch(Harmony harmony, Type type, string methodName, string patchName, bool prefix = true)
    {
        try
        {
            var original = AccessTools.Method(type, methodName);
            if (original == null)
            {
                ModEntry.Log($"Fast transit could not find {type.Name}.{methodName}.", LogLevel.Warn);
                return;
            }

            var patch = new HarmonyMethod(typeof(FastTransit), patchName);
            if (prefix)
                harmony.Patch(original, prefix: patch);
            else
                harmony.Patch(original, postfix: patch);
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Fast transit patch for {type.Name}.{methodName} failed.\n{ex}", LogLevel.Warn);
        }
    }

    private static bool Active() => ModEntry.Config.Enabled && ModEntry.Config.EnableFastTransit;

    private static bool SeenBus() =>
        Game1.player.mailReceived.Contains(BusMail) || Game1.player.mailReceived.Contains(LegacyBusMail);

    private static bool BusAnswerPrefix(BusStop __instance, Response answer, ref bool __result)
    {
        if (!Active() || !SeenBus() || !IsYes(__instance, answer, "Bus"))
            return true;

        NPC pam = Game1.getCharacterFromName("Pam");
        if (!Game1.netWorldState.Value.canDriveYourselfToday.Value && (!__instance.characters.Contains(pam) || pam.TilePoint.X != 21 || pam.TilePoint.Y != 10))
        {
            Game1.drawObjectDialogue(Game1.content.LoadString("Strings\\Locations:BusStop_NoDriver"));
            __result = true;
            return false;
        }

        if (Game1.player.Money < __instance.TicketPrice)
        {
            Game1.drawObjectDialogue(Game1.content.LoadString("Strings\\Locations:BusStop_NotEnoughMoneyForTicket"));
            __result = true;
            return false;
        }

        Game1.player.Money -= __instance.TicketPrice;
        Desert.warpedToDesert = false;
        skipNextArrival = true;
        Game1.warpFarmer("Desert", 16, 24, true);
        __result = true;
        return false;
    }

    private static bool DesertAnswerPrefix(Desert __instance, Response answer, ref bool __result)
    {
        if (!Active() || !SeenBus() || !IsYes(__instance, answer, "DesertBus"))
            return true;

        skipNextArrival = true;
        Game1.warpFarmer("BusStop", 22, 10, true);
        __result = true;
        return false;
    }

    private static void BusLeftPostfix()
    {
        Game1.player?.mailReceived.Add(BusMail);
    }

    /// <summary>
    /// A fast warp lands on the same tile the real bus uses, so the desert starts the arrival drive.
    /// Park the bus and step the player out. The first ride never sets the flag, so that arrival still plays.
    /// </summary>
    private static void DesertArrivedPostfix(Desert __instance)
    {
        if (!skipNextArrival)
            return;
        skipNextArrival = false;
        if (!__instance.drivingBack)
            return;

        Vector2 position = new Vector2(17f, 24f) * 64f;
        __instance.drivingOff = false;
        __instance.drivingBack = false;
        __instance.leaving = false;
        DesertMotion(__instance) = Vector2.Zero;
        DesertPosition(__instance) = position;
        DesertDoor(__instance) = ParkedDoor(position);
        StepOff(__instance, new Vector2(18f, 27f) * 64f);
    }

    /// <summary>Same arrival drive, on the valley side, after a fast ride home.</summary>
    private static void BusArrivedPostfix(BusStop __instance)
    {
        if (!skipNextArrival)
            return;
        skipNextArrival = false;
        if (!__instance.drivingBack)
            return;

        Vector2 position = new Vector2(21f, 6f) * 64f;
        __instance.drivingOff = false;
        __instance.drivingBack = false;
        __instance.leaving = false;
        __instance.busMotion = Vector2.Zero;
        __instance.busPosition = position;
        BusDoor(__instance) = ParkedDoor(position);
        StepOff(__instance, null);
    }

    private static TemporaryAnimatedSprite ParkedDoor(Vector2 busPosition)
    {
        return new TemporaryAnimatedSprite("LooseSprites\\Cursors", new Rectangle(288, 1311, 16, 38), busPosition + new Vector2(16f, 26f) * 4f, flipped: false, 0f, Color.White)
        {
            interval = 999999f,
            animationLength = 6,
            holdLastFrame = true,
            layerDepth = (busPosition.Y + 192f) / 10000f + 1E-05f,
            scale = 4f
        };
    }

    private static void StepOff(GameLocation location, Vector2? stand)
    {
        Game1.displayFarmer = true;
        Game1.freezeControls = false;
        Game1.viewportFreeze = false;
        if (stand.HasValue)
            Game1.player.Position = stand.Value;
        location.lastTouchActionLocation = Game1.player.Tile;
        Game1.player.freezePause = 0;
        Game1.player.forceCanMove();
        Game1.player.faceDirection(2);
        Game1.changeMusicTrack("none", track_interruptable: true);
        if (Game1.currentLocation != null)
            GameLocation.HandleMusicChange(null, Game1.currentLocation);
    }

    private static bool BoatDepartPrefix()
    {
        if (!Active())
            return true;
        if (Game1.stats.Get("boatRidesToIsland") == 0 || !Game1.player.hasOrWillReceiveMail("seenBoatJourney"))
            return true;

        Game1.stats.Increment("boatRidesToIsland");
        Game1.warpFarmer("IslandSouth", 21, 43, 0);
        return false;
    }

    private static bool IslandDepartPrefix()
    {
        if (!Active())
            return true;

        string festival = Game1.whereIsTodaysFest;
        if (festival == "Beach")
            Game1.warpFarmer("Town", 54, 109, 0);
        else if (festival == "Town")
            Game1.warpFarmer("BusStop", 43, 23, 3);
        else
            Game1.warpFarmer("BoatTunnel", 6, 9, 2);
        return false;
    }

    private static bool IsYes(GameLocation location, Response answer, string key)
    {
        if (location.lastQuestionKey == null || location.afterQuestion != null || answer == null)
            return false;
        string question = ArgUtility.SplitBySpaceAndGet(location.lastQuestionKey, 0) + "_" + answer.responseKey;
        return question.Equals(key + "_Yes", StringComparison.Ordinal);
    }
}

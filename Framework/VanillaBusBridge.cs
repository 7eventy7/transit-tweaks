using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Menus;
using TransitTweaks.Menu;

namespace TransitTweaks.Framework;

/// <summary>
/// Vanilla desert bus is a yes/no ticket, not a minecart network. When Central Station is
/// installed it owns the bus, and this hook stays out of the way.
/// </summary>
internal static class VanillaBusBridge
{
    private static readonly HashSet<string> TravelKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Bus",
        "ReturnBus",
        "ExitBus",
        "DesertBus",
        "BusTicket"
    };

    public static void OnQuestionCreated(GameLocation location)
    {
        if (!ModEntry.Config.Enabled || location == null)
            return;
        if (ModEntry.Instance.Helper.ModRegistry.IsLoaded("Pathoschild.CentralStation"))
            return;
        if (location is not BusStop && location is not Desert)
            return;

        if (Game1.activeClickableMenu is not DialogueBox)
            return;

        string? key = location.lastQuestionKey;
        if (string.IsNullOrEmpty(key) || !TravelKeys.Contains(key))
            return;

        bool toDesert = location is BusStop;
        string label = DisplayName(toDesert ? "Desert" : "BusStop") ?? (toDesert ? "Calico Desert" : "Bus Stop");
        int price = toDesert ? 500 : 0;
        string capturedKey = key;
        var capturedAfter = location.afterQuestion;
        GameLocation where = location;

        var stop = new TransitStop
        {
            Label = label,
            Price = price,
            Available = true,
            Travel = () =>
            {
                where.lastQuestionKey = capturedKey;
                where.afterQuestion = capturedAfter;
                where.answerDialogue(new Response("Yes", "Yes"));
            }
        };

        string title = Game1.content.LoadString("Strings\\Locations:MineCart_ChooseDestination");
        MenuOpener.Queue(new TransitMenu(title, new List<TransitRow> { new() { Stops = new List<TransitStop> { stop } } }));
        ModEntry.Log($"Replaced the vanilla bus prompt '{key}' with the transit row.", LogLevel.Trace);
    }

    private static string? DisplayName(string locationName)
    {
        try
        {
            string? name = Game1.getLocationFromName(locationName)?.DisplayName;
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
        catch
        {
            return null;
        }
    }
}

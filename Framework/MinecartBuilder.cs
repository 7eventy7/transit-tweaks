using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.GameData.Minecarts;
using StardewValley.TokenizableStrings;
using TransitTweaks.Menu;

namespace TransitTweaks.Framework;

/// <summary>
/// Builds one minecart network. The network id that opened the menu is the only network shown.
/// </summary>
internal static class MinecartBuilder
{
    private const double HereRadiusSquared = 50; // about seven tiles, same search the auto-find menu uses

    public static bool TryQueue(GameLocation location, string? networkId, string? excludeDestinationId)
    {
        if (!TryBuild(location, networkId, excludeDestinationId, out TransitMenu? menu) || menu == null)
            return false;
        MenuOpener.Queue(menu);
        return true;
    }

    public static bool TryBuild(GameLocation location, string? networkId, string? excludeDestinationId, out TransitMenu? menu)
    {
        menu = null;
        if (!ModEntry.Config.Enabled || location == null || string.IsNullOrWhiteSpace(networkId))
            return false;
        if (Game1.player.mount != null && !ModEntry.Config.AllowMountedMinecarts)
            return false;

        Dictionary<string, MinecartNetworkData> networks = DataLoader.Minecarts(Game1.content);
        if (!networks.TryGetValue(networkId, out MinecartNetworkData? network) || network?.Destinations == null)
            return false;

        bool networkOpen = GameStateQuery.CheckConditions(network.UnlockCondition, location);
        if (!networkOpen && !ModEntry.Config.ShowUnavailableDestinations)
            return false;

        string? lockedReason = networkOpen
            ? null
            : TokenParser.ParseText(network.LockedMessage) ?? Game1.content.LoadString("Strings\\Locations:MineCart_OutOfOrder");

        var destinations = new List<MinecartDestinationData>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (MinecartDestinationData? destination in network.Destinations)
        {
            if (destination == null || string.IsNullOrWhiteSpace(destination.Id) || string.IsNullOrWhiteSpace(destination.TargetLocation))
                continue;
            if (!seen.Add(destination.Id))
                continue;
            destinations.Add(destination);
        }

        try
        {
            AddBuiltCarts(destinations, seen, networkId);
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Built minecart scan failed: {ex.Message}");
        }

        string? hereId = FindHere(destinations, location, excludeDestinationId);
        var stops = new List<TransitStop>();
        foreach (MinecartDestinationData destination in destinations)
        {
            bool condition = GameStateQuery.CheckConditions(destination.Condition, location);
            bool available = networkOpen && condition;
            bool here = hereId != null && string.Equals(destination.Id, hereId, StringComparison.OrdinalIgnoreCase);
            if (here && !ModEntry.Config.ShowCurrentDestination)
                continue;
            if (!available && !here && !ModEntry.Config.ShowUnavailableDestinations)
                continue;

            string? parsed = TokenParser.ParseText(destination.DisplayName);
            string label = string.IsNullOrWhiteSpace(parsed) ? destination.TargetLocation : parsed;
            MinecartDestinationData captured = destination;
            int price = Math.Max(0, destination.Price);
            stops.Add(new TransitStop
            {
                Label = label,
                Price = price,
                IsHere = here,
                Available = available && !here,
                UnavailableReason = here
                    ? null
                    : lockedReason ?? ModEntry.T("menu.unavailable"),
                Travel = available && !here
                    ? () => Travel(location, captured, price)
                    : null
            });
        }

        if (stops.Count == 0)
            return false;

        string title = TokenParser.ParseText(network.ChooseDestinationMessage)
            ?? Game1.content.LoadString("Strings\\Locations:MineCart_ChooseDestination");
        menu = new TransitMenu(title, new List<TransitRow> { new() { Stops = stops } });
        ModEntry.Log($"Minecart network '{networkId}': {stops.Count} stop(s), current '{hereId ?? "none"}'.");
        return true;
    }

    /// <summary>
    /// The tile action's exclude id wins when it belongs to this network. Otherwise the nearest
    /// stop in this network that targets where the player is standing is "you are here".
    /// </summary>
    private static string? FindHere(List<MinecartDestinationData> destinations, GameLocation location, string? excludeDestinationId)
    {
        if (!string.IsNullOrWhiteSpace(excludeDestinationId))
        {
            foreach (MinecartDestinationData destination in destinations)
            {
                if (string.Equals(destination.Id, excludeDestinationId, StringComparison.OrdinalIgnoreCase))
                    return destination.Id;
            }
        }

        string? bestId = null;
        double best = double.MaxValue;
        Point player = Game1.player.TilePoint;
        foreach (MinecartDestinationData destination in destinations)
        {
            if (!SameLocation(destination.TargetLocation, location))
                continue;
            double distance = Math.Pow(destination.TargetTile.X - player.X, 2) + Math.Pow(destination.TargetTile.Y - player.Y, 2);
            if (distance < best)
            {
                best = distance;
                bestId = destination.Id;
            }
        }

        return bestId != null && best <= HereRadiusSquared ? bestId : null;
    }

    private static bool SameLocation(string? target, GameLocation location)
    {
        return string.Equals(target, location.Name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(target, location.NameOrUniqueName, StringComparison.OrdinalIgnoreCase);
    }

    private static void Travel(GameLocation location, MinecartDestinationData destination, int price)
    {
        if (price > 0)
        {
            if (Game1.player.Money < price)
            {
                Game1.drawObjectDialogue(Game1.content.LoadString("Strings\\UI:NotEnoughMoney1"));
                return;
            }

            Game1.player.Money -= price;
        }

        location.MinecartWarp(destination);
    }

    /// <summary>Player-built carts (Better Things and similar) are not in the data asset.</summary>
    private static void AddBuiltCarts(List<MinecartDestinationData> destinations, HashSet<string> seen, string networkId)
    {
        Utility.ForEachLocation(location =>
        {
            foreach (var building in location.buildings)
            {
                if (building.daysOfConstructionLeft.Value > 0)
                    continue;
                var data = building.GetData();
                if (data?.ActionTiles == null)
                    continue;

                foreach (var actionTile in data.ActionTiles)
                {
                    string[] parts = actionTile.Action?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
                    if (parts.Length == 0 || !string.Equals(parts[0], "MinecartTransport", StringComparison.OrdinalIgnoreCase))
                        continue;
                    string network = parts.Length > 1 ? parts[1] : "Default";
                    if (!string.Equals(network, networkId, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var arrival = new Point(building.tileX.Value + actionTile.Tile.X, building.tileY.Value + actionTile.Tile.Y + 1);
                    bool duplicate = destinations.Any(d =>
                        SameLocation(d.TargetLocation, location)
                        && Math.Abs(d.TargetTile.X - arrival.X) + Math.Abs(d.TargetTile.Y - arrival.Y) <= 6);
                    if (duplicate)
                        break;

                    string id = $"{ModEntry.Instance.ModManifest.UniqueID}_Built_{location.NameOrUniqueName}_{arrival.X}_{arrival.Y}";
                    if (!seen.Add(id))
                        break;

                    string label;
                    try
                    {
                        label = location.DisplayName;
                    }
                    catch
                    {
                        label = location.Name;
                    }

                    if (string.IsNullOrWhiteSpace(label))
                        label = location.Name;

                    destinations.Add(new MinecartDestinationData
                    {
                        Id = id,
                        DisplayName = label,
                        TargetLocation = location.NameOrUniqueName,
                        TargetTile = arrival,
                        TargetDirection = "down",
                        Price = 0
                    });
                    break;
                }
            }

            return true;
        });
    }
}

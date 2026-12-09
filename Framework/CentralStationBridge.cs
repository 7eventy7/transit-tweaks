using System.Collections;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TokenizableStrings;
using TransitTweaks.Menu;

namespace TransitTweaks.Framework;

/// <summary>
/// Central Station opens one combined paged list for every network on a ticket machine.
/// This keeps each flag (boat, bus, train) as its own row and still calls Central Station
/// to take the trip, so bus rides, the boat, and ticket prices stay vanilla to that mod.
/// </summary>
internal static class CentralStationBridge
{
    private static MethodInfo? OnPicked;

    public static void TryPatch(Harmony harmony)
    {
        Type? modType = AccessTools.TypeByName("Pathoschild.Stardew.CentralStation.ModEntry");
        if (modType == null)
        {
            ModEntry.Log("Central Station is not installed. Bus and train ticket machines stay on their own menus.");
            return;
        }

        MethodInfo? open = AccessTools.Method(modType, "OpenMenu");
        if (open == null)
        {
            string names = string.Join(", ", modType
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Select(m => m.Name)
                .Where(n => n.Contains("Menu", StringComparison.OrdinalIgnoreCase) || n.Contains("Ticket", StringComparison.OrdinalIgnoreCase))
                .Distinct());
            ModEntry.Log($"Central Station has no OpenMenu method. Ticket-related methods: {names}", LogLevel.Warn);
            return;
        }

        OnPicked = AccessTools.Method(modType, "OnDestinationPicked");
        harmony.Patch(open, prefix: new HarmonyMethod(typeof(CentralStationBridge), nameof(OpenMenuPrefix)));
        ModEntry.Log("Patched Central Station ticket menus. Each network is drawn as its own column.", LogLevel.Trace);
    }

    public static bool OpenMenuPrefix(object __instance, object[] __args)
    {
        try
        {
            if (!ModEntry.Config.Enabled)
                return true;
            if (__args.Length == 0 || __args[0] == null)
                return true;
            if (!TryBuild(__instance, __args[0], out TransitMenu? menu) || menu == null)
                return true;

            MenuOpener.Queue(menu);
            return false;
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Central Station menu failed, leaving its menu in place.\n{ex}", LogLevel.Error);
            return true;
        }
    }

    private static bool TryBuild(object mod, object networks, out TransitMenu? menu)
    {
        menu = null;
        object? stopManager = Unwrap(Reflect.Get(mod, "StopManager"));
        if (stopManager == null)
        {
            ModEntry.Log("Central Station's stop list was not ready, so its own menu was left in place.", LogLevel.Warn);
            return false;
        }

        if (OnPicked == null)
        {
            ModEntry.Log("Central Station's travel method was not found, so its own menu was left in place.", LogLevel.Warn);
            return false;
        }

        List<object> all = InvokeStops(stopManager, "GetStops", networks, null);
        List<object> available = InvokeStops(stopManager, "GetAvailableStops", networks);
        if (all.Count == 0)
            all = available;

        var availableIds = new HashSet<string>(available.Select(IdOf).Where(id => id.Length > 0), StringComparer.OrdinalIgnoreCase);
        bool combined = SplitFlags(networks).Count > 1;
        bool showLocked = ModEntry.Config.ShowUnavailableDestinations;
        var ordered = new List<object>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (object stop in all)
        {
            if (!Overlaps(stop, networks))
                continue;
            string id = IdOf(stop);
            if (id.Length == 0 || !seen.Add(id))
                continue;
            // The station you are standing in is not a destination. This also drops the
            // Central Station line from its own menu, where that stop used to repeat under every network.
            if (SameMap(Reflect.Get(stop, "ToLocation") as string))
                continue;
            ordered.Add(stop);
        }

        ordered.Sort((a, b) =>
        {
            int rank = Rank(IdOf(a)).CompareTo(Rank(IdOf(b)));
            if (rank != 0)
                return rank;
            return string.Compare(LabelOf(a, combined), LabelOf(b, combined), StringComparison.OrdinalIgnoreCase);
        });

        var stops = new List<TransitStop>();
        foreach (object stop in ordered)
        {
            string id = IdOf(stop);
            string label = LabelOf(stop, combined);
            if (string.IsNullOrWhiteSpace(label))
                label = id;

            bool availableStop = availableIds.Contains(id);
            if (!availableStop && !showLocked)
                continue;

            object capturedStop = stop;
            object capturedNetworks = networks;
            stops.Add(new TransitStop
            {
                Label = label,
                Price = PriceOf(stop),
                IsHere = false,
                Available = availableStop,
                UnavailableReason = availableStop ? null : ModEntry.T("menu.unavailable"),
                Travel = availableStop
                    ? () => OnPicked.Invoke(mod, new[] { capturedStop, capturedNetworks })
                    : null
            });
        }

        var rows = new List<TransitRow>();
        if (stops.Count > 0)
            rows.Add(new TransitRow { Stops = stops });

        if (rows.Count == 0)
        {
            ModEntry.Log("Central Station returned no stops for this ticket machine.", LogLevel.Trace);
            return false;
        }

        string title = Game1.content.LoadString("Strings\\Locations:MineCart_ChooseDestination");
        menu = new TransitMenu(title, rows);
        ModEntry.Log($"Central Station menu: {stops.Count} stop(s), one list.");
        return true;
    }

    /// <summary>Central Station keeps its stop manager in a Lazy field. The menu methods live on the value inside it.</summary>
    private static object? Unwrap(object? value)
    {
        if (value == null)
            return null;

        Type type = value.GetType();
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Lazy<>))
            return type.GetProperty("Value")?.GetValue(value);

        return value;
    }

    private static List<object> InvokeStops(object stopManager, string method, params object?[] args)
    {
        var stops = new List<object>();
        MethodInfo? info = AccessTools.Method(stopManager.GetType(), method);
        if (info == null)
        {
            ModEntry.Log($"Central Station has no {method} method on {stopManager.GetType().Name}.", LogLevel.Warn);
            return stops;
        }

        try
        {
            if (info.Invoke(stopManager, args) is IEnumerable items)
            {
                foreach (object? stop in items)
                {
                    if (stop != null)
                        stops.Add(stop);
                }
            }
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Central Station {method} failed.\n{ex.InnerException ?? ex}", LogLevel.Warn);
        }

        return stops;
    }

    /// <summary>Same order Central Station uses: the station itself, then the vanilla stops, then everything else.</summary>
    private static int Rank(string id)
    {
        if (id.Equals("Pathoschild.CentralStation_CentralStation", StringComparison.OrdinalIgnoreCase))
            return 0;
        if (id.Equals("Pathoschild.CentralStation_BoatTunnel", StringComparison.OrdinalIgnoreCase)
            || id.Equals("Pathoschild.CentralStation_BusStop", StringComparison.OrdinalIgnoreCase)
            || id.Equals("Pathoschild.CentralStation_Railroad", StringComparison.OrdinalIgnoreCase))
            return 1;
        return 2;
    }

    private static string HeadingFor(object flag)
    {
        string name = flag.ToString() ?? "";
        string key = "network." + name;
        string translated = ModEntry.T(key);
        return translated == key ? name : translated;
    }

    private static List<object> SplitFlags(object flags)
    {
        var list = new List<object>();
        Type type = flags.GetType();
        if (!type.IsEnum)
            return list;

        int mask = Convert.ToInt32(flags);
        foreach (object value in Enum.GetValues(type))
        {
            int bit = Convert.ToInt32(value);
            if (bit == 0 || (bit & (bit - 1)) != 0)
                continue;
            if ((mask & bit) != 0)
                list.Add(value);
        }

        return list;
    }

    private static bool Overlaps(object stop, object flags)
    {
        object? network = Reflect.Get(stop, "Network");
        if (network == null)
            return false;
        try
        {
            int stopMask = Convert.ToInt32(network);
            int opened = Convert.ToInt32(flags);
            return opened != 0 && (stopMask & opened) != 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool OnNetwork(object stop, object flag)
    {
        object? network = Reflect.Get(stop, "Network");
        if (network == null)
            return false;
        try
        {
            int stopMask = Convert.ToInt32(network);
            int rowBit = Convert.ToInt32(flag);
            return rowBit != 0 && (stopMask & rowBit) == rowBit;
        }
        catch
        {
            return false;
        }
    }

    private static string IdOf(object stop) => Reflect.Get(stop, "Id") as string ?? "";

    private static int PriceOf(object stop)
    {
        object? cost = Reflect.Get(stop, "Cost") ?? Reflect.Get(stop, "Price");
        if (cost == null)
            return 0;
        try
        {
            return Math.Max(0, Convert.ToInt32(cost));
        }
        catch
        {
            return 0;
        }
    }

    private static string LabelOf(object stop, bool combined)
    {
        if (combined)
        {
            string fromList = ReadLabel(Reflect.Get(stop, "DisplayNameInCombinedLists"));
            if (!string.IsNullOrWhiteSpace(fromList))
                return TokenParser.ParseText(fromList) ?? fromList;
        }

        string text = ReadLabel(Reflect.Get(stop, "DisplayName"));
        if (string.IsNullOrWhiteSpace(text))
            text = IdOf(stop);
        return TokenParser.ParseText(text) ?? text;
    }

    private static string ReadLabel(object? raw)
    {
        return raw switch
        {
            Func<string> provider => CallLabel(provider),
            string value => value,
            _ => ""
        };
    }

    private static string CallLabel(Func<string> provider)
    {
        try
        {
            return provider() ?? "";
        }
        catch
        {
            return "";
        }
    }

    private static bool SameMap(string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
            return false;
        GameLocation here = Game1.currentLocation;
        return string.Equals(target, here.Name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(target, here.NameOrUniqueName, StringComparison.OrdinalIgnoreCase);
    }

}

internal static class Reflect
{
    public static object? Get(object target, string name)
    {
        const BindingFlags binding = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (Type? type = target.GetType(); type != null; type = type.BaseType)
        {
            PropertyInfo? property = type.GetProperty(name, binding);
            if (property != null)
                return property.GetValue(target);
            FieldInfo? field = type.GetField(name, binding);
            if (field != null)
                return field.GetValue(target);
        }

        return null;
    }
}

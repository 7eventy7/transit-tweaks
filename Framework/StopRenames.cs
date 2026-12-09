namespace TransitTweaks.Framework;

/// <summary>One exact stop-name swap. An empty find, or a find that matches nothing, is ignored.</summary>
public sealed class NameSwap
{
    public string Find { get; set; } = "";
    public string Replace { get; set; } = "";
}

/// <summary>Rewrites a stop's full label, including the area in front of the dash.</summary>
internal static class StopRenames
{
    /// <summary>The old config always saved exactly this many slots.</summary>
    private const int LegacySlots = 10;

    public static List<NameSwap> Empty() => new();

    /// <summary>Drop the blank padding from a config saved by the old ten fields.</summary>
    public static void Migrate(List<NameSwap>? renames)
    {
        if (renames == null)
            return;
        renames.RemoveAll(swap => swap == null);
        if (renames.Count != LegacySlots)
            return;
        renames.RemoveAll(swap => string.IsNullOrWhiteSpace(swap.Find) && string.IsNullOrWhiteSpace(swap.Replace));
    }

    /// <summary>The first exact match wins. Anything that does not match is returned unchanged.</summary>
    public static string Apply(string label)
    {
        if (string.IsNullOrEmpty(label))
            return label;

        List<NameSwap>? renames = ModEntry.Config.Renames;
        if (renames == null)
            return label;

        string trimmed = label.Trim();
        foreach (NameSwap swap in renames)
        {
            if (swap == null || string.IsNullOrWhiteSpace(swap.Find) || string.IsNullOrWhiteSpace(swap.Replace))
                continue;
            if (string.Equals(trimmed, swap.Find.Trim(), StringComparison.Ordinal))
                return swap.Replace.Trim();
        }

        return label;
    }
}

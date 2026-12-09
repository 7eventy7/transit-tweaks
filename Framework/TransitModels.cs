namespace TransitTweaks.Framework;

/// <summary>One destination button. Travel is null when the stop cannot be used.</summary>
internal sealed class TransitStop
{
    public string Label { get; init; } = "";
    public int Price { get; init; }
    public bool IsHere { get; init; }
    public bool Available { get; init; } = true;
    public string? UnavailableReason { get; init; }
    public Action? Travel { get; init; }

    public bool CanTravel => Available && !IsHere && Travel != null;
}

/// <summary>One network, drawn as its own column. A menu never merges these into one list or into tabs.</summary>
internal sealed class TransitRow
{
    public string? Heading { get; init; }
    public List<TransitStop> Stops { get; init; } = new();
}

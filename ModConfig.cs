using StardewModdingAPI.Utilities;
using TransitTweaks.Framework;

namespace TransitTweaks;

public class ModConfig
{
    /// <summary>Replace transit menus. Off leaves minecarts, the bus, and Central Station alone.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Draw a PNG from assets/TransitTweaks when its file name matches the stop text.</summary>
    public bool EnableIcons { get; set; } = true;

    /// <summary>Show the area after the stop name. Stops without one are tagged Stardew Valley.</summary>
    public bool EnableAreaTags { get; set; } = true;

    /// <summary>Draw the faint line between stops.</summary>
    public bool ShowSeparators { get; set; } = true;

    /// <summary>Skip the repeat bus and boat ride cutscenes. The first ride of each still plays.</summary>
    public bool EnableFastTransit { get; set; } = true;

    /// <summary>Open transit while riding. The horse stays behind when the player actually leaves.</summary>
    public bool AllowMountedMinecarts { get; set; }

    /// <summary>Who draws the minecart list. Auto, TransitTweaks, or LeaveMinecarts.</summary>
    public string MinecartMenuOwner { get; set; } = "Auto";

    /// <summary>Stops shown before the list scrolls. Clamped to 3–25.</summary>
    public int MaxVisibleStops
    {
        get => maxVisibleStops;
        set => maxVisibleStops = Math.Clamp(value, 3, 25);
    }

    /// <summary>Vanilla pins the destination box to the bottom. Centered pins it in the middle.</summary>
    public string MenuStyle { get; set; } = "Vanilla";

    /// <summary>The stop you are standing at stays in the list, grayed out. Off hides it.</summary>
    public bool ShowCurrentDestination { get; set; } = true;

    /// <summary>Locked stops stay in the list as disabled lines. Off hides them.</summary>
    public bool ShowUnavailableDestinations { get; set; } = false;

    /// <summary>Next stop. With nothing selected, lands on the bottom (last) stop.</summary>
    public KeybindList NextStopKeys { get; set; } = KeybindList.Parse("Right, Down, DPadRight, DPadDown");

    /// <summary>Previous stop. With nothing selected, lands on the top (first) stop.</summary>
    public KeybindList PreviousStopKeys { get; set; } = KeybindList.Parse("Left, Up, DPadLeft, DPadUp");

    /// <summary>Travel to the selected stop. No second purchase confirmation.</summary>
    public KeybindList ConfirmKeys { get; set; } = KeybindList.Parse("Enter, Space, ControllerA");

    /// <summary>Close the menu.</summary>
    public KeybindList CloseKeys { get; set; } = KeybindList.Parse("Escape, ControllerB");

    /// <summary>Exact full stop names to rewrite, including the area before the dash.</summary>
    public List<NameSwap> Renames { get; set; } = StopRenames.Empty();

    public bool IsCentered =>
        string.Equals(MenuStyle, "Centered", StringComparison.OrdinalIgnoreCase);

    private int maxVisibleStops = 8;
}

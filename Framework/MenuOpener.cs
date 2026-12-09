using StardewModdingAPI;
using StardewValley;
using TransitTweaks.Menu;

namespace TransitTweaks.Framework;

/// <summary>
/// Opens the menu on the next tick. Replacing a dialogue in the same call that created it
/// can leave the old box up, so minecart and bus hooks queue the menu instead.
/// </summary>
internal static class MenuOpener
{
    private static TransitMenu? Pending;

    public static void Queue(TransitMenu menu)
    {
        Pending = menu;
    }

    public static void OnUpdate()
    {
        TransitMenu? menu = Pending;
        if (menu == null)
            return;
        Pending = null;

        try
        {
            if (Game1.activeClickableMenu != null)
            {
                Game1.activeClickableMenu.exitThisMenuNoSound();
                Game1.dialogueUp = false;
            }

            Game1.dialogueUp = false;
            Game1.player.Halt();
            Game1.activeClickableMenu = menu;
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Couldn't open the transit menu.\n{ex}", LogLevel.Error);
        }
    }
}

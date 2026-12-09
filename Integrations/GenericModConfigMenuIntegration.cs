using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using TransitTweaks.Framework;
using TransitTweaks.Menu;

namespace TransitTweaks.Integrations;

internal static class GenericModConfigMenuIntegration
{
    public static void Register(ModEntry mod, ModConfig config, Action save)
    {
        var api = mod.Helper.ModRegistry.GetApi<IGenericModConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (api == null)
            return;

        try
        {
            api.Unregister(mod.ModManifest);
        }
        catch
        {
            // First launch has nothing to remove.
        }

        api.Register(
            mod.ModManifest,
            reset: () =>
            {
                CopyDefaults(config);
                MinecartOwnership.Apply();
            },
            save: () =>
            {
                save();
                MinecartOwnership.Apply();
            });

        Texture2D logo = Logo();
        api.AddImage(mod.ModManifest, () => logo, new Rectangle(0, 0, logo.Width, logo.Height), 2);

        api.AddBoolOption(
            mod.ModManifest,
            () => config.Enabled,
            value => config.Enabled = value,
            () => ModEntry.T("config.enabled.name"),
            () => ModEntry.T("config.enabled.description"));

        config.Renames ??= StopRenames.Empty();

        AddPage(api, mod.ModManifest, "menu", "config.section.menu", "config.section.menu.note", () =>
        {
            api.AddTextOption(
                mod.ModManifest,
                () => config.IsCentered ? "Centered" : "Vanilla",
                value => config.MenuStyle = value,
                () => ModEntry.T("config.style.name"),
                () => ModEntry.T("config.style.description"),
                new[] { "Vanilla", "Centered" },
                value => ModEntry.T("config.style." + value));
            api.AddTextOption(
                mod.ModManifest,
                () => MinecartOwnership.Normalize(config.MinecartMenuOwner),
                value =>
                {
                    config.MinecartMenuOwner = value;
                    MinecartOwnership.Apply();
                },
                () => ModEntry.T("config.owner.name"),
                () => ModEntry.T("config.owner.description"),
                new[] { "Auto", "TransitTweaks", "LeaveMinecarts" },
                value => ModEntry.T("config.owner." + value));
            api.AddNumberOption(
                mod.ModManifest,
                () => config.MaxVisibleStops,
                value => config.MaxVisibleStops = value,
                () => ModEntry.T("config.cap.name"),
                () => ModEntry.T("config.cap.description"),
                3,
                25);
            api.AddBoolOption(
                mod.ModManifest,
                () => config.EnableIcons,
                value => config.EnableIcons = value,
                () => ModEntry.T("config.icons.name"),
                () => ModEntry.T("config.icons.description"));
            api.AddBoolOption(
                mod.ModManifest,
                () => config.EnableAreaTags,
                value => config.EnableAreaTags = value,
                () => ModEntry.T("config.areas.name"),
                () => ModEntry.T("config.areas.description"));
            api.AddBoolOption(
                mod.ModManifest,
                () => config.ShowSeparators,
                value => config.ShowSeparators = value,
                () => ModEntry.T("config.separators.name"),
                () => ModEntry.T("config.separators.description"));
            api.AddBoolOption(
                mod.ModManifest,
                () => config.ShowCurrentDestination,
                value => config.ShowCurrentDestination = value,
                () => ModEntry.T("config.here.name"),
                () => ModEntry.T("config.here.description"));
            api.AddBoolOption(
                mod.ModManifest,
                () => config.ShowUnavailableDestinations,
                value => config.ShowUnavailableDestinations = value,
                () => ModEntry.T("config.unavailable.name"),
                () => ModEntry.T("config.unavailable.description"));
        });

        AddPage(api, mod.ModManifest, "travel", "config.section.travel", "config.section.travel.note", () =>
        {
            api.AddBoolOption(
                mod.ModManifest,
                () => config.EnableFastTransit,
                value => config.EnableFastTransit = value,
                () => ModEntry.T("config.fast.name"),
                () => ModEntry.T("config.fast.description"));
            api.AddBoolOption(
                mod.ModManifest,
                () => config.AllowMountedMinecarts,
                value => config.AllowMountedMinecarts = value,
                () => ModEntry.T("config.mount.name"),
                () => ModEntry.T("config.mount.description"));
        });

        AddPage(api, mod.ModManifest, "hotkeys", "config.section.hotkeys", "config.hotkeys.note", () =>
        {
            api.AddKeybindList(
                mod.ModManifest,
                () => config.NextStopKeys,
                value => config.NextStopKeys = value,
                () => ModEntry.T("config.next.name"),
                () => ModEntry.T("config.next.description"));
            api.AddKeybindList(
                mod.ModManifest,
                () => config.PreviousStopKeys,
                value => config.PreviousStopKeys = value,
                () => ModEntry.T("config.previous.name"),
                () => ModEntry.T("config.previous.description"));
            api.AddKeybindList(
                mod.ModManifest,
                () => config.ConfirmKeys,
                value => config.ConfirmKeys = value,
                () => ModEntry.T("config.confirm.name"),
                () => ModEntry.T("config.confirm.description"));
            api.AddKeybindList(
                mod.ModManifest,
                () => config.CloseKeys,
                value => config.CloseKeys = value,
                () => ModEntry.T("config.close.name"),
                () => ModEntry.T("config.close.description"));
        });

        api.AddPage(mod.ModManifest, "");
        api.AddPageLink(
            mod.ModManifest,
            "renames",
            () => ModEntry.T("config.section.renames"),
            () => ModEntry.T("config.rename.description"));
        api.AddParagraph(mod.ModManifest, () => ModEntry.T("config.rename.description"));
        api.AddPage(mod.ModManifest, "renames", () => ModEntry.T("config.section.renames"));
        api.AddComplexOption(
            mod.ModManifest,
            () => "",
            (_, _) => { },
            beforeMenuOpened: RenameEditorMenu.Remember,
            height: () => 0);
    }

    private static void AddPage(IGenericModConfigMenuApi api, IManifest manifest, string pageId, string titleKey, string noteKey, Action fill)
    {
        api.AddPage(manifest, "");
        api.AddPageLink(manifest, pageId, () => ModEntry.T(titleKey), () => ModEntry.T(noteKey));
        api.AddParagraph(manifest, () => ModEntry.T(noteKey));
        api.AddPage(manifest, pageId, () => ModEntry.T(titleKey));
        api.AddParagraph(manifest, () => ModEntry.T(noteKey));
        fill();
    }

    private static Texture2D? logo;

    private static Texture2D Logo()
    {
        if (logo == null || logo.IsDisposed)
            logo = ModEntry.Instance.Helper.ModContent.Load<Texture2D>("assets/TransitTweaks/Extras/Config Logo.png");
        return logo;
    }

    private static void CopyDefaults(ModConfig config)
    {
        ModConfig fresh = new();
        config.Enabled = fresh.Enabled;
        config.EnableIcons = fresh.EnableIcons;
        config.EnableAreaTags = fresh.EnableAreaTags;
        config.ShowSeparators = fresh.ShowSeparators;
        config.EnableFastTransit = fresh.EnableFastTransit;
        config.AllowMountedMinecarts = fresh.AllowMountedMinecarts;
        config.MinecartMenuOwner = fresh.MinecartMenuOwner;
        config.MaxVisibleStops = fresh.MaxVisibleStops;
        config.MenuStyle = fresh.MenuStyle;
        config.ShowCurrentDestination = fresh.ShowCurrentDestination;
        config.ShowUnavailableDestinations = fresh.ShowUnavailableDestinations;
        config.NextStopKeys = fresh.NextStopKeys;
        config.PreviousStopKeys = fresh.PreviousStopKeys;
        config.ConfirmKeys = fresh.ConfirmKeys;
        config.CloseKeys = fresh.CloseKeys;
        config.Renames = StopRenames.Empty();
    }
}

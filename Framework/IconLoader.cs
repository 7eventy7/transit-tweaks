using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace TransitTweaks.Framework;

/// <summary>
/// Loads stop icons from assets/TransitTweaks. A file is used only when its name,
/// including spaces and capitals, matches the stop text plus ".png".
/// </summary>
internal static class IconLoader
{
    private static readonly Dictionary<string, string> Files = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, Texture2D> Textures = new(StringComparer.Ordinal);
    private static readonly Dictionary<Texture2D, Texture2D> Silhouettes = new();

    public static void Refresh()
    {
        Files.Clear();
        string dir = Path.Combine(ModEntry.Instance.Helper.DirectoryPath, "assets", "TransitTweaks");
        if (!Directory.Exists(dir))
            return;

        foreach (string path in Directory.EnumerateFiles(dir))
        {
            string name = Path.GetFileName(path);
            if (!name.EndsWith(".png", StringComparison.Ordinal))
                continue;
            Files[name] = path;
        }
    }

    /// <summary>Marker for the stop you are standing at. Always loaded, even when stop icons are off.</summary>
    public static Texture2D? HereMarker() => Indicator("Current Stop.png");

    /// <summary>Marker for a destination that cannot be chosen yet.</summary>
    public static Texture2D? UnavailableMarker() => Indicator("Inactive Stop.png");

    private static Texture2D? Indicator(string fileName)
    {
        string path = Path.Combine(ModEntry.Instance.Helper.DirectoryPath, "assets", "TransitTweaks", "Extras", fileName);
        if (Textures.TryGetValue(path, out Texture2D? cached))
            return cached;
        if (!File.Exists(path))
            return null;

        try
        {
            using FileStream stream = File.OpenRead(path);
            Texture2D texture = Texture2D.FromStream(Game1.graphics.GraphicsDevice, stream);
            Premultiply(texture);
            Textures[path] = texture;
            return texture;
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Couldn't load indicator '{fileName}': {ex.Message}", StardewModdingAPI.LogLevel.Warn);
            return null;
        }
    }

    /// <summary>
    /// Exact name first, then the stop after the dash, then the area, then Default Stop.png.
    /// </summary>
    public static Texture2D? ForLabel(string label)
    {
        if (!ModEntry.Config.EnableIcons || string.IsNullOrWhiteSpace(label))
            return null;

        Parts(label, out string name, out string area);
        foreach (string candidate in new[] { label, name, area, "Default Stop" })
        {
            Texture2D? texture = TryFile(candidate);
            if (texture != null)
                return texture;
        }

        return null;
    }

    /// <summary>The words before a dash are the area. A name with no dash belongs to Stardew Valley.</summary>
    public static void Parts(string label, out string name, out string area)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            name = label;
            area = "";
            return;
        }

        int dash = label.IndexOf('-');
        if (dash < 0)
        {
            name = label.Trim();
            area = "Stardew Valley";
            return;
        }

        area = label[..dash].Trim();
        name = label[(dash + 1)..].Trim();
        if (name.Length == 0 || area.Length == 0)
        {
            name = label.Trim();
            area = "Stardew Valley";
        }
    }

    private static Texture2D? TryFile(string label)
    {
        if (string.IsNullOrWhiteSpace(label) || label.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;

        string fileName = label + ".png";
        if (!Files.TryGetValue(fileName, out string? path))
            return null;
        if (Textures.TryGetValue(path, out Texture2D? cached))
            return cached;

        try
        {
            using FileStream stream = File.OpenRead(path);
            Texture2D texture = Texture2D.FromStream(Game1.graphics.GraphicsDevice, stream);
            Premultiply(texture);
            Textures[path] = texture;
            WhiteMask(texture);
            return texture;
        }
        catch (Exception ex)
        {
            ModEntry.Log($"Couldn't load stop icon '{fileName}': {ex.Message}", StardewModdingAPI.LogLevel.Warn);
            return null;
        }
    }

    /// <summary>
    /// White copy of a stop icon, so a tint draws a flat shadow the way dialogue text does.
    /// </summary>
    public static Texture2D WhiteMask(Texture2D icon)
    {
        if (Silhouettes.TryGetValue(icon, out Texture2D? cached))
            return cached;

        Texture2D mask = WhiteMaskUncached(icon);
        Silhouettes[icon] = mask;
        return mask;
    }

    private static Texture2D WhiteMaskUncached(Texture2D source)
    {
        var pixels = new Color[source.Width * source.Height];
        source.GetData(pixels);
        for (int i = 0; i < pixels.Length; i++)
        {
            byte alpha = pixels[i].A;
            pixels[i] = new Color(alpha, alpha, alpha, alpha);
        }

        var mask = new Texture2D(source.GraphicsDevice, source.Width, source.Height);
        mask.SetData(pixels);
        return mask;
    }

    /// <summary>FNA draws non-premultiplied PNG alpha too dark. Fix it once at load.</summary>
    private static void Premultiply(Texture2D texture)
    {
        var pixels = new Color[texture.Width * texture.Height];
        texture.GetData(pixels);
        for (int i = 0; i < pixels.Length; i++)
        {
            Color pixel = pixels[i];
            pixels[i] = Color.FromNonPremultiplied(pixel.R, pixel.G, pixel.B, pixel.A);
        }
        texture.SetData(pixels);
    }
}

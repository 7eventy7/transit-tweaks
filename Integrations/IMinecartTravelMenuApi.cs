namespace TransitTweaks.Integrations;

/// <summary>The one Minecart Travel Menu method this mod calls. SMAPI matches it by shape.</summary>
public interface IMinecartTravelMenuApi
{
    void SuppressMenu(string requestingModId, bool suppress);
}

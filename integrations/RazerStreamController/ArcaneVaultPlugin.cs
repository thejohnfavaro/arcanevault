namespace Loupedeck.ArcaneVaultRazer;

// Universal plugin: actions work even while MTG Arena has focus.
public sealed class ArcaneVaultRazerPlugin : Plugin
{
    public override bool UsesApplicationApiOnly => true;
    public override bool HasNoApplication => true;

    public ArcaneVaultRazerPlugin() { }

    public override void Load() { }
    public override void Unload() { }
}

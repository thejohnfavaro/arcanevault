namespace Loupedeck.ArcaneVaultDashboard;

/// <summary>
/// A normal, application-agnostic Loupedeck Actions SDK plugin.
/// No dependency on legacy Razer extensions or Synapse APIs.
/// </summary>
public sealed class ArcaneVaultDashboardPlugin : Plugin
{
    public override bool UsesApplicationApiOnly => true;
    public override bool HasNoApplication => true;

    public override void Load() { }
    public override void Unload() { }
}

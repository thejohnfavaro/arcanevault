namespace Loupedeck.ArcaneVaultDashboard;

/// <summary>
/// Rotate to navigate nonempty physical sets from the shared Edge snapshot;
/// press to return to the overall collection progress tile.
/// </summary>
public sealed class ArcaneSetDial : PluginDynamicAdjustment
{
    public ArcaneSetDial() :
        base(displayName: "Browse Physical Sets",
            description: "Rotate through owned sets; press to clear selection.",
            groupName: "Arcane Vault", hasReset: true) { }

    protected override void ApplyAdjustment(string actionParameter, int diff)
    {
        if (diff == 0) return;
        ArcaneSnapshot.MoveSet(diff);
        this.AdjustmentValueChanged();
    }

    protected override void RunCommand(string actionParameter)
    {
        ArcaneSnapshot.ResetSet();
        this.AdjustmentValueChanged();
    }

    protected override string GetAdjustmentValue(string actionParameter)
    {
        var state = ArcaneSnapshot.Read();
        var set = ArcaneSnapshot.SelectedSet(state);
        return set is null ? "All sets" :
            set.Code.ToUpperInvariant() + " " + set.Owned + "/" + set.Total;
    }
}

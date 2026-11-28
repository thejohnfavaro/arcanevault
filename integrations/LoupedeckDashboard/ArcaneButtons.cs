namespace Loupedeck.ArcaneVaultDashboard;

public sealed class ArcaneButtons : PluginDynamicCommand
{
    private readonly System.Threading.Timer snapshotWatcher;
    private long lastSnapshotStamp;

    public ArcaneButtons() : base()
    {
        this.AddParameter("deck", "Selected Deck W/L", "Arcane Vault");
        this.AddParameter("current", "Current Deck", "Arcane Vault");
        this.AddParameter("sync", "Sync Status", "Arcane Vault");
        this.AddParameter("recent", "Recent Match", "Arcane Vault");
        this.AddParameter("open", "Open Arcane Vault", "Arcane Vault");
        this.AddParameter("limited", "Limited Rank", "Arcane Vault");
        this.AddParameter("season", "Rank Reset", "Arcane Vault");
        this.AddParameter("setoverall", "Physical Set Progress", "Arcane Vault");
        this.AddParameter("setselected", "Selected Set Progress", "Arcane Vault");
        this.AddParameter("setprevious", "Previous Set", "Arcane Vault");
        this.AddParameter("setnext", "Next Set", "Arcane Vault");
        this.AddParameter("form", "Recent 10 Matches", "Arcane Vault");
        this.AddParameter("rank", "Arena Constructed Rank", "Arcane Vault");
        this.AddParameter("value", "Collection Value", "Arcane Vault");
        this.AddParameter("previous", "Previous Deck", "Arcane Vault");
        this.AddParameter("next", "Next Deck", "Arcane Vault");
        this.AddParameter("refresh", "Refresh Arcane Vault", "Arcane Vault");
        ArcaneSnapshot.SelectionChanged += RefreshLabels;
        // Re-read the existing local snapshot on file changes. This watcher
        // never opens the app's SQLite data and does not trigger new exports.
        snapshotWatcher = new System.Threading.Timer(_ =>
        {
            try
            {
                long stamp = File.Exists(ArcaneSnapshot.SnapshotPath)
                    ? File.GetLastWriteTimeUtc(ArcaneSnapshot.SnapshotPath).Ticks : 0;
                if (stamp == System.Threading.Interlocked.Read(ref lastSnapshotStamp)) return;
                System.Threading.Interlocked.Exchange(ref lastSnapshotStamp, stamp);
                RefreshLabels();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine("Arcane Vault snapshot update unavailable: " + ex.Message);
            }
        }, null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3));
    }

    private void RefreshLabels()
    {
        foreach (var action in new[] { "deck", "current", "sync", "recent", "open", "rank",
            "limited", "season", "setoverall", "setselected", "setprevious", "setnext",
            "form", "value", "previous", "next", "refresh" })
            this.ActionImageChanged(action);
    }

    private static string RecentForm(ArcaneSnapshot.Deck? deck)
    {
        if (deck?.RecentResults is not { Count: > 0 } results)
            return "Last 10: —";
        int wins = results.Take(10).Count(x => x == "win");
        int losses = results.Take(10).Count(x => x == "loss");
        return "Last 10 " + wins + "W/" + losses + "L";
    }

    protected override string GetCommandDisplayName(string actionParameter, PluginImageSize imageSize)
    {
        var state = ArcaneSnapshot.Read();
        var deck = ArcaneSnapshot.Selected(state);
        return actionParameter switch
        {
            "deck" => deck is null ? "Deck: —" :
                deck.Name + " " + deck.Wins + "W/" + deck.Losses + "L",
            "current" => ArcaneSnapshot.Current(state) is { } current
                ? "Now: " + current.Name + " " + current.Wins + "W/" + current.Losses + "L"
                : "Current Deck: —",
            "sync" => "Sync " + state.SyncStatus,
            "recent" => "Recent " + state.RecentMatch,
            "open" => "Open Arcane Vault",
            "rank" => "Rank " + state.Rank,
            "limited" => "Limited " + state.LimitedRank,
            "season" => state.SeasonEnd is { } ending
                ? "Reset " + Math.Max(0, (int)Math.Ceiling((ending - DateTimeOffset.UtcNow).TotalDays)) + "d"
                : "Reset —",
            "setoverall" => state.SetsTotal > 0
                ? "Sets " + state.SetsOwned + "/" + state.SetsTotal : "Sets —",
            "setselected" => ArcaneSnapshot.SelectedSet(state) is { } chosen
                ? chosen.Code.ToUpperInvariant() + " " + chosen.Owned + "/" + chosen.Total
                : "Choose Set",
            "setprevious" => "◀ Set",
            "setnext" => "Set ▶",
            "form" => RecentForm(ArcaneSnapshot.Selected(state)),
            "value" => "Value " + state.Value,
            "previous" => "◀ Deck",
            "next" => "Deck ▶",
            "refresh" => "Refresh Arcane Vault",
            _ => "Arcane Vault"
        };
    }

    // Each action is an independent, assignable dashboard tile.
    // Logi's host renders this on the touch key; no browser or external server.
    protected override BitmapImage GetCommandImage(string actionParameter,
        PluginImageSize imageSize)
    {
        using var canvas = new BitmapBuilder(imageSize);
        canvas.DrawText(GetCommandDisplayName(actionParameter, imageSize));
        return canvas.ToImage();
    }

    protected override void RunCommand(string actionParameter)
    {
        try
        {
            switch (actionParameter)
            {
                case "previous": ArcaneSnapshot.Move(-1); break;
                case "next": ArcaneSnapshot.Move(1); break;
                case "refresh": ArcaneSnapshot.RequestRefresh(); break;
                case "open": ArcaneSnapshot.OpenApplication(); break;
                case "setprevious": ArcaneSnapshot.MoveSet(-1); break;
                case "setnext": ArcaneSnapshot.MoveSet(1); break;
            }
            RefreshLabels();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine("Arcane Vault command failed: " + ex.Message);
        }
    }
}

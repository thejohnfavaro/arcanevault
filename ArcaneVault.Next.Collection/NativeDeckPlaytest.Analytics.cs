namespace ArcaneVault.Next.Collection;

/// <summary>
/// Read-only, session-local instrumentation for solo goldfishing. This never
/// reads the player's collection, changes a deck, or assumes Magic's rules.
/// Card classification is delegated to the same catalog used by the UI.
/// </summary>
public sealed partial class NativeDeckPlaytest
{
    private sealed record OpeningSample(int MulliganIndex, string[] Names);
    private sealed record PlayEvent(int Turn, string Kind, string Name);
    private sealed record CompletedTrial(int Turns, int Mulligans,
        OpeningSample[] Openings, PlayEvent[] Events);
    private readonly List<OpeningSample> openings = [];
    private readonly List<PlayEvent> events = [];
    private readonly List<CompletedTrial> completedTrials = [];

    public sealed record TurnRow(int Turn, int CardsDrawn,
        int LandsDrawn, int LandsPlayed, int CumulativeLandPlays);

    public sealed record AnalyticsReport(
        int Games, int CurrentTurn, int Mulligans,
        int OpeningHands, int ZeroLandOpenings, int HighLandOpenings,
        int CurrentOpeningLands, int AverageKeptLandsTimes100,
        int CurrentLandsPlayed, int CurrentLandDraws,
        int CurrentLandOnBattlefield, int CurrentUntappedLands,
        int TrialsReachingTurnThree, int TrialsWithThreeLandPlaysByTurnThree,
        IReadOnlyList<TurnRow> Turns, string Advisory)
    {
        public double AverageKeptLands => AverageKeptLandsTimes100 / 100.0;
    }

    private void ArchiveCurrentGame()
    {
        if (openings.Count == 0) return;
        completedTrials.Add(new CompletedTrial(Turn, Mulligans,
            openings.ToArray(), events.ToArray()));
        if (completedTrials.Count > 100) completedTrials.RemoveAt(0);
    }

    private void TrackOpening()
    {
        openings.Add(new OpeningSample(Mulligans,
            zones[Zone.Hand].Select(c => c.Name).ToArray()));
    }

    private int DrawTracked(int count)
    {
        int start = zones[Zone.Hand].Count;
        int drawn = DrawInternal(count);
        for (int i = start; i < zones[Zone.Hand].Count; i++)
            events.Add(new PlayEvent(Turn, "draw", zones[Zone.Hand][i].Name));
        return drawn;
    }

    public AnalyticsReport Analyze(Func<string, bool> isLand)
    {
        ArgumentNullException.ThrowIfNull(isLand);
        var trials = completedTrials.Select(t =>
            (t.Turns, t.Mulligans, Openings: (IReadOnlyList<OpeningSample>)t.Openings,
             Events: (IReadOnlyList<PlayEvent>)t.Events)).ToList();
        trials.Add((Turn, Mulligans, openings, events));
        var hands = trials.SelectMany(t => t.Openings).ToArray();
        var kept = trials.Select(t => t.Openings.LastOrDefault())
            .Where(x => x is not null).ToArray();
        int zero = hands.Count(h => h.Names.Count(isLand) == 0);
        int heavy = hands.Count(h => h.Names.Count(isLand) >= 5);
        int keptLands = kept.Sum(h => h!.Names.Count(isLand));
        var allLandPlays = events.Where(e => e.Kind == "played" && isLand(e.Name)).ToArray();
        var draws = events.Where(e => e.Kind == "draw" && isLand(e.Name)).ToArray();
        int cumulative = 0;
        var rows = new List<TurnRow>();
        for (int turn = 1; turn <= Turn; turn++)
        {
            int n = allLandPlays.Count(e => e.Turn == turn);
            cumulative += n;
            rows.Add(new TurnRow(turn,
                events.Count(e => e.Turn == turn && e.Kind == "draw"),
                draws.Count(e => e.Turn == turn), n, cumulative));
        }
        int turnThree = trials.Count(t => t.Turns >= 3);
        int turnThreeOnCurve = trials.Count(t => t.Turns >= 3 &&
            t.Events.Count(e => e.Kind == "played" && e.Turn <= 3 &&
                isLand(e.Name)) >= 3);
        int landsInPlay = zones[Zone.Battlefield].Count(c => !c.IsToken && isLand(c.Name));
        int untapped = zones[Zone.Battlefield].Count(c =>
            !c.IsToken && !c.Tapped && isLand(c.Name));
        string advisory = hands.Length < 5
            ? "Collect more opening hands before drawing conclusions."
            : zero * 4 >= hands.Length
                ? "Frequent zero-land openers in this small sample; review land count and mulligans."
                : heavy * 4 >= hands.Length
                    ? "Many five-plus-land openers in this sample; review your land ratio."
                    : "Opening-land counts look mixed; check land plays through turn three.";
        return new AnalyticsReport(trials.Count, Turn, Mulligans, hands.Length,
            zero, heavy, openings.LastOrDefault()?.Names.Count(isLand) ?? 0,
            kept.Length == 0 ? 0 : (int)Math.Round(100.0 * keptLands / kept.Length),
            allLandPlays.Length, draws.Length, landsInPlay, untapped,
            turnThree, turnThreeOnCurve, rows, advisory);
    }

    /// <summary>Export a self-contained, CSV-safe playtest report; no user files are changed here.</summary>
    public string AnalyticsCsv(Func<string, bool> isLand)
    {
        var report = Analyze(isLand);
        var lines = new List<string>
        {
            "Metric,Value",
            "Trials," + report.Games,
            "Opening hands," + report.OpeningHands,
            "Zero-land openers," + report.ZeroLandOpenings,
            "Five-plus land openers," + report.HighLandOpenings,
            "Average kept-hand lands," + report.AverageKeptLands.ToString("F2",
                System.Globalization.CultureInfo.InvariantCulture),
            "Turn-three trials," + report.TrialsReachingTurnThree,
            "Three land plays by turn three," + report.TrialsWithThreeLandPlaysByTurnThree,
            "",
            "Turn,Cards drawn,Lands drawn,Land plays,Cumulative land plays"
        };
        lines.AddRange(report.Turns.Select(t => string.Join(',',
            t.Turn, t.CardsDrawn, t.LandsDrawn,
            t.LandsPlayed, t.CumulativeLandPlays)));
        // No player-supplied card names enter the CSV; formula-injection-free.
        return string.Join("\r\n", lines) + "\r\n";
    }
}

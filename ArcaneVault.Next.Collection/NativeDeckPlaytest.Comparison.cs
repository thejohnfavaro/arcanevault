namespace ArcaneVault.Next.Collection;

/// <summary>
/// Portable, user-exported aggregate observations for comparing playtests
/// across independent sessions. No decklist, individual card names, or
/// collection information is serialized.
/// </summary>
public sealed partial class NativeDeckPlaytest
{
    public const string ComparisonSchema = "arcane-vault-playtest-consistency-v1";

    public sealed record ConsistencySnapshot(
        string Schema, string DeckLabel, string Format, DateTimeOffset CapturedUtc,
        int DeckCards, int DeckLands, int Trials, int OpeningHands,
        int ZeroLandOpenings, int FivePlusLandOpenings,
        int AverageKeptLandsTimes100, int TrialsReachingTurnThree,
        int TrialsWithThreeLandPlaysByTurnThree);

    public sealed record ComparisonRow(string Metric,
        string Baseline, string Candidate, string Difference);

    public sealed record ConsistencyComparison(
        IReadOnlyList<ComparisonRow> Rows,
        string LandBalance, string OpeningAssessment, string TurnThreeAssessment,
        string ConfidenceNote);

    public ConsistencySnapshot CaptureConsistency(string deckName, string format,
        Func<string, bool> isLand)
    {
        ArgumentNullException.ThrowIfNull(isLand);
        var report = Analyze(isLand);
        var mainboard = original.Where(c => !isCommander || c.Id != original.Count).ToArray();
        return new ConsistencySnapshot(
            ComparisonSchema, SafeLabel(deckName), SafeLabel(format),
            DateTimeOffset.UtcNow,
            mainboard.Length, mainboard.Count(c => isLand(c.Name)),
            report.Games, report.OpeningHands,
            report.ZeroLandOpenings, report.HighLandOpenings,
            report.AverageKeptLandsTimes100, report.TrialsReachingTurnThree,
            report.TrialsWithThreeLandPlaysByTurnThree);
    }

    private static string SafeLabel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Untitled";
        return new string(value.Where(c => !char.IsControl(c)).Take(120).ToArray()).Trim();
    }

    public static void ValidateConsistency(ConsistencySnapshot? snapshot)
    {
        if (snapshot is null || snapshot.Schema != ComparisonSchema)
            throw new InvalidDataException("This is not a supported Arcane Vault playtest baseline.");
        if (snapshot.DeckLabel is null || snapshot.Format is null ||
            snapshot.DeckLabel.Length is < 1 or > 120 ||
            snapshot.Format.Length is < 1 or > 120 ||
            snapshot.DeckCards is < 1 or > 250 ||
            snapshot.DeckLands < 0 || snapshot.DeckLands > snapshot.DeckCards ||
            snapshot.Trials is < 1 or > 101 ||
            snapshot.OpeningHands < snapshot.Trials ||
            snapshot.OpeningHands > snapshot.Trials * 8 ||
            snapshot.ZeroLandOpenings < 0 ||
            snapshot.FivePlusLandOpenings < 0 ||
            snapshot.ZeroLandOpenings + snapshot.FivePlusLandOpenings > snapshot.OpeningHands ||
            snapshot.AverageKeptLandsTimes100 is < 0 or > 700 ||
            snapshot.TrialsReachingTurnThree < 0 ||
            snapshot.TrialsReachingTurnThree > snapshot.Trials ||
            snapshot.TrialsWithThreeLandPlaysByTurnThree < 0 ||
            snapshot.TrialsWithThreeLandPlaysByTurnThree > snapshot.TrialsReachingTurnThree ||
            snapshot.CapturedUtc == default)
            throw new InvalidDataException("The playtest baseline contains invalid statistics.");
    }

    public static ConsistencyComparison CompareConsistency(
        ConsistencySnapshot baseline, ConsistencySnapshot candidate)
    {
        ValidateConsistency(baseline);
        ValidateConsistency(candidate);

        static double Percent(int numerator, int denominator) =>
            denominator == 0 ? 0 : 100.0 * numerator / denominator;

        static string DisplayPercent(int count, int total) =>
            total == 0 ? "—" : $"{Percent(count, total):F1}% ({count}/{total})";

        static string Difference(double first, double second) =>
            $"{(second - first >= 0 ? "+" : "")}{second - first:F1} pp";

        static ComparisonRow Rate(string name, int b, int bn, int c, int cn) =>
            new(name, DisplayPercent(b, bn), DisplayPercent(c, cn),
                bn == 0 || cn == 0 ? "—" :
                Difference(Percent(b, bn), Percent(c, cn)));

        var rows = new List<ComparisonRow>
        {
            new("Mainboard lands",
                $"{baseline.DeckLands}/{baseline.DeckCards}",
                $"{candidate.DeckLands}/{candidate.DeckCards}",
                $"{candidate.DeckLands - baseline.DeckLands:+#;-#;0} lands"),
            new("Trials", baseline.Trials.ToString(),
                candidate.Trials.ToString(), "—"),
            new("Opening hands", baseline.OpeningHands.ToString(),
                candidate.OpeningHands.ToString(), "—"),
            Rate("Zero-land openers", baseline.ZeroLandOpenings,
                baseline.OpeningHands, candidate.ZeroLandOpenings, candidate.OpeningHands),
            Rate("Five-plus-land openers", baseline.FivePlusLandOpenings,
                baseline.OpeningHands, candidate.FivePlusLandOpenings,
                candidate.OpeningHands),
            new("Average lands in final seven (pre-bottom)",
                (baseline.AverageKeptLandsTimes100 / 100.0).ToString("F2",
                    System.Globalization.CultureInfo.InvariantCulture),
                (candidate.AverageKeptLandsTimes100 / 100.0).ToString("F2",
                    System.Globalization.CultureInfo.InvariantCulture),
                $"{(candidate.AverageKeptLandsTimes100 - baseline.AverageKeptLandsTimes100) / 100.0:+0.00;-0.00;0.00}"),
            Rate("Three land plays by turn 3",
                baseline.TrialsWithThreeLandPlaysByTurnThree,
                baseline.TrialsReachingTurnThree,
                candidate.TrialsWithThreeLandPlaysByTurnThree,
                candidate.TrialsReachingTurnThree)
        };

        bool comparableFormat = string.Equals(baseline.Format, candidate.Format,
            StringComparison.OrdinalIgnoreCase);
        var landBalance = baseline.DeckLands == candidate.DeckLands
            ? "Land count is unchanged."
            : $"Mainboard land count changed by {candidate.DeckLands - baseline.DeckLands:+#;-#;0}. Review color sources separately.";
        var bZero = Percent(baseline.ZeroLandOpenings, baseline.OpeningHands);
        var cZero = Percent(candidate.ZeroLandOpenings, candidate.OpeningHands);
        string openingAssessment = !comparableFormat
            ? "Different deck formats: treat this comparison as informational."
            : baseline.OpeningHands < 10 || candidate.OpeningHands < 10
                ? "Fewer than 10 sampled opening hands on one side; no reliable trend yet."
                : cZero < bZero
                    ? "Fewer zero-land openers observed in the revised draft."
                    : cZero > bZero
                        ? "More zero-land openers observed in the revised draft."
                        : "Zero-land opener rate was unchanged in these samples.";

        string turnAssessment = !comparableFormat
            ? "Different deck formats: early land-play rates are not directly comparable."
            : baseline.TrialsReachingTurnThree < 10 ||
              candidate.TrialsReachingTurnThree < 10
            ? "Need at least 10 turn-three trials per version to compare early land-play trends."
            : Percent(candidate.TrialsWithThreeLandPlaysByTurnThree,
                candidate.TrialsReachingTurnThree) >
              Percent(baseline.TrialsWithThreeLandPlaysByTurnThree,
                baseline.TrialsReachingTurnThree)
                ? "More trials recorded three land plays by turn three."
                : Percent(candidate.TrialsWithThreeLandPlaysByTurnThree,
                    candidate.TrialsReachingTurnThree) <
                  Percent(baseline.TrialsWithThreeLandPlaysByTurnThree,
                    baseline.TrialsReachingTurnThree)
                    ? "Fewer trials recorded three land plays by turn three."
                    : "Early land-play rate was unchanged in these samples.";

        return new ConsistencyComparison(rows, landBalance,
            openingAssessment, turnAssessment,
            "These are descriptive observations, not a controlled test or a significance claim. " +
            "Different mulligan choices, turn order and manual land plays can change the result. " +
            "Mana colors, costs, ramp and MDFCs are not modeled.");
    }
}

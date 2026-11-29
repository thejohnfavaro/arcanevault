using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace ArcaneVault.Next.Collection;

/// <summary>
/// Conservative, offline token hints from local Oracle text. This is an advisory
/// list, not a token-card oracle: copy effects and variable token definitions need
/// user review. No collection or deck data is modified.
/// </summary>
public static class NativeDeckRequiredTokens
{
    public sealed record CardOracle(string Name, string Oracle, int Quantity = 1);
    public sealed record TokenNeed(string Name, string Description,
        IReadOnlyList<string> CreatedBy, bool NeedsReview = false);

    // Typical Oracle forms: "create a 1/1 colorless Thopter artifact creature
    // token with flying", "create two Treasure tokens", and quoted named tokens.
    private static readonly Regex Creation = new(
        @"\bcreat(?:e|es)\s+(?:(?:up to|that many|twice|X|a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+|a number of|X plus one)\s+)*(?<detail>[^.;\r\n]{0,180}?)\btokens?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Known = new(
        @"\b(?<type>Treasure|Clue|Food|Blood|Map|Gold|Powerstone|Junk|Incubator|Role|Shard|Thopter|Servo|Myr|Saproling|Soldier|Zombie|Goblin|Elf|Spirit|Human|Beast|Construct|Phyrexian Mite)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Stats = new(
        @"\b(?<pt>\d+/\d+|X/X)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// Resolve deck card names against a previously synchronized local catalog.
    /// Uses read-only SQLite and reports unresolved entries rather than guessing.
    /// </summary>
    public static (IReadOnlyList<TokenNeed> Tokens, IReadOnlyList<string> Missing)
        AnalyzeCatalog(string catalogPath, IEnumerable<(string Name, int Quantity)> deck)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(catalogPath);
        ArgumentNullException.ThrowIfNull(deck);
        var found = new List<CardOracle>();
        var missing = new List<string>();
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = catalogPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT oracle FROM cards WHERE name = $name COLLATE NOCASE LIMIT 1";
        var parameter = cmd.Parameters.Add("$name", SqliteType.Text);
        foreach (var (raw, qty) in deck)
        {
            if (qty <= 0 || string.IsNullOrWhiteSpace(raw)) continue;
            string name = Regex.Replace(raw.Trim(), @"\s+\([A-Z0-9]{2,8}\)\s+\S+$", "");
            parameter.Value = name;
            string? oracle = cmd.ExecuteScalar() as string;
            if (oracle is null) missing.Add(raw);
            else found.Add(new CardOracle(raw, oracle, qty));
        }
        return (Analyze(found), missing);
    }

    public static IReadOnlyList<TokenNeed> Analyze(IEnumerable<CardOracle> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var tokens = new Dictionary<string, (string Description, HashSet<string> Sources, bool Review)>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var card in cards)
        {
            if (card.Quantity <= 0 || string.IsNullOrWhiteSpace(card.Name) ||
                string.IsNullOrWhiteSpace(card.Oracle)) continue;
            // Split into sentences so a token from a later unrelated ability is
            // not attributed to the wrong creation instruction.
            foreach (Match match in Creation.Matches(card.Oracle))
            {
                string detail = Regex.Replace(match.Groups["detail"].Value,
                    @"\s+", " ").Trim();
                bool copy = Regex.IsMatch(detail,
                    @"\b(?:copy|copies|duplicate|except)\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                var known = Known.Matches(detail).Cast<Match>().LastOrDefault();
                string name = copy ? "Copy token" :
                    known is null ? "Other token" :
                    known.Groups["type"].Value;
                string? pt = Stats.Match(detail) is { Success: true } stats
                    ? stats.Groups["pt"].Value : null;
                // Different power/toughness and qualifiers may be distinct token
                // cards; avoid collapsing e.g. 1/1 and 4/4 Constructs.
                string description = detail.Length > 0 ? detail : "Token";
                string key = name + "|" + (pt ?? "") + "|" +
                    (copy ? "copy" : detail.ToLowerInvariant());
                bool needsReview = copy || known is null ||
                    detail.Contains("chosen", StringComparison.OrdinalIgnoreCase) ||
                    detail.Contains("where", StringComparison.OrdinalIgnoreCase);
                if (!tokens.TryGetValue(key, out var existing))
                    existing = (description,
                        new HashSet<string>(StringComparer.OrdinalIgnoreCase), needsReview);
                existing.Sources.Add(card.Name.Trim());
                tokens[key] = existing;
            }
        }
        return tokens.Select(x => new TokenNeed(
                x.Key.Split('|')[0], x.Value.Description,
                x.Value.Sources.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToArray(),
                x.Value.Review))
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Description, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

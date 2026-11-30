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
        IReadOnlyList<string> CreatedBy, bool NeedsReview = false,
        string ReviewReason = "");

    // Capture the whole description before the token word. The prefix is
    // deliberately parsed separately: token quantity is not token identity.
    private static readonly Regex Creation = new(
        @"\bcreat(?:e|es)\s+(?<detail>[^.;\r\n]{0,240}?)\btokens?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Myriad reminder text can be attached to the keyword ("myriad (...)")
    // OR be a separate parenthetical after the card grants myriad
    // ("creatures have myriad. (Whenever a creature with myriad attacks...)").
    // Mask complete parentheticals, not the rest of the card's Oracle text.
    private static string WithoutMyriadReminders(string oracle)
    {
        var chars = oracle.ToCharArray();
        int depth = 0, start = -1;
        for (int i = 0; i < oracle.Length; i++)
        {
            if (oracle[i] == '(')
            {
                if (depth++ == 0) start = i;
            }
            else if (oracle[i] == ')' && depth > 0 && --depth == 0)
            {
                string body = oracle.Substring(start + 1, i - start - 1);
                string preceding = oracle.Substring(Math.Max(0, start - 24),
                    Math.Min(24, start));
                bool myriad = body.Contains("for each opponent other than defending player",
                        StringComparison.OrdinalIgnoreCase) &&
                    (body.Contains("creature with myriad attacks", StringComparison.OrdinalIgnoreCase) ||
                     body.Contains("this creature attacks", StringComparison.OrdinalIgnoreCase) ||
                     preceding.Contains("myriad", StringComparison.OrdinalIgnoreCase));
                if (!myriad) continue;
                for (int j = start; j <= i; j++)
                    chars[j] = char.IsWhiteSpace(chars[j]) ? chars[j] : ' ';
            }
        }
        return new string(chars);
    }

    private static readonly Regex Known = new(
        @"\b(?<type>Treasure|Clue|Food|Blood|Map|Gold|Powerstone|Junk|Incubator|Role|Shard|Thopter|Servo|Myr|Saproling|Soldier|Zombie|Goblin|Elf|Spirit|Human|Beast|Construct|Phyrexian Mite)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Stats = new(
        @"\b(?<pt>\d+/\d+|X/X)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Preserve creature subtypes from the Oracle sentence, even when they
    // are new and are not in the app's known-token list (e.g. Borg).
    // A subtype normally appears immediately before "artifact creature" or
    // "creature". Multiword capitalized types such as "Phyrexian Mite" work.
    private static readonly Regex CreatureType = new(
        @"\b(?<type>(?:[A-Z][a-zA-Z'\-]*\s+){0,2}[A-Z][a-zA-Z'\-]*)\s+(?:artifact\s+)?creature\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Quantity = new(
        @"^(?:(?:up to|that many|a number of|X plus one|one|two|three|four|five|six|seven|eight|nine|ten|a|an|X|\d+)\s+)+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static string NormalizeDetail(string detail) =>
        Regex.Replace(Quantity.Replace(detail.Trim(), ""), @"\s+", " ").Trim();

    private static string DetermineName(string detail, out bool uncertain)
    {
        // Copy-token shapes require specific source context, not a made-up
        // creature type. Keep an explicit manual-review label.
        if (Regex.IsMatch(detail, @"\b(?:copy|copies|duplicate)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            uncertain = true;
            return "Copy token";
        }

        var subtype = CreatureType.Match(detail);
        if (subtype.Success)
        {
            string name = subtype.Groups["type"].Value.Trim();
            // Oracle capitalizes creature subtypes. Avoid using generic
            // descriptive words as a creature type if no subtype is present.
            if (!new[] { "Artifact", "Colorless", "White", "Blue", "Black",
                    "Red", "Green", "Legendary", "Tapped" }
                .Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                uncertain = false;
                return name;
            }
        }

        var known = Known.Matches(detail).Cast<Match>().LastOrDefault();
        if (known is not null)
        {
            uncertain = false;
            return known.Groups["type"].Value;
        }

        // If the type cannot be inferred, retain meaningful text in the
        // label rather than showing several indistinguishable "Other token"s.
        uncertain = true;
        return detail.Length > 0
            ? "Unidentified: " + (detail.Length > 72 ? detail[..72] + "…" : detail)
            : "Unidentified token";
    }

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
        var tokens = new Dictionary<string, (string Description, HashSet<string> Sources, string Reason)>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var card in cards)
        {
            if (card.Quantity <= 0 || string.IsNullOrWhiteSpace(card.Name) ||
                string.IsNullOrWhiteSpace(card.Oracle)) continue;
            string effectiveOracle = WithoutMyriadReminders(card.Oracle);
            // Resolve anaphora within the current card, never across cards.
            // "Create two of those tokens instead" modifies a previously
            // specified token rather than introducing a second physical type.
            bool hasAntecedent = false;
            foreach (Match match in Creation.Matches(effectiveOracle))
            {
                string detail = NormalizeDetail(match.Groups["detail"].Value);
                if (Regex.IsMatch(detail, @"\b(?:of those|of these|of that kind of)\b",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
                    hasAntecedent)
                    continue;
                // Copy language can follow the word "token", not precede it:
                // "Create a token that's a copy of target creature."
                int after = match.Index + match.Length;
                string continuation = effectiveOracle.Substring(after,
                    Math.Min(100, effectiveOracle.Length - after));
                bool copyAfterToken = Regex.IsMatch(continuation,
                    @"^\s+(?:(?:that(?:'s| is)|which is)\s+)?a\s+copy\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                string name = copyAfterToken ? "Copy token" :
                    DetermineName(detail, out _);
                bool uncertain = copyAfterToken ||
                    name.StartsWith("Unidentified", StringComparison.OrdinalIgnoreCase) ||
                    name == "Copy token";
                if (!uncertain) hasAntecedent = true;
                string? pt = Stats.Match(detail) is { Success: true } stats
                    ? stats.Groups["pt"].Value : null;
                // Group different quantities of the same token together,
                // but distinguish differing characteristics like 1/1 and 4/4.
                string description = detail.Length > 0 ? detail : "Token";
                string key = name + "|" + (pt ?? "") + "|" + detail.ToLowerInvariant();
                string reason = name == "Copy token"
                    ? "Copies another object; no single token design represents every possible copy."
                    : detail.Contains("of those", StringComparison.OrdinalIgnoreCase)
                        ? "This effect refers to tokens from another instruction; inspect the creating card to identify them."
                    : name.StartsWith("Unidentified", StringComparison.OrdinalIgnoreCase)
                        ? "The token type is not specified in this instruction; inspect the creating card."
                    : detail.Contains("chosen", StringComparison.OrdinalIgnoreCase) ||
                      detail.Contains("where", StringComparison.OrdinalIgnoreCase)
                        ? "Token characteristics may depend on a choice or the game state."
                    : uncertain ? "Token identity could not be confirmed from this instruction." : "";

                if (!tokens.TryGetValue(key, out var existing))
                    existing = (description,
                        new HashSet<string>(StringComparer.OrdinalIgnoreCase), reason);
                existing.Sources.Add(card.Name.Trim());
                tokens[key] = existing;
            }
        }
        return tokens.Select(x => new TokenNeed(
                x.Key.Split('|')[0], x.Value.Description,
                x.Value.Sources.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToArray(),
                x.Value.Reason.Length > 0, x.Value.Reason))
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Description, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

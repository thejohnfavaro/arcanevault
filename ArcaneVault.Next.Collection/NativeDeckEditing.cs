using ArcaneVault.Next.Domain;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ArcaneVault.Next.Collection;

/// <summary>
/// Edits ONLY the deckLibrary array in a preserved full native schema-2
/// document. All card ownership, printing identities, preferences and
/// opaque/legacy fields remain intact. Saves go through version-checked
/// SQLite replacement with a complete previous-workspace recovery point.
/// </summary>
public static class NativeDeckEditing
{
    public sealed record Entry(string Name, int Quantity);

    public sealed record DeckRow(
        int Ordinal, string Id, string Name, string Commander,
        string Folder, int EntryCount, int TotalCopies, int Revisions,
        bool Editable, string MainboardText, string SourceSha256,
        string Format = "", bool Favorite = false)
    {
        // Presentation-only catalog art, never persisted into the deck library.
        public string CoverArtworkUrl { get; init; } = "";
        // MTG Arena deck identity is distinct from the user-facing native deck name.
        public string ArenaDeckId { get; init; } = "";
        // Bracket data stays separate from deck legality and collection ownership.
        // A rules-backed minimum is not a final Commander Bracket assignment.
        public int? BracketMinimum { get; init; }
        public int BracketGameChangers { get; init; }
        public bool BracketSaved { get; init; }
        public string BracketRulesVersion { get; init; } = "";
        public string BracketLabel => BracketMinimum is int minimum
            ? "Minimum bracket " + minimum + (BracketSaved ? " · Saved" : " · Provisional")
            : "";
        public string BracketExplanation => BracketMinimum is int minimum
            ? "Minimum " + minimum + " · " + BracketGameChangers +
              " Game Changer" + (BracketGameChangers == 1 ? "" : "s") +
              (BracketSaved ? " · Assessment saved with deck" : " · Calculated locally; not saved") +
              " · Not a final power rating"
            : "";

        public string RequiredTokenNotes { get; init; } = "";
        public string AiReviewMarkdown { get; init; } = "";
        public string AiReviewModel { get; init; } = "";
        public string AiReviewMode { get; init; } = "";
        public string AiReviewSavedUtc { get; init; } = "";
        public bool AiReviewStale { get; init; }
        public bool HasAiReview => AiReviewMarkdown.Length > 0;
        public string AiReviewLabel => !HasAiReview ? "" :
            AiReviewStale ? "AI review · Outdated" : "AI review · Saved";
        public string AiReviewDescription => !HasAiReview ? "" :
            (AiReviewStale ? "Review is outdated for this deck" :
                "Saved AI review") + " · " + AiReviewMode + " · " +
                AiReviewSavedUtc;

        public string FavoriteLabel => Favorite ? "★ Favorite" : "";
        // Exact per-deck display choice; independent of collection ownership.
        public string CommanderPrintingId { get; init; } = "";
        public string DeckCoverMode { get; init; } = "Auto";
        public string DeckCoverCardName { get; init; } = "";
        public string DeckCoverPrintingId { get; init; } = "";
        public bool CustomCoverCardStillInDeck => DeckCoverMode == "Custom" &&
            DeckCoverCardName.Length > 0 &&
            (DeckCoverCardName.Equals(Commander, StringComparison.OrdinalIgnoreCase) ||
             ParseMainboard(MainboardText).Any(x => x.Name.Equals(
                DeckCoverCardName, StringComparison.OrdinalIgnoreCase)));
        public string EffectiveCoverCard => CustomCoverCardStillInDeck
            ? DeckCoverCardName : Commander.Length > 0 ? Commander :
            ParseMainboard(MainboardText).FirstOrDefault()?.Name ?? "";
        public string EffectiveCoverPrintingId => CustomCoverCardStillInDeck
            ? DeckCoverPrintingId : Commander.Length > 0 ? CommanderPrintingId : "";
        public IReadOnlyDictionary<string, string> EntryPrintingIds { get; init; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    private static string Hash(string json) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));

    /// <summary>
    /// Review identity is based on actual deck contents (not folder, art,
    /// timestamp or JSON serialization). Changing format, commander, any
    /// card identity or count makes a stored AI review visibly outdated.
    /// </summary>
    public static string ReviewFingerprint(string format, string commander,
        IEnumerable<Entry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var cards = entries.Select(e =>
                (Name: CommanderBracketAssessment.Canonical(e.Name), e.Quantity))
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Quantity)
            .Select(e => e.Quantity + " " + e.Name.ToUpperInvariant());
        string canonical = format.Trim().ToUpperInvariant() + "\n" +
            CommanderBracketAssessment.Canonical(commander).ToUpperInvariant() +
            "\n" + string.Join("\n", cards);
        return Hash(canonical);
    }

    private static string CheckedText(string value, string field, int max, bool required)
    {
        if (value is null) throw new ArgumentNullException(field);
        string text = value.Trim();
        if ((required && text.Length == 0) || text.Length > max ||
            text.Any(c => char.IsControl(c)))
            throw new ArgumentException(
                field + " must be " + (required ? "1–" : "0–") +
                max + " characters without control characters.", field);
        return text;
    }

    /// <summary>
    /// A mainboard is plain "count card name" lines. Names are preserved,
    /// including split cards. Duplicate lines combine only within the
    /// explicitly edited mainboard; no owned inventory is inferred or changed.
    /// </summary>
    public static IReadOnlyList<Entry> ParseMainboard(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 64_000)
            throw new InvalidDataException("The deck list is larger than the supported text limit.");

        var names = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        int lines = 0, total = 0;
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (++lines > 500)
                throw new InvalidDataException("Deck lists may contain at most 500 nonempty lines.");
            var match = Regex.Match(line, @"^([0-9]{1,4})\s+(.+)$",
                RegexOptions.CultureInvariant);
            if (!match.Success ||
                !int.TryParse(match.Groups[1].Value, out int quantity) ||
                quantity is < 1 or > 250)
                throw new InvalidDataException(
                    "Enter mainboard entries as '1 Card Name' (1–250 each). Invalid line: " +
                    line[..Math.Min(90, line.Length)]);
            string name = CheckedText(match.Groups[2].Value, "Card name", 255, true);
            total = checked(total + quantity);
            if (total > 1_000)
                throw new InvalidDataException("Deck list exceeds 1,000 card copies.");
            if (names.TryGetValue(name, out var prior))
            {
                int combined = checked(prior.Quantity + quantity);
                if (combined > 250)
                    throw new InvalidDataException("Too many copies of " + name);
                names[name] = prior with { Quantity = combined };
            }
            else
                names.Add(name, new Entry(name, quantity));
        }
        return names.Values.ToArray();
    }

    /// <summary>
    /// Resolve only the mainboard line under a text editor's caret. This is a
    /// read-only preview hint, NOT validation of the entire draft or evidence
    /// that the card is owned/locally legal. It deliberately leaves split and
    /// double-faced names intact.
    /// </summary>
    public static string? PreviewNameAtCaret(string text, int caretIndex)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0 || text.Length > 64_000 ||
            caretIndex < 0 || caretIndex > text.Length)
            return null;

        int before = Math.Max(0, caretIndex - 1);
        int start = text.LastIndexOf('\n', before) + 1;
        int end = text.IndexOf('\n', start);
        if (end < 0) end = text.Length;
        string line = text[start..end].Trim();
        if (line.Length == 0) return null;

        var match = Regex.Match(line, @"^([0-9]{1,4})\s+(.+)$",
            RegexOptions.CultureInvariant);
        if (!match.Success ||
            !int.TryParse(match.Groups[1].Value, out int quantity) ||
            quantity is < 1 or > 250)
            return null;
        string name = match.Groups[2].Value.Trim();
        return name.Length is > 0 and <= 255 && !name.Any(char.IsControl)
            ? name : null;
    }

    private static IReadOnlyList<DeckRow> Describe(byte[] backup,
        out JsonObject root, out JsonArray library)
    {
        NativeBackupReader.Read(backup);
        root = JsonNode.Parse(backup) as JsonObject ??
            throw new InvalidDataException("Invalid full native backup.");
        library = root["deckLibrary"] as JsonArray ??
            throw new InvalidDataException("Missing native deck library.");
        var items = new List<DeckRow>(library.Count);
        for (int i = 0; i < library.Count; i++)
        {
            if (library[i] is not JsonObject deck)
                throw new InvalidDataException("A saved deck is not a JSON object.");
            string name = GetString(deck, "name");
            string commander = GetString(deck, "commander");
            string id = GetString(deck, "id");
            string folder = GetString(deck, "folder");
            string format = GetString(deck, "format");
            bool favorite = deck["favorite"] is JsonValue favoriteValue &&
                bool.TryParse(favoriteValue.ToJsonString(), out bool storedFavorite) &&
                storedFavorite;
            if (format.Length == 0)
                format = string.IsNullOrWhiteSpace(commander) ? "60-card" : "Commander";
            var entries = deck["entries"] as JsonArray ??
                throw new InvalidDataException("A saved deck is missing its card list.");
            int revisions = (deck["revisions"] as JsonArray)?.Count ?? 0;
            var mainboard = new List<string>(entries.Count);
            bool editable = entries.Count <= 500;
            int copies = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                if (entry is not JsonObject card ||
                    !int.TryParse(GetStringOrNumber(card, "qty"), out int qty) ||
                    qty is < 1 or > 250)
                {
                    editable = false;
                    continue;
                }
                string cardName = GetString(card, "name");
                if (string.IsNullOrWhiteSpace(cardName) || cardName.Length > 255 ||
                    !seen.Add(cardName))
                {
                    editable = false;
                    continue;
                }
                copies = checked(copies + qty);
                if (copies > 1_000) editable = false;
                mainboard.Add(qty + " " + cardName);
            }

            string json = deck.ToJsonString();
            // Legacy decks receive a read-only estimate; newly saved decks
            // persist this same calculation in their own JSON metadata.
            bool commanderFormat = string.Equals(format.Trim(), "Commander",
                StringComparison.OrdinalIgnoreCase);
            var computed = commanderFormat
                ? CommanderBracketAssessment.Evaluate(
                    entries.OfType<JsonObject>().Select(x => GetString(x, "name")), commander)
                : null;
            var priorReview = deck["aiReview"] as JsonObject;
            string savedMarkdown = priorReview is null ? "" : GetString(priorReview, "markdown");
            string storedFingerprint = priorReview is null ? "" : GetString(priorReview, "deckFingerprint");
            string actualFingerprint = ReviewFingerprint(format, commander,
                entries.OfType<JsonObject>()
                    .Select(x => new Entry(GetString(x, "name"),
                        int.TryParse(GetStringOrNumber(x, "qty"), out int q) ? q : 0)));
            var stored = deck["bracketAssessment"] as JsonObject;
            bool assessmentSaved = computed is not null &&
                stored is not null &&
                GetString(stored, "rulesVersion") == CommanderBracketAssessment.RulesVersion &&
                int.TryParse(GetStringOrNumber(stored, "minimumBracket"), out int floor) &&
                floor == computed.MinimumBracket &&
                int.TryParse(GetStringOrNumber(stored, "gameChangerCount"), out int count) &&
                count == computed.GameChangerCount;
            items.Add(new DeckRow(i, id, name, commander,
                string.IsNullOrWhiteSpace(folder) ? "Unfiled" : folder,
                entries.Count, copies, revisions, editable,
                string.Join("\n", mainboard), Hash(json), format, favorite)
            {
                BracketMinimum = computed?.MinimumBracket,
                BracketGameChangers = computed?.GameChangerCount ?? 0,
                BracketRulesVersion = computed?.RulesRevision ?? "",
                BracketSaved = assessmentSaved,
                AiReviewMarkdown = savedMarkdown,
                AiReviewModel = priorReview is null ? "" : GetString(priorReview, "model"),
                AiReviewMode = priorReview is null ? "" : GetString(priorReview, "mode"),
                AiReviewSavedUtc = priorReview is null ? "" : GetString(priorReview, "savedUtc"),
                AiReviewStale = savedMarkdown.Length > 0 &&
                    !string.Equals(storedFingerprint, actualFingerprint, StringComparison.Ordinal),
                RequiredTokenNotes = GetString(deck, "requiredTokenNotes"),
                ArenaDeckId = GetString(deck, "arenaDeckId"),
                DeckCoverMode = GetString(deck, "deckCoverMode").Equals("Custom",
                    StringComparison.OrdinalIgnoreCase) ? "Custom" : "Auto",
                DeckCoverCardName = GetString(deck, "deckCoverCardName"),
                DeckCoverPrintingId = Guid.TryParse(GetString(deck, "deckCoverPrintingId"),
                    out var coverId) && coverId != Guid.Empty ? coverId.ToString("D") : "",
                CommanderPrintingId = Guid.TryParse(GetString(deck, "commanderDisplayPrintId"),
                    out var commanderId) && commanderId != Guid.Empty
                    ? commanderId.ToString("D") : "",
                EntryPrintingIds = entries.OfType<JsonObject>()
                    .Where(x => GetString(x, "name").Length > 0 &&
                        Guid.TryParse(GetString(x, "displayPrintId"), out var printingId) &&
                        printingId != Guid.Empty)
                    .GroupBy(x => GetString(x, "name"), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(x => x.Key, x => GetString(x.First(), "displayPrintId"),
                        StringComparer.OrdinalIgnoreCase)
            });
        }
        return items.AsReadOnly();
    }

    private static string GetString(JsonObject obj, string key)
    {
        try { return obj[key]?.GetValue<string>() ?? ""; }
        catch (InvalidOperationException) { return ""; }
        catch (FormatException) { return ""; }
    }

    private static string GetStringOrNumber(JsonObject obj, string key)
    {
        try
        {
            if (obj[key] is JsonValue v)
                return v.ToJsonString().Trim('"');
        }
        catch (InvalidOperationException) { }
        return "";
    }

    public static IReadOnlyList<DeckRow> List(byte[] preservedBackup)
    {
        ArgumentNullException.ThrowIfNull(preservedBackup);
        return Describe(preservedBackup, out _, out _);
    }

    private static JsonArray EntriesForSave(IReadOnlyList<Entry> entries,
        JsonArray? original)
    {
        var prior = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
        if (original is not null)
            foreach (var node in original)
                if (node is JsonObject row)
                {
                    var name = GetString(row, "name");
                    if (!string.IsNullOrWhiteSpace(name) && !prior.ContainsKey(name))
                        prior[name] = row;
                }

        var result = new JsonArray();
        foreach (var entry in entries)
        {
            // Preserve any future metadata attached to an unchanged card name.
            // Only name and qty are edited; deleted rows are explicit.
            JsonObject payload = prior.TryGetValue(entry.Name, out var old)
                ? (JsonObject)old.DeepClone() : new JsonObject();
            payload["name"] = entry.Name;
            payload["qty"] = entry.Quantity;
            result.Add(payload);
        }
        return result;
    }

    private static bool SamePrintingMap(IReadOnlyDictionary<string, string> a,
        IReadOnlyDictionary<string, string> b) =>
        a.Count == b.Count && a.All(x =>
            b.TryGetValue(x.Key, out var id) &&
            string.Equals(x.Value, id, StringComparison.OrdinalIgnoreCase));

    private static JsonArray WithDisplayPrints(JsonArray entries,
        IReadOnlyDictionary<string, string>? selected)
    {
        if (selected is null) return entries;
        foreach (var row in entries.OfType<JsonObject>())
        {
            var name = GetString(row, "name");
            if (selected.TryGetValue(name, out var id))
                row["displayPrintId"] = Guid.Parse(id).ToString("D");
            else row.Remove("displayPrintId");
        }
        return entries;
    }

    private static void VerifyOtherSections(NativeBackupView before,
        NativeBackupView after, int expectedDeckCount, int expectedRevisions)
    {
        if (after.Decks != expectedDeckCount || after.DeckRevisions != expectedRevisions ||
            before.PhysicalCopies != after.PhysicalCopies ||
            before.ArenaCopies != after.ArenaCopies ||
            before.PreferredArtworks != after.PreferredArtworks ||
            !before.PhysicalCards.SequenceEqual(after.PhysicalCards) ||
            !before.ArenaCards.SequenceEqual(after.ArenaCards))
            throw new InvalidDataException(
                "Saving a deck would modify unrelated ownership or artwork data.");
    }

    private static JsonObject PreviousRevision(JsonObject deck)
    {
        var previous = new JsonObject
        {
            ["name"] = GetString(deck, "name"),
            ["commander"] = GetString(deck, "commander"),
            ["format"] = GetString(deck, "format"),
            ["entries"] = deck["entries"]?.DeepClone() ?? new JsonArray(),
            ["savedAt"] = DateTimeOffset.UtcNow.ToString("O"),
            ["label"] = "Before native deck edit"
        };
        foreach (string key in new[] { "coverCard", "deckCoverMode",
            "deckCoverCardName", "deckCoverPrintingId", "commanderDisplayPrintId",
            "folder", "tags", "favorite" })
            if (deck[key] is not null)
                previous[key] = deck[key]!.DeepClone();
        return previous;
    }

    /// <summary>
    /// Add a saved deck or edit precisely one selected row with an unchanged
    /// fingerprint. Imported legacy IDs, revisions, deck cover, tags, folder,
    /// linked Arena IDs and other unknown fields are preserved on an update.
    /// </summary>

    /// <summary>
    /// Persist a deterministic minimum bracket only when a Commander deck is
    /// explicitly saved. Never infer player intent or overwrite unrelated fields.
    /// </summary>
    private static JsonObject? BracketMetadata(string format, string commander,
        IReadOnlyList<Entry> entries)
    {
        if (!string.Equals(format.Trim(), "Commander", StringComparison.OrdinalIgnoreCase))
            return null;
        var result = CommanderBracketAssessment.Evaluate(
            entries.Select(e => e.Name), commander);
        return new JsonObject
        {
            ["kind"] = "rules-backed-minimum",
            ["minimumBracket"] = result.MinimumBracket,
            ["gameChangerCount"] = result.GameChangerCount,
            ["rulesVersion"] = result.RulesRevision,
            ["computedUtc"] = DateTimeOffset.UtcNow.ToString("O")
        };
    }

    public static byte[] Save(byte[] backup,
        string name, string commander, string mainboardText,
        DeckRow? selected = null, string? format = null,
        string? folder = null, bool? favorite = null,
        IReadOnlyDictionary<string, string>? displayPrintIds = null,
        string? commanderDisplayPrintId = null,
        string? deckCoverMode = null, string? deckCoverCardName = null,
        string? deckCoverPrintingId = null,
        string? requiredTokenNotes = null)
    {
        ArgumentNullException.ThrowIfNull(backup);
        if (requiredTokenNotes is not null && (requiredTokenNotes.Length > 8000 ||
            requiredTokenNotes.Contains('\0')))
            throw new InvalidDataException("Required token notes must be under 8,000 characters.");
        string safeName = CheckedText(name, nameof(name), 120, true);
        string safeCommander = CheckedText(commander, nameof(commander), 255, false);
        string safeFormat = CheckedText(format ?? selected?.Format ??
            (safeCommander.Length > 0 ? "Commander" : "60-card"),
            nameof(format), 60, true);
        string safeFolder = CheckedText(
            folder ?? selected?.Folder ?? "Unfiled", nameof(folder), 64, true);
        bool safeFavorite = favorite ?? selected?.Favorite ?? false;
        var entries = ParseMainboard(mainboardText);
        // Null preserves all legacy selections; non-null is the explicit
        // authoritative unsaved display-choice map, with no ownership effect.
        if (displayPrintIds is not null)
        {
            var known = entries.Select(e => e.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (cardName, printId) in displayPrintIds)
                if (!known.Contains(cardName) || !Guid.TryParse(printId, out var id) ||
                    id == Guid.Empty)
                    throw new InvalidDataException(
                        "A selected display printing has an invalid ID or card name.");
        }
        if (commanderDisplayPrintId is not null &&
            commanderDisplayPrintId.Length > 0 &&
            (!Guid.TryParse(commanderDisplayPrintId, out var commanderGuid) ||
             commanderGuid == Guid.Empty || safeCommander.Length == 0))
            throw new InvalidDataException("Invalid commander display printing.");
        string requestedCoverMode = deckCoverMode ?? selected?.DeckCoverMode ?? "Auto";
        if (requestedCoverMode != "Auto" && requestedCoverMode != "Custom")
            throw new InvalidDataException("Deck cover mode must be Auto or Custom.");
        string requestedCoverCard = CheckedText(deckCoverCardName ??
            selected?.DeckCoverCardName ?? "", nameof(deckCoverCardName), 255, false);
        string requestedCoverPrinting = deckCoverPrintingId ??
            selected?.DeckCoverPrintingId ?? "";
        if (requestedCoverPrinting.Length > 0 &&
            (!Guid.TryParse(requestedCoverPrinting, out var validatedCoverPrint) ||
             validatedCoverPrint == Guid.Empty))
            throw new InvalidDataException("The custom deck cover printing ID is invalid.");
        bool cardPresent = entries.Any(x =>
            x.Name.Equals(requestedCoverCard, StringComparison.OrdinalIgnoreCase)) ||
            (safeCommander.Length > 0 &&
             safeCommander.Equals(requestedCoverCard, StringComparison.OrdinalIgnoreCase));
        // A removed card must never leave a stale cover. Auto is safe even when
        // old revisions preserve the original custom artwork choice.
        if (requestedCoverMode == "Custom" && (!cardPresent || requestedCoverCard.Length == 0))
            requestedCoverMode = "Auto";
        if (requestedCoverMode != "Custom")
        {
            requestedCoverCard = "";
            requestedCoverPrinting = "";
        }
        if (requestedCoverPrinting.Length > 0)
            requestedCoverPrinting = Guid.Parse(requestedCoverPrinting).ToString("D");
        var before = NativeBackupReader.Read(backup);
        var currentRows = Describe(backup, out var root, out var library);
        int expectedCount = library.Count, expectedRevisions = before.DeckRevisions;

        if (selected is null)
        {
            if (library.Count >= 150_000)
                throw new InvalidDataException("Maximum supported saved decks reached.");
            var id = "deck_native_" + Guid.NewGuid().ToString("N");
            if (currentRows.Any(x => x.Id == id))
                throw new InvalidDataException("The new deck identifier collided with an existing deck.");
            library.Add(new JsonObject
            {
                ["id"] = id,
                ["name"] = safeName,
                ["commander"] = safeCommander,
                ["deckCoverMode"] = requestedCoverMode,
                ["deckCoverCardName"] = requestedCoverCard,
                ["deckCoverPrintingId"] = requestedCoverPrinting,
                ["commanderDisplayPrintId"] = commanderDisplayPrintId is { Length: > 0 }
                    ? Guid.Parse(commanderDisplayPrintId).ToString("D") : "",
                ["format"] = safeFormat,
                ["entries"] = WithDisplayPrints(EntriesForSave(entries, null),
                    displayPrintIds),
                ["updated"] = DateTimeOffset.UtcNow.ToString("O"),
                ["favorite"] = safeFavorite,
                ["folder"] = safeFolder,
                ["tags"] = new JsonArray(),
                ["coverCard"] = "",
                ["revisions"] = new JsonArray(),
                ["bracketAssessment"] = BracketMetadata(safeFormat, safeCommander, entries),
                ["requiredTokenNotes"] = requiredTokenNotes ?? ""
            });
            expectedCount++;
        }
        else
        {
            if (selected.Ordinal < 0 || selected.Ordinal >= library.Count ||
                currentRows[selected.Ordinal].SourceSha256 != selected.SourceSha256 ||
                !currentRows[selected.Ordinal].Editable)
                throw new InvalidDataException(
                    "The selected deck changed or cannot be edited safely. Reopen the library.");

            var row = (JsonObject)library[selected.Ordinal]!;
            var parsedOld = currentRows[selected.Ordinal];
            string newText = string.Join("\n", entries.Select(e => e.Quantity + " " + e.Name));
            if (parsedOld.Name == safeName &&
                parsedOld.Commander == safeCommander &&
                parsedOld.MainboardText == newText &&
                parsedOld.Format == safeFormat &&
                parsedOld.Folder == safeFolder &&
                parsedOld.Favorite == safeFavorite &&
                (requiredTokenNotes is null ||
                 parsedOld.RequiredTokenNotes == requiredTokenNotes) &&
                (displayPrintIds is null ||
                 SamePrintingMap(parsedOld.EntryPrintingIds, displayPrintIds)) &&
                (commanderDisplayPrintId is null ||
                 string.Equals(parsedOld.CommanderPrintingId, commanderDisplayPrintId,
                     StringComparison.OrdinalIgnoreCase)) &&
                string.Equals(parsedOld.DeckCoverMode, requestedCoverMode, StringComparison.Ordinal) &&
                string.Equals(parsedOld.DeckCoverCardName, requestedCoverCard,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(parsedOld.DeckCoverPrintingId, requestedCoverPrinting,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The deck has no changes; nothing was saved.");

            var history = row["revisions"] as JsonArray;
            if (history is null)
            {
                history = new JsonArray();
                row["revisions"] = history;
            }
            if (history.Count >= 10_000)
                throw new InvalidDataException(
                    "Deck revision history is too large to append safely.");
            history.Add(PreviousRevision(row));
            expectedRevisions++;
            var previousEntries = row["entries"] as JsonArray;
            row["name"] = safeName;
            row["commander"] = safeCommander;
            if (commanderDisplayPrintId is not null)
                row["commanderDisplayPrintId"] = commanderDisplayPrintId.Length == 0 ? "" :
                    Guid.Parse(commanderDisplayPrintId).ToString("D");
            else if (!parsedOld.Commander.Equals(safeCommander,
                StringComparison.OrdinalIgnoreCase))
                row["commanderDisplayPrintId"] = "";
            row["deckCoverMode"] = requestedCoverMode;
            row["deckCoverCardName"] = requestedCoverCard;
            row["deckCoverPrintingId"] = requestedCoverPrinting;
            row["format"] = safeFormat;
            row["folder"] = safeFolder;
            row["favorite"] = safeFavorite;
            row["entries"] = WithDisplayPrints(
                EntriesForSave(entries, previousEntries), displayPrintIds);
            row["bracketAssessment"] = BracketMetadata(safeFormat, safeCommander, entries);
            if (requiredTokenNotes is not null)
                row["requiredTokenNotes"] = requiredTokenNotes;
            row["updated"] = DateTimeOffset.UtcNow.ToString("O");
        }

        byte[] output = JsonSerializer.SerializeToUtf8Bytes(root);
        var after = NativeBackupReader.Read(output);
        VerifyOtherSections(before, after, expectedCount, expectedRevisions);
        return output;
    }

    /// <summary>
    /// Persist an AI review ONLY for an unchanged, explicitly selected deck,
    /// through the caller's normal SHA-gated native replacement. Unrelated
    /// collection/deck data and all existing revision history stay untouched.
    /// </summary>
    public static byte[] SaveAiReview(byte[] backup, DeckRow selected,
        string markdown, string model, string mode)
    {
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(selected);
        if (string.IsNullOrWhiteSpace(markdown) || markdown.Length > 48_000 ||
            markdown.Any(c => c == '\0'))
            throw new ArgumentException("A complete AI review must be 1–48,000 characters.", nameof(markdown));
        if (string.IsNullOrWhiteSpace(model) || model.Length > 120 ||
            model.Any(char.IsControl) || mode is not ("health" or "owned" or "synergy"))
            throw new ArgumentException("Invalid AI review model or focus.");
        var before = NativeBackupReader.Read(backup);
        var rows = Describe(backup, out var root, out var library);
        if (selected.Ordinal < 0 || selected.Ordinal >= library.Count ||
            rows[selected.Ordinal].SourceSha256 != selected.SourceSha256 ||
            !rows[selected.Ordinal].Editable)
            throw new InvalidDataException("The saved deck changed. Reopen before attaching an AI review.");
        var row = (JsonObject)library[selected.Ordinal]!;
        string fingerprint = ReviewFingerprint(rows[selected.Ordinal].Format,
            rows[selected.Ordinal].Commander,
            ParseMainboard(rows[selected.Ordinal].MainboardText));
        row["aiReview"] = new JsonObject
        {
            ["schema"] = 1,
            ["markdown"] = markdown,
            ["model"] = model,
            ["mode"] = mode,
            ["savedUtc"] = DateTimeOffset.UtcNow.ToString("O"),
            ["deckFingerprint"] = fingerprint
        };
        byte[] output = JsonSerializer.SerializeToUtf8Bytes(root);
        VerifyOtherSections(before, NativeBackupReader.Read(output),
            before.Decks, before.DeckRevisions);
        return output;
    }

    /// <summary>
    /// Duplicate precisely one saved deck using a new ID and no revision
    /// history or Arena sync link. No ownership, printing, or source deck
    /// is modified. Complete previous SQLite workspace is backed up by caller.
    /// </summary>
    public static byte[] Duplicate(byte[] backup, DeckRow selected)
    {
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(selected);
        var before = NativeBackupReader.Read(backup);
        var rows = Describe(backup, out var root, out var library);
        if (selected.Ordinal < 0 || selected.Ordinal >= library.Count ||
            rows[selected.Ordinal].SourceSha256 != selected.SourceSha256)
            throw new InvalidDataException("The selected deck changed since it was displayed.");
        if (library.Count >= 150_000)
            throw new InvalidDataException("Maximum saved decks reached.");

        var original = (JsonObject)library[selected.Ordinal]!;
        var clone = (JsonObject)original.DeepClone();
        clone["id"] = "deck_native_" + Guid.NewGuid().ToString("N");
        clone["name"] = CheckedText(selected.Name + " — Copy",
            "Duplicated deck name", 120, true);
        clone["revisions"] = new JsonArray();
        clone["arenaDeckId"] = "";
        clone["arenaSyncedAt"] = "";
        clone["updated"] = DateTimeOffset.UtcNow.ToString("O");
        library.Add(clone);

        byte[] output = JsonSerializer.SerializeToUtf8Bytes(root);
        var after = NativeBackupReader.Read(output);
        VerifyOtherSections(before, after, before.Decks + 1, before.DeckRevisions);
        return output;
    }

    public static byte[] Delete(byte[] backup, DeckRow selected)
    {
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(selected);
        var before = NativeBackupReader.Read(backup);
        var rows = Describe(backup, out var root, out var library);
        if (selected.Ordinal < 0 || selected.Ordinal >= library.Count ||
            rows[selected.Ordinal].SourceSha256 != selected.SourceSha256)
            throw new InvalidDataException(
                "The selected deck changed since it was displayed.");
        int revisions = rows[selected.Ordinal].Revisions;
        library.RemoveAt(selected.Ordinal);
        byte[] output = JsonSerializer.SerializeToUtf8Bytes(root);
        var after = NativeBackupReader.Read(output);
        VerifyOtherSections(before, after, before.Decks - 1,
            before.DeckRevisions - revisions);
        return output;
    }
}

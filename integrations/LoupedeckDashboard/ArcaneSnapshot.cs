using System.Text.Json;

namespace Loupedeck.ArcaneVaultDashboard;

/// <summary>
/// Read-only projection of Arcane Vault's existing Xeneon/Stream Deck snapshot.
/// Missing/partial updates are normal: the native exporter replaces the file
/// atomically and may publish records before image metadata is available.
/// No user collection, game log or match-history database is opened here.
/// </summary>
internal static class ArcaneSnapshot
{
    internal sealed record Deck(string Id, string Name, int Wins, int Losses, string Format,
        string ImagePath, IReadOnlyList<string>? RecentResults = null);
    internal sealed record SetProgress(string Code, string Name, int Owned, int Total);
    internal sealed record State(IReadOnlyList<Deck> Decks, string Rank, string Value,
        string Updated, string Status, string ActiveDeckId = "", string SyncStatus = "—",
        string RecentMatch = "—", string AppPath = "",
        string LimitedRank = "—", IReadOnlyList<SetProgress>? Sets = null,
        int SetsOwned = 0, int SetsTotal = 0, DateTimeOffset? SeasonEnd = null);

    private static string Root => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ArcaneVault");

    internal static string SnapshotPath => Path.Combine(Root, "streamdeck.json");

    private static readonly object Gate = new();
    private static string selectedDeckId = "";
    private static State? lastGood;
    private static bool selectionLoaded;
    private static string selectedSetCode = "";
    internal static string SelectedSetCode
    {
        get { lock(Gate) { LoadSelection(); return selectedSetCode; } }
    }
    private static string SelectionPath => Path.Combine(Root, "loupedeck-selection.json");

    private static void LoadSelection()
    {
        if (selectionLoaded) return;
        selectionLoaded = true;
        try
        {
            if (!File.Exists(SelectionPath) || new FileInfo(SelectionPath).Length > 4096) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(SelectionPath));
            selectedDeckId = GetString(doc.RootElement, "deckId");
            selectedSetCode = GetString(doc.RootElement, "setCode");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
            or JsonException or ArgumentException) { }
    }

    private static void SaveSelection()
    {
        try
        {
            Directory.CreateDirectory(Root);
            string stage = SelectionPath + ".tmp";
            File.WriteAllText(stage, JsonSerializer.Serialize(new { deckId = selectedDeckId, setCode = selectedSetCode }));
            File.Move(stage, SelectionPath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
    internal static event Action? SelectionChanged;

    private static void NotifyChanged() => SelectionChanged?.Invoke();

    internal static State Read()
    {
        if (!File.Exists(SnapshotPath))
            return lastGood ?? new(Array.Empty<Deck>(), "—", "—", "—",
                "Arcane Vault snapshot not found. Start Arcane Vault.");
        try
        {
            if (new FileInfo(SnapshotPath).Length > 8 * 1024 * 1024)
                throw new IOException("Snapshot exceeds 8MB.");
            using var data = JsonDocument.Parse(File.ReadAllText(SnapshotPath));
            var root = data.RootElement;
            var decks = new List<Deck>();
            if (root.TryGetProperty("decks", out var arr) &&
                arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var deck in arr.EnumerateArray().Take(1000))
                {
                    string id = GetString(deck, "id");
                    string name = GetString(deck, "name");
                    if (id.Length == 0 || name.Length == 0) continue;
                    var history = new List<string>();
                    if (deck.TryGetProperty("matchHistory", out var matches) &&
                        matches.ValueKind == JsonValueKind.Array)
                        foreach (var item in matches.EnumerateArray().Take(20))
                        {
                            var outcome = GetString(item, "result").ToLowerInvariant();
                            if (outcome is "win" or "loss") history.Add(outcome);
                        }
                    decks.Add(new Deck(id, name, GetInt(deck, "wins"), GetInt(deck, "losses"),
                        GetString(deck, "format"), GetString(deck, "keyImagePath"),
                        history));
                }
            }
            string rank = "—";
            if (root.TryGetProperty("rank", out var r) && r.ValueKind == JsonValueKind.Object)
            {
                string cls = GetString(r, "constructedClass");
                int level = GetInt(r, "constructedLevel");
                rank = cls.Length == 0 ? "—" : cls + (level > 0 ? " " + level : "");
            }
            string value = "—";
            if (root.TryGetProperty("collection", out var c) &&
                c.ValueKind == JsonValueKind.Object &&
                c.TryGetProperty("value", out var val) &&
                val.ValueKind == JsonValueKind.Number)
                value = "$" + val.GetDecimal().ToString("N0");
            var sync = root.TryGetProperty("sync", out var syncNode)
                ? GetString(syncNode, "status") : "";
            var recent = "—";
            if (root.TryGetProperty("recentMatch", out var match))
            {
                string outcome = GetString(match, "result");
                string deckName = GetString(match, "deckName");
                if (outcome.Length > 0) recent = outcome.ToUpperInvariant() +
                    (deckName.Length > 0 ? " · " + deckName : "");
            }
            string limited = "—";
            if (root.TryGetProperty("rank", out var rr) && rr.ValueKind == JsonValueKind.Object)
            {
                var tier = GetString(rr, "limitedClass");
                int division = GetInt(rr, "limitedLevel");
                if (tier.Length > 0) limited = tier + (division > 0 ? " " + division : "");
            }
            var sets = new List<SetProgress>();
            int ownedSlots = 0, totalSlots = 0;
            if (root.TryGetProperty("setProgress", out var progress) &&
                progress.ValueKind == JsonValueKind.Object)
            {
                ownedSlots = GetInt(progress, "ownedSlots");
                totalSlots = GetInt(progress, "totalSlots");
                if (progress.TryGetProperty("sets", out var setList) &&
                    setList.ValueKind == JsonValueKind.Array)
                    foreach (var set in setList.EnumerateArray().Take(2000))
                    {
                        var code = GetString(set, "code");
                        var name = GetString(set, "name");
                        int owned = GetInt(set, "owned"), total = GetInt(set, "total");
                        if (code.Length > 0 && owned > 0 && total > 0)
                            sets.Add(new SetProgress(code, name, owned, total));
                    }
            }
            DateTimeOffset? seasonEnd = null;
            if (root.TryGetProperty("season", out var season) &&
                DateTimeOffset.TryParse(GetString(season, "endsUtc"),
                    out var end) && end > DateTimeOffset.UtcNow &&
                end < DateTimeOffset.UtcNow.AddDays(65))
                seasonEnd = end;
            var state = new State(decks, rank, value, GetString(root, "publishedUtc"),
                "Connected", GetString(root, "activeDeckId"),
                sync.Length > 0 ? sync : "—", recent, GetString(root, "appPath"),
                limited, sets, ownedSlots, totalSlots, seasonEnd);
            lastGood = state;
            return state;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            JsonException or FormatException or OverflowException)
        {
            return lastGood ?? new(Array.Empty<Deck>(), "—", "—", "—",
                "Snapshot unavailable: " + ex.Message);
        }
    }

    private static string GetString(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    private static int GetInt(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)
            ? number : 0;

    internal static Deck? Selected(State state)
    {
        lock (Gate)
        {
            LoadSelection();
            return state.Decks.FirstOrDefault(d => d.Id == selectedDeckId) ??
                state.Decks.FirstOrDefault();
        }
    }

    internal static Deck? Move(int diff)
    {
        Deck? selected;
        lock (Gate)
        {
            LoadSelection();
            var state = Read();
            if (state.Decks.Count == 0) return null;
            int index = state.Decks.ToList().FindIndex(d => d.Id == selectedDeckId);
            if (index < 0) index = 0;
            else index = ((index + diff) % state.Decks.Count + state.Decks.Count) %
                state.Decks.Count;
            selectedDeckId = state.Decks[index].Id;
            SaveSelection();
            selected = state.Decks[index];
        }
        NotifyChanged();
        return selected;
    }

    internal static void ResetSelection()
    {
        lock (Gate)
        {
            selectedDeckId = "";
            SaveSelection();
        }
        NotifyChanged();
    }

    internal static SetProgress? SelectedSet(State state)
    {
        lock (Gate)
        {
            LoadSelection();
            var choices = state.Sets ?? [];
            return choices.FirstOrDefault(x =>
                string.Equals(x.Code, selectedSetCode, StringComparison.OrdinalIgnoreCase));
        }
    }

    internal static void MoveSet(int diff)
    {
        var state = Read();
        var choices = state.Sets ?? [];
        if (choices.Count == 0) return;
        lock (Gate)
        {
            LoadSelection();
            int index = choices.ToList().FindIndex(x =>
                string.Equals(x.Code, selectedSetCode, StringComparison.OrdinalIgnoreCase));
            index = index < 0 ? 0 : ((index + diff) % choices.Count + choices.Count) % choices.Count;
            selectedSetCode = choices[index].Code;
            SaveSelection();
        }
        NotifyChanged();
    }

    internal static void ResetSet()
    {
        lock (Gate)
        {
            selectedSetCode = "";
            SaveSelection();
        }
        NotifyChanged();
    }

    internal static Deck? Current(State state) =>
        state.Decks.FirstOrDefault(d =>
            string.Equals(d.Id, state.ActiveDeckId, StringComparison.OrdinalIgnoreCase));

    internal static bool OpenApplication()
    {
        string path = Read().AppPath;
        if (!Path.IsPathFullyQualified(path) ||
            !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(path)) return false;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path)
            {
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception
            or IOException or InvalidOperationException) { return false; }
    }

    internal static void RequestRefresh()
    {
        // This request is consumed by the existing native exporter. It does
        // not touch match records or persist any selection in the user workspace.
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "streamdeck-refresh.request"),
            DateTimeOffset.UtcNow.ToString("O"));
    }
}

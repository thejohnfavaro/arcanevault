using System.Security.Cryptography;

namespace ArcaneVault.Next.Collection;

/// <summary>
/// Temporary, offline goldfish session based on the current deck draft.
/// Card movement is manual: there is no rules engine or disk persistence.
/// </summary>
public sealed class NativeDeckPlaytest
{
    public enum Zone { Library, Hand, Battlefield, Graveyard, Exile, Command }
    public sealed record Card(int Id, string Name, bool Tapped = false)
    {
        public string Display => (Tapped ? "↷ " : "") + Name;
    }
    private sealed record Snapshot(Dictionary<Zone, List<Card>> Zones,
        int Turn, int Mulligans, int BottomRemaining);
    private readonly Dictionary<Zone, List<Card>> zones = Enum.GetValues<Zone>()
        .ToDictionary(z => z, _ => new List<Card>());
    private readonly List<Card> original = [];
    private readonly Random random;
    private readonly Stack<Snapshot> undo = new();
    public int Turn { get; private set; }
    public int Mulligans { get; private set; }
    public int BottomRemaining { get; private set; }
    public bool CanUndo => undo.Count > 0;
    public int TotalCards => original.Count;

    public NativeDeckPlaytest(string mainboard, string? commander, string? format,
        int? seed = null)
    {
        random = new Random(seed ?? RandomNumberGenerator.GetInt32(int.MaxValue));
        int nextId = 0;
        foreach (var row in NativeDeckEditing.ParseMainboard(mainboard))
            for (int i = 0; i < row.Quantity; ++i)
                original.Add(new Card(++nextId, row.Name));
        bool commanderFormat = string.Equals(format?.Trim(), "Commander",
            StringComparison.OrdinalIgnoreCase) ||
            string.Equals(format?.Trim(), "Arena Brawl",
                StringComparison.OrdinalIgnoreCase);
        isCommander = commanderFormat && !string.IsNullOrWhiteSpace(commander);
        if (isCommander)
            original.Add(new Card(++nextId, commander.Trim()));
        if (original.Count == 0)
            throw new InvalidDataException("Add cards before starting a playtest.");
        NewGame();
    }

    public IReadOnlyList<Card> Cards(Zone zone) => zones[zone].AsReadOnly();
    public int Count(Zone zone) => zones[zone].Count;

    private Snapshot Capture() => new(
        zones.ToDictionary(k => k.Key, k => new List<Card>(k.Value)), Turn,
        Mulligans, BottomRemaining);
    private void SaveUndo()
    {
        undo.Push(Capture());
        if (undo.Count > 100)
        {
            // Preserve the newest snapshots only, with bounded memory.
            var recent = undo.Take(100).Reverse().ToArray();
            undo.Clear();
            foreach (var item in recent) undo.Push(item);
        }
    }
    public bool Undo()
    {
        if (!undo.TryPop(out var snapshot)) return false;
        foreach (var zone in zones.Keys.ToArray())
        {
            zones[zone].Clear();
            zones[zone].AddRange(snapshot.Zones[zone]);
        }
        Turn = snapshot.Turn;
        Mulligans = snapshot.Mulligans;
        BottomRemaining = snapshot.BottomRemaining;
        return true;
    }
    private void Shuffle()
    {
        var library = zones[Zone.Library];
        for (int i = library.Count - 1; i > 0; --i)
        {
            int j = random.Next(i + 1);
            (library[i], library[j]) = (library[j], library[i]);
        }
    }
    public void NewGame()
    {
        foreach (var pile in zones.Values) pile.Clear();
        foreach (var card in original)
        {
            // The separate commander starts in the command zone.
            if (card.Id == original.Count && original.Count > 0 &&
                isCommander) zones[Zone.Command].Add(card);
            else zones[Zone.Library].Add(card);
        }
        Shuffle();
        Turn = 1;
        Mulligans = 0;
        BottomRemaining = 0;
        undo.Clear();
        DrawInternal(7);
    }

    private readonly bool isCommander = false;

    private int DrawInternal(int count)
    {
        int drawn = 0;
        while (drawn < count && zones[Zone.Library].Count > 0)
        {
            var library = zones[Zone.Library];
            var card = library[^1];
            library.RemoveAt(library.Count - 1);
            zones[Zone.Hand].Add(card);
            drawn++;
        }
        return drawn;
    }
    private void RequireReady()
    {
        if (BottomRemaining > 0)
            throw new InvalidOperationException(
                $"Bottom {BottomRemaining} more hand card(s) to finish the mulligan.");
    }
    public int Draw(int count = 1)
    {
        RequireReady();
        if (count < 1 || count > 20) throw new ArgumentOutOfRangeException(nameof(count));
        SaveUndo();
        return DrawInternal(count);
    }
    public void ShuffleLibrary()
    {
        RequireReady();
        SaveUndo();
        Shuffle();
    }
    public void Mulligan()
    {
        if (Turn != 1 || zones[Zone.Battlefield].Count > 0 ||
            zones[Zone.Graveyard].Count > 0 || zones[Zone.Exile].Count > 0 ||
            Mulligans >= 7)
            throw new InvalidOperationException("Mulligans are only available before play.");
        SaveUndo();
        zones[Zone.Library].AddRange(zones[Zone.Hand]);
        zones[Zone.Hand].Clear();
        Shuffle();
        Mulligans++;
        BottomRemaining = Mulligans;
        DrawInternal(7);
    }
    public void Bottom(int id)
    {
        if (BottomRemaining == 0)
            throw new InvalidOperationException("No cards need to be bottomed.");
        var card = zones[Zone.Hand].FirstOrDefault(x => x.Id == id) ??
            throw new InvalidOperationException("Select a card in your hand.");
        SaveUndo();
        zones[Zone.Hand].Remove(card);
        zones[Zone.Library].Insert(0, card with { Tapped = false });
        BottomRemaining--;
    }
    public void Move(int id, Zone from, Zone to)
    {
        RequireReady();
        if (from == to || from == Zone.Library)
            throw new InvalidOperationException("Choose a different destination.");
        var card = zones[from].FirstOrDefault(x => x.Id == id) ??
            throw new InvalidOperationException("Select a card first.");
        SaveUndo();
        zones[from].Remove(card);
        // Library cards are added on top; bottoming is a separate action.
        zones[to].Add(card with { Tapped = false });
    }
    public void ToggleTap(int id)
    {
        RequireReady();
        var pile = zones[Zone.Battlefield];
        var index = pile.FindIndex(x => x.Id == id);
        if (index < 0) throw new InvalidOperationException("Select a battlefield card.");
        SaveUndo();
        pile[index] = pile[index] with { Tapped = !pile[index].Tapped };
    }
    public int NextTurn()
    {
        RequireReady();
        SaveUndo();
        Turn++;
        var pile = zones[Zone.Battlefield];
        for (int i = 0; i < pile.Count; i++)
            pile[i] = pile[i] with { Tapped = false };
        return DrawInternal(1);
    }
    public bool HasConsistentCards() =>
        zones.Values.SelectMany(x => x).Select(x => x.Id).OrderBy(x => x)
            .SequenceEqual(original.Select(x => x.Id).OrderBy(x => x));
}

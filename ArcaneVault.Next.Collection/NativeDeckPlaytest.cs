using System.Security.Cryptography;

namespace ArcaneVault.Next.Collection;

/// <summary>
/// Temporary, offline goldfish session based on the current deck draft.
/// Card movement is manual: there is no rules engine or disk persistence.
/// </summary>
public sealed partial class NativeDeckPlaytest
{
    public enum Zone { Library, Hand, Battlefield, Graveyard, Exile, Command }
    public sealed record Card(int Id, string Name, bool Tapped = false,
        bool IsToken = false, int PlusOneCounters = 0)
    {
        // UI-only count, not part of deck composition or the stored playtest.
        public int DisplayCopies { get; init; } = 1;
        public string Display => (Tapped ? "↷ TAPPED · " : "") + Name +
            (DisplayCopies > 1 ? $" ×{DisplayCopies}" : "") +
            (PlusOneCounters > 0 ? $"  (+1/+1 ×{PlusOneCounters})" : "");
    }
    private sealed record Snapshot(Dictionary<Zone, List<Card>> Zones,
        int Turn, int Mulligans, int BottomRemaining, int NextTokenId, int Life,
        List<OpeningSample> Openings, List<PlayEvent> Events);
    private readonly Dictionary<Zone, List<Card>> zones = Enum.GetValues<Zone>()
        .ToDictionary(z => z, _ => new List<Card>());
    private readonly List<Card> original = [];
    private readonly Random random;
    private readonly Stack<Snapshot> undo = new();
    private int nextTokenId;
    public int Turn { get; private set; }
    public int Life { get; private set; }
    public int StartingLife { get; }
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
        StartingLife = commanderFormat ? (string.Equals(format?.Trim(), "Arena Brawl",
            StringComparison.OrdinalIgnoreCase) ? 25 : 40) : 20;
        if (isCommander)
            original.Add(new Card(++nextId, commander.Trim()));
        if (original.Count == 0)
            throw new InvalidDataException("Add cards before starting a playtest.");
        NewGame();
    }

    public IReadOnlyList<Card> Cards(Zone zone) => zones[zone].AsReadOnly();
    public int Count(Zone zone) => zones[zone].Count;

    /// <summary>
    /// Optional UI grouping for otherwise identical playtest tokens.
    /// Every action on a tile still targets exactly one real token Id.
    /// Never combines different counter or tapped states.
    /// </summary>
    public IReadOnlyList<Card> VisibleBattlefield(bool groupTokens)
    {
        var cards = zones[Zone.Battlefield];
        if (!groupTokens) return cards.AsReadOnly();
        var visible = new List<Card>();
        var positions = new Dictionary<(string Name, bool Tapped, int Counters), int>();
        foreach (var card in cards)
        {
            if (!card.IsToken)
            {
                visible.Add(card);
                continue;
            }
            var key = (card.Name, card.Tapped, card.PlusOneCounters);
            if (positions.TryGetValue(key, out var position))
            {
                var old = visible[position];
                visible[position] = old with { DisplayCopies = old.DisplayCopies + 1 };
            }
            else
            {
                positions[key] = visible.Count;
                visible.Add(card);
            }
        }
        return visible.AsReadOnly();
    }


    private Snapshot Capture() => new(
        zones.ToDictionary(k => k.Key, k => new List<Card>(k.Value)), Turn,
        Mulligans, BottomRemaining, nextTokenId, Life,
        new List<OpeningSample>(openings), new List<PlayEvent>(events));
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
        nextTokenId = snapshot.NextTokenId;
        Life = snapshot.Life;
        openings.Clear(); openings.AddRange(snapshot.Openings);
        events.Clear(); events.AddRange(snapshot.Events);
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
        ArchiveCurrentGame();
        openings.Clear(); events.Clear();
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
        Life = StartingLife;
        Mulligans = 0;
        BottomRemaining = 0;
        nextTokenId = original.Count;
        undo.Clear();
        DrawInternal(7);
        TrackOpening();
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
        return DrawTracked(count);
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
        TrackOpening();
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
        // A land play is counted only when moved from hand to battlefield.
        if (!card.IsToken && from == Zone.Hand && to == Zone.Battlefield)
            events.Add(new PlayEvent(Turn, "played", card.Name));
        // Tokens cease to exist when they leave the battlefield.
        if (!card.IsToken || to == Zone.Battlefield)
            zones[to].Add(card with { Tapped = false,
                PlusOneCounters = to == Zone.Battlefield ? card.PlusOneCounters : 0 });
    }
    /// <summary>Create tabletop-only token pieces; never enters deck ownership.</summary>
    public void CreateTokens(string name, int count = 1)
    {
        RequireReady();
        name = name?.Trim() ?? "";
        if (name.Length is < 1 or > 80 || name.Any(char.IsControl) ||
            count is < 1 or > 10)
            throw new ArgumentException("Enter a token name and a quantity from 1 to 10.");
        if (zones[Zone.Battlefield].Count(x => x.IsToken) + count > 100)
            throw new InvalidOperationException("The playtest supports up to 100 tokens.");
        SaveUndo();
        for (int i = 0; i < count; ++i)
            zones[Zone.Battlefield].Add(new Card(++nextTokenId, name,
                IsToken: true));
    }

    public void ChangeLife(int delta)
    {
        RequireReady();
        if (delta is < -100 or > 100 || delta == 0 ||
            (long)Life + delta is < -999 or > 999)
            throw new ArgumentOutOfRangeException(nameof(delta));
        SaveUndo();
        Life += delta;
    }

    public void ChangeCounters(int id, int delta)
    {
        RequireReady();
        var cards = zones[Zone.Battlefield];
        int index = cards.FindIndex(c => c.Id == id);
        if (index < 0 || delta is not (-1 or 1))
            throw new InvalidOperationException("Select a battlefield card.");
        int next = cards[index].PlusOneCounters + delta;
        if (next is < 0 or > 999)
            throw new InvalidOperationException("Counter limit reached.");
        SaveUndo();
        cards[index] = cards[index] with { PlusOneCounters = next };
    }

    public void ReorderBattlefield(int id, int step)
    {
        RequireReady();
        var cards = zones[Zone.Battlefield];
        int index = cards.FindIndex(c => c.Id == id);
        int next = index + step;
        if (index < 0 || step is not (-1 or 1) || next < 0 || next >= cards.Count)
            throw new InvalidOperationException("Card cannot move further in this direction.");
        SaveUndo();
        (cards[index], cards[next]) = (cards[next], cards[index]);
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
        return DrawTracked(1);
    }
    public bool HasConsistentCards()
    {
        var all = zones.Values.SelectMany(x => x).ToArray();
        return all.Select(x => x.Id).Distinct().Count() == all.Length &&
            all.Where(x => !x.IsToken).Select(x => x.Id).OrderBy(x => x)
                .SequenceEqual(original.Select(x => x.Id).OrderBy(x => x)) &&
            all.Where(x => x.IsToken).All(x => x.Id > original.Count &&
                x.Id <= nextTokenId && x.Name.Length > 0);
    }
}

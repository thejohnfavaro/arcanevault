using ArcaneVault.Next.Collection;

internal static class NativeDeckPlaytestChecks
{
    private static void Must(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException("Deck playtest: " + message);
    }

    public static void Run()
    {
        var originalDraft = "8 Island\n3 Sol Ring\n1 Opt";
        var play = new NativeDeckPlaytest(originalDraft,
            "Test Commander", "Commander", seed: 42);
        Must(play.TotalCards == 13 &&
             play.Count(NativeDeckPlaytest.Zone.Command) == 1 &&
             play.Count(NativeDeckPlaytest.Zone.Hand) == 7 &&
             play.Count(NativeDeckPlaytest.Zone.Library) == 5 &&
             play.HasConsistentCards(), "Opening hands must conserve each copy and separate commander.");

        var commander = play.Cards(NativeDeckPlaytest.Zone.Command).Single();
        play.Move(commander.Id, NativeDeckPlaytest.Zone.Command,
            NativeDeckPlaytest.Zone.Battlefield);
        Must(play.Count(NativeDeckPlaytest.Zone.Command) == 0 &&
             play.Count(NativeDeckPlaytest.Zone.Battlefield) == 1,
             "Commander should move manually between command and battlefield.");
        play.ToggleTap(commander.Id);
        Must(play.Cards(NativeDeckPlaytest.Zone.Battlefield).Single().Tapped,
             "Battlefield cards must support tap/untap.");
        Must(play.Undo() &&
             !play.Cards(NativeDeckPlaytest.Zone.Battlefield).Single().Tapped,
             "Undo must restore tap state.");
        Must(play.Undo() &&
             play.Count(NativeDeckPlaytest.Zone.Command) == 1 &&
             play.HasConsistentCards(), "Undo must restore commander zone.");

        play.Mulligan();
        Must(play.Mulligans == 1 && play.BottomRemaining == 1 &&
             play.Count(NativeDeckPlaytest.Zone.Hand) == 7 &&
             play.HasConsistentCards(), "London mulligan must redraw seven and require one bottom.");
        bool blocked = false;
        try { play.NextTurn(); }
        catch (InvalidOperationException) { blocked = true; }
        Must(blocked && play.BottomRemaining == 1,
            "Turn progression must wait for mulligan bottom selection.");
        var bottomCard = play.Cards(NativeDeckPlaytest.Zone.Hand)[0];
        play.Bottom(bottomCard.Id);
        Must(play.BottomRemaining == 0 && play.Count(NativeDeckPlaytest.Zone.Hand) == 6 &&
             play.HasConsistentCards(), "Bottoming must put one card in library without losing it.");
        Must(play.Undo() && play.BottomRemaining == 1 &&
             play.Count(NativeDeckPlaytest.Zone.Hand) == 7,
             "Undo must restore mulligan bottom selection.");
        play.Bottom(bottomCard.Id);

        var moved = play.Cards(NativeDeckPlaytest.Zone.Hand)[0];
        play.Move(moved.Id, NativeDeckPlaytest.Zone.Hand,
            NativeDeckPlaytest.Zone.Battlefield);
        play.ToggleTap(moved.Id);
        play.NextTurn();
        Must(play.Turn == 2 &&
             !play.Cards(NativeDeckPlaytest.Zone.Battlefield).Single().Tapped &&
             play.HasConsistentCards(), "Next turn must untap, draw, and conserve copies.");

        play.NewGame();
        Must(play.Turn == 1 && play.Mulligans == 0 &&
             play.Count(NativeDeckPlaytest.Zone.Hand) == 7 &&
             play.Count(NativeDeckPlaytest.Zone.Command) == 1 &&
             !play.CanUndo && play.HasConsistentCards(),
             "New game must reset every zone and session state.");

        play.CreateTokens("Soldier", 3);
        Must(play.Count(NativeDeckPlaytest.Zone.Battlefield) == 3 &&
             play.Cards(NativeDeckPlaytest.Zone.Battlefield).All(x => x.IsToken) &&
             play.HasConsistentCards(), "Generated tokens must be separate from deck cards.");
        Must(play.VisibleBattlefield(true).Count == 1 &&
             play.VisibleBattlefield(true)[0].DisplayCopies == 3 &&
             play.VisibleBattlefield(false).Count == 3 &&
             play.Count(NativeDeckPlaytest.Zone.Battlefield) == 3,
             "Grouping must display identical tokens together without altering the session.");
        int tokenId = play.Cards(NativeDeckPlaytest.Zone.Battlefield)[0].Id;
        play.ToggleTap(tokenId);
        Must(play.Cards(NativeDeckPlaytest.Zone.Battlefield).Any(x =>
            x.Id == tokenId && x.Tapped), "Tokens must tap like regular permanents.");
        Must(play.VisibleBattlefield(true).Count == 2 &&
             play.VisibleBattlefield(true).Sum(c => c.DisplayCopies) == 3 &&
             play.HasConsistentCards(),
             "Tapped tokens must not be grouped with untapped copies.");
        play.ChangeCounters(tokenId, 1);
        Must(play.VisibleBattlefield(true).Count == 2 &&
             play.VisibleBattlefield(true).Sum(c => c.DisplayCopies) == 3,
             "Countered token groups must preserve all individual card IDs.");
        play.Move(tokenId, NativeDeckPlaytest.Zone.Battlefield,
            NativeDeckPlaytest.Zone.Graveyard);
        Must(play.Count(NativeDeckPlaytest.Zone.Graveyard) == 0 &&
             play.Count(NativeDeckPlaytest.Zone.Battlefield) == 2 &&
             play.HasConsistentCards(), "Tokens must cease to exist when leaving the battlefield.");
        Must(play.Undo() && play.Count(NativeDeckPlaytest.Zone.Battlefield) == 3 &&
             play.HasConsistentCards(), "Undo must restore a removed token.");
        play.NewGame();
        Must(play.Count(NativeDeckPlaytest.Zone.Battlefield) == 0 &&
             play.HasConsistentCards(), "Reset must remove temporary tokens.");
        bool invalidToken = false;
        try { play.CreateTokens("", 1); }
        catch (ArgumentException) { invalidToken = true; }
        Must(invalidToken, "Blank tokens must be rejected.");

        Must(play.Life == 40 && play.StartingLife == 40,
             "Commander life should initialize to 40.");
        play.ChangeLife(-5);
        Must(play.Life == 35 && play.Undo() && play.Life == 40,
             "Life changes must support Undo.");
        var counterCard = play.Cards(NativeDeckPlaytest.Zone.Hand)[0];
        play.Move(counterCard.Id, NativeDeckPlaytest.Zone.Hand,
            NativeDeckPlaytest.Zone.Battlefield);
        play.ChangeCounters(counterCard.Id, 1);
        Must(play.Cards(NativeDeckPlaytest.Zone.Battlefield)
                .Single(c => c.Id == counterCard.Id).PlusOneCounters == 1,
             "+1/+1 counters should be stored per card.");
        Must(play.Undo() &&
             play.Cards(NativeDeckPlaytest.Zone.Battlefield)
                .Single(c => c.Id == counterCard.Id).PlusOneCounters == 0,
             "Counter changes must be undoable.");
        play.ChangeCounters(counterCard.Id, 1);
        var otherCard = play.Cards(NativeDeckPlaytest.Zone.Hand)[0];
        play.Move(otherCard.Id, NativeDeckPlaytest.Zone.Hand,
            NativeDeckPlaytest.Zone.Battlefield);
        play.ReorderBattlefield(otherCard.Id, -1);
        Must(play.Cards(NativeDeckPlaytest.Zone.Battlefield)[0].Id == otherCard.Id &&
             play.Undo() &&
             play.Cards(NativeDeckPlaytest.Zone.Battlefield)[0].Id == counterCard.Id,
             "Battlefield ordering must be reversible.");
        play.Move(counterCard.Id, NativeDeckPlaytest.Zone.Battlefield,
            NativeDeckPlaytest.Zone.Graveyard);
        Must(play.Cards(NativeDeckPlaytest.Zone.Graveyard)
                .Single(c => c.Id == counterCard.Id).PlusOneCounters == 0 &&
             play.HasConsistentCards(),
             "Counters must be removed on departure from the battlefield.");
        play.NewGame();
        Must(play.Life == 40 && play.Count(NativeDeckPlaytest.Zone.Battlefield) == 0,
             "Reset must restore life and clear battlefield state.");
        bool invalidLife = false;
        try { play.ChangeLife(101); }
        catch (ArgumentOutOfRangeException) { invalidLife = true; }
        Must(invalidLife, "Unbounded life adjustments must be rejected.");

        bool IsTestLand(string name) => name.Contains("Island", StringComparison.OrdinalIgnoreCase);
        var analytics = new NativeDeckPlaytest("12 Island\n12 Opt", null, "Arena Standard", 17);
        var initial = analytics.Analyze(IsTestLand);
        Must(initial.Games == 1 && initial.OpeningHands == 1 &&
             initial.CurrentTurn == 1 && initial.Turns.Count == 1 &&
             initial.CurrentOpeningLands is >= 0 and <= 7,
             "New playtest should record an opening seven and an initial turn.");
        analytics.Mulligan();
        Must(analytics.Analyze(IsTestLand).OpeningHands == 2 &&
             analytics.Analyze(IsTestLand).Mulligans == 1,
             "Mulligans should record additional opening-hand samples.");
        Must(analytics.Undo() &&
             analytics.Analyze(IsTestLand).OpeningHands == 1 &&
             analytics.Analyze(IsTestLand).Mulligans == 0,
             "Undo should remove the reverted opening sample.");
        var landInHand = analytics.Cards(NativeDeckPlaytest.Zone.Hand)
            .First(c => IsTestLand(c.Name));
        analytics.Move(landInHand.Id, NativeDeckPlaytest.Zone.Hand,
            NativeDeckPlaytest.Zone.Battlefield);
        Must(analytics.Analyze(IsTestLand).CurrentLandsPlayed == 1 &&
             analytics.Analyze(IsTestLand).Turns[0].LandsPlayed == 1,
             "Only a manual land move from hand to battlefield counts as a land play.");
        Must(analytics.Undo() && analytics.Analyze(IsTestLand).CurrentLandsPlayed == 0,
             "Undo must roll back land-play analytics.");
        analytics.Move(landInHand.Id, NativeDeckPlaytest.Zone.Hand,
            NativeDeckPlaytest.Zone.Battlefield);
        analytics.NextTurn();
        analytics.NextTurn();
        Must(analytics.Analyze(IsTestLand).CurrentTurn == 3 &&
             analytics.Analyze(IsTestLand).Turns.Count == 3 &&
             analytics.Analyze(IsTestLand).Turns[1].CardsDrawn == 1 &&
             analytics.Analyze(IsTestLand).TrialsReachingTurnThree == 1,
             "Turn progression should record card draws and land-play curve.");
        string csv = analytics.AnalyticsCsv(IsTestLand);
        Must(csv.Contains("Turn,Cards drawn,Lands drawn,Land plays,Cumulative land plays") &&
             csv.Contains("Opening hands,") && !csv.Contains("Opt"),
             "CSV should contain aggregate statistics without card-name injection.");
        analytics.NewGame();
        Must(analytics.Analyze(IsTestLand).Games == 2 &&
             analytics.Analyze(IsTestLand).TrialsReachingTurnThree == 1 &&
             analytics.Analyze(IsTestLand).CurrentLandsPlayed == 0,
             "Starting a new trial should archive existing analytics but reset current counts.");
        Must(analytics.HasConsistentCards(),
             "Instrumenting the playtester must not change deck card conservation.");

        // Baselines are portable aggregates, not player decklists or collection data.
        var baselineTrial = new NativeDeckPlaytest("10 Island\n10 Opt", null,
            "Arena Standard", seed: 27);
        var baseline = baselineTrial.CaptureConsistency("Baseline", "Arena Standard",
            name => name == "Island");
        Must(baseline.DeckCards == 20 && baseline.DeckLands == 10 &&
             baseline.Trials == 1 && baseline.OpeningHands == 1 &&
             baseline.Schema == NativeDeckPlaytest.ComparisonSchema,
             "A baseline must include deck-land totals and current trial observations.");
        NativeDeckPlaytest.ValidateConsistency(baseline);
        var revisedTrial = new NativeDeckPlaytest("12 Island\n8 Opt", null,
            "Arena Standard", seed: 27);
        revisedTrial.NextTurn();
        revisedTrial.NextTurn();
        var revised = revisedTrial.CaptureConsistency("Revision", "Arena Standard",
            name => name == "Island");
        var diff = NativeDeckPlaytest.CompareConsistency(baseline, revised);
        Must(diff.Rows.Any(x => x.Metric == "Mainboard lands" &&
             x.Baseline == "10/20" && x.Candidate == "12/20") &&
             diff.Rows.Any(x => x.Metric == "Three land plays by turn 3" &&
             x.Difference == "—") &&
             diff.OpeningAssessment.Contains("Fewer than 10") &&
             diff.ConfidenceNote.Contains("not a controlled test"),
             "Comparisons must show grounded counts and warn about insufficient samples.");
        bool rejected = false;
        try { NativeDeckPlaytest.ValidateConsistency(baseline with
            { ZeroLandOpenings = 1000 }); }
        catch (InvalidDataException) { rejected = true; }
        Must(rejected, "Invalid or forged baseline counts must be rejected.");
        rejected = false;
        try { NativeDeckPlaytest.ValidateConsistency(baseline with
            { Schema = "unsupported-baseline-v8" }); }
        catch (InvalidDataException) { rejected = true; }
        Must(rejected, "Unknown baseline formats must be rejected.");
        string encoded = System.Text.Json.JsonSerializer.Serialize(baseline);
        var decoded = System.Text.Json.JsonSerializer.Deserialize<
            NativeDeckPlaytest.ConsistencySnapshot>(encoded);
        NativeDeckPlaytest.ValidateConsistency(decoded);
        Must(decoded!.DeckLands == 10 && !encoded.Contains("Island") &&
             !encoded.Contains("Opt"), 
             "Saved baseline must round-trip without individual card names.");
        var differentFormat = revised with { Format = "Commander" };
        Must(NativeDeckPlaytest.CompareConsistency(baseline, differentFormat)
            .OpeningAssessment.Contains("Different deck formats"),
            "Different deck formats must never be presented as directly comparable.");

        var standard = new NativeDeckPlaytest("10 Island", null, "Arena Standard", seed: 1);
        Must(standard.Life == 20 &&
             standard.Count(NativeDeckPlaytest.Zone.Command) == 0 &&
             standard.Count(NativeDeckPlaytest.Zone.Hand) == 7 &&
             standard.HasConsistentCards(),
             "60-card formats should playtest without a commander.");
        var fromHand = standard.Cards(NativeDeckPlaytest.Zone.Hand)[0];
        standard.Move(fromHand.Id, NativeDeckPlaytest.Zone.Hand,
            NativeDeckPlaytest.Zone.Graveyard);
        standard.Move(fromHand.Id, NativeDeckPlaytest.Zone.Graveyard,
            NativeDeckPlaytest.Zone.Exile);
        standard.Move(fromHand.Id, NativeDeckPlaytest.Zone.Exile,
            NativeDeckPlaytest.Zone.Library);
        Must(standard.HasConsistentCards() &&
             standard.Count(NativeDeckPlaytest.Zone.Library) == 4,
             "Zone movement must not duplicate or delete cards.");
        Must(originalDraft == "8 Island\n3 Sol Ring\n1 Opt",
             "The draft passed to playtest must remain unchanged.");
        Console.WriteLine("PASS: offline deck playtest, mulligan, bottom, zones, turn, undo and reset");
    }
}

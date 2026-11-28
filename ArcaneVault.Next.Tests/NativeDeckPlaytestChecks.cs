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

        var standard = new NativeDeckPlaytest("10 Island", null, "Arena Standard", seed: 1);
        Must(standard.Count(NativeDeckPlaytest.Zone.Command) == 0 &&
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

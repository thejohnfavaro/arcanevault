using ArcaneVault.Next.Collection;

internal static class NativeDeckRequiredTokensChecks
{
    private static void Must(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Required tokens: " + message);
    }

    public static void Run()
    {
        var tokens = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Thopter Maker",
                "Create two 1/1 colorless Thopter artifact creature tokens with flying."),
            new NativeDeckRequiredTokens.CardOracle("Thopter Maker Two",
                "Create a 1/1 colorless Thopter artifact creature token with flying."),
            new NativeDeckRequiredTokens.CardOracle("Treasure Maker",
                "Create a Treasure token."),
            new NativeDeckRequiredTokens.CardOracle("Irrelevant",
                "Whenever you sacrifice a Treasure, draw a card."),
            new NativeDeckRequiredTokens.CardOracle("Not In Deck",
                "Create a Food token.", 0)
        });
        Must(tokens.Count == 2, "expected distinct Thopter and Treasure token types");
        var thopter = tokens.Single(x => x.Name.Equals("Thopter", StringComparison.OrdinalIgnoreCase));
        Must(thopter.CreatedBy.Count == 2, "both Thopter producers must be shown");
        Must(tokens.Single(x => x.Name.Equals("Treasure", StringComparison.OrdinalIgnoreCase))
            .CreatedBy.SequenceEqual(new[] { "Treasure Maker" }),
            "only actual token creation should be included");
        Must(tokens.All(x => !x.NeedsReview),
            "ordinary named tokens should not need manual review");

        var uncommon = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Type-03 Borg Vessel",
                "Whenever you cast a spell, create a 1/1 colorless Borg artifact creature token."),
            new NativeDeckRequiredTokens.CardOracle("Locutus of Borg",
                "Whenever this creature deals combat damage to a player, create a 1/1 colorless Borg artifact creature token."),
            new NativeDeckRequiredTokens.CardOracle("Borg Cube",
                "Create X 1/1 colorless Borg artifact creature tokens, where X is the number of nonartifact creatures destroyed this way."),
            new NativeDeckRequiredTokens.CardOracle("Dinosaur Maker",
                "Create a 3/3 green Dinosaur creature token."),
            new NativeDeckRequiredTokens.CardOracle("Mite Maker",
                "Create two 1/1 colorless Phyrexian Mite artifact creature tokens."),
            new NativeDeckRequiredTokens.CardOracle("Bigger Borg",
                "Create a 4/4 colorless Borg artifact creature token.")
        });
        var borg = uncommon.Where(x => x.Name == "Borg").ToArray();
        Must(borg.Length == 2, "different Borg P/T must remain distinct");
        Must(borg.Single(x => x.Description.Contains("1/1")).CreatedBy.Count == 3,
            "Borg producers with different quantities must deduplicate");
        Must(borg.All(x => !x.NeedsReview), "explicit Borg identity should not be uncertain");
        Must(uncommon.Any(x => x.Name == "Dinosaur" && !x.NeedsReview),
            "unlisted creature subtype must be inferred");
        Must(uncommon.Any(x => x.Name == "Phyrexian Mite"),
            "multiword creature subtypes must be preserved");
        Must(uncommon.All(x => x.Name != "Other token"),
            "vague Other token label must not occur");

        var unknown = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Unknown effect",
                "Create a token.")
        });
        Must(unknown.Count == 1 &&
             unknown[0].Name.StartsWith("Unidentified", StringComparison.Ordinal) &&
             unknown[0].NeedsReview,
            "genuinely unidentified tokens need an explicit review label");
        const string MyriadText = "Myriad (Whenever this creature attacks, for each opponent other than defending player, you may create a token that's a copy of this creature that's tapped and attacking that player. Exile the tokens at end of combat.)";
        var myriadOnly = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Cybermen Squadron", MyriadText)
        });
        Must(myriadOnly.Count == 0,
            "Myriad reminder copies must not appear in required physical tokens");

        var mixed = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Two abilities",
                MyriadText + "\nCreate a Treasure token."),
            new NativeDeckRequiredTokens.CardOracle("Mirror Maker",
                "Create a token that's a copy of target artifact.")
        });
        Must(mixed.Count == 2 && mixed.Any(t => t.Name == "Treasure") &&
             mixed.Any(t => t.Name == "Copy token"),
            "Myriad must not suppress unrelated token abilities or other copy effects");
        Must(mixed.Single(t => t.Name == "Copy token").ReviewReason.Contains(
                "Copies another object", StringComparison.Ordinal),
            "copy effects must describe why a fixed physical token cannot be selected");

        var referential = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Choice",
                "Create two of those tokens.")
        });
        Must(referential.Count == 1 && referential[0].NeedsReview &&
             referential[0].ReviewReason.Contains("refers to tokens"),
            "referential token wording needs a concrete explanation");

        // Actual Conquest Mission (TRK) Oracle text: the second clause
        // adjusts quantity of the same Borg token, never adds a second type.
        var conquest = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Conquest Mission",
                "Create a 1/1 colorless Borg artifact creature token. If this enchantment has six or more quest counters on it, create two of those tokens instead."),
            new NativeDeckRequiredTokens.CardOracle("Independent",
                "Create a 1/1 colorless Borg artifact creature token.")
        });
        Must(conquest.Count == 1 && conquest[0].Name == "Borg" &&
             conquest[0].CreatedBy.Count == 2 && !conquest[0].NeedsReview,
            "Conquest Mission's 'of those' is another quantity of the same Borg token");
        var standaloneMyriad = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Cybermen Squadron",
                "Nonlegendary artifact creatures you control have myriad. (Whenever a creature with myriad attacks, for each opponent other than defending player, you may create a token copy that's tapped and attacking that player or a planeswalker they control. Exile the tokens at end of combat.)"),
            new NativeDeckRequiredTokens.CardOracle("Myriad and Food",
                "Creatures you control have myriad. (Whenever a creature with myriad attacks, for each opponent other than defending player, you may create a token that's a copy of that creature that's tapped and attacking. Exile those tokens at end of combat.)\nCreate a Food token.")
        });
        Must(standaloneMyriad.Count == 1 && standaloneMyriad[0].Name == "Food" &&
             standaloneMyriad[0].CreatedBy.SequenceEqual(new[] { "Myriad and Food" }),
            "Standalone Myriad reminder text must not create Copy token while real token creation survives");
        var unrelatedReference = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Two distinct types",
                "Create a Food token. Create a Treasure token. Create two of those tokens instead.")
        });
        Must(unrelatedReference.Count == 2 &&
             unrelatedReference.Any(t => t.Name == "Food") &&
             unrelatedReference.Any(t => t.Name == "Treasure"),
            "Contextual references should not produce a third unidentified token");
        var noAntecedent = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Missing antecedent", "Create two of those tokens.")
        });
        Must(noAntecedent.Count == 1 && noAntecedent[0].NeedsReview,
            "A genuinely absent antecedent should still be visible for review");

        Must(NativeDeckRequiredTokens.Analyze(Array.Empty<NativeDeckRequiredTokens.CardOracle>()).Count == 0,
            "empty deck should have no token requirements");
    }
}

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

        var unknown = NativeDeckRequiredTokens.Analyze(new[]
        {
            new NativeDeckRequiredTokens.CardOracle("Unusual",
                "Create a 3/3 green Dinosaur creature token.")
        });
        Must(unknown.Count == 1 && unknown[0].NeedsReview,
            "unrecognized token types must be marked for review");
        Must(NativeDeckRequiredTokens.Analyze(Array.Empty<NativeDeckRequiredTokens.CardOracle>()).Count == 0,
            "empty deck should have no token requirements");
    }
}

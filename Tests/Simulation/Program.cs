// Plays full computer-vs-computer games through the rules engine, without Unity.
// A game fails if it throws an exception, takes longer than 20 seconds or ends without a result.
//
// Usage: dotnet run -- <path to CardDatabase.json> [number of games, default 150]

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PTCG;

class CardFile
{
    public CardData[] cards = new CardData[0];
}

static class Program
{
    const int TimeoutMs = 20000;

    static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.WriteLine("Usage: dotnet run -- <path to CardDatabase.json> [number of games]");
            return 2;
        }

        var options = new JsonSerializerOptions { IncludeFields = true };
        var db = new CardDatabase(JsonSerializer.Deserialize<CardFile>(File.ReadAllText(args[0]), options).cards);
        int games = args.Length > 1 ? int.Parse(args[1]) : 150;

        int failed = 0;
        var turns = new List<int>();
        for (int seed = 0; seed < games; seed++)
        {
            string error = PlayGame(db, seed, out int turnCount);
            if (error == null) { turns.Add(turnCount); continue; }
            failed++;
            Console.WriteLine($"Game {seed} failed: {error}");
        }

        Console.WriteLine($"{db.all.Count} cards, {games} games, {failed} failed");
        if (turns.Count > 0) Console.WriteLine($"Average length: {turns.Average():F1} turns");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// Plays one game. The seed fixes the shuffles and the players' choices. Theme decks still vary between runs,
    /// because Decks.Theme uses string.GetHashCode, so every run also covers new decks.
    /// </summary>
    static string PlayGame(CardDatabase db, int seed, out int turnCount)
    {
        turnCount = 0;
        var rng = new Random(seed);

        // Theme decks in most games, with a random deck on one side in two games out of three.
        var deckA = seed % 3 == 2 ? Decks.RandomDeck(db, seed * 13 + 1) : ThemeDeck(db, rng, seed);
        var deckB = seed % 3 == 1 ? Decks.RandomDeck(db, seed * 17 + 5) : ThemeDeck(db, rng, seed + 100);

        var game = new Game(db, seed);
        game.AddPlayer(0, "Player A", new AIController(0, seed), Decks.Resolve(db, deckA), deckA.name);
        game.AddPlayer(1, "Player B", new AIController(0, seed + 1000), Decks.Resolve(db, deckB), deckB.name);

        try
        {
            if (!game.Run().Wait(TimeoutMs)) return $"timed out on turn {game.turn}";
        }
        catch (Exception e)
        {
            return $"turn {game.turn}: {e.GetBaseException()}";
        }

        turnCount = game.turn;
        return game.over ? null : "ended without a result";
    }

    static DeckList ThemeDeck(CardDatabase db, Random rng, int seed) =>
        Decks.Theme(db, Decks.ThemeTypes[rng.Next(Decks.ThemeTypes.Length)], seed);
}

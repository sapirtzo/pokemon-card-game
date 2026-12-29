# Pokémon Card Game (Unity, C#)

A single-player Pokémon card game for Windows and Android, with a full rules engine and a computer opponent.
A personal, non-commercial fan project.

**Unity 6 · C# · Unity Authentication and Cloud Save**

In this demo, the computer plays both sides (Watch & Bet mode).


https://github.com/user-attachments/assets/1c244caa-64d2-453a-ba10-364912a9a3fb



## What to look at

| Area | File |
|---|---|
| Rules engine: turns, attacks, conditions, prizes, win conditions | [`Core/Game.cs`](Assets/PokemonTCG/Scripts/Core/Game.cs) |
| Parser that turns card text into game effects | [`Core/Effects.cs`](Assets/PokemonTCG/Scripts/Core/Effects.cs) |
| Computer opponent with three difficulty levels | [`Core/AI.cs`](Assets/PokemonTCG/Scripts/Core/AI.cs) |
| Deck generation and legality checks | [`Core/Decks.cs`](Assets/PokemonTCG/Scripts/Core/Decks.cs) |
| Accounts, cloud save and choosing between two saves | [`Unity/CloudSync.cs`](Assets/PokemonTCG/Scripts/Unity/CloudSync.cs) |

## Design

- **The engine does not depend on Unity.** Everything in `Scripts/Core` is plain C#. The human player and the
  computer implement the same interface, `IPlayerController`.
- **That makes it testable.** Two computer players can play complete games from a console program, without the Unity editor.
- **The interface is built in code.** `Scripts/Unity` holds the screens: board, deck builder, collection, packs and game modes.

## Testing

[`Tests/Simulation`](Tests/Simulation/Program.cs) plays full computer-vs-computer games through the engine. A game fails if
it throws an exception, runs too long or ends without a result. Theme decks vary
between runs, so each run also covers new decks.

The last run played 150 games with no failures. It checks that the engine is stable, not that every card follows the
official rules. To run it, you need .NET 8 and a card database file, which is not included here:

```
cd Tests/Simulation
dotnet run -- path/to/CardDatabase.json 150
```

## Known limits

- Abilities, Stadiums and some unusual card texts are not automated. The game log tells the player to apply them by hand.

## About this repository

This is the source code only. Card images, artwork and the card database are left out because they belong to their
owners, so the project will not run as is.

I built this project with Claude as an AI coding assistant.

Pokémon is a trademark of Nintendo, Creatures Inc. and GAME FREAK. This project is not affiliated with them.

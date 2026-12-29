// Puzzle battles: hand-made "win this turn" positions. Each one was checked by a solver to be winnable,
// and not by simply attacking straight away. (No UnityEngine dependency.)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PTCG
{
    /// <summary>One Pokémon placed on the board for a puzzle. Energy letters: G R(Fire) W L P F D M.</summary>
    public class PuzzleMon
    {
        public string id, energy = "";
        public int damage;
        public PuzzleMon(string id, string energy = "", int damage = 0) { this.id = id; this.energy = energy; this.damage = damage; }
    }

    public class PuzzleDef
    {
        public string id, title, goal, hint;
        public PuzzleMon myActive, oppActive;
        public PuzzleMon[] myBench = new PuzzleMon[0], oppBench = new PuzzleMon[0];
        public string[] hand = new string[0];
        /// <summary>The top of your deck, in order (what a draw card would give you).</summary>
        public string[] deckTop = new string[0];
        /// <summary>Prize cards you still need to take.</summary>
        public int prizesLeft = 1;
        public Reward reward = Reward.Coins(100);
    }

    public static partial class Puzzles
    {
        public static int Count => All.Length;

        static PuzzleMon M(string id, string e = "", int dmg = 0) => new PuzzleMon(id, e, dmg);

        const string Boss = "me2pt5-183", Switch = "me55-127", Candy = "me1-125", Cheren = "me2pt5-258";
        const string L = "energy-L", W = "energy-W", R = "energy-R", D = "energy-D", F = "energy-F";

        public static readonly PuzzleDef[] All =
        {
            new PuzzleDef
            {
                id = "evolve", title = "Evolve and Strike", goal = "Take your last Prize card this turn.",
                hint = "Your Electrike is too weak - but it doesn't have to stay an Electrike.",
                myActive = M("sv10-75", "L"), hand = new[] { "sv10-76", L },
                oppActive = M("sv9-23"), prizesLeft = 1,
            },
            new PuzzleDef
            {
                id = "blizzard", title = "Cold Front", goal = "Take your last 3 Prize cards this turn.",
                hint = "Blizzard can't beat the Pokémon in front of you - so change which one is in front.",
                myActive = M("sv9-42", "WL"), hand = new[] { Boss, W },
                oppActive = M("sv10-64"), oppBench = new[] { M("sv10-59"), M("sv10-40", "", 60), M("sv10-4", "", 60) },
                prizesLeft = 3,
            },
            new PuzzleDef
            {
                id = "switch", title = "Change of Plans", goal = "Take your last Prize card this turn.",
                hint = "Pineco can't win this. Who can, and how do you get them out there?",
                myActive = M("sv10-4"), myBench = new[] { M("sv10-68", "L") }, hand = new[] { Switch, L },
                oppActive = M("sv10-57"), prizesLeft = 1,
            },
            new PuzzleDef
            {
                id = "retreat", title = "Heavy Lifting", goal = "Take your last Prize card this turn.",
                hint = "Retreating costs Energy - but what if that Energy has done its job?",
                myActive = M("sv10-97", "FFF"), myBench = new[] { M("sv10-68", "L") }, hand = new[] { L },
                oppActive = M("sv10-57"), prizesLeft = 1,
            },
            new PuzzleDef
            {
                id = "boss", title = "Called Out", goal = "Take your last Prize card this turn.",
                hint = "The Pokémon in front of you is tough. The one hiding on the Bench isn't.",
                myActive = M("sv10-68", "LW"), hand = new[] { Boss },
                oppActive = M("sv10-64"), oppBench = new[] { M("sv10-57") }, prizesLeft = 1,
            },
            new PuzzleDef
            {
                id = "exhunter", title = "ex Hunter", goal = "Take your last 2 Prize cards this turn.",
                hint = "Some attacks get stronger against Pokémon ex.",
                myActive = M("sv10-130", "D"), hand = new[] { "sv10-131", D },
                oppActive = M("sv9-51", "", 60), prizesLeft = 2,
            },
            new PuzzleDef
            {
                id = "cleanhit", title = "Clean Hit", goal = "Take your last Prize card this turn.",
                hint = "Tauros hits Evolution Pokémon much harder.",
                myActive = M("sv10-152", "W"), hand = new[] { Boss, W },
                oppActive = M("sv10-64"), oppBench = new[] { M("sv10-58", "", 20) }, prizesLeft = 1,
            },
            new PuzzleDef
            {
                id = "split", title = "Two at Once", goal = "Take your last 3 Prize cards this turn.",
                hint = "Aqua Split also hits 2 Benched Pokémon - choose them carefully.",
                myActive = M("sv10-53", "W"), hand = new[] { W },
                oppActive = M("sv10-75"),
                oppBench = new[] { M("sv10-57", "", 30), M("sv10-40", "", 40), M("sv10-4", "", 40) },
                prizesLeft = 3,
            },
            new PuzzleDef
            {
                id = "draw", title = "Dig Deep", goal = "Take your last Prize card this turn.",
                hint = "What you need isn't in your hand yet.",
                myActive = M("sv10-75", "L"), hand = new[] { Cheren }, deckTop = new[] { "sv10-76", L, "sv10-4" },
                oppActive = M("sv10-58", "", 0), prizesLeft = 1,
            },
            new PuzzleDef
            {
                id = "candy", title = "Skip a Stage", goal = "Take your last 2 Prize cards this turn.",
                hint = "Rare Candy lets a Basic Pokémon become a Stage 2 right away.",
                myActive = M("sv10-40", "RR"), hand = new[] { Candy, "sv10-42", R },
                oppActive = M("sv10-58"), oppBench = new[] { M("sv9-36"), M("sv10-64") }, prizesLeft = 2,
            },
            new PuzzleDef
            {
                id = "double", title = "Double Trouble", goal = "Take your last Prize card this turn.",
                hint = "Two moves before the attack: one for each side of the board.",
                myActive = M("sv10-4"), myBench = new[] { M("sv10-68", "L") }, hand = new[] { Boss, Switch, L },
                oppActive = M("sv10-64"), oppBench = new[] { M("sv10-57") }, prizesLeft = 1,
                reward = Reward.Coins(150),
            },
            new PuzzleDef
            {
                id = "finale", title = "Grand Finale", goal = "Take your last 2 Prize cards this turn.",
                hint = "Draw, skip a stage, and hit two Pokémon at once.",
                myActive = M("sv10-40", "RR"), hand = new[] { Cheren, Candy }, deckTop = new[] { "sv10-42", R, "sv10-4" },
                oppActive = M("sv10-58"), oppBench = new[] { M("sv9-36") }, prizesLeft = 2,
                reward = Reward.Boosters(1).Plus(100),
            },
        };

        static string EnergyId(char c)
        {
            switch (c)
            {
                case 'G': return "energy-G";
                case 'R': return "energy-R";
                case 'W': return "energy-W";
                case 'L': return "energy-L";
                case 'P': return "energy-P";
                case 'F': return "energy-F";
                case 'D': return "energy-D";
                case 'M': return "energy-M";
            }
            return null;
        }

        /// <summary>Basic Energy card for an id like "energy-L" (works whatever the database calls its Energy cards).</summary>
        static CardData Resolve(CardDatabase db, string id)
        {
            if (id.StartsWith("energy-") && id.Length == 8)
            {
                var type = new Dictionary<char, string> { { 'G', "Grass" }, { 'R', "Fire" }, { 'W', "Water" }, { 'L', "Lightning" }, { 'P', "Psychic" }, { 'F', "Fighting" }, { 'D', "Darkness" }, { 'M', "Metal" } }[id[7]];
                return db.BasicEnergy(type);
            }
            return db.Get(id);
        }

        /// <summary>True if every card the puzzle needs exists in this card database.</summary>
        public static bool Available(CardDatabase db, PuzzleDef p)
        {
            IEnumerable<string> Ids(PuzzleMon m) => m == null ? new string[0] : new[] { m.id }.Concat(m.energy.Select(EnergyId));
            var all = Ids(p.myActive).Concat(Ids(p.oppActive)).Concat(p.myBench.SelectMany(Ids)).Concat(p.oppBench.SelectMany(Ids))
                .Concat(p.hand).Concat(p.deckTop);
            return all.All(id => id != null && Resolve(db, id) != null);
        }

        /// <summary>Sets up the puzzle position: it's your turn (not your first), and you must win before it ends.</summary>
        public static void Configure(Game g, CardDatabase db, PuzzleDef p)
        {
            g.skipFirstDraw = true;
            g.turnLimit = 1;
            g.turnLimitReason = "The turn is over - the puzzle wasn't solved.";
            g.customSetup = game =>
            {
                var me = game.players[0];
                var op = game.players[1];
                me.deck.Clear();
                op.deck.Clear();
                Card C(Player pl, string id) => new Card(Resolve(db, id), pl.index);
                Slot Put(Player pl, PuzzleMon m, bool active)
                {
                    var s = game.PutInPlay(pl, C(pl, m.id), active);
                    foreach (var e in m.energy) s.energy.Add(C(pl, EnergyId(e)));
                    s.damage = m.damage;
                    return s;
                }
                Put(me, p.myActive, true);
                foreach (var b in p.myBench) Put(me, b, false);
                Put(op, p.oppActive, true);
                foreach (var b in p.oppBench) Put(op, b, false);
                foreach (var h in p.hand) me.hand.Add(C(me, h));
                foreach (var d in p.deckTop) me.deck.Add(C(me, d));
                // filler so nobody runs out of cards
                for (int i = 0; i < 10; i++) { me.deck.Add(C(me, "energy-G")); op.deck.Add(C(op, "energy-G")); }
                for (int i = 0; i < p.prizesLeft; i++) me.prizes.Add(C(me, "energy-G"));
                for (int i = 0; i < 6; i++) op.prizes.Add(C(op, "energy-G"));
                me.startPrizes = 6; op.startPrizes = 6;
                me.turnsTaken = op.turnsTaken = 1;     // not the first turn: attacking, evolving and Supporters are allowed
                game.firstPlayer = 1;
                game.current = 0;
                game.turn = 1;                         // PlayTurn makes this turn 2; Pokémon in play came in earlier
                game.turnLimit = 2;
                game.Log($"Puzzle: {p.title} - {p.goal}");
                return Task.CompletedTask;
            };
        }

        public static List<string> Finish(CollectionData col, IList<Album> albums, PuzzleDef p, bool won, Random rng)
        {
            var lines = new List<string>();
            if (!won) { lines.Add("Hint: " + p.hint); return lines; }
            if (col.progress.puzzlesSolved.Contains(p.id)) { lines.Add("Solved again - the prize was already claimed."); return lines; }
            col.progress.puzzlesSolved.Add(p.id);
            lines.Add("First solve! Prize: " + Progress.Grant(col, albums, p.reward, rng));
            return lines;
        }
    }
}

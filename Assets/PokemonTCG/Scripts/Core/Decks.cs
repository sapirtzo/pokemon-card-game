// Pokémon TCG - deck lists, validation and automatic deck building.
using System;
using System.Collections.Generic;
using System.Linq;

namespace PTCG
{
    [Serializable]
    public class DeckList
    {
        public string name = "New Deck";
        public List<string> cards = new List<string>(); // card ids, one entry per copy
        public bool collectionOnly;                      // built only from cards the player owns (bonus rewards)

        public DeckList Clone() => new DeckList { name = name, cards = new List<string>(cards), collectionOnly = collectionOnly };
    }

    public static class Decks
    {
        public static readonly string[] ThemeTypes = { "Grass", "Fire", "Water", "Lightning", "Psychic", "Fighting", "Darkness", "Metal" };

        public static List<CardData> Resolve(CardDatabase db, DeckList d) =>
            d.cards.Select(db.Get).Where(c => c != null).ToList();

        /// <summary>Returns a list of rule problems (empty = legal deck).</summary>
        public static List<string> Validate(CardDatabase db, DeckList d)
        {
            var cards = Resolve(db, d);
            var problems = new List<string>();
            if (cards.Count != 60) problems.Add($"A deck must have exactly 60 cards (this one has {cards.Count}).");
            foreach (var g in cards.Where(c => !c.IsBasicEnergy).GroupBy(c => c.name))
                if (g.Count() > 4) problems.Add($"Too many copies of {g.Key} ({g.Count()}; max 4).");
            if (!cards.Any(c => c.IsBasicPokemon)) problems.Add("A deck needs at least one Basic Pokémon.");
            int ace = cards.Count(c => c.IsAceSpec);
            if (ace > 1) problems.Add($"Only 1 ACE SPEC card is allowed (this deck has {ace}).");
            int radiant = cards.Count(c => c.name.StartsWith("Radiant "));
            if (radiant > 1) problems.Add("Only 1 Radiant Pokémon is allowed.");
            return problems;
        }

        /// <summary>For collection decks: cards used more often than they're owned (Basic Energy is always free).</summary>
        public static List<string> CollectionProblems(CardDatabase db, DeckList d, CollectionData col)
        {
            var list = new List<string>();
            foreach (var g in d.cards.GroupBy(id => id))
            {
                var c = db.Get(g.Key);
                if (c == null || c.IsBasicEnergy) continue;
                int own = col.Owned(c.id);
                if (g.Count() > own) list.Add($"You own {own} of {c.name} ({c.setName}) but the deck uses {g.Count()}.");
            }
            return list;
        }

        /// <summary>The deck's main Energy type (most Basic Energy, otherwise most Pokémon).</summary>
        public static string MainType(CardDatabase db, DeckList d)
        {
            var cards = Resolve(db, d);
            var e = cards.Where(c => c.IsBasicEnergy).GroupBy(c => c.ProvidedEnergy).OrderByDescending(g => g.Count()).FirstOrDefault();
            if (e != null && ThemeTypes.Contains(e.Key)) return e.Key;
            var p = cards.Where(c => c.IsPokemon).GroupBy(c => c.MainType).OrderByDescending(g => g.Count()).FirstOrDefault();
            return p?.Key ?? "";
        }

        /// <summary>A theme deck whose Pokémon all come from the given sets (Trainers may come from anywhere).</summary>
        public static DeckList AlbumDeck(CardDatabase db, ICollection<string> sets, int seed)
        {
            var rng = new Random(seed);
            bool InSets(CardData c) => sets.Contains(c.set);
            var types = ThemeTypes.Select(t => (t, n: db.all.Count(c => InSets(c) && c.IsBasicPokemon && c.types.Contains(t))))
                .Where(x => x.n >= 3).OrderByDescending(x => x.n + rng.Next(4)).ToList();
            foreach (var (t, _) in types)
            {
                var d = Theme(db, t, seed, InSets);
                if (d != null && Validate(db, d).Count == 0) return d;
            }
            return Theme(db, ThemeTypes[rng.Next(ThemeTypes.Length)], seed);
        }

        public static int CopiesAllowed(CardData c) => c.IsBasicEnergy ? 60 : c.IsAceSpec ? 1 : 4;

        // ------------------------------------------------------------------ automatic decks

        /// <summary>How good / automated a Pokémon is as an attacker.</summary>
        public static float AttackerScore(CardData c, string deckType)
        {
            if (!c.IsPokemon || c.attacks.Length == 0) return 0;
            float best = 0;
            foreach (var a in c.attacks)
            {
                bool offType = a.cost.Any(x => x != "Colorless" && x != deckType);
                int cost = Math.Max(1, a.cost.Length);
                float dmg = a.baseDamage;
                if (a.damageMod == 'x') dmg *= 1.5f;
                if (a.damageMod == '+') dmg *= 1.3f;
                if (a.ops != null)
                {
                    if (a.ops.Any(o => o.k == Effects.K.CantAttackNext)) dmg *= 0.6f;
                    if (a.ops.Any(o => o.k == Effects.K.DiscardEnergySelf)) dmg *= 0.75f;
                    if (a.ops.Any(o => o.k == Effects.K.FlipCoins) && a.ops.Any(o => o.k == Effects.K.Nothing)) dmg *= 0.5f;
                    if (Effects.HasManual(a.ops)) dmg *= 0.55f;
                    if (a.ops.Any(o => o.k == Effects.K.DamageOneOpp || o.k == Effects.K.BenchDamageOpp)) dmg += 20;
                }
                float v = dmg / (0.6f + cost * 0.55f);
                if (offType) v *= 0.35f;
                best = Math.Max(best, v);
            }
            return best + c.hp / 25f;
        }

        class Line
        {
            public List<CardData> stages = new List<CardData>(); // basic, stage1, stage2 (best version of each)
            public float score;
            public bool HasStage2 => stages.Any(s => s.IsStage2);
        }

        static List<Line> FindLines(CardDatabase db, string type, Random rng, Func<CardData, bool> pool = null)
        {
            var poke = db.all.Where(c => c.IsPokemon && !c.IsFossilLike && c.attacks.Length > 0 && (pool == null || pool(c))).ToList();
            CardData BestOf(IEnumerable<CardData> cs) => cs.OrderByDescending(x => AttackerScore(x, type) + rng.NextDouble() * 2).FirstOrDefault();

            var lines = new List<Line>();
            var basicsByName = poke.Where(c => c.IsBasicPokemon).GroupBy(c => c.name);
            foreach (var g in basicsByName)
            {
                var basic = BestOf(g.Where(c => c.types.Contains(type)));
                if (basic == null) continue;
                var s1All = poke.Where(c => c.IsStage1 && c.evolvesFrom == g.Key && c.types.Contains(type)).ToList();
                // Basic-only line (e.g. Basic ex)
                if (s1All.Count == 0 || basic.IsEx)
                    lines.Add(new Line { stages = { basic }, score = AttackerScore(basic, type) * (basic.IsEx ? 1.1f : 0.8f) });
                foreach (var s1g in s1All.GroupBy(c => c.name))
                {
                    var s1 = BestOf(s1g);
                    var s2All = poke.Where(c => c.IsStage2 && c.evolvesFrom == s1g.Key && c.types.Contains(type)).ToList();
                    if (s2All.Count == 0)
                    {
                        lines.Add(new Line { stages = { basic, s1 }, score = AttackerScore(s1, type) * 0.95f });
                        continue;
                    }
                    foreach (var s2g in s2All.GroupBy(c => c.name))
                    {
                        var s2 = BestOf(s2g);
                        lines.Add(new Line { stages = { basic, s1, s2 }, score = AttackerScore(s2, type) * 0.9f + AttackerScore(s1, type) * 0.1f });
                    }
                }
            }
            return lines.OrderByDescending(l => l.score).ToList();
        }

        public static float TrainerValue(CardData c, out string category)
        {
            category = "other";
            if (!c.IsTrainer || c.IsFossilLike || c.IsStadium || c.trainerOps == null) return 0;
            if (c.IsTool)
            {
                category = "tool";
                return c.trainerFullyAutomated ? 3 + c.toolHpBonus / 20f + c.toolDamageBonus / 15f : 0;
            }
            if (!c.trainerFullyAutomated) return 0;
            var ops = c.trainerOps;
            float v = 0;
            foreach (var o in ops)
            {
                switch (o.k)
                {
                    case Effects.K.Draw: v += o.n * 1.5f; category = "draw"; break;
                    case Effects.K.DrawUntil: v += o.n * 1.1f; category = "draw"; break;
                    case Effects.K.DiscardHandDraw: v += o.n * 1.3f; category = "draw"; break;
                    case Effects.K.IonoShuffle: v += 7; category = "draw"; break;
                    case Effects.K.EachShuffleDraw: v += o.n; category = "draw"; break;
                    case Effects.K.Search:
                        v += (o.dest == "bench" ? 6 : 5) + o.n;
                        if (category == "other") category = o.s != null && o.s.Contains("Energy") ? "energySearch" : "pokeSearch";
                        break;
                    case Effects.K.Gust: v += 9; category = "gust"; break;
                    case Effects.K.SwitchOwnActive: v += 6; category = "switch"; break;
                    case Effects.K.HealOneOwn: v += o.n / 20f; category = "heal"; break;
                    case Effects.K.FromDiscardToHand: v += 3 + o.n; category = "recovery"; break;
                    case Effects.K.AttachFromDiscard: v += 5 + o.n; category = "energySearch"; break;
                    case Effects.K.RareCandy: v += 9; category = "candy"; break;
                    case Effects.K.DiscardEnergyOppActive: v += 3; category = "disrupt"; break;
                    case Effects.K.CostDiscardFromHand: v -= 1.5f * o.n; break;
                    case Effects.K.ReqKoLastTurn: v -= 2; break;
                    case Effects.K.ReqOppPrizesAtMost: v -= 3; break;
                    case Effects.K.FlipCoins: v -= 1; break;
                }
            }
            if (c.IsSupporter && category == "draw") v += 2;
            return v;
        }

        public static DeckList Theme(CardDatabase db, string type, int seed = 0, Func<CardData, bool> pokemonPool = null)
        {
            var rng = new Random(seed * 7919 + type.GetHashCode() % 1000);
            var lines = FindLines(db, type, rng, pokemonPool);
            var deck = new List<CardData>();
            if (lines.Count == 0) return null;

            // main line + support line
            var main = lines[0];
            var second = lines.Skip(1).FirstOrDefault(l => l.stages[0].name != main.stages[0].name);
            AddLine(deck, main, primary: true);
            if (second != null) AddLine(deck, second, primary: false);
            // a couple of Basic attackers to fill out the team
            foreach (var l in lines.Where(l => l.stages.Count == 1 && !deck.Any(d => d.name == l.stages[0].name)).Take(2))
                Add(deck, l.stages[0], 2);
            while (deck.Count(c => c.IsPokemon) < 15)
            {
                var extra = lines.FirstOrDefault(l => !deck.Any(d => d.name == l.stages[0].name));
                if (extra == null) break;
                AddLine(deck, extra, primary: false);
            }

            AddTrainers(db, deck, main.HasStage2 || (second?.HasStage2 ?? false), rng, 60 - 13);
            var energy = db.BasicEnergy(type);
            while (deck.Count < 60) deck.Add(energy);
            return new DeckList { name = $"{type} Theme Deck", cards = deck.Take(60).Select(c => c.id).ToList() };
        }

        /// <summary>The Energy type that most of this deck's Pokémon are weak to (for the Hard computer opponent).</summary>
        public static string CounterType(CardDatabase db, DeckList against)
        {
            var poke = Resolve(db, against).Where(c => c.IsPokemon).ToList();
            var weak = poke.Where(c => !string.IsNullOrEmpty(c.weakness) && ThemeTypes.Contains(c.weakness))
                .GroupBy(c => c.weakness).OrderByDescending(g => g.Count()).FirstOrDefault();
            return weak?.Key;
        }

        /// <summary>Deck for the computer at a difficulty. Easy: a loose random deck. Normal: a theme deck. Hard: a theme deck that hits your Weakness.</summary>
        public static DeckList ForDifficulty(CardDatabase db, Difficulty diff, DeckList playerDeck, int seed)
        {
            var rng = new Random(seed);
            switch (diff)
            {
                case Difficulty.Easy:
                    return RandomDeck(db, seed);
                case Difficulty.Hard:
                {
                    var t = playerDeck != null ? CounterType(db, playerDeck) : null;
                    var d = t != null ? Theme(db, t, seed % 50) : null;
                    if (d != null && Validate(db, d).Count == 0) { d.name = $"{t} Theme Deck (counter)"; return d; }
                    goto default;
                }
                default:
                    return Theme(db, ThemeTypes[rng.Next(ThemeTypes.Length)], seed % 1000) ?? Theme(db, "Fire", 1);
            }
        }

        public static DeckList RandomDeck(CardDatabase db, int seed)
        {
            var rng = new Random(seed);
            var type = ThemeTypes[rng.Next(ThemeTypes.Length)];
            var lines = FindLines(db, type, rng);
            if (lines.Count == 0) return Theme(db, "Fire", seed);
            var deck = new List<CardData>();
            var pickFrom = lines.Take(Math.Min(10, lines.Count)).OrderBy(_ => rng.Next()).ToList();
            bool candy = false;
            foreach (var l in pickFrom)
            {
                if (deck.Count(c => c.IsPokemon) >= 16) break;
                AddLine(deck, l, primary: deck.Count == 0);
                candy |= l.HasStage2;
            }
            AddTrainers(db, deck, candy, rng, 60 - 12 - rng.Next(0, 3), randomize: true);
            var energy = db.BasicEnergy(type);
            while (deck.Count < 60) deck.Add(energy);
            return new DeckList { name = $"Random {type} Deck", cards = deck.Take(60).Select(c => c.id).ToList() };
        }

        static void AddLine(List<CardData> deck, Line l, bool primary)
        {
            if (l.stages.Count == 1) { Add(deck, l.stages[0], primary ? 4 : 3); return; }
            if (l.stages.Count == 2) { Add(deck, l.stages[0], primary ? 4 : 3); Add(deck, l.stages[1], primary ? 3 : 2); return; }
            Add(deck, l.stages[0], primary ? 4 : 3);
            Add(deck, l.stages[1], primary ? 3 : 2);
            Add(deck, l.stages[2], primary ? 3 : 2);
        }

        static void Add(List<CardData> deck, CardData c, int n)
        {
            int have = deck.Count(d => d.name == c.name);
            for (int i = 0; i < Math.Min(n, CopiesAllowed(c) - have); i++) deck.Add(c);
        }

        static void AddTrainers(CardDatabase db, List<CardData> deck, bool needCandy, Random rng, int target, bool randomize = false)
        {
            var scored = db.all.Where(c => c.IsTrainer && !c.IsAceSpec)
                .Select(c => (c, v: TrainerValue(c, out var cat) + (randomize ? (float)rng.NextDouble() * 3 : (float)rng.NextDouble() * 0.5f), cat))
                .Where(x => x.v > 0)
                .GroupBy(x => x.c.name).Select(g => g.OrderByDescending(x => x.v).First())
                .OrderByDescending(x => x.v).ToList();

            var quota = new Dictionary<string, int>
            {
                { "draw", 10 }, { "pokeSearch", 8 }, { "candy", needCandy ? 4 : 0 }, { "gust", 3 }, { "switch", 3 },
                { "energySearch", 3 }, { "recovery", 2 }, { "heal", 2 }, { "tool", 2 }, { "disrupt", 2 }, { "other", 0 },
            };
            var used = new Dictionary<string, int>();
            foreach (var (c, v, cat) in scored)
            {
                if (deck.Count >= target) break;
                int q = quota.TryGetValue(cat, out var qq) ? qq : 0;
                int u = used.TryGetValue(cat, out var uu) ? uu : 0;
                if (u >= q) continue;
                int copies = Math.Min(c.IsSupporter && cat == "draw" ? 4 : cat == "gust" ? 2 : 4, q - u);
                copies = Math.Min(copies, target - deck.Count);
                int before = deck.Count;
                Add(deck, c, copies);
                used[cat] = u + (deck.Count - before);
            }
            // top up with the best remaining trainers
            foreach (var (c, v, cat) in scored)
            {
                if (deck.Count >= target) break;
                if (cat == "candy" && !needCandy) continue;
                Add(deck, c, Math.Min(2, target - deck.Count));
            }
        }
    }
}

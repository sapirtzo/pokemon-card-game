// Extra game modes: Speed Match, Mystery Deck, Survival, Weekly Challenge, Boss battle, Booster Draft, Sealed,
// and betting on computer-vs-computer games. (No UnityEngine dependency.)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PTCG
{
    /// <summary>A Booster Draft or Sealed run in progress (saved, so it survives quitting the game).</summary>
    [Serializable]
    public class LimitedRun
    {
        public string mode = "";            // "draft" or "sealed"
        public string albumId = "";
        public List<string> pool = new List<string>();        // the player's cards
        public List<string> aiPool = new List<string>();      // draft: what the computer drafted
        public List<string> currentPack = new List<string>(); // draft: cards left in the open pack
        public int packIndex;                                  // draft: pack being drafted (0..DraftPacks-1)
        public bool drafting;                                  // draft: still picking cards
        public string deckType = "";
        public int wins, losses;
        public bool active;
        public int seed;
    }

    public static class Modes
    {
        // ------------------------------------------------------------------ shared

        static IList<Album> Albums(CardDatabase db) => Album.All(db);

        /// <summary>Rewards used by the special modes; always also counted for missions/achievements.</summary>
        static List<string> Finish(CollectionData col, CardDatabase db, MatchInfo info, bool won, Player me, Reward r, Random rng, float coinScale = 1f)
        {
            var lines = new List<string>();
            Progress.RecordGame(col, info, won, me);
            lines.Add(Progress.GameCoins(col, info, won, me, coinScale));
            if (r != null && r.coins + r.packs + r.boosters > 0) lines.Add("Prize: " + Progress.Grant(col, Albums(db), r, rng));
            return lines;
        }

        // ------------------------------------------------------------------ Speed Match

        public const int SpeedDeckSize = 40, SpeedPrizes = 3;

        /// <summary>Shrinks a 60-card deck to 40 cards, keeping its shape (about ⅔ of every card, Energy fills the rest).</summary>
        public static DeckList SpeedDeck(CardDatabase db, DeckList full)
        {
            var cards = Decks.Resolve(db, full);
            var keep = new List<CardData>();
            foreach (var g in cards.Where(c => !c.IsBasicEnergy).GroupBy(c => c.id))
                keep.AddRange(Enumerable.Repeat(g.First(), Math.Max(1, (int)Math.Round(g.Count() * 2 / 3.0))));
            // too many non-Energy cards: drop Trainers first
            while (keep.Count > SpeedDeckSize - 12)
            {
                var t = keep.LastOrDefault(c => c.IsTrainer) ?? keep.Last();
                keep.Remove(t);
            }
            var energies = cards.Where(c => c.IsBasicEnergy).ToList();
            var byType = energies.GroupBy(c => c.id).OrderByDescending(g => g.Count()).Select(g => g.First()).ToList();
            if (byType.Count == 0) byType.Add(db.BasicEnergy("Fire"));
            for (int i = 0; keep.Count < SpeedDeckSize; i++) keep.Add(byType[byType.Count > 1 && i % 3 == 2 ? 1 : 0]);
            return new DeckList { name = full.name + " (40)", cards = keep.Select(c => c.id).ToList(), collectionOnly = full.collectionOnly };
        }

        public static void ConfigureSpeed(Game g) => g.prizeCount = SpeedPrizes;

        // ------------------------------------------------------------------ Mystery Deck

        /// <summary>A surprise deck: either a random deck from all cards or a theme deck from one random album.</summary>
        public static DeckList MysteryDeck(CardDatabase db, Random rng)
        {
            var albums = Albums(db);
            DeckList d;
            if (rng.Next(2) == 0) d = Decks.RandomDeck(db, rng.Next(100000));
            else
            {
                var a = albums[rng.Next(albums.Count)];
                d = Decks.AlbumDeck(db, a.slots.Select(c => c.set).Distinct().ToList(), rng.Next(100000));
            }
            d.name = "Mystery Deck";
            return d;
        }

        // ------------------------------------------------------------------ Survival

        public static Difficulty SurvivalDifficulty(int round) => round <= 2 ? Difficulty.Easy : round <= 5 ? Difficulty.Normal : Difficulty.Hard;

        /// <summary>Prize for winning round n: 25 × n Pokecoins, plus a booster every 3rd win.</summary>
        public static Reward SurvivalReward(int round) => new Reward { coins = 25 * round, boosters = round % 3 == 0 ? 1 : 0 };

        public static void StartSurvival(CollectionData col, DeckList deck)
        {
            var p = col.progress;
            p.survivalActive = true;
            p.survivalRound = 1;
            p.survivalDeck = new List<string>(deck.cards);
            p.survivalDeckName = deck.name;
        }

        public static List<string> FinishSurvival(CollectionData col, CardDatabase db, MatchInfo info, bool won, Player me, Random rng)
        {
            var p = col.progress;
            int round = p.survivalRound;
            var lines = Finish(col, db, info, won, me, won ? SurvivalReward(round) : null, rng, 0.5f);
            if (won)
            {
                p.survivalRound++;
                p.MaxStat("survivalBest", round);
                lines.Add($"Round {round} cleared! Next: round {round + 1} ({SurvivalDifficulty(round + 1)})");
            }
            else
            {
                p.survivalActive = false;
                lines.Add($"Run over after {round - 1} win{(round - 1 == 1 ? "" : "s")}. Best ever: {p.Stat("survivalBest")}");
            }
            return lines;
        }

        // ------------------------------------------------------------------ Weekly Challenge

        public class WeeklyRule
        {
            public string title, text;
            public string[] types;                       // allowed deck types (null = any)
            public Func<CardData, bool> pokemon;         // which Pokémon may be used (null = any)
            public int prizes = 6;
        }

        public static readonly WeeklyRule[] WeeklyRules =
        {
            new WeeklyRule { title = "Basics Only", text = "Only Basic Pokémon - no evolutions.", pokemon = c => c.IsBasicPokemon },
            new WeeklyRule { title = "Fire and Water", text = "Only Fire and Water decks.", types = new[] { "Fire", "Water" } },
            new WeeklyRule { title = "No Pokémon ex", text = "Pokémon ex are banned.", pokemon = c => !c.IsEx },
            new WeeklyRule { title = "Lightning Round", text = "3 Prize cards each.", prizes = 3 },
            new WeeklyRule { title = "Grass, Lightning, Fighting", text = "Only Grass, Lightning and Fighting decks.", types = new[] { "Grass", "Lightning", "Fighting" } },
            new WeeklyRule { title = "Evolution Party", text = "Only Pokémon ex-free evolution decks with 4 Prize cards.", pokemon = c => !c.IsEx, prizes = 4 },
            new WeeklyRule { title = "Shadows", text = "Only Psychic and Darkness decks.", types = new[] { "Psychic", "Darkness" } },
            new WeeklyRule { title = "Iron Wall", text = "Only Metal and Fighting decks with 4 Prize cards.", types = new[] { "Metal", "Fighting" }, prizes = 4 },
        };

        /// <summary>Weeks counted from Monday 1 January 2024, so the rule changes every Monday.</summary>
        public static int WeekNumber(DateTime now) => (int)Math.Floor((now.Date - new DateTime(2024, 1, 1)).TotalDays / 7);

        public static WeeklyRule ThisWeek(DateTime now) => WeeklyRules[WeekNumber(now) % WeeklyRules.Length];

        public static Reward WeeklyFirstWin = Reward.Boosters(3).Plus(300);

        public static string[] WeeklyTypes(WeeklyRule r) => r.types ?? Decks.ThemeTypes;

        public static DeckList WeeklyDeck(CardDatabase db, WeeklyRule r, string type, int seed)
        {
            var d = Decks.Theme(db, type, seed, r.pokemon);
            if (d == null || Decks.Validate(db, d).Count > 0) d = Decks.Theme(db, type, seed + 1, r.pokemon) ?? Decks.Theme(db, type, seed);
            d.name = $"{type} - {r.title}";
            return d;
        }

        public static DeckList WeeklyOpponent(CardDatabase db, WeeklyRule r, DeckList player, Random rng)
        {
            var allowed = WeeklyTypes(r);
            var counter = Decks.CounterType(db, player);
            var type = counter != null && allowed.Contains(counter) ? counter : allowed[rng.Next(allowed.Length)];
            return WeeklyDeck(db, r, type, 500 + rng.Next(100));
        }

        public static List<string> FinishWeekly(CollectionData col, CardDatabase db, MatchInfo info, bool won, Player me, DateTime now, Random rng)
        {
            var key = "w" + WeekNumber(now);
            bool first = won && col.progress.weeklyWonWeek != key;
            if (first) { col.progress.weeklyWonWeek = key; Progress.Record(col, "weeklyWin"); }
            var lines = Finish(col, db, info, won, me, first ? WeeklyFirstWin : won ? Reward.Packs(1) : null, rng);
            if (first) lines.Add("First win of the week - big prize claimed!");
            return lines;
        }

        // ------------------------------------------------------------------ Boss battle

        public static float BossHpMultiplier = 2.5f;   // tuned in simulation: a typical player wins about 4 in 10
        public static int BossStartEnergy = 1;
        public static readonly Reward BossReward = Reward.Boosters(2).Plus(200);

        static bool BossCandidate(CardData c) =>
            c.IsBasicPokemon && c.IsEx && c.hp >= 180 && c.abilities.Length == 0 && c.attacks.Length > 0 &&
            c.attacks.Any(a => a.baseDamage >= 100) && c.attacks.All(a => !Effects.HasManual(a.ops)) &&
            Decks.ThemeTypes.Contains(c.MainType);

        /// <summary>Today's boss: a big Basic Pokémon ex, the same all day.</summary>
        public static CardData TodayBoss(CardDatabase db, DateTime now)
        {
            var list = db.all.Where(BossCandidate).GroupBy(c => c.name).Select(g => g.First()).OrderBy(c => c.id).ToList();
            return list.Count == 0 ? null : list[Progress.StableHash("boss" + Progress.Day(now)) % list.Count];
        }

        public static DeckList BossDeck(CardDatabase db, CardData boss)
        {
            var cards = new List<string> { boss.id };
            var costTypes = boss.attacks.SelectMany(a => a.cost).Where(t => t != "Colorless" && db.BasicEnergy(t) != null).ToList();
            if (costTypes.Count == 0) costTypes.Add(boss.MainType);
            // a big deck so the boss never runs out of cards (it also keeps a pile of untakeable Prize cards)
            for (int i = 0; cards.Count < 100; i++) cards.Add(db.BasicEnergy(costTypes[i % costTypes.Count]).id);
            return new DeckList { name = boss.name + " (Boss)", cards = cards };
        }

        /// <summary>The boss starts on top of its deck, then gets extra HP and the Energy for its biggest attack but one.</summary>
        public static void ConfigureBoss(Game g, CardData boss)
        {
            g.beforeDeal = game =>
            {
                var p = game.players[1];
                var c = p.deck.First(x => x.data.id == boss.id);
                p.deck.Remove(c);
                p.deck.Insert(0, c);
            };
            g.afterSetup = game =>
            {
                var p = game.players[1];
                var s = p.active;
                if (s == null) return;
                s.hpBonus = (int)(s.Data.hp * (BossHpMultiplier - 1));
                int n = BossStartEnergy;
                for (int i = 0; i < n; i++)
                {
                    var e = p.deck.FirstOrDefault(x => x.data.IsBasicEnergy);
                    if (e == null) break;
                    p.deck.Remove(e);
                    s.energy.Add(e);
                }
                // the boss takes no Prize cards: you lose only if you have no Pokémon left in play
                p.deck.AddRange(p.prizes);
                p.prizes.Clear();
                for (int i = 0; i < 30 && p.deck.Count > 40; i++) { p.prizes.Add(p.deck[p.deck.Count - 1]); p.deck.RemoveAt(p.deck.Count - 1); }
                p.startPrizes = p.prizes.Count;
                game.Log($"{s.Name} is a BOSS with {s.MaxHp} HP! It takes no Prize cards - Knock it Out before it Knocks Out all your Pokémon.");
            };
        }

        public static List<string> FinishBoss(CollectionData col, CardDatabase db, MatchInfo info, bool won, Player me, DateTime now, Random rng)
        {
            bool first = won && col.progress.bossWonDay != Progress.Day(now);
            if (first) { col.progress.bossWonDay = Progress.Day(now); Progress.Record(col, "bossWin"); }
            var lines = Finish(col, db, info, won, me, first ? BossReward : won ? Reward.Coins(50) : null, rng);
            if (won && !first) lines.Add("Today's boss prize was already claimed - a new boss arrives tomorrow.");
            return lines;
        }

        // ------------------------------------------------------------------ Booster Draft & Sealed (40-card decks)

        public const int LimitedDeckSize = 40;
        public const int DraftPacks = 6, DraftPackSize = 8, DraftCost = 300, DraftMatches = 3;
        public const int SealedPacks = 6, SealedCost = 600, SealedMaxWins = 5, SealedMaxLosses = 2;

        /// <summary>A pack to draft from: 4 Common, 2 Uncommon, 1 more Common/Uncommon/Rare and 1 Rare-or-better.</summary>
        public static List<string> DraftPack(Album a, Random rng)
        {
            var ids = new List<string>();
            string Pick(List<CardData> pool) => pool == null || pool.Count == 0 ? null : pool[rng.Next(pool.Count)].id;
            for (int i = 0; i < 4; i++) ids.Add(Pick(a.commons));
            for (int i = 0; i < 2; i++) ids.Add(Pick(a.uncommons));
            ids.Add(Pick(a.reversePool));
            if (a.hitTable.Count > 0)
            {
                float total = a.hitTable.Sum(h => h.weight), roll = (float)rng.NextDouble() * total;
                var hit = a.hitTable[0];
                foreach (var h in a.hitTable) { roll -= h.weight; if (roll <= 0) { hit = h; break; } }
                ids.Add(Pick(hit.pool));
            }
            return ids.Where(x => x != null).ToList();
        }

        /// <summary>How much the computer wants a card, given what it has drafted so far.</summary>
        public static float PickValue(CardDatabase db, CardData c, List<string> mine)
        {
            var have = mine.Select(db.Get).Where(x => x != null).ToList();
            if (c.IsPokemon)
            {
                float v = Decks.AttackerScore(c, c.MainType) + Album.TierOf(c.rarity) * 2;
                var mainType = have.Where(x => x.IsPokemon).GroupBy(x => x.MainType).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
                if (mainType != null && c.MainType == mainType) v += 6;
                if (have.Any(x => x.name == c.evolvesFrom || x.evolvesFrom == c.name)) v += 8;
                if (c.IsBasicPokemon) v += 2;
                return v;
            }
            if (c.IsTrainer) return c.trainerFullyAutomated ? Decks.TrainerValue(c, out _) * 1.3f + 3 : 1;
            return 0;
        }

        public static void StartDraft(CollectionData col, Album a, Random rng)
        {
            col.coins -= DraftCost;
            col.progress.limited = new LimitedRun
            {
                mode = "draft", albumId = a.id, active = true, drafting = true, seed = rng.Next(1000000),
                currentPack = DraftPack(a, rng),
            };
        }

        /// <summary>The player takes a card; the computer then takes one. When a pack is empty the next one opens.</summary>
        public static string DraftPick(CollectionData col, CardDatabase db, Album a, string id, Random rng)
        {
            var run = col.progress.limited;
            if (!run.drafting || !run.currentPack.Contains(id)) return null;
            run.currentPack.Remove(id);
            run.pool.Add(id);
            string aiPick = null;
            if (run.currentPack.Count > 0)
            {
                aiPick = run.currentPack.OrderByDescending(x => PickValue(db, db.Get(x), run.aiPool) + rng.NextDouble()).First();
                run.currentPack.Remove(aiPick);
                run.aiPool.Add(aiPick);
            }
            if (run.currentPack.Count == 0)
            {
                run.packIndex++;
                if (run.packIndex >= DraftPacks) FinishDrafting(col, db);
                else run.currentPack = DraftPack(a, rng);
            }
            return aiPick;
        }

        /// <summary>Draft over: the drafted cards are yours to keep.</summary>
        static void FinishDrafting(CollectionData col, CardDatabase db)
        {
            var run = col.progress.limited;
            run.drafting = false;
            foreach (var id in run.pool) col.GetOrAdd(id).count++;
        }

        /// <summary>Opens the Sealed packs: the cards go into your collection and form your pool. Returns what was pulled.</summary>
        public static List<PulledCard> StartSealed(CollectionData col, CardDatabase db, Album a, Random rng)
        {
            col.coins -= SealedCost;
            var scratch = new CollectionData();
            var pulls = new List<PulledCard>();
            for (int i = 0; i < SealedPacks; i++)
            {
                var pack = a.OpenPack(db, scratch, rng, PackType.Booster);
                pulls.AddRange(pack);
                Progress.RecordPack(col, pack);
                col.packsOpened++;
            }
            foreach (var p in pulls)
            {
                switch (p.kind)
                {
                    case PulledCard.Kind.Energy: col.energyCards++; break;
                    case PulledCard.Kind.Code:
                        col.codes.Add(p.code);
                        col.coupons.Add(new Coupon { code = p.code, percent = p.discount });
                        break;
                    default:
                        var o = col.GetOrAdd(p.data.id);
                        p.isNew = o.count == 0;
                        o.count++;
                        if (p.holo) o.holo++;
                        break;
                }
            }
            col.progress.limited = new LimitedRun
            {
                mode = "sealed", albumId = a.id, active = true, seed = rng.Next(1000000),
                pool = pulls.Where(p => p.kind == PulledCard.Kind.Card && !p.data.IsBasicEnergy).Select(p => p.data.id).ToList(),
            };
            return pulls;
        }

        /// <summary>Deck types the pool can support, best first, with how many usable Pokémon each has.</summary>
        public static List<(string type, int pokemon)> PoolTypes(CardDatabase db, List<string> pool)
        {
            var cards = pool.Select(db.Get).Where(c => c != null && c.IsPokemon).ToList();
            return Decks.ThemeTypes.Select(t => (t, cards.Count(c => c.types.Contains(t))))
                .Where(x => x.Item2 > 0)
                .OrderByDescending(x => cards.Where(c => c.types.Contains(x.t)).Sum(c => Decks.AttackerScore(c, x.t)))
                .ToList();
        }

        /// <summary>
        /// A 40-card deck from a pool: Pokémon of the chosen type (plus Colorless ones that fit), evolutions only with
        /// their earlier stage, the pool's Trainers, then Basic Energy. If the pool has fewer than 5 Basic Pokémon of
        /// the type, some borrowed Basics from the album fill the gap (you don't keep those).
        /// </summary>
        public static DeckList LimitedDeck(CardDatabase db, List<string> pool, string type, Album album, Random rng, out int borrowed)
        {
            borrowed = 0;
            var cards = pool.Select(db.Get).Where(c => c != null).ToList();
            bool Fits(CardData c) => c.types.Contains(type) || (c.types.Contains("Colorless") && c.attacks.All(a => a.cost.All(x => x == "Colorless" || x == type)));
            var poke = cards.Where(c => c.IsPokemon && Fits(c)).ToList();
            // evolutions need their earlier stage in the deck
            for (int pass = 0; pass < 2; pass++)
                poke = poke.Where(c => c.IsBasicPokemon || poke.Any(b => b.name == c.evolvesFrom)).ToList();
            var trainers = cards.Where(c => c.IsTrainer && !c.IsStadium).ToList();
            var aceSeen = false;
            trainers = trainers.Where(c => { if (!c.IsAceSpec) return true; if (aceSeen) return false; aceSeen = true; return true; }).ToList();
            var deck = new List<CardData>();
            void AddCapped(CardData c) { if (deck.Count(d => d.name == c.name) < 4) deck.Add(c); }
            foreach (var c in poke.OrderByDescending(c => c.IsBasicPokemon ? 1 : 0)) AddCapped(c);
            // at least 5 Basic Pokémon so the opening hand works
            var loaners = album.slots.Where(c => c.IsBasicPokemon && Fits(c) && c.attacks.Length > 0)
                .OrderBy(c => Album.TierOf(c.rarity)).ThenByDescending(c => Decks.AttackerScore(c, type)).ToList();
            for (int i = 0; deck.Count(c => c.IsBasicPokemon) < 5 && i < loaners.Count * 4; i++)
            {
                int before = deck.Count;
                AddCapped(loaners[i % loaners.Count]);
                if (deck.Count > before) borrowed++;
            }
            foreach (var c in trainers.OrderByDescending(c => c.trainerFullyAutomated ? 1 : 0)) AddCapped(c);
            // leave room for at least 14 Energy
            while (deck.Count > LimitedDeckSize - 14)
            {
                var drop = deck.LastOrDefault(c => c.IsTrainer && !c.trainerFullyAutomated)
                           ?? deck.LastOrDefault(c => c.IsTrainer)
                           ?? deck.Where(c => !c.IsBasicPokemon && !deck.Any(d => d.evolvesFrom == c.name)).OrderBy(c => Decks.AttackerScore(c, type)).FirstOrDefault()
                           ?? deck.Last();
                deck.Remove(drop);
            }
            var energy = db.BasicEnergy(type);
            while (deck.Count < LimitedDeckSize) deck.Add(energy);
            return new DeckList { name = $"{(album != null ? album.title + " " : "")}{type} {(pool.Count > 30 ? "Sealed" : "Draft")} Deck", cards = deck.Select(c => c.id).ToList() };
        }

        /// <summary>The best deck the computer can make from a pool.</summary>
        public static DeckList BestLimitedDeck(CardDatabase db, List<string> pool, Album album, Random rng)
        {
            var types = PoolTypes(db, pool);
            var type = types.Count > 0 ? types[0].type : Decks.ThemeTypes[rng.Next(Decks.ThemeTypes.Length)];
            return LimitedDeck(db, pool, type, album, rng, out _);
        }

        /// <summary>A computer opponent's pool: for Draft another drafter's picks, for Sealed another set of opened packs.</summary>
        public static List<string> OpponentPool(CardDatabase db, Album a, string mode, Random rng)
        {
            if (mode == "sealed")
            {
                var scratch = new CollectionData();
                var list = new List<string>();
                for (int i = 0; i < SealedPacks; i++)
                    list.AddRange(a.OpenPack(db, scratch, rng, PackType.Booster).Where(p => p.kind == PulledCard.Kind.Card && !p.data.IsBasicEnergy).Select(p => p.data.id));
                return list;
            }
            var picks = new List<string>();
            for (int i = 0; i < DraftPacks; i++)
            {
                var pack = DraftPack(a, rng);
                for (int k = 0; k < DraftPackSize / 2 && pack.Count > 0; k++)
                {
                    var best = pack.OrderByDescending(x => PickValue(db, db.Get(x), picks) + rng.NextDouble()).First();
                    picks.Add(best);
                    pack.Remove(best);
                    if (pack.Count > 0) pack.RemoveAt(rng.Next(pack.Count));   // the other drafter's pick
                }
            }
            return picks;
        }

        public static bool LimitedOver(LimitedRun run) =>
            run.mode == "draft" ? run.wins + run.losses >= DraftMatches : run.wins >= SealedMaxWins || run.losses >= SealedMaxLosses;

        public static List<string> FinishLimited(CollectionData col, CardDatabase db, MatchInfo info, bool won, Player me, Random rng)
        {
            var run = col.progress.limited;
            bool draft = run.mode == "draft";
            if (won) run.wins++; else run.losses++;
            var r = won ? new Reward { coins = draft ? 60 : 80, packs = 1, albumId = run.albumId } : null;
            var lines = Finish(col, db, info, won, me, r, rng);
            if (LimitedOver(run))
            {
                run.active = false;
                Reward end = null;
                if (draft && run.wins == DraftMatches) end = Reward.Boosters(1, run.albumId);
                if (!draft && run.wins >= SealedMaxWins) end = Reward.Boosters(2, run.albumId);
                if (draft && run.wins == DraftMatches) Progress.Record(col, "draftPerfect");
                if (!draft && run.wins >= SealedMaxWins) Progress.Record(col, "sealedPerfect");
                lines.Add($"{(draft ? "Draft" : "Sealed")} finished: {run.wins} win{(run.wins == 1 ? "" : "s")}, {run.losses} loss{(run.losses == 1 ? "" : "es")}." +
                          (end != null ? " Perfect run bonus: " + Progress.Grant(col, Albums(db), end, rng) : ""));
            }
            else lines.Add($"Record: {run.wins}–{run.losses}");
            return lines;
        }

        // ------------------------------------------------------------------ Computer vs computer betting

        public const float HouseEdge = 0.12f, MinMultiplier = 1.0f, MaxMultiplier = 3.0f;
        public const int MaxBet = 1000;
        public const int OddsGames = 400;

        /// <summary>Plays many quick hidden games between the two decks (seats alternate) and returns how often A wins.</summary>
        public static float SimulateWinChance(CardDatabase db, DeckList a, DeckList b, int games, int seed, Func<bool> cancelled = null)
        {
            var ra = Decks.Resolve(db, a);
            var rb = Decks.Resolve(db, b);
            int winsA = 0, decided = 0;
            for (int i = 0; i < games; i++)
            {
                if (cancelled != null && cancelled()) break;
                bool swap = i % 2 == 1;
                var g = new Game(db, seed + i);
                g.AddPlayer(0, "0", new AIController(0, seed + 7 * i), swap ? rb : ra, "");
                g.AddPlayer(1, "1", new AIController(0, seed + 13 * i), swap ? ra : rb, "");
                try { g.Run().Wait(); } catch { continue; }
                if (!g.over || g.isDraw) continue;
                decided++;
                if ((g.winner == 0) != swap) winsA++;
            }
            // a little smoothing towards 50/50 so a small sample never gives extreme odds
            return (winsA + 2f) / (decided + 4f);
        }

        /// <summary>Payout multiplier for a side that wins with chance p: fair odds minus a 12% house edge, kept between 1× and 3×.</summary>
        public static float Multiplier(float p)
        {
            float m = (1 - HouseEdge) / Math.Max(0.01f, p);
            m = (float)Math.Floor(m * 20) / 20f;   // round down to 0.05
            return Math.Max(MinMultiplier, Math.Min(MaxMultiplier, m));
        }

        public static int Payout(int bet, float multiplier) => (int)Math.Floor(bet * multiplier);
    }
}

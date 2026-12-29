// Ways to earn: daily login streak, daily missions, album milestones, achievements, game rewards,
// the Gym challenge, the lucky wheel, the daily store deal and card trade-ins. (No UnityEngine dependency.)
using System;
using System.Collections.Generic;
using System.Linq;

namespace PTCG
{
    /// <summary>Something the player receives. Packs/boosters go to albumId, or a random album when empty.</summary>
    [Serializable]
    public class Reward
    {
        public int coins, packs, boosters;
        public string albumId = "";

        public static Reward Coins(int n) => new Reward { coins = n };
        public static Reward Packs(int n, string album = "") => new Reward { packs = n, albumId = album };
        public static Reward Boosters(int n, string album = "") => new Reward { boosters = n, albumId = album };
        public Reward Plus(int c) { coins += c; return this; }

        public string Short()
        {
            var parts = new List<string>();
            if (boosters > 0) parts.Add($"{boosters} booster pack{(boosters == 1 ? "" : "s")}");
            if (packs > 0) parts.Add($"{packs} pack{(packs == 1 ? "" : "s")}");
            if (coins > 0) parts.Add($"{coins:N0} Pokecoins");
            return parts.Count == 0 ? "nothing" : string.Join(" + ", parts);
        }
    }

    [Serializable]
    public class MissionState
    {
        public string id = "";
        public string arg = "";
        public int progress;
        public int target;
        public bool claimed;
    }

    [Serializable]
    public class StatEntry
    {
        public string key = "";
        public int value;
    }

    /// <summary>Saved progress for all the reward systems (part of the collection save).</summary>
    [Serializable]
    public class ProgressData
    {
        public string loginClaimedDay = "";
        public int loginStreak;                 // day of the 7-day cycle last claimed (1..7)
        public string missionsDay = "";
        public List<MissionState> missions = new List<MissionState>();
        public string missionsBonusDay = "";
        public List<string> albumRewards = new List<string>();        // "albumId:25"
        public List<string> achievementsClaimed = new List<string>();
        public List<StatEntry> stats = new List<StatEntry>();          // lifetime counters
        public int gymCleared;                                          // gyms beaten so far (0..Gyms.Length)
        public string wheelDay = "";
        // game modes
        public bool survivalActive;
        public int survivalRound;
        public List<string> survivalDeck = new List<string>();
        public string survivalDeckName = "";
        public string weeklyWonWeek = "";
        public string bossWonDay = "";
        public LimitedRun limited = new LimitedRun();
        public List<string> puzzlesSolved = new List<string>();
        /// <summary>Game Modes notifications already seen, e.g. "boss:2026-10-28", "weekly:w147", "puzzles:12".</summary>
        public List<string> seenModes = new List<string>();

        public int Stat(string key) => stats.FirstOrDefault(s => s.key == key)?.value ?? 0;

        public void AddStat(string key, int n)
        {
            var e = stats.FirstOrDefault(s => s.key == key);
            if (e == null) { e = new StatEntry { key = key }; stats.Add(e); }
            e.value += n;
        }

        public void MaxStat(string key, int v)
        {
            var e = stats.FirstOrDefault(s => s.key == key);
            if (e == null) { e = new StatEntry { key = key }; stats.Add(e); }
            e.value = Math.Max(e.value, v);
        }

        public void SetStat(string key, int v)
        {
            var e = stats.FirstOrDefault(s => s.key == key);
            if (e == null) { e = new StatEntry { key = key }; stats.Add(e); }
            e.value = v;
        }
    }

    /// <summary>How a finished game was played (for its rewards).</summary>
    public class MatchInfo
    {
        public Difficulty difficulty = Difficulty.Normal;
        public string mode = "vs";        // "vs", "quick", "gym"
        public int gymIndex = -1;
        public bool collectionDeck;        // the player's deck uses only cards they own
        public string deckType = "";       // main Energy type of the player's deck
        public int aiDelay = 350;
        // ---- special modes
        /// <summary>Adjusts the game before it starts (Prize count, boss, puzzle setup …).</summary>
        public Action<Game> configure;
        /// <summary>Replaces the normal end-of-game rewards; returns the lines to show.</summary>
        public Func<Game, bool, List<string>> finish;
        /// <summary>Starts another game of the same kind (shown as "Play again").</summary>
        public Action replay;
        /// <summary>Where "Continue" goes after the game (e.g. the next Survival round); null = no Continue button.</summary>
        public Action next;
        public string nextLabel = "Continue";
        /// <summary>Computer vs computer: both sides are played by the computer.</summary>
        public bool spectate;
        public string leftName = "You", rightName = "";
        public string title = "";
    }

    public static class Progress
    {
        // ------------------------------------------------------------------ helpers

        public static string Day(DateTime t) => t.ToString("yyyy-MM-dd");

        /// <summary>A hash that is the same on every machine and every run (string.GetHashCode is not).</summary>
        public static int StableHash(string s)
        {
            unchecked
            {
                uint h = 2166136261;                       // FNV-1a
                foreach (char ch in s) { h ^= ch; h *= 16777619; }
                h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; h ^= h >> 16;   // mix the bits well
                return (int)(h & 0x7fffffff);
            }
        }

        /// <summary>Gives a reward. Returns a description such as "2 packs (Chaos Rising) + 50 Pokecoins".</summary>
        public static string Grant(CollectionData col, IList<Album> albums, Reward r, Random rng)
        {
            var parts = new List<string>();
            string AlbumFor()
            {
                if (!string.IsNullOrEmpty(r.albumId) && albums.Any(a => a.id == r.albumId)) return r.albumId;
                return albums.Count > 0 ? albums[rng.Next(albums.Count)].id : "";
            }
            string Title(string id) => albums.FirstOrDefault(a => a.id == id)?.title ?? id;
            if (r.boosters > 0)
            {
                var id = AlbumFor();
                col.AddPacks(id, r.boosters, PackType.Booster);
                parts.Add($"{r.boosters} {Title(id)} booster pack{(r.boosters == 1 ? "" : "s")}");
            }
            if (r.packs > 0)
            {
                var id = AlbumFor();
                col.AddPacks(id, r.packs, PackType.Pack);
                parts.Add($"{r.packs} {Title(id)} pack{(r.packs == 1 ? "" : "s")}");
            }
            if (r.coins > 0)
            {
                col.coins += r.coins;
                parts.Add($"{r.coins:N0} Pokecoins");
            }
            return string.Join(" + ", parts);
        }

        /// <summary>Counts something the player did: updates lifetime stats and today's missions.</summary>
        public static void Record(CollectionData col, string key, int n = 1)
        {
            if (n <= 0) return;
            var p = col.progress;
            p.AddStat(key, n);
            foreach (var m in p.missions)
            {
                if (m.claimed) continue;
                var t = MissionTemplates.FirstOrDefault(x => x.id == m.id);
                if (t.id == null) continue;
                if (StatKey(t, m.arg) == key) m.progress = Math.Min(m.target, m.progress + n);
            }
        }

        // ------------------------------------------------------------------ daily login (7-day cycle)

        public static readonly Reward[] LoginRewards =
        {
            Reward.Coins(50), Reward.Packs(1), Reward.Coins(100), Reward.Packs(1),
            Reward.Coins(150), Reward.Packs(2), Reward.Boosters(1).Plus(100),
        };

        /// <summary>Which day of the cycle can be claimed today (1..7), or 0 if today's reward was already taken.</summary>
        public static int LoginDayAvailable(CollectionData col, DateTime now)
        {
            var p = col.progress;
            if (p.loginClaimedDay == Day(now)) return 0;
            bool continued = p.loginClaimedDay == Day(now.AddDays(-1));
            return continued ? p.loginStreak % 7 + 1 : 1;
        }

        /// <summary>The cycle day to highlight (today's claimable day, or the one just claimed).</summary>
        public static int LoginDayShown(CollectionData col, DateTime now)
        {
            int d = LoginDayAvailable(col, now);
            return d > 0 ? d : col.progress.loginStreak;
        }

        public static string ClaimLogin(CollectionData col, IList<Album> albums, DateTime now, Random rng)
        {
            int d = LoginDayAvailable(col, now);
            if (d == 0) return null;
            var p = col.progress;
            bool continued = p.loginClaimedDay == Day(now.AddDays(-1));
            p.SetStat("loginRun", continued ? p.Stat("loginRun") + 1 : 1);
            p.MaxStat("bestLoginRun", p.Stat("loginRun"));
            p.loginStreak = d;
            p.loginClaimedDay = Day(now);
            return Grant(col, albums, LoginRewards[d - 1], rng);
        }

        // ------------------------------------------------------------------ daily missions

        public struct MissionTemplate
        {
            public string id, text, stat;
            public int target;
            public Reward reward;
            public bool typed;     // text and stat use a random deck type
        }

        static MissionTemplate M(string id, string text, string stat, int target, Reward r, bool typed = false) =>
            new MissionTemplate { id = id, text = text, stat = stat, target = target, reward = r, typed = typed };

        public static readonly MissionTemplate[] MissionTemplates =
        {
            M("win1", "Win a game", "win", 1, Reward.Coins(60)),
            M("win2", "Win 2 games", "win", 2, Reward.Packs(1)),
            M("play3", "Play 3 games", "game", 3, Reward.Coins(50)),
            M("ko6", "Knock Out 6 Pokémon", "ko", 6, Reward.Coins(50)),
            M("koex", "Knock Out a Pokémon ex", "koex", 1, Reward.Coins(60)),
            M("evo4", "Evolve your Pokémon 4 times", "evolve", 4, Reward.Coins(40)),
            M("trainer12", "Play 12 Trainer cards", "trainer", 12, Reward.Coins(40)),
            M("wintype", "Win a game with a {0} deck", "win:{0}", 1, Reward.Packs(1), true),
            M("winhard", "Win a game on Hard", "winHard", 1, Reward.Boosters(1)),
            M("open3", "Open 3 packs", "open", 3, Reward.Coins(50)),
            M("sell10", "Sell 10 duplicate cards", "sell", 10, Reward.Coins(40)),
            M("place8", "Put 8 new cards in your albums", "place", 8, Reward.Coins(50)),
            M("hit150", "Deal 150 damage with one attack", "hit150", 1, Reward.Coins(60)),
            M("gym", "Win a Gym battle", "gymWin", 1, Reward.Packs(1)),
            M("quick", "Win a Quick Match", "winQuick", 1, Reward.Coins(60)),
        };

        /// <summary>Completing all three missions of the day gives this bonus.</summary>
        public static readonly Reward MissionBonus = Reward.Boosters(1);

        static string StatKey(MissionTemplate t, string arg) => t.typed ? string.Format(t.stat, arg) : t.stat;

        public static string MissionText(MissionState m)
        {
            var t = MissionTemplates.FirstOrDefault(x => x.id == m.id);
            return t.id == null ? m.id : t.typed ? string.Format(t.text, m.arg) : t.text;
        }

        public static Reward MissionReward(MissionState m) => MissionTemplates.FirstOrDefault(x => x.id == m.id).reward ?? Reward.Coins(0);

        /// <summary>Picks today's 3 missions (the same for the whole day) if they haven't been picked yet.</summary>
        public static void EnsureMissions(CollectionData col, DateTime now)
        {
            var p = col.progress;
            var today = Day(now);
            if (p.missionsDay == today && p.missions.Count > 0) return;
            var rng = new Random(StableHash("missions" + today));
            var pool = MissionTemplates.ToList();
            // one "win" style mission, one "play" style and one collection style, so every day is doable
            string[][] groups =
            {
                new[] { "win1", "win2", "wintype", "winhard", "quick", "gym" },
                new[] { "play3", "ko6", "koex", "evo4", "trainer12", "hit150" },
                new[] { "open3", "sell10", "place8" },
            };
            p.missions.Clear();
            foreach (var g in groups)
            {
                var pickId = g[rng.Next(g.Length)];
                var t = pool.First(x => x.id == pickId);
                var arg = t.typed ? Decks.ThemeTypes[rng.Next(Decks.ThemeTypes.Length)] : "";
                p.missions.Add(new MissionState { id = t.id, arg = arg, target = t.target });
            }
            p.missionsDay = today;
        }

        public static string ClaimMission(CollectionData col, IList<Album> albums, MissionState m, Random rng)
        {
            if (m.claimed || m.progress < m.target) return null;
            m.claimed = true;
            return Grant(col, albums, MissionReward(m), rng);
        }

        public static bool MissionBonusAvailable(CollectionData col, DateTime now) =>
            col.progress.missionsDay == Day(now) && col.progress.missions.Count > 0 &&
            col.progress.missions.All(m => m.claimed) && col.progress.missionsBonusDay != Day(now);

        public static string ClaimMissionBonus(CollectionData col, IList<Album> albums, DateTime now, Random rng)
        {
            if (!MissionBonusAvailable(col, now)) return null;
            col.progress.missionsBonusDay = Day(now);
            return Grant(col, albums, MissionBonus, rng);
        }

        // ------------------------------------------------------------------ album milestones

        public static readonly int[] Milestones = { 25, 50, 75, 100 };

        public static Reward MilestoneReward(Album a, int percent)
        {
            switch (percent)
            {
                case 25: return Reward.Coins(100);
                case 50: return Reward.Boosters(1, a.id);
                case 75: return Reward.Boosters(2, a.id).Plus(200);
                default: return Reward.Boosters(5, a.id).Plus(1000);
            }
        }

        public static int Placed(CollectionData col, Album a) => a.slots.Count(c => col.IsPlaced(c.id));

        public static float Percent(CollectionData col, Album a) => a.slots.Count == 0 ? 0 : 100f * Placed(col, a) / a.slots.Count;

        public static bool MilestoneClaimed(CollectionData col, Album a, int pct) => col.progress.albumRewards.Contains(a.id + ":" + pct);

        public static bool MilestoneReady(CollectionData col, Album a, int pct) => !MilestoneClaimed(col, a, pct) && Percent(col, a) >= pct;

        public static string ClaimMilestone(CollectionData col, IList<Album> albums, Album a, int pct, Random rng)
        {
            if (!MilestoneReady(col, a, pct)) return null;
            col.progress.albumRewards.Add(a.id + ":" + pct);
            return Grant(col, albums, MilestoneReward(a, pct), rng);
        }

        public static int CompletedAlbums(CollectionData col, IList<Album> albums) => albums.Count(a => a.slots.Count > 0 && Placed(col, a) == a.slots.Count);

        // ------------------------------------------------------------------ achievements

        public class Achievement
        {
            public string id, title, text;
            public int target;
            public Func<CollectionData, IList<Album>, int> value;
            public Reward reward;
        }

        static Achievement A(string id, string title, string text, int target, Func<CollectionData, IList<Album>, int> value, Reward r) =>
            new Achievement { id = id, title = title, text = text, target = target, value = value, reward = r };

        static Func<CollectionData, IList<Album>, int> S(string key) => (c, _) => c.progress.Stat(key);

        public static readonly Achievement[] Achievements =
        {
            A("win1", "First Victory", "Win your first game", 1, S("win"), Reward.Coins(100)),
            A("win10", "Seasoned Trainer", "Win 10 games", 10, S("win"), Reward.Boosters(1)),
            A("win50", "Veteran", "Win 50 games", 50, S("win"), Reward.Boosters(3)),
            A("win100", "Master Trainer", "Win 100 games", 100, S("win"), Reward.Boosters(5).Plus(500)),
            A("hard1", "Bring It On", "Beat the computer on Hard", 1, S("winHard"), Reward.Boosters(1)),
            A("hard10", "Unstoppable", "Beat the computer on Hard 10 times", 10, S("winHard"), Reward.Boosters(3)),
            A("ko100", "Knockout Artist", "Knock Out 100 Pokémon", 100, S("ko"), Reward.Coins(300)),
            A("ko500", "Knockout Legend", "Knock Out 500 Pokémon", 500, S("ko"), Reward.Boosters(3)),
            A("hit300", "Heavy Hitter", "Deal 300 damage with one attack", 300, S("bestHit"), Reward.Coins(200)),
            A("collect1", "Home Grown", "Win with a deck made only of cards you own", 1, S("winCollection"), Reward.Boosters(1)),
            A("open10", "Pack Opener", "Open 10 packs", 10, S("open"), Reward.Coins(100)),
            A("open100", "Pack Addict", "Open 100 packs", 100, S("open"), Reward.Boosters(2)),
            A("open500", "Pack Legend", "Open 500 packs", 500, S("open"), Reward.Boosters(5)),
            A("sir", "Work of Art", "Pull a Special Illustration Rare", 1, S("pullSIR"), Reward.Coins(200)),
            A("top", "Jackpot Pull", "Pull a Hyper Rare (or rarer)", 1, S("pullTop"), Reward.Boosters(1).Plus(200)),
            A("coupon30", "Lucky Code", "Find a 30% coupon in a pack", 1, S("pull30"), Reward.Coins(100)),
            A("unique250", "Collector", "Own 250 different cards", 250, (c, _) => c.cards.Count(o => o.count > 0), Reward.Boosters(1)),
            A("unique1000", "Archivist", "Own 1,000 different cards", 1000, (c, _) => c.cards.Count(o => o.count > 0), Reward.Boosters(5)),
            A("album1", "Album Complete", "Complete an album", 1, CompletedAlbums, Reward.Boosters(3)),
            A("album5", "Shelf of Fame", "Complete 5 albums", 5, CompletedAlbums, Reward.Boosters(10).Plus(2000)),
            A("album22", "Completionist", "Complete every album", 22, CompletedAlbums, Reward.Coins(10000)),
            A("streak7", "Daily Devotion", "Log in 7 days in a row", 7, S("bestLoginRun"), Reward.Boosters(1)),
            A("gym", "Champion", "Beat every Gym and the Champion", GymCount, (c, _) => c.progress.gymCleared, Reward.Boosters(5)),
            A("wheel10", "Feeling Lucky", "Spin the lucky wheel 10 times", 10, S("wheel"), Reward.Coins(100)),
            A("trade10", "Trader", "Make 10 trade-ins", 10, S("trade"), Reward.Coins(200)),
            A("survival5", "Survivor", "Win 5 Survival rounds in one run", 5, S("survivalBest"), Reward.Boosters(1)),
            A("survival10", "Unbreakable", "Win 10 Survival rounds in one run", 10, S("survivalBest"), Reward.Boosters(3)),
            A("boss1", "Giant Slayer", "Defeat a Boss", 1, S("bossWin"), Reward.Coins(200)),
            A("boss10", "Boss Hunter", "Defeat 10 Bosses", 10, S("bossWin"), Reward.Boosters(3)),
            A("weekly1", "Rule Bender", "Win a Weekly Challenge", 1, S("weeklyWin"), Reward.Coins(200)),
            A("draft", "Draft Master", "Win all 3 matches of a Booster Draft", 1, S("draftPerfect"), Reward.Boosters(2)),
            A("sealed", "Sealed Champion", "Win 5 matches in a Sealed run", 1, S("sealedPerfect"), Reward.Boosters(3)),
            A("puzzle5", "Puzzler", "Solve 5 puzzles", 5, (c, _) => c.progress.puzzlesSolved.Count, Reward.Coins(200)),
            A("puzzleAll", "Grand Strategist", "Solve every puzzle", Puzzles.Count, (c, _) => c.progress.puzzlesSolved.Count, Reward.Boosters(3)),
            A("bet10", "High Roller", "Win 10 bets on computer games", 10, S("betWin"), Reward.Coins(100)),
        };

        public static bool AchievementReady(CollectionData col, IList<Album> albums, Achievement a) =>
            !col.progress.achievementsClaimed.Contains(a.id) && a.value(col, albums) >= a.target;

        public static string ClaimAchievement(CollectionData col, IList<Album> albums, Achievement a, Random rng)
        {
            if (!AchievementReady(col, albums, a)) return null;
            col.progress.achievementsClaimed.Add(a.id);
            return Grant(col, albums, a.reward, rng);
        }

        /// <summary>How many rewards are waiting to be claimed (for the "!" badges).</summary>
        public static int ClaimableCount(CollectionData col, IList<Album> albums, DateTime now)
        {
            EnsureMissions(col, now);
            int n = LoginDayAvailable(col, now) > 0 ? 1 : 0;
            n += col.progress.missions.Count(m => !m.claimed && m.progress >= m.target);
            if (MissionBonusAvailable(col, now)) n++;
            foreach (var a in albums) n += Milestones.Count(p => MilestoneReady(col, a, p));
            n += Achievements.Count(a => AchievementReady(col, albums, a));
            return n;
        }

        // ------------------------------------------------------------------ pulls (called when a pack is opened)

        public static void RecordPack(CollectionData col, List<PulledCard> pack)
        {
            Record(col, "open");
            foreach (var p in pack)
            {
                if (p.kind == PulledCard.Kind.Code && p.discount >= 30) Record(col, "pull30");
                if (p.kind != PulledCard.Kind.Card || p.data == null) continue;
                var r = p.data.rarity ?? "";
                if (r == "Special Illustration Rare") Record(col, "pullSIR");
                if (r.Contains("Hyper") || r.Contains("Black White") || r.Contains("Futuristic")) Record(col, "pullTop");
            }
        }

        // ------------------------------------------------------------------ games

        public static float CoinMultiplier(Difficulty d) => d == Difficulty.Easy ? 0.5f : d == Difficulty.Hard ? 1.5f : 1f;

        /// <summary>
        /// Records a finished game and gives its rewards. Returns the lines to show on the game-over screen.
        /// Packs: Easy 1 · Normal win 2 / lose 1 · Hard win 1 booster + 1 pack / lose 1 · Gym: the Gym's prize.
        /// Pokecoins: 5 per Knock Out + 40 for a win (10 otherwise), × 0.5 Easy / × 1.5 Hard, × 1.5 with a collection deck.
        /// </summary>
        public static List<string> FinishGame(CollectionData col, IList<Album> albums, MatchInfo info, bool won, bool draw,
            Player me, Random rng)
        {
            var lines = new List<string>();
            RecordGame(col, info, won, me);
            lines.Add(GameCoins(col, info, won, me));
            AddPackLines(col, albums, info, won, rng, lines);
            return lines;
        }

        /// <summary>Counts a finished game for missions, achievements and stats.</summary>
        public static void RecordGame(CollectionData col, MatchInfo info, bool won, Player me)
        {
            Record(col, "game");
            Record(col, "ko", me.knockOuts);
            Record(col, "koex", me.exKnockOuts);
            Record(col, "evolve", me.evolutions);
            Record(col, "trainer", me.trainersPlayed);
            col.progress.MaxStat("bestHit", me.maxDamageDealt);
            if (me.maxDamageDealt >= 150) Record(col, "hit150");
            if (won)
            {
                Record(col, "win");
                if (!string.IsNullOrEmpty(info.deckType)) Record(col, "win:" + info.deckType);
                if (info.difficulty == Difficulty.Hard) Record(col, "winHard");
                if (info.mode == "quick") Record(col, "winQuick");
                if (info.mode == "gym") Record(col, "gymWin");
                if (info.collectionDeck) Record(col, "winCollection");
            }
        }

        /// <summary>Pokecoins for a game: 5 per Knock Out + 40 for a win (10 otherwise), by difficulty. Returns the line to show.</summary>
        public static string GameCoins(CollectionData col, MatchInfo info, bool won, Player me, float extra = 1f)
        {
            float coins = 5 * me.knockOuts + (won ? 40 : 10);
            coins *= CoinMultiplier(info.difficulty);
            if (info.collectionDeck) coins *= 1.5f;
            coins *= extra;
            int c = (int)Math.Round(coins);
            col.coins += c;
            return $"+{c} Pokecoins  ({me.knockOuts} Knock Out{(me.knockOuts == 1 ? "" : "s")}{(info.collectionDeck ? ", collection deck ×1.5" : "")})";
        }

        static void AddPackLines(CollectionData col, IList<Album> albums, MatchInfo info, bool won, Random rng, List<string> lines)
        {
            // packs
            if (info.mode == "gym" && info.gymIndex >= 0 && info.gymIndex < Gyms.Length)
            {
                if (won)
                {
                    bool first = col.progress.gymCleared == info.gymIndex;
                    var g = Gyms[info.gymIndex];
                    var r = first ? GymFirstReward(albums, info.gymIndex) : Reward.Packs(1);
                    if (first) col.progress.gymCleared = info.gymIndex + 1;
                    lines.Add((first ? $"{g.title} defeated! Prize: " : "Rematch won: ") + Grant(col, albums, r, rng));
                }
                else lines.Add("Try the Gym again - you can retry as often as you like.");
            }
            else
            {
                Reward r;
                if (info.mode == "speed") r = won ? Reward.Packs(1) : new Reward();     // short games, smaller prize
                else if (info.difficulty == Difficulty.Easy) r = Reward.Packs(1);
                else if (info.difficulty == Difficulty.Hard) r = won ? new Reward { boosters = 1, packs = 1 } : Reward.Packs(1);
                else r = Reward.Packs(won ? 2 : 1);
                if (won && info.collectionDeck) r.packs += 1;
                if (r.packs + r.boosters + r.coins > 0) lines.Add("Reward: " + Grant(col, albums, r, rng));
            }
        }

        // ------------------------------------------------------------------ Gym challenge

        public struct Gym
        {
            public string title, type;
            public Difficulty difficulty;
        }

        public const int GymCount = 9;

        /// <summary>Eight Gyms (one per Energy type) and a final Champion battle.</summary>
        public static readonly Gym[] Gyms =
        {
            new Gym { title = "Grass Gym", type = "Grass", difficulty = Difficulty.Easy },
            new Gym { title = "Fire Gym", type = "Fire", difficulty = Difficulty.Normal },
            new Gym { title = "Water Gym", type = "Water", difficulty = Difficulty.Normal },
            new Gym { title = "Lightning Gym", type = "Lightning", difficulty = Difficulty.Normal },
            new Gym { title = "Fighting Gym", type = "Fighting", difficulty = Difficulty.Normal },
            new Gym { title = "Psychic Gym", type = "Psychic", difficulty = Difficulty.Hard },
            new Gym { title = "Metal Gym", type = "Metal", difficulty = Difficulty.Hard },
            new Gym { title = "Darkness Gym", type = "Darkness", difficulty = Difficulty.Hard },
            new Gym { title = "Champion", type = "", difficulty = Difficulty.Hard },
        };

        public static Reward GymFirstReward(IList<Album> albums, int i)
        {
            if (i == Gyms.Length - 1) return Reward.Boosters(5).Plus(1000);
            var album = albums.Count > 0 ? albums[i % albums.Count].id : "";
            return Reward.Boosters(1 + i / 3, album).Plus(100 + 50 * i);
        }

        /// <summary>The Gym's deck: its type's theme deck; the Champion uses a deck that hits your Weakness.</summary>
        public static DeckList GymDeck(CardDatabase db, int i, DeckList playerDeck)
        {
            var g = Gyms[i];
            if (string.IsNullOrEmpty(g.type))
            {
                var d = Decks.ForDifficulty(db, Difficulty.Hard, playerDeck, 9001);
                if (d != null) d.name = "Champion's " + d.name;
                return d;
            }
            var deck = Decks.Theme(db, g.type, 300 + i) ?? Decks.Theme(db, "Fire", 1);
            deck.name = g.title + " Leader's Deck";
            return deck;
        }

        // ------------------------------------------------------------------ lucky wheel

        public struct WheelPrize
        {
            public string label;
            public Reward reward;
            public float weight;
        }

        public static readonly WheelPrize[] Wheel =
        {
            new WheelPrize { label = "25", reward = Reward.Coins(25), weight = 22 },
            new WheelPrize { label = "1 Pack", reward = Reward.Packs(1), weight = 14 },
            new WheelPrize { label = "50", reward = Reward.Coins(50), weight = 18 },
            new WheelPrize { label = "2 Packs", reward = Reward.Packs(2), weight = 8 },
            new WheelPrize { label = "75", reward = Reward.Coins(75), weight = 14 },
            new WheelPrize { label = "BOOSTER", reward = Reward.Boosters(1), weight = 4 },
            new WheelPrize { label = "100", reward = Reward.Coins(100), weight = 12 },
            new WheelPrize { label = "150", reward = Reward.Coins(150), weight = 8 },
        };

        public static bool CanSpin(CollectionData col, DateTime now) => col.progress.wheelDay != Day(now);

        /// <summary>Picks the prize (index into Wheel) and records the spin. The reward is given with Grant after the animation.</summary>
        public static int Spin(CollectionData col, DateTime now, Random rng)
        {
            col.progress.wheelDay = Day(now);
            Record(col, "wheel");
            float total = Wheel.Sum(w => w.weight), roll = (float)rng.NextDouble() * total;
            for (int i = 0; i < Wheel.Length; i++)
            {
                roll -= Wheel[i].weight;
                if (roll <= 0) return i;
            }
            return 0;
        }

        // ------------------------------------------------------------------ daily store deal

        public const int DealPercent = 25;

        /// <summary>Today's album on sale in the Store (changes every day).</summary>
        public static Album DealAlbum(IList<Album> albums, DateTime now) =>
            albums.Count == 0 ? null : albums[StableHash("deal" + Day(now)) % albums.Count];

        // ------------------------------------------------------------------ trade-in

        /// <summary>Rarity ladder for trade-ins (5 duplicates of one step → 1 random card of the next step, same album).</summary>
        public static readonly string[] TradeLadder =
        {
            "Common", "Uncommon", "Rare", "Double Rare", "Illustration Rare", "Ultra Rare", "Special Illustration Rare",
        };

        public const int TradeCost = 5;

        public static string NextRarity(Album a, string rarity)
        {
            int i = Array.IndexOf(TradeLadder, rarity);
            if (i < 0) return null;
            for (int j = i + 1; j < TradeLadder.Length; j++)
                if (a.slots.Any(c => SameTier(c.rarity, TradeLadder[j]))) return TradeLadder[j];
            // top of the ladder: the rarest cards of the album
            var top = a.slots.Where(c => Album.TierOf(c.rarity) >= 3 && Array.IndexOf(TradeLadder, c.rarity) < 0).Select(c => c.rarity).FirstOrDefault();
            return i >= 2 ? top : null;
        }

        static bool SameTier(string cardRarity, string ladder) =>
            cardRarity == ladder || (ladder == "Rare" && cardRarity == "Rare Holo");

        /// <summary>Spare copies (beyond the one kept for the album) of this album's cards of a rarity.</summary>
        public static int Spares(CollectionData col, Album a, string rarity) =>
            a.slots.Where(c => SameTier(c.rarity, rarity)).Sum(c => Economy.Extra(col.Get(c.id)));

        /// <summary>Trades 5 spare copies of one rarity for a random card of the next rarity up (unowned cards are favoured).</summary>
        public static CardData TradeIn(CollectionData col, Album a, string rarity, Random rng)
        {
            var next = NextRarity(a, rarity);
            if (next == null || Spares(col, a, rarity) < TradeCost) return null;
            int left = TradeCost;
            // take from the most-duplicated cards first, plain copies before reverse holos
            foreach (var c in a.slots.Where(c => SameTier(c.rarity, rarity)).OrderByDescending(c => Economy.Extra(col.Get(c.id))))
            {
                var o = col.Get(c.id);
                while (left > 0 && Economy.Extra(o) > 0)
                {
                    bool plainSpare = o.count - o.holo > (o.holo > 0 ? 0 : 1);
                    if (!plainSpare) o.holo--;
                    o.count--;
                    left--;
                }
                if (left == 0) break;
            }
            var pool = a.slots.Where(c => SameTier(c.rarity, next)).ToList();
            var unowned = pool.Where(c => col.Owned(c.id) == 0).ToList();
            var pick = unowned.Count > 0 && rng.NextDouble() < 0.7 ? unowned[rng.Next(unowned.Count)] : pool[rng.Next(pool.Count)];
            col.GetOrAdd(pick.id).count++;
            Record(col, "trade");
            return pick;
        }
    }
}

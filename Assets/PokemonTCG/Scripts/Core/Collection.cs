// Card collection: albums, owned cards and booster pack contents (no UnityEngine dependency).
using System;
using System.Collections.Generic;
using System.Linq;

namespace PTCG
{
    [Serializable]
    public class OwnedCard
    {
        public string id = "";
        public int count;      // copies owned (normal + reverse holo)
        public int holo;       // how many of them are reverse holo
        public bool placed;    // put into the album by the player
    }

    /// <summary>A store discount coupon from a pack's code card.</summary>
    [Serializable]
    public class Coupon
    {
        public string code = "";
        public int percent;
        public bool used;
    }

    /// <summary>Booster packs have twice the cards of a regular pack (and cost a bit less than two packs).</summary>
    public enum PackType { Booster, Pack }

    [Serializable]
    public class AlbumPacks
    {
        public string albumId = "";
        public int count;      // unopened booster packs (older saves: every pack was a booster)
        public int small;      // unopened regular packs
    }

    [Serializable]
    public class CollectionData
    {
        public int packs = 5;              // legacy single pack count (moved into albumPacks on load)
        public List<AlbumPacks> albumPacks = new List<AlbumPacks>();   // unopened packs per album
        public List<string> welcomeGifts = new List<string>();          // albums whose free starter packs were given
        public int coins;                  // Pokecoins
        public int packsOpened;
        public int energyCards;
        public List<string> codes = new List<string>();     // every code card ever pulled
        public List<Coupon> coupons = new List<Coupon>();   // the store discounts they carry
        public ProgressData progress = new ProgressData();   // missions, streaks, achievements, gyms …

        /// <summary>All unopened packs of an album (boosters + regular packs).</summary>
        public int PacksOf(string albumId) => PacksOf(albumId, PackType.Booster) + PacksOf(albumId, PackType.Pack);

        public int PacksOf(string albumId, PackType type)
        {
            var e = albumPacks.FirstOrDefault(a => a.albumId == albumId);
            return e == null ? 0 : type == PackType.Booster ? e.count : e.small;
        }

        public int TotalPacks => albumPacks.Sum(a => a.count + a.small);

        public void AddPacks(string albumId, int n, PackType type)
        {
            var e = albumPacks.FirstOrDefault(a => a.albumId == albumId);
            if (e == null) { e = new AlbumPacks { albumId = albumId }; albumPacks.Add(e); }
            if (type == PackType.Booster) e.count = Math.Max(0, e.count + n);
            else e.small = Math.Max(0, e.small + n);
        }

        public List<Coupon> UnusedCoupons() => coupons.Where(c => !c.used).OrderByDescending(c => c.percent).ToList();
        public List<OwnedCard> cards = new List<OwnedCard>();

        public OwnedCard Get(string id) => cards.FirstOrDefault(c => c.id == id);

        public OwnedCard GetOrAdd(string id)
        {
            var o = Get(id);
            if (o == null) { o = new OwnedCard { id = id }; cards.Add(o); }
            return o;
        }

        public int Owned(string id) => Get(id)?.count ?? 0;
        public bool IsPlaced(string id) => Get(id)?.placed ?? false;
    }

    /// <summary>One card that came out of a pack.</summary>
    public class PulledCard
    {
        public enum Kind { Card, Energy, Code }
        public Kind kind;
        public CardData data;     // null for the code card
        public bool holo;         // reverse holo
        public bool isNew;        // first copy in the collection
        public string code = "";
        public int discount;      // code card: store discount in percent
        public string slotName = "";

        public bool IsHit => kind == Kind.Card && !holo && Album.TierOf(data.rarity) >= 3;
    }

    /// <summary>An album (one per set) and how its packs are put together.</summary>
    public class Album
    {
        public string id, title, coverImage, packImage;
        /// <summary>Extra pack wrappers for albums that have more than one (shown in turn). Empty = just packImage.</summary>
        public List<string> extraPackImages = new List<string>();
        public List<string> PackImages
        {
            get { var l = new List<string> { packImage }; l.AddRange(extraPackImages); return l; }
        }
        public List<CardData> slots = new List<CardData>();   // album order
        public List<(string label, int start)> sections = new List<(string, int)>();

        // pack pools
        public List<CardData> commons, uncommons, rares, reversePool;
        public List<(List<CardData> pool, float weight, string label)> hitTable = new List<(List<CardData>, float, string)>();
        public List<CardData> specialReverse = new List<CardData>(); // e.g. "Pikachu Rare" subset
        public float specialReverseChance;

        public int SlotOf(string cardId) => slots.FindIndex(c => c.id == cardId);

        /// <summary>Pack size range and the chance / maximum of each card type (higher weight = more likely).</summary>
        public const int PackMin = 3, PackMax = 6;
        public static readonly (string slot, float weight, int max)[] SlotTable =
        {
            ("Common", 40, 4),
            ("Uncommon", 25, 3),
            ("Reverse", 15, 2),
            ("Rare", 10, 1),
            ("Energy", 6, 1),
            ("Code", 4, 1),
        };

        public static int TierOf(string rarity)
        {
            switch (rarity)
            {
                case "Common": return 0;
                case "Uncommon": return 1;
                case "Rare": return 2;
                case "Rare Holo": return 2;
                default: return 3;
            }
        }

        // ------------------------------------------------------------------ albums

        static List<Album> cache;
        static CardDatabase cacheDb;

        /// <summary>Every album, in the same order as the official galleries (built once, then reused).</summary>
        public static List<Album> All(CardDatabase db)
        {
            if (cache != null && cacheDb == db) return cache;
            cacheDb = db;
            return cache = new List<Album> { Celebration30(db), PitchBlack(db), ChaosRising(db), PerfectOrder(db), AscendedHeroes(db), PhantasmalFlames(db), MegaEvolution(db),
                BlackBoltWhiteFlare(db), DestinedRivals(db), JourneyTogether(db),
                PrismaticEvolutions(db), SurgingSparks(db), StellarCrown(db),
                ShroudedFable(db), TwilightMasquerade(db), TemporalForces(db),
                PaldeanFates(db), ParadoxRift(db), Pokemon151(db),
                ObsidianFlames(db), PaldeaEvolved(db), ScarletViolet(db) };
        }

        public static Album Find(CardDatabase db, string id) => All(db).FirstOrDefault(a => a.id == id);

        /// <summary>Builds an album for one set with the usual pack pools; extra hit rarities can be weighted.</summary>
        static Album Standard(CardDatabase db, string setId, string id, string title, string artName,
            params (string rarity, float weight)[] hits)
            => Standard(db, new[] { (setId, title) }, id, title, artName, hits);

        /// <summary>
        /// An album made of one or more sets (each its own section). Every pack draws from all of them,
        /// so for a double set like Black Bolt / White Flare both wrappers give the same cards at the same rates.
        /// </summary>
        static Album Standard(CardDatabase db, (string setId, string section)[] sets, string id, string title, string artName,
            params (string rarity, float weight)[] hits)
        {
            var a = new Album
            {
                id = id,
                title = title,
                coverImage = $"Pokemon Images/Collection/{artName} - Album.png",
                packImage = $"Pokemon Images/Collection/{artName} - Pack.png",
            };
            var main = new List<CardData>();
            foreach (var (setId, section) in sets)
            {
                var cards = db.all.Where(c => c.set == setId).OrderBy(c => int.Parse(c.number)).ToList();
                a.sections.Add((section, main.Count));
                main.AddRange(cards);
            }
            a.slots.AddRange(main);
            List<CardData> R(params string[] rarities) => main.Where(c => rarities.Contains(c.rarity)).ToList();
            a.commons = R("Common");
            a.uncommons = R("Uncommon");
            if (a.uncommons.Count == 0) a.uncommons = a.commons;
            a.rares = R("Rare", "Rare Holo");
            a.reversePool = R("Common", "Uncommon", "Rare", "Rare Holo");
            foreach (var (rarity, weight) in hits)
            {
                var pool = rarity == "Rare" ? a.rares : R(rarity);
                if (pool.Count > 0) a.hitTable.Add((pool, weight, rarity));
            }
            foreach (var g in main.Where(c => TierOf(c.rarity) >= 3).GroupBy(c => c.rarity))
                if (!a.hitTable.Any(h => h.label == g.Key)) a.hitTable.Add((g.ToList(), 2, g.Key));
            return a;
        }

        /// <summary>Mega Evolution-Pitch Black (120 cards).</summary>
        public static Album PitchBlack(CardDatabase db) => Standard(db, "me5", "pitch-black", "Pitch Black", "Pitch Black",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Mega Hyper Rare", 0.6f));

        /// <summary>Mega Evolution-Chaos Rising (122 cards).</summary>
        public static Album ChaosRising(CardDatabase db) => Standard(db, "me4", "chaos-rising", "Chaos Rising", "Chaos Rising",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Mega Hyper Rare", 0.6f));

        /// <summary>Mega Evolution-Perfect Order.</summary>
        public static Album PerfectOrder(CardDatabase db) => Standard(db, "me3", "perfect-order", "Perfect Order", "Perfect Order",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Mega Hyper Rare", 0.6f));

        /// <summary>Mega Evolution-Ascended Heroes (295 cards, a special set with Mega Attack Rares).</summary>
        public static Album AscendedHeroes(CardDatabase db) => Standard(db, "me2pt5", "ascended-heroes", "Ascended Heroes", "Ascended Heroes",
            ("Rare", 50), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 8), ("Mega Attack Rare", 4),
            ("Special Illustration Rare", 3), ("Mega Hyper Rare", 0.6f));

        /// <summary>Mega Evolution-Phantasmal Flames (130 cards).</summary>
        public static Album PhantasmalFlames(CardDatabase db) => Standard(db, "me2", "phantasmal-flames", "Phantasmal Flames", "Phantasmal Flames",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Mega Hyper Rare", 0.6f));

        /// <summary>Mega Evolution, the first set of the series (188 cards).</summary>
        public static Album MegaEvolution(CardDatabase db) => Standard(db, "me1", "mega-evolution", "Mega Evolution", "Mega Evolution",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Mega Hyper Rare", 0.6f));

        /// <summary>Scarlet & Violet-Black Bolt and White Flare: one album, two sections, two pack wrappers.</summary>
        public static Album BlackBoltWhiteFlare(CardDatabase db)
        {
            var a = Standard(db, new[] { ("zsv10pt5", "Black Bolt"), ("rsv10pt5", "White Flare") },
                "black-bolt-white-flare", "Black Bolt and White Flare", "Black Bolt",
                ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 24), ("Ultra Rare", 9),   // 138 Illustration Rares: pulled more often
                ("Special Illustration Rare", 3), ("Black White Rare", 0.6f));
            a.coverImage = "Pokemon Images/Collection/Black Bolt and White Flare - Album.png";
            a.extraPackImages.Add("Pokemon Images/Collection/White Flare - Pack.png");
            return a;
        }

        /// <summary>Scarlet & Violet-Destined Rivals (244 cards).</summary>
        public static Album DestinedRivals(CardDatabase db) => Standard(db, "sv10", "destined-rivals", "Destined Rivals", "Destined Rivals",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-Journey Together (190 cards).</summary>
        public static Album JourneyTogether(CardDatabase db) => Standard(db, "sv9", "journey-together", "Journey Together", "Journey Together",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-Prismatic Evolutions (180 cards; no Illustration Rares, but 32 Special Illustration Rares).</summary>
        public static Album PrismaticEvolutions(CardDatabase db) => Standard(db, "sv8pt5", "prismatic-evolutions", "Prismatic Evolutions", "Prismatic Evolutions",
            ("Rare", 50), ("Double Rare", 17), ("Ultra Rare", 9), ("ACE SPEC Rare", 6),
            ("Special Illustration Rare", 6), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-Surging Sparks (252 cards, with ACE SPEC Rares).</summary>
        public static Album SurgingSparks(CardDatabase db) => Standard(db, "sv8", "surging-sparks", "Surging Sparks", "Surging Sparks",
            ("Rare", 50), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9), ("ACE SPEC Rare", 5),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-Stellar Crown (175 cards, with ACE SPEC Rares).</summary>
        public static Album StellarCrown(CardDatabase db) => Standard(db, "sv7", "stellar-crown", "Stellar Crown", "Stellar Crown",
            ("Rare", 50), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9), ("ACE SPEC Rare", 4),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-Shrouded Fable (97 cards, a small special set).</summary>
        public static Album ShroudedFable(CardDatabase db) => Standard(db, "sv6pt5", "shrouded-fable", "Shrouded Fable", "Shrouded Fable",
            ("Rare", 50), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9), ("ACE SPEC Rare", 4),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-Twilight Masquerade (226 cards, with ACE SPEC Rares).</summary>
        public static Album TwilightMasquerade(CardDatabase db) => Standard(db, "sv6", "twilight-masquerade", "Twilight Masquerade", "Twilight Masquerade",
            ("Rare", 50), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9), ("ACE SPEC Rare", 5),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-Temporal Forces (218 cards, with ACE SPEC Rares).</summary>
        public static Album TemporalForces(CardDatabase db) => Standard(db, "sv5", "temporal-forces", "Temporal Forces", "Temporal Forces",
            ("Rare", 50), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9), ("ACE SPEC Rare", 5),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>
        /// Scarlet & Violet-Paldean Fates (245 cards). A special set: 120 of the cards are Shiny Rares (the "Shiny Vault"),
        /// so a Shiny Rare shows up in the rare slot far more often than in other albums.
        /// </summary>
        public static Album PaldeanFates(CardDatabase db) => Standard(db, "sv4pt5", "paldean-fates", "Paldean Fates", "Paldean Fates",
            ("Rare", 38), ("Shiny Rare", 30), ("Double Rare", 12), ("Illustration Rare", 4), ("Ultra Rare", 4),
            ("Shiny Ultra Rare", 4), ("Special Illustration Rare", 2), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-Paradox Rift (266 cards).</summary>
        public static Album ParadoxRift(CardDatabase db) => Standard(db, "sv4", "paradox-rift", "Paradox Rift", "Paradox Rift",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-151 (206 cards: the original 151 Pokémon).</summary>
        public static Album Pokemon151(CardDatabase db) => Standard(db, "sv3pt5", "151", "151", "151",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-Obsidian Flames (229 cards).</summary>
        public static Album ObsidianFlames(CardDatabase db) => Standard(db, "sv3", "obsidian-flames", "Obsidian Flames", "Obsidian Flames",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet-Paldea Evolved (277 cards).</summary>
        public static Album PaldeaEvolved(CardDatabase db) => Standard(db, "sv2", "paldea-evolved", "Paldea Evolved", "Paldea Evolved",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>Scarlet & Violet base set (256 cards).</summary>
        public static Album ScarletViolet(CardDatabase db) => Standard(db, "sv1", "scarlet-violet", "Scarlet & Violet", "Scarlet & Violet",
            ("Rare", 52), ("Double Rare", 17), ("Illustration Rare", 11), ("Ultra Rare", 9),
            ("Special Illustration Rare", 3), ("Hyper Rare", 1));

        /// <summary>30th Celebration: 158 main-set cards + the 30-card Classic Collection.</summary>
        public static Album Celebration30(CardDatabase db)
        {
            var main = db.all.Where(c => c.set == "me55").OrderBy(c => int.Parse(c.number)).ToList();
            var classic = db.all.Where(c => c.set == "me55c").OrderBy(c => int.Parse(c.number)).ToList();
            var a = new Album
            {
                id = "30th-celebration",
                title = "30th Celebration",
                coverImage = "Pokemon Images/Collection/30th Celebration - Album.png",
                packImage = "Pokemon Images/Collection/30th Celebration - Pack.png",
            };
            a.slots.AddRange(main);
            a.sections.Add(("30th Celebration", 0));
            if (classic.Count > 0)
            {
                a.sections.Add(("Classic Collection", a.slots.Count));
                a.slots.AddRange(classic);
            }

            List<CardData> R(params string[] rarities) => main.Where(c => rarities.Contains(c.rarity)).ToList();
            a.commons = R("Common");
            a.uncommons = R("Uncommon");
            if (a.uncommons.Count == 0) a.uncommons = a.commons;   // this set has no Uncommons
            a.rares = R("Rare", "Rare Holo");
            a.reversePool = R("Common", "Uncommon", "Rare", "Rare Holo");
            a.specialReverse = R("Pikachu Rare");
            a.specialReverseChance = 0.35f;
            void Hit(float w, string label, List<CardData> pool) { if (pool.Count > 0) a.hitTable.Add((pool, w, label)); }
            Hit(52, "Rare", a.rares);
            Hit(17, "Double Rare", R("Double Rare"));
            Hit(11, "Illustration Rare", R("Illustration Rare"));
            Hit(10, "Classic Collection", classic);
            Hit(4, "Special Illustration Rare", R("Special Illustration Rare"));
            Hit(1.2f, "Futuristic Rare", R("Futuristic Rare"));
            // any other hit rarities present in the data
            foreach (var g in main.Where(c => TierOf(c.rarity) >= 3).GroupBy(c => c.rarity))
                if (!a.hitTable.Any(h => h.label == g.Key) && g.Key != "Pikachu Rare") Hit(2, g.Key, g.ToList());
            return a;
        }

        // ------------------------------------------------------------------ opening packs

        /// <summary>Cards in a pack of this type, e.g. "3–6" (a booster has double: "6–12").</summary>
        public static string CardRange(PackType type) => type == PackType.Booster ? $"{PackMin * 2}–{PackMax * 2}" : $"{PackMin}–{PackMax}";

        /// <summary>
        /// A regular pack: 3–6 cards, each type drawn by chance (see SlotTable): up to 4 Common, 3 Uncommon,
        /// 2 Reverse Holo, 1 Rare-or-better, 1 Basic Energy, 1 code card (store coupon).
        /// A booster pack doubles everything: 6–12 cards, up to 8 Common, 6 Uncommon, 4 Reverse Holo,
        /// 2 Rare-or-better, 2 Basic Energy and 2 code cards - same chances per card.
        /// Cards are added to the collection; the list is in reveal order (energy & codes first, the hits last).
        /// </summary>
        public List<PulledCard> OpenPack(CardDatabase db, CollectionData col, Random rng, PackType type)
        {
            int mult = type == PackType.Booster ? 2 : 1;
            var pack = new List<PulledCard>();
            var used = new HashSet<string>();
            CardData Pick(List<CardData> pool)
            {
                if (pool == null || pool.Count == 0) return null;
                for (int i = 0; i < 20; i++)
                {
                    var c = pool[rng.Next(pool.Count)];
                    if (used.Add(c.id)) return c;
                }
                return pool[rng.Next(pool.Count)];
            }

            // 3 to 6 cards. Each card's type is drawn by chance (Common most likely, code card least likely),
            // never exceeding the per-type maximum.
            int size = rng.Next(PackMin * mult, PackMax * mult + 1);
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < size; i++)
            {
                var open = SlotTable.Where(t => (counts.TryGetValue(t.slot, out var n) ? n : 0) < t.max * mult).ToList();
                if (open.Count == 0) break;
                float total = open.Sum(t => t.weight), roll = (float)rng.NextDouble() * total;
                var chosen = open[open.Count - 1];
                foreach (var t in open) { roll -= t.weight; if (roll <= 0) { chosen = t; break; } }
                counts[chosen.slot] = (counts.TryGetValue(chosen.slot, out var c) ? c : 0) + 1;
            }
            int Count(string slot) => counts.TryGetValue(slot, out var n) ? n : 0;

            // build in reveal order: energy & coupon first, the Rare-or-better last
            var energies = db.all.Where(c => c.IsBasicEnergy).ToList();
            for (int i = 0; i < Count("Energy") && energies.Count > 0; i++)
                pack.Add(new PulledCard { kind = PulledCard.Kind.Energy, data = energies[rng.Next(energies.Count)], slotName = "Basic Energy" });
            for (int i = 0; i < Count("Code"); i++)
                pack.Add(new PulledCard { kind = PulledCard.Kind.Code, code = MakeCode(rng), discount = Economy.RollDiscount(rng), slotName = "Store Coupon" });
            for (int i = 0; i < Count("Common"); i++) Add(pack, Pick(commons), false, "Common");
            for (int i = 0; i < Count("Uncommon"); i++) Add(pack, Pick(uncommons), false, uncommons == commons ? "Common" : "Uncommon");
            for (int i = 0; i < Count("Reverse"); i++)
            {
                if (i % 2 == 1 && specialReverse.Count > 0 && rng.NextDouble() < specialReverseChance) Add(pack, Pick(specialReverse), false, specialReverse[0].rarity);
                else Add(pack, Pick(reversePool), true, "Reverse Holo");
            }
            for (int r = 0; r < Count("Rare") && hitTable.Count > 0; r++)
            {
                float total = hitTable.Sum(h => h.weight), roll = (float)rng.NextDouble() * total;
                var hit = hitTable[0];
                foreach (var h in hitTable) { roll -= h.weight; if (roll <= 0) { hit = h; break; } }
                Add(pack, Pick(hit.pool), false, hit.label);
            }

            // record in the collection
            col.AddPacks(id, -1, type);
            col.packsOpened++;
            if (col.progress == null) col.progress = new ProgressData();
            foreach (var p in pack)
            {
                switch (p.kind)
                {
                    case PulledCard.Kind.Energy: col.energyCards++; break;
                    case PulledCard.Kind.Code:
                        col.codes.Add(p.code);
                        col.coupons.Add(new Coupon { code = p.code, percent = p.discount });
                        break;
                    case PulledCard.Kind.Card:
                        var o = col.GetOrAdd(p.data.id);
                        p.isNew = o.count == 0;
                        o.count++;
                        if (p.holo) o.holo++;
                        break;
                }
            }
            Progress.RecordPack(col, pack);
            return pack;
        }

        static void Add(List<PulledCard> pack, CardData c, bool holo, string slot)
        {
            if (c != null) pack.Add(new PulledCard { kind = PulledCard.Kind.Card, data = c, holo = holo, slotName = slot });
        }

        static string MakeCode(Random rng)
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            string Part(int n) => new string(Enumerable.Range(0, n).Select(_ => chars[rng.Next(chars.Length)]).ToArray());
            return $"{Part(3)}-{Part(4)}-{Part(3)}-{Part(3)}";
        }
    }
}

namespace PTCG
{
    /// <summary>Pokecoins: selling duplicate cards and buying packs.</summary>
    public static class Economy
    {
        public const int EnergySellPrice = 2;

        /// <summary>
        /// Store offers. A booster pack has double the cards of a regular pack but costs less than two of them,
        /// so it's the better deal; regular packs are the cheaper way in.
        /// </summary>
        public static readonly (PackType type, int packs, int price, string label)[] Offers =
        {
            (PackType.Booster, 1, 150, "1 Booster Pack"),
            (PackType.Booster, 3, 420, "3 Booster Packs"),
            (PackType.Booster, 10, 1300, "10 Booster Packs"),
            (PackType.Pack, 1, 80, "1 Pack"),
            (PackType.Pack, 3, 225, "3 Packs"),
            (PackType.Pack, 10, 700, "10 Packs"),
        };

        /// <summary>Coins for one copy of a card.</summary>
        public static int SellPrice(CardData c, bool holo)
        {
            int p;
            switch (c.rarity)
            {
                case "Common": p = 5; break;
                case "Uncommon": p = 8; break;
                case "Rare": case "Rare Holo": p = 20; break;
                case "Pikachu Rare": p = 40; break;
                case "Double Rare": p = 50; break;
                case "Illustration Rare": p = 70; break;
                case "Ultra Rare": case "Rare Ultra": p = 90; break;
                case "Special Illustration Rare": p = 200; break;
                default:
                    p = c.rarity.Contains("Secret") || c.rarity.Contains("Hyper") || c.rarity.Contains("Futuristic") ? 250 : 60;
                    break;
            }
            return holo ? p * 3 / 2 : p;
        }

        /// <summary>Copies beyond the one kept for the album.</summary>
        public static int Extra(OwnedCard o) => o == null ? 0 : Math.Max(0, o.count - 1);

        // We always keep one copy for the album (a reverse holo if we have one) and sell plain copies first.
        static int SellableNormal(OwnedCard o) => Math.Max(0, (o.count - o.holo) - (o.holo > 0 ? 0 : 1));
        static int SellableHolo(OwnedCard o) => Math.Max(0, o.holo - 1);

        /// <summary>Price of the next copy that would be sold.</summary>
        public static int NextPrice(CardData c, OwnedCard o) => SellPrice(c, SellableNormal(o) == 0);

        /// <summary>Value of selling all extra copies.</summary>
        public static int ExtraValue(CardData c, OwnedCard o) =>
            o == null ? 0 : SellableNormal(o) * SellPrice(c, false) + SellableHolo(o) * SellPrice(c, true);

        /// <summary>Sells up to n extra copies (never the last one). Returns coins earned.</summary>
        public static int Sell(CollectionData col, CardData c, int n)
        {
            var o = col.Get(c.id);
            int earned = 0, sold = 0;
            for (int i = 0; i < n && o != null && Extra(o) > 0; i++)
            {
                bool holo = SellableNormal(o) == 0;
                if (holo) o.holo--;
                o.count--;
                earned += SellPrice(c, holo);
                sold++;
            }
            col.coins += earned;
            if (col.progress != null) Progress.Record(col, "sell", sold);
            return earned;
        }

        public static int SellEnergy(CollectionData col)
        {
            int earned = col.energyCards * EnergySellPrice;
            col.energyCards = 0;
            col.coins += earned;
            return earned;
        }

        /// <summary>Code-card discounts: the bigger the discount, the rarer it is (30% is the jackpot).</summary>
        public static readonly (int percent, float weight)[] DiscountOdds =
        {
            (1, 45f), (3, 28f), (7, 15f), (10, 8f), (20, 3.2f), (30, 0.8f),
        };

        public static int RollDiscount(Random rng)
        {
            float total = DiscountOdds.Sum(d => d.weight), roll = (float)rng.NextDouble() * total;
            foreach (var d in DiscountOdds)
            {
                roll -= d.weight;
                if (roll <= 0) return d.percent;
            }
            return DiscountOdds[0].percent;
        }

        public static int Discounted(int price, Coupon coupon) =>
            coupon == null ? price : (int)Math.Round(price * (100 - coupon.percent) / 100.0, MidpointRounding.AwayFromZero);

        /// <summary>Price after today's deal (if this album is on sale) and a coupon.</summary>
        public static int FinalPrice(int basePrice, bool onSale, Coupon coupon)
        {
            int p = onSale ? (int)Math.Round(basePrice * (100 - Progress.DealPercent) / 100.0, MidpointRounding.AwayFromZero) : basePrice;
            return Discounted(p, coupon);
        }

        /// <summary>Buys an offer, optionally using (and spending) one coupon. onSale = today's daily deal album.</summary>
        public static bool Buy(CollectionData col, string albumId, int offer, Coupon coupon = null, bool onSale = false)
        {
            var o = Offers[offer];
            if (coupon != null && coupon.used) coupon = null;
            int price = FinalPrice(o.price, onSale, coupon);
            if (col.coins < price) return false;
            col.coins -= price;
            col.AddPacks(albumId, o.packs, o.type);
            if (coupon != null) coupon.used = true;
            return true;
        }
    }
}

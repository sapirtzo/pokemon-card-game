// Pokémon TCG - card data model (engine side, no UnityEngine dependency).
using System;
using System.Collections.Generic;
using System.Linq;

namespace PTCG
{
    [Serializable]
    public class AttackData
    {
        public string name = "";
        public string[] cost = new string[0];
        public string damage = "";
        public string text = "";

        [NonSerialized] public int baseDamage;
        [NonSerialized] public char damageMod; // '+', 'x', '-' or '\0'
        [NonSerialized] public List<Effects.Op> ops;

        public void Prepare()
        {
            cost ??= new string[0];
            text ??= "";
            damage ??= "";
            string d = damage.Trim();
            damageMod = '\0';
            if (d.EndsWith("+")) damageMod = '+';
            else if (d.EndsWith("×") || d.EndsWith("x")) damageMod = 'x';
            else if (d.EndsWith("-") || d.EndsWith("−")) damageMod = '-';
            string digits = new string(d.Where(char.IsDigit).ToArray());
            baseDamage = digits.Length > 0 ? int.Parse(digits) : 0;
        }

        public string CostString => cost.Length == 0 ? "free" : string.Join(" ", cost.Select(Card.TypeLetter));
    }

    [Serializable]
    public class AbilityData
    {
        public string name = "";
        public string text = "";
    }

    [Serializable]
    public class CardData
    {
        public string id = "";
        public string name = "";
        public string set = "";
        public string setName = "";
        public string number = "";
        public int order;
        public string supertype = "";
        public string[] subtypes = new string[0];
        public int hp;
        public string[] types = new string[0];
        public string evolvesFrom = "";
        public AbilityData[] abilities = new AbilityData[0];
        public AttackData[] attacks = new AttackData[0];
        public string weakness = "";
        public string weaknessValue = "";
        public string resistance = "";
        public string resistanceValue = "";
        public int retreat;
        public string[] rules = new string[0];
        public string rarity = "";
        public string image = "";

        // ---- derived ----
        [NonSerialized] public List<Effects.Op> trainerOps;
        [NonSerialized] public bool trainerFullyAutomated;
        [NonSerialized] public int toolHpBonus, toolDamageBonus, toolDamageReduction, toolRetreatReduction;
        [NonSerialized] public bool toolNoRetreat;

        public void Prepare()
        {
            subtypes ??= new string[0];
            types ??= new string[0];
            abilities ??= new AbilityData[0];
            attacks ??= new AttackData[0];
            rules ??= new string[0];
            evolvesFrom ??= "";
            foreach (var a in attacks) a.Prepare();
        }

        public bool Has(string subtype) => subtypes.Contains(subtype);
        public bool IsPokemon => supertype == "Pokemon";
        public bool IsTrainer => supertype == "Trainer";
        public bool IsEnergy => supertype == "Energy";
        public bool IsBasicPokemon => IsPokemon && Has("Basic");
        public bool IsStage1 => IsPokemon && Has("Stage 1");
        public bool IsStage2 => IsPokemon && Has("Stage 2");
        public bool IsEvolution => IsPokemon && !Has("Basic");
        public bool IsEx => IsPokemon && (Has("ex") || Has("EX") || Has("GX") || Has("V"));
        public bool IsMegaEx => IsPokemon && Has("MEGA") && Has("ex");
        public bool IsTera => IsPokemon && Has("Tera");
        public bool HasRuleBox => IsEx || Has("VMAX") || Has("VSTAR") || Has("Radiant") || name.StartsWith("Radiant ");
        public bool IsItem => IsTrainer && Has("Item");
        public bool IsSupporter => IsTrainer && Has("Supporter");
        public bool IsStadium => IsTrainer && Has("Stadium");
        public bool IsTool => IsTrainer && Has("Pokémon Tool");
        public bool IsBasicEnergy => IsEnergy && Has("Basic");
        public bool IsSpecialEnergy => IsEnergy && !Has("Basic");
        public bool IsAceSpec => Has("ACE SPEC");
        public bool IsFossilLike => IsItem && rules.Any(r => r.Contains("as if it were a") && r.Contains("HP Basic"));

        /// <summary>Prize cards the opponent takes when this Pokémon is Knocked Out.</summary>
        public int PrizeValue => IsMegaEx || Has("VMAX") || Has("TAG TEAM") ? 3 : IsEx || Has("VSTAR") ? 2 : 1;

        public string MainType => types.Length > 0 ? types[0] : "Colorless";
        public string StageLabel => IsBasicPokemon ? "Basic" : IsStage1 ? "Stage 1" : IsStage2 ? "Stage 2" : "";

        /// <summary>Energy types this card provides when attached (one Energy).</summary>
        public string ProvidedEnergy
        {
            get
            {
                if (!IsEnergy) return "Colorless";
                if (IsBasicEnergy) return types.Length > 0 ? types[0] : TypeFromName(name);
                // Special Energy: typed ones ("Nitro Fire Energy") provide their type, others Colorless.
                return TypeFromName(name);
            }
        }

        public bool ProvidesAnyType => IsSpecialEnergy && (name == "Prism Energy" || name == "Legacy Energy");

        public static string TypeFromName(string n)
        {
            foreach (var t in Card.AllTypes)
                if (n.Contains(t)) return t;
            return "Colorless";
        }

        public string AllText()
        {
            var parts = new List<string>();
            foreach (var a in abilities) parts.Add($"[Ability] {a.name}: {a.text}");
            foreach (var a in attacks) parts.Add($"{a.name} ({a.CostString}) {a.damage}  {a.text}");
            foreach (var r in rules) parts.Add(r);
            return string.Join("\n", parts);
        }

        public override string ToString() => name;
    }

    /// <summary>A physical card in a game.</summary>
    public class Card
    {
        static int nextUid = 1;
        public readonly int uid;
        public readonly CardData data;
        public int owner;

        public Card(CardData d, int owner)
        {
            uid = nextUid++;
            data = d;
            this.owner = owner;
        }

        public string Name => data.name;
        public override string ToString() => data.name;

        public static readonly string[] AllTypes =
            { "Grass", "Fire", "Water", "Lightning", "Psychic", "Fighting", "Darkness", "Metal", "Dragon", "Fairy", "Colorless" };

        public static string TypeLetter(string t) => t switch
        {
            "Grass" => "G", "Fire" => "R", "Water" => "W", "Lightning" => "L", "Psychic" => "P",
            "Fighting" => "F", "Darkness" => "D", "Metal" => "M", "Dragon" => "N", "Fairy" => "Y",
            _ => "C"
        };
    }

    /// <summary>All cards known to the game (filtered to the ones that have images, plus basic Energy).</summary>
    public class CardDatabase
    {
        public readonly List<CardData> all;
        public readonly Dictionary<string, CardData> byId;
        public readonly ILookup<string, CardData> byName;
        readonly Dictionary<string, string> stage1From = new Dictionary<string, string>();

        public CardDatabase(IEnumerable<CardData> cards)
        {
            all = cards.ToList();
            foreach (var c in all) c.Prepare();
            byId = new Dictionary<string, CardData>();
            foreach (var c in all) byId[c.id] = c;
            byName = all.ToLookup(c => c.name);
            foreach (var c in all)
                if (c.IsStage1 && !string.IsNullOrEmpty(c.evolvesFrom) && !stage1From.ContainsKey(c.name))
                    stage1From[c.name] = c.evolvesFrom;
            Effects.Compile(this);
        }

        public CardData Get(string id) => byId.TryGetValue(id, out var c) ? c : null;

        /// <summary>For Rare Candy: the Basic a Stage 2 ultimately evolves from.</summary>
        public string BasicOfStage2(CardData stage2)
        {
            if (stage2 == null || !stage2.IsStage2) return null;
            return stage1From.TryGetValue(stage2.evolvesFrom, out var b) ? b : null;
        }

        public CardData BasicEnergy(string type) =>
            all.FirstOrDefault(c => c.IsBasicEnergy && c.types.Contains(type));
    }
}

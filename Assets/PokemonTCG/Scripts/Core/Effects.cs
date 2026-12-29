// Pokémon TCG - card text → automated effects.
// Card text is split into sentences and matched against the common phrasings used in the
// Scarlet & Violet / Mega Evolution era. Anything not recognised is shown to the players
// in the game log as "not automated" so they can apply it themselves.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PTCG
{
    public static class Effects
    {
        public enum K
        {
            Ignore, Manual,
            // coins & damage
            FlipCoins, FlipUntilTails, Nothing, MoreDamage, DamagePerHeads, MorePerHeads, MorePer, DamagePer,
            IgnoreWR, IgnoreResistance, IgnoreEffects, DiscardOppTools,
            DamageOneOpp, DamageEachOpp, DamageOppBenchMain, BenchDamageOpp, BenchDamageOwn, SelfDamage, PlaceCounters, PlaceCountersSpread,
            // conditions & lingering effects
            Status, SelfStatus, CantAttackNext, CantUseAttackNext, DefenderCantRetreat, DefenderCantAttack,
            ReduceDamageNext, PreventAllNext, DefenderAttacksLess, ItemLockOpp,
            // healing
            HealSelf, HealSelfAll, HealEachOwn, HealOneOwn,
            // energy
            DiscardEnergySelf, DiscardEnergyOppActive, MoveEnergyToBench, AttachFromDiscard,
            // cards
            Draw, DrawUntil, DiscardHandDraw, ShuffleHandIntoDeck, IonoShuffle, EachShuffleDraw, OppShuffleDraw,
            Search, FromDiscardToHand, ShuffleFromDiscardToDeck, MillOpp, MillSelf, DiscardRandomOppHand,
            // switching
            SwitchSelf, Gust, SwitchOutOpp, SwitchOwnActive,
            // trainer requirements / misc
            SelfRecover, OppDiscardsFromHand, CostDiscardFromHand, ReqKoLastTurn, ReqOppPrizesAtMost, ReqMorePrizes, RareCandy, TurnEnds, BonusVsEx, DiscardStadium,
        }

        // "Always" must stay first: an effect created without a condition gets the first value, and it must apply.
        public enum Cond { Always, IfHeads, IfTails, IfAllHeads, IfOppEx, IfOppDamaged, IfSelfDamaged, IfOppStatus, IfOppAnyStatus, IfOppBasic, IfOppEvolution, IfStadium }

        public class Op
        {
            public K k;
            public Cond cond;
            public string condArg;
            public int n, m;
            public string s;
            public bool optional, upTo, pre;
            public Func<CardData, bool> filter;
            public string dest = "";
            public string raw = "";
            public override string ToString() => $"{k}({n}{(s != null ? "," + s : "")}){(cond != Cond.Always ? " " + cond : "")}";
        }

        const string PKMN = "Pok[ée]mon";
        // Regex objects are cached: the static Regex helpers only cache a handful of patterns,
        // and this parser uses ~100 of them for ~4,500 cards.
        static readonly Dictionary<string, Regex> regexCache = new Dictionary<string, Regex>();
        static Regex R(string pattern)
        {
            if (!regexCache.TryGetValue(pattern, out var r))
                regexCache[pattern] = r = new Regex(pattern, RegexOptions.CultureInvariant);
            return r;
        }
        static Match M(string s, string pattern) => R(pattern).Match(s);
        static bool IM(string s, string pattern) => R(pattern).IsMatch(s);
        static readonly string[] Types = { "Grass", "Fire", "Water", "Lightning", "Psychic", "Fighting", "Darkness", "Metal", "Dragon", "Fairy", "Colorless" };
        static readonly string[] Conditions = { "Asleep", "Burned", "Confused", "Paralyzed", "Poisoned" };

        // ------------------------------------------------------------------ compile

        public static void Compile(CardDatabase db)
        {
            foreach (var c in db.all)
            {
                foreach (var a in c.attacks) a.ops = ParseText(a.text, true);
                if (c.IsTrainer)
                {
                    var text = string.Join(" ", c.rules.Where(r => !IsBoilerplate(r)));
                    c.trainerOps = c.name == "Rare Candy" ? new List<Op> { new Op { k = K.RareCandy, raw = text } } : ParseText(text, false);
                    if (c.IsTool) ParseTool(c);
                    if (c.IsStadium) c.trainerOps = new List<Op> { new Op { k = K.Manual, raw = text } };
                    c.trainerFullyAutomated = c.trainerOps.All(o => o.k != K.Manual) && !c.IsFossilLike;
                    if (c.IsTool) c.trainerFullyAutomated = c.toolHpBonus + c.toolDamageBonus + c.toolDamageReduction + c.toolRetreatReduction > 0 || c.toolNoRetreat;
                }
            }
        }

        static bool IsBoilerplate(string r) =>
            r.StartsWith("You may play only 1") || r.StartsWith("You may play any number") || r.StartsWith("You may attach any number") ||
            r.StartsWith("ACE SPEC") || r.StartsWith("You can't have more than 1 ACE SPEC") || r.StartsWith("Attach a Pokémon Tool to 1 of your") ||
            r.StartsWith("Pokémon Tools can be attached") || r.StartsWith("This card stays in play");

        static void ParseTool(CardData c)
        {
            var t = string.Join(" ", c.rules);
            var m = M(t, $@"The {PKMN} this card is attached to gets \+(\d+) HP");
            if (m.Success) c.toolHpBonus = int.Parse(m.Groups[1].Value);
            m = M(t, @"attacks of the Pok[ée]mon this card is attached to do (\d+) more damage to your opponent's Active Pok[ée]mon");
            if (!m.Success) m = M(t, @"attacks used by the Pok[ée]mon this card is attached to do (\d+) more damage to your opponent's Active Pok[ée]mon");
            if (m.Success && !t.Contains("If ")) c.toolDamageBonus = int.Parse(m.Groups[1].Value);
            m = M(t, $@"The {PKMN} this card is attached to takes (\d+) less damage from attacks");
            if (m.Success && !t.Contains("If ")) c.toolDamageReduction = int.Parse(m.Groups[1].Value);
            if (IM(t, $@"The {PKMN} this card is attached to has no Retreat Cost")) c.toolNoRetreat = true;
            m = M(t, $@"The Retreat Cost of the {PKMN} this card is attached to is (?:\[C\]|Colorless)\s*(?:\[C\]|Colorless)?\s*less");
            if (m.Success) c.toolRetreatReduction = Regex.Matches(m.Value, @"\[C\]|Colorless").Count;
        }

        static IEnumerable<string> Sentences(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) yield break;
            // split on ". " but keep parentheses together
            var parts = Regex.Split(text.Trim(), @"(?<=[.!)])\s+(?=[A-Z(])");
            foreach (var p in parts)
            {
                var s = p.Trim();
                if (s.Length > 0) yield return s;
            }
        }

        public static List<Op> ParseText(string text, bool isAttack)
        {
            var ops = new List<Op>();
            bool lastWasIono = false;
            foreach (var sentence in Sentences(text))
            {
                if (lastWasIono && sentence.Contains("remaining Prize cards")) { lastWasIono = false; continue; }
                var op = ParseSentence(sentence, isAttack, ops);
                op.raw = sentence;
                lastWasIono = op.k == K.IonoShuffle;
                if (op.k != K.Ignore) ops.Add(op);
            }
            // per-discarded damage needs the discard to happen first
            if (ops.Any(o => o.k == K.DamagePer && o.s == "discarded" || o.k == K.MorePer && o.s == "discarded"))
                foreach (var o in ops.Where(o => o.k == K.DiscardEnergySelf || o.k == K.MillSelf)) o.pre = true;
            return ops;
        }

        static Op Make(K k, int n = 0, string s = null, bool pre = false) => new Op { k = k, n = n, s = s, pre = pre };

        static int Num(string s) => s == null || s == "" || s == "a" || s == "an" || s == "1" ? 1 : int.TryParse(s, out var v) ? v : 1;

        static Op ParseSentence(string sentenceIn, bool isAttack, List<Op> prev)
        {
            string s = sentenceIn.Trim();
            if (s.StartsWith("(")) return Make(K.Ignore);
            if (IM(s, @"^Then, shuffle your deck\.$|^Shuffle your deck afterward\.$|^Your opponent reveals their hand\.$|^Then, that player shuffles their deck\.$"))
                return Make(K.Ignore);
            Match m;

            // ---- coin flips
            if ((m = M(s, @"^Flip (a|\d+) coins?\.$")).Success) return Make(K.FlipCoins, Num(m.Groups[1].Value), pre: true);
            if (IM(s, @"^Flip a coin until you get tails\.$")) return Make(K.FlipUntilTails, pre: true);

            // ---- conditional prefixes
            var cond = Cond.Always;
            string condArg = null;
            var prefixes = new (string re, Cond c)[]
            {
                (@"^If heads, ", Cond.IfHeads),
                (@"^If tails, ", Cond.IfTails),
                (@"^If both of them are heads, ", Cond.IfAllHeads),
                (@"^If all of them are heads, ", Cond.IfAllHeads),
                (@"^If your opponent's Active Pok[ée]mon is a Pok[ée]mon ex( or Pok[ée]mon V)?, ", Cond.IfOppEx),
                (@"^If your opponent's Active Pok[ée]mon (already )?has any damage counters on it, ", Cond.IfOppDamaged),
                (@"^If this Pok[ée]mon has any damage counters on it, ", Cond.IfSelfDamaged),
                (@"^If your opponent's Active Pok[ée]mon is affected by a Special Condition, ", Cond.IfOppAnyStatus),
                (@"^If your opponent's Active Pok[ée]mon is an Evolution Pok[ée]mon, ", Cond.IfOppEvolution),
                (@"^If your opponent's Active Pok[ée]mon is a Basic Pok[ée]mon, ", Cond.IfOppBasic),
                (@"^If a Stadium is in play, ", Cond.IfStadium),
            };
            foreach (var (re, c) in prefixes)
            {
                var pm = M(s, re);
                if (pm.Success) { cond = c; s = Cap(s.Substring(pm.Length)); break; }
            }
            if (cond == Cond.Always && (m = M(s, @"^If your opponent's Active Pok[ée]mon is (Asleep|Burned|Confused|Paralyzed|Poisoned), ")).Success)
            {
                cond = Cond.IfOppStatus; condArg = m.Groups[1].Value; s = Cap(s.Substring(m.Length));
            }

            var op = ParseCore(s, isAttack);
            op.cond = cond;
            op.condArg = condArg;
            if (cond != Cond.Always && op.k == K.Manual) op.cond = Cond.Always;
            return op;
        }

        static string Cap(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1);

        static Op ParseCore(string s, bool isAttack)
        {
            Match m;
            // ---- damage modifiers
            if (IM(s, @"^This attack does nothing\.$")) return Make(K.Nothing, pre: true);
            if ((m = M(s, @"^This attack does (\d+) more damage\.$")).Success) return Make(K.MoreDamage, int.Parse(m.Groups[1].Value), pre: true);
            if ((m = M(s, @"^This attack does (\d+) damage for each heads\.$")).Success) return Make(K.DamagePerHeads, int.Parse(m.Groups[1].Value), pre: true);
            if ((m = M(s, @"^This attack does (\d+) more damage for each heads\.$")).Success) return Make(K.MorePerHeads, int.Parse(m.Groups[1].Value), pre: true);
            if ((m = M(s, @"^This attack does (\d+) (more )?damage for each (.+?)\.$")).Success)
            {
                var per = PerKind(m.Groups[3].Value, out var perType);
                if (per != null)
                    return new Op { k = m.Groups[2].Success ? K.MorePer : K.DamagePer, n = int.Parse(m.Groups[1].Value), s = per, condArg = perType, pre = true };
            }
            if ((m = M(s, $@"^This attack does (\d+) damage to (1|\d+) of your opponent's {PKMN}\.$")).Success)
                return Make(K.DamageOneOpp, int.Parse(m.Groups[1].Value), m.Groups[2].Value);
            if ((m = M(s, $@"^This attack does (\d+) damage to each of your opponent's {PKMN}\.$")).Success)
                return Make(K.DamageEachOpp, int.Parse(m.Groups[1].Value));
            if ((m = M(s, $@"^This attack does (\d+) damage to (1|\d+) of your opponent's Benched {PKMN}\.$")).Success)
                return new Op { k = K.DamageOppBenchMain, n = int.Parse(m.Groups[1].Value), m = Num(m.Groups[2].Value) };
            if ((m = M(s, $@"^This attack also does (\d+) damage to (1|\d+|each) of your opponent's Benched {PKMN}\.$")).Success)
                return new Op { k = K.BenchDamageOpp, n = int.Parse(m.Groups[1].Value), m = m.Groups[2].Value == "each" ? 99 : Num(m.Groups[2].Value) };
            if ((m = M(s, $@"^This attack (?:also )?does (\d+) damage to (1|\d+|each) of your Benched {PKMN}\.$")).Success)
                return new Op { k = K.BenchDamageOwn, n = int.Parse(m.Groups[1].Value), m = m.Groups[2].Value == "each" ? 99 : Num(m.Groups[2].Value) };
            if ((m = M(s, $@"^This {PKMN} also does (\d+) damage to itself\.$")).Success) return Make(K.SelfDamage, int.Parse(m.Groups[1].Value));
            if (IM(s, @"^This attack's damage isn't affected by Weakness or Resistance, or by any effects on your opponent's Active Pok[ée]mon\.$"))
                return new Op { k = K.IgnoreWR, n = 1, pre = true };
            if (IM(s, @"^This attack's damage isn't affected by Weakness or Resistance\.$")) return Make(K.IgnoreWR, pre: true);
            if (IM(s, @"^This attack's damage isn't affected by Resistance\.$")) return Make(K.IgnoreResistance, pre: true);
            if (IM(s, @"^This attack's damage isn't affected by any effects on your opponent's Active Pok[ée]mon\.$")) return Make(K.IgnoreEffects, pre: true);
            if (IM(s, @"^Before doing damage, discard all Pok[ée]mon Tools from your opponent's Active Pok[ée]mon\.$")) return Make(K.DiscardOppTools, pre: true);
            if ((m = M(s, $@"^Put (\d+) damage counters? on (1|\d+) of your opponent's (Benched )?{PKMN}\.$")).Success)
                return new Op { k = K.PlaceCounters, n = int.Parse(m.Groups[1].Value), m = Num(m.Groups[2].Value), s = m.Groups[3].Success ? "bench" : "any" };
            if ((m = M(s, $@"^Put (\d+) damage counters? on your opponent's (Benched )?{PKMN} in any way you like\.$")).Success)
                return new Op { k = K.PlaceCountersSpread, n = int.Parse(m.Groups[1].Value), s = m.Groups[2].Success ? "bench" : "any" };

            // ---- special conditions & lingering effects
            if ((m = M(s, $@"^Your opponent's Active {PKMN} is now (.+)\.$")).Success)
            {
                var conds = ParseConditions(m.Groups[1].Value);
                if (conds != null) return new Op { k = K.Status, s = string.Join(",", conds) };
            }
            if ((m = M(s, $@"^This {PKMN} is now (.+)\.$")).Success)
            {
                var conds = ParseConditions(m.Groups[1].Value);
                if (conds != null) return new Op { k = K.SelfStatus, s = string.Join(",", conds) };
            }
            if (IM(s, $@"^During your next turn, this {PKMN} can't (attack|use attacks)\.$")) return Make(K.CantAttackNext);
            if ((m = M(s, $@"^During your next turn, this {PKMN} can't use (.+)\.$")).Success) return Make(K.CantUseAttackNext, 0, m.Groups[1].Value);
            if (IM(s, $@"^During your opponent's next turn, the Defending {PKMN} can't retreat\.$")) return Make(K.DefenderCantRetreat);
            if (IM(s, $@"^During your opponent's next turn, the Defending {PKMN} can't (attack|use attacks)\.$")) return Make(K.DefenderCantAttack);
            if (IM(s, $@"^During your opponent's next turn, the Defending {PKMN} can't attack or retreat\.$")) return new Op { k = K.DefenderCantAttack, n = 1 };
            if ((m = M(s, $@"^During your opponent's next turn, this {PKMN} takes (\d+) less damage from attacks")).Success)
                return Make(K.ReduceDamageNext, int.Parse(m.Groups[1].Value));
            if (IM(s, $@"^During your opponent's next turn, prevent all damage from (and effects of )?attacks done to this {PKMN}\.$") ||
                IM(s, $@"^During your opponent's next turn, prevent all damage done to this {PKMN} by attacks\.$"))
                return Make(K.PreventAllNext);
            if ((m = M(s, $@"^During your opponent's next turn, attacks used by the Defending {PKMN} do (\d+) less damage")).Success)
                return Make(K.DefenderAttacksLess, int.Parse(m.Groups[1].Value));
            if (IM(s, @"^During your opponent's next turn, they can't play any Item cards from their hand\.$")) return Make(K.ItemLockOpp);
            if ((m = M(s, @"^During this turn, attacks used by your Pok[ée]mon do (\d+) more damage to your opponent's Active Pok[ée]mon ex")).Success)
                return Make(K.BonusVsEx, int.Parse(m.Groups[1].Value));

            // ---- healing
            if ((m = M(s, $@"^Heal (\d+) damage from this {PKMN}\.$")).Success) return Make(K.HealSelf, int.Parse(m.Groups[1].Value));
            if (IM(s, $@"^Heal all damage from this {PKMN}\.$")) return Make(K.HealSelfAll);
            if (IM(s, $@"^This {PKMN} recovers from all Special Conditions\.$")) return Make(K.SelfRecover);
            if ((m = M(s, @"^Your opponent discards (a card|\d+ cards) from their hand\.$")).Success)
                return Make(K.OppDiscardsFromHand, m.Groups[1].Value == "a card" ? 1 : int.Parse(m.Groups[1].Value.Split(' ')[0]));
            if ((m = M(s, $@"^Heal (\d+) damage from each of your (Benched )?{PKMN}\.$")).Success)
                return new Op { k = K.HealEachOwn, n = int.Parse(m.Groups[1].Value), s = m.Groups[2].Success ? "bench" : "all" };
            if ((m = M(s, $@"^Heal (\d+) damage from (1|\d+) of your (Benched )?{PKMN}\.$")).Success)
                return new Op { k = K.HealOneOwn, n = int.Parse(m.Groups[1].Value), s = m.Groups[3].Success ? "bench" : "all" };

            // ---- energy
            if ((m = M(s, $@"^Discard (?:(?<all>all)|(?<upto>up to )?(?<n>\d+)|an?) (?:(?<t>[A-Z][a-z]+) )?Energy(?: cards?)? from this {PKMN}\.$")).Success)
                return new Op
                {
                    k = K.DiscardEnergySelf, n = m.Groups["all"].Success ? 99 : Num(m.Groups["n"].Value),
                    s = m.Groups["t"].Success ? m.Groups["t"].Value : null, upTo = m.Groups["upto"].Success
                };
            if ((m = M(s, $@"^Discard (an?|\d+) Energy from your opponent's Active {PKMN}\.$")).Success)
                return Make(K.DiscardEnergyOppActive, Num(m.Groups[1].Value));
            if ((m = M(s, $@"^Move (an?|\d+) (?:Basic )?(?:([A-Z][a-z]+) )?Energy from this {PKMN} to (1|\d+) of your Benched {PKMN}\.$")).Success)
                return new Op { k = K.MoveEnergyToBench, n = Num(m.Groups[1].Value), s = m.Groups[2].Success ? m.Groups[2].Value : null };

            // ---- drawing & hands
            if ((m = M(s, @"^Draw (a card|\d+ cards)\.$")).Success) return Make(K.Draw, m.Groups[1].Value == "a card" ? 1 : int.Parse(m.Groups[1].Value.Split(' ')[0]));
            if ((m = M(s, @"^Then, draw (a card|\d+ cards)\.$")).Success) return Make(K.Draw, m.Groups[1].Value == "a card" ? 1 : int.Parse(m.Groups[1].Value.Split(' ')[0]));
            if ((m = M(s, @"^(You may )?[Dd]raw cards until you have (\d+) cards in your hand\.$")).Success)
                return new Op { k = K.DrawUntil, n = int.Parse(m.Groups[2].Value), optional = m.Groups[1].Success };
            if ((m = M(s, @"^Discard your hand and draw (\d+) cards\.$")).Success) return Make(K.DiscardHandDraw, int.Parse(m.Groups[1].Value));
            if (IM(s, @"^Shuffle your hand into your deck\.$")) return Make(K.ShuffleHandIntoDeck);
            if (IM(s, @"^Each player shuffles their hand and puts it on the bottom of their deck\.$")) return Make(K.IonoShuffle);
            if ((m = M(s, @"^Each player shuffles their hand into their deck and draws (\d+) cards\.$")).Success) return Make(K.EachShuffleDraw, int.Parse(m.Groups[1].Value));
            if ((m = M(s, @"^Your opponent shuffles their hand into their deck and draws (\d+) cards\.$")).Success) return Make(K.OppShuffleDraw, int.Parse(m.Groups[1].Value));
            if ((m = M(s, @"^Discard the top (card|\d+ cards) of your opponent's deck\.$")).Success)
                return Make(K.MillOpp, m.Groups[1].Value == "card" ? 1 : int.Parse(m.Groups[1].Value.Split(' ')[0]));
            if ((m = M(s, @"^Discard the top (card|\d+ cards) of your deck\.$")).Success)
                return Make(K.MillSelf, m.Groups[1].Value == "card" ? 1 : int.Parse(m.Groups[1].Value.Split(' ')[0]));
            if ((m = M(s, @"^Discard (a|\d+) random cards? from your opponent's hand\.$")).Success) return Make(K.DiscardRandomOppHand, Num(m.Groups[1].Value));

            // ---- search the deck
            if (s.StartsWith("You may search your deck")) s = "S" + s.Substring("You may s".Length);
            if ((m = M(s, @"^Search your deck for (?:up to (?<n>\d+)|(?<a>an?)|(?<n2>\d+)) (?<what>.+?)(?:, reveal (?:it|them),)? and (?<dest>put (?:it|them) into your hand|put (?:it|them) onto your Bench|attach (?:it|them) to (?<to>.+?))\.$")).Success)
            {
                var f = ParseFilter(m.Groups["what"].Value);
                var dest = m.Groups["dest"].Value.Contains("hand") ? "hand" : m.Groups["dest"].Value.Contains("Bench") ? "bench" : AttachDest(m.Groups["to"].Value);
                if (f != null && dest != null)
                    return new Op
                    {
                        k = K.Search, n = m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value) : m.Groups["n2"].Success ? int.Parse(m.Groups["n2"].Value) : 1,
                        upTo = m.Groups["n"].Success, filter = f, dest = dest, s = m.Groups["what"].Value
                    };
            }
            // ---- discard pile
            if ((m = M(s, @"^Put (?:up to (?<n>\d+)|(?<a>an?)|(?<n2>\d+)) (?:in any combination of )?(?<what>.+?) from your discard pile into your hand\.$")).Success)
            {
                var f = ParseFilter(m.Groups["what"].Value);
                if (f != null)
                    return new Op { k = K.FromDiscardToHand, n = m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value) : m.Groups["n2"].Success ? int.Parse(m.Groups["n2"].Value) : 1, upTo = true, filter = f, s = m.Groups["what"].Value };
            }
            if ((m = M(s, @"^Shuffle (?:up to (?<n>\d+)|(?<a>an?)|(?<n2>\d+)) (?:in any combination of )?(?<what>.+?) from your discard pile into your deck\.$")).Success)
            {
                var f = ParseFilter(m.Groups["what"].Value);
                if (f != null)
                    return new Op { k = K.ShuffleFromDiscardToDeck, n = m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value) : m.Groups["n2"].Success ? int.Parse(m.Groups["n2"].Value) : 1, upTo = true, filter = f, s = m.Groups["what"].Value };
            }
            if ((m = M(s, @"^Attach (?:up to (?<n>\d+)|(?<a>an?)|(?<n2>\d+)) (?<what>.+?) from your discard pile to (?<to>.+?)\.$")).Success)
            {
                var f = ParseFilter(m.Groups["what"].Value);
                var dest = AttachDest(m.Groups["to"].Value);
                if (f != null && dest != null)
                    return new Op { k = K.AttachFromDiscard, n = m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value) : m.Groups["n2"].Success ? int.Parse(m.Groups["n2"].Value) : 1, upTo = m.Groups["n"].Success, filter = f, dest = dest };
            }

            // ---- switching
            if ((m = M(s, $@"^(You may )?[Ss]witch this {PKMN} with (1|\d+) of your Benched {PKMN}\.$")).Success)
                return new Op { k = K.SwitchSelf, optional = m.Groups[1].Success };
            if (IM(s, $@"^Switch in (1|\d+) of your opponent's Benched {PKMN} to the Active Spot\.$")) return Make(K.Gust, pre: isAttack);
            if (IM(s, $@"^Switch out your opponent's Active {PKMN} to the Bench\.$")) return Make(K.SwitchOutOpp);
            if (IM(s, $@"^Switch your Active {PKMN} with (1|\d+) of your Benched {PKMN}\.$")) return Make(K.SwitchOwnActive);

            // ---- trainer requirements
            if ((m = M(s, @"^You can use this card only if you discard (another card|\d+ other cards) from your hand\.$")).Success)
                return Make(K.CostDiscardFromHand, m.Groups[1].Value == "another card" ? 1 : int.Parse(m.Groups[1].Value.Split(' ')[0]));
            if (IM(s, $@"^You can use this card only if any of your {PKMN} were Knocked Out during your opponent's last turn\.$")) return Make(K.ReqKoLastTurn);
            if ((m = M(s, @"^You can use this card only if your opponent has (\d+) or fewer Prize cards remaining\.$")).Success)
                return Make(K.ReqOppPrizesAtMost, int.Parse(m.Groups[1].Value));
            if (IM(s, @"^You can use this card only if you have more Prize cards remaining than your opponent\.$")) return Make(K.ReqMorePrizes);
            if (IM(s, @"^Your turn ends\.$")) return Make(K.TurnEnds);
            if ((m = M(s, @"^(You may )?[Dd]iscard a Stadium in play\.$")).Success) return new Op { k = K.DiscardStadium, optional = m.Groups[1].Success };

            return Make(K.Manual);
        }

        static List<string> ParseConditions(string text)
        {
            var words = Regex.Split(text, @",\s*(?:and\s+)?|\s+and\s+").Select(w => w.Trim()).Where(w => w != "").ToList();
            if (words.Count == 0 || words.Any(w => !Conditions.Contains(w))) return null;
            return words;
        }

        static string PerKind(string t, out string type)
        {
            type = null;
            Match m;
            if (IM(t, $@"^Energy attached to this {PKMN}$")) return "selfEnergy";
            if ((m = M(t, $@"^([A-Z][a-z]+) Energy attached to this {PKMN}$")).Success) { type = m.Groups[1].Value; return "selfEnergy"; }
            if (IM(t, $@"^Energy attached to your opponent's Active {PKMN}$")) return "oppEnergy";
            if (IM(t, $@"^Energy attached to all of your {PKMN}$")) return "allOwnEnergy";
            if (IM(t, $@"^Energy attached to all of your opponent's {PKMN}$")) return "allOppEnergy";
            if (IM(t, $@"^Energy attached to both Active {PKMN}$")) return "bothActiveEnergy";
            if ((m = M(t, $@"^([A-Z][a-z]+) Energy attached to all of your {PKMN}$")).Success) { type = m.Groups[1].Value; return "allOwnEnergy"; }
            if (IM(t, $@"^damage counter on this {PKMN}$")) return "selfCounters";
            if (IM(t, $@"^damage counter on your opponent's Active {PKMN}$")) return "oppCounters";
            if (IM(t, $@"^of your Benched {PKMN}$")) return "ownBench";
            if (IM(t, $@"^of your opponent's Benched {PKMN}$")) return "oppBench";
            if (IM(t, $@"^Benched {PKMN} \(both yours and your opponent's\)$")) return "allBench";
            if (IM(t, @"^Prize card your opponent has taken$")) return "oppPrizesTaken";
            if (IM(t, @"^Prize card you have taken$")) return "myPrizesTaken";
            if (IM(t, @"^card you discarded in this way$|^Energy card you discarded in this way$|^Energy you discarded in this way$")) return "discarded";
            if (IM(t, @"^card in your opponent's hand$")) return "oppHand";
            if (IM(t, @"^card in your hand$")) return "myHand";
            if (IM(t, $@"^of your {PKMN} in play$")) return "ownInPlay";
            return null;
        }

        static string AttachDest(string to)
        {
            to = to.Trim();
            if (IM(to, $@"^this {PKMN}$")) return "self";
            if (IM(to, $@"^your {PKMN} in any way you like$")) return "any";
            if (IM(to, $@"^1 of your {PKMN}$")) return "one";
            if (IM(to, $@"^your Benched {PKMN} in any way you like$")) return "benchAny";
            if (IM(to, $@"^1 of your Benched {PKMN}$")) return "benchOne";
            return null;
        }

        /// <summary>Turns phrases like "Basic Fire Energy cards" or "Evolution Pokémon" into a card filter.</summary>
        public static Func<CardData, bool> ParseFilter(string what)
        {
            what = what.Trim();
            // combinations: "Pokémon and Basic Energy cards", "a Pokémon or a Basic Energy card"
            var parts = Regex.Split(what, @"\s+(?:and/or|or an?|or|and)\s+");
            if (parts.Length > 1)
            {
                var fs = parts.Select(p => ParseFilter(Regex.Replace(p, @"^an?\s+", ""))).ToList();
                if (fs.Any(f => f == null)) return null;
                return d => fs.Any(f => f(d));
            }
            what = Regex.Replace(what, @"\s+cards?$", "");
            if (what == "cards") what = "card";
            Match m;
            if (what == "card" || what == "") return d => true;
            if (IM(what, $@"^Basic {PKMN}$")) return d => d.IsBasicPokemon;
            if ((m = M(what, $@"^Basic {PKMN} with (\d+) HP or less$")).Success) { int hp = int.Parse(m.Groups[1].Value); return d => d.IsBasicPokemon && d.hp <= hp; }
            if (IM(what, $@"^{PKMN}$")) return d => d.IsPokemon;
            if (IM(what, $@"^Evolution {PKMN}$")) return d => d.IsEvolution;
            if (IM(what, $@"^Stage 1 {PKMN}$")) return d => d.IsStage1;
            if (IM(what, $@"^Stage 2 {PKMN}$")) return d => d.IsStage2;
            if (IM(what, $@"^{PKMN} ex$")) return d => d.IsEx;
            if (IM(what, $@"^{PKMN} that doesn't have a Rule Box$")) return d => d.IsPokemon && !d.HasRuleBox;
            if (IM(what, $@"^Basic {PKMN} that doesn't have a Rule Box$")) return d => d.IsBasicPokemon && !d.HasRuleBox;
            if ((m = M(what, $@"^Basic ([A-Z][a-z]+) {PKMN}$")).Success && Types.Contains(m.Groups[1].Value)) { var t = m.Groups[1].Value; return d => d.IsBasicPokemon && d.types.Contains(t); }
            if ((m = M(what, $@"^([A-Z][a-z]+) {PKMN}$")).Success && Types.Contains(m.Groups[1].Value)) { var t = m.Groups[1].Value; return d => d.IsPokemon && d.types.Contains(t); }
            if (IM(what, @"^Basic Energy$")) return d => d.IsBasicEnergy;
            if ((m = M(what, @"^Basic ([A-Z][a-z]+) Energy$")).Success && Types.Contains(m.Groups[1].Value)) { var t = m.Groups[1].Value; return d => d.IsBasicEnergy && d.types.Contains(t); }
            if (IM(what, @"^Energy$")) return d => d.IsEnergy;
            if ((m = M(what, @"^([A-Z][a-z]+) Energy$")).Success && Types.Contains(m.Groups[1].Value)) { var t = m.Groups[1].Value; return d => d.IsEnergy && d.ProvidedEnergy == t; }
            if (IM(what, @"^Supporter$")) return d => d.IsSupporter;
            if (IM(what, @"^Item$")) return d => d.IsItem;
            if (IM(what, @"^Trainer$")) return d => d.IsTrainer;
            if (IM(what, @"^Stadium$")) return d => d.IsStadium;
            if (IM(what, $@"^{PKMN} Tool$")) return d => d.IsTool;
            return null;
        }

        // ------------------------------------------------------------------ run

        class Ctx
        {
            public Game g;
            public Player p, opp;
            public Slot self;
            public AttackData atk;
            public Card trainer;
            public bool? lastHeads;
            public bool allHeads;
            public int heads;
            public int damage;
            public bool nothing, ignoreWR, ignoreRes, ignoreEffects, skipMain;
            public int discarded;
            public Slot defender => opp.active;
        }

        static bool CondOk(Op o, Ctx c)
        {
            var def = c.defender;
            switch (o.cond)
            {
                case Cond.Always: return true;
                case Cond.IfHeads: return c.lastHeads == true;
                case Cond.IfTails: return c.lastHeads == false;
                case Cond.IfAllHeads: return c.allHeads;
                case Cond.IfOppEx: return def != null && def.Data.IsEx;
                case Cond.IfOppDamaged: return def != null && def.damage > 0;
                case Cond.IfSelfDamaged: return c.self != null && c.self.damage > 0;
                case Cond.IfOppAnyStatus: return def != null && def.HasCondition;
                case Cond.IfOppBasic: return def != null && def.Data.IsBasicPokemon;
                case Cond.IfStadium: return c.g.stadium != null;
                case Cond.IfOppEvolution: return def != null && def.Data.IsEvolution;
                case Cond.IfOppStatus:
                    return def != null && o.condArg switch
                    {
                        "Asleep" => def.asleep, "Burned" => def.burned, "Confused" => def.confused,
                        "Paralyzed" => def.paralyzed, "Poisoned" => def.poisoned, _ => false
                    };
            }
            return true;
        }

        public static async Task RunAttack(Game g, Player p, Slot self, AttackData atk)
        {
            var ops = atk.ops ?? new List<Op>();
            var c = new Ctx { g = g, p = p, opp = g.Opp(p), self = self, atk = atk };
            bool hasPerBase = ops.Any(o => o.k == K.DamagePerHeads || o.k == K.DamagePer);
            c.damage = atk.damageMod == 'x' && hasPerBase ? 0 : atk.baseDamage;
            if (atk.damageMod == '-' && !ops.Any(o => o.k != K.Manual && o.k != K.Ignore)) c.damage = atk.baseDamage;
            c.skipMain = ops.Any(o => o.k == K.DamageOneOpp || o.k == K.DamageEachOpp || o.k == K.DamageOppBenchMain) && atk.baseDamage == 0;

            foreach (var o in ops.Where(o => o.pre))
            {
                if (!CondOk(o, c)) continue;
                await Exec(o, c);
                if (c.nothing) { g.Log("The attack does nothing."); return; }
                if (g.over) return;
            }

            var def = c.defender;
            if (!c.skipMain && def != null && c.damage > 0)
                g.DealAttackDamage(p, self, def, c.damage, !c.ignoreWR, c.ignoreRes, c.ignoreEffects);

            foreach (var o in ops.Where(o => !o.pre))
            {
                if (g.over) return;
                if (!CondOk(o, c)) continue;
                await Exec(o, c);
            }
        }

        public static bool CanPlayTrainer(Game g, Player p, Card card)
        {
            var d = card.data;
            if (d.IsFossilLike) return false;
            if (d.IsSupporter && (p.supporterPlayed || g.IsFirstTurnOfGame(p))) return false;
            if ((d.IsItem || d.IsTool) && p.itemLockTurn == g.turn) return false;
            if (d.IsStadium) return !p.stadiumPlayed && (g.stadium == null || g.stadium.Name != d.name);
            var opp = g.Opp(p);
            foreach (var o in d.trainerOps ?? new List<Op>())
            {
                switch (o.k)
                {
                    case K.CostDiscardFromHand: if (p.hand.Count(h => h != card) < o.n) return false; break;
                    case K.ReqKoLastTurn: if (p.lastKoTurn != g.turn - 1) return false; break;
                    case K.ReqOppPrizesAtMost: if (opp.prizes.Count > o.n) return false; break;
                    case K.ReqMorePrizes: if (p.prizes.Count <= opp.prizes.Count) return false; break;
                    case K.Gust: if (opp.bench.Count == 0) return false; break;
                    case K.SwitchOwnActive: if (p.bench.Count == 0) return false; break;
                    case K.HealOneOwn: if (!p.InPlay().Any(s => s.damage > 0)) return false; break;
                    case K.Search: if (p.deck.Count == 0) return false; if (o.dest == "bench" && p.bench.Count >= 5) return false; break;
                    case K.FromDiscardToHand:
                    case K.ShuffleFromDiscardToDeck:
                    case K.AttachFromDiscard:
                        if (!p.discard.Any(x => o.filter(x.data))) return false; break;
                    case K.RareCandy: if (RareCandyPairs(g, p).Count == 0) return false; break;
                    case K.DiscardEnergyOppActive: if (opp.active == null || opp.active.energy.Count == 0) return false; break;
                    case K.Draw: case K.DrawUntil: if (p.deck.Count == 0) return false; break;
                }
            }
            return true;
        }

        public static List<(Slot basic, Card stage2)> RareCandyPairs(Game g, Player p)
        {
            var list = new List<(Slot, Card)>();
            if (p.turnsTaken == 0) return list;
            foreach (var c in p.hand.Where(h => h.data.IsStage2))
            {
                var basicName = g.db.BasicOfStage2(c.data);
                if (basicName == null) continue;
                foreach (var s in p.InPlay())
                    if (s.Data.IsBasicPokemon && s.Name == basicName && s.enteredTurn < g.turn && s.evolvedTurn < g.turn)
                        list.Add((s, c));
            }
            return list;
        }

        public static async Task RunTrainer(Game g, Player p, Card card)
        {
            var c = new Ctx { g = g, p = p, opp = g.Opp(p), trainer = card };
            var ops = card.data.trainerOps ?? new List<Op>();
            foreach (var o in ops)
            {
                if (g.over) return;
                if (!CondOk(o, c)) continue;
                await Exec(o, c);
            }
        }

        static async Task<List<Card>> Pick(Ctx c, Player who, List<Card> options, int min, int max, string prompt, string purpose, List<Card> context = null)
        {
            if (options.Count == 0 || max <= 0) return new List<Card>();
            min = Math.Min(min, options.Count);
            max = Math.Min(max, options.Count);
            var r = await who.ctrl.ChooseCards(c.g, who, new CardChoice { prompt = prompt, options = options, min = min, max = max, purpose = purpose, context = context });
            r = (r ?? new List<Card>()).Where(options.Contains).Distinct().Take(max).ToList();
            if (r.Count < min) r.AddRange(options.Where(o => !r.Contains(o)).Take(min - r.Count));
            return r;
        }

        static async Task<Slot> PickSlot(Ctx c, Player who, List<Slot> options, string prompt, string purpose, bool optional = false)
        {
            if (options.Count == 0) return null;
            if (options.Count == 1 && !optional) return options[0];
            var s = await who.ctrl.ChooseSlot(c.g, who, new SlotChoice { prompt = prompt, options = options, optional = optional, purpose = purpose });
            if (s == null && !optional) s = options[0];
            return s != null && options.Contains(s) ? s : (optional ? null : options[0]);
        }

        static int PerCount(Ctx c, Op o)
        {
            var self = c.self;
            var def = c.defender;
            switch (o.s)
            {
                case "selfEnergy": return self == null ? 0 : o.condArg == null ? self.energy.Count : self.energy.Count(e => e.data.ProvidedEnergy == o.condArg || e.data.ProvidesAnyType);
                case "oppEnergy": return def?.energy.Count ?? 0;
                case "allOwnEnergy": return c.p.InPlay().Sum(s => o.condArg == null ? s.energy.Count : s.energy.Count(e => e.data.ProvidedEnergy == o.condArg));
                case "allOppEnergy": return c.opp.InPlay().Sum(s => s.energy.Count);
                case "bothActiveEnergy": return (self?.energy.Count ?? 0) + (def?.energy.Count ?? 0);
                case "selfCounters": return self == null ? 0 : self.damage / 10;
                case "oppCounters": return def == null ? 0 : def.damage / 10;
                case "ownBench": return c.p.bench.Count;
                case "oppBench": return c.opp.bench.Count;
                case "allBench": return c.p.bench.Count + c.opp.bench.Count;
                case "oppPrizesTaken": return c.opp.PrizesTaken;
                case "myPrizesTaken": return c.p.PrizesTaken;
                case "discarded": return c.discarded;
                case "oppHand": return c.opp.hand.Count;
                case "myHand": return c.p.hand.Count;
                case "ownInPlay": return c.p.InPlay().Count();
            }
            return 0;
        }

        static async Task Exec(Op o, Ctx c)
        {
            var g = c.g;
            var p = c.p;
            var opp = c.opp;
            switch (o.k)
            {
                case K.Manual:
                    g.Log($"[!] Not automated, apply by hand: \"{o.raw}\"");
                    break;

                case K.FlipCoins:
                {
                    int h = 0;
                    for (int i = 0; i < o.n; i++) if (g.Flip()) h++;
                    c.heads = h;
                    c.lastHeads = o.n == 1 ? h == 1 : h > 0;
                    c.allHeads = h == o.n;
                    if (o.n > 1) g.Log($"{h} heads.");
                    break;
                }
                case K.FlipUntilTails:
                {
                    int h = 0;
                    while (g.Flip() && h < 30) h++;
                    c.heads = h;
                    c.lastHeads = h > 0;
                    g.Log($"{h} heads.");
                    break;
                }
                case K.Nothing: c.nothing = true; break;
                case K.MoreDamage: c.damage += o.n; break;
                case K.DamagePerHeads: c.damage = o.n * c.heads; break;
                case K.MorePerHeads: c.damage += o.n * c.heads; break;
                case K.MorePer: c.damage += o.n * PerCount(c, o); break;
                case K.DamagePer: c.damage = o.n * PerCount(c, o); break;
                case K.IgnoreWR: c.ignoreWR = true; if (o.n == 1) c.ignoreEffects = true; break;
                case K.IgnoreResistance: c.ignoreRes = true; break;
                case K.IgnoreEffects: c.ignoreEffects = true; break;
                case K.DiscardOppTools:
                    if (c.defender?.tool != null)
                    {
                        g.Log($"{c.defender.tool.Name} is discarded from {c.defender.Name}.");
                        opp.discard.Add(c.defender.tool);
                        c.defender.tool = null;
                    }
                    break;

                case K.DamageOneOpp:
                {
                    var targets = opp.InPlay().ToList();
                    for (int i = 0; i < Math.Max(1, Num(o.s)) && targets.Count > 0; i++)
                    {
                        var t = await PickSlot(c, p, targets, $"Choose 1 of your opponent's Pokémon to take {o.n} damage", "damageOpp");
                        if (t == null) break;
                        g.DealAttackDamage(p, c.self, t, o.n, !c.ignoreWR, c.ignoreRes, c.ignoreEffects);
                        targets.Remove(t);
                    }
                    break;
                }
                case K.DamageEachOpp:
                    foreach (var t in opp.InPlay().ToList()) g.DealAttackDamage(p, c.self, t, o.n, !c.ignoreWR, c.ignoreRes, c.ignoreEffects);
                    break;
                case K.DamageOppBenchMain:
                case K.BenchDamageOpp:
                {
                    var targets = opp.bench.ToList();
                    if (o.m >= 99) { foreach (var t in targets) g.DealAttackDamage(p, c.self, t, o.n, false, isMainDamage: false); break; }
                    for (int i = 0; i < o.m && targets.Count > 0; i++)
                    {
                        var t = await PickSlot(c, p, targets, $"Choose a Benched Pokémon to take {o.n} damage", "benchDamage");
                        if (t == null) break;
                        g.DealAttackDamage(p, c.self, t, o.n, false, isMainDamage: false);
                        targets.Remove(t);
                    }
                    break;
                }
                case K.BenchDamageOwn:
                {
                    var targets = p.bench.ToList();
                    if (o.m >= 99) { foreach (var t in targets) g.DealAttackDamage(p, c.self, t, o.n, false, isMainDamage: false); break; }
                    for (int i = 0; i < o.m && targets.Count > 0; i++)
                    {
                        var t = await PickSlot(c, p, targets, $"Choose 1 of your Benched Pokémon to take {o.n} damage", "ownBenchDamage");
                        g.DealAttackDamage(p, c.self, t, o.n, false, isMainDamage: false);
                        targets.Remove(t);
                    }
                    break;
                }
                case K.SelfDamage:
                    if (c.self != null) { c.self.damage += o.n; g.Log($"{c.self.Name} does {o.n} damage to itself."); }
                    break;
                case K.PlaceCounters:
                {
                    var targets = (o.s == "bench" ? opp.bench : opp.InPlay()).ToList();
                    for (int i = 0; i < o.m && targets.Count > 0; i++)
                    {
                        var t = await PickSlot(c, p, targets, $"Choose a Pokémon to put {o.n} damage counter(s) on", "placeCounters");
                        g.PlaceDamageCounters(t, o.n);
                        targets.Remove(t);
                    }
                    break;
                }
                case K.PlaceCountersSpread:
                {
                    var targets = (o.s == "bench" ? opp.bench : opp.InPlay()).ToList();
                    for (int i = 0; i < o.n && targets.Count > 0; i++)
                    {
                        var t = await PickSlot(c, p, targets, $"Put damage counter {i + 1} of {o.n} on which Pokémon?", "placeCounters");
                        g.PlaceDamageCounters(t, 1);
                    }
                    break;
                }

                case K.Status:
                    if (c.defender != null) foreach (var s in o.s.Split(',')) g.ApplyCondition(c.defender, s);
                    break;
                case K.SelfStatus:
                    if (c.self != null) foreach (var s in o.s.Split(',')) g.ApplyCondition(c.self, s);
                    break;
                case K.CantAttackNext: if (c.self != null) c.self.cantAttackTurn = g.turn + 2; break;
                case K.CantUseAttackNext: if (c.self != null) { c.self.cantUseAttackTurn = g.turn + 2; c.self.cantUseAttack = o.s; } break;
                case K.DefenderCantRetreat: if (c.defender != null) c.defender.cantRetreatTurn = g.turn + 1; break;
                case K.DefenderCantAttack:
                    if (c.defender != null) { c.defender.cantAttackTurn = g.turn + 1; if (o.n == 1) c.defender.cantRetreatTurn = g.turn + 1; }
                    break;
                case K.ReduceDamageNext: if (c.self != null) { c.self.reduceDamageTurn = g.turn + 1; c.self.reduceDamageAmount = o.n; } break;
                case K.PreventAllNext: if (c.self != null) { c.self.preventDamageTurn = g.turn + 1; g.Log($"{c.self.Name} will be protected during the next turn."); } break;
                case K.DefenderAttacksLess: if (c.defender != null) { c.defender.attackLessTurn = g.turn + 1; c.defender.attackLessAmount = o.n; } break;
                case K.ItemLockOpp: opp.itemLockTurn = g.turn + 1; g.Log($"{opp.name} can't play Item cards next turn."); break;
                case K.BonusVsEx: p.bonusDamageVsExTurn = g.turn; p.bonusDamageVsExAmount = o.n; break;

                case K.HealSelf: if (c.self != null) Heal(g, c.self, o.n); break;
                case K.SelfRecover: if (c.self != null && c.self.HasCondition) { c.self.ClearConditions(); g.Log($"{c.self.Name} recovers from all Special Conditions."); } break;
                case K.OppDiscardsFromHand:
                {
                    var chosen = await Pick(c, opp, opp.hand.ToList(), Math.Min(o.n, opp.hand.Count), o.n, $"Discard {o.n} card(s) from your hand", "discardCost");
                    foreach (var x in chosen) { opp.hand.Remove(x); opp.discard.Add(x); }
                    if (chosen.Count > 0) g.Log($"{opp.name} discards {string.Join(", ", chosen.Select(x => x.Name))}.");
                    break;
                }
                case K.HealSelfAll: if (c.self != null) Heal(g, c.self, c.self.damage); break;
                case K.HealEachOwn:
                    foreach (var s in (o.s == "bench" ? p.bench : p.InPlay()).ToList()) Heal(g, s, o.n);
                    break;
                case K.HealOneOwn:
                {
                    var targets = (o.s == "bench" ? p.bench : p.InPlay()).Where(s => s.damage > 0).ToList();
                    var t = await PickSlot(c, p, targets, $"Choose a Pokémon to heal {o.n} damage", "heal");
                    if (t != null) Heal(g, t, o.n);
                    break;
                }

                case K.DiscardEnergySelf:
                {
                    if (c.self == null) break;
                    var opts = c.self.energy.Where(e => o.s == null || e.data.ProvidedEnergy == o.s || e.data.ProvidesAnyType).ToList();
                    List<Card> chosen;
                    if (o.n >= 99) chosen = opts;
                    else chosen = await Pick(c, p, opts, o.upTo ? 0 : o.n, o.n, $"Discard {(o.upTo ? "up to " : "")}{o.n} Energy from {c.self.Name}", "discardOwnEnergy");
                    foreach (var e in chosen) { c.self.energy.Remove(e); p.discard.Add(e); }
                    c.discarded = chosen.Count;
                    if (chosen.Count > 0) g.Log($"{p.name} discards {chosen.Count} Energy from {c.self.Name}.");
                    break;
                }
                case K.DiscardEnergyOppActive:
                {
                    var d = c.defender;
                    if (d == null || d.energy.Count == 0) break;
                    var chosen = await Pick(c, p, d.energy.ToList(), Math.Min(o.n, d.energy.Count), o.n, $"Choose {o.n} Energy to discard from {d.Name}", "discardOppEnergy");
                    foreach (var e in chosen) { d.energy.Remove(e); opp.discard.Add(e); }
                    g.Log($"{chosen.Count} Energy discarded from {d.Name}.");
                    break;
                }
                case K.MoveEnergyToBench:
                {
                    if (c.self == null || p.bench.Count == 0) break;
                    var opts = c.self.energy.Where(e => o.s == null || e.data.ProvidedEnergy == o.s).ToList();
                    var chosen = await Pick(c, p, opts, Math.Min(o.n, opts.Count), o.n, "Choose Energy to move to your Bench", "moveEnergy");
                    foreach (var e in chosen)
                    {
                        var t = await PickSlot(c, p, p.bench.ToList(), $"Move {e.Name} to which Benched Pokémon?", "attachEnergy");
                        c.self.energy.Remove(e);
                        t.energy.Add(e);
                        g.Log($"{e.Name} moves to {t.Name}.");
                    }
                    break;
                }
                case K.AttachFromDiscard:
                {
                    var opts = p.discard.Where(x => o.filter(x.data) && x.data.IsEnergy).ToList();
                    var chosen = await Pick(c, p, opts, o.upTo ? 0 : o.n, o.n, $"Choose Energy from your discard pile to attach", "attachFromDiscard");
                    foreach (var e in chosen)
                    {
                        var t = await AttachTarget(c, o.dest, e);
                        if (t == null) break;
                        p.discard.Remove(e);
                        t.energy.Add(e);
                        g.Log($"{p.name} attaches {e.Name} from the discard pile to {t.Name}.");
                    }
                    break;
                }

                case K.Draw:
                {
                    int n = g.Draw(p, o.n);
                    g.Log($"{p.name} draws {n} card(s).");
                    break;
                }
                case K.DrawUntil:
                {
                    int need = o.n - p.hand.Count;
                    if (need <= 0) break;
                    int n = g.Draw(p, need);
                    g.Log($"{p.name} draws {n} card(s).");
                    break;
                }
                case K.DiscardHandDraw:
                {
                    int k = p.hand.Count;
                    p.discard.AddRange(p.hand);
                    p.hand.Clear();
                    int n = g.Draw(p, o.n);
                    g.Log($"{p.name} discards {k} card(s) and draws {n}.");
                    break;
                }
                case K.ShuffleHandIntoDeck:
                    p.deck.AddRange(p.hand);
                    p.hand.Clear();
                    g.Shuffle(p.deck);
                    g.Log($"{p.name} shuffles their hand into their deck.");
                    break;
                case K.IonoShuffle:
                    foreach (var pl in g.players)
                    {
                        g.Shuffle(pl.hand);
                        pl.deck.AddRange(pl.hand);
                        pl.hand.Clear();
                    }
                    foreach (var pl in g.players) g.Draw(pl, pl.prizes.Count);
                    g.Log("Each player puts their hand on the bottom of their deck and draws a card for each of their remaining Prize cards.");
                    break;
                case K.EachShuffleDraw:
                    foreach (var pl in g.players)
                    {
                        pl.deck.AddRange(pl.hand);
                        pl.hand.Clear();
                        g.Shuffle(pl.deck);
                        g.Draw(pl, o.n);
                    }
                    g.Log($"Each player shuffles their hand into their deck and draws {o.n} cards.");
                    break;
                case K.OppShuffleDraw:
                    opp.deck.AddRange(opp.hand);
                    opp.hand.Clear();
                    g.Shuffle(opp.deck);
                    g.Draw(opp, o.n);
                    g.Log($"{opp.name} shuffles their hand into their deck and draws {o.n} cards.");
                    break;
                case K.MillOpp:
                {
                    int n = Math.Min(o.n, opp.deck.Count);
                    for (int i = 0; i < n; i++) { opp.discard.Add(opp.deck[0]); opp.deck.RemoveAt(0); }
                    g.Log($"{opp.name} discards the top {n} card(s) of their deck.");
                    break;
                }
                case K.MillSelf:
                {
                    int n = Math.Min(o.n, p.deck.Count);
                    for (int i = 0; i < n; i++) { p.discard.Add(p.deck[0]); p.deck.RemoveAt(0); }
                    c.discarded = n;
                    g.Log($"{p.name} discards the top {n} card(s) of their deck.");
                    break;
                }
                case K.DiscardRandomOppHand:
                    for (int i = 0; i < o.n && opp.hand.Count > 0; i++)
                    {
                        var x = opp.hand[g.rng.Next(opp.hand.Count)];
                        opp.hand.Remove(x);
                        opp.discard.Add(x);
                        g.Log($"{opp.name} discards {x.Name} from their hand.");
                    }
                    break;

                case K.Search:
                {
                    var opts = p.deck.Where(x => o.filter(x.data)).ToList();
                    int max = o.n;
                    if (o.dest == "bench") { opts = opts.Where(x => x.data.IsBasicPokemon).ToList(); max = Math.Min(max, 5 - p.bench.Count); }
                    var chosen = await Pick(c, p, opts, 0, max, $"Search your deck: choose up to {max} ({o.s})", "search:" + o.dest, p.deck.ToList());
                    foreach (var x in chosen)
                    {
                        if (o.dest == "hand") { p.deck.Remove(x); p.hand.Add(x); }
                        else if (o.dest == "bench")
                        {
                            if (p.bench.Count >= 5) break;
                            p.deck.Remove(x);
                            var s = new Slot(p.index) { enteredTurn = g.turn };
                            s.stack.Add(x);
                            p.bench.Add(s);
                        }
                        else
                        {
                            var t = await AttachTarget(c, o.dest, x);
                            if (t == null) continue;
                            p.deck.Remove(x);
                            t.energy.Add(x);
                        }
                    }
                    g.Shuffle(p.deck);
                    g.Log(chosen.Count == 0 ? $"{p.name} searches their deck but finds nothing." :
                        $"{p.name} searches their deck and {(o.dest == "hand" ? "takes" : o.dest == "bench" ? "benches" : "attaches")} {string.Join(", ", chosen.Select(x => x.Name))}.");
                    break;
                }
                case K.FromDiscardToHand:
                {
                    var opts = p.discard.Where(x => o.filter(x.data)).ToList();
                    var chosen = await Pick(c, p, opts, 1, o.n, $"Choose up to {o.n} card(s) from your discard pile ({o.s})", "fromDiscard");
                    foreach (var x in chosen) { p.discard.Remove(x); p.hand.Add(x); }
                    g.Log($"{p.name} puts {string.Join(", ", chosen.Select(x => x.Name))} from the discard pile into their hand.");
                    break;
                }
                case K.ShuffleFromDiscardToDeck:
                {
                    var opts = p.discard.Where(x => o.filter(x.data)).ToList();
                    var chosen = await Pick(c, p, opts, 1, o.n, $"Choose up to {o.n} card(s) to shuffle into your deck", "fromDiscard");
                    foreach (var x in chosen) { p.discard.Remove(x); p.deck.Add(x); }
                    g.Shuffle(p.deck);
                    g.Log($"{p.name} shuffles {chosen.Count} card(s) from the discard pile into their deck.");
                    break;
                }

                case K.SwitchSelf:
                {
                    if (c.self == null || c.self != p.active || p.bench.Count == 0) break;
                    var t = await PickSlot(c, p, p.bench.ToList(), "Switch this Pokémon with which Benched Pokémon?", "switchOwn", o.optional);
                    if (t != null) { g.SwitchActive(p, t); g.Log($"{p.name} switches in {t.Name}."); }
                    break;
                }
                case K.SwitchOwnActive:
                {
                    if (p.bench.Count == 0) break;
                    var t = await PickSlot(c, p, p.bench.ToList(), "Choose a Benched Pokémon to switch with your Active", "switchOwn");
                    g.SwitchActive(p, t);
                    g.Log($"{p.name} switches in {t.Name}.");
                    break;
                }
                case K.Gust:
                {
                    if (opp.bench.Count == 0) break;
                    var t = await PickSlot(c, p, opp.bench.ToList(), "Choose 1 of your opponent's Benched Pokémon to switch into the Active Spot", "gust");
                    g.SwitchActive(opp, t);
                    g.Log($"{opp.name}'s {t.Name} is dragged into the Active Spot.");
                    break;
                }
                case K.SwitchOutOpp:
                {
                    if (opp.bench.Count == 0 || opp.active == null) break;
                    var t = await PickSlot(c, opp, opp.bench.ToList(), "Your Active Pokémon is switched out. Choose your new Active Pokémon", "promote");
                    g.SwitchActive(opp, t);
                    g.Log($"{opp.name} switches in {t.Name}.");
                    break;
                }

                case K.CostDiscardFromHand:
                {
                    var opts = p.hand.Where(h => h != c.trainer).ToList();
                    var chosen = await Pick(c, p, opts, o.n, o.n, $"Discard {o.n} card(s) from your hand to play {c.trainer?.Name}", "discardCost");
                    foreach (var x in chosen) { p.hand.Remove(x); p.discard.Add(x); }
                    g.Log($"{p.name} discards {string.Join(", ", chosen.Select(x => x.Name))}.");
                    break;
                }
                case K.ReqKoLastTurn: case K.ReqOppPrizesAtMost: case K.ReqMorePrizes: break;
                case K.TurnEnds: g.turnEndedByEffect = true; break;
                case K.DiscardStadium:
                    if (g.stadium != null)
                    {
                        if (o.optional)
                        {
                            int yn = await p.ctrl.ChooseOption(g, p, $"Discard {g.stadium.Name}?", new List<string> { "Discard it", "Keep it" }, "discardStadium");
                            if (yn != 0) break;
                        }
                        g.players[g.stadium.owner].discard.Add(g.stadium);
                        g.Log($"{g.stadium.Name} is discarded.");
                        g.stadium = null;
                    }
                    break;

                case K.RareCandy:
                {
                    var pairs = RareCandyPairs(g, p);
                    if (pairs.Count == 0) break;
                    var stage2s = pairs.Select(x => x.stage2).Distinct().ToList();
                    var st2 = (await Pick(c, p, stage2s, 1, 1, "Rare Candy: choose a Stage 2 card from your hand", "rareCandyStage2"))[0];
                    var bases = pairs.Where(x => x.stage2 == st2).Select(x => x.basic).ToList();
                    var b = await PickSlot(c, p, bases, $"Rare Candy: choose the Basic Pokémon to evolve into {st2.Name}", "rareCandyBasic");
                    g.Evolve(p, b, st2);
                    break;
                }
            }
            g.Changed();
        }

        static async Task<Slot> AttachTarget(Ctx c, string dest, Card e)
        {
            var p = c.p;
            switch (dest)
            {
                case "self": return c.self ?? p.active;
                case "benchAny":
                case "benchOne":
                    return await PickSlot(c, p, p.bench.ToList(), $"Attach {e.Name} to which Benched Pokémon?", "attachEnergy");
                default:
                    return await PickSlot(c, p, p.InPlay().ToList(), $"Attach {e.Name} to which Pokémon?", "attachEnergy");
            }
        }

        static void Heal(Game g, Slot s, int n)
        {
            int h = Math.Min(n, s.damage);
            if (h <= 0) return;
            s.damage -= h;
            g.Log($"{s.Name} heals {h} damage.");
        }

        /// <summary>Does this attack/trainer text contain parts the engine can't automate?</summary>
        public static bool HasManual(List<Op> ops) => ops != null && ops.Any(o => o.k == K.Manual);
    }
}

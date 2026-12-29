// Pokémon TCG - rules engine (no UnityEngine dependency).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PTCG
{
    /// <summary>A Pokémon in play: the evolution stack plus everything attached to it.</summary>
    public class Slot
    {
        public readonly int owner;
        public readonly List<Card> stack = new List<Card>();
        public readonly List<Card> energy = new List<Card>();
        public Card tool;
        public int damage;
        public bool asleep, paralyzed, confused, poisoned, burned;
        public int poisonAmount = 10;
        /// <summary>Extra HP (boss battles).</summary>
        public int hpBonus;
        public int enteredTurn, evolvedTurn = -1, paralyzedTurn;

        // Effects of attacks that last until a given (global) turn number.
        public int cantAttackTurn = -1, cantRetreatTurn = -1, preventDamageTurn = -1;
        public int reduceDamageTurn = -1, reduceDamageAmount;
        public int attackLessTurn = -1, attackLessAmount;
        public int cantUseAttackTurn = -1;
        public string cantUseAttack;

        public Slot(int owner) { this.owner = owner; }

        public Card Top => stack[stack.Count - 1];
        public CardData Data => Top.data;
        public string Name => Data.name;
        public int MaxHp => Data.hp + hpBonus + (tool != null ? tool.data.toolHpBonus : 0);
        public int Remaining => MaxHp - damage;
        public bool HasCondition => asleep || paralyzed || confused || poisoned || burned;

        public IEnumerable<Card> AllCards()
        {
            foreach (var c in stack) yield return c;
            foreach (var c in energy) yield return c;
            if (tool != null) yield return tool;
        }

        public int RetreatCost
        {
            get
            {
                if (tool != null && tool.data.toolNoRetreat) return 0;
                int r = Data.retreat - (tool != null ? tool.data.toolRetreatReduction : 0);
                return Math.Max(0, r);
            }
        }

        public void ClearConditions() { asleep = paralyzed = confused = poisoned = burned = false; poisonAmount = 10; }

        public void ClearAttackEffects()
        {
            cantAttackTurn = cantRetreatTurn = preventDamageTurn = reduceDamageTurn = attackLessTurn = cantUseAttackTurn = -1;
            cantUseAttack = null;
        }

        public string ConditionText()
        {
            var l = new List<string>();
            if (asleep) l.Add("Asleep");
            if (paralyzed) l.Add("Paralyzed");
            if (confused) l.Add("Confused");
            if (poisoned) l.Add("Poisoned");
            if (burned) l.Add("Burned");
            return string.Join(", ", l);
        }

        public override string ToString() => Name;
    }

    public class Player
    {
        public readonly int index;
        public string name;
        public IPlayerController ctrl;
        public string deckName = "";
        public readonly List<Card> deck = new List<Card>();
        public readonly List<Card> hand = new List<Card>();
        public readonly List<Card> discard = new List<Card>();
        public readonly List<Card> prizes = new List<Card>();
        public Slot active;
        public readonly List<Slot> bench = new List<Slot>();
        public bool supporterPlayed, energyAttached, retreated, stadiumPlayed;
        public int turnsTaken;
        public int itemLockTurn = -1;
        public int lastKoTurn = -100; // global turn number when one of this player's Pokémon was KO'd
        public int bonusDamageVsExTurn = -1, bonusDamageVsExAmount;
        // statistics for missions and achievements
        public int knockOuts, exKnockOuts, evolutions, trainersPlayed, energyAttachedCount, attacksUsed, maxDamageDealt;

        public Player(int index, string name) { this.index = index; this.name = name; }

        public IEnumerable<Slot> InPlay()
        {
            if (active != null) yield return active;
            foreach (var b in bench) yield return b;
        }

        public int startPrizes = 6;
        public int PrizesTaken => startPrizes - prizes.Count;
        public override string ToString() => name;
    }

    public enum ActionType { PlayBasic, Evolve, AttachEnergy, PlayTrainer, AttachTool, Retreat, Attack, EndTurn }

    public class GameAction
    {
        public ActionType type;
        public Card card;
        public Slot target;
        public int attackIndex = -1;
        public string label = "";

        public override string ToString() => label;
    }

    public class CardChoice
    {
        public string prompt = "";
        public List<Card> options = new List<Card>();
        public int min, max;
        /// <summary>Why the engine asks; helps the AI pick sensibly.</summary>
        public string purpose = "";
        /// <summary>Cards shown for context but not selectable (e.g. the rest of the deck).</summary>
        public List<Card> context;
    }

    public class SlotChoice
    {
        public string prompt = "";
        public List<Slot> options = new List<Slot>();
        public bool optional;
        public string purpose = "";
    }

    public interface IPlayerController
    {
        Task<GameAction> ChooseAction(Game g, Player me, List<GameAction> legal);
        Task<List<Card>> ChooseCards(Game g, Player me, CardChoice choice);
        Task<Slot> ChooseSlot(Game g, Player me, SlotChoice choice);
        Task<int> ChooseOption(Game g, Player me, string prompt, List<string> options, string purpose);
    }

    public class Game
    {
        public readonly CardDatabase db;
        public readonly Player[] players = new Player[2];
        public int current;
        public int turn;
        public int firstPlayer;
        public Card stadium;
        public bool over, isDraw;
        public int winner = -1;
        public string endReason = "";
        public bool turnEndedByEffect;
        public readonly Random rng;
        public readonly List<string> log = new List<string>();
        public bool setupDone;
        /// <summary>Set when the game is abandoned (e.g. the player quits to the menu).</summary>
        public volatile bool aborted;

        // ---- options for special modes
        /// <summary>Prize cards per player (6 normally, 3 in Speed Match).</summary>
        public int prizeCount = 6;
        /// <summary>Called after the decks are shuffled, before the opening hands are drawn (e.g. a boss on top of its deck).</summary>
        public Action<Game> beforeDeal;
        /// <summary>Called when setup is finished (e.g. give the boss extra HP and Energy).</summary>
        public Action<Game> afterSetup;
        /// <summary>Replaces the normal setup completely (puzzles start mid-game).</summary>
        public Func<Game, Task> customSetup;
        /// <summary>If above 0, the game ends after this many turns: player 1 wins unless player 0 already won (puzzles).</summary>
        public int turnLimit;
        public string turnLimitReason = "Out of turns!";
        /// <summary>No draw at the start of the first turn (puzzles show the exact hand).</summary>
        public bool skipFirstDraw;

        public event Action<string> OnLog;
        public event Action OnChanged;
        /// <summary>Raised for every coin flip (true = heads).</summary>
        public event Action<bool> OnCoin;

        public Game(CardDatabase db, int seed = -1)
        {
            this.db = db;
            rng = seed >= 0 ? new Random(seed) : new Random();
        }

        public Player Cur => players[current];
        public Player Opp(Player p) => players[1 - p.index];

        public void Log(string s)
        {
            log.Add(s);
            OnLog?.Invoke(s);
        }

        public void Changed() => OnChanged?.Invoke();

        public bool Flip(string why = "")
        {
            bool heads = rng.Next(2) == 0;
            Log($"Coin flip{(why != "" ? " (" + why + ")" : "")}: {(heads ? "HEADS" : "TAILS")}");
            OnCoin?.Invoke(heads);
            return heads;
        }

        public void Shuffle(List<Card> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        public int Draw(Player p, int n)
        {
            int drawn = 0;
            for (int i = 0; i < n && p.deck.Count > 0; i++)
            {
                var c = p.deck[0];
                p.deck.RemoveAt(0);
                p.hand.Add(c);
                drawn++;
            }
            return drawn;
        }

        // ------------------------------------------------------------------ setup

        public void AddPlayer(int index, string name, IPlayerController ctrl, IEnumerable<CardData> deckList, string deckName)
        {
            var p = new Player(index, name) { ctrl = ctrl, deckName = deckName };
            foreach (var cd in deckList) p.deck.Add(new Card(cd, index));
            players[index] = p;
        }

        public async Task Run()
        {
            try
            {
                if (customSetup != null) { await customSetup(this); setupDone = true; Changed(); }
                else await Setup();
                afterSetup?.Invoke(this);
                while (!over)
                {
                    await PlayTurn();
                    if (over) break;
                    if (turnLimit > 0 && turn >= turnLimit) { EndGame(1, turnLimitReason); break; }
                    current = 1 - current;
                }
            }
            catch (GameOverException) { }
            catch (OperationCanceledException) { aborted = true; return; }
            if (!aborted) Changed();
        }

        class GameOverException : Exception { }

        async Task Setup()
        {
            foreach (var p in players) Shuffle(p.deck);
            beforeDeal?.Invoke(this);
            Log("A new game begins!");

            bool heads = Flip("decides who goes first");
            int w = heads ? 0 : 1;
            int choice = await players[w].ctrl.ChooseOption(this, players[w],
                $"{players[w].name} won the coin flip. Go first or second?", new List<string> { "Go first", "Go second" }, "first");
            firstPlayer = choice == 0 ? w : 1 - w;
            current = firstPlayer;
            Log($"{players[firstPlayer].name} goes first.");

            var mulligans = new int[2];
            foreach (var p in players)
            {
                for (int tries = 0; ; tries++)
                {
                    Draw(p, 7);
                    if (p.hand.Any(c => c.data.IsBasicPokemon)) break;
                    if (tries > 30) throw new InvalidOperationException($"{p.name}'s deck has no Basic Pokémon.");
                    mulligans[p.index]++;
                    Log($"{p.name} has no Basic Pokémon and takes a mulligan (reveals {string.Join(", ", p.hand.Select(c => c.Name))}).");
                    p.deck.AddRange(p.hand);
                    p.hand.Clear();
                    Shuffle(p.deck);
                }
            }
            Changed();

            foreach (var p in players)
            {
                int extra = mulligans[1 - p.index] - mulligans[p.index];
                if (extra > 0)
                {
                    var opts = Enumerable.Range(0, extra + 1).Select(i => i == 0 ? "Draw none" : $"Draw {i}").ToList();
                    int n = await p.ctrl.ChooseOption(this, p, $"Your opponent took {extra} extra mulligan(s). Draw how many extra cards?", opts, "mulliganDraw");
                    Draw(p, n);
                    if (n > 0) Log($"{p.name} draws {n} extra card(s).");
                }
            }

            foreach (var p in players)
            {
                var basics = p.hand.Where(c => c.data.IsBasicPokemon).ToList();
                var pick = await p.ctrl.ChooseCards(this, p, new CardChoice
                {
                    prompt = "Choose your Active Pokémon",
                    options = basics, min = 1, max = 1, purpose = "setupActive"
                });
                var a = pick.FirstOrDefault() ?? basics[0];
                p.hand.Remove(a);
                p.active = NewSlot(p, a);
                Changed();
                basics = p.hand.Where(c => c.data.IsBasicPokemon).ToList();
                if (basics.Count > 0)
                {
                    var benchPick = await p.ctrl.ChooseCards(this, p, new CardChoice
                    {
                        prompt = "Choose up to 5 Basic Pokémon for your Bench",
                        options = basics, min = 0, max = Math.Min(5, basics.Count), purpose = "setupBench"
                    });
                    foreach (var b in benchPick.Take(5))
                    {
                        p.hand.Remove(b);
                        p.bench.Add(NewSlot(p, b));
                    }
                }
                Changed();
            }

            foreach (var p in players)
            {
                p.startPrizes = prizeCount;
                for (int i = 0; i < prizeCount && p.deck.Count > 0; i++)
                {
                    p.prizes.Add(p.deck[0]);
                    p.deck.RemoveAt(0);
                }
            }

            foreach (var p in players)
                Log($"{p.name} reveals {p.active.Name} as the Active Pokémon" +
                    (p.bench.Count > 0 ? $" and benches {string.Join(", ", p.bench.Select(b => b.Name))}." : "."));
            setupDone = true;
            turn = 0;
            Changed();
        }

        /// <summary>Puts a card into play for special setups (puzzles, bosses).</summary>
        public Slot PutInPlay(Player p, Card c, bool active)
        {
            var s = NewSlot(p, c);
            s.enteredTurn = -1;
            if (active) p.active = s; else p.bench.Add(s);
            return s;
        }

        Slot NewSlot(Player p, Card c)
        {
            var s = new Slot(p.index) { enteredTurn = turn };
            s.stack.Add(c);
            return s;
        }

        // ------------------------------------------------------------------ turns

        async Task PlayTurn()
        {
            turn++;
            var p = Cur;
            p.supporterPlayed = p.energyAttached = p.retreated = p.stadiumPlayed = false;
            turnEndedByEffect = false;
            Log($"- Turn {turn}: {p.name} -");
            if (skipFirstDraw) skipFirstDraw = false;   // puzzles: the hand shown is the whole hand
            else
            {
                if (p.deck.Count == 0)
                {
                    EndGame(Opp(p).index, $"{p.name} has no cards left to draw.");
                    return;
                }
                Draw(p, 1);
            }
            Changed();

            for (int guard = 0; guard < 300 && !over; guard++)
            {
                if (aborted) throw new OperationCanceledException();
                var legal = LegalActions(p);
                var act = await p.ctrl.ChooseAction(this, p, legal);
                if (act == null || act.type == ActionType.EndTurn) break;
                if (!legal.Contains(act)) act = legal.FirstOrDefault(l => SameAction(l, act));
                if (act == null) continue;
                await Execute(p, act);
                Changed();
                await CheckKnockOuts();
                if (over) return;
                if (act.type == ActionType.Attack || turnEndedByEffect) break;
            }
            p.turnsTaken++;
            Log($"{p.name} ends their turn.");
            await PokemonCheckup();
        }

        static bool SameAction(GameAction a, GameAction b) =>
            a.type == b.type && a.card == b.card && a.target == b.target && a.attackIndex == b.attackIndex;

        public bool IsFirstTurnOfGame(Player p) => p.index == firstPlayer && p.turnsTaken == 0;

        public List<GameAction> LegalActions(Player p)
        {
            var list = new List<GameAction>();
            if (over || p != Cur) return list;
            bool firstTurn = p.turnsTaken == 0;

            foreach (var c in p.hand.Distinct())
            {
                var d = c.data;
                if (d.IsBasicPokemon && p.bench.Count < 5)
                    list.Add(new GameAction { type = ActionType.PlayBasic, card = c, label = $"Put {d.name} onto your Bench" });

                if (d.IsEvolution && !firstTurn && !string.IsNullOrEmpty(d.evolvesFrom))
                    foreach (var s in p.InPlay())
                        if (s.Name == d.evolvesFrom && s.enteredTurn < turn && s.evolvedTurn < turn)
                            list.Add(new GameAction { type = ActionType.Evolve, card = c, target = s, label = $"Evolve {Where(p, s)} into {d.name}" });

                if (d.IsEnergy && !p.energyAttached)
                    foreach (var s in p.InPlay())
                        list.Add(new GameAction { type = ActionType.AttachEnergy, card = c, target = s, label = $"Attach {d.name} to {Where(p, s)}" });

                if (d.IsTool)
                {
                    if (p.itemLockTurn != turn)
                        foreach (var s in p.InPlay())
                            if (s.tool == null)
                                list.Add(new GameAction { type = ActionType.AttachTool, card = c, target = s, label = $"Attach {d.name} to {Where(p, s)}" });
                }
                else if (d.IsTrainer && Effects.CanPlayTrainer(this, p, c))
                    list.Add(new GameAction { type = ActionType.PlayTrainer, card = c, label = $"Play {d.name}" });
            }

            if (p.active != null && !p.retreated && p.bench.Count > 0 && CanRetreat(p.active))
                foreach (var b in p.bench)
                    list.Add(new GameAction { type = ActionType.Retreat, target = b, label = $"Retreat {p.active.Name} and switch in {b.Name}" });

            if (p.active != null && !IsFirstTurnOfGame(p))
            {
                var atks = p.active.Data.attacks;
                for (int i = 0; i < atks.Length; i++)
                    if (CanUseAttack(p.active, i))
                        list.Add(new GameAction { type = ActionType.Attack, attackIndex = i, target = p.active, label = $"Attack: {atks[i].name}" });
            }

            list.Add(new GameAction { type = ActionType.EndTurn, label = "End turn" });
            return list;
        }

        public string Where(Player p, Slot s) => s == p.active ? $"{s.Name} (Active)" : $"{s.Name} (Bench)";

        public bool CanRetreat(Slot s)
        {
            if (s.asleep || s.paralyzed || s.cantRetreatTurn == turn) return false;
            return s.energy.Count >= s.RetreatCost;
        }

        public bool CanUseAttack(Slot s, int i)
        {
            if (s.asleep || s.paralyzed) return false;
            if (s.cantAttackTurn == turn) return false;
            var a = s.Data.attacks[i];
            if (s.cantUseAttackTurn == turn && s.cantUseAttack == a.name) return false;
            return CanPay(s.energy, a.cost);
        }

        /// <summary>Can these attached Energy cards pay this cost?</summary>
        public static bool CanPay(List<Card> energy, string[] cost)
        {
            if (cost.Length == 0) return true;
            var pool = new Dictionary<string, int>();
            int wild = 0;
            foreach (var e in energy)
            {
                if (e.data.ProvidesAnyType) { wild++; continue; }
                var t = e.data.ProvidedEnergy;
                pool[t] = pool.TryGetValue(t, out var n) ? n + 1 : 1;
            }
            int colorless = 0;
            foreach (var g in cost.GroupBy(c => c))
            {
                if (g.Key == "Colorless") { colorless += g.Count(); continue; }
                int need = g.Count();
                int have = pool.TryGetValue(g.Key, out var h) ? h : 0;
                int use = Math.Min(have, need);
                pool[g.Key] = have - use;
                need -= use;
                if (need > wild) return false;
                wild -= need;
            }
            return pool.Values.Sum() + wild >= colorless;
        }

        /// <summary>How many more Energy this Pokémon needs for the attack (0 = ready).</summary>
        public static int EnergyShortfall(List<Card> energy, string[] cost, string extraType = null)
        {
            if (CanPay(energy, cost)) return 0;
            for (int extra = 1; extra <= 6; extra++)
            {
                var fake = new List<Card>(energy);
                foreach (var t in cost.Where(c => c != "Colorless").Concat(Enumerable.Repeat(extraType ?? "Colorless", extra)).Take(extra))
                    fake.Add(new Card(new CardData { supertype = "Energy", subtypes = new[] { "Basic" }, types = new[] { t }, name = t }, -1));
                if (CanPay(fake, cost)) return extra;
            }
            return 7;
        }

        // ------------------------------------------------------------------ actions

        async Task Execute(Player p, GameAction a)
        {
            switch (a.type)
            {
                case ActionType.PlayBasic:
                    p.hand.Remove(a.card);
                    p.bench.Add(NewSlot(p, a.card));
                    Log($"{p.name} puts {a.card.Name} onto the Bench.");
                    break;

                case ActionType.Evolve:
                    Evolve(p, a.target, a.card);
                    break;

                case ActionType.AttachEnergy:
                    p.hand.Remove(a.card);
                    a.target.energy.Add(a.card);
                    p.energyAttached = true;
                    p.energyAttachedCount++;
                    Log($"{p.name} attaches {a.card.Name} to {Where(p, a.target)}.");
                    break;

                case ActionType.AttachTool:
                    p.hand.Remove(a.card);
                    a.target.tool = a.card;
                    Log($"{p.name} attaches {a.card.Name} to {Where(p, a.target)}.");
                    if (!a.card.data.trainerFullyAutomated && !HasToolBonus(a.card.data))
                        Log($"  (Tool effect is not automated: {string.Join(" ", a.card.data.rules.Where(r => !r.StartsWith("You may attach")))})");
                    break;

                case ActionType.PlayTrainer:
                    p.trainersPlayed++;
                    await PlayTrainer(p, a.card);
                    break;

                case ActionType.Retreat:
                    await Retreat(p, a.target);
                    break;

                case ActionType.Attack:
                    p.attacksUsed++;
                    await Attack(p, a.attackIndex);
                    break;
            }
        }

        static bool HasToolBonus(CardData d) =>
            d.toolHpBonus != 0 || d.toolDamageBonus != 0 || d.toolDamageReduction != 0 || d.toolRetreatReduction != 0 || d.toolNoRetreat;

        public void Evolve(Player p, Slot s, Card c)
        {
            p.hand.Remove(c);
            string from = s.Name;
            s.stack.Add(c);
            s.evolvedTurn = turn;
            s.ClearConditions();
            s.ClearAttackEffects();
            p.evolutions++;
            Log($"{p.name} evolves {from} into {c.Name}!");
        }

        async Task PlayTrainer(Player p, Card c)
        {
            var d = c.data;
            p.hand.Remove(c);
            Log($"{p.name} plays {d.name}.");
            if (d.IsSupporter) p.supporterPlayed = true;
            if (d.IsStadium)
            {
                p.stadiumPlayed = true;
                if (stadium != null)
                {
                    players[stadium.owner].discard.Add(stadium);
                    Log($"{stadium.Name} is discarded.");
                }
                stadium = c;
                if (!d.trainerFullyAutomated)
                    Log($"  (Stadium effect is not automated - apply it by agreement: {string.Join(" ", d.rules.Where(r => !r.StartsWith("You may play only 1")))})");
                Changed();
                return;
            }
            p.discard.Add(c); // goes to discard once played; effects resolve now
            Changed();
            await Effects.RunTrainer(this, p, c);
        }

        async Task Retreat(Player p, Slot to)
        {
            var a = p.active;
            int cost = a.RetreatCost;
            if (cost > 0)
            {
                List<Card> pay;
                if (a.energy.Count == cost) pay = new List<Card>(a.energy);
                else
                    pay = await p.ctrl.ChooseCards(this, p, new CardChoice
                    {
                        prompt = $"Choose {cost} Energy to discard to retreat {a.Name}",
                        options = new List<Card>(a.energy), min = cost, max = cost, purpose = "retreatCost"
                    });
                if (pay.Count < cost) pay = a.energy.Take(cost).ToList();
                foreach (var e in pay.Take(cost))
                {
                    a.energy.Remove(e);
                    p.discard.Add(e);
                }
            }
            p.retreated = true;
            SwitchActive(p, to);
            Log($"{p.name} retreats {a.Name} and sends out {to.Name}.");
        }

        /// <summary>Swap the Active Pokémon with a Benched one (clears conditions/effects of the one leaving).</summary>
        public void SwitchActive(Player p, Slot benched)
        {
            var old = p.active;
            p.bench.Remove(benched);
            if (old != null)
            {
                old.ClearConditions();
                old.ClearAttackEffects();
                p.bench.Add(old);
            }
            p.active = benched;
        }

        async Task Attack(Player p, int index)
        {
            var att = p.active;
            var atk = att.Data.attacks[index];
            Log($"{att.Name} uses {atk.name}!");
            if (att.confused)
            {
                if (!Flip("Confusion"))
                {
                    att.damage += 30;
                    Log($"{att.Name} is Confused - the attack fails and it puts 3 damage counters on itself.");
                    return;
                }
            }
            await Effects.RunAttack(this, p, att, atk);
        }

        // ------------------------------------------------------------------ damage & knock outs

        /// <summary>Deal attack damage from attacker to a target, applying Weakness/Resistance when the target is Active.</summary>
        public int DealAttackDamage(Player attackerOwner, Slot attacker, Slot target, int amount, bool applyWR = true,
            bool ignoreResistance = false, bool ignoreDefenderEffects = false, bool isMainDamage = true)
        {
            var defOwner = players[target.owner];
            bool targetIsActive = target == defOwner.active;
            int dmg = amount;
            if (dmg <= 0) return 0;

            if (isMainDamage && attacker != null)
            {
                if (attacker.tool != null && attacker.tool.data.toolDamageBonus > 0 && targetIsActive)
                    dmg += attacker.tool.data.toolDamageBonus;
                if (attacker.attackLessTurn == turn) dmg -= attacker.attackLessAmount;
                if (attackerOwner.bonusDamageVsExTurn == turn && target.Data.IsEx && targetIsActive)
                    dmg += attackerOwner.bonusDamageVsExAmount;
            }

            if (applyWR && targetIsActive && attacker != null)
            {
                var types = attacker.Data.types;
                if (!string.IsNullOrEmpty(target.Data.weakness) && types.Contains(target.Data.weakness))
                {
                    var v = target.Data.weaknessValue ?? "×2";
                    if (v.StartsWith("+") && int.TryParse(v.Substring(1), out var plus)) dmg += plus;
                    else dmg *= 2;
                }
                if (!ignoreResistance && !string.IsNullOrEmpty(target.Data.resistance) && types.Contains(target.Data.resistance))
                {
                    var v = (target.Data.resistanceValue ?? "-30").Replace("−", "-");
                    dmg += int.TryParse(v, out var r) ? r : -30;
                }
            }

            if (!ignoreDefenderEffects && targetIsActive)
            {
                if (target.preventDamageTurn == turn) { Log($"{target.Name} is protected - no damage."); return 0; }
                if (target.reduceDamageTurn == turn) dmg -= target.reduceDamageAmount;
                if (target.tool != null) dmg -= target.tool.data.toolDamageReduction;
            }

            dmg = Math.Max(0, dmg);
            if (dmg > 0)
            {
                target.damage += dmg;
                if (attackerOwner != null && attackerOwner != defOwner) attackerOwner.maxDamageDealt = Math.Max(attackerOwner.maxDamageDealt, dmg);
                Log($"{target.Name} takes {dmg} damage ({Math.Max(0, target.Remaining)} HP left).");
            }
            return dmg;
        }

        public void PlaceDamageCounters(Slot target, int counters)
        {
            target.damage += counters * 10;
            Log($"{counters} damage counter(s) placed on {target.Name} ({Math.Max(0, target.Remaining)} HP left).");
        }

        public async Task CheckKnockOuts()
        {
            for (int loop = 0; loop < 5; loop++)
            {
                var kos = players.SelectMany(pl => pl.InPlay()).Where(s => s.MaxHp > 0 && s.damage >= s.MaxHp).ToList();
                if (kos.Count == 0) break;
                foreach (var s in kos)
                {
                    var owner = players[s.owner];
                    var taker = Opp(owner);
                    Log($"{s.Name} is Knocked Out!");
                    taker.knockOuts++;
                    if (s.Data.IsEx) taker.exKnockOuts++;
                    foreach (var c in s.AllCards()) owner.discard.Add(c);
                    if (owner.active == s) owner.active = null;
                    owner.bench.Remove(s);
                    owner.lastKoTurn = turn;
                    int n = Math.Min(s.Data.PrizeValue, taker.prizes.Count);
                    for (int i = 0; i < n; i++)
                    {
                        var prize = taker.prizes[taker.prizes.Count - 1];
                        taker.prizes.RemoveAt(taker.prizes.Count - 1);
                        taker.hand.Add(prize);
                    }
                    Log($"{taker.name} takes {n} Prize card(s) - {taker.prizes.Count} left.");
                }
                Changed();
                CheckWin();
                if (over) throw new GameOverException();

                foreach (var pl in players.OrderBy(x => x.index == current ? 1 : 0))
                    if (pl.active == null && pl.bench.Count > 0)
                    {
                        var s = await pl.ctrl.ChooseSlot(this, pl, new SlotChoice
                        {
                            prompt = "Choose your new Active Pokémon", options = new List<Slot>(pl.bench), purpose = "promote"
                        }) ?? pl.bench[0];
                        pl.bench.Remove(s);
                        pl.active = s;
                        Log($"{pl.name} sends out {s.Name}.");
                    }
                Changed();
            }
        }

        void CheckWin()
        {
            bool[] wins = new bool[2];
            var reasons = new string[2];
            foreach (var p in players)
            {
                var o = Opp(p);
                if (p.prizes.Count == 0) { wins[p.index] = true; reasons[p.index] = $"{p.name} took all of their Prize cards!"; }
                else if (o.active == null && o.bench.Count == 0) { wins[p.index] = true; reasons[p.index] = $"{o.name} has no Pokémon left in play."; }
            }
            if (wins[0] && wins[1])
            {
                // Both meet a win condition: the one who took all Prize cards wins; otherwise a draw.
                if (players[0].prizes.Count == 0 && players[1].prizes.Count != 0) EndGame(0, reasons[0]);
                else if (players[1].prizes.Count == 0 && players[0].prizes.Count != 0) EndGame(1, reasons[1]);
                else { over = isDraw = true; endReason = "Both players won at the same time - it's a draw!"; Log(endReason); }
            }
            else if (wins[0]) EndGame(0, reasons[0]);
            else if (wins[1]) EndGame(1, reasons[1]);
        }

        public void EndGame(int winnerIndex, string reason)
        {
            if (over) return;
            over = true;
            winner = winnerIndex;
            endReason = reason;
            Log(reason);
            Log($"{players[winnerIndex].name} wins the game!");
            Changed();
        }

        async Task PokemonCheckup()
        {
            foreach (var p in new[] { Cur, Opp(Cur) })
            {
                var s = p.active;
                if (s == null) continue;
                if (s.poisoned) { s.damage += s.poisonAmount; Log($"{s.Name} is hurt by Poison ({Math.Max(0, s.Remaining)} HP left)."); }
                if (s.burned)
                {
                    s.damage += 20;
                    Log($"{s.Name} is hurt by its Burn ({Math.Max(0, s.Remaining)} HP left).");
                    if (Flip($"{s.Name}'s Burn")) { s.burned = false; Log($"{s.Name} is no longer Burned."); }
                }
                if (s.asleep && Flip($"{s.Name} is Asleep")) { s.asleep = false; Log($"{s.Name} wakes up."); }
                if (s.paralyzed && p == Cur && turn > s.paralyzedTurn) { s.paralyzed = false; Log($"{s.Name} is no longer Paralyzed."); }
            }
            Changed();
            await CheckKnockOuts();
        }

        // ------------------------------------------------------------------ conditions

        public void ApplyCondition(Slot s, string cond)
        {
            switch (cond)
            {
                case "Asleep": s.asleep = true; s.paralyzed = s.confused = false; break;
                case "Paralyzed": s.paralyzed = true; s.asleep = s.confused = false; s.paralyzedTurn = turn; break;
                case "Confused": s.confused = true; s.asleep = s.paralyzed = false; break;
                case "Poisoned": s.poisoned = true; break;
                case "Burned": s.burned = true; break;
            }
            Log($"{s.Name} is now {cond}.");
        }
    }
}

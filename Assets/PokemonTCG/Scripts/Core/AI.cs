// Pokémon TCG - computer opponent (heuristic).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PTCG
{
    public enum Difficulty { Easy, Normal, Hard }

    public class AIController : IPlayerController
    {
        /// <summary>Pause between actions (ms) so a human can follow along. 0 for simulations.</summary>
        public int delayMs;
        public Difficulty difficulty;
        readonly Random rng;

        /// <summary>Chance per decision of a beginner's mistake (a random move, a weaker attack, ending the turn early).</summary>
        float MistakeChance => difficulty == Difficulty.Easy ? 0.4f : difficulty == Difficulty.Normal ? 0.1f : 0f;

        public AIController(int delayMs = 0, int seed = -1, Difficulty difficulty = Difficulty.Normal)
        {
            this.delayMs = delayMs;
            this.difficulty = difficulty;
            rng = seed >= 0 ? new Random(seed) : new Random();
        }

        bool Slip() => rng.NextDouble() < MistakeChance;

        async Task Pause(Game g, int ms)
        {
            if (delayMs > 0 && ms > 0) await Task.Delay(ms);
            if (g.aborted) throw new OperationCanceledException();
        }

        // ------------------------------------------------------------------ main decision

        public async Task<GameAction> ChooseAction(Game g, Player me, List<GameAction> legal)
        {
            await Pause(g, delayMs);

            // easier opponents sometimes play a random move or end the turn before doing everything
            if (Slip())
            {
                var setup = legal.Where(a => a.type != ActionType.Attack && a.type != ActionType.EndTurn && Score(g, me, a) > 0).ToList();
                if (difficulty == Difficulty.Easy && rng.NextDouble() < 0.3) return legal.First(a => a.type == ActionType.EndTurn);
                if (setup.Count > 0 && rng.NextDouble() < 0.5) return setup[rng.Next(setup.Count)];
                var attacks = legal.Where(a => a.type == ActionType.Attack).ToList();
                if (attacks.Count > 0) return attacks[rng.Next(attacks.Count)];
            }

            GameAction best = null;
            float bestScore = 0;
            foreach (var a in legal)
            {
                if (a.type == ActionType.Attack || a.type == ActionType.EndTurn) continue;
                float s = Score(g, me, a);
                if (s > bestScore) { bestScore = s; best = a; }
            }
            if (difficulty == Difficulty.Hard && best != null && best.type != ActionType.Evolve && best.type != ActionType.AttachEnergy
                && best.type != ActionType.PlayTrainer)
            {
                // a strong player takes a sure Knock Out before spending resources on the Bench
                var ko = legal.Where(a => a.type == ActionType.Attack)
                    .FirstOrDefault(a => g.Opp(me).active != null && EstimateAttack(g, me, me.active, a.attackIndex, g.Opp(me).active) >= 500);
                if (ko != null && me.bench.Count >= 2) return ko;
            }
            if (best != null && bestScore >= 20) return best;

            // Attack with the best attack, if any.
            GameAction bestAtk = null;
            float bestDmg = -1;
            foreach (var a in legal.Where(a => a.type == ActionType.Attack))
            {
                float d = EstimateAttack(g, me, me.active, a.attackIndex, g.Opp(me).active);
                if (d > bestDmg) { bestDmg = d; bestAtk = a; }
            }
            if (bestAtk != null && bestDmg > 0) return bestAtk;
            if (bestAtk != null && bestDmg == 0 && legal.Count(l => l.type == ActionType.Attack) > 0)
            {
                // a non-damaging attack with an effect (draw, search, status …) is still better than nothing
                var fx = legal.Where(l => l.type == ActionType.Attack)
                    .FirstOrDefault(l => me.active.Data.attacks[l.attackIndex].ops?.Any(o => o.k != Effects.K.Manual) == true);
                if (fx != null) return fx;
            }
            return legal.First(a => a.type == ActionType.EndTurn);
        }

        float Score(Game g, Player me, GameAction a)
        {
            var opp = g.Opp(me);
            var d = a.card?.data;
            switch (a.type)
            {
                case ActionType.Evolve:
                    return 100 + (a.target == me.active ? 5 : 0);

                case ActionType.PlayBasic:
                {
                    if (me.bench.Count >= 5) return 0;
                    bool partOfLine = me.hand.Concat(me.deck).Any(c => c.data.evolvesFrom == d.name);
                    if (me.bench.Count < 3) return 70 + (partOfLine ? 5 : 0);
                    if (me.bench.Count < 4) return partOfLine || d.IsEx ? 45 : 25;
                    return partOfLine ? 22 : 0;
                }

                case ActionType.AttachEnergy:
                    return AttachScore(g, me, a.card, a.target);

                case ActionType.AttachTool:
                    if (!d.trainerFullyAutomated) return 0;
                    if (d.toolHpBonus > 0 || d.toolDamageReduction > 0) return a.target == me.active ? 40 : 24;
                    if (d.toolDamageBonus > 0) return a.target == me.active ? 42 : 0;
                    if (d.toolNoRetreat || d.toolRetreatReduction > 0) return a.target == me.active && me.active.RetreatCost > 0 ? 30 : 0;
                    return 0;

                case ActionType.Retreat:
                {
                    var act = me.active;
                    if (act == null) return 0;
                    bool activeCanAttack = act.Data.attacks.Select((x, i) => i).Any(i => g.CanUseAttack(act, i) && EstimateAttack(g, me, act, i, opp.active) > 0);
                    bool targetCanAttack = a.target.Data.attacks.Any(x => Game.CanPay(a.target.energy, x.cost));
                    float targetDmg = targetCanAttack ? a.target.Data.attacks.Where(x => Game.CanPay(a.target.energy, x.cost)).Max(x => (float)x.baseDamage) : 0;
                    bool stuck = act.asleep || act.paralyzed || act.confused;
                    bool dying = opp.active != null && act.Remaining <= BestOppDamage(g, opp, act) && act.Data.PrizeValue > 1;
                    if (!activeCanAttack && targetCanAttack) return 62 + targetDmg / 10;
                    if (dying && a.target.Remaining > act.Remaining && act.energy.Count - act.RetreatCost >= 0 && act.RetreatCost <= 1) return 35;
                    if (stuck && targetCanAttack) return 50;
                    return 0;
                }

                case ActionType.PlayTrainer:
                    return TrainerScore(g, me, a.card);
            }
            return 0;
        }

        float TrainerScore(Game g, Player me, Card card)
        {
            var d = card.data;
            var opp = g.Opp(me);
            if (d.IsStadium) return g.stadium == null ? 21 : 0;
            if (!d.trainerFullyAutomated || d.trainerOps == null) return 0;
            float s = 0;
            int handOthers = me.hand.Count - 1;
            foreach (var o in d.trainerOps)
            {
                switch (o.k)
                {
                    case Effects.K.RareCandy: s += 95; break;
                    case Effects.K.Draw: s += handOthers <= 3 ? 75 : handOthers <= 6 ? 45 : 20; break;
                    case Effects.K.DrawUntil: s += o.n - handOthers >= 3 ? 70 : o.n - handOthers > 0 ? 30 : -50; break;
                    case Effects.K.DiscardHandDraw: s += handOthers <= 2 ? 78 : handOthers <= 4 ? 50 : 15; break;
                    case Effects.K.ShuffleHandIntoDeck: s += handOthers <= 3 ? 40 : 5; break;
                    case Effects.K.IonoShuffle: s += (me.prizes.Count >= handOthers + 2 ? 60 : 10) + (opp.hand.Count > opp.prizes.Count + 2 ? 20 : 0); break;
                    case Effects.K.EachShuffleDraw: s += handOthers <= o.n - 2 ? 55 : 5; break;
                    case Effects.K.Search:
                        if (o.dest == "bench") s += me.bench.Count < 4 && me.deck.Any(c => o.filter(c.data) && c.data.IsBasicPokemon) ? 80 : 0;
                        else if (o.s != null && o.s.Contains("Energy")) s += NeedsEnergy(g, me) ? 50 : 10;
                        else s += me.deck.Any(c => o.filter(c.data) && WantInHand(g, me, c)) ? 65 : 5;
                        break;
                    case Effects.K.Gust:
                    {
                        if (me.active == null || g.IsFirstTurnOfGame(me)) return 0;
                        float best = BestOwnDamage(g, me, null);
                        bool koTarget = opp.bench.Any(b => b.Remaining <= best && b.Data.PrizeValue >= 1);
                        s += koTarget ? 90 : 0;
                        if (!koTarget) return 0;
                        break;
                    }
                    case Effects.K.SwitchOwnActive:
                    {
                        var act = me.active;
                        bool activeReady = act != null && act.Data.attacks.Any(x => Game.CanPay(act.energy, x.cost)) && !act.asleep && !act.paralyzed;
                        bool benchReady = me.bench.Any(b => b.Data.attacks.Any(x => Game.CanPay(b.energy, x.cost)));
                        s += !activeReady && benchReady ? 72 : act != null && (act.asleep || act.paralyzed) && benchReady ? 60 : -100;
                        break;
                    }
                    case Effects.K.HealOneOwn:
                        s += me.InPlay().Any(x => x.damage >= Math.Min(o.n, 60)) ? 52 : -100;
                        break;
                    case Effects.K.FromDiscardToHand: s += 35; break;
                    case Effects.K.ShuffleFromDiscardToDeck: s += me.deck.Count < 15 ? 30 : 5; break;
                    case Effects.K.AttachFromDiscard: s += NeedsEnergy(g, me) ? 60 : 15; break;
                    case Effects.K.DiscardEnergyOppActive: s += opp.active != null && opp.active.energy.Count > 0 ? 40 : -100; break;
                    case Effects.K.CostDiscardFromHand: s -= JunkCount(g, me, card) >= o.n ? 5 : 40; break;
                    case Effects.K.OppShuffleDraw: s += opp.hand.Count > o.n + 2 ? 30 : -30; break;
                    case Effects.K.TurnEnds: s -= 60; break;
                    case Effects.K.BonusVsEx: s += opp.active != null && opp.active.Data.IsEx ? 30 : -100; break;
                    case Effects.K.MillSelf: s -= 5; break;
                }
            }
            return s;
        }

        int JunkCount(Game g, Player me, Card except)
        {
            int n = 0;
            foreach (var c in me.hand.Where(c => c != except))
                if (!WantInHand(g, me, c)) n++;
            return n;
        }

        bool NeedsEnergy(Game g, Player me) =>
            me.InPlay().Any(s => s.Data.attacks.Length > 0 && s.Data.attacks.All(x => !Game.CanPay(s.energy, x.cost)));

        bool WantInHand(Game g, Player me, Card c)
        {
            var d = c.data;
            if (d.IsEvolution) return me.InPlay().Any(s => s.Name == d.evolvesFrom) || me.hand.Any(h => h.Name == d.evolvesFrom);
            if (d.IsBasicPokemon) return me.bench.Count < 4;
            if (d.IsEnergy) return NeedsEnergy(g, me);
            if (d.IsTrainer) return d.trainerFullyAutomated;
            return false;
        }

        float AttachScore(Game g, Player me, Card energy, Slot target)
        {
            var e = energy.data;
            float best = 0;
            foreach (var atk in target.Data.attacks)
            {
                int before = Game.EnergyShortfall(target.energy, atk.cost);
                if (before == 0) continue;
                var after = new List<Card>(target.energy) { energy };
                int now = Game.EnergyShortfall(after, atk.cost);
                if (now < before)
                {
                    float v = 40 + atk.baseDamage / 10f + (now == 0 ? 15 : 0);
                    best = Math.Max(best, v);
                }
            }
            if (best == 0)
            {
                // evolution-to-be: look at what it may evolve into
                var evo = me.hand.Concat(me.deck).Select(c => c.data).FirstOrDefault(c => c.evolvesFrom == target.Name);
                if (evo != null)
                    foreach (var atk in evo.attacks)
                        if (Game.EnergyShortfall(new List<Card>(target.energy) { energy }, atk.cost) < Game.EnergyShortfall(target.energy, atk.cost))
                            best = Math.Max(best, 35 + atk.baseDamage / 15f);
            }
            if (best == 0) best = target == me.active ? 21 : 0;
            if (target == me.active) best += 6;
            return best;
        }

        // ------------------------------------------------------------------ damage estimates

        public static float EstimateAttack(Game g, Player me, Slot att, int idx, Slot def)
        {
            if (att == null || def == null) return 0;
            var a = att.Data.attacks[idx];
            float dmg = a.baseDamage;
            bool nothingOnTails = false;
            if (a.ops != null)
                foreach (var o in a.ops)
                {
                    switch (o.k)
                    {
                        case Effects.K.Nothing when o.cond == Effects.Cond.IfTails: nothingOnTails = true; break;
                        case Effects.K.MoreDamage:
                            if (o.cond == Effects.Cond.IfHeads) dmg += o.n * 0.5f;
                            else if (o.cond == Effects.Cond.IfOppEx) dmg += def.Data.IsEx ? o.n : 0;
                            else if (o.cond == Effects.Cond.IfOppDamaged) dmg += def.damage > 0 ? o.n : 0;
                            else if (o.cond == Effects.Cond.IfSelfDamaged) dmg += att.damage > 0 ? o.n : 0;
                            else if (o.cond == Effects.Cond.Always) dmg += o.n;
                            break;
                        case Effects.K.DamagePerHeads: dmg = o.n * (a.ops.FirstOrDefault(x => x.k == Effects.K.FlipCoins)?.n ?? 2) * 0.5f; break;
                        case Effects.K.MorePerHeads: dmg += o.n * 1f; break;
                        case Effects.K.MorePer: dmg += o.n * Per(g, me, att, def, o); break;
                        case Effects.K.DamagePer: dmg = o.n * Per(g, me, att, def, o); break;
                        case Effects.K.DamageOneOpp: dmg = Math.Max(dmg, o.n); break;
                        case Effects.K.Status: dmg += 8; break;
                    }
                }
            if (nothingOnTails) dmg *= 0.5f;
            if (dmg > 0 && def.Data.weakness != "" && att.Data.types.Contains(def.Data.weakness)) dmg *= 2;
            if (dmg > 0 && def.Data.resistance != "" && att.Data.types.Contains(def.Data.resistance)) dmg -= 30;
            if (def.preventDamageTurn == g.turn) dmg = 0;
            if (def.reduceDamageTurn == g.turn) dmg -= def.reduceDamageAmount;
            dmg = Math.Max(0, dmg);
            // KO bonus
            if (dmg >= def.Remaining) dmg += 500 * def.Data.PrizeValue;
            return dmg;
        }

        static float Per(Game g, Player me, Slot att, Slot def, Effects.Op o)
        {
            var opp = g.Opp(me);
            switch (o.s)
            {
                case "selfEnergy": return o.condArg == null ? att.energy.Count : att.energy.Count(e => e.data.ProvidedEnergy == o.condArg);
                case "oppEnergy": return def.energy.Count;
                case "allOwnEnergy": return me.InPlay().Sum(s => s.energy.Count);
                case "selfCounters": return att.damage / 10f;
                case "oppCounters": return def.damage / 10f;
                case "ownBench": return me.bench.Count;
                case "oppBench": return opp.bench.Count;
                case "allBench": return me.bench.Count + opp.bench.Count;
                case "oppPrizesTaken": return opp.PrizesTaken;
                case "myPrizesTaken": return me.PrizesTaken;
                case "discarded": return att.energy.Count;
                case "oppHand": return opp.hand.Count;
                case "myHand": return me.hand.Count;
            }
            return 1;
        }

        static float BestOwnDamage(Game g, Player me, Slot def)
        {
            var act = me.active;
            if (act == null) return 0;
            float best = 0;
            for (int i = 0; i < act.Data.attacks.Length; i++)
                if (Game.CanPay(act.energy, act.Data.attacks[i].cost))
                    best = Math.Max(best, act.Data.attacks[i].baseDamage);
            return best;
        }

        static float BestOppDamage(Game g, Player opp, Slot target)
        {
            var act = opp.active;
            if (act == null) return 0;
            float best = 0;
            foreach (var a in act.Data.attacks)
                if (Game.EnergyShortfall(act.energy, a.cost) <= 1)
                {
                    float d = a.baseDamage;
                    if (target.Data.weakness != "" && act.Data.types.Contains(target.Data.weakness)) d *= 2;
                    best = Math.Max(best, d);
                }
            return best;
        }

        // ------------------------------------------------------------------ choices

        public async Task<List<Card>> ChooseCards(Game g, Player me, CardChoice ch)
        {
            await Pause(g, delayMs / 3);
            var opts = ch.options;
            int max = ch.max, min = ch.min;
            IEnumerable<Card> ordered;
            switch (ch.purpose)
            {
                case "setupActive":
                    ordered = opts.OrderByDescending(c => SetupActiveScore(me, c));
                    return ordered.Take(1).ToList();
                case "setupBench":
                    return opts.Take(max).ToList();
                case "retreatCost":
                case "discardOwnEnergy":
                {
                    var act = me.active;
                    ordered = opts.OrderBy(e => act != null && act.Data.attacks.Any(a => a.cost.Contains(e.data.ProvidedEnergy)) ? 1 : 0)
                                  .ThenBy(e => e.data.IsSpecialEnergy ? 1 : 0);
                    return ordered.Take(Math.Max(min, ch.purpose == "discardOwnEnergy" ? min : max)).ToList();
                }
                case "discardCost":
                    ordered = opts.OrderBy(c => WantInHand(g, me, c) ? 1 : 0).ThenBy(c => c.data.IsEnergy ? 0 : 1);
                    return ordered.Take(min).ToList();
                case "rareCandyStage2":
                    return opts.OrderByDescending(c => c.data.hp).Take(1).ToList();
                default:
                    if (ch.purpose.StartsWith("search") || ch.purpose == "fromDiscard" || ch.purpose == "attachFromDiscard")
                    {
                        ordered = opts.OrderByDescending(c => CardValue(g, me, c) + rng.NextDouble());
                        return ordered.Take(max).ToList();
                    }
                    return opts.OrderBy(_ => rng.Next()).Take(Math.Max(min, Math.Min(max, opts.Count))).ToList();
            }
        }

        float SetupActiveScore(Player me, Card c)
        {
            var d = c.data;
            float s = d.hp / 10f;
            int cheapest = d.attacks.Length == 0 ? 9 : d.attacks.Min(a => a.cost.Length);
            s += (4 - cheapest) * 4;
            if (d.IsEx) s -= 6; // don't expose 2-prize Pokémon first
            if (me.hand.Concat(me.deck).Any(x => x.data.evolvesFrom == d.name)) s -= 4; // keep evolvers safe on the bench
            s += d.retreat <= 1 ? 3 : 0;
            return s;
        }

        float CardValue(Game g, Player me, Card c)
        {
            var d = c.data;
            if (d.IsEvolution)
                return me.InPlay().Any(s => s.Name == d.evolvesFrom) ? 50 + d.hp / 10f : me.hand.Any(h => h.Name == d.evolvesFrom) ? 30 : 8;
            if (d.IsBasicPokemon)
            {
                bool evolves = me.deck.Concat(me.hand).Any(x => x.data.evolvesFrom == d.name);
                return (me.bench.Count < 4 ? 40 : 10) + (evolves ? 8 : 0) + Decks.AttackerScore(d, d.MainType) / 5f;
            }
            if (d.IsEnergy) return NeedsEnergy(g, me) ? 35 : 12;
            if (d.IsSupporter) return d.trainerFullyAutomated ? 30 : 2;
            if (d.IsTrainer) return d.trainerFullyAutomated ? 20 : 1;
            return 5;
        }

        public async Task<Slot> ChooseSlot(Game g, Player me, SlotChoice ch)
        {
            await Pause(g, delayMs / 3);
            var opts = ch.options;
            var opp = g.Opp(me);
            switch (ch.purpose)
            {
                case "promote":
                case "switchOwn":
                    return opts.OrderByDescending(s => ReadyScore(g, me, s, opp.active)).First();
                case "gust":
                {
                    float best = BestOwnDamage(g, me, null);
                    return opts.OrderByDescending(s => (s.Remaining <= best ? 1000 * s.Data.PrizeValue : 0) - s.Remaining).First();
                }
                case "damageOpp":
                case "benchDamage":
                case "placeCounters":
                    return opts.OrderByDescending(s => (s.Remaining <= 30 ? 500 : 0) + s.Data.PrizeValue * 50 - s.Remaining / 10f + s.damage / 10f).First();
                case "heal":
                    return opts.OrderByDescending(s => s.damage + (s == me.active ? 20 : 0)).First();
                case "attachEnergy":
                    return opts.OrderByDescending(s => s.Data.attacks.Length == 0 ? 0 : s.Data.attacks.Max(a => Game.EnergyShortfall(s.energy, a.cost) > 0 ? 10 + a.baseDamage / 10f : 0) + (s == me.active ? 5 : 0)).First();
                case "ownBenchDamage":
                    return opts.OrderByDescending(s => s.Remaining).First();
                default:
                    return ch.optional ? null : opts.First();
            }
        }

        float ReadyScore(Game g, Player me, Slot s, Slot def)
        {
            float best = 0;
            for (int i = 0; i < s.Data.attacks.Length; i++)
                if (Game.CanPay(s.energy, s.Data.attacks[i].cost))
                    best = Math.Max(best, def != null ? EstimateAttack(g, me, s, i, def) : s.Data.attacks[i].baseDamage);
            return best + s.Remaining / 10f + s.energy.Count * 5;
        }

        public async Task<int> ChooseOption(Game g, Player me, string prompt, List<string> options, string purpose)
        {
            await Pause(g, delayMs / 3);
            switch (purpose)
            {
                case "first": return 0;
                case "mulliganDraw": return options.Count - 1;
                case "discardStadium": return g.stadium != null && g.stadium.owner != me.index ? 0 : 1;
            }
            return 0;
        }
    }
}

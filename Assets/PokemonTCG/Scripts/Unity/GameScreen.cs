// The battle board: you vs the computer.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public class GameScreen : MonoBehaviour
    {
        // layout (reference resolution 1920x1080)
        const float BoardW = 1480, SideX = 1490, SideW = 420;
        const float ActiveW = 130, ActiveH = 181, BenchW = 100, BenchH = 139, HandW = 124, HandH = 173;

        App app;
        CardDatabase db;
        DeckList myDeck, oppDeck;
        int aiDelay;
        MatchInfo info;

        public Game game;
        Player me, opp;
        HumanController human;
        AIController leftAi, rightAi;

        RectTransform board, sidebar;
        RectTransform oppInfo, oppBench, oppActive, oppPrizes, oppPiles, myActive, myBench, myPrizes, myPiles, middle, handContent, stadiumArea;
        Text oppInfoText, myInfoText, bannerText, coinText, logText, inspectorText;
        RectTransform inspectorContent;
        RawImage inspectorArt;
        RectTransform inspectorCardHolder;
        ScrollRect logScroll, inspectorScroll;
        Button endTurnButton;
        RectTransform overlay; // modal / popup layer over the board
        float coinTimer;
        bool dirty, logDirty, scrollLogNextFrame;
        readonly List<string> logLines = new List<string>();

        public static GameScreen Create(App app, Transform parent, DeckList mine, DeckList theirs, MatchInfo info)
        {
            var root = UIKit.Rect(parent, "GameScreen").Stretch();
            var s = root.gameObject.AddComponent<GameScreen>();
            s.app = app;
            s.db = CardLibrary.Instance.db;
            s.myDeck = mine;
            s.oppDeck = theirs;
            s.info = info ?? new MatchInfo();
            s.aiDelay = s.info.aiDelay;
            if (string.IsNullOrEmpty(s.info.deckType)) s.info.deckType = Decks.MainType(s.db, mine);
            if (mine.collectionOnly && Decks.CollectionProblems(s.db, mine, CollectionStore.Data).Count == 0) s.info.collectionDeck = true;
            s.Build(root);
            s.StartGame();
            return s;
        }

        // ------------------------------------------------------------------ static layout

        void Build(RectTransform root)
        {
            // the shared starfield, darkened a little so the cards stand out
            UIKit.Background(root, new Color32(16, 58, 52, 255));
            var shade = UIKit.Box(root, "Shade", new Color(0.02f, 0.04f, 0.08f, 0.38f), null);
            shade.sprite = null;
            shade.raycastTarget = false;
            shade.rectTransform.Stretch();

            board = UIKit.Rect(root, "Board").Place(0, 0, BoardW, 1080);
            sidebar = UIKit.Rect(root, "Sidebar").Place(SideX, 0, SideW, 1080);

            // zones
            // Vertical budget (1080): opp info 4-34 · opp bench 46-204 · opp active 214-414 · banner 418-458 ·
            // my active 470-670 · my bench 680-838 · my info 842-866 · hand 870-1074
            var oppZone = UIKit.Box(board, "OppZone", new Color(0.02f, 0.10f, 0.16f, 0.55f));
            oppZone.rectTransform.Place(10, 36, BoardW - 20, 380);
            var myZone = UIKit.Box(board, "MyZone", new Color(0.02f, 0.10f, 0.16f, 0.55f));
            myZone.rectTransform.Place(10, 460, BoardW - 20, 380);

            oppInfoText = UIKit.Label(board, "", 20, UIKit.Text);
            oppInfoText.rectTransform.Place(20, 4, BoardW - 40, 30);
            oppBench = UIKit.Rect(board, "OppBench").Place(0, 38, BoardW, 170);
            oppActive = UIKit.Rect(board, "OppActive").Place(0, 206, BoardW, 210);
            oppPrizes = UIKit.Rect(board, "OppPrizes").Place(40, 210, 160, 206);
            oppPiles = UIKit.Rect(board, "OppPiles").Place(BoardW - 300, 206, 280, 206);

            middle = UIKit.Rect(board, "Middle").Place(0, 418, BoardW, 40);
            bannerText = UIKit.Label(middle, "", 24, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            bannerText.rectTransform.Stretch(280, 0, 280, 0);
            stadiumArea = UIKit.Rect(board, "Stadium").Place(870, 300, 220, 90);

            myActive = UIKit.Rect(board, "MyActive").Place(0, 462, BoardW, 210);
            myPrizes = UIKit.Rect(board, "MyPrizes").Place(40, 466, 160, 206);
            myPiles = UIKit.Rect(board, "MyPiles").Place(BoardW - 300, 462, 280, 206);
            myBench = UIKit.Rect(board, "MyBench").Place(0, 672, BoardW, 170);

            myInfoText = UIKit.Label(board, "", 18, UIKit.TextDim);
            myInfoText.rectTransform.Place(20, 842, BoardW - 40, 24);

            UIKit.MakeScroll(board, false, out handContent, new Color(0, 0, 0, 0.3f)).GetComponent<RectTransform>().Place(10, 870, BoardW - 20, 204);
            var hl = UIKit.HList(handContent, 8, 6);
            hl.childAlignment = TextAnchor.MiddleCenter;

            coinText = UIKit.Label(board, "", 64, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            coinText.rectTransform.Place(BoardW / 2 - 300, 400, 600, 120);
            var outline = coinText.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(3, -3);

            // sidebar: inspector, buttons, log
            // sidebar: dark glass with a glowing teal edge
            var sbg = UIKit.Box(sidebar, "SidebarBg", new Color(0.03f, 0.09f, 0.14f, 0.88f), null);
            sbg.sprite = null;
            sbg.rectTransform.Stretch();
            var edge = UIKit.Box(sidebar, "Edge", new Color(0.35f, 0.85f, 0.95f, 0.75f), null);
            edge.sprite = null;
            edge.raycastTarget = false;
            edge.rectTransform.Place(0, 0, 3, 1080);
            var edgeGlow = Fx.Raw(sidebar, "EdgeGlow", Fx.Glow, new Color(0.3f, 0.8f, 1f, 0.18f));
            edgeGlow.rectTransform.PlaceCenter(0, 540, 60, 1300);
            inspectorCardHolder = UIKit.Rect(sidebar, "InspectorCard").Place(90, 10, 240, 334);
            var stats = UIKit.MakeScroll(sidebar, true, out var statsContent, new Color(0, 0, 0, 0.2f));
            stats.GetComponent<RectTransform>().Place(258, 10, SideW - 268, 334);
            UIKit.VList(statsContent, 0, 4);
            var statsHint = UIKit.Label(statsContent, "Hover over a card to see it here.\nRight-click any card to enlarge it.", 15, UIKit.TextDim);
            statsHint.Layout(-1, 120);
            var ins = UIKit.MakeScroll(sidebar, true, out var insContent, new Color(0, 0, 0, 0.25f));
            inspectorScroll = ins;
            ins.GetComponent<RectTransform>().Place(10, 350, SideW - 20, 300);
            UIKit.VList(insContent, 2, 6);
            inspectorContent = insContent;
            inspectorText = UIKit.Label(insContent, "", 17, UIKit.Text, TextAnchor.UpperLeft);
            inspectorText.verticalOverflow = VerticalWrapMode.Overflow;
            stats.gameObject.SetActive(false); // the inspector text box below is enough; keep layout simple

            endTurnButton = UIKit.MakeButton(sidebar, info.spectate ? "Skip to result" : "End Turn", OnEndTurn, UIKit.ButtonHot, 26);
            endTurnButton.GetComponent<RectTransform>().Place(10, 660, 260, 56);
            var menuButton = UIKit.MakeButton(sidebar, "Menu", OnMenu, UIKit.Button, 20);
            menuButton.GetComponent<RectTransform>().Place(280, 660, 130, 56);

            logScroll = UIKit.MakeScroll(sidebar, true, out var logContent, new Color(0, 0, 0, 0.35f));
            logScroll.GetComponent<RectTransform>().Place(10, 726, SideW - 20, 344);
            UIKit.VList(logContent, 0, 6);
            logText = UIKit.Label(logContent, "", 15, UIKit.Text, TextAnchor.LowerLeft);
            logText.verticalOverflow = VerticalWrapMode.Overflow;

            overlay = UIKit.Rect(root, "Overlay").Place(0, 0, BoardW, 1080);
        }

        // ------------------------------------------------------------------ game flow

        void StartGame()
        {
            game = new Game(db);
            human = new HumanController(this);
            var ai = rightAi = new AIController(aiDelay, -1, info.difficulty);
            IPlayerController left = human;
            if (info.spectate) left = leftAi = new AIController(aiDelay, -1, Difficulty.Normal);
            game.AddPlayer(0, info.spectate ? info.leftName : "You", left, Decks.Resolve(db, myDeck), myDeck.name);
            string oppName = !string.IsNullOrEmpty(info.rightName) ? info.rightName
                : info.mode == "gym" && info.gymIndex >= 0 ? Progress.Gyms[info.gymIndex].title : $"Computer ({info.difficulty})";
            game.AddPlayer(1, oppName, ai, Decks.Resolve(db, oppDeck), oppDeck.name);
            me = game.players[0];
            opp = game.players[1];
            info.configure?.Invoke(game);
            game.OnChanged += () => dirty = true;
            game.OnLog += line =>
            {
                // say who won the opening coin flip (when the computer wins, it chooses without asking you)
                if (!game.setupDone && !info.spectate)
                {
                    if (line.StartsWith("Coin flip (decides who goes first)")) humanWonFlip = line.EndsWith("HEADS");
                    else if (line.EndsWith(" goes first."))
                        setupNote = !humanWonFlip ? $"{opp.name} won the coin flip and goes first"
                            : line.StartsWith(me.name + " ") ? "You won the coin flip and go first" : "You won the coin flip and go second";
                }
                logLines.Add(line);
                if (logLines.Count > 250) logLines.RemoveRange(0, logLines.Count - 250);
                logDirty = true;
            };
            game.OnCoin += heads =>
            {
                coinText.text = heads ? "HEADS" : "TAILS";
                coinTimer = 1.2f;
            };
            dirty = true;
            RunGame();
        }

        async void RunGame()
        {
            try
            {
                await game.Run();
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Debug.LogException(e);
                game.Log("An error stopped the game: " + e.Message);
            }
            if (this == null || game.aborted) return;
            dirty = true;
            if (game.over) ShowGameOver();
        }

        void OnDestroy()
        {
            if (game != null) game.aborted = true;
            human?.CancelAll();
        }

        void Update()
        {
            if (coinTimer > 0)
            {
                coinTimer -= Time.unscaledDeltaTime;
                var c = coinText.color;
                c.a = Mathf.Clamp01(coinTimer / 0.4f);
                coinText.color = c;
                if (coinTimer <= 0) coinText.text = "";
            }
        }

        void LateUpdate()
        {
            if (dirty) { dirty = false; Rebuild(); }
            if (logDirty)
            {
                logDirty = false;
                logText.text = string.Join("\n", logLines.Skip(Math.Max(0, logLines.Count - 80)).Select(FormatLog));
                scrollLogNextFrame = true;
                return;
            }
            if (scrollLogNextFrame)
            {
                scrollLogNextFrame = false;
                Canvas.ForceUpdateCanvases();
                logScroll.verticalNormalizedPosition = 0;
            }
        }

        static string FormatLog(string l)
        {
            if (l.StartsWith("- Turn")) return $"<color=#ffd257><b>{l}</b></color>";
            if (l.StartsWith("[!]")) return $"<color=#ff9a6a>{l}</color>";
            if (l.Contains("Knocked Out") || l.Contains("wins the game")) return $"<b>{l}</b>";
            return l;
        }

        void OnEndTurn()
        {
            if (info.spectate)
            {
                // spectators can't end turns: this button skips ahead to the result
                if (leftAi != null) leftAi.delayMs = 0;
                if (rightAi != null) rightAi.delayMs = 0;
                endTurnButton.interactable = false;
                return;
            }
            var end = human.pending?.FirstOrDefault(a => a.type == ActionType.EndTurn);
            if (end != null) human.Resolve(end);
        }

        /// <summary>Android Back button: opens the game menu (resume / leave).</summary>
        public void OpenMenu() => OnMenu();

        void OnMenu()
        {
            ShowOptions("Game menu", new List<string> { "Resume", info.spectate ? "Leave (a bet on this game is lost)" : "Concede and return to menu" }, false).ContinueWith(t =>
            {
                if (t.Result == 1) app.ShowMainMenu();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // ------------------------------------------------------------------ board rendering

        void Rebuild()
        {
            if (game == null || me == null) return;
            bool myTurn = game.Cur == me && !game.over;
            var pending = human.pending;

            oppInfoText.text = $"<b>{opp.name}</b> ({opp.deckName})   Hand: {opp.hand.Count}   Deck: {opp.deck.Count}   Discard: {opp.discard.Count}   Prizes left: {opp.prizes.Count}";
            myInfoText.text = $"<b>{me.name}</b> ({me.deckName})   Deck: {me.deck.Count}   Discard: {me.discard.Count}   Prizes left: {me.prizes.Count}" +
                              (myTurn ? $"   |   Energy attached: {(me.energyAttached ? "yes" : "no")}   Supporter played: {(me.supporterPlayed ? "yes" : "no")}" : "");

            if (info.spectate)
                bannerText.text = game.over ? (game.isDraw ? "Draw" : $"{game.players[game.winner].name} wins!")
                    : !game.setupDone ? "Setting up…" : $"Turn {game.turn} - {game.Cur.name} is playing…";
            else if (game.over) bannerText.text = game.isDraw ? "Draw" : game.winner == 0 ? "You win!" : "You lose";
            else if (!game.setupDone) bannerText.text = "Setting up…" + (setupNote != null ? $"  {setupNote}." : "");
            else if (game.turn <= 1 && setupNote != null) bannerText.text = $"{setupNote}. " + (myTurn ? "Your turn: play cards from your hand, then end your turn" : "The computer is playing…");
            else if (myTurn && pending != null) bannerText.text = $"Turn {game.turn} - your turn: play cards from your hand, then attack or end your turn";
            else if (myTurn) bannerText.text = $"Turn {game.turn} - your turn";
            else bannerText.text = $"Turn {game.turn} - the computer is playing…";

            if (!info.spectate) endTurnButton.interactable = myTurn && pending != null;

            DrawRow(oppBench, opp.bench, BenchW, BenchH, false);
            DrawRow(oppActive, opp.active != null ? new List<Slot> { opp.active } : new List<Slot>(), ActiveW, ActiveH, false);
            DrawRow(myActive, me.active != null ? new List<Slot> { me.active } : new List<Slot>(), ActiveW, ActiveH, true);
            DrawRow(myBench, me.bench, BenchW, BenchH, true);
            DrawPrizes(oppPrizes, opp);
            DrawPrizes(myPrizes, me);
            DrawPiles(oppPiles, opp);
            DrawPiles(myPiles, me);
            DrawStadium();
            DrawHand(pending);
        }

        void DrawRow(RectTransform row, List<Slot> slots, float w, float h, bool mine)
        {
            UIKit.Clear(row);
            int max = row == oppBench || row == myBench ? 5 : 1;
            float gap = 22;
            float total = max * w + (max - 1) * gap;
            float x0 = (BoardW - total) / 2;
            for (int i = 0; i < max; i++)
            {
                float x = x0 + i * (w + gap);
                if (i >= slots.Count)
                {
                    var empty = UIKit.Box(row, "Empty", new Color(1, 1, 1, 0.06f), UIKit.RoundedSmall);
                    empty.rectTransform.Place(x, 8, w, h);
                    continue;
                }
                var s = slots[i];
                var v = CardView.Create(row, s.Data, w, h);
                v.Rect.Place(x, 8, w, h);
                v.card = s.Top;
                v.ShowSlot(s, w, h);
                if (mine && SlotHasActions(s)) v.SetHighlight(true);
                var ev = v.Events();
                ev.onEnter = () => Inspect(s.Data, s);
                ev.onRightClick = () => ShowZoom(s.Data);
                ev.onClick = () => OnSlotClicked(s, mine);
            }
        }

        bool SlotHasActions(Slot s)
        {
            var pending = human.pending;
            if (pending == null) return false;
            if (s == me.active) return pending.Any(a => a.type == ActionType.Attack || a.type == ActionType.Retreat);
            return pending.Any(a => a.type == ActionType.Retreat && a.target == s);
        }

        void DrawPrizes(RectTransform area, Player p)
        {
            UIKit.Clear(area);
            var label = UIKit.Label(area, "Prizes", 15, UIKit.TextDim, TextAnchor.MiddleCenter);
            label.rectTransform.Place(0, 0, 150, 18);
            for (int i = 0; i < p.prizes.Count; i++)
            {
                var v = CardView.Create(area, null, 44, 61, true);
                v.Rect.Place((i % 3) * 50, 22 + (i / 3) * 68, 44, 61);
            }
        }

        void DrawPiles(RectTransform area, Player p)
        {
            UIKit.Clear(area);
            // deck
            if (p.deck.Count > 0)
            {
                var d = CardView.Create(area, null, 110, 153, true);
                d.Rect.Place(10, 20, 110, 153);
            }
            var dl = UIKit.Label(area, $"Deck: {p.deck.Count}", 16, UIKit.Text, TextAnchor.MiddleCenter);
            dl.rectTransform.Place(10, 176, 110, 22);
            // discard
            if (p.discard.Count > 0)
            {
                var top = p.discard[p.discard.Count - 1];
                var v = CardView.Create(area, top.data, 110, 153);
                v.Rect.Place(150, 20, 110, 153);
                var ev = v.Events();
                ev.onEnter = () => Inspect(top.data, null);
                ev.onClick = () => ShowCardList($"{(p == me ? "Your" : "Opponent's")} discard pile ({p.discard.Count})", p.discard);
                ev.onRightClick = () => ShowZoom(top.data);
            }
            else
            {
                var empty = UIKit.Box(area, "EmptyDiscard", new Color(1, 1, 1, 0.06f), UIKit.RoundedSmall);
                empty.rectTransform.Place(150, 20, 110, 153);
            }
            var xl = UIKit.Label(area, $"Discard: {p.discard.Count}", 16, UIKit.Text, TextAnchor.MiddleCenter);
            xl.rectTransform.Place(150, 176, 110, 22);
        }

        void DrawStadium()
        {
            UIKit.Clear(stadiumArea);
            if (game.stadium == null) return;
            var st = game.stadium;
            var v = CardView.Create(stadiumArea, st.data, 60, 84);
            v.Rect.Place(0, 2, 60, 84);
            var ev = v.Events();
            ev.onEnter = () => Inspect(st.data, null);
            ev.onRightClick = () => ShowZoom(st.data);
            var t = UIKit.Label(stadiumArea, "Stadium:\n" + st.Name, 15, UIKit.Text);
            t.rectTransform.Place(66, 2, 190, 84);
        }

        void DrawHand(List<GameAction> pending)
        {
            UIKit.Clear(handContent);
            foreach (var c in me.hand)
            {
                var card = c;
                var v = CardView.Create(handContent, c.data, HandW, HandH);
                v.Layout(HandW, HandH);
                v.card = c;
                bool playable = pending != null && pending.Any(a => a.card == c);
                if (playable) v.SetHighlight(true);
                else if (pending != null) v.SetDim(true);
                var ev = v.Events();
                ev.onEnter = () => Inspect(card.data, null);
                ev.onRightClick = () => ShowZoom(card.data);
                ev.onClick = () => OnHandCardClicked(card);
            }
        }

        // ------------------------------------------------------------------ inspector

        void Inspect(CardData d, Slot s)
        {
            if (d == null) return;
            UIKit.Clear(inspectorCardHolder);
            var v = CardView.Create(inspectorCardHolder, d, 240, 334);
            v.Rect.Place(0, 0, 240, 334);
            v.Events().onRightClick = () => ShowZoom(d);
            UIKit.Clear(inspectorContent);
            DescribeInto(inspectorContent, d, s, 17);
            inspectorScroll.verticalNormalizedPosition = 1;
        }

        public static string Describe(CardData d, Slot s)
        {
            var sb = new StringBuilder();
            sb.Append($"<b><size=21>{d.name}</size></b>");
            if (d.IsPokemon) sb.Append($"   <b>HP {d.hp}</b>  {Pips(d.types)}");
            sb.Append('\n');
            var sub = string.Join(" · ", d.subtypes);
            sb.Append($"<color=#a8b8c8>{d.supertype}{(sub != "" ? " - " + sub : "")}{(d.evolvesFrom != "" ? " (evolves from " + d.evolvesFrom + ")" : "")}</color>\n");
            if (s != null)
            {
                sb.Append($"<color=#ffb0a0>Damage: {s.damage}  ·  HP left: {Mathf.Max(0, s.Remaining)}/{s.MaxHp}</color>\n");
                if (s.energy.Count > 0) sb.Append($"Energy: {string.Join(", ", s.energy.Select(e => e.Name))}\n");
                if (s.tool != null) sb.Append($"Tool: {s.tool.Name}\n");
                if (s.HasCondition) sb.Append($"<color=#ff8ad0>Conditions: {s.ConditionText()}</color>\n");
            }
            if (d.IsPokemon)
            {
                foreach (var ab in d.abilities)
                    sb.Append($"\n<color=#ff7070><b>Ability: {ab.name}</b></color>\n{ab.text}\n<color=#ffb070><i>(Abilities are not automated - apply by hand.)</i></color>\n");
                foreach (var a in d.attacks)
                {
                    sb.Append($"\n{CostPips(a.cost)}  <b>{a.name}</b>  <b><color=#ffd257>{a.damage}</color></b>\n");
                    if (!string.IsNullOrEmpty(a.text)) sb.Append(a.text + "\n");
                    if (Effects.HasManual(a.ops)) sb.Append("<color=#ffb070><i>(Part of this effect is not automated.)</i></color>\n");
                }
                sb.Append($"\nWeakness: {(d.weakness != "" ? d.weakness + " " + d.weaknessValue : "-")}   Resistance: {(d.resistance != "" ? d.resistance + " " + d.resistanceValue : "-")}   Retreat: {d.retreat}\n");
                if (d.PrizeValue > 1) sb.Append($"<color=#ffd257>When Knocked Out, the opponent takes {d.PrizeValue} Prize cards.</color>\n");
            }
            else
            {
                foreach (var r in d.rules) sb.Append("\n" + r + "\n");
                if (d.IsTrainer && !d.trainerFullyAutomated)
                    sb.Append("\n<color=#ffb070><i>(This card's effect is not (fully) automated - the log will remind you to apply it.)</i></color>\n");
                if (d.IsBasicEnergy) sb.Append($"\nProvides 1 {d.ProvidedEnergy} Energy.\n");
            }
            if (d.set != "energy") sb.Append($"\n<color=#8898a8>{d.setName} #{d.number}  ·  {d.rarity}</color>");
            return sb.ToString();
        }

        /// <summary>The card's details as rows, with Energy symbols for types, attack costs, Weakness, Resistance and Retreat.</summary>
        public static void DescribeInto(RectTransform content, CardData d, Slot s, int fs)
        {
            void T(string text)
            {
                if (string.IsNullOrEmpty(text)) return;
                var l = UIKit.Label(content, text, fs, UIKit.Text, TextAnchor.UpperLeft);
                l.horizontalOverflow = HorizontalWrapMode.Wrap;
                l.verticalOverflow = VerticalWrapMode.Overflow;
            }
            var head = new List<object> { $"<b><size={fs + 4}>{d.name}</size></b>" };
            if (d.IsPokemon)
            {
                head.Add($"   <b>HP {d.hp}</b>  ");
                foreach (var t in d.types) head.Add(UIKit.Energy(t));
            }
            UIKit.IconRow(content, fs, head.ToArray());
            var sub = string.Join(" · ", d.subtypes);
            T($"<color=#a8b8c8>{d.supertype}{(sub != "" ? " - " + sub : "")}{(d.evolvesFrom != "" ? " (evolves from " + d.evolvesFrom + ")" : "")}</color>");
            if (s != null)
            {
                T($"<color=#ffb0a0>Damage: {s.damage}  ·  HP left: {Mathf.Max(0, s.Remaining)}/{s.MaxHp}</color>");
                if (s.energy.Count > 0)
                {
                    var en = new List<object> { "Energy: " };
                    foreach (var e in s.energy) en.Add(UIKit.Energy(e.data.ProvidesAnyType ? "Colorless" : e.data.ProvidedEnergy));
                    UIKit.IconRow(content, fs, en.ToArray());
                }
                if (s.tool != null) T($"Tool: {s.tool.Name}");
                if (s.HasCondition) T($"<color=#ff8ad0>Conditions: {s.ConditionText()}</color>");
            }
            if (d.IsPokemon)
            {
                foreach (var ab in d.abilities)
                    T($"\n<color=#ff7070><b>Ability: {ab.name}</b></color>\n{ab.text}\n<color=#ffb070><i>(Abilities are not automated - apply by hand.)</i></color>");
                foreach (var a in d.attacks)
                {
                    T(" ");
                    var row = new List<object>();
                    if (a.cost.Length == 0) row.Add("<color=#a0a0a0>[free]</color>");
                    foreach (var c in a.cost) row.Add(UIKit.Energy(c));
                    row.Add($"  <b>{a.name}</b>  <b><color=#ffd257>{a.damage}</color></b>");
                    UIKit.IconRow(content, fs, row.ToArray());
                    T(a.text);
                    if (Effects.HasManual(a.ops)) T("<color=#ffb070><i>(Part of this effect is not automated.)</i></color>");
                }
                T(" ");
                var wr = new List<object> { "Weakness: " };
                if (d.weakness != "") { wr.Add(UIKit.Energy(d.weakness)); wr.Add($" {d.weaknessValue}"); } else wr.Add("-");
                wr.Add("    Resistance: ");
                if (d.resistance != "") { wr.Add(UIKit.Energy(d.resistance)); wr.Add($" {d.resistanceValue}"); } else wr.Add("-");
                UIKit.IconRow(content, fs, wr.ToArray());
                var rr = new List<object> { "Retreat: " };
                if (d.retreat == 0) rr.Add("0");
                for (int i = 0; i < d.retreat; i++) rr.Add(UIKit.Energy("Colorless"));
                UIKit.IconRow(content, fs, rr.ToArray());
                if (d.PrizeValue > 1) T($"<color=#ffd257>When Knocked Out, the opponent takes {d.PrizeValue} Prize cards.</color>");
            }
            else
            {
                foreach (var r in d.rules) T("\n" + r);
                if (d.IsTrainer && !d.trainerFullyAutomated)
                    T("\n<color=#ffb070><i>(This card's effect is not (fully) automated - the log will remind you to apply it.)</i></color>");
                if (d.IsBasicEnergy) UIKit.IconRow(content, fs, "Provides 1 ", UIKit.Energy(d.ProvidedEnergy), $" {d.ProvidedEnergy} Energy.");
            }
            if (d.set != "energy") T($"\n<color=#8898a8>{d.setName} #{d.number}  ·  {d.rarity}</color>");
        }

        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
        public static string Pips(IEnumerable<string> types) => string.Join(" ", types.Select(t => $"<color=#{Hex(UIKit.TypeColor(t))}><b>{t}</b></color>"));
        public static string CostPips(string[] cost) =>
            cost.Length == 0 ? "<color=#a0a0a0>[free]</color>" : "[" + string.Join("", cost.Select(t => $"<color=#{Hex(UIKit.TypeColor(t))}><b>{Card.TypeLetter(t)}</b></color>")) + "]";

        // ------------------------------------------------------------------ clicks → actions

        void OnHandCardClicked(Card c)
        {
            Inspect(c.data, null);
            var pending = human.pending;
            if (pending == null) return;
            var acts = pending.Where(a => a.card == c).ToList();
            if (acts.Count == 0) return;
            if (acts.Count == 1 && (acts[0].type == ActionType.PlayTrainer || acts[0].type == ActionType.PlayBasic))
            {
                human.Resolve(acts[0]);
                return;
            }
            ShowActionPopup(c.Name, acts);
        }

        void OnSlotClicked(Slot s, bool mine)
        {
            Inspect(s.Data, s);
            var pending = human.pending;
            if (!mine || pending == null) return;
            var acts = new List<GameAction>();
            if (s == me.active)
            {
                acts.AddRange(pending.Where(a => a.type == ActionType.Attack));
                acts.AddRange(pending.Where(a => a.type == ActionType.Retreat));
                // also list attacks that can't be used yet, so the player sees why
                var disabled = new List<string>();
                for (int i = 0; i < s.Data.attacks.Length; i++)
                    if (!pending.Any(a => a.type == ActionType.Attack && a.attackIndex == i))
                    {
                        var atk = s.Data.attacks[i];
                        string why = game.IsFirstTurnOfGame(me) ? "the player who goes first can't attack on turn 1"
                            : s.asleep || s.paralyzed ? "this Pokémon is " + s.ConditionText()
                            : !Game.CanPay(s.energy, atk.cost) ? "not enough Energy" : "can't be used now";
                        disabled.Add($"{atk.name} - {why}");
                    }
                if (acts.Count == 0 && disabled.Count == 0) return;
                ShowActionPopup(s.Name, acts, disabled);
            }
            else
            {
                acts.AddRange(pending.Where(a => a.type == ActionType.Retreat && a.target == s));
                if (acts.Count > 0) ShowActionPopup(s.Name, acts);
            }
        }

        void ShowActionPopup(string title, List<GameAction> acts, List<string> disabled = null)
        {
            var layer = MakeOverlay(true);
            var panel = UIKit.Box(layer, "Popup", UIKit.Panel);
            panel.Events(); // clicks on the panel itself shouldn't close it
            int rows = acts.Count + (disabled?.Count ?? 0) + 1;
            float h = 70 + rows * 58;
            panel.rectTransform.PlaceCenter(BoardW / 2, 540, 620, h);
            var t = UIKit.Label(panel.transform, title, 26, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(10, 8, 600, 44);
            float y = 60;
            foreach (var a in acts)
            {
                var act = a;
                string label = a.label;
                if (a.type == ActionType.Attack)
                {
                    var atk = me.active.Data.attacks[a.attackIndex];
                    float est = AIController.EstimateAttack(game, me, me.active, a.attackIndex, opp.active);
                    label = $"Attack: {atk.name}  ({(atk.damage == "" ? "effect" : atk.damage)})" + (est >= 500 ? "  - can Knock Out!" : "");
                }
                var b = UIKit.MakeButton(panel.transform, label, () => { CloseOverlay(layer); human.Resolve(act); },
                    a.type == ActionType.Attack ? UIKit.ButtonHot : UIKit.Button, 20);
                b.GetComponent<RectTransform>().Place(20, y, 580, 50);
                if (a.type == ActionType.Attack)
                {
                    // the attack's Energy cost as symbols at the left of the button
                    var cost = me.active.Data.attacks[a.attackIndex].cost;
                    const float ic = 28;
                    for (int k = 0; k < cost.Length; k++)
                    {
                        var e = UIKit.EnergyPip(b.transform, cost[k], ic);
                        e.rectTransform.Place(18 + k * (ic + 2), (50 - ic) / 2, ic, ic);
                    }
                    var lt = b.GetComponentInChildren<Text>();
                    if (lt != null && cost.Length > 0) lt.rectTransform.Stretch(18 + cost.Length * (ic + 2) + 6, 2, 14, 2);
                }
                y += 58;
            }
            if (disabled != null)
                foreach (var d in disabled)
                {
                    var b = UIKit.MakeButton(panel.transform, d, null, UIKit.PanelLight, 18);
                    b.interactable = false;
                    b.GetComponent<RectTransform>().Place(20, y, 580, 50);
                    y += 58;
                }
            var cancel = UIKit.MakeButton(panel.transform, "Cancel", () => CloseOverlay(layer), new Color32(90, 90, 90, 255), 20);
            cancel.GetComponent<RectTransform>().Place(20, y, 580, 50);
        }

        // ------------------------------------------------------------------ overlays

        RectTransform MakeOverlay(bool clickOutsideCloses)
        {
            var layer = UIKit.Box(overlay, "Layer", new Color(0, 0, 0, 0.55f), null);
            layer.sprite = null;
            layer.rectTransform.Stretch();
            if (clickOutsideCloses) layer.Events().onClick = () => CloseOverlay(layer.rectTransform);
            return layer.rectTransform;
        }

        void CloseOverlay(RectTransform layer)
        {
            if (layer != null) Destroy(layer.gameObject);
        }

        void ShowZoom(CardData d)
        {
            if (d == null) return;
            var layer = MakeOverlay(true);
            var v = CardView.Create(layer, d, 520, 724);
            v.Rect.PlaceCenter(BoardW / 2, 540, 520, 724);
            v.Events().onClick = () => CloseOverlay(layer);
        }

        void ShowCardList(string title, List<Card> cards)
        {
            var layer = MakeOverlay(true);
            var panel = UIKit.Box(layer, "List", UIKit.Panel);
            panel.Events();
            panel.rectTransform.PlaceCenter(BoardW / 2, 540, 1360, 860);
            var t = UIKit.Label(panel.transform, title, 26, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(10, 8, 1340, 44);
            var sr = UIKit.MakeScroll(panel.transform, true, out var content);
            sr.GetComponent<RectTransform>().Place(20, 60, 1320, 720);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(150, 209);
            grid.spacing = new Vector2(12, 12);
            grid.padding = new RectOffset(10, 10, 10, 10);
            foreach (var c in cards.AsEnumerable().Reverse())
            {
                var card = c;
                var v = CardView.Create(content, c.data, 150, 209);
                var ev = v.Events();
                ev.onEnter = () => Inspect(card.data, null);
                ev.onRightClick = () => ShowZoom(card.data);
            }
            var close = UIKit.MakeButton(panel.transform, "Close", () => CloseOverlay(layer), UIKit.Button, 22);
            close.GetComponent<RectTransform>().Place(580, 795, 200, 50);
        }

        /// <summary>Let the player pick cards. Returns null if cancelled.</summary>
        public Task<List<Card>> ShowCardPicker(string title, List<Card> options, List<Card> context, int min, int max, bool cancellable, Func<Card, string> caption = null)
        {
            var tcs = new TaskCompletionSource<List<Card>>();
            human.RegisterPending(tcs);
            var layer = MakeOverlay(false);
            var panel = UIKit.Box(layer, "Picker", UIKit.Panel);
            panel.rectTransform.PlaceCenter(BoardW / 2, 540, 1400, 900);
            var t = UIKit.Label(panel.transform, title, 26, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(10, 6, 1380, 40);
            string rule = min == max ? $"Choose {min}" : min == 0 ? $"Choose up to {max}" : $"Choose {min} to {max}";
            var countText = UIKit.Label(panel.transform, "", 20, UIKit.Text, TextAnchor.MiddleCenter);
            countText.rectTransform.Place(10, 44, 1380, 28);

            var sr = UIKit.MakeScroll(panel.transform, true, out var content);
            sr.GetComponent<RectTransform>().Place(20, 78, 1360, 730);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            bool big = (context ?? options).Count <= 12;
            float cw = big ? 190 : 150, ch = big ? 265 : 209;
            grid.cellSize = new Vector2(cw, ch + (caption != null ? 28 : 0));
            grid.spacing = new Vector2(14, 14);
            grid.padding = new RectOffset(10, 10, 10, 10);
            grid.childAlignment = TextAnchor.UpperCenter;

            var selected = new List<Card>();
            var views = new Dictionary<Card, CardView>();
            Button confirm = null;
            void UpdateState()
            {
                countText.text = $"{rule} - selected {selected.Count}" + (options.Count == 0 ? "   (nothing can be chosen)" : "");
                if (confirm != null) confirm.interactable = selected.Count >= Math.Min(min, options.Count) && selected.Count <= max;
                foreach (var kv in views) kv.Value.SetHighlight(selected.Contains(kv.Key), UIKit.Good);
            }

            var shown = context ?? options;
            foreach (var c in shown)
            {
                var card = c;
                var cell = UIKit.Rect(content, "Cell");
                var v = CardView.Create(cell, c.data, cw, ch);
                v.Rect.Place(0, 0, cw, ch);
                if (caption != null)
                {
                    var cap = UIKit.Label(cell, caption(c), 15, UIKit.Text, TextAnchor.MiddleCenter);
                    cap.rectTransform.Place(0, ch + 2, cw, 26);
                }
                bool selectable = options.Contains(c);
                if (!selectable) v.SetDim(true);
                else views[c] = v;
                var ev = v.Events();
                ev.onEnter = () => Inspect(card.data, null);
                ev.onRightClick = () => ShowZoom(card.data);
                ev.onClick = () =>
                {
                    if (!selectable) return;
                    if (selected.Contains(card)) selected.Remove(card);
                    else
                    {
                        if (max == 1) selected.Clear();
                        if (selected.Count < max) selected.Add(card);
                    }
                    UpdateState();
                    if (max == 1 && min == 1 && selected.Count == 1 && !cancellable)
                    {
                        CloseOverlay(layer);
                        tcs.TrySetResult(new List<Card>(selected));
                    }
                };
            }

            float bx = cancellable ? 470 : 590;
            confirm = UIKit.MakeButton(panel.transform, "Confirm", () => { CloseOverlay(layer); tcs.TrySetResult(new List<Card>(selected)); }, UIKit.ButtonHot, 24);
            confirm.GetComponent<RectTransform>().Place(bx, 824, 220, 56);
            if (cancellable)
            {
                var cancel = UIKit.MakeButton(panel.transform, "Cancel", () => { CloseOverlay(layer); tcs.TrySetResult(null); }, UIKit.Button, 22);
                cancel.GetComponent<RectTransform>().Place(bx + 240, 824, 220, 56);
            }
            UpdateState();
            return tcs.Task;
        }

        /// <summary>
        /// The opening setup in one window: the first card you pick becomes your Active Pokémon, the next ones (up to 5)
        /// go to your Bench. Nothing happens until you press Confirm. Returns the picks in order (first = Active).
        /// </summary>
        public Task<List<Card>> ShowSetupPicker(List<Card> basics, List<Card> hand)
        {
            var tcs = new TaskCompletionSource<List<Card>>();
            human.RegisterPending(tcs);
            var layer = MakeOverlay(false);
            var panel = UIKit.Box(layer, "Setup", UIKit.Panel);
            panel.rectTransform.PlaceCenter(BoardW / 2, 540, 1400, 900);
            var t = UIKit.Label(panel.transform, "Set up your Pokémon", 28, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(10, 8, 1380, 40);
            var help = UIKit.Label(panel.transform, "", 20, UIKit.Text, TextAnchor.MiddleCenter);
            help.rectTransform.Place(10, 48, 1380, 30);

            var sr = UIKit.MakeScroll(panel.transform, true, out var content);
            sr.GetComponent<RectTransform>().Place(20, 84, 1360, 724);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            float cw = 190, ch = 265;
            grid.cellSize = new Vector2(cw, ch + 34);
            grid.spacing = new Vector2(14, 14);
            grid.padding = new RectOffset(10, 10, 10, 10);
            grid.childAlignment = TextAnchor.UpperCenter;

            var selected = new List<Card>();
            var views = new Dictionary<Card, CardView>();
            var tags = new Dictionary<Card, Text>();
            Button confirm = null;
            void UpdateState()
            {
                int bench = Math.Max(0, selected.Count - 1);
                help.text = selected.Count == 0
                    ? (basics.Count == 1 ? "You have one Basic Pokémon: click it to make it your Active Pokémon, then press Confirm."
                                         : "Click a Basic Pokémon for your Active spot, then click more (up to 5) for your Bench. Press Confirm when ready.")
                    : $"Active: {selected[0].Name}   ·   Bench: {bench}/5" + (basics.Count > selected.Count && bench < 5 ? "   (click more cards to add them to your Bench)" : "");
                if (confirm != null) confirm.interactable = selected.Count >= 1;
                foreach (var kv in views)
                {
                    int i = selected.IndexOf(kv.Key);
                    kv.Value.SetHighlight(i >= 0, i == 0 ? UIKit.Accent : UIKit.Good);
                    tags[kv.Key].text = i < 0 ? "" : i == 0 ? "<color=#ffd257>ACTIVE</color>" : $"<color=#7fe39a>BENCH {i}</color>";
                }
            }

            // the Basic Pokémon first, then the rest of the hand (dimmed) so you can see what you're keeping
            foreach (var c in basics.Concat(hand.Where(x => !basics.Contains(x))))
            {
                var card = c;
                var cell = UIKit.Rect(content, "Cell");
                var v = CardView.Create(cell, c.data, cw, ch);
                v.Rect.Place(0, 0, cw, ch);
                var ev = v.Events();
                ev.onEnter = () => Inspect(card.data, null);
                ev.onRightClick = () => ShowZoom(card.data);
                if (!basics.Contains(c)) { v.SetDim(true); continue; }
                views[c] = v;
                var tag = UIKit.Label(cell, "", 20, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
                tag.rectTransform.Place(0, ch + 4, cw, 28);
                tags[c] = tag;
                ev.onClick = () =>
                {
                    if (selected.Contains(card)) selected.Remove(card);
                    else if (selected.Count < 6) selected.Add(card);
                    UpdateState();
                };
            }

            confirm = UIKit.MakeButton(panel.transform, "Confirm", () =>
            {
                if (selected.Count == 0) return;
                CloseOverlay(layer);
                tcs.TrySetResult(new List<Card>(selected));
            }, UIKit.ButtonHot, 24);
            confirm.GetComponent<RectTransform>().Place(590, 824, 220, 56);
            UpdateState();
            return tcs.Task;
        }

        public Task<int> ShowOptions(string title, List<string> options, bool registerWithHuman = true)
        {
            var tcs = new TaskCompletionSource<int>();
            if (registerWithHuman) human.RegisterPending(tcs);
            var layer = MakeOverlay(false);
            var panel = UIKit.Box(layer, "Options", UIKit.Panel);
            float h = 90 + options.Count * 62;
            panel.rectTransform.PlaceCenter(BoardW / 2, 540, 700, h);
            var t = UIKit.Label(panel.transform, title, 24, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(10, 8, 680, 64);
            for (int i = 0; i < options.Count; i++)
            {
                int idx = i;
                var b = UIKit.MakeButton(panel.transform, options[i], () => { CloseOverlay(layer); tcs.TrySetResult(idx); }, i == 0 ? UIKit.ButtonHot : UIKit.Button, 22);
                b.GetComponent<RectTransform>().Place(30, 80 + i * 62, 640, 52);
            }
            return tcs.Task;
        }

        bool humanWonFlip;
        string setupNote;

        bool rewarded;
        List<string> rewardLines = new List<string>();

        void ShowGameOver()
        {
            var layer = MakeOverlay(false);
            bool won = !game.isDraw && game.winner == 0;
            // rewards (once per game). Special modes give their own; otherwise Pokecoins, packs, missions and achievements.
            if (!rewarded)
            {
                rewarded = true;
                var albums = Album.All(db);
                int claimBefore = Progress.ClaimableCount(CollectionStore.Data, albums, DateTime.Now);
                rewardLines = info.finish != null ? info.finish(game, won)
                    : Progress.FinishGame(CollectionStore.Data, albums, info, won, game.isDraw, me, new System.Random());
                int claimAfter = Progress.ClaimableCount(CollectionStore.Data, albums, DateTime.Now);
                if (claimAfter > claimBefore)
                    rewardLines.Add($"<color=#7fe39a>{claimAfter - claimBefore} new reward{(claimAfter - claimBefore == 1 ? "" : "s")} to claim in Rewards (missions / achievements)!</color>");
                CollectionStore.Save();
            }
            float h = 330 + rewardLines.Count * 34;
            var panel = UIKit.Box(layer, "GameOver", UIKit.Panel);
            panel.rectTransform.PlaceCenter(BoardW / 2, 540, 820, h);
            string title = game.isDraw ? "It's a draw!"
                : info.spectate ? $"{game.players[game.winner].name} wins!"
                : won ? (info.mode == "gym" ? "Gym battle won!" : info.mode == "puzzle" ? "Puzzle solved!" : "You win!")
                : info.mode == "puzzle" ? "Not this time…" : "You lose…";
            var t = UIKit.Label(panel.transform, title, 54, won || info.spectate ? UIKit.Accent : UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(10, 16, 800, 76);
            string sub = !string.IsNullOrEmpty(info.title) ? info.title : $"Difficulty: {info.difficulty}{(info.mode == "quick" ? " · Quick Match" : "")}";
            var r = UIKit.Label(panel.transform, game.endReason + $"\n<size=18>{sub}</size>", 22, UIKit.TextDim, TextAnchor.MiddleCenter);
            r.rectTransform.Place(20, 92, 780, 70);
            float y = 170;
            foreach (var line in rewardLines)
            {
                var rw = UIKit.Label(panel.transform, line, 21, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
                rw.rectTransform.Place(20, y, 780, 32);
                y += 34;
            }
            y += 20;
            // buttons: Continue/next (if the mode has one), Play again (if it makes sense), Main menu
            var buttons = new List<(string label, Action act, Color color)>();
            if (info.next != null) buttons.Add((info.nextLabel, info.next, UIKit.ButtonHot));
            else if (info.mode == "gym") buttons.Add(("Back to the Gyms", () => app.ShowGyms(), UIKit.ButtonHot));
            if (info.replay != null || (info.next == null && info.mode != "gym"))
                buttons.Add((info.mode == "quick" ? "Another Quick Match" : info.mode == "puzzle" ? "Try again" : "Play again", () =>
                {
                    if (info.replay != null) info.replay();
                    else if (info.mode == "quick") app.StartQuickMatch();
                    else app.StartGame(myDeck, oppDeck, info);
                }, buttons.Count == 0 ? UIKit.ButtonHot : UIKit.Button));
            buttons.Add(("Main menu", () => app.ShowMainMenu(), UIKit.Button));
            float bw = buttons.Count == 3 ? 240 : 340, gap = 20, bx = (820 - buttons.Count * bw - (buttons.Count - 1) * gap) / 2;
            foreach (var b in buttons)
            {
                var act = b.act;
                var btn = UIKit.MakeButton(panel.transform, b.label, () => act(), b.color, buttons.Count == 3 ? 21 : 24);
                btn.GetComponent<RectTransform>().Place(bx, y, bw, 64);
                bx += bw + gap;
            }
        }

        // ------------------------------------------------------------------ the human player

        class HumanController : IPlayerController
        {
            readonly GameScreen screen;
            TaskCompletionSource<GameAction> actionTcs;
            public List<GameAction> pending;
            readonly List<Action> cancels = new List<Action>();
            List<Card> setupBench;   // Bench picks made in the setup window, handed over when the game asks for them

            public HumanController(GameScreen s) { screen = s; }

            public void RegisterPending<T>(TaskCompletionSource<T> tcs) => cancels.Add(() => tcs.TrySetCanceled());

            public void CancelAll()
            {
                actionTcs?.TrySetCanceled();
                foreach (var c in cancels) c();
                cancels.Clear();
            }

            public void Resolve(GameAction a)
            {
                var t = actionTcs;
                if (t == null) return;
                actionTcs = null;
                pending = null;
                screen.dirty = true;
                t.TrySetResult(a);
            }

            public Task<GameAction> ChooseAction(Game g, Player me, List<GameAction> legal)
            {
                pending = legal;
                actionTcs = new TaskCompletionSource<GameAction>();
                screen.dirty = true;
                return actionTcs.Task;
            }

            public async Task<List<Card>> ChooseCards(Game g, Player me, CardChoice ch)
            {
                if (ch.options.Count == 0 && ch.context == null) return new List<Card>();
                screen.dirty = true;
                // opening setup: Active and Bench are chosen together in one window
                if (ch.purpose == "setupActive")
                {
                    var picks = await screen.ShowSetupPicker(ch.options, me.hand);
                    setupBench = picks.Skip(1).ToList();
                    return picks.Take(1).ToList();
                }
                if (ch.purpose == "setupBench" && setupBench != null)
                {
                    var b = setupBench.Where(c => ch.options.Contains(c)).Take(ch.max).ToList();
                    setupBench = null;
                    return b;
                }
                var r = await screen.ShowCardPicker(ch.prompt, ch.options, ch.context, ch.min, ch.max, false);
                return r ?? new List<Card>();
            }

            public async Task<Slot> ChooseSlot(Game g, Player me, SlotChoice ch)
            {
                var map = ch.options.ToDictionary(s => s.Top, s => s);
                string Caption(Card c)
                {
                    var s = map[c];
                    var owner = g.players[s.owner];
                    return $"{(owner == me ? "Your" : "Opp.")} {(s == owner.active ? "Active" : "Bench")} · HP {Mathf.Max(0, s.Remaining)}/{s.MaxHp}";
                }
                var r = await screen.ShowCardPicker(ch.prompt, map.Keys.ToList(), null, ch.optional ? 0 : 1, 1, ch.optional, Caption);
                if (r == null || r.Count == 0) return ch.optional ? null : ch.options[0];
                return map[r[0]];
            }

            public Task<int> ChooseOption(Game g, Player me, string prompt, List<string> options, string purpose) =>
                screen.ShowOptions(prompt, options);
        }
    }
}

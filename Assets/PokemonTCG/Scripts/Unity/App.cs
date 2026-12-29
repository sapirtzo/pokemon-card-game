// Entry point: sets up camera/canvas/event system and switches between the screens.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PTCG
{
    public class App : MonoBehaviour
    {
        RectTransform root;
        GameObject screen;
        bool loaded;
        int startFrame;
        Text loadingText;
        System.Random rng = new System.Random();
        bool loginShown;

        void Awake()
        {
            Application.targetFrameRate = 60;
            if (GameFiles.Mobile) Screen.sleepTimeout = SleepTimeout.NeverSleep;   // don't let the phone dim mid-game
            if (Camera.main == null)
            {
                var cam = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
                cam.tag = "MainCamera";
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = UIKit.Bg;
                cam.orthographic = true;
            }
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
                es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>().AssignDefaultActions();
#else
                es.AddComponent<StandaloneInputModule>();
#endif
            }
            var canvasGo = new GameObject("PTCG Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // fixed 16:9 area centred in the window
            var frame = UIKit.Rect(canvasGo.transform, "Frame");
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
            frame.pivot = new Vector2(0.5f, 0.5f);
            frame.sizeDelta = new Vector2(1920, 1080);
            frame.gameObject.AddComponent<AspectFit>();
            root = frame;

            var bg = UIKit.Box(root, "Bg", UIKit.Bg, null);
            bg.sprite = null;
            bg.rectTransform.Stretch(-2000, -2000, -2000, -2000);
            UIKit.Background(root, UIKit.Bg);
            loadingText = UIKit.Label(root, "Loading cards…", 40, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            loadingText.rectTransform.Stretch();
            startFrame = Time.frameCount;
            // cloud save: signs in with the account used last time (if any) and keeps the progress in sync
            CloudSync.UiRoot = root;
            CloudSync.Refresh = () => { if (screen != null && screen.name == "MainMenu") ShowMainMenu(); };
            CloudSync.Start(gameObject);
        }

        void Update()
        {
            if (!loaded && Time.frameCount > startFrame + 1)
            {
                loaded = true;
                CardLibrary.Load();
                Destroy(loadingText.gameObject);
                if (CardLibrary.Instance.loadError == null && CardLibrary.Instance.db.all.Count > 0) ShowIntro();
                else ShowMainMenu();
            }
            CardLibrary.Instance?.Pump();
            if (GameFiles.Mobile && loaded && BackPressed()) OnBack();
        }

        static bool BackPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;   // Android's Back button arrives as Escape
            return kb != null && kb.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        /// <summary>Android Back button: in a game it opens the game menu; elsewhere it returns to the main menu.</summary>
        void OnBack()
        {
            if (screen == null) return;
            var game = screen.GetComponentInChildren<GameScreen>();
            if (game != null) { game.OpenMenu(); return; }
            if (screen.name != "MainMenu") ShowMainMenu();
        }

        void SetScreen(GameObject go)
        {
            if (screen != null) Destroy(screen);
            screen = go;
        }

        CardDatabase DB => CardLibrary.Instance.db;

        // ------------------------------------------------------------------ main menu

        public void ShowMainMenu()
        {
            var s = UIKit.Rect(root, "MainMenu").Stretch();
            SetScreen(s.gameObject);
            UIKit.Title(s, "Pokémon Trading Card Game", MenuArt("bg") != null ? 40 : 170, 76);
            // only shown if the cards couldn't be loaded
            var lib = CardLibrary.Instance;
            if (lib.loadError != null)
            {
                var inf = UIKit.Label(s, $"<color=#ff8080>Problem loading cards: {lib.loadError}</color>", 22, UIKit.TextDim, TextAnchor.MiddleCenter);
                inf.rectTransform.Place(0, MenuArt("bg") != null ? 146 : 290, 1920, 40);
            }

            var col = CollectionStore.Data;
            var albums = Album.All(DB);
            int claimable = Progress.ClaimableCount(col, albums, DateTime.Now);

            // left column: ways to play · right column: collection and rewards
            bool art = MenuArt("bg") != null;
            if (art)
            {
                var bg = Fx.Raw(s, "Background", MenuArt("bg"), Color.white);
                bg.rectTransform.Place(0, 0, 1920, 1080);
                bg.transform.SetAsFirstSibling();
                Plaque(s, "Play", 498.75f);
                Plaque(s, "Collect", 1432.5f);
            }
            else
            {
                UIKit.Label(s, "Play", 24, UIKit.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(400, 362, 520, 32);
                UIKit.Label(s, "Collect", 24, UIKit.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(1000, 362, 520, 32);
            }
            // each button: its picture from the menu artwork (text written by the game), or a plain button without the artwork
            RectTransform Btn(string id, string label, Action a, Color c, float x, float y, float w, float h, int size)
            {
                var tex = art ? MenuArt("btn_" + id) : null;
                if (tex == null || !MenuLayout.TryGetValue(id, out var L))
                {
                    var b = UIKit.MakeButton(s, label, a, c, size);
                    b.GetComponent<RectTransform>().Place(x, y, w, h);
                    return b.GetComponent<RectTransform>();
                }
                var img = Fx.Raw(s, "Button " + id, tex, Color.white);
                img.raycastTarget = true;
                img.rectTransform.PlaceCenter(L[0] + L[2] / 2, L[1] + L[3] / 2, L[2], L[3]);
                var btn = img.gameObject.AddComponent<Button>();
                btn.targetGraphic = img;
                var colors = btn.colors;
                colors.highlightedColor = new Color(1.1f, 1.1f, 1.1f, 1);
                colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1);
                btn.colors = colors;
                btn.onClick.AddListener(() => a());
                var ev = img.Events();
                ev.onEnter = () => { if (img != null) img.rectTransform.localScale = Vector3.one * 1.025f; };
                ev.onExit = () => { if (img != null) img.rectTransform.localScale = Vector3.one; };
                bool small = L[2] < 500;
                var t = UIKit.Label(img.transform, label, small ? 32 : 40, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = 18;
                int maxSize = id == "store" ? 34 : small ? 32 : 40;
                t.resizeTextMaxSize = maxSize;
                t.resizeTextMinSize = 16;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                var tr = t.rectTransform;
                tr.anchorMin = tr.anchorMax = new Vector2(0, 0.5f);
                tr.pivot = new Vector2(0.5f, 0.5f);
                // one line only, inside the clear space between the button's pictures: long text shrinks instead of wrapping
                tr.sizeDelta = new Vector2(L[5], maxSize * 1.35f);
                tr.anchoredPosition = new Vector2(L[4], 2);
                var o = t.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0, 0, 0, 0.55f);
                o.effectDistance = new Vector2(2, -2);
                var sh = t.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.6f);
                sh.effectDistance = new Vector2(0, -4);
                return img.rectTransform;
            }
            Btn("pvc", "Play vs Computer", ShowPlaySetup, UIKit.ButtonHot, 400, 398, 520, 84, 32);
            var modes = Btn("modes", "Game Modes", () => ShowModes("hub"), new Color32(120, 70, 170, 255), 400, 494, 520, 84, 30);
            RewardUI.Badge(modes, ModesBadge(col));
            Btn("quick", "Quick Match", StartQuickMatch, new Color32(190, 100, 40, 255), 400, 590, 257, 84, 26);
            Btn("gyms", $"Gyms  ({Math.Min(col.progress.gymCleared, Progress.GymCount)}/{Progress.GymCount})", ShowGyms, new Color32(170, 70, 60, 255), 663, 590, 257, 84, 26);
            Btn("deck", "Deck Builder", () => ShowDeckBuilder(null), UIKit.Button, 400, 686, 520, 84, 30);
            Btn("howto", "How to play", ShowHowToPlay, UIKit.Button, 400, 800, 255, 64, 24);
            Btn("trade", "Trade-in", () => ShowTrade(null), UIKit.Button, 665, 800, 255, 64, 24);

            Btn("collection", $"Collection  ({col.TotalPacks} pack{(col.TotalPacks == 1 ? "" : "s")})", ShowCollection, new Color32(150, 100, 40, 255), 1000, 398, 520, 84, 30);
            var rewards = Btn("rewards", "Rewards & Missions", () => ShowRewards(null), new Color32(60, 130, 80, 255), 1000, 494, 520, 84, 30);
            RewardUI.Badge(rewards, claimable);
            bool canSpin = Progress.CanSpin(col, DateTime.Now);
            var wheel = Btn("wheel", canSpin ? "Lucky Wheel  (free spin!)" : "Lucky Wheel", ShowWheel, new Color32(130, 70, 150, 255), 1000, 590, 520, 84, 30);
            if (canSpin) RewardUI.Badge(wheel, 1);
            var deal = Progress.DealAlbum(albums, DateTime.Now);
            Btn("store", deal != null ? $"Store  ·  today {Progress.DealPercent}% off {deal.title}" : "Store", () => ShowStore(null), new Color32(150, 110, 30, 255), 1000, 686, 520, 84, 24);
            Btn("quit", "Quit", () =>
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }, new Color32(80, 80, 80, 255), 1000, 800, 520, 64, 24);
            Coins.Hud(s, 1660, 30);
            CloudSync.MenuButton(s, 1640, 118);

            // the daily login reward greets the player once a day
            if (Progress.LoginDayAvailable(col, DateTime.Now) > 0 && !loginShown)
            {
                loginShown = true;
                int day = Progress.LoginDayAvailable(col, DateTime.Now);
                var got = Progress.ClaimLogin(col, albums, DateTime.Now, rng);
                CollectionStore.Save();
                RewardUI.Popup(s, $"Daily login - day {day} of 7", got + "\n<size=20>Come back tomorrow for the next reward. Today's missions are in Rewards & Missions.</size>", ShowMainMenu);
            }

        }

        static Texture2D MenuArt(string name) => Resources.Load<Texture2D>("Menu/" + name);

        /// <summary>Main menu button positions in the artwork: x, y, width, height, text centre (from the left), text width.</summary>
        static readonly Dictionary<string, float[]> MenuLayout = new Dictionary<string, float[]>
        {
            { "pvc", new[] { 82.5f, 276.8f, 829f, 163f, 422f, 400f } },
            { "modes", new[] { 82.5f, 447.4f, 829f, 150f, 425f, 350f } },
            { "quick", new[] { 82.5f, 604.9f, 414f, 146f, 186f, 220f } },
            { "gyms", new[] { 496.9f, 604.9f, 414f, 146f, 152f, 230f } },
            { "deck", new[] { 82.5f, 758.6f, 829f, 148f, 420f, 330f } },
            { "howto", new[] { 82.5f, 914.2f, 414f, 135f, 158f, 240f } },
            { "trade", new[] { 496.9f, 914.2f, 414f, 135f, 160f, 240f } },
            { "collection", new[] { 1008.8f, 276.8f, 832f, 163f, 432f, 390f } },
            { "rewards", new[] { 1008.8f, 447.4f, 832f, 150f, 415f, 460f } },
            { "wheel", new[] { 1008.8f, 604.9f, 832f, 146f, 400f, 390f } },
            { "store", new[] { 1008.8f, 758.6f, 832f, 148f, 390f, 470f } },
            { "quit", new[] { 1008.8f, 914.2f, 832f, 135f, 400f, 360f } },
        };

        /// <summary>"PLAY" / "COLLECT" on the small plaques, in the same gold as the screen titles.</summary>
        static void Plaque(Transform parent, string text, float cx)
        {
            var t = UIKit.Label(parent, text.ToUpperInvariant(), 34, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.PlaceCenter(cx, 225, 400, 50);
            var g = t.gameObject.AddComponent<TextGradient>();
            g.top = new Color32(255, 238, 160, 255);
            g.bottom = new Color32(232, 158, 38, 255);
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color32(74, 38, 6, 255);
            o.effectDistance = new Vector2(2, -2);
        }

        void ShowHowToPlay()
        {
            var s = UIKit.Rect(root, "HowToPlay").Stretch();
            SetScreen(s.gameObject);
            UIKit.Title(s, "How to play", 14, 56);
            var sr = UIKit.MakeScroll(s, true, out var content, UIKit.Panel);
            sr.GetComponent<RectTransform>().Place(260, 120, 1400, 820);
            UIKit.VList(content, 0, 24);
            var t = UIKit.Label(content, HowToText, 24, UIKit.Text, TextAnchor.UpperLeft);
            t.verticalOverflow = VerticalWrapMode.Overflow;
            UIKit.NavButton(s, "Main menu", ShowMainMenu);
        }

        const string HowToText =
@"<b>Goal</b> - Take all 6 of your Prize cards by Knocking Out your opponent's Pokémon (Pokémon ex give 2 Prizes, Mega Evolution Pokémon ex give 3). You also win if your opponent has no Pokémon left in play, or can't draw a card at the start of their turn.

<b>Setup</b> - Both players draw 7 cards, put a Basic Pokémon in the Active Spot and up to 5 on the Bench, and set aside 6 Prize cards. The game does all of this for you; you just choose which Pokémon to place.

<b>Your turn</b> - You draw a card, then you may (in any order):
  • Put Basic Pokémon on your Bench (click the card in your hand)
  • Evolve Pokémon (not on your first turn, and not a Pokémon that came into play this turn)
  • Attach ONE Energy card per turn
  • Play Item cards (any number), ONE Supporter and ONE Stadium per turn
  • Retreat your Active Pokémon once (click your Active Pokémon)
Then attack by clicking your Active Pokémon, or press <b>End Turn</b>. The player who goes first can't attack or play a Supporter on their first turn.

<b>Damage</b> - Weakness doubles damage, Resistance reduces it. Special Conditions (Asleep, Paralyzed, Confused, Poisoned, Burned) are handled automatically between turns.

<b>Controls</b>
  • Click a highlighted card in your hand to see what you can do with it.
  • Click your Active Pokémon to attack or retreat.
  • Hover over any card to read it in the panel on the right; right-click to enlarge it.
  • Click a discard pile to look through it.

<b>Ways to play</b>
  • <b>Play vs Computer</b> - pick your deck, the opponent's deck and a difficulty. Easy: the computer makes mistakes. Normal: a solid theme deck. Hard: no mistakes and a deck that hits your Weakness. Harder games give better rewards.
  • <b>Quick Match</b> - both players get a deck built from the same random album. No setup, straight into the game.
  • <b>Gym Challenge</b> - beat eight type Gyms and then the Champion, in order. First wins give big prizes.
  • <b>Collection decks</b> - in the Deck Builder turn on ""My cards only"" to build with the cards you've pulled. Winning with one gives 1.5× Pokecoins and an extra pack.

<b>Game Modes</b>
  • <b>Speed Match</b> - 40-card decks and 3 Prize cards for a short game.
  • <b>Mystery Deck</b> - both players get a surprise deck.
  • <b>Survival</b> - one deck, one life, opponents get tougher every round; prizes grow each round.
  • <b>Weekly Challenge</b> - a special rule each week (for example Basics only); the first win of the week pays big.
  • <b>Boss Battle</b> - a new giant Pokémon every day with lots of HP. It takes no Prize cards: Knock it Out before it Knocks Out everything you have in play.
  • <b>Puzzles</b> - win in one turn from a set position.
  • <b>Booster Draft</b> - pick cards one by one from packs, build a 40-card deck, play 3 matches. You keep the cards.
  • <b>Sealed</b> - open 6 boosters, build a deck from them, play until 5 wins or 2 losses. You keep the cards.
  • <b>Watch & Bet</b> - the computer plays both sides. Bet Pokecoins on a side: a win pays your bet × the multiplier (between ×1 and ×3, set by the odds), a loss loses the bet, a draw returns it.

<b>Earning packs and Pokecoins</b>
  • Every game: Pokecoins for each Knock Out and for the result, plus packs (more on Hard).
  • Rewards & Missions: a daily login reward (7-day cycle), three daily missions plus a bonus for finishing all three, album milestones at 25/50/75/100% and achievements.
  • Lucky Wheel: one free spin every day.
  • Store: one album is 25% off every day; code cards from packs are coupons.
  • Trade-in: swap 5 spare cards of one rarity for a random card of the next rarity in the same album. Selling duplicates also gives Pokecoins.

<b>About card effects</b> - Attack damage, Weakness/Resistance, Special Conditions and the most common card effects (drawing, searching, healing, switching, extra damage, coin flips, bench damage …) are automated. Abilities, Stadiums and unusual effects are not: the log shows [!] lines for anything you should apply by hand, and the card panel marks those cards.";

        // ------------------------------------------------------------------ play setup

        class DeckOption
        {
            public string label;
            public Func<DeckList> make;
            public Color color;
            public string problem;
            /// <summary>The symbol on the button's ends: a type, "?" (random) or "*" (chosen by difficulty).</summary>
            public string icon;
        }

        List<DeckOption> DeckOptions(bool forOpponent)
        {
            var list = new List<DeckOption>();
            if (forOpponent)
            {
                list.Add(new DeckOption { label = "Chosen by difficulty", color = UIKit.ButtonHot, make = null, icon = "*" });
                list.Add(new DeckOption { label = "Random theme deck", color = UIKit.ButtonHot, icon = "?", make = () => Decks.Theme(DB, Decks.ThemeTypes[rng.Next(Decks.ThemeTypes.Length)], rng.Next(1000)) });
            }
            foreach (var t in Decks.ThemeTypes)
            {
                var type = t;
                list.Add(new DeckOption { label = $"{type} theme deck", icon = type, color = UIKit.TypeColor(type) * 0.75f + new Color(0, 0, 0, 0.25f), make = () => Decks.Theme(DB, type, forOpponent ? rng.Next(1000) : 1) });
            }
            list.Add(new DeckOption { label = "Random deck", color = UIKit.Button, icon = "?", make = () => Decks.RandomDeck(DB, rng.Next(100000)) });
            foreach (var d in DeckStore.All())
            {
                var deck = d;
                var probs = Decks.Validate(DB, deck);
                if (!forOpponent && deck.collectionOnly && probs.Count == 0)
                    probs = Decks.CollectionProblems(DB, deck, CollectionStore.Data);
                list.Add(new DeckOption { label = (deck.collectionOnly ? "My collection deck: " : "My deck: ") + deck.name, color = deck.collectionOnly ? new Color32(60, 120, 120, 255) : new Color32(70, 110, 90, 255), make = () => deck.Clone(), problem = probs.FirstOrDefault(), icon = DeckType(deck) });
            }
            return list;
        }

        public void ShowPlaySetup()
        {
            var s = UIKit.Rect(root, "PlaySetup").Stretch();
            SetScreen(s.gameObject);
            UIKit.Title(s, "Play vs Computer", 10, 52);

            var mine = DeckOptions(false);
            var theirs = DeckOptions(true);
            int myPick = 0, theirPick = 0, speed = 1;
            var diff = lastDifficulty;
            string[] speeds = { "Normal", "Fast", "Very fast" };
            int[] delays = { 800, 350, 80 };

            // decorations in the deck's type (like the Gym windows): leaves for Grass, flames for Fire, drops for Water …
            var myDecor = new List<Image>();
            var oppDecor = new List<Image>();

            Text preview = null;
            DeckList previewDeck = null;
            void UpdatePreview()
            {
                var opt = mine[myPick];
                previewDeck = opt.problem == null ? opt.make() : null;
                preview.text = previewDeck == null ? $"<color=#ff8080>{opt.problem}</color>\nFix this deck in the Deck Builder." : DeckSummary(previewDeck);
                SetDecor(myDecor, previewDeck != null ? DeckType(previewDeck) : opt.icon);
            }
            void UpdateOpp() => SetDecor(oppDecor, theirs[theirPick].icon);

            // the start button's glow sits behind everything else
            var glow = UIKit.Rect(s, "StartGlow").PlaceCenter(1670, 982, 640, 220).gameObject.AddComponent<Image>();
            glow.sprite = Sprite9("glow");
            glow.raycastTarget = false;
            glow.color = new Color(1f, 0.8f, 0.3f, 0.7f);
            if (glow.sprite == null) glow.enabled = false;
            else glow.gameObject.AddComponent<Breathe>().graphic = glow;

            BuildDeckColumn(s, "Your deck", 60, mine, () => myPick, i => { myPick = i; UpdatePreview(); }, myDecor);
            BuildDeckColumn(s, "Opponent's deck", 560, theirs, () => theirPick, i => { theirPick = i; UpdateOpp(); }, oppDecor);

            var pv = UIKit.MakeScroll(s, true, out var pvc, UIKit.Panel);
            pv.GetComponent<RectTransform>().Place(1080, 110, 780, 750);
            UIKit.VList(pvc, 0, 16);
            preview = UIKit.Label(pvc, "", 20, UIKit.Text, TextAnchor.UpperLeft);
            preview.verticalOverflow = VerticalWrapMode.Overflow;
            CornerDecor(s, 1080, 110, 780, 750, myDecor, 0.8f);

            // difficulty: changes how well the computer plays, which deck it gets ("Chosen by difficulty") and the rewards
            UIKit.Label(s, "Difficulty", 22, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(1080, 878, 160, 30);
            var diffButtons = new List<Button>();
            Text diffInfo = UIKit.Label(s, "", 17, UIKit.TextDim, TextAnchor.MiddleLeft);
            diffInfo.rectTransform.Place(1080, 914, 800, 26);
            void DrawDiff()
            {
                var names = new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard };
                for (int i = 0; i < diffButtons.Count; i++)
                    diffButtons[i].GetComponent<Image>().color = names[i] == diff ? DiffColor(names[i]) : DiffColor(names[i]) * 0.5f + new Color(0, 0, 0, 0.5f);
                diffInfo.text = diff == Difficulty.Easy ? "Easy: the computer makes mistakes and uses a looser deck. Reward: 1 pack · coins ×0.5"
                    : diff == Difficulty.Normal ? "Normal: a solid theme deck. Reward: win 2 packs / lose 1 · coins ×1"
                    : "Hard: no mistakes and a deck that hits your Weakness. Reward: win a booster + a pack / lose 1 pack · coins ×1.5";
                lastDifficulty = diff;
            }
            float dx = 1250;
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            {
                var dd = d;
                var b = UIKit.MakeButton(s, d.ToString(), () => { diff = dd; DrawDiff(); }, DiffColor(d), 22);
                b.GetComponent<RectTransform>().Place(dx, 870, 200, 44);
                diffButtons.Add(b);
                dx += 206;
            }
            DrawDiff();

            Button speedBtn = null;
            speedBtn = UIKit.MakeButton(s, "Computer speed: " + speeds[speed], () =>
            {
                speed = (speed + 1) % speeds.Length;
                speedBtn.SetLabel("Computer speed: " + speeds[speed]);
            }, UIKit.Button, 22);
            speedBtn.GetComponent<RectTransform>().Place(1080, 952, 360, 62);

            var start = UIKit.MakeButton(s, "Start game", () =>
            {
                var myOpt = mine[myPick];
                if (myOpt.problem != null) return;
                var oppOpt = theirs[theirPick];
                var myDeck = previewDeck ?? myOpt.make();
                var oppDeck = oppOpt.make == null ? Decks.ForDifficulty(DB, diff, myDeck, rng.Next(100000))
                    : oppOpt.problem == null ? oppOpt.make() : Decks.Theme(DB, "Fire", 1);
                StartGame(myDeck, oppDeck, new MatchInfo { difficulty = diff, aiDelay = delays[speed], mode = "vs" });
            }, new Color32(236, 150, 34, 255), 32);
            start.GetComponent<RectTransform>().Place(1486, 946, 368, 72);
            // the deck's type decorates both ends of the Start button
            foreach (int side in new[] { -1, 1 })
            {
                float ex = side < 0 ? 1486 : 1854;
                myDecor.Add(Motif(s, ex + side * 4, 960, 54, -side * 18));
                myDecor.Add(Motif(s, ex + side * 22, 1000, 42, -side * 58));
            }

            UpdatePreview();
            UpdateOpp();
            UIKit.NavButton(s, "Main menu", ShowMainMenu);
        }

        void BuildDeckColumn(RectTransform s, string heading, float x, List<DeckOption> options, Func<int> get, Action<int> set, List<Image> decor)
        {
            var h = UIKit.Label(s, heading, 28, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            h.rectTransform.Place(x, 100, 460, 40);
            h.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.7f);
            var sr = UIKit.MakeScroll(s, true, out var content, UIKit.Panel);
            sr.GetComponent<RectTransform>().Place(x, 150, 460, 820);
            UIKit.VList(content, 8, 10);
            var buttons = new List<Button>();
            void Refresh()
            {
                for (int i = 0; i < buttons.Count; i++)
                {
                    var img = buttons[i].GetComponent<Image>();
                    var c = options[i].color;
                    img.color = i == get() ? c : c * 0.6f + new Color(0, 0, 0, 0.4f);
                    buttons[i].SetLabel((i == get() ? "> " : "") + options[i].label + (options[i].problem != null ? "  (invalid)" : ""));
                }
            }
            for (int i = 0; i < options.Count; i++)
            {
                int idx = i;
                var b = UIKit.MakeButton(content, options[i].label, () => { set(idx); Refresh(); }, options[i].color, 22);
                b.Layout(-1, 56);
                if (!string.IsNullOrEmpty(options[i].icon))
                {
                    // the deck's symbol on both ends of its button
                    b.GetComponentInChildren<Text>().rectTransform.Stretch(58, 2, 58, 2);
                    ButtonIcon(b.transform, options[i].icon, 0);
                    ButtonIcon(b.transform, options[i].icon, 1);
                }
                buttons.Add(b);
            }
            Refresh();
            CornerDecor(s, x, 150, 460, 820, decor, 1f);
        }

        /// <summary>A deck button's end symbol: the type's Energy symbol, a "?" for random decks or a sparkle for "chosen by difficulty".</summary>
        void ButtonIcon(Transform button, string icon, int side)
        {
            const float size = 38;
            RectTransform rt;
            if (icon == "?")
            {
                var disc = UIKit.Box(button, "Icon", new Color(0.08f, 0.12f, 0.2f, 0.85f), UIKit.Circle);
                disc.raycastTarget = false;
                var q = UIKit.Label(disc.transform, "?", 28, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
                q.rectTransform.Stretch();
                rt = disc.rectTransform;
            }
            else if (icon == "*")
            {
                var img = UIKit.Rect(button, "Icon").gameObject.AddComponent<Image>();
                img.sprite = MotifSprite("colorless");
                img.raycastTarget = false;
                img.preserveAspect = true;
                if (img.sprite == null) img.enabled = false;
                rt = img.rectTransform;
            }
            else rt = UIKit.EnergyIcon(button, icon, size).rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(side, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(side == 0 ? 27 : -27, 0);
            rt.sizeDelta = new Vector2(size, size);
        }

        /// <summary>Type decorations sprouting from a panel's bottom corners and the middle of its bottom edge.</summary>
        void CornerDecor(RectTransform s, float x, float y, float w, float h, List<Image> decor, float scale)
        {
            float by = y + h;
            foreach (int side in new[] { -1, 1 })
            {
                float cx = side < 0 ? x + 6 : x + w - 6;
                decor.Add(Motif(s, cx + side * 6, by - 46 * scale, 74 * scale, -side * 15));
                decor.Add(Motif(s, cx + side * 28, by - 10 * scale, 54 * scale, -side * 48));
                decor.Add(Motif(s, cx - side * 26, by + 6 * scale, 40 * scale, side * 10));
            }
            decor.Add(Motif(s, x + w / 2, by + 2, 46 * scale, 0));
        }

        /// <summary>One decoration (a type motif), centred at (cx, cy), turned by angle degrees (positive = leaning left).</summary>
        Image Motif(RectTransform s, float cx, float cy, float size, float angle)
        {
            var rt = UIKit.Rect(s, "Decor").PlaceCenter(cx, cy, size, size);
            rt.localEulerAngles = new Vector3(0, 0, angle);
            var img = rt.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.preserveAspect = true;
            img.enabled = false;
            return img;
        }

        static void SetDecor(List<Image> decor, string type)
        {
            var sp = MotifSprite(type == "?" || type == "*" || string.IsNullOrEmpty(type) ? "colorless" : type);
            foreach (var d in decor)
            {
                d.sprite = sp;
                d.enabled = sp != null;
            }
        }

        static readonly Dictionary<string, Sprite> motifs = new Dictionary<string, Sprite>();

        /// <summary>The decoration for a type (UI/motif_&lt;type&gt;): leaves, flame, drops, bolt, burst, swirl, gear, moon or sparkles.</summary>
        static Sprite MotifSprite(string type)
        {
            var key = (type ?? "colorless").ToLowerInvariant();
            if (motifs.TryGetValue(key, out var sp)) return sp;
            var tex = Resources.Load<Texture2D>("UI/motif_" + key) ?? Resources.Load<Texture2D>("UI/motif_colorless");
            sp = tex == null ? null : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            motifs[key] = sp;
            return sp;
        }

        static Sprite Sprite9(string name)
        {
            var tex = Resources.Load<Texture2D>("UI/" + name);
            return tex == null ? null : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        static readonly string[] EnergyTypes = { "Grass", "Fire", "Water", "Lightning", "Psychic", "Fighting", "Darkness", "Metal", "Fairy", "Dragon" };

        /// <summary>A deck's main type: its most common Basic Energy (or, without any, its most common Pokémon type).</summary>
        string DeckType(DeckList d)
        {
            try
            {
                var cards = Decks.Resolve(DB, d);
                var e = cards.Where(c => c.IsBasicEnergy).Select(c => EnergyTypes.FirstOrDefault(t => c.name.Contains(t)))
                             .Where(t => t != null).GroupBy(t => t).OrderByDescending(g => g.Count()).FirstOrDefault();
                if (e != null) return e.Key;
                var p = cards.Where(c => c.IsPokemon).GroupBy(c => c.MainType).OrderByDescending(g => g.Count()).FirstOrDefault();
                return p != null ? p.Key : "Colorless";
            }
            catch { return "Colorless"; }
        }

        string DeckSummary(DeckList d)
        {
            var cards = Decks.Resolve(DB, d);
            var sb = new System.Text.StringBuilder();
            sb.Append($"<b><size=28><color=#ffd257>{d.name}</color></size></b>\n");
            var probs = Decks.Validate(DB, d);
            sb.Append(probs.Count == 0 ? "<color=#7fe39a>Legal 60-card deck</color>\n" : $"<color=#ff8080>{string.Join("\n", probs)}</color>\n");
            void Section(string title, IEnumerable<CardData> cs)
            {
                var list = cs.ToList();
                sb.Append($"\n<b><color=#ffe9a8>{title}</color> ({list.Count})</b>\n");
                foreach (var g in list.GroupBy(c => c.name).OrderByDescending(g => g.Count()))
                {
                    var f = g.First();
                    string flag = f.IsTrainer && !f.trainerFullyAutomated ? "  <color=#ffb070>(manual)</color>" : "";
                    string extra = f.IsPokemon ? $"  <color=#a8b8c8>{f.StageLabel}{(f.IsEx ? " ex" : "")} · HP {f.hp}</color>" : "";
                    sb.Append($"  {g.Count()}× {g.Key}{extra}{flag}\n");
                }
            }
            Section("Pokémon", cards.Where(c => c.IsPokemon));
            Section("Trainers", cards.Where(c => c.IsTrainer));
            Section("Energy", cards.Where(c => c.IsEnergy));
            return sb.ToString();
        }

        static Difficulty lastDifficulty = Difficulty.Normal;
        static int quickSpeed = 350;

        public static Color DiffColor(Difficulty d) =>
            d == Difficulty.Easy ? new Color32(60, 150, 90, 255) : d == Difficulty.Normal ? new Color32(56, 92, 160, 255) : new Color32(180, 60, 60, 255);

        public void StartGame(DeckList mine, DeckList theirs, MatchInfo info)
        {
            var s = UIKit.Rect(root, "GameHolder").Stretch();
            SetScreen(s.gameObject);
            GameScreen.Create(this, s, mine, theirs, info);
        }

        /// <summary>Quick Match: both players get a deck built from the same random album; Normal difficulty, no setup.</summary>
        public void StartQuickMatch()
        {
            var albums = Album.All(DB);
            var album = albums[rng.Next(albums.Count)];
            var sets = album.slots.Select(c => c.set).Distinct().ToList();
            var mine = Decks.AlbumDeck(DB, sets, rng.Next(100000));
            var theirs = Decks.AlbumDeck(DB, sets, rng.Next(100000));
            mine.name = $"{album.title}: {mine.name}";
            theirs.name = $"{album.title}: {theirs.name}";
            StartGame(mine, theirs, new MatchInfo { difficulty = Difficulty.Normal, mode = "quick", aiDelay = quickSpeed });
        }

        /// <summary>Red dot count for Game Modes: the same unseen modes the hub shows dots on.</summary>
        int ModesBadge(CollectionData col) => ModesScreen.Unseen(col).Count;

        /// <summary>The animated intro played once when the game starts (click to skip).</summary>
        public void ShowIntro()
        {
            var s = UIKit.Rect(root, "IntroHolder").Stretch();
            SetScreen(s.gameObject);
            IntroScreen.Create(this, s);
        }

        public void ShowModes(string view)
        {
            var s = UIKit.Rect(root, "ModesHolder").Stretch();
            SetScreen(s.gameObject);
            ModesScreen.Create(this, s, view);
        }

        public void ShowRewards(string tab)
        {
            var s = UIKit.Rect(root, "RewardsHolder").Stretch();
            SetScreen(s.gameObject);
            RewardsScreen.Create(this, s, tab);
        }

        public void ShowGyms()
        {
            var s = UIKit.Rect(root, "GymHolder").Stretch();
            SetScreen(s.gameObject);
            GymScreen.Create(this, s);
        }

        public void ShowWheel()
        {
            var s = UIKit.Rect(root, "WheelHolder").Stretch();
            SetScreen(s.gameObject);
            WheelScreen.Create(this, s);
        }

        public void ShowTrade(Album album)
        {
            if (album != null) CollectionScreen.selectedId = album.id;
            var s = UIKit.Rect(root, "TradeHolder").Stretch();
            SetScreen(s.gameObject);
            TradeScreen.Create(this, s, album);
        }

        public void ShowCollection()
        {
            var s = UIKit.Rect(root, "CollectionHolder").Stretch();
            SetScreen(s.gameObject);
            CollectionScreen.Create(this, s);
        }

        public void ShowStore(Album album = null)
        {
            if (album != null) CollectionScreen.selectedId = album.id;
            var s = UIKit.Rect(root, "StoreHolder").Stretch();
            SetScreen(s.gameObject);
            StoreScreen.Create(this, s, album);
        }

        public void ShowPackOpening(Album album, PackType? type = null)
        {
            if (album != null) CollectionScreen.selectedId = album.id;
            var s = UIKit.Rect(root, "PackHolder").Stretch();
            SetScreen(s.gameObject);
            PackOpeningScreen.Create(this, s, album, type);
        }

        public void ShowAlbum(Album album)
        {
            if (album != null) CollectionScreen.selectedId = album.id;
            var s = UIKit.Rect(root, "AlbumHolder").Stretch();
            SetScreen(s.gameObject);
            AlbumScreen.Create(this, s, album);
        }

        public void ShowDeckBuilder(DeckList deck)
        {
            var s = UIKit.Rect(root, "DeckBuilderHolder").Stretch();
            SetScreen(s.gameObject);
            DeckBuilderScreen.Create(this, s, deck);
        }
    }

    /// <summary>Scales the fixed 1920x1080 frame to fit any window while keeping 16:9.</summary>
    public class AspectFit : MonoBehaviour
    {
        RectTransform rt;
        void Awake() => rt = (RectTransform)transform;

        void LateUpdate()
        {
            var parent = rt.parent as RectTransform;
            if (parent == null) return;
            var size = parent.rect.size;
            float scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
            rt.localScale = new Vector3(scale, scale, 1);
        }
    }
}

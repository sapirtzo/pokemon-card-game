// Game Modes: a hub with Speed Match, Mystery Deck, Survival, Weekly Challenge, Boss Battle, Puzzles,
// Booster Draft, Sealed and Watch & Bet (computer vs computer with Pokecoin bets).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public class ModesScreen : MonoBehaviour
    {
        App app;
        RectTransform root;
        CardDatabase db;
        IList<Album> albums;
        Text coinsText;
        readonly System.Random rng = new System.Random();

        static string view = "hub";
        static int deckPick;
        static Difficulty speedDiff = Difficulty.Normal;
        static int weeklyType;
        static int puzzlePick;
        static bool showHint;
        static string limitedAlbum = "";
        static string lastAiPick;
        static List<PulledCard> sealedPulls;
        bool confirmAbandon;

        CollectionData Col => CollectionStore.Data;
        static CardDatabase DB => CardLibrary.Instance.db;

        public static ModesScreen Create(App app, Transform parent, string startView)
        {
            var r = UIKit.Rect(parent, "Modes").Stretch();
            var s = r.gameObject.AddComponent<ModesScreen>();
            s.app = app;
            s.root = r;
            s.db = DB;
            s.albums = Album.All(s.db);
            if (!string.IsNullOrEmpty(startView)) view = startView;
            if (MarkSeen(CollectionStore.Data, view)) CollectionStore.Save();
            s.Build();
            return s;
        }

        void Go(string v)
        {
            view = v; confirmAbandon = false; showHint = false;
            if (MarkSeen(Col, v)) CollectionStore.Save();
            Build();
        }

        // ------------------------------------------------------------------ notification dots

        /// <summary>The notification key for a mode right now (changes when there is something new), or null if it never notifies.</summary>
        static string NoticeKey(CollectionData col, string mode, DateTime now)
        {
            var p = col.progress;
            switch (mode)
            {
                case "weekly": return p.weeklyWonWeek == "w" + Modes.WeekNumber(now) ? null : "weekly:w" + Modes.WeekNumber(now);
                case "boss": return p.bossWonDay == Progress.Day(now) || Modes.TodayBoss(DB, now) == null ? null : "boss:" + Progress.Day(now);
                case "puzzles":
                    int avail = Puzzles.All.Count(x => Puzzles.Available(DB, x));
                    return Puzzles.All.Count(x => p.puzzlesSolved.Contains(x.id)) >= avail ? null : "puzzles:" + avail;
            }
            return null;
        }

        static readonly string[] NoticeModes = { "weekly", "boss", "puzzles" };

        /// <summary>Modes with something new the player hasn't looked at yet (shown as red dots).</summary>
        public static List<string> Unseen(CollectionData col)
        {
            if (col.progress.seenModes == null) col.progress.seenModes = new List<string>();
            var now = DateTime.Now;
            return NoticeModes.Where(m => { var k = NoticeKey(col, m, now); return k != null && !col.progress.seenModes.Contains(k); }).ToList();
        }

        /// <summary>Opening a mode clears its dot (until there is something new: a new week, a new boss, new puzzles).</summary>
        static bool MarkSeen(CollectionData col, string mode)
        {
            var key = NoticeKey(col, mode, DateTime.Now);
            if (key == null) return false;
            var seen = col.progress.seenModes ?? (col.progress.seenModes = new List<string>());
            if (seen.Contains(key)) return false;
            seen.RemoveAll(k => k.StartsWith(mode + ":"));   // forget older weeks/days
            seen.Add(key);
            return true;
        }

        // ------------------------------------------------------------------ shared pieces

        /// <summary>Decks the player can bring: their legal saved decks first, then the theme decks.</summary>
        static List<DeckList> PlayerDecks()
        {
            var db = DB;
            var col = CollectionStore.Data;
            var list = DeckStore.All().Where(d => Decks.Validate(db, d).Count == 0 &&
                                                  (!d.collectionOnly || Decks.CollectionProblems(db, d, col).Count == 0)).ToList();
            foreach (var t in Decks.ThemeTypes)
            {
                var d = Decks.Theme(db, t, 1);
                if (d != null) list.Add(d);
            }
            return list;
        }

        static Texture2D ModesArt(string name) => Resources.Load<Texture2D>("Modes/" + name);

        void Frame(string title, string subtitle, Color bgColor, Action back, bool hub = false)
        {
            UIKit.Clear(root);
            // the Game Modes artwork: the full picture on the hub, a soft blurred version behind each mode
            var art = ModesArt(hub ? "bg" : "bg_blur");
            frameBg = null;
            if (art != null) { frameBg = Fx.Raw(root, "Background", art, Color.white); frameBg.rectTransform.Place(0, 0, 1920, 1080); }
            else
            {
                var bg = UIKit.Box(root, "Bg", bgColor, null);
                bg.sprite = null;
                bg.rectTransform.Stretch();
                var glow = Fx.Raw(root, "Glow", Fx.Glow, new Color(1f, 0.8f, 0.4f, 0.10f));
                glow.rectTransform.PlaceCenter(960, 420, 1800, 900);
            }
            frameTitle = UIKit.Title(root, title);
            frameSub = null;
            if (!string.IsNullOrEmpty(subtitle))
            {
                var st = frameSub = UIKit.Label(root, subtitle, 21, new Color32(190, 205, 220, 255), TextAnchor.MiddleCenter);
                st.rectTransform.Place(300, hub ? 100 : 94, 1320, hub ? 36 : 56);
                var sh = st.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.7f);
                sh.effectDistance = new Vector2(1, -2);
            }
            coinsText = Coins.Hud(root, 1660, 30);
            UIKit.NavButton(root, back == null ? "Main menu" : "Game Modes", () => { if (back == null) app.ShowMainMenu(); else back(); });
        }

        Text frameTitle, frameSub;   // the current screen's title / subtitle (Frame)
        Graphic frameBg;             // the current screen's background (Frame)

        Image Panel(float x, float y, float w, float h)
        {
            var p = UIKit.Box(root, "Panel", UIKit.Panel, UIKit.Rounded);
            p.rectTransform.Place(x, y, w, h);
            return p;
        }

        Text Text(Transform parent, string s, int size, float x, float y, float w, float h, Color? c = null, TextAnchor a = TextAnchor.MiddleLeft, FontStyle st = FontStyle.Normal)
        {
            var t = UIKit.Label(parent, s, size, c ?? UIKit.Text, a, st);
            t.supportRichText = true;
            t.rectTransform.Place(x, y, w, h);
            return t;
        }

        Button Btn(Transform parent, string label, Action a, Color c, float x, float y, float w, float h, int size = 24)
        {
            var b = UIKit.MakeButton(parent, label, a, c, size);
            b.GetComponent<RectTransform>().Place(x, y, w, h);
            return b;
        }

        static readonly Dictionary<string, Sprite> skinSprites = new Dictionary<string, Sprite>();

        /// <summary>A picture from Resources/Modes as a sprite (border = 9-slice edges in pixels; zero = drawn whole).</summary>
        static Sprite SkinSprite(string name, Vector4 border)
        {
            if (skinSprites.TryGetValue(name, out var sp)) return sp;
            var tex = ModesArt(name);
            sp = tex == null ? null : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            skinSprites[name] = sp;
            return sp;
        }

        /// <summary>Gives a button the look of a piece of the artwork (keeps its label, click and disabled look).</summary>
        static void Skin(Button b, string art, Vector4 border)
        {
            var sp = SkinSprite(art, border);
            if (sp == null) return;
            var img = b.GetComponent<Image>();
            img.sprite = sp;
            img.type = border == Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
            img.color = Color.white;
            var frame = b.transform.Find("Frame");
            if (frame != null) Destroy(frame.gameObject);
        }

        static Sprite CellSprite(string name) => SkinSprite(name, new Vector4(16, 16, 16, 16));

        /// <summary>Survival's title decoration from the artwork: the crest above the title, the gold line and Poké Ball below.</summary>
        void TitleDecor()
        {
            var crest = ModesArt("title_crest");
            var line = ModesArt("title_line");
            var ball = ModesArt("title_ball");
            if (crest != null)
            {
                var c = Fx.Raw(root, "Crest", crest, Color.white);
                c.raycastTarget = false;
                c.rectTransform.Place(960 - crest.width / 2f, 12, crest.width, crest.height);
                if (frameTitle != null) c.transform.SetSiblingIndex(frameTitle.transform.GetSiblingIndex());   // behind the title
            }
            if (line != null)
            {
                var l = Fx.Raw(root, "TitleLine", line, Color.white);
                l.raycastTarget = false;
                l.rectTransform.Place(960 - line.width / 2f, 80, line.width, line.height);
                if (ball != null)
                {
                    var bl = Fx.Raw(root, "TitleBall", ball, Color.white);
                    bl.raycastTarget = false;
                    bl.rectTransform.Place(960 - line.width / 2f + (500 - 372) * 1.875f, 80 - 4 * 1.875f, ball.width, ball.height);
                }
            }
        }

        /// <summary>"Your deck: …" row that cycles through the player's decks.</summary>
        DeckList DeckPicker(Transform parent, float x, float y, float w)
        {
            var decks = PlayerDecks();
            if (decks.Count == 0) { Text(parent, "No legal deck - build one in the Deck Builder.", 22, x, y, w, 50, UIKit.Bad); return null; }
            deckPick = Mathf.Clamp(deckPick, 0, decks.Count - 1);
            Text(parent, "Your deck:", 22, x, y, 140, 56, null, TextAnchor.MiddleLeft, FontStyle.Bold);
            var left = Btn(parent, "◀", () => { deckPick = (deckPick + decks.Count - 1) % decks.Count; Build(); }, UIKit.Button, x + 132, y, 66, 56);
            var bar = Btn(parent, decks[deckPick].name, () => { deckPick = (deckPick + 1) % decks.Count; Build(); }, UIKit.Button, x + 202, y, w - 270, 56, 21);
            var right = Btn(parent, "▶", () => { deckPick = (deckPick + 1) % decks.Count; Build(); }, UIKit.Button, x + w - 64, y, 66, 56);
            Skin(left, "arrow_btn", Vector4.zero);
            Skin(right, "arrow_btn", Vector4.zero);
            Skin(bar, "deck_bar", new Vector4(32, 20, 32, 20));
            var d = decks[deckPick];
            string dt = Decks.MainType(DB, d);
            var typeRow = UIKit.IconRow(parent, 18, $"<color=#a0afbe>Deck type: {dt}</color>", UIKit.Energy(dt), d.collectionOnly ? "<color=#a0afbe>   ·   collection deck: Pokecoins ×1.5</color>" : "");
            typeRow.Place(x + 140, y + 60, w - 140, 28);
            return d.Clone();
        }

        RectTransform CardTile(Transform parent, CardData c, float x, float y, float w, float h, Action onClick = null)
        {
            var holder = UIKit.Rect(parent, "Card").Place(x, y, w, h);
            var v = CardView.Create(holder, c, w, h);
            v.Rect.Stretch();
            if (onClick != null)
            {
                var hit = UIKit.Box(holder, "Hit", new Color(0, 0, 0, 0));
                hit.rectTransform.Stretch();
                hit.Events().onClick = onClick;
            }
            return holder;
        }

        string DeckText(DeckList d, ICollection<string> owned = null)
        {
            var cards = Decks.Resolve(DB, d);
            var sb = new System.Text.StringBuilder();
            void Section(string title, IEnumerable<CardData> cs)
            {
                var list = cs.ToList();
                if (list.Count == 0) return;
                sb.Append($"<b>{title} ({list.Count})</b>\n");
                foreach (var g in list.GroupBy(c => c.name).OrderByDescending(g => g.Count()))
                {
                    var f = g.First();
                    string extra = f.IsPokemon ? $"  <color=#a8b8c8>{f.StageLabel}{(f.IsEx ? " ex" : "")} · HP {f.hp}</color>" : "";
                    string loan = owned != null && !f.IsBasicEnergy && !owned.Contains(f.id) ? "  <color=#ffb070>(borrowed)</color>" : "";
                    sb.Append($"  {g.Count()}× {g.Key}{extra}{loan}\n");
                }
                sb.Append("\n");
            }
            Section("Pokémon", cards.Where(c => c.IsPokemon));
            Section("Trainers", cards.Where(c => c.IsTrainer));
            Section("Energy", cards.Where(c => c.IsEnergy));
            return sb.ToString();
        }

        void ScrollText(string s, float x, float y, float w, float h)
        {
            var sr = UIKit.MakeScroll(root, true, out var content, UIKit.Panel);
            sr.GetComponent<RectTransform>().Place(x, y, w, h);
            UIKit.VList(content, 0, 16);
            var t = UIKit.Label(content, s, 19, UIKit.Text, TextAnchor.UpperLeft);
            t.supportRichText = true;
            t.verticalOverflow = VerticalWrapMode.Overflow;
        }

        void Build()
        {
            switch (view)
            {
                case "speed": BuildSpeed(); break;
                case "mystery": BuildMystery(); break;
                case "survival": BuildSurvival(); break;
                case "weekly": BuildWeekly(); break;
                case "boss": BuildBoss(); break;
                case "puzzles": BuildPuzzles(); break;
                case "draft": case "sealed": BuildLimited(view); break;
                case "bet": BuildBet(); break;
                default: view = "hub"; BuildHub(); break;
            }
        }

        // ------------------------------------------------------------------ hub

        void BuildHub()
        {
            Frame("Game Modes", "New ways to play - every mode gives Pokecoins, and most give packs.", new Color32(20, 26, 44, 255), null, hub: true);
            var p = Col.progress;
            var now = DateTime.Now;
            var rule = Modes.ThisWeek(now);
            var boss = Modes.TodayBoss(db, now);
            var run = p.limited;
            int puzzlesAvail = Puzzles.All.Count(x => Puzzles.Available(db, x));
            int solved = Puzzles.All.Count(x => p.puzzlesSolved.Contains(x.id));
            bool weeklyDone = p.weeklyWonWeek == "w" + Modes.WeekNumber(now);
            bool bossDone = p.bossWonDay == Progress.Day(now);
            var unseen = Unseen(Col);

            var tiles = new (string id, string title, string desc, string status, Color color, bool hot)[]
            {
                ("speed", "Speed Match", "40-card decks and only 3 Prize cards - a full game in a few minutes.", "Win: 1 pack", new Color32(200, 120, 40, 255), false),
                ("mystery", "Mystery Deck", "You and the computer both get a surprise deck. Adapt and win!", "Normal rewards", new Color32(120, 80, 170, 255), false),
                ("survival", "Survival", "Keep winning with one deck against tougher and tougher opponents.", p.survivalActive ? $"Run in progress: round {p.survivalRound}" : $"Best run: {p.Stat("survivalBest")} wins", new Color32(170, 60, 60, 255), p.survivalActive),
                ("weekly", "Weekly Challenge", $"This week: {rule.title} - {rule.text}", weeklyDone ? "This week's prize claimed" : "First win: " + Modes.WeeklyFirstWin.Short(), new Color32(40, 130, 150, 255), !weeklyDone),
                ("boss", "Boss Battle", boss != null ? $"Today's boss: {boss.name} with {(int)(boss.hp * Modes.BossHpMultiplier)} HP." : "No boss today.", bossDone ? "Beaten today - new boss tomorrow" : "Prize: " + Modes.BossReward.Short(), new Color32(150, 40, 90, 255), boss != null && !bossDone),
                ("puzzles", "Puzzles", "Win in one turn from a set position. Think it through!", $"{solved}/{puzzlesAvail} solved", new Color32(60, 120, 80, 255), solved < puzzlesAvail),
                ("draft", "Booster Draft", $"Pick cards one at a time from {Modes.DraftPacks} packs, build a 40-card deck, play {Modes.DraftMatches} matches. Keep what you draft!",
                    run.active && run.mode == "draft" ? (run.drafting ? $"Drafting: pack {run.packIndex + 1}/{Modes.DraftPacks}" : $"In progress: {run.wins}–{run.losses}") : $"Entry: {Modes.DraftCost} Pokecoins", new Color32(56, 92, 160, 255), run.active && run.mode == "draft"),
                ("sealed", "Sealed", $"Open {Modes.SealedPacks} boosters, build a deck from them only, and play until {Modes.SealedMaxWins} wins or {Modes.SealedMaxLosses} losses.",
                    run.active && run.mode == "sealed" ? $"In progress: {run.wins}–{run.losses}" : $"Entry: {Modes.SealedCost} Pokecoins (cards are yours)", new Color32(150, 110, 30, 255), run.active && run.mode == "sealed"),
                ("bet", "Watch & Bet", "Watch the computer play itself and bet Pokecoins on the winner.", $"Bets up to {Modes.MaxBet:N0} · pays ×{Modes.MinMultiplier:0.0}–×{Modes.MaxMultiplier:0.0}", new Color32(180, 150, 40, 255), false),
            };
            // tiles laid out exactly as in the Game Modes picture (1.875× scale); text is always written by the game
            float[] colX = { 13, 340, 667 }, rowY = { 82, 244, 407 };
            const float TW = 318 * 1.875f, TH = 156 * 1.875f;
            for (int i = 0; i < tiles.Length; i++)
            {
                var t = tiles[i];
                var id = t.id;
                var tex = ModesArt("tile_" + id);
                Graphic tile;
                if (tex != null)
                {
                    float x = (colX[i % 3] - 4) * 1.875f, y = (rowY[i / 3] - 4) * 1.875f + 3;
                    var raw = Fx.Raw(root, t.title, tex, Color.white);
                    raw.raycastTarget = true;
                    raw.rectTransform.PlaceCenter(x + TW / 2, y + TH / 2, TW, TH);
                    tile = raw;
                    var ev = raw.Events();
                    ev.onClick = () => Go(id);
                    ev.onEnter = () => { if (raw != null) raw.rectTransform.localScale = Vector3.one * 1.025f; };
                    ev.onExit = () => { if (raw != null) raw.rectTransform.localScale = Vector3.one; };
                    var tt = raw.transform;
                    // the tile's own coordinates start at its top-left corner
                    var holder = UIKit.Rect(tt, "Text");
                    holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.5f);
                    holder.pivot = new Vector2(0, 1);
                    holder.sizeDelta = new Vector2(TW, TH);
                    holder.anchoredPosition = new Vector2(-TW / 2, TH / 2);
                    Shadowed(Text(holder, t.title, 36, 48, 30, 520, 56, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold));
                    var d = Shadowed(Text(holder, t.desc, 21, 26, 90, 545, 74, new Color32(236, 240, 245, 255), TextAnchor.UpperLeft));
                    d.horizontalOverflow = HorizontalWrapMode.Wrap;
                    Shadowed(Text(holder, t.status, 22, 26, 232, 560, 42, t.hot ? UIKit.Accent : new Color32(212, 218, 226, 255), TextAnchor.MiddleLeft, FontStyle.Bold));
                    if (unseen.Contains(id)) RewardUI.Badge(raw.rectTransform, 1);
                    continue;
                }
                // without the artwork: the original drawn tiles
                const float W = 560, H = 270, gx = 30, gy = 22;
                float x0 = (1920 - 3 * W - 2 * gx) / 2, y0 = 150;
                float bx = x0 + (i % 3) * (W + gx), by = y0 + (i / 3) * (H + gy);
                var box = UIKit.Box(root, t.title, t.color * 0.55f + new Color(0, 0, 0, 0.45f), UIKit.Rounded);
                box.rectTransform.Place(bx, by, W, H);
                var baseC = box.color;
                var bev = box.Events();
                bev.onClick = () => Go(id);
                bev.onEnter = () => { if (box != null) box.color = t.color * 0.8f + new Color(0, 0, 0, 0.2f); };
                bev.onExit = () => { if (box != null) box.color = baseC; };
                var stripe = UIKit.Box(box.transform, "Stripe", t.color, UIKit.RoundedSmall);
                stripe.raycastTarget = false;
                stripe.rectTransform.Place(20, 22, 10, 56);
                Text(box.transform, t.title, 34, 44, 18, W - 60, 60, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold).raycastTarget = false;
                var bd = Text(box.transform, t.desc, 20, 24, 88, W - 48, 110, UIKit.Text, TextAnchor.UpperLeft);
                bd.raycastTarget = false;
                bd.horizontalOverflow = HorizontalWrapMode.Wrap;
                Text(box.transform, t.status, 21, 24, H - 60, W - 48, 40, t.hot ? UIKit.Accent : UIKit.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold).raycastTarget = false;
                if (unseen.Contains(id)) RewardUI.Badge(box.rectTransform, 1);
            }
        }

        static Text Shadowed(Text t)
        {
            t.raycastTarget = false;
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.75f);
            sh.effectDistance = new Vector2(2, -2);
            return t;
        }

        // ------------------------------------------------------------------ Speed Match

        void BuildSpeed()
        {
            Frame("Speed Match", $"Both decks are cut down to {Modes.SpeedDeckSize} cards and each player needs only {Modes.SpeedPrizes} Prize cards. Win: 1 pack + Pokecoins.", new Color32(40, 26, 16, 255), () => Go("hub"));
            var p = Panel(460, 200, 1000, 560);
            var deck = DeckPicker(p.transform, 40, 40, 920);
            Text(p.transform, "Difficulty", 22, 40, 160, 200, 40, null, TextAnchor.MiddleLeft, FontStyle.Bold);
            float dx = 240;
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            {
                var dd = d;
                Btn(p.transform, (d == speedDiff ? "> " : "") + d, () => { speedDiff = dd; Build(); }, d == speedDiff ? App.DiffColor(d) : App.DiffColor(d) * 0.5f + new Color(0, 0, 0, 0.5f), dx, 156, 220, 50);
                dx += 230;
            }
            Text(p.transform, "Your deck keeps about two thirds of each card; Energy fills the rest. Harder opponents give more Pokecoins.", 20, 40, 240, 920, 70, UIKit.TextDim, TextAnchor.UpperLeft);
            var go = Btn(p.transform, "Start Speed Match", () => { if (deck != null) StartSpeed(app, deck, speedDiff); }, UIKit.ButtonHot, 300, 400, 400, 90, 32);
            go.interactable = deck != null;
        }

        static void StartSpeed(App app, DeckList deck, Difficulty diff)
        {
            var rng = new System.Random();
            var mine = Modes.SpeedDeck(DB, deck);
            var theirs = Modes.SpeedDeck(DB, Decks.ForDifficulty(DB, diff, deck, rng.Next(100000)));
            app.StartGame(mine, theirs, new MatchInfo
            {
                mode = "speed", difficulty = diff, aiDelay = 350, deckType = Decks.MainType(DB, deck), collectionDeck = false,
                configure = Modes.ConfigureSpeed, title = $"Speed Match · {diff}",
                replay = () => StartSpeed(app, deck, diff),
                next = () => app.ShowModes("hub"), nextLabel = "Game Modes",
            });
        }

        // ------------------------------------------------------------------ Mystery Deck

        void BuildMystery()
        {
            Frame("Mystery Deck", "Neither you nor the computer knows which deck you'll get until the game starts. Normal difficulty, normal rewards.", new Color32(30, 20, 44, 255), () => Go("hub"));
            var p = Panel(560, 240, 800, 460);
            Text(p.transform, "?", 200, 0, 20, 800, 240, new Color(0.8f, 0.6f, 1f, 0.8f), TextAnchor.MiddleCenter, FontStyle.Bold);
            Text(p.transform, "Half the time a random deck from every card, half the time a theme deck from one random album.", 20, 40, 260, 720, 60, UIKit.TextDim, TextAnchor.MiddleCenter);
            Btn(p.transform, "Deal me a mystery deck!", () => StartMystery(app), UIKit.ButtonHot, 180, 340, 440, 90, 30);
        }

        static void StartMystery(App app)
        {
            var rng = new System.Random();
            var mine = Modes.MysteryDeck(DB, rng);
            var theirs = Modes.MysteryDeck(DB, rng);
            theirs.name = "Mystery Deck";
            app.StartGame(mine, theirs, new MatchInfo
            {
                mode = "mystery", difficulty = Difficulty.Normal, aiDelay = 350, title = "Mystery Deck",
                replay = () => StartMystery(app), next = () => app.ShowModes("hub"), nextLabel = "Game Modes",
            });
        }

        // ------------------------------------------------------------------ Survival

        void BuildSurvival()
        {
            var p = Col.progress;
            Frame("Survival", "One deck, one life. Each win takes you to a tougher round: rounds 1–2 Easy, 3–5 Normal, 6+ Hard. A loss ends the run.", new Color32(40, 16, 18, 255), () => Go("hub"));
            var survivalArt = ModesArt("survival_bg");
            if (survivalArt != null) { BuildSurvivalArt(survivalArt); return; }
            // the Survival panel artwork (frame, Poké Balls, Charizard & Lucario) from Modes/survival_panel; plain panel if missing
            var art = ModesArt("survival_panel");
            Image panel;
            if (art != null)
            {
                Fx.Raw(root, "PanelArt", art, Color.white).rectTransform.Place(337.5f, 157.5f, art.width, art.height);
                panel = UIKit.Rect(root, "Panel").Place(360, 180, 1200, 640).gameObject.AddComponent<Image>();
                panel.color = new Color(0, 0, 0, 0);
            }
            else panel = Panel(360, 180, 1200, 640);
            var t = panel.transform;
            TitleDecor();
            Text(t, $"Best run ever: {p.Stat("survivalBest")} wins", 22, 40, 20, 1120, 40, UIKit.TextDim);
            // reward ladder: green = Easy, blue = Normal, red = Hard; the round you're on glows gold, cleared rounds are dimmed
            for (int r = 1; r <= 9; r++)
            {
                bool cur = p.survivalActive && r == p.survivalRound, done = p.survivalActive && r < p.survivalRound;
                var dif = Modes.SurvivalDifficulty(r);
                // a rounded dark tile with a thin border in the difficulty's colour (gold = the round you're on)
                Color ringCol = cur ? new Color32(255, 200, 70, 255) : dif == Difficulty.Easy ? new Color32(100, 170, 110, 255) : dif == Difficulty.Normal ? new Color32(100, 140, 200, 255) : new Color32(190, 90, 80, 255);
                Color difCol = dif == Difficulty.Easy ? new Color32(110, 190, 125, 255) : dif == Difficulty.Normal ? new Color32(115, 140, 220, 255) : new Color32(230, 90, 75, 255);
                float cx = 37.5f + (r - 1) * 123.75f, cy = 63.75f, cs = 112.5f;
                var fillSp = CellSprite("cell_fill");
                Image cell;
                if (fillSp != null)
                {
                    cell = UIKit.Rect(t, "Round").Place(cx, cy, cs, cs).gameObject.AddComponent<Image>();
                    cell.sprite = fillSp; cell.type = Image.Type.Sliced;
                    cell.color = done ? new Color32(40, 44, 50, 220) : new Color32(58, 64, 72, 235);
                    var ring = UIKit.Rect(cell.transform, "Ring").Stretch().gameObject.AddComponent<Image>();
                    ring.sprite = CellSprite("cell_ring"); ring.type = Image.Type.Sliced; ring.raycastTarget = false;
                    ring.color = done ? ringCol * 0.6f : ringCol;
                }
                else
                {
                    cell = RewardUI.Framed(t, "Round", cur ? "gold" : dif == Difficulty.Easy ? "green" : dif == Difficulty.Normal ? "blue" : "red", UIKit.Panel);
                    cell.rectTransform.Place(cx, cy, cs, cs);
                }
                if (cur) RewardUI.GlowBehind(t, cell.rectTransform, new Color(1f, 0.8f, 0.3f, 0.9f), 50);
                Text(cell.transform, "Round " + r, 19, 0, 8, cs, 26, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                Text(cell.transform, done ? "<color=#7fe39a>Cleared</color>" : dif.ToString(), 16, 0, 32, cs, 22, difCol, TextAnchor.MiddleCenter);
                var rw = Text(cell.transform, Modes.SurvivalReward(r).Short(), 15, 8, 58, cs - 16, 46, new Color32(232, 202, 120, 255), TextAnchor.MiddleCenter);
                rw.resizeTextForBestFit = true; rw.resizeTextMinSize = 11; rw.resizeTextMaxSize = 15;
            }
            Text(t, "…and it keeps going: 25 × round Pokecoins, a booster every 3rd round.", 18, 40, 184, 1120, 30, UIKit.TextDim);

            if (p.survivalActive)
            {
                int round = p.survivalRound;
                Text(t, $"Run in progress with <b>{p.survivalDeckName}</b>", 26, 40, 240, 1120, 44);
                Text(t, $"Next: round {round} - {Modes.SurvivalDifficulty(round)} opponent. Win to get {Modes.SurvivalReward(round).Short()}.", 22, 40, 290, 1120, 40, UIKit.Accent);
                var fight = Btn(t, $"Fight round {round}", () => StartSurvivalRound(app), UIKit.ButtonHot, 40, 392, 440, 99, 32);
                Skin(fight, "start_btn", Vector4.zero);
Sparks(t, fight.GetComponent<RectTransform>());
                var ab = Btn(t, confirmAbandon ? "Click again to end the run" : "End this run", () =>
                {
                    if (!confirmAbandon) { confirmAbandon = true; Build(); return; }
                    p.survivalActive = false;
                    CollectionStore.Save();
                    Go("survival");
                }, confirmAbandon ? (Color)UIKit.Bad : new Color32(80, 80, 80, 255), 510, 406, 330, 70, 22);
            }
            else
            {
                var deck = DeckPicker(t, 40, 240, 1120);
                var go = Btn(t, "Start a Survival run", () =>
                {
                    if (deck == null) return;
                    Modes.StartSurvival(Col, deck);
                    CollectionStore.Save();
                    StartSurvivalRound(app);
                }, UIKit.ButtonHot, 362, 392, 485, 99, 32);
                Skin(go, "start_btn", Vector4.zero);
                go.interactable = deck != null;
Sparks(t, go.GetComponent<RectTransform>());
            }
        }

        /// <summary>The golden lightning rim from the Survival artwork (Modes/start_sparks), fitted around a button.</summary>
        void Sparks(Transform parent, RectTransform button)
        {
            var tex = ModesArt("start_sparks");
            if (tex == null) { RewardUI.GlowBehind(parent, button, new Color(1f, 0.75f, 0.25f, 0.8f), 80); return; }
            RewardUI.GlowBehind(parent, button, new Color(1f, 0.72f, 0.25f, 0.45f), 90);
            // in the design the button picture (510 × 125) sits at (24.4, 43.4) inside the 555 × 204 sparks picture
            float sx = button.sizeDelta.x / 510f, sy = button.sizeDelta.y / 125f;
            var raw = Fx.Raw(parent, "Sparks", tex, Color.white);
            raw.raycastTarget = false;
            raw.transform.SetSiblingIndex(button.GetSiblingIndex());
            raw.rectTransform.Place(button.anchoredPosition.x - 24.4f * sx, -button.anchoredPosition.y - 43.4f * sy, 555f * sx, 204f * sy);
        }

        // ---- Survival drawn over the full-screen artwork (Modes/survival_bg: background, title, panel, Charizard & Lucario).
        // Everything below is placed at the exact spots measured on the design (1920×1080).

        /// <summary>A line of text whose middle sits at cy.</summary>
        Text At(string s, int size, float x, float cy, float w, Color c, TextAnchor a = TextAnchor.MiddleLeft, FontStyle st = FontStyle.Normal)
        {
            var t = Text(root, s, size, x, cy - size, w, size * 2, c, a, st);
            t.raycastTarget = false;
            return t;
        }

        static void StartLook(Button b)
        {
            var l = b.GetComponentInChildren<Text>();
            if (l == null) return;
            l.color = new Color32(255, 250, 232, 255);
            l.rectTransform.Stretch(0, 0, 13, 14);   // the words sit where they are in the design (a little left of / above the picture's centre)
            // a soft dark shadow under the words, like the design (the button already gives the label a shadow)
            var sh = l.GetComponent<Shadow>();
            if (sh != null) { sh.effectColor = new Color(0.2f, 0.08f, 0f, 0.75f); sh.effectDistance = new Vector2(1.5f, -2.5f); }
        }

        void BuildSurvivalArt(Texture2D art)
        {
            var p = Col.progress;
            var bgImg = Fx.Raw(root, "SurvivalArt", art, Color.white);
            bgImg.raycastTarget = false;
            bgImg.rectTransform.Place(0, 0, 1920, 1080);
            // right above the screen's background, under everything else (the old screen's pieces are still
            // being removed this frame, so place it by the background, not by a fixed position)
            if (frameBg != null) bgImg.transform.SetSiblingIndex(frameBg.transform.GetSiblingIndex() + 1);
            else bgImg.transform.SetAsFirstSibling();
            if (frameTitle != null) frameTitle.gameObject.SetActive(false);   // the title (with its crest and Poké Ball) is in the artwork
            if (frameSub != null) { frameSub.rectTransform.Place(300, 87, 1320, 56); frameSub.fontSize = 22; }
            Color dim = UIKit.TextDim;

            At($"Best run ever: {p.Stat("survivalBest")} wins", 22, 400, 209.5f, 900, dim);

            // round tiles (from the artwork): green = Easy, blue = Normal, red = Hard; the round you're on gets a gold ring
            for (int r = 1; r <= 9; r++)
            {
                bool cur = p.survivalActive && r == p.survivalRound, done = p.survivalActive && r < p.survivalRound;
                var dif = Modes.SurvivalDifficulty(r);
                float tx = 398 + (r - 1) * 124f, ty = 244;
                var tex = ModesArt(dif == Difficulty.Easy ? "tile_easy" : dif == Difficulty.Normal ? "tile_normal" : "tile_hard");
                if (tex != null)
                {
                    var tile = Fx.Raw(root, "Round", tex, done ? new Color(0.6f, 0.6f, 0.6f, 1) : Color.white);
                    tile.raycastTarget = false;
                    tile.rectTransform.Place(tx - 4, ty - 4, 122, 122);
                }
                if (cur)
                {
                    var ring = UIKit.Rect(root, "Current").Place(tx, ty, 114, 114).gameObject.AddComponent<Image>();
                    ring.sprite = CellSprite("cell_ring"); ring.type = Image.Type.Sliced; ring.raycastTarget = false;
                    ring.color = new Color32(255, 205, 80, 255);
                    RewardUI.GlowBehind(root, ring.rectTransform, new Color(1f, 0.8f, 0.3f, 0.9f), 50);
                }
                Color difCol = dif == Difficulty.Easy ? new Color32(135, 172, 152, 255) : dif == Difficulty.Normal ? new Color32(116, 132, 175, 255) : new Color32(214, 100, 100, 255);
                At("Round " + r, 17, tx, 263.5f, 114, new Color32(250, 252, 254, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
                At(done ? "<color=#7fe39a>Cleared</color>" : dif.ToString(), 16, tx, 288.5f, 114, difCol, TextAnchor.MiddleCenter);
                var rw = Text(root, Modes.SurvivalReward(r).Short(), 14, tx + 6, 327.5f - 22, 102, 44, new Color32(222, 200, 140, 255), TextAnchor.MiddleCenter);
                rw.raycastTarget = false;
            }
            At("…and it keeps going: 25 × round Pokecoins, a booster every 3rd round.", 18, 400, 377.5f, 1100, dim);

            if (p.survivalActive)
            {
                int round = p.survivalRound;
                At($"Run in progress with <b>{p.survivalDeckName}</b>", 24, 399, 440, 1000, Color.white);
                At($"Next: round {round} - {Modes.SurvivalDifficulty(round)} opponent. Win to get {Modes.SurvivalReward(round).Short()}.", 20, 399, 486, 1000, UIKit.Accent);
                var fight = Btn(root, $"Fight round {round}", () => StartSurvivalRound(app), UIKit.ButtonHot, 710.6f, 564.5f, 510, 125, 31);
                Skin(fight, "start_btn", Vector4.zero);
                StartLook(fight);
                Sparks(root, fight.GetComponent<RectTransform>());
                Btn(root, confirmAbandon ? "Click again to end the run" : "End this run", () =>
                {
                    if (!confirmAbandon) { confirmAbandon = true; Build(); return; }
                    p.survivalActive = false;
                    CollectionStore.Save();
                    Go("survival");
                }, confirmAbandon ? (Color)UIKit.Bad : new Color32(80, 80, 80, 255), 797, 702, 336, 60, 21);
                return;
            }

            // deck choice: the artwork's bar and arrow buttons
            var decks = PlayerDecks();
            DeckList deck = null;
            if (decks.Count == 0) At("No legal deck - build one in the Deck Builder.", 22, 399, 449, 1000, UIKit.Bad);
            else
            {
                deckPick = Mathf.Clamp(deckPick, 0, decks.Count - 1);
                deck = decks[deckPick];
                At("Your deck:", 21, 399, 449, 200, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                var left = Btn(root, "◀", () => { deckPick = (deckPick + decks.Count - 1) % decks.Count; Build(); }, UIKit.Button, 530.6f, 421, 67.5f, 58.5f);
                var bar = Btn(root, deck.name, () => { deckPick = (deckPick + 1) % decks.Count; Build(); }, UIKit.Button, 600, 421, 849, 58.5f, 21);
                var right = Btn(root, "▶", () => { deckPick = (deckPick + 1) % decks.Count; Build(); }, UIKit.Button, 1455, 421, 67.5f, 58.5f);
                Skin(left, "arrow_btn", Vector4.zero);
                Skin(right, "arrow_btn", Vector4.zero);
                Skin(bar, "deck_bar", new Vector4(32, 20, 32, 20));
                string dt = Decks.MainType(DB, deck);
                var typeText = At($"Deck type: {dt}", 18, 540, 493, 400, dim);
                float iconX = 540 + typeText.preferredWidth + 8;
                var leafTex = Resources.Load<Texture2D>("UI/motif_" + dt.ToLowerInvariant());
                if (leafTex != null)
                {
                    var leaf = Fx.Raw(root, "TypeIcon", leafTex, Color.white);
                    leaf.raycastTarget = false;
                    leaf.rectTransform.PlaceCenter(iconX + 13, 494, 28, 28);
                    iconX += 30;
                }
                if (deck.collectionOnly) At("·   collection deck: Pokecoins ×1.5", 18, iconX + 8, 493, 500, dim);
            }
            var go = Btn(root, "Start a Survival run", () =>
            {
                if (deck == null) return;
                Modes.StartSurvival(Col, deck);
                CollectionStore.Save();
                StartSurvivalRound(app);
            }, UIKit.ButtonHot, 710.6f, 564.5f, 510, 125, 31);
            Skin(go, "start_btn", Vector4.zero);
            StartLook(go);
            Sparks(root, go.GetComponent<RectTransform>());
            go.interactable = deck != null;
        }

        static void StartSurvivalRound(App app)
        {
            var col = CollectionStore.Data;
            var p = col.progress;
            if (!p.survivalActive) { app.ShowModes("survival"); return; }
            var deck = new DeckList { name = p.survivalDeckName, cards = new List<string>(p.survivalDeck) };
            var diff = Modes.SurvivalDifficulty(p.survivalRound);
            var rng = new System.Random();
            var opp = Decks.ForDifficulty(DB, diff, deck, rng.Next(100000));
            MatchInfo info = null;
            info = new MatchInfo
            {
                mode = "survival", difficulty = diff, aiDelay = 350, title = $"Survival · round {p.survivalRound} · {diff}",
                rightName = $"Round {p.survivalRound} ({diff})",
                finish = (g, won) =>
                {
                    var lines = Modes.FinishSurvival(col, DB, info, won && !g.isDraw, g.players[0], new System.Random());
                    info.nextLabel = col.progress.survivalActive ? $"Round {col.progress.survivalRound}" : "Back to Survival";
                    return lines;
                },
                next = () => StartSurvivalRound(app),
            };
            app.StartGame(deck, opp, info);
        }

        // ------------------------------------------------------------------ Weekly Challenge

        void BuildWeekly()
        {
            var now = DateTime.Now;
            var rule = Modes.ThisWeek(now);
            bool done = Col.progress.weeklyWonWeek == "w" + Modes.WeekNumber(now);
            int daysLeft = 7 - (int)((now.Date - new DateTime(2024, 1, 1)).TotalDays % 7);
            Frame("Weekly Challenge", $"A special rule every week. The first win of the week pays {Modes.WeeklyFirstWin.Short()}; later wins give a pack. New rule in {daysLeft} day{(daysLeft == 1 ? "" : "s")}.", new Color32(14, 34, 40, 255), () => Go("hub"));
            var p = Panel(360, 180, 1200, 700);
            var t = p.transform;
            Text(t, rule.title, 44, 40, 20, 1120, 64, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            Text(t, rule.text + (rule.prizes != 6 ? $"  ({rule.prizes} Prize cards)" : ""), 26, 40, 90, 1120, 44);
            Text(t, done ? "<color=#7fe39a>You've claimed this week's big prize.</color> Wins still give a pack." : "Big prize not claimed yet!", 22, 40, 140, 1120, 40, UIKit.TextDim);
            Text(t, "Choose your deck type (both decks follow this week's rule):", 22, 40, 200, 1120, 40, null, TextAnchor.MiddleLeft, FontStyle.Bold);
            var types = Modes.WeeklyTypes(rule);
            weeklyType = Mathf.Clamp(weeklyType, 0, types.Length - 1);
            for (int i = 0; i < types.Length; i++)
            {
                int idx = i;
                var c = UIKit.TypeColor(types[i]);
                Btn(t, (i == weeklyType ? "> " : "") + types[i], () => { weeklyType = idx; Build(); }, i == weeklyType ? c : c * 0.5f + new Color(0, 0, 0, 0.5f), 40 + (i % 5) * 224, 250 + (i / 5) * 62, 214, 52, 22);
            }
            var type = types[weeklyType];
            Btn(t, "Start the challenge", () => StartWeekly(app, type), UIKit.ButtonHot, 360, 520, 480, 90, 32);
        }

        static void StartWeekly(App app, string type)
        {
            var now = DateTime.Now;
            var rule = Modes.ThisWeek(now);
            var rng = new System.Random();
            var mine = Modes.WeeklyDeck(DB, rule, type, 1 + rng.Next(3));
            var opp = Modes.WeeklyOpponent(DB, rule, mine, rng);
            MatchInfo info = null;
            info = new MatchInfo
            {
                mode = "weekly", difficulty = Difficulty.Normal, aiDelay = 350, title = "Weekly Challenge: " + rule.title,
                configure = g => g.prizeCount = rule.prizes,
                finish = (g, won) => Modes.FinishWeekly(CollectionStore.Data, DB, info, won && !g.isDraw, g.players[0], DateTime.Now, new System.Random()),
                replay = () => StartWeekly(app, type),
                next = () => app.ShowModes("weekly"), nextLabel = "Weekly Challenge",
            };
            app.StartGame(mine, opp, info);
        }

        // ------------------------------------------------------------------ Boss battle

        void BuildBoss()
        {
            var now = DateTime.Now;
            var boss = Modes.TodayBoss(db, now);
            bool done = Col.progress.bossWonDay == Progress.Day(now);
            Frame("Boss Battle", "One giant Pokémon with a huge pile of HP. It takes no Prize cards - you lose only if it Knocks Out every Pokémon you have in play (or you run out of cards).", new Color32(36, 12, 26, 255), () => Go("hub"));
            if (boss == null) { Text(root, "No boss could be found in your card database.", 28, 0, 400, 1920, 60, UIKit.TextDim, TextAnchor.MiddleCenter); return; }
            var glow = Fx.Raw(root, "BossGlow", Fx.Glow, UIKit.TypeColor(boss.MainType) * new Color(1, 1, 1, 0.5f));
            glow.rectTransform.PlaceCenter(460, 560, 900, 900);
            CardTile(root, boss, 200, 190, 520, 726);
            var p = Panel(800, 190, 960, 726);
            var t = p.transform;
            Text(t, $"Today's boss: {boss.name}", 40, 40, 20, 880, 60, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            int hp = (int)(boss.hp * Modes.BossHpMultiplier);
            Text(t, $"HP: {boss.hp} → <b>{hp}</b>   ·   starts with {Modes.BossStartEnergy} Energy attached   ·   {boss.MainType} type", 24, 40, 90, 880, 40);
            Text(t, "Its deck is all Energy, so it powers up every turn. Hit it hard and fast, and keep Pokémon on your Bench.", 21, 40, 140, 880, 64, UIKit.TextDim, TextAnchor.UpperLeft);
            Text(t, done ? "<color=#7fe39a>Beaten today!</color> Rematches give 50 Pokecoins. A new boss arrives tomorrow."
                         : $"First win today: <b>{Modes.BossReward.Short()}</b>", 24, 40, 220, 880, 44, UIKit.Accent);
            var deck = DeckPicker(t, 40, 300, 880);
            var go = Btn(t, done ? "Rematch" : "Challenge the boss!", () => { if (deck != null) StartBoss(app, deck); }, UIKit.ButtonHot, 240, 500, 480, 100, 32);
            go.interactable = deck != null;
        }

        static void StartBoss(App app, DeckList deck)
        {
            var boss = Modes.TodayBoss(DB, DateTime.Now);
            if (boss == null) return;
            MatchInfo info = null;
            info = new MatchInfo
            {
                mode = "boss", difficulty = Difficulty.Normal, aiDelay = 350, title = "Boss Battle: " + boss.name,
                rightName = boss.name + " (BOSS)",
                configure = g => Modes.ConfigureBoss(g, boss),
                finish = (g, won) => Modes.FinishBoss(CollectionStore.Data, DB, info, won && !g.isDraw, g.players[0], DateTime.Now, new System.Random()),
                replay = () => StartBoss(app, deck.Clone()),
                next = () => app.ShowModes("boss"), nextLabel = "Boss details",
            };
            app.StartGame(deck, Modes.BossDeck(DB, boss), info);
        }

        // ------------------------------------------------------------------ Puzzles

        void BuildPuzzles()
        {
            var list = Puzzles.All.Where(x => Puzzles.Available(db, x)).ToList();
            var solvedSet = Col.progress.puzzlesSolved;
            Frame("Puzzles", $"Win this turn from a set position. You can see everything - find the right order of moves. Solved {list.Count(x => solvedSet.Contains(x.id))} of {list.Count}.", new Color32(16, 34, 24, 255), () => Go("hub"));
            if (list.Count == 0) { Text(root, "These puzzles need cards that aren't in your card database.", 28, 0, 400, 1920, 60, UIKit.TextDim, TextAnchor.MiddleCenter); return; }
            puzzlePick = Mathf.Clamp(puzzlePick, 0, list.Count - 1);
            for (int i = 0; i < list.Count; i++)
            {
                int idx = i;
                var pz = list[i];
                bool solved = solvedSet.Contains(pz.id);
                var c = i == puzzlePick ? (Color)UIKit.ButtonHot : solved ? new Color32(50, 120, 70, 255) : UIKit.Button;
                var b = Btn(root, $"{i + 1}. {pz.title}{(solved ? "  ✓" : "")}", () => { puzzlePick = idx; showHint = false; Build(); }, c, 60 + (i % 2) * 330, 170 + (i / 2) * 76, 320, 66, 21);
            }
            var p = list[puzzlePick];
            var panel = Panel(760, 170, 1100, 760);
            var t = panel.transform;
            Text(t, $"Puzzle {puzzlePick + 1}: {p.title}", 40, 40, 20, 1020, 60, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            Text(t, p.goal, 28, 40, 90, 1020, 44);
            Text(t, solvedSet.Contains(p.id) ? "<color=#7fe39a>Solved!</color> You can play it again any time." : "First solve prize: " + p.reward.Short(), 22, 40, 140, 1020, 40, UIKit.TextDim);
            string Mon(PuzzleMon m) { var c = db.Get(m.id); var n = c != null ? c.name : m.id; return n + (m.energy.Length > 0 ? $" ({m.energy.Length} Energy)" : "") + (m.damage > 0 ? $" [{m.damage} damage]" : ""); }
            string Names(IEnumerable<string> ids) => string.Join(", ", ids.Select(id => id.StartsWith("energy-") ? "Basic Energy" : db.Get(id)?.name ?? id));
            var sb = new System.Text.StringBuilder();
            sb.Append($"<b>Your Active:</b> {Mon(p.myActive)}\n");
            if (p.myBench.Length > 0) sb.Append($"<b>Your Bench:</b> {string.Join(", ", p.myBench.Select(Mon))}\n");
            sb.Append($"<b>Your hand:</b> {Names(p.hand)}\n");
            sb.Append($"<b>Opponent's Active:</b> {Mon(p.oppActive)}\n");
            if (p.oppBench.Length > 0) sb.Append($"<b>Opponent's Bench:</b> {string.Join(", ", p.oppBench.Select(Mon))}\n");
            sb.Append($"<b>Prize cards left to take:</b> {p.prizesLeft}");
            Text(t, sb.ToString(), 22, 40, 190, 1020, 300, UIKit.Text, TextAnchor.UpperLeft).horizontalOverflow = HorizontalWrapMode.Wrap;
            if (showHint) Text(t, "Hint: " + p.hint, 22, 40, 500, 1020, 60, UIKit.Accent, TextAnchor.UpperLeft);
            else Btn(t, "Show a hint", () => { showHint = true; Build(); }, UIKit.Button, 40, 500, 260, 56, 22);
            var pz2 = p;
            Btn(t, "Play this puzzle", () => StartPuzzle(app, pz2), UIKit.ButtonHot, 560, 620, 480, 100, 32);
        }

        static void StartPuzzle(App app, PuzzleDef p)
        {
            var empty = new DeckList { name = "Puzzle", cards = new List<string>() };
            MatchInfo info = null;
            info = new MatchInfo
            {
                mode = "puzzle", difficulty = Difficulty.Normal, aiDelay = 350, title = "Puzzle: " + p.title, deckType = "puzzle",
                rightName = "Puzzle opponent",
                configure = g => Puzzles.Configure(g, DB, p),
                finish = (g, won) => Puzzles.Finish(CollectionStore.Data, Album.All(DB), p, won && !g.isDraw, new System.Random()),
                replay = () => StartPuzzle(app, p), nextLabel = "Back to puzzles",
                next = () => app.ShowModes("puzzles"),
            };
            app.StartGame(empty, new DeckList { name = "Puzzle", cards = new List<string>() }, info);
        }

        // ------------------------------------------------------------------ Booster Draft & Sealed

        Album LimitedAlbumOf(LimitedRun run) => albums.FirstOrDefault(a => a.id == run.albumId) ?? albums[0];

        void BuildLimited(string mode)
        {
            var run = Col.progress.limited;
            bool draft = mode == "draft";
            string name = draft ? "Booster Draft" : "Sealed";
            string sub = draft
                ? $"Draft {Modes.DraftPacks} packs of {Modes.DraftPackSize}: you take a card, the computer takes one, until each pack is empty. Build a 40-card deck and play {Modes.DraftMatches} matches. The cards you draft are yours to keep."
                : $"Open {Modes.SealedPacks} booster packs, build a 40-card deck from those cards only and play until {Modes.SealedMaxWins} wins or {Modes.SealedMaxLosses} losses. Every card you open is yours to keep.";
            Frame(name, sub, draft ? new Color32(16, 24, 44, 255) : new Color32(40, 30, 12, 255), () => { sealedPulls = null; Go("hub"); });

            if (run.active && run.mode != mode)
            {
                var p = Panel(560, 300, 800, 300);
                Text(p.transform, $"You have a {(run.mode == "draft" ? "Booster Draft" : "Sealed")} run in progress. Finish it (or end it) before starting a new one.", 26, 40, 30, 720, 120, UIKit.Text, TextAnchor.MiddleCenter);
                Btn(p.transform, "Go to my run", () => Go(run.mode), UIKit.ButtonHot, 200, 180, 400, 80, 28);
                return;
            }
            if (!draft && sealedPulls != null && run.active) { BuildSealedReveal(); return; }
            if (!run.active) { BuildLimitedStart(draft); return; }
            if (run.drafting) { BuildDraftPick(); return; }
            BuildLimitedPool(run, draft);
        }

        void BuildLimitedStart(bool draft)
        {
            if (string.IsNullOrEmpty(limitedAlbum) || !albums.Any(a => a.id == limitedAlbum)) limitedAlbum = CollectionScreen.selectedId ?? albums[0].id;
            var album = albums.FirstOrDefault(a => a.id == limitedAlbum) ?? albums[0];
            AlbumList.Create(root, draft ? "draft" : "sealed", 30, 150, 640, 900, albums, null, album.id, AlbumList.Thumb.Pack,
                a => { limitedAlbum = a.id; Build(); }, a => a.slots.Count + " cards", null, null);
            var p = Panel(720, 150, 1160, 640);
            var t = p.transform;
            int cost = draft ? Modes.DraftCost : Modes.SealedCost;
            Text(t, album.title, 40, 40, 20, 1080, 60, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            var tex = PackArt.Textures(album).FirstOrDefault();
            if (tex != null)
            {
                float k = Mathf.Min(260f / tex.width, 380f / tex.height);
                var img = Fx.Raw(t, "Pack", tex, Color.white);
                img.rectTransform.Place(40 + (260 - tex.width * k) / 2, 100, tex.width * k, tex.height * k);
            }
            string rules = draft
                ? $"• Entry: {Coins.Amount(cost)}\n• {Modes.DraftPacks} packs × {Modes.DraftPackSize} cards, you get half of every pack\n• Every match win: 60 Pokecoins + a pack\n• Win all {Modes.DraftMatches}: a bonus booster\n• You keep every card you draft"
                : $"• Entry: {Coins.Amount(cost)}\n• {Modes.SealedPacks} booster packs of this album, opened for you\n• Every match win: 80 Pokecoins + a pack\n• Reach {Modes.SealedMaxWins} wins: 2 bonus boosters\n• You keep every card you open";
            Text(t, rules, 23, 340, 100, 780, 300, UIKit.Text, TextAnchor.UpperLeft);
            Text(t, "If your cards have too few Basic Pokémon of your type, a few common Basics are lent to your deck (you don't keep those).", 18, 340, 410, 780, 60, UIKit.TextDim, TextAnchor.UpperLeft);
            bool can = Col.coins >= cost;
            var go = Btn(t, can ? $"Start - {Coins.Amount(cost)}" : $"Need {Coins.Amount(cost - Col.coins)} more", () =>
            {
                if (Col.coins < cost) return;
                if (draft) { Modes.StartDraft(Col, album, rng); lastAiPick = null; }
                else sealedPulls = Modes.StartSealed(Col, db, album, rng);
                CollectionStore.Save();
                Build();
            }, can ? (Color)UIKit.ButtonHot : RewardUI.Done, 340, 500, 520, 96, 28);
            go.interactable = can;
        }

        void BuildDraftPick()
        {
            var run = Col.progress.limited;
            var album = LimitedAlbumOf(run);
            int pickInPack = (Modes.DraftPackSize - run.currentPack.Count) / 2 + 1;
            Text(root, $"{album.title}  ·  Pack {run.packIndex + 1} of {Modes.DraftPacks}  ·  Pick {pickInPack} of {Modes.DraftPackSize / 2}  ·  You have {run.pool.Count} card{(run.pool.Count == 1 ? "" : "s")}", 26, 0, 150, 1920, 44, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            Text(root, "Click a card to take it. Build around one Energy type, and grab Basic Pokémon and the Pokémon they evolve into.", 20, 0, 196, 1920, 32, UIKit.TextDim, TextAnchor.MiddleCenter);
            var cards = run.currentPack.Select(db.Get).Where(c => c != null).ToList();
            const float cw = 212, ch = 296, gap = 12;
            float x0 = (1920 - cards.Count * (cw + gap) + gap) / 2;
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i];
                CardTile(root, c, x0 + i * (cw + gap), 250, cw, ch, () =>
                {
                    var aiId = Modes.DraftPick(Col, db, album, c.id, rng);
                    lastAiPick = aiId != null ? db.Get(aiId)?.name : null;
                    CollectionStore.Save();
                    Build();
                });
                Text(root, c.IsPokemon ? $"{c.MainType} · {c.StageLabel}" : c.IsTrainer ? "Trainer" : "Energy", 17, x0 + i * (cw + gap), 250 + ch + 4, cw, 26, UIKit.TextDim, TextAnchor.MiddleCenter);
            }
            if (lastAiPick != null) Text(root, $"The computer took: {lastAiPick}", 22, 0, 590, 1920, 36, UIKit.Accent, TextAnchor.MiddleCenter);
            // what you have so far, by type
            var pool = run.pool.Select(db.Get).Where(c => c != null).ToList();
            var byType = pool.Where(c => c.IsPokemon).GroupBy(c => c.MainType).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}");
            Text(root, $"Your Pokémon by type: {(pool.Any(c => c.IsPokemon) ? string.Join("  ·  ", byType) : "none yet")}   ·   Trainers: {pool.Count(c => c.IsTrainer)}", 22, 0, 640, 1920, 36, UIKit.Text, TextAnchor.MiddleCenter);
            const float sw = 110, sh = 153;
            int n = Math.Min(pool.Count, 16);
            float sx = (1920 - n * (sw + 6)) / 2;
            for (int i = 0; i < n; i++) CardTile(root, pool[pool.Count - n + i], sx + i * (sw + 6), 690, sw, sh);
            AbandonButton(root, 1600, 980);
        }

        void BuildSealedReveal()
        {
            var pulls = sealedPulls;
            var cards = pulls.Where(p => p.kind == PulledCard.Kind.Card && !p.data.IsBasicEnergy).ToList();
            int codes = pulls.Count(p => p.kind == PulledCard.Kind.Code);
            Text(root, $"You opened {Modes.SealedPacks} boosters: {cards.Count} cards ({cards.Count(p => p.isNew)} new to your collection){(codes > 0 ? $" and {codes} coupon{(codes == 1 ? "" : "s")}" : "")}.", 24, 0, 146, 1920, 40, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            var sr = UIKit.MakeScroll(root, true, out var content, new Color(0, 0, 0, 0.25f));
            sr.GetComponent<RectTransform>().Place(60, 196, 1800, 760);
            sr.scrollSensitivity = 40;
            UIKit.VList(content, 10, 10);
            const float cw = 160, ch = 223;
            int perRow = 10;
            var sorted = cards.OrderByDescending(p => Album.TierOf(p.data.rarity)).ThenBy(p => p.data.IsPokemon ? p.data.MainType : "~").ToList();
            for (int r = 0; r * perRow < sorted.Count; r++)
            {
                var row = UIKit.Rect(content, "Row");
                row.Layout(-1, ch + 28);
                for (int i = 0; i < perRow && r * perRow + i < sorted.Count; i++)
                {
                    var p = sorted[r * perRow + i];
                    float x = 20 + i * (cw + 16);
                    CardTile(row, p.data, x, 0, cw, ch);
                    if (p.isNew) Text(row, "NEW", 16, x, ch + 2, cw, 24, UIKit.Good, TextAnchor.MiddleCenter, FontStyle.Bold);
                }
            }
            Btn(root, "Build my deck", () => { sealedPulls = null; Build(); }, UIKit.ButtonHot, 760, 976, 400, 80, 30);
        }

        void BuildLimitedPool(LimitedRun run, bool draft)
        {
            var album = LimitedAlbumOf(run);
            var types = Modes.PoolTypes(db, run.pool);
            if (types.Count > 0 && !types.Any(x => x.type == run.deckType)) run.deckType = types[0].type;
            if (string.IsNullOrEmpty(run.deckType)) run.deckType = "Fire";
            int matchNo = run.wins + run.losses + 1;
            string status = draft ? $"Match {matchNo} of {Modes.DraftMatches}" : $"Next: match {matchNo} (run ends at {Modes.SealedMaxWins} wins or {Modes.SealedMaxLosses} losses)";
            Text(root, $"{album.title}  ·  Record {run.wins}–{run.losses}  ·  {status}", 26, 0, 146, 1920, 40, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);

            // deck type choice
            var tp = Panel(40, 200, 440, 760);
            Text(tp.transform, "Deck type", 26, 24, 14, 400, 40, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            Text(tp.transform, "Pick the Energy type to build around:", 18, 24, 54, 400, 30, UIKit.TextDim);
            for (int i = 0; i < types.Count && i < 9; i++)
            {
                var ty = types[i].type;
                var c = UIKit.TypeColor(ty);
                bool on = ty == run.deckType;
                Btn(tp.transform, $"{(on ? "> " : "")}{ty}  ({types[i].pokemon} Pokémon)", () => { run.deckType = ty; CollectionStore.Save(); Build(); }, on ? c : c * 0.5f + new Color(0, 0, 0, 0.5f), 24, 96 + i * 66, 392, 56, 22);
            }
            var deck = Modes.LimitedDeck(db, run.pool, run.deckType, album, new System.Random(run.seed), out int borrowed);
            ScrollText($"<b><size=24>{deck.name}</size></b>\n{(borrowed > 0 ? $"<color=#ffb070>{borrowed} Basic Pokémon borrowed so the deck can start games.</color>\n" : "")}\n" + DeckText(deck, new HashSet<string>(run.pool)), 510, 200, 760, 760);

            var ap = Panel(1300, 200, 580, 760);
            var t = ap.transform;
            Text(t, "Your run", 28, 30, 14, 520, 44, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            Text(t, $"Cards in your pool: {run.pool.Count}\nWins: {run.wins}   Losses: {run.losses}\n\nEach win: {(draft ? 60 : 80)} Pokecoins + a pack\n{(draft ? $"All {Modes.DraftMatches} wins: bonus booster" : $"{Modes.SealedMaxWins} wins: 2 bonus boosters")}", 22, 30, 70, 520, 240, UIKit.Text, TextAnchor.UpperLeft);
            Btn(t, $"Play match {matchNo}", () => StartLimitedMatch(app), UIKit.ButtonHot, 40, 360, 500, 100, 32);
            AbandonButton(t, 100, 640);
        }

        void AbandonButton(Transform parent, float x, float y)
        {
            Btn(parent, confirmAbandon ? "Click again to end the run" : "End this run", () =>
            {
                if (!confirmAbandon) { confirmAbandon = true; Build(); return; }
                var run = Col.progress.limited;
                if (run.drafting) { foreach (var id in run.pool) Col.GetOrAdd(id).count++; run.drafting = false; }   // keep what you drafted
                run.active = false;
                CollectionStore.Save();
                Go(run.mode);
            }, confirmAbandon ? (Color)UIKit.Bad : new Color32(80, 80, 80, 255), x, y, 300, 60, 20);
        }

        static void StartLimitedMatch(App app)
        {
            var col = CollectionStore.Data;
            var run = col.progress.limited;
            if (!run.active || run.drafting) { app.ShowModes(run.mode); return; }
            var album = Album.All(DB).FirstOrDefault(a => a.id == run.albumId) ?? Album.All(DB)[0];
            var mine = Modes.LimitedDeck(DB, run.pool, run.deckType, album, new System.Random(run.seed), out _);
            int match = run.wins + run.losses;
            var orng = new System.Random(run.seed + 7919 * (match + 1));
            var oppPool = run.mode == "draft" && match == 0 && run.aiPool.Count > 0 ? run.aiPool : Modes.OpponentPool(DB, album, run.mode, orng);
            var opp = Modes.BestLimitedDeck(DB, oppPool, album, orng);
            string mode = run.mode;
            MatchInfo info = null;
            info = new MatchInfo
            {
                mode = mode, difficulty = Difficulty.Normal, aiDelay = 350,
                title = $"{(mode == "draft" ? "Booster Draft" : "Sealed")} · match {match + 1}",
                rightName = mode == "draft" ? $"Drafter {match + 1}" : $"Sealed player {match + 1}",
                finish = (g, won) =>
                {
                    var lines = Modes.FinishLimited(col, DB, info, won && !g.isDraw, g.players[0], new System.Random());
                    info.nextLabel = col.progress.limited.active ? $"Next match" : "Back to " + (mode == "draft" ? "Draft" : "Sealed");
                    return lines;
                },
                next = () => app.ShowModes(mode),
            };
            app.StartGame(mine, opp, info);
        }

        // ------------------------------------------------------------------ Watch & Bet

        class BetDeck { public string label; public Func<DeckList> make; }
        static int[] betPick = { 0, 1 };
        static DeckList[] betDecks = new DeckList[2];
        static int betSide = -1, betAmount;
        static float oddsLeft = -1;
        static string oddsKey = "";
        Task<float> oddsTask;
        string taskKey;
        volatile bool cancelOdds;
        static readonly string[] SideName = { "Blue", "Red" };
        static readonly Color[] SideColor = { new Color32(50, 110, 200, 255), new Color32(200, 60, 60, 255) };

        List<BetDeck> BetOptions()
        {
            var list = new List<BetDeck>();
            foreach (var t in Decks.ThemeTypes)
            {
                var type = t;
                list.Add(new BetDeck { label = type + " theme deck", make = () => Decks.Theme(db, type, rng.Next(1000)) });
            }
            list.Add(new BetDeck { label = "Random deck", make = () => Decks.RandomDeck(db, rng.Next(100000)) });
            list.Add(new BetDeck
            {
                label = "Random album deck",
                make = () =>
                {
                    var a = albums[rng.Next(albums.Count)];
                    var d = Decks.AlbumDeck(db, a.slots.Select(c => c.set).Distinct().ToList(), rng.Next(100000));
                    d.name = a.title + ": " + d.name;
                    return d;
                }
            });
            foreach (var d in DeckStore.All().Where(d => Decks.Validate(db, d).Count == 0))
            {
                var deck = d;
                list.Add(new BetDeck { label = "My deck: " + deck.name, make = () => deck.Clone() });
            }
            return list;
        }

        void Update()
        {
            if (oddsTask != null && oddsTask.IsCompleted)
            {
                if (oddsTask.Status == TaskStatus.RanToCompletion && taskKey == oddsKey) oddsLeft = oddsTask.Result;
                oddsTask = null;
                if (view == "bet") Build();
            }
        }

        void OnDestroy() => cancelOdds = true;

        void NewBetDeck(int side, List<BetDeck> opts)
        {
            betDecks[side] = opts[betPick[side] % opts.Count].make();
            if (betDecks[side] == null) betDecks[side] = Decks.Theme(db, "Fire", rng.Next(1000));
            betDecks[side].name = betDecks[side].name ?? "Deck";
            oddsLeft = -1;
            oddsKey = Guid.NewGuid().ToString();
            betSide = -1;
        }

        void StartOdds()
        {
            if (oddsLeft >= 0 || oddsTask != null || betDecks[0] == null || betDecks[1] == null) return;
            var a = betDecks[0]; var b = betDecks[1];
            var key = oddsKey;
            taskKey = key;
            cancelOdds = false;
            var dbl = db;
            int seed = rng.Next(1000000);
            oddsTask = Task.Run(() => Modes.SimulateWinChance(dbl, a, b, Modes.OddsGames, seed, () => cancelOdds));
        }

        void BuildBet()
        {
            Frame("Watch & Bet", "Pick two decks and the computer plays both sides. Bet on one side: if it wins you get your bet × the multiplier; if it loses, the bet is gone. A draw gives your bet back.", new Color32(30, 26, 12, 255), () => Go("hub"));
            var opts = BetOptions();
            for (int s = 0; s < 2; s++)
                if (betDecks[s] == null) { betPick[s] = rng.Next(Decks.ThemeTypes.Length); NewBetDeck(s, opts); }
            StartOdds();
            bool ready = oddsLeft >= 0 && oddsTask == null;
            int coins = Col.coins;
            int maxBet = Math.Min(Modes.MaxBet, coins);
            betAmount = Mathf.Clamp(betAmount, 0, maxBet);

            for (int s = 0; s < 2; s++)
            {
                int side = s;
                float x = s == 0 ? 60 : 1240;
                // the panel artwork (Pokémon included) from Resources/UI/bet_blue|bet_red; framed panel if it's missing
                var art = Resources.Load<Texture2D>(s == 0 ? "UI/bet_blue" : "UI/bet_red");
                Image p;
                if (art != null)
                {
                    p = UIKit.Rect(root, SideName[s]).gameObject.AddComponent<Image>();
                    p.sprite = Sprite.Create(art, new Rect(0, 0, art.width, art.height), new Vector2(0.5f, 0.5f), 100f);
                }
                else p = RewardUI.Framed(root, SideName[s], s == 0 ? "blue" : "red", SideColor[s] * 0.45f + new Color(0, 0, 0, 0.55f));
                p.rectTransform.Place(x, 160, 620, 640);
                var t = p.transform;
                if (betSide == s) RewardUI.GlowBehind(root, p.rectTransform, new Color(1f, 0.8f, 0.3f, 0.95f), 90);
                string deckType = Decks.MainType(db, betDecks[s]);
                var title = Text(t, SideName[s] + " Trainer", 36, 0, 18, 620, 54, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                title.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
                // sized to sit exactly over the buttons drawn in the panel artwork
                Btn(t, "◀", () => { betPick[side] = (betPick[side] + opts.Count - 1) % opts.Count; NewBetDeck(side, opts); Build(); }, UIKit.Button, 27, 73, 66, 60);
                var deckBtn = Btn(t, opts[betPick[s] % opts.Count].label, () => { NewBetDeck(side, opts); Build(); }, UIKit.Button, 93, 72, 434, 61, 20);
                // the deck's type symbol on both sides of its name
                if (UIKit.EnergySprite(deckType) != null)
                {
                    deckBtn.GetComponentInChildren<Text>().rectTransform.Stretch(62, 2, 62, 2);
                    for (int e = 0; e < 2; e++)
                    {
                        var ic = UIKit.EnergyIcon(deckBtn.transform, deckType, 40).rectTransform;
                        ic.anchorMin = ic.anchorMax = new Vector2(e, 0.5f);
                        ic.pivot = new Vector2(0.5f, 0.5f);
                        ic.anchoredPosition = new Vector2(e == 0 ? 34 : -34, 0);
                    }
                }
                Btn(t, "▶", () => { betPick[side] = (betPick[side] + 1) % opts.Count; NewBetDeck(side, opts); Build(); }, UIKit.Button, 523, 73, 70, 60);
                var d = betDecks[s];
                var cards = Decks.Resolve(db, d);
                var stars = cards.Where(c => c.IsPokemon).GroupBy(c => c.name).OrderByDescending(g => g.Max(c => c.hp) * (g.First().IsEx ? 2 : 1)).Take(4).Select(g => g.Key);
                Text(t, $"<b>{d.name}</b>\nType: {Decks.MainType(db, d)}  ·  {cards.Count(c => c.IsPokemon)} Pokémon, {cards.Count(c => c.IsTrainer)} Trainers\nKey Pokémon: {string.Join(", ", stars)}", 20, 30, 146, 560, 120, UIKit.Text, TextAnchor.UpperLeft).horizontalOverflow = HorizontalWrapMode.Wrap;
                string odds;
                if (!ready) odds = "Working out the odds…";
                else
                {
                    float pw = s == 0 ? oddsLeft : 1 - oddsLeft;
                    odds = $"Win chance: <b>{pw * 100:0}%</b>\nPays <b><color=#ffd257>×{Modes.Multiplier(pw):0.00}</color></b>";
                }
                Text(t, odds, 30, 0, 300, 620, 110, Color.white, TextAnchor.MiddleCenter);
                var pick = Btn(t, betSide == s ? "Your bet is on this side" : "Bet on " + SideName[s], () => { betSide = side; Build(); }, betSide == s ? (Color)UIKit.ButtonHot : SideColor[s], 105, 430, 410, 93, 26);
                pick.interactable = ready;
            }

            // bet amount in the middle
            var mid = RewardUI.Framed(root, "Bet", "steel", UIKit.Panel);
            mid.rectTransform.Place(700, 160, 520, 640);
            var m = mid.transform;
            Text(m, "Your bet", 30, 0, 14, 520, 50, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            Text(m, betAmount.ToString("N0"), 64, 0, 70, 520, 90, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            int[] steps = { 10, 50, 100, 500 };
            for (int i = 0; i < steps.Length; i++)
            {
                int st = steps[i];
                var b = Btn(m, "+" + st, () => { betAmount = Math.Min(maxBet, betAmount + st); Build(); }, UIKit.Button, 30 + i * 118, 180, 108, 56, 22);
                b.interactable = betAmount < maxBet;
            }
            Btn(m, "Max", () => { betAmount = maxBet; Build(); }, UIKit.Button, 30, 246, 224, 52, 22);
            Btn(m, "Clear", () => { betAmount = 0; Build(); }, new Color32(80, 80, 80, 255), 266, 246, 224, 52, 22);
            Text(m, $"Max bet {Modes.MaxBet:N0} Pokecoins", 18, 0, 304, 520, 30, UIKit.TextDim, TextAnchor.MiddleCenter);
            string win = betSide >= 0 && ready && betAmount > 0
                ? $"If {SideName[betSide]} wins you get <b><color=#ffd257>{Modes.Payout(betAmount, Modes.Multiplier(betSide == 0 ? oddsLeft : 1 - oddsLeft)):N0}</color></b> Pokecoins"
                : betAmount > 0 ? "Choose a side to bet on" : "No bet - just watch";
            Text(m, win, 21, 20, 340, 480, 60, UIKit.Text, TextAnchor.MiddleCenter);
            bool canStart = ready && (betAmount == 0 || betSide >= 0);
            var go = Btn(m, betAmount > 0 ? "Place bet & watch" : "Watch the game", () =>
            {
                if (!canStart) return;
                StartBetGame(app, betDecks[0], betDecks[1], betAmount, betSide, oddsLeft);
            }, canStart ? (Color)UIKit.ButtonHot : RewardUI.Done, 40, 420, 440, 96, 28);
            go.interactable = canStart;
            Btn(m, "New random matchup", () =>
            {
                for (int s = 0; s < 2; s++) { betPick[s] = rng.Next(opts.Count); NewBetDeck(s, opts); }
                Build();
            }, UIKit.Button, 60, 540, 400, 60, 22);

            Text(root, $"The odds come from {Modes.OddsGames} hidden practice games between these two decks; the multiplier is the fair price minus a small house cut, never below ×{Modes.MinMultiplier:0.0} or above ×{Modes.MaxMultiplier:0.0}. Leaving a game early loses the bet.",
                19, 160, 830, 1600, 60, UIKit.TextDim, TextAnchor.MiddleCenter);
        }

        static void StartBetGame(App app, DeckList left, DeckList right, int bet, int side, float pLeft)
        {
            var col = CollectionStore.Data;
            bet = Math.Max(0, Math.Min(bet, Math.Min(Modes.MaxBet, col.coins)));
            float mult = side < 0 ? 0 : Modes.Multiplier(side == 0 ? pLeft : 1 - pLeft);
            if (bet > 0 && side >= 0) { col.coins -= bet; CollectionStore.Save(); }
            betAmount = 0;
            var info = new MatchInfo
            {
                mode = "bet", spectate = true, difficulty = Difficulty.Normal, aiDelay = 500, deckType = "bet",
                leftName = "Blue Trainer", rightName = "Red Trainer",
                title = bet > 0 ? $"Your bet: {bet:N0} on {SideName[side]} at ×{mult:0.00}" : "Computer vs computer",
                next = () => app.ShowModes("bet"), nextLabel = "Bet again",
            };
            info.finish = (g, won) =>
            {
                var lines = new List<string>();
                if (bet <= 0 || side < 0) { lines.Add("No bet on this game."); return lines; }
                if (g.isDraw)
                {
                    col.coins += bet;
                    lines.Add($"Draw - your {bet:N0} Pokecoins are returned.");
                }
                else if (g.winner == side)
                {
                    int pay = Modes.Payout(bet, mult);
                    col.coins += pay;
                    Progress.Record(col, "betWin");
                    lines.Add($"<color=#7fe39a>You won the bet! +{pay:N0} Pokecoins (×{mult:0.00})</color>");
                }
                else lines.Add($"<color=#ff8080>{SideName[side]} lost - your {bet:N0} Pokecoins are gone.</color>");
                return lines;
            };
            app.StartGame(left.Clone(), right.Clone(), info);
        }
    }
}

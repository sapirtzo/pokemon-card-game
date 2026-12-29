// Gym Challenge: eight type Gyms and a Champion, beaten in order. First wins give big prizes; rematches give a pack.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public class GymScreen : MonoBehaviour
    {
        App app;
        RectTransform root;
        CardDatabase db;
        List<Album> albums;
        static int selected = -1;
        static int deckPick;

        CollectionData Col => CollectionStore.Data;

        public static GymScreen Create(App app, Transform parent)
        {
            var r = UIKit.Rect(parent, "Gyms").Stretch();
            var s = r.gameObject.AddComponent<GymScreen>();
            s.app = app;
            s.root = r;
            s.db = CardLibrary.Instance.db;
            s.albums = Album.All(s.db);
            s.Refresh();
            return s;
        }

        /// <summary>Decks the player can bring: their legal saved decks first, then the theme decks.</summary>
        List<DeckList> PlayerDecks()
        {
            var list = DeckStore.All().Where(d => Decks.Validate(db, d).Count == 0 &&
                                                  (!d.collectionOnly || Decks.CollectionProblems(db, d, Col).Count == 0)).ToList();
            foreach (var t in Decks.ThemeTypes)
            {
                var d = Decks.Theme(db, t, 1);
                if (d != null) list.Add(d);
            }
            return list;
        }

        void BuildClassic()
        {
            UIKit.Clear(root);
            int cleared = Math.Min(Col.progress.gymCleared, Progress.GymCount);
            if (selected < 0 || selected > Math.Min(cleared, Progress.GymCount - 1)) selected = Math.Min(cleared, Progress.GymCount - 1);

            var bg = UIKit.Box(root, "Bg", new Color32(30, 18, 22, 255), null);
            bg.sprite = null;
            bg.rectTransform.Stretch();
            var glow = Fx.Raw(root, "Glow", Fx.Glow, new Color(1f, 0.4f, 0.3f, 0.16f));
            glow.rectTransform.PlaceCenter(960, 420, 1800, 900);
            UIKit.Title(root, "Gym Challenge");
            UIKit.Label(root, cleared >= Progress.GymCount
                    ? "You are the Champion! Rematch any Gym for a pack, or face the Champion again."
                    : $"Beat the Gyms in order - {cleared} of {Progress.GymCount} beaten. Each Gym's first win gives a big prize; rematches give a pack.",
                22, UIKit.TextDim, TextAnchor.MiddleCenter).rectTransform.Place(0, 84, 1920, 36);
            Coins.Hud(root, 1660, 30);
            UIKit.NavButton(root, "Main menu", () => app.ShowMainMenu());

            // the road of Gyms: two rows
            for (int i = 0; i < Progress.GymCount; i++)
            {
                int idx = i;
                var g = Progress.Gyms[i];
                bool beaten = i < cleared, next = i == cleared, locked = i > cleared;
                // a winding road: left to right on the top row, then right to left below
                float x = i < 5 ? 150 + i * 340 : 1510 - (i - 5) * 340;
                float y = i < 5 ? 150 : 430;
                if (i < Progress.GymCount - 1)
                {
                    // the road to the next Gym
                    var line = UIKit.Box(root, "Road", beaten ? new Color32(220, 170, 60, 200) : new Color(1, 1, 1, 0.12f), null);
                    line.sprite = null;
                    line.raycastTarget = false;
                    if (i == 4) line.rectTransform.Place(x + 110, y + 230, 10, 60);
                    else if (i < 4) line.rectTransform.Place(x + 220, y + 108, 130, 10);
                    else line.rectTransform.Place(x - 120, y + 108, 130, 10);
                }
                Color tc = string.IsNullOrEmpty(g.type) ? new Color32(220, 180, 60, 255) : UIKit.TypeColor(g.type);
                var tile = UIKit.Box(root, g.title, idx == selected ? tc * 0.9f + new Color(0, 0, 0, 0.1f) : locked ? new Color(1, 1, 1, 0.06f) : tc * 0.45f + new Color(0, 0, 0, 0.55f), UIKit.Rounded);
                tile.rectTransform.Place(x, y, 230, 240);
                if (!locked) tile.Events().onClick = () => { selected = idx; Refresh(); };
                var badge = UIKit.Box(tile.transform, "Badge", locked ? new Color(1, 1, 1, 0.1f) : tc, UIKit.Circle);
                badge.rectTransform.Place(65, 16, 100, 100);
                badge.raycastTarget = false;
                UIKit.Label(badge.transform, i == Progress.GymCount - 1 ? "C" : (i + 1).ToString(), 48, locked ? UIKit.TextDim : Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();
                UIKit.Label(tile.transform, g.title, 24, locked ? UIKit.TextDim : Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Place(0, 122, 230, 34);
                UIKit.Label(tile.transform, g.difficulty.ToString(), 17, locked ? UIKit.TextDim : App.DiffColor(g.difficulty) * 1.4f, TextAnchor.MiddleCenter).rectTransform.Place(0, 154, 230, 26);
                UIKit.Label(tile.transform, beaten ? "Beaten" : next ? "Next challenge!" : "Locked", 19,
                    beaten ? new Color32(160, 240, 180, 255) : next ? UIKit.Accent : UIKit.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Place(0, 190, 230, 34);
            }

            // details of the selected Gym
            var gs = Progress.Gyms[selected];
            bool firstWin = selected == cleared;
            var panel = UIKit.Box(root, "Detail", UIKit.Panel, UIKit.Rounded);
            panel.rectTransform.Place(150, 710, 1620, 330);
            UIKit.Label(panel.transform, gs.title + (string.IsNullOrEmpty(gs.type) ? " - uses a deck that hits your deck's Weakness" : $" - {gs.type} deck"), 30, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold)
                .rectTransform.Place(30, 16, 1100, 44);
            UIKit.Label(panel.transform, (firstWin ? "First-win prize: " + Progress.GymFirstReward(albums, selected).Short() + (selected < Progress.GymCount - 1 ? $" (boosters of {albums[selected % albums.Count].title})" : "")
                    : "Rematch prize: 1 pack") + $"   ·   Difficulty: {gs.difficulty}   ·   Pokecoins for Knock Outs as usual",
                20, UIKit.Text, TextAnchor.MiddleLeft).rectTransform.Place(30, 62, 1560, 34);

            var decks = PlayerDecks();
            deckPick = Mathf.Clamp(deckPick, 0, Math.Max(0, decks.Count - 1));
            UIKit.Label(panel.transform, "Your deck:", 22, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(30, 118, 140, 50);
            var deckBtn = UIKit.MakeButton(panel.transform, decks.Count > 0 ? decks[deckPick].name + "   (click to change)" : "No legal deck", () =>
            {
                if (decks.Count == 0) return;
                deckPick = (deckPick + 1) % decks.Count;
                Refresh();
            }, UIKit.Button, 22);
            deckBtn.GetComponent<RectTransform>().Place(170, 118, 760, 50);
            var info = decks.Count > 0 ? decks[deckPick] : null;
            if (info != null)
                UIKit.Label(panel.transform, $"Deck type: {Decks.MainType(db, info)}" + (info.collectionOnly ? "   ·   collection deck: Pokecoins ×1.5" : ""), 18, UIKit.TextDim, TextAnchor.MiddleLeft)
                    .rectTransform.Place(170, 172, 760, 30);

            var go = UIKit.MakeButton(panel.transform, firstWin ? "Challenge!" : "Rematch", () =>
            {
                if (info == null) return;
                var oppDeck = Progress.GymDeck(db, selected, info);
                app.StartGame(info.Clone(), oppDeck, new MatchInfo { difficulty = gs.difficulty, mode = "gym", gymIndex = selected, aiDelay = 350 });
            }, UIKit.ButtonHot, 32);
            go.GetComponent<RectTransform>().Place(1240, 118, 350, 90);
            go.interactable = info != null;
        }

        // ------------------------------------------------------------------ artwork version
        // Tiles laid out as in the Gym Challenge picture (1.875× scale). Locked Gyms are grey; beaten Gyms and the next
        // one take their type's colour; the next one glows. The road is an electric beam where you've already been and a
        // chain ahead of you. All text is written by the game. Clicking a Gym opens its details.
        const float S = 1.875f;
        static Texture2D Art(string name) => Resources.Load<Texture2D>("Gym/" + name);
        static readonly string[] ArtNames = { "grass", "fire", "water", "lightning", "fighting", "psychic", "metal", "darkness", "champion" };
        static readonly Color32[] GlowColor =
        {
            new Color32(120, 230, 90, 255), new Color32(255, 110, 60, 255), new Color32(80, 170, 255, 255), new Color32(255, 220, 60, 255), new Color32(240, 140, 70, 255),
            new Color32(200, 110, 255, 255), new Color32(170, 200, 240, 255), new Color32(90, 160, 190, 255), new Color32(255, 210, 90, 255),
        };
        // where each Gym's card sits in the picture (left x, top y): first row left to right, second row right to left
        static readonly Vector2[] Slot =
        {
            new Vector2(54, 116), new Vector2(250, 116), new Vector2(446, 116), new Vector2(642, 116), new Vector2(838, 116),
            new Vector2(838, 352), new Vector2(642, 352), new Vector2(446, 352), new Vector2(250, 352),
        };
        RawImage nextGlow;

        void Refresh()
        {
            if (Art("bg") == null || Art("gym_grass_grey") == null || Art("beam") == null || Progress.GymCount != 9) BuildClassic();
            else Build();
        }

        void Build()
        {
            UIKit.Clear(root);
            nextGlow = null;
            int cleared = Math.Min(Col.progress.gymCleared, Progress.GymCount);
            Fx.Raw(root, "Background", Art("bg"), Color.white).rectTransform.Place(0, 0, 1920, 1080);
            UIKit.Title(root, "Gym Challenge");
            var sub = UIKit.Label(root, cleared >= Progress.GymCount
                    ? "You are the Champion! Rematch any Gym for a pack, or face the Champion again."
                    : $"Beat the Gyms in order - {cleared} of {Progress.GymCount} beaten. Click a Gym to see its prize and challenge it.",
                22, new Color32(200, 212, 225, 255), TextAnchor.MiddleCenter);
            sub.rectTransform.Place(0, 112, 1920, 36);
            Coins.Hud(root, 1660, 30);
            UIKit.NavButton(root, "Main menu", () => app.ShowMainMenu());

            // the road between the cards
            for (int i = 0; i < Progress.GymCount - 1; i++)
            {
                var a = Slot[i]; var b = Slot[i + 1];
                bool open = i < cleared;
                var tex = Art(open ? "beam" : "chain");
                if (tex == null) continue;
                var piece = Fx.Raw(root, "Road", tex, Color.white);
                if (Mathf.Approximately(a.y, b.y))
                {
                    float x0 = Mathf.Min(a.x, b.x) + 138, x1 = Mathf.Max(a.x, b.x);
                    float cy = (a.y + 85) * S + 3;
                    piece.rectTransform.PlaceCenter((x0 + x1) / 2 * S, cy, (x1 - x0 + 6) * S, open ? 60 : 38);
                }
                else
                {
                    // down from the end of the first row to the start of the second
                    float y0 = a.y + 211, y1 = b.y;
                    piece.rectTransform.PlaceCenter((a.x + 69) * S, ((y0 + y1) / 2) * S + 3, (y1 - y0 + 8) * S, open ? 60 : 38);
                    piece.rectTransform.localRotation = Quaternion.Euler(0, 0, 90);
                }
            }

            // the cards
            for (int i = 0; i < Progress.GymCount; i++)
            {
                int idx = i;
                var g = Progress.Gyms[i];
                bool beaten = i < cleared, next = i == cleared, locked = i > cleared;
                float x = (Slot[i].x - 4) * S, y = (Slot[i].y - 4) * S + 3, w = 146 * S, h = 219 * S;
                if (next)
                {
                    nextGlow = Fx.Raw(root, "Glow", Fx.Glow, GlowColor[i]);
                    nextGlow.rectTransform.PlaceCenter(x + w / 2, y + h / 2, w * 1.7f, h * 1.45f);
                }
                var card = Fx.Raw(root, g.title, Art($"gym_{ArtNames[i]}_{(locked ? "grey" : "colour")}"), Color.white);
                card.rectTransform.PlaceCenter(x + w / 2, y + h / 2, w, h);
                if (!locked)
                {
                    card.raycastTarget = true;
                    var ev = card.Events();
                    ev.onClick = () => ShowDetail(idx);
                    ev.onEnter = () => { if (card != null) card.rectTransform.localScale = Vector3.one * 1.04f; };
                    ev.onExit = () => { if (card != null) card.rectTransform.localScale = Vector3.one; };
                }
                var t = UIKit.Rect(card.transform, "Text");
                t.anchorMin = t.anchorMax = new Vector2(0.5f, 0.5f);
                t.pivot = new Vector2(0, 1);
                t.sizeDelta = new Vector2(w, h);
                t.anchoredPosition = new Vector2(-w / 2, h / 2);
                CardText(t, i == Progress.GymCount - 1 ? "C" : (i + 1).ToString(), 34, Color.white, 39, FontStyle.Bold);
                CardText(t, g.title, 29, Color.white, 289, FontStyle.Bold);
                CardText(t, g.difficulty.ToString(), 20, new Color32(225, 230, 236, 255), 323, FontStyle.Normal);
                CardText(t, beaten ? "Beaten" : next ? "Next challenge!" : "Locked", 24,
                    beaten ? new Color32(170, 255, 190, 255) : next ? (Color)UIKit.Accent : new Color32(205, 210, 216, 255), 366, FontStyle.Bold);
            }
        }

        static void CardText(Transform parent, string text, int size, Color c, float cy, FontStyle style)
        {
            var l = UIKit.Label(parent, text, size, c, TextAnchor.MiddleCenter, style);
            l.rectTransform.Place(8, cy - 24, 146 * S - 16, 48);
            l.horizontalOverflow = HorizontalWrapMode.Overflow;
            l.resizeTextForBestFit = true;
            l.resizeTextMinSize = 14;
            l.resizeTextMaxSize = size;
            var o = l.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0, 0, 0, 0.55f);
            o.effectDistance = new Vector2(2, -2);
        }

        void Update()
        {
            // the next Gym's glow breathes gently
            if (nextGlow != null)
            {
                var c = nextGlow.color;
                c.a = 0.55f + 0.25f * Mathf.Sin(Time.unscaledTime * 2.2f);
                nextGlow.color = c;
            }
        }

        /// <summary>A Gym's details in a pop-up: prize, your deck, and the Challenge / Rematch button.</summary>
        void ShowDetail(int index)
        {
            if (Art("dlg_" + ArtNames[index]) == null || Art("close") == null) { ShowDetailClassic(index); return; }
            selected = index;
            int cleared = Math.Min(Col.progress.gymCleared, Progress.GymCount);
            var gs = Progress.Gyms[index];
            bool firstWin = index == cleared;
            bool champion = string.IsNullOrEmpty(gs.type);
            string nm = ArtNames[index];

            // dimmed screen; clicking outside the window closes it
            var layer = UIKit.Box(root, "Detail", new Color(0, 0, 0, 0.62f), null);
            layer.sprite = null;
            layer.rectTransform.Stretch();
            layer.Events().onClick = () => Destroy(layer.gameObject);
            var L = layer.transform;
            // the window (its colour follows the Gym's type)
            var panel = Fx.Raw(L, "Window", Art("dlg_" + nm), Color.white);
            panel.raycastTarget = true;
            panel.rectTransform.Place(172.5f, 126.75f, 1623.75f, 903.75f);
            panel.Events().onClick = () => { };   // clicks inside the window don't close it

            // the Gym's card with its glow
            var glow = Fx.Raw(L, "Glow", Fx.Glow, GlowColor[index] * new Color(1, 1, 1, 0.55f));
            glow.rectTransform.PlaceCenter(487.5f, 607, 760, 900);
            var card = Fx.Raw(L, "Card", Art($"gym_{nm}_colour"), Color.white);
            card.rectTransform.PlaceCenter(487.5f, 607, 456, 684);

            // title and prize (same wording as before)
            var title = UIKit.Label(L, gs.title + (champion ? "" : $" - {gs.type} deck"), 56, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(750, 256, 1000, 94);
            title.resizeTextForBestFit = true; title.resizeTextMinSize = 30; title.resizeTextMaxSize = 56;
            var tg = title.gameObject.AddComponent<TextGradient>();
            tg.top = new Color32(255, 238, 160, 255); tg.bottom = new Color32(232, 158, 38, 255);
            var to = title.gameObject.AddComponent<Outline>();
            to.effectColor = new Color32(74, 38, 6, 255); to.effectDistance = new Vector2(3, -3);
            string prizeText = (firstWin ? "First-win prize: " + Progress.GymFirstReward(albums, index).Short() +
                                 (index < Progress.GymCount - 1 ? $" (boosters of {albums[index % albums.Count].title})" : "")
                                 : "Rematch prize: 1 pack") +
                               $"\nDifficulty: {gs.difficulty}   ·   Pokecoins for Knock Outs as usual";
            var prize = UIKit.Label(L, prizeText, 22, new Color32(232, 238, 244, 255), TextAnchor.UpperLeft);
            prize.rectTransform.Place(750, 384, 990, 80);
            prize.resizeTextForBestFit = true; prize.resizeTextMinSize = 16; prize.resizeTextMaxSize = 22;

            // your deck: click the box to switch decks
            var decks = PlayerDecks();
            deckPick = Mathf.Clamp(deckPick, 0, Math.Max(0, decks.Count - 1));
            var info = decks.Count > 0 ? decks[deckPick] : null;
            var yd = UIKit.Label(L, "Your deck:", 30, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            yd.rectTransform.Place(750, 552, 230, 54);
            yd.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);
            var box = Fx.Raw(L, "DeckBox", Art("deck_" + nm), Color.white);
            box.raycastTarget = true;
            box.rectTransform.PlaceCenter(975 + 742.5f / 2, 484.9f + 189.4f / 2, 742.5f, 189.4f);
            var bev = box.Events();
            bev.onClick = () =>
            {
                if (decks.Count == 0) return;
                deckPick = (deckPick + 1) % decks.Count;
                Destroy(layer.gameObject);
                ShowDetail(index);
            };
            bev.onEnter = () => { if (box != null) box.rectTransform.localScale = Vector3.one * 1.03f; };
            bev.onExit = () => { if (box != null) box.rectTransform.localScale = Vector3.one; };
            if (info != null)
            {
                var type = Decks.MainType(db, info);
                var em = Art("emblem_" + (type ?? "").ToLowerInvariant());
                var emb = em != null ? Fx.Raw(L, "TypeIcon", em, Color.white) : null;
                if (emb != null) emb.rectTransform.PlaceCenter(1076, 579, 84, 84);   // inside the deck box's frame
                var hex = ColorUtility.ToHtmlStringRGB(GlowColor[index]);
                var dn = UIKit.Label(L, $"{info.name}  <color=#{hex}>(click to change)</color>", 28, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                dn.rectTransform.Place(1130, 540, 535, 78);
                dn.resizeTextForBestFit = true; dn.resizeTextMinSize = 16; dn.resizeTextMaxSize = 28;
                dn.horizontalOverflow = HorizontalWrapMode.Wrap;
                var dsh = dn.gameObject.AddComponent<Shadow>(); dsh.effectDistance = new Vector2(2, -2);
                if (info.collectionOnly)
                    UIKit.Label(L, "Collection deck: Pokecoins ×1.5", 20, UIKit.Accent, TextAnchor.MiddleLeft).rectTransform.Place(994, 676, 720, 30);
            }
            else
            {
                var none = UIKit.Label(L, "No legal deck - build one in the Deck Builder.", 26, new Color32(255, 140, 140, 255), TextAnchor.MiddleLeft, FontStyle.Bold);
                none.rectTransform.Place(1040, 540, 650, 78);
            }
            if (champion)
                UIKit.Label(L, "The Champion's deck is built to hit your deck's Weakness.", 20, new Color32(200, 212, 225, 255), TextAnchor.MiddleLeft)
                    .rectTransform.Place(994, info != null && info.collectionOnly ? 706 : 676, 720, 30);

            // Close and Challenge / Rematch
            // the text sits on each picture's button face (the pictures also hold the glow / decorations around it)
            ArtButton(L, Art("close"), "Close", 30, 746.25f, 792.4f, 371.25f, 127.5f, () => Destroy(layer.gameObject), true, new Vector4(34, 28, 34, 38));
            ArtButton(L, Art("challenge_" + nm), firstWin ? "Challenge!" : "Rematch", 48, 1136.25f, 739.9f, 588.75f, 211.9f, () =>
            {
                if (info == null) return;
                var oppDeck = Progress.GymDeck(db, index, info);
                app.StartGame(info.Clone(), oppDeck, new MatchInfo { difficulty = gs.difficulty, mode = "gym", gymIndex = index, aiDelay = 350 });
            }, info != null, new Vector4(80, 56, 80, 56));
        }

        /// <summary>A button made from a picture; face = the button face inside the picture (left, top, right, bottom insets).</summary>
        static void ArtButton(Transform parent, Texture2D tex, string label, int size, float x, float y, float w, float h, Action onClick, bool enabled, Vector4 face)
        {
            var img = Fx.Raw(parent, "Button " + label, tex, enabled ? Color.white : new Color(0.5f, 0.5f, 0.5f, 1));
            img.raycastTarget = true;
            img.rectTransform.PlaceCenter(x + w / 2, y + h / 2, w, h);
            var ev = img.Events();
            if (enabled)
            {
                ev.onClick = onClick;
                ev.onEnter = () => { if (img != null) img.rectTransform.localScale = Vector3.one * 1.04f; };
                ev.onExit = () => { if (img != null) img.rectTransform.localScale = Vector3.one; };
            }
            else ev.onClick = () => { };
            var t = UIKit.Label(img.transform, label, size, enabled ? Color.white : new Color(0.75f, 0.75f, 0.75f, 1), TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Stretch(face.x, face.y, face.z, face.w);
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 14; t.resizeTextMaxSize = size;
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.15f, 0.05f, 0, 0.85f); o.effectDistance = new Vector2(3, -3);
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.5f); sh.effectDistance = new Vector2(0, -5);
        }

        /// <summary>The plain pop-up, used if the window artwork is missing.</summary>
        void ShowDetailClassic(int index)
        {
            selected = index;
            int cleared = Math.Min(Col.progress.gymCleared, Progress.GymCount);
            var gs = Progress.Gyms[index];
            bool firstWin = index == cleared;
            var layer = UIKit.Box(root, "Detail", new Color(0, 0, 0, 0.6f), null);
            layer.sprite = null;
            layer.rectTransform.Stretch();
            layer.Events().onClick = () => Destroy(layer.gameObject);
            var panel = UIKit.Box(layer.transform, "Panel", UIKit.Panel, UIKit.Rounded);
            panel.rectTransform.PlaceCenter(960, 560, 1200, 470);
            panel.Events().onClick = () => { };   // clicks inside the panel don't close it
            var tex = Art($"gym_{ArtNames[index]}_colour");
            if (tex != null) Fx.Raw(panel.transform, "Card", tex, Color.white).rectTransform.Place(30, 30, 274 * 0.98f, 410 * 0.98f);
            float lx = 340, lw = 830;
            var title = UIKit.Label(panel.transform, gs.title + (string.IsNullOrEmpty(gs.type) ? "" : $" - {gs.type} deck"), 34, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(lx, 26, lw, 50);
            if (string.IsNullOrEmpty(gs.type))
                UIKit.Label(panel.transform, "The Champion uses a deck that hits your deck's Weakness.", 20, UIKit.TextDim, TextAnchor.MiddleLeft).rectTransform.Place(lx, 76, lw, 30);
            var prize = UIKit.Label(panel.transform, (firstWin ? "First-win prize: " + Progress.GymFirstReward(albums, index).Short() +
                    (index < Progress.GymCount - 1 ? $" (boosters of {albums[index % albums.Count].title})" : "")
                    : "Rematch prize: 1 pack") + $"\nDifficulty: {gs.difficulty}   ·   Pokecoins for Knock Outs as usual",
                21, UIKit.Text, TextAnchor.UpperLeft);
            prize.rectTransform.Place(lx, 112, lw, 64);

            var decks = PlayerDecks();
            deckPick = Mathf.Clamp(deckPick, 0, Math.Max(0, decks.Count - 1));
            UIKit.Label(panel.transform, "Your deck:", 22, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(lx, 200, 140, 50);
            var info = decks.Count > 0 ? decks[deckPick] : null;
            var deckBtn = UIKit.MakeButton(panel.transform, info != null ? info.name + "   (click to change)" : "No legal deck", () =>
            {
                if (decks.Count == 0) return;
                deckPick = (deckPick + 1) % decks.Count;
                Destroy(layer.gameObject);
                ShowDetail(index);
            }, UIKit.Button, 22);
            deckBtn.GetComponent<RectTransform>().Place(lx + 140, 200, lw - 140, 50);
            if (info != null)
                UIKit.Label(panel.transform, $"Deck type: {Decks.MainType(db, info)}" + (info.collectionOnly ? "   ·   collection deck: Pokecoins ×1.5" : ""), 18, UIKit.TextDim, TextAnchor.MiddleLeft)
                    .rectTransform.Place(lx + 140, 254, lw - 140, 30);

            var go = UIKit.MakeButton(panel.transform, firstWin ? "Challenge!" : "Rematch", () =>
            {
                if (info == null) return;
                var oppDeck = Progress.GymDeck(db, index, info);
                app.StartGame(info.Clone(), oppDeck, new MatchInfo { difficulty = gs.difficulty, mode = "gym", gymIndex = index, aiDelay = 350 });
            }, UIKit.ButtonHot, 32);
            go.GetComponent<RectTransform>().Place(lx + 300, 330, 380, 96);
            go.interactable = info != null;
            var close = UIKit.MakeButton(panel.transform, "Close", () => Destroy(layer.gameObject), new Color32(80, 80, 80, 255), 22);
            close.GetComponent<RectTransform>().Place(lx, 346, 200, 64);
        }
    }
}

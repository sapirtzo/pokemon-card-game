// The collection shelf and the album (binder) where the player places the cards they pulled.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PTCG
{
    // ====================================================================== shelf

    public class CollectionScreen : MonoBehaviour
    {
        public static CollectionScreen Create(App app, Transform parent)
        {
            var root = UIKit.Rect(parent, "Collection").Stretch();
            var s = root.gameObject.AddComponent<CollectionScreen>();
            s.Build(app, root);
            return s;
        }

        /// <summary>The album shown on the right; kept while you move between screens.</summary>
        public static string selectedId;
        static bool onlyWithPacks;

        void Build(App app, RectTransform root)
        {
            var db = CardLibrary.Instance.db;
            var col = CollectionStore.Data;
            UIKit.Background(root, new Color32(14, 24, 34, 255));
            var glow = Fx.Raw(root, "Glow", Fx.Glow, new Color(0.2f, 0.5f, 0.7f, 0.25f));
            glow.rectTransform.PlaceCenter(1290, 500, 1400, 1100);
            UIKit.Title(root, "My Collection");
            UIKit.NavButton(root, "Main menu", () => app.ShowMainMenu());
            Coins.Hud(root, 1660, 30);

            var all = Album.All(db);
            if (all.Count == 0) return;
            if (selectedId == null || all.All(a => a.id != selectedId))
                selectedId = (all.FirstOrDefault(a => col.PacksOf(a.id) > 0) ?? all[0]).id;

            // ---- left: every album in a scrolling list
            var filterAll = UIKit.MakeButton(root, $"All albums ({all.Count})", () => { onlyWithPacks = false; app.ShowCollection(); },
                onlyWithPacks ? UIKit.Button : UIKit.ButtonHot, 19);
            filterAll.GetComponent<RectTransform>().Place(30, 104, 305, 44);
            int withPacks = all.Count(a => col.PacksOf(a.id) > 0);
            var filterPacks = UIKit.MakeButton(root, $"Packs to open ({withPacks})", () => { onlyWithPacks = true; app.ShowCollection(); },
                onlyWithPacks ? UIKit.ButtonHot : UIKit.Button, 19);
            filterPacks.GetComponent<RectTransform>().Place(345, 104, 305, 44);

            var shown = new List<Album>();
            var numbers = new List<int>();
            for (int i = 0; i < all.Count; i++)
                if (!onlyWithPacks || col.PacksOf(all[i].id) > 0) { shown.Add(all[i]); numbers.Add(i + 1); }
            AlbumList.Create(root, "collection" + (onlyWithPacks ? "-packs" : ""), 30, 156, 620, 728, shown, numbers, selectedId, AlbumList.Thumb.Cover,
                a => { selectedId = a.id; app.ShowCollection(); },
                a =>
                {
                    int placed = a.slots.Count(c => col.IsPlaced(c.id));
                    int unplaced = a.slots.Count(c => col.Owned(c.id) > 0) - placed;
                    return $"{placed} / {a.slots.Count} in the album" + (unplaced > 0 ? $"  ·  <color=#FFC42E>{unplaced} new</color>" : "");
                },
                a => a.slots.Count == 0 ? 0 : (float)a.slots.Count(c => col.IsPlaced(c.id)) / a.slots.Count,
                a => col.PacksOf(a.id));
            if (shown.Count == 0)
            {
                var none = UIKit.Label(root, "No unopened packs right now.\nWin games or visit the Store to get more.", 22, UIKit.TextDim, TextAnchor.MiddleCenter);
                none.rectTransform.Place(30, 400, 620, 120);
            }

            // ---- right: the selected album
            var album = all.First(a => a.id == selectedId);
            BuildDetail(app, root, album, all.IndexOf(album) + 1);

            var earn = UIKit.Label(root, "Earn packs by playing (Normal: win 2 / lose 1 · Hard: win a booster + a pack), from daily missions, album rewards and the Lucky Wheel - or buy them in the Store", 19, UIKit.TextDim, TextAnchor.MiddleCenter);
            earn.rectTransform.Place(0, 892, 1920, 30);
            var stats = UIKit.Label(root, $"Unopened packs: {col.TotalPacks}   ·   Packs opened: {col.packsOpened}   ·   Reverse holos: {col.cards.Sum(c => c.holo)}   ·   Basic Energy pulled: {col.energyCards}   ·   Code cards: {col.codes.Count}", 20, UIKit.TextDim, TextAnchor.MiddleCenter);
            stats.rectTransform.Place(0, 922, 1920, 36);
            var store = UIKit.MakeButton(root, "Store - buy packs", () => app.ShowStore(null), new Color32(150, 110, 30, 255), 24);
            store.GetComponent<RectTransform>().Place(810, 970, 300, 64);
        }

        void BuildDetail(App app, RectTransform root, Album a, int number)
        {
            var col = CollectionStore.Data;
            int total = a.slots.Count;
            int owned = a.slots.Count(c => col.Owned(c.id) > 0);
            int placed = a.slots.Count(c => col.IsPlaced(c.id));
            int unplaced = owned - placed;
            int packs = col.PacksOf(a.id);
            const float W = 1200, H = 780;

            var panel = UIKit.Box(root, "Album " + a.title, new Color(1, 1, 1, 0.05f));
            panel.rectTransform.Place(680, 104, W, H);
            var pt = panel.transform;
            var name = UIKit.Label(pt, $"{number:00} · {a.title}", 34, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            name.rectTransform.Place(0, 12, W, 48);

            // album cover
            var coverTex = CollectionStore.LoadArt(a.coverImage);
            float ch = 480, cw = coverTex != null ? ch * coverTex.width / coverTex.height : 400;
            float cx = 110;
            var shadow = UIKit.Box(pt, "Shadow", new Color(0, 0, 0, 0.4f), UIKit.Rounded);
            shadow.rectTransform.Place(cx + 12, 84, cw, ch);
            var cover = Fx.Raw(pt, "Cover", coverTex, Color.white);
            cover.raycastTarget = true;
            cover.rectTransform.Place(cx, 72, cw, ch);
            if (coverTex == null) UIKit.Label(cover.transform, a.title + "\nAlbum", 36, Color.black, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();
            var cev = cover.Events();
            cev.onClick = () => app.ShowAlbum(a);
            cev.onEnter = () => cover.rectTransform.localScale = Vector3.one * 1.02f;
            cev.onExit = () => cover.rectTransform.localScale = Vector3.one;

            // the pack
            var packTex = PackArt.Textures(a).FirstOrDefault();
            float ph = 440, pw = packTex != null ? ph * packTex.width / packTex.height : 250;
            float px = cx + cw + (W - cx - cw - pw) / 2 - 30;
            var pglow = Fx.Raw(pt, "PackGlow", Fx.Glow, new Color(1f, 0.85f, 0.4f, packs > 0 ? 0.35f : 0.08f));
            pglow.rectTransform.PlaceCenter(px + pw / 2, 92 + ph / 2, pw * 2.2f, ph * 1.4f);
            var packImg = PackArt.Make(pt, "Pack", a, packs > 0 ? Color.white : new Color(0.5f, 0.5f, 0.5f, 1));
            packImg.raycastTarget = true;
            packImg.rectTransform.Place(px, 92, pw, ph);
            var pev = packImg.Events();
            pev.onClick = () => { if (CollectionStore.Data.PacksOf(a.id) > 0) app.ShowPackOpening(a); else app.ShowStore(a); };
            pev.onEnter = () => packImg.rectTransform.localScale = Vector3.one * 1.03f;
            pev.onExit = () => packImg.rectTransform.localScale = Vector3.one;
            var count = UIKit.Box(pt, "PackCount", packs > 0 ? UIKit.ButtonHot : new Color32(90, 90, 90, 255), UIKit.Circle);
            count.rectTransform.PlaceCenter(px + pw - 6, 100, 74, 74);
            UIKit.Label(count.transform, "×" + packs, 27, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();

            // progress
            var barBg = UIKit.Box(pt, "Bar", new Color(1, 1, 1, 0.12f));
            barBg.rectTransform.Place(110, 584, W - 220, 24);
            var bar = UIKit.Box(barBg.transform, "Fill", placed == total && total > 0 ? UIKit.Accent : UIKit.Good);
            bar.rectTransform.anchorMin = Vector2.zero;
            bar.rectTransform.anchorMax = new Vector2(total == 0 ? 0 : (float)placed / total, 1);
            bar.rectTransform.offsetMin = bar.rectTransform.offsetMax = Vector2.zero;
            string done = placed == total && total > 0 ? "  ·  Complete!" : "";
            var prog = UIKit.Label(pt, $"{placed} / {total} in the album  ·  {owned} collected{done}", 21, UIKit.Text, TextAnchor.MiddleCenter);
            prog.rectTransform.Place(0, 612, W, 32);
            var trade = UIKit.MakeButton(pt, "Trade-in", () => app.ShowTrade(a), UIKit.Button, 18);
            trade.GetComponent<RectTransform>().Place(14, 654, 168, 60);
            int ready = Progress.Milestones.Count(p => Progress.MilestoneReady(col, a, p));
            var mil = UIKit.MakeButton(pt, "Album\nrewards", () => app.ShowRewards("albums"), ready > 0 ? RewardUI.Claim : UIKit.Button, 17);
            var milRt = mil.GetComponent<RectTransform>();
            milRt.Place(W - 14 - 168, 654, 168, 60);
            RewardUI.Badge(milRt, ready);

            var open = UIKit.MakeButton(pt, unplaced > 0 ? $"Open album ({unplaced} new)" : "Open album", () => app.ShowAlbum(a), UIKit.Button, 22);
            open.GetComponent<RectTransform>().Place(W / 2 - 410, 654, 400, 60);
            var openPack = UIKit.MakeButton(pt, packs > 0 ? $"Open a pack ({packs})" : "Buy packs", () =>
            {
                if (CollectionStore.Data.PacksOf(a.id) > 0) app.ShowPackOpening(a);
                else app.ShowStore(a);
            }, packs > 0 ? UIKit.ButtonHot : new Color32(150, 110, 30, 255), 22);
            openPack.GetComponent<RectTransform>().Place(W / 2 + 10, 654, 400, 60);
            int boosters = col.PacksOf(a.id, PackType.Booster), smallPacks = col.PacksOf(a.id, PackType.Pack);
            var kinds = UIKit.Label(pt, $"Booster packs: {boosters}   ·   Packs: {smallPacks}", 20, packs > 0 ? UIKit.Accent : UIKit.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
            kinds.rectTransform.Place(px + pw / 2 - 200, 92 + ph + 2, 400, 28);
            string note = a.uncommons == a.commons ? "  (this set has no Uncommons - those cards are Commons)" : "";
            var info = UIKit.Label(pt, $"Pack: {Album.CardRange(PackType.Pack)} cards  ·  Booster pack: {Album.CardRange(PackType.Booster)} cards (double)  ·  Common · Uncommon · Reverse Holo · Rare or better · Energy · coupon" + note, 16, UIKit.TextDim, TextAnchor.MiddleCenter);
            info.rectTransform.Place(20, 720, W - 40, 50);
        }
    }

    // ====================================================================== album

    public class AlbumScreen : MonoBehaviour
    {
        const int PerPage = 9, PerSpread = 18;
        const float SlotW = 150, SlotH = 209, PageW = 520, PageH = 740;
        const float BinderX = 400, BinderY = 96, SpineW = 70;

        App app;
        Album album;
        CollectionData col;
        RectTransform root, pagesGroup, leftPage, rightPage, previewHolder, trayContent, dragLayer, msgLayer;
        CanvasGroup pagesFade;
        Text spreadText, previewText, trayLabel, statsText, messageText;
        Image messageBox;
        int spread;
        int Spreads => Mathf.Max(1, (album.slots.Count + PerSpread - 1) / PerSpread);
        readonly Dictionary<int, AlbumSlot> slotViews = new Dictionary<int, AlbumSlot>();
        bool turning;
        float messageTimer;
        Text coinsText;
        Button sellButton;

        public static AlbumScreen Create(App app, Transform parent, Album album)
        {
            var r = UIKit.Rect(parent, "Album").Stretch();
            var s = r.gameObject.AddComponent<AlbumScreen>();
            s.app = app;
            s.album = album;
            s.col = CollectionStore.Data;
            s.root = r;
            s.Build();
            return s;
        }

        void Build()
        {
            UIKit.Background(root, new Color32(8, 26, 34, 255));
            // subtle tech-style frame lines
            foreach (var (x, y, w, h) in new[] { (12f, 12f, 1896f, 2f), (12f, 1066f, 1896f, 2f), (12f, 12f, 2f, 1056f), (1906f, 12f, 2f, 1056f) })
            {
                var l = UIKit.Box(root, "Line", new Color(0.3f, 0.8f, 0.9f, 0.25f), null);
                l.sprite = null;
                l.rectTransform.Place(x, y, w, h);
            }
            var glow = Fx.Raw(root, "Glow", Fx.Glow, new Color(0.2f, 0.7f, 0.8f, 0.18f));
            glow.rectTransform.PlaceCenter(960, 470, 1700, 1100);

            UIKit.Title(root, album.title + "  ·  Album", 0, 40);
            statsText = UIKit.Label(root, "", 20, UIKit.TextDim, TextAnchor.MiddleCenter);
            statsText.rectTransform.Place(0, 55, 1920, 25);

            // binder
            float bw = PageW * 2 + SpineW + 40, bh = PageH + 30;
            var cover = UIKit.Box(root, "BinderCover", new Color32(28, 40, 52, 255), UIKit.Rounded);
            cover.rectTransform.Place(BinderX - 20, BinderY - 14, bw, bh);
            var edge = UIKit.Box(cover.transform, "Edge", new Color(0.35f, 0.85f, 0.95f, 0.12f), UIKit.Rounded);
            edge.rectTransform.Stretch(-3, -3, -3, -3);
            edge.transform.SetAsFirstSibling();

            pagesGroup = UIKit.Rect(root, "Pages").Place(BinderX, BinderY, PageW * 2 + SpineW, PageH);
            pagesFade = pagesGroup.gameObject.AddComponent<CanvasGroup>();
            leftPage = MakePage(pagesGroup, 0);
            rightPage = MakePage(pagesGroup, PageW + SpineW);

            // spine & rings (drawn on top of the pages)
            var spine = UIKit.Box(root, "Spine", new Color32(20, 28, 36, 255), null);
            spine.sprite = null;
            spine.rectTransform.Place(BinderX + PageW + 6, BinderY, SpineW - 12, PageH);
            var rail = UIKit.Box(root, "Rail", new Color32(120, 132, 140, 255), UIKit.RoundedSmall);
            rail.rectTransform.Place(BinderX + PageW + SpineW / 2 - 9, BinderY + 30, 18, PageH - 60);
            foreach (var ry in new[] { 0.16f, 0.5f, 0.84f })
            {
                float cx = BinderX + PageW + SpineW / 2, cy = BinderY + PageH * ry;
                var ring = UIKit.Box(root, "Ring", new Color32(190, 200, 206, 255), UIKit.Circle);
                ring.rectTransform.PlaceCenter(cx, cy, 64, 46);
                var hole = UIKit.Box(ring.transform, "Hole", new Color32(26, 34, 42, 255), UIKit.Circle);
                hole.rectTransform.Stretch(9, 9, 9, 9);
                var shineR = UIKit.Box(ring.transform, "Shine", new Color(1, 1, 1, 0.5f), UIKit.Circle);
                shineR.rectTransform.Place(10, 4, 20, 8);
            }

            // navigation
            // page arrows sit in the gap between the side panels and the binder, centred on the binder
            float midY = BinderY + PageH / 2;
            MakeNav("<", BinderX - 20 - 92, midY - 84, () => TurnTo(spread - 1));
            MakeNav("<<", BinderX - 20 - 92, midY + 8, () => TurnTo(0));
            MakeNav(">", BinderX - 20 + bw + 16, midY - 84, () => TurnTo(spread + 1));
            MakeNav(">>", BinderX - 20 + bw + 16, midY + 8, () => TurnTo(Spreads - 1));
            spreadText = UIKit.Label(root, "", 22, UIKit.Text, TextAnchor.MiddleCenter);
            spreadText.rectTransform.Place(BinderX, BinderY + PageH + 18, PageW * 2 + SpineW, 30);

            // left: preview
            previewHolder = UIKit.Rect(root, "Preview").Place(24, 110, 250, 349);
            previewText = UIKit.Label(root, "Hover over a card or a sleeve.\n\nDrag new cards from the tray at the bottom into their numbered sleeve. Click a tray card to jump to its page.", 18, UIKit.Text, TextAnchor.UpperLeft);
            previewText.rectTransform.Place(20, 470, 262, 400);

            // right: actions
            coinsText = Coins.Hud(root, 1650, 110);
            sellButton = UIKit.MakeButton(root, "Sell duplicates", ShowSellPanel, new Color32(150, 110, 30, 255), 22);
            sellButton.GetComponent<RectTransform>().Place(1640, 220, 250, 60);
            var storeBtn = UIKit.MakeButton(root, "Store", () => app.ShowStore(album), UIKit.Button, 22);
            storeBtn.GetComponent<RectTransform>().Place(1640, 540, 250, 60);
            var autoBtn = UIKit.MakeButton(root, "Auto-place all", AutoPlaceAll, UIKit.Button, 22);
            autoBtn.GetComponent<RectTransform>().Place(1640, 300, 250, 60);
            var packsBtn = UIKit.MakeButton(root, "Open packs", () => app.ShowPackOpening(album), UIKit.ButtonHot, 22);
            packsBtn.GetComponent<RectTransform>().Place(1640, 380, 250, 60);
            UIKit.NavButton(root, "Back", () => app.ShowCollection());

            // bottom: tray of cards that aren't in the album yet
            trayLabel = UIKit.Label(root, "", 20, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            trayLabel.rectTransform.Place(40, 892, 1200, 28);
            var tray = UIKit.MakeScroll(root, false, out trayContent, new Color(0, 0, 0, 0.35f));
            tray.GetComponent<RectTransform>().Place(30, 920, 1860, 150);
            UIKit.HList(trayContent, 10, 6).childAlignment = TextAnchor.MiddleLeft;

            // notifications appear in their own box in the right column, clear of the binder and page numbers
            messageBox = UIKit.Box(root, "MessageBox", new Color32(20, 34, 44, 240));
            messageBox.rectTransform.Place(1630, 620, 270, 150);
            messageBox.raycastTarget = false;
            messageText = UIKit.Label(messageBox.transform, "", 21, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            messageText.rectTransform.Stretch(12, 8, 12, 8);
            messageBox.gameObject.SetActive(false);

            dragLayer = UIKit.Rect(root, "DragLayer").Stretch();
            msgLayer = dragLayer;

            // start on the first spread that has a card waiting, otherwise the first page
            var firstUnplaced = UnplacedCards().FirstOrDefault();
            spread = firstUnplaced != null ? album.SlotOf(firstUnplaced.id) / PerSpread : 0;
            DrawSpread();
            DrawTray();
            UpdateStats();

            // little "album opens" animation
            pagesGroup.localScale = new Vector3(0.05f, 1, 1);
            StartCoroutine(Fx.Tween(0.45f, k => pagesGroup.localScale = new Vector3(Mathf.Lerp(0.05f, 1, k), 1, 1), Fx.EaseOut));
        }

        RectTransform MakePage(RectTransform parent, float x)
        {
            var page = UIKit.Box(parent, "Page", new Color32(196, 214, 222, 40), UIKit.RoundedSmall);
            page.rectTransform.Place(x, 0, PageW, PageH);
            return page.rectTransform;
        }

        void MakeNav(string label, float x, float y, Action act)
        {
            var b = UIKit.MakeButton(root, label, act, new Color32(30, 70, 84, 255), 30);
            b.GetComponent<RectTransform>().Place(x, y, 76, 76);
        }

        void Update()
        {
            if (messageTimer > 0)
            {
                messageTimer -= Time.unscaledDeltaTime;
                if (messageTimer <= 0) { messageText.text = ""; messageBox.gameObject.SetActive(false); }
            }
        }

        void Message(string text, Color color, float seconds = 2.5f)
        {
            messageText.text = text;
            messageText.color = color;
            messageBox.gameObject.SetActive(true);
            messageTimer = seconds;
        }

        // ------------------------------------------------------------------ data helpers

        List<CardData> UnplacedCards() =>
            album.slots.Where(c => col.Owned(c.id) > 0 && !col.IsPlaced(c.id)).ToList();

        void UpdateStats()
        {
            int total = album.slots.Count;
            int placed = album.slots.Count(c => col.IsPlaced(c.id));
            int owned = album.slots.Count(c => col.Owned(c.id) > 0);
            statsText.text = $"{placed} / {total} cards in the album ({(total == 0 ? 0 : placed * 100 / total)}%)   ·   collected {owned}   ·   {album.title} packs: {col.PacksOf(album.id)}";
            spreadText.text = $"Pages {spread * 2 + 1}–{spread * 2 + 2}   ·   spread {spread + 1} / {Spreads}";
            int n = UnplacedCards().Count;
            int dupValue = DuplicateCards().Sum(c => Economy.ExtraValue(c, col.Get(c.id))) + col.energyCards * Economy.EnergySellPrice;
            if (sellButton != null) sellButton.SetLabel(dupValue > 0 ? $"Sell duplicates (+{dupValue:N0})" : "Sell duplicates");
            Coins.Refresh(coinsText);
            trayLabel.text = n > 0 ? $"New cards to place ({n}) - drag each one into its sleeve" : "All collected cards are in the album. Open more packs to find new ones!";
        }

        string SectionOf(int index, out int numberInSection)
        {
            var sec = album.sections.LastOrDefault(s => s.start <= index);
            numberInSection = index - sec.start + 1;
            return sec.label;
        }

        // ------------------------------------------------------------------ drawing

        void DrawSpread()
        {
            slotViews.Clear();
            DrawPage(leftPage, spread * PerSpread);
            DrawPage(rightPage, spread * PerSpread + PerPage);
            UpdateStats();
        }

        void DrawPage(RectTransform page, int first)
        {
            UIKit.Clear(page);
            if (first >= album.slots.Count) return;
            string section = SectionOf(first, out int n0);
            int lastIdx = Mathf.Min(album.slots.Count - 1, first + PerPage - 1);
            SectionOf(lastIdx, out int n1);
            var head = UIKit.Label(page, $"{section}   #{album.slots[first].number}–#{album.slots[lastIdx].number}", 17, new Color32(190, 230, 240, 255), TextAnchor.MiddleCenter);
            head.rectTransform.Place(0, 4, PageW, 26);
            float gapX = (PageW - 3 * SlotW) / 4, gapY = 18;
            for (int i = 0; i < PerPage; i++)
            {
                int idx = first + i;
                if (idx >= album.slots.Count) break;
                float x = gapX + (i % 3) * (SlotW + gapX), y = 36 + (i / 3) * (SlotH + gapY);
                var slot = AlbumSlot.Create(this, page, idx, album.slots[idx], x, y, SlotW, SlotH);
                slotViews[idx] = slot;
                slot.Refresh(col);
            }
        }

        void DrawTray()
        {
            UIKit.Clear(trayContent);
            foreach (var c in UnplacedCards())
            {
                var card = c;
                var v = CardView.Create(trayContent, c, 98, 137);
                v.Layout(98, 137);
                var drag = v.gameObject.AddComponent<TrayCard>();
                drag.screen = this;
                drag.data = c;
                var o = col.Get(c.id);
                if (o != null && o.holo > 0) HoloShimmer.Add(v.Rect, 0.3f);
                var ev = v.Events();
                ev.onEnter = () => Preview(card, true);
                ev.onClick = () => JumpTo(card);
            }
        }

        public void Preview(CardData d, bool owned)
        {
            UIKit.Clear(previewHolder);
            int idx = album.SlotOf(d.id);
            SectionOf(idx, out _);
            if (owned)
            {
                var v = CardView.Create(previewHolder, d, 250, 349);
                v.Rect.Place(0, 0, 250, 349);
                var o = col.Get(d.id);
                if (o != null && o.holo > 0) HoloShimmer.Add(v.Rect, 0.35f);
                string where = col.IsPlaced(d.id) ? "In the album" : "Not placed yet - drag it into its sleeve";
                previewText.text = $"<b><size=22>{d.name}</size></b>\n{d.rarity}\n#{d.number} · {d.setName}\n\nCopies: {o?.count ?? 0}" +
                                   (o != null && o.holo > 0 ? $"  (reverse holo: {o.holo})" : "") + $"\n\n<color=#9fd8e4>{where}</color>";
            }
            else
            {
                var sleeve = UIKit.Box(previewHolder, "Empty", new Color(1, 1, 1, 0.08f), UIKit.RoundedSmall);
                sleeve.rectTransform.Place(0, 0, 250, 349);
                UIKit.Label(sleeve.transform, "?", 140, new Color(1, 1, 1, 0.25f), TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();
                previewText.text = $"<b><size=22>Sleeve #{d.number}</size></b>\n{d.setName}\n\nNot collected yet.\nKeep opening packs!";
            }
        }

        // ------------------------------------------------------------------ selling duplicates

        List<CardData> DuplicateCards() => album.slots.Where(c => Economy.Extra(col.Get(c.id)) > 0).ToList();

        RectTransform sellLayer;

        void ShowSellPanel()
        {
            if (sellLayer != null) Destroy(sellLayer.gameObject);
            var layer = UIKit.Box(dragLayer, "SellLayer", new Color(0, 0, 0, 0.7f), null);
            layer.sprite = null;
            layer.rectTransform.Stretch();
            sellLayer = layer.rectTransform;
            var panel = UIKit.Box(layer.transform, "SellPanel", UIKit.Panel);
            panel.rectTransform.PlaceCenter(960, 540, 1500, 940);
            panel.Events(); // swallow clicks
            var title = UIKit.Label(panel.transform, "Sell duplicates", 38, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(30, 14, 600, 56);
            var hud = Coins.Hud(panel.transform, 1240, 18);
            var note = UIKit.Label(panel.transform, "You always keep one copy of every card (a reverse holo if you have one). Reverse holo copies sell for 50% more.", 19, UIKit.TextDim, TextAnchor.MiddleLeft);
            note.rectTransform.Place(30, 70, 1440, 30);

            var dups = DuplicateCards();
            int total = dups.Sum(c => Economy.ExtraValue(c, col.Get(c.id)));
            int energyValue = col.energyCards * Economy.EnergySellPrice;

            var sellAll = UIKit.MakeButton(panel.transform, total > 0 ? $"Sell all card duplicates  (+{total:N0})" : "No duplicate cards", () =>
            {
                int earned = dups.Sum(c => Economy.Sell(col, c, 999));
                AfterSale(earned);
            }, UIKit.ButtonHot, 22);
            sellAll.interactable = total > 0;
            sellAll.GetComponent<RectTransform>().Place(30, 110, 520, 58);
            var sellEnergy = UIKit.MakeButton(panel.transform, col.energyCards > 0 ? $"Sell {col.energyCards} Basic Energy  (+{energyValue:N0})" : "No Basic Energy to sell", () =>
            {
                AfterSale(Economy.SellEnergy(col));
            }, UIKit.Button, 22);
            sellEnergy.interactable = col.energyCards > 0;
            sellEnergy.GetComponent<RectTransform>().Place(570, 110, 460, 58);
            var close = UIKit.MakeButton(panel.transform, "Close", () => { Destroy(layer.gameObject); sellLayer = null; }, new Color32(80, 80, 80, 255), 22);
            close.GetComponent<RectTransform>().Place(1290, 110, 180, 58);

            var sr = UIKit.MakeScroll(panel.transform, true, out var content);
            sr.GetComponent<RectTransform>().Place(30, 184, 1440, 730);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(220, 300);
            grid.spacing = new Vector2(14, 14);
            grid.padding = new RectOffset(10, 10, 10, 10);
            if (dups.Count == 0)
            {
                var none = UIKit.Label(content, "No duplicates yet.\nOpen more packs!", 26, UIKit.TextDim, TextAnchor.MiddleCenter);
                none.Layout(400, 200);
            }
            foreach (var c in dups)
            {
                var card = c;
                var o = col.Get(c.id);
                var cell = UIKit.Rect(content, "Dup");
                var v = CardView.Create(cell, c, 150, 209);
                v.Rect.Place(35, 0, 150, 209);
                if (o.holo > 0) HoloShimmer.Add(v.Rect, 0.25f);
                v.Events().onEnter = () => Preview(card, true);
                var info = UIKit.Label(cell, $"×{Economy.Extra(o)} extra  ·  {Economy.NextPrice(c, o)} each", 15, UIKit.Text, TextAnchor.MiddleCenter);
                info.rectTransform.Place(0, 212, 220, 24);
                var one = UIKit.MakeButton(cell, "Sell 1", () => AfterSale(Economy.Sell(col, card, 1)), UIKit.Button, 17);
                one.GetComponent<RectTransform>().Place(4, 240, 104, 50);
                var all = UIKit.MakeButton(cell, $"All +{Economy.ExtraValue(c, o)}", () => AfterSale(Economy.Sell(col, card, 999)), new Color32(150, 110, 30, 255), 17);
                all.GetComponent<RectTransform>().Place(112, 240, 104, 50);
            }
        }

        void AfterSale(int earned)
        {
            CollectionStore.Save();
            if (earned > 0) Message($"+{earned:N0} Pokecoins!", UIKit.Accent, 2f);
            DrawSpread();      // refresh the ×N badges
            UpdateStats();
            ShowSellPanel();   // rebuild with the new counts
            if (earned > 0) StartCoroutine(CoinBurst(earned));
        }

        IEnumerator CoinBurst(int amount)
        {
            int n = Mathf.Clamp(amount / 10, 4, 18);
            var coins = new List<RectTransform>();
            for (int i = 0; i < n; i++)
            {
                var c = Coins.Icon(dragLayer, 40);
                c.anchorMin = c.anchorMax = new Vector2(0, 1);
                c.pivot = new Vector2(0.5f, 0.5f);
                coins.Add(c);
            }
            var target = new Vector2(1680, -138);
            var starts = coins.Select(_ => new Vector2(960 + UnityEngine.Random.Range(-260f, 260f), -540 + UnityEngine.Random.Range(-160f, 160f))).ToList();
            yield return Fx.Tween(0.8f, k =>
            {
                for (int i = 0; i < coins.Count; i++)
                {
                    if (coins[i] == null) continue;
                    float kk = Mathf.Clamp01(k * 1.3f - i * 0.02f);
                    coins[i].anchoredPosition = Vector2.Lerp(starts[i], target, Fx.EaseInOut(kk)) + new Vector2(0, Mathf.Sin(kk * Mathf.PI) * 120);
                }
            });
            foreach (var c in coins) if (c != null) Destroy(c.gameObject);
            Coins.Refresh(coinsText);
        }

        // ------------------------------------------------------------------ page turning

        void TurnTo(int target)
        {
            target = Mathf.Clamp(target, 0, Spreads - 1);
            if (target == spread || turning) return;
            StartCoroutine(Turn(target));
        }

        IEnumerator Turn(int target)
        {
            turning = true;
            float dir = target > spread ? -1 : 1;
            var basePos = pagesGroup.anchoredPosition;
            yield return Fx.Tween(0.16f, k =>
            {
                pagesFade.alpha = 1 - k;
                pagesGroup.anchoredPosition = basePos + new Vector2(dir * 60 * k, 0);
                pagesGroup.localScale = new Vector3(1 - 0.06f * k, 1, 1);
            });
            spread = target;
            DrawSpread();
            yield return Fx.Tween(0.2f, k =>
            {
                pagesFade.alpha = k;
                pagesGroup.anchoredPosition = basePos + new Vector2(-dir * 60 * (1 - k), 0);
                pagesGroup.localScale = new Vector3(0.94f + 0.06f * k, 1, 1);
            }, Fx.EaseOut);
            pagesGroup.anchoredPosition = basePos;
            pagesGroup.localScale = Vector3.one;
            turning = false;
        }

        public void JumpTo(CardData d)
        {
            int idx = album.SlotOf(d.id);
            if (idx < 0) return;
            StartCoroutine(JumpAndPulse(idx));
        }

        IEnumerator JumpAndPulse(int idx)
        {
            int target = idx / PerSpread;
            if (target != spread)
            {
                while (turning) yield return null;
                yield return Turn(target);
            }
            if (slotViews.TryGetValue(idx, out var s)) s.Pulse(UIKit.Accent);
        }

        // ------------------------------------------------------------------ drag & drop

        RectTransform ghost;
        CardData dragging;

        public void BeginDrag(CardData d, PointerEventData e)
        {
            dragging = d;
            ghost = UIKit.Rect(dragLayer, "Ghost");
            ghost.anchorMin = ghost.anchorMax = new Vector2(0.5f, 0.5f);
            ghost.sizeDelta = new Vector2(SlotW, SlotH);
            var v = CardView.Create(ghost, d, SlotW, SlotH);
            v.Rect.Stretch();
            v.SetHighlight(true, UIKit.Accent);
            var cg = ghost.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            ghost.localRotation = Quaternion.Euler(0, 0, 4);
            MoveGhost(e);
            Preview(d, true);
            // turn to the right page so the target sleeve is visible
            int idx = album.SlotOf(d.id);
            if (idx / PerSpread != spread) TurnTo(idx / PerSpread);
            StartCoroutine(HighlightTargetSoon(idx));
        }

        IEnumerator HighlightTargetSoon(int idx)
        {
            while (turning) yield return null;
            if (dragging != null && slotViews.TryGetValue(idx, out var s)) s.SetTarget(true);
        }

        public void Drag(PointerEventData e) => MoveGhost(e);

        void MoveGhost(PointerEventData e)
        {
            if (ghost == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(dragLayer, e.position, e.pressEventCamera, out var local))
                ghost.anchoredPosition = local;
        }

        public void EndDrag(PointerEventData e)
        {
            var d = dragging;
            dragging = null;
            foreach (var s in slotViews.Values) s.SetTarget(false);
            if (ghost == null || d == null) return;
            int target = album.SlotOf(d.id);
            var hitGo = e.pointerCurrentRaycast.gameObject;
            var slot = hitGo != null ? hitGo.GetComponentInParent<AlbumSlot>() : null;
            if (slot != null && slot.index == target)
            {
                StartCoroutine(PlaceAnimated(d, slot));
                return;
            }
            if (slot != null)
            {
                slot.Pulse(UIKit.Bad);
                Message($"That's sleeve #{slot.data.number}. {d.name} goes in #{d.number}.", new Color32(255, 140, 120, 255));
            }
            var g = ghost;
            ghost = null;
            StartCoroutine(FadeOut(g));
        }

        IEnumerator FadeOut(RectTransform g)
        {
            var cg = g.GetComponent<CanvasGroup>();
            yield return Fx.Tween(0.2f, k => { cg.alpha = 1 - k; g.localScale = Vector3.one * (1 - 0.3f * k); });
            Destroy(g.gameObject);
        }

        IEnumerator PlaceAnimated(CardData d, AlbumSlot slot)
        {
            var g = ghost;
            ghost = null;
            // fly the ghost into the sleeve
            var targetWorld = slot.transform.position;
            var start = g.position;
            yield return Fx.Tween(0.15f, k =>
            {
                g.position = Vector3.Lerp(start, targetWorld + new Vector3(0, 0, 0), k);
                g.localRotation = Quaternion.Euler(0, 0, 4 * (1 - k));
            }, Fx.EaseOut);
            Destroy(g.gameObject);
            Place(d, slot);
        }

        void Place(CardData d, AlbumSlot slot)
        {
            var o = col.GetOrAdd(d.id);
            o.placed = true;
            Progress.Record(col, "place");
            CollectionStore.Save();
            if (slot != null)
            {
                slot.Refresh(col);
                slot.Pop();
            }
            Message($"{d.name} added to the album!", new Color32(140, 240, 170, 255), 1.6f);
            DrawTray();
            UpdateStats();
            if (UnplacedCards().Count == 0) Message("Every card you own is in the album!", UIKit.Accent, 3f);
        }

        void AutoPlaceAll()
        {
            var list = UnplacedCards();
            if (list.Count == 0) { Message("Nothing to place.", UIKit.TextDim); return; }
            foreach (var c in list) col.GetOrAdd(c.id).placed = true;
            Progress.Record(col, "place", list.Count);
            CollectionStore.Save();
            DrawSpread();
            foreach (var c in list)
                if (slotViews.TryGetValue(album.SlotOf(c.id), out var s)) s.Pop();
            DrawTray();
            UpdateStats();
            Message($"Placed {list.Count} card(s) in the album.", new Color32(140, 240, 170, 255));
        }
    }

    /// <summary>One sleeve on an album page.</summary>
    public class AlbumSlot : MonoBehaviour
    {
        public int index;
        public CardData data;
        AlbumScreen screen;
        RectTransform rt, content;
        Image frame;
        float w, h;

        public static AlbumSlot Create(AlbumScreen screen, RectTransform page, int index, CardData data, float x, float y, float w, float h)
        {
            var frame = UIKit.Box(page, "Sleeve #" + data.number, new Color(1, 1, 1, 0.16f), UIKit.RoundedSmall);
            frame.rectTransform.Place(x, y, w, h);
            var s = frame.gameObject.AddComponent<AlbumSlot>();
            s.screen = screen;
            s.index = index;
            s.data = data;
            s.rt = frame.rectTransform;
            s.frame = frame;
            s.w = w;
            s.h = h;
            s.content = UIKit.Rect(frame.transform, "Content");
            s.content.Stretch();
            return s;
        }

        public void Refresh(CollectionData col)
        {
            UIKit.Clear(content);
            var o = col.Get(data.id);
            bool placed = o != null && o.placed;
            if (placed)
            {
                var v = CardView.Create(content, data, w - 8, h - 8);
                v.Rect.Stretch(4, 4, 4, 4);
                if (o.holo > 0) HoloShimmer.Add(v.Rect, 0.25f);
                if (o.count > 1)
                {
                    var badge = UIKit.Box(content, "Count", new Color32(20, 30, 40, 220), UIKit.RoundedSmall);
                    badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(1, 0);
                    badge.rectTransform.pivot = new Vector2(1, 0);
                    badge.rectTransform.anchoredPosition = new Vector2(-6, 6);
                    badge.rectTransform.sizeDelta = new Vector2(42, 24);
                    badge.raycastTarget = false;
                    UIKit.Label(badge.transform, "×" + o.count, 16, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();
                }
                var ev = v.Events();
                ev.onEnter = () => screen.Preview(data, true);
            }
            else
            {
                // empty plastic sleeve: inner panel, a soft sheen, the card number
                var inner = UIKit.Box(content, "Inner", new Color32(10, 30, 40, 120), UIKit.RoundedSmall);
                inner.rectTransform.Stretch(5, 5, 5, 5);
                inner.raycastTarget = false;
                var sheen = Fx.Raw(content, "Sheen", Fx.Rainbow, new Color(1, 1, 1, 0.07f));
                sheen.rectTransform.Stretch(5, 5, 5, 5);
                sheen.uvRect = new Rect(index * 0.13f, 0, 0.6f, 0.6f);
                var plus = UIKit.Label(content, "+", 40, new Color(1, 1, 1, 0.25f), TextAnchor.MiddleCenter);
                plus.rectTransform.Stretch(0, 0, 0, 20);
                bool owned = o != null && o.count > 0;
                var num = UIKit.Label(content, "#" + data.number + (owned ? "\nNEW - drag here" : ""), 17, owned ? (Color)UIKit.Accent : new Color(1, 1, 1, 0.45f), TextAnchor.LowerCenter, FontStyle.Bold);
                num.rectTransform.Stretch(4, 4, 4, 10);
                frame.Events().onEnter = () => screen.Preview(data, owned);
                if (owned) frame.color = new Color(1f, 0.8f, 0.3f, 0.35f);
            }
        }

        public void SetTarget(bool on)
        {
            frame.color = on ? new Color(1f, 0.8f, 0.3f, 0.9f) : new Color(1, 1, 1, 0.16f);
            if (on) Pulse(UIKit.Accent);
        }

        public void Pulse(Color c)
        {
            if (!isActiveAndEnabled) return;
            StartCoroutine(PulseRoutine(c));
        }

        IEnumerator PulseRoutine(Color c)
        {
            var baseColor = frame.color;
            yield return Fx.Tween(0.6f, k =>
            {
                float a = Mathf.Sin(k * Mathf.PI * 2);
                frame.color = Color.Lerp(baseColor, c, Mathf.Abs(a));
                rt.localScale = Vector3.one * (1 + 0.05f * Mathf.Abs(a));
            });
            rt.localScale = Vector3.one;
            frame.color = baseColor;
        }

        public void Pop()
        {
            if (!isActiveAndEnabled) return;
            StartCoroutine(Fx.Tween(0.35f, k => rt.localScale = Vector3.one * (1 + 0.15f * Mathf.Sin(k * Mathf.PI)), Fx.EaseOut));
        }
    }

    /// <summary>A card in the tray that can be dragged into the album (horizontal drags scroll the tray instead).</summary>
    public class TrayCard : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public AlbumScreen screen;
        public CardData data;
        ScrollRect scroll;
        bool scrolling;

        public void OnBeginDrag(PointerEventData e)
        {
            scroll = GetComponentInParent<ScrollRect>();
            scrolling = Mathf.Abs(e.delta.x) > Mathf.Abs(e.delta.y) * 1.5f && scroll != null;
            if (scrolling) scroll.OnBeginDrag(e);
            else screen.BeginDrag(data, e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (scrolling) scroll.OnDrag(e);
            else screen.Drag(e);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (scrolling) scroll.OnEndDrag(e);
            else screen.EndDrag(e);
        }
    }
}

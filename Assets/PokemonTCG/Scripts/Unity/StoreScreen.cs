using System;
// Pokecoins display and the in-game store (buy booster packs with Pokecoins).
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public static class Coins
    {
        public const string IconPath = "Pokemon Images/Collection/Pokecoin.png";

        /// <summary>A coin icon (your Pokecoin image; a plain gold circle if it's missing).</summary>
        public static RectTransform Icon(Transform parent, float size)
        {
            var tex = CollectionStore.LoadArt(IconPath);
            if (tex != null)
            {
                var r = Fx.Raw(parent, "Pokecoin", tex, Color.white);
                r.rectTransform.sizeDelta = new Vector2(size, size);
                return r.rectTransform;
            }
            var c = UIKit.Box(parent, "Pokecoin", new Color32(235, 185, 50, 255), UIKit.Circle);
            c.rectTransform.sizeDelta = new Vector2(size, size);
            c.raycastTarget = false;
            UIKit.Label(c.transform, "P", (int)(size * 0.6f), new Color32(120, 80, 10, 255), TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();
            return c.rectTransform;
        }

        /// <summary>The coin counter (same on every screen): coin + amount on a dark bar. Returns the text so it can be updated.</summary>
        public static Text Hud(Transform parent, float x, float y)
        {
            var frame = Resources.Load<Texture2D>("UI/hud");
            Text t;
            if (frame != null)
            {
                var holder = UIKit.Rect(parent, "CoinsHud").Place(x, y - 12, 240, 80);
                Fx.Raw(holder, "Frame", frame, Color.white).rectTransform.Place(0, 0, 240, 80);
                var icon = Icon(holder, 74);
                icon.Place(-6, 3, 74, 74);
                t = UIKit.Label(holder, "", 32, new Color32(242, 230, 186, 255), TextAnchor.MiddleLeft, FontStyle.Bold);
                t.rectTransform.Place(76, 0, 150, 80);
                var sh = t.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.6f);
                sh.effectDistance = new Vector2(2, -2);
            }
            else
            {
                var pill = UIKit.Box(parent, "CoinsHud", new Color32(20, 30, 40, 230));
                pill.rectTransform.Place(x, y, 230, 56);
                var icon = Icon(pill.transform, 46);
                icon.Place(6, 5, 46, 46);
                t = UIKit.Label(pill.transform, "", 26, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
                t.rectTransform.Stretch(60, 0, 8, 0);
            }
            Refresh(t);
            return t;
        }

        public static void Refresh(Text t)
        {
            if (t != null) t.text = CollectionStore.Data.coins.ToString("N0");
        }

        /// <summary>Inline amount for button labels, e.g. "150 Pokecoins".</summary>
        public static string Amount(int n) => $"{n:N0} Pokecoins";
    }

    public class StoreScreen : MonoBehaviour
    {
        App app;
        Text coinsText, packsText, info;
        RectTransform root, fx;
        Album album;
        RectTransform couponsRoot, offersRoot;
        Coupon selected;   // coupon applied to the next purchase (null = none)
        const float PackX = 735, OffersX = 920;

        public static StoreScreen Create(App app, Transform parent, Album album = null)
        {
            var r = UIKit.Rect(parent, "Store").Stretch();
            var s = r.gameObject.AddComponent<StoreScreen>();
            s.app = app;
            s.root = r;
            s.album = album ?? Album.All(CardLibrary.Instance.db).First();
            s.Build();
            return s;
        }

        void Build()
        {
            UIKit.Background(root, new Color32(16, 22, 36, 255));
            var glow = Fx.Raw(root, "Glow", Fx.Glow, new Color(1f, 0.75f, 0.3f, 0.18f));
            glow.rectTransform.PlaceCenter(960, 500, 1700, 1100);
            UIKit.Title(root, "Store");
            coinsText = Coins.Hud(root, 1660, 30);

            // every album in a scrolling list on the left
            var albums = Album.All(CardLibrary.Instance.db);
            var albumsLabel = UIKit.Label(root, "Choose an album", 22, UIKit.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold);
            albumsLabel.rectTransform.Place(34, 96, 500, 34);
            AlbumList.Create(root, "store", 30, 134, 520, 820, albums, null, album.id, AlbumList.Thumb.Pack,
                a => { if (a.id != album.id) app.ShowStore(a); },
                a => Progress.DealAlbum(albums, DateTime.Now) == a ? $"<color=#ffc42e>TODAY {Progress.DealPercent}% OFF</color> · {a.slots.Count} cards" : $"{a.slots.Count} cards",
                null,
                a => CollectionStore.Data.PacksOf(a.id));

            // the chosen album's pack
            var tex = PackArt.Textures(album).FirstOrDefault();
            float ph = 560, pw = tex != null ? ph * tex.width / tex.height : 310;
            var pglow = Fx.Raw(root, "PackGlow", Fx.Glow, new Color(1f, 0.85f, 0.4f, 0.35f));
            pglow.rectTransform.PlaceCenter(PackX, 450, pw * 2.2f, ph * 1.4f);
            var pack = PackArt.Make(root, "Pack", album, Color.white);
            pack.rectTransform.PlaceCenter(PackX, 450, pw, ph);
            // under the pack, clear of the album list on the left (two lines so it fits)
            packsText = UIKit.Label(root, "", 23, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            packsText.rectTransform.Place(572, 742, 326, 70);
            packsText.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);

            // offers on the right
            var head = UIKit.Label(root, album.title + " - Packs & Booster Packs", 36, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            if (OnSale)
            {
                var tag = UIKit.Box(root, "Deal", new Color32(220, 60, 60, 255), UIKit.RoundedSmall);
                tag.rectTransform.Place(OffersX + 700, 108, 260, 40);
                UIKit.Label(tag.transform, $"Daily deal: {Progress.DealPercent}% off!", 20, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();
            }
            head.rectTransform.Place(OffersX, 150, 960, 50);
            var sub = UIKit.Label(root, $"A booster pack has double the cards of a pack ({Album.CardRange(PackType.Booster)} instead of {Album.CardRange(PackType.Pack)}) for less than the price of two - the better deal. Cards, from most to least likely: Common · Uncommon · Reverse Holo · Rare or better · Basic Energy · code card (coupon)", 20, UIKit.TextDim, TextAnchor.MiddleLeft);
            sub.rectTransform.Place(OffersX, 194, 960, 58);
            sub.fontSize = 18;
            sub.horizontalOverflow = HorizontalWrapMode.Wrap;
            couponsRoot = UIKit.Rect(root, "Coupons").Place(OffersX, 254, 960, 70);
            offersRoot = UIKit.Rect(root, "Offers").Place(OffersX, 330, 960, 420);
            DrawCoupons();
            DrawOffers();

            info = UIKit.Label(root, "", 24, UIKit.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            info.rectTransform.Place(OffersX, 760, 960, 40);
            var how = UIKit.Label(root, "Earn Pokecoins by selling duplicate cards in your album. Code cards from packs are one-use coupons (1% to 30% off).", 20, UIKit.TextDim, TextAnchor.MiddleCenter);
            how.rectTransform.Place(OffersX, 800, 960, 60);

            var open = UIKit.MakeButton(root, "Open packs", () => app.ShowPackOpening(album), UIKit.ButtonHot, 24);
            open.GetComponent<RectTransform>().Place(OffersX + 180, 880, 280, 64);
            var col = UIKit.MakeButton(root, "Collection", () => app.ShowCollection(), UIKit.Button, 24);
            col.GetComponent<RectTransform>().Place(OffersX + 480, 880, 280, 64);
            UIKit.NavButton(root, "Main menu", () => app.ShowMainMenu());
            fx = UIKit.Rect(root, "Fx").Stretch();
            Refresh();
        }

        /// <summary>Is this album today's daily deal?</summary>
        bool OnSale => Progress.DealAlbum(Album.All(CardLibrary.Instance.db), DateTime.Now)?.id == album.id;

        void DrawCoupons()
        {
            UIKit.Clear(couponsRoot);
            var coupons = CollectionStore.Data.UnusedCoupons();
            var label = UIKit.Label(couponsRoot, coupons.Count == 0 ? "Coupons: none yet - every pack has a code card with a discount." : "Use a coupon:", 21, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            label.rectTransform.Place(0, 0, coupons.Count == 0 ? 1000 : 170, 56);
            if (coupons.Count == 0) { selected = null; return; }
            if (selected != null && selected.used) selected = null;
            float x = 176;
            void Chip(string text, Coupon c, Color color)
            {
                bool on = selected == c || (c != null && selected != null && selected.percent == c.percent);
                var b = UIKit.MakeButton(couponsRoot, text, () => { selected = c; DrawCoupons(); DrawOffers(); }, on ? color : color * 0.45f + new Color(0, 0, 0, 0.55f), 19);
                float w = 30 + text.Length * 10;
                b.GetComponent<RectTransform>().Place(x, 4, w, 48);
                if (on)
                {
                    var outline = b.gameObject.AddComponent<Outline>();
                    outline.effectColor = Color.white;
                    outline.effectDistance = new Vector2(2, -2);
                }
                x += w + 10;
            }
            Chip("None", null, UIKit.Button);
            foreach (var g in coupons.GroupBy(c => c.percent).OrderByDescending(g => g.Key))
                Chip($"{g.Key}% off ×{g.Count()}", g.First(), PackOpeningScreen.CouponColor(g.Key));
        }

        void DrawOffers()
        {
            UIKit.Clear(offersRoot);
            const float ColW = 470, CardH = 108, Gap = 10;
            var columns = new[] { PackType.Booster, PackType.Pack };
            for (int c = 0; c < columns.Length; c++)
            {
                var type = columns[c];
                float x = c * (ColW + 20);
                var head = UIKit.Label(offersRoot, type == PackType.Booster ? $"Booster Packs  ·  {Album.CardRange(type)} cards" : $"Packs  ·  {Album.CardRange(type)} cards",
                    22, type == PackType.Booster ? new Color32(127, 227, 154, 255) : UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                head.rectTransform.Place(x + 4, 0, ColW, 36);
                float y = 42;
                int single = Economy.Offers.First(o => o.type == type && o.packs == 1).price;
                for (int i = 0; i < Economy.Offers.Length; i++)
                {
                    if (Economy.Offers[i].type != type) continue;
                    int idx = i;
                    var o = Economy.Offers[i];
                    int price = Economy.FinalPrice(o.price, OnSale, selected);
                    // same framed tile for both kinds: green for booster packs, teal for packs; everything sits inside the frame
                    var card = RewardUI.Framed(offersRoot, "Offer", type == PackType.Booster ? "green" : "teal", type == PackType.Booster ? new Color32(40, 70, 50, 245) : UIKit.Panel);
                    card.rectTransform.Place(x, y, ColW, CardH);
                    var name = UIKit.Label(card.transform, o.label, 25, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                    name.rectTransform.Place(26, 12, 230, 40);
                    string deal = o.packs > 1 ? $"{o.price / o.packs} each - save {single * o.packs - o.price}" : type == PackType.Booster ? "Best value per card" : "";
                    if (selected != null) deal = (deal != "" ? deal + "  ·  " : "") + $"<color=#{ColorUtility.ToHtmlStringRGB(PackOpeningScreen.CouponColor(selected.percent))}>-{selected.percent}%</color>";
                    var dl = UIKit.Label(card.transform, deal, 16, UIKit.Good, TextAnchor.MiddleLeft);
                    dl.supportRichText = true;
                    dl.rectTransform.Place(26, 54, 236, 40);
                    var icon = Coins.Icon(card.transform, 32);
                    icon.Place(258, 40, 32, 32);
                    if (selected != null || OnSale)
                    {
                        var old = UIKit.Label(card.transform, o.price.ToString("N0"), 16, UIKit.TextDim, TextAnchor.MiddleLeft);
                        old.rectTransform.Place(294, 16, 80, 22);
                        var strike = UIKit.Box(old.transform, "Strike", UIKit.TextDim, null);
                        strike.sprite = null;
                        strike.rectTransform.Place(0, 10, 6 + o.price.ToString("N0").Length * 9, 2);
                    }
                    var priceText = UIKit.Label(card.transform, price.ToString("N0"), 25, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
                    priceText.rectTransform.Place(294, 34, 78, 44);
                    priceText.resizeTextForBestFit = true;
                    priceText.resizeTextMinSize = 16;
                    priceText.resizeTextMaxSize = 25;
                    var buy = UIKit.MakeButton(card.transform, "Buy", () => Buy(idx), UIKit.ButtonHot, 22);
                    buy.GetComponent<RectTransform>().Place(ColW - 100, 28, 78, 52);
                    buy.interactable = CollectionStore.Data.coins >= price;
                    y += CardH + Gap;
                }
            }
        }

        void Refresh()
        {
            Coins.Refresh(coinsText);
            int b = CollectionStore.Data.PacksOf(album.id, PackType.Booster), p = CollectionStore.Data.PacksOf(album.id, PackType.Pack);
            packsText.text = $"You have {b} booster pack{(b == 1 ? "" : "s")}\nand {p} pack{(p == 1 ? "" : "s")}";
        }

        void Buy(int offer)
        {
            var o = Economy.Offers[offer];
            var used = selected;
            int price = Economy.FinalPrice(o.price, OnSale, used);
            if (!Economy.Buy(CollectionStore.Data, album.id, offer, used, OnSale))
            {
                info.color = UIKit.Bad;
                info.text = $"Not enough Pokecoins - you need {price - CollectionStore.Data.coins:N0} more.";
                return;
            }
            CollectionStore.Save();
            info.color = UIKit.Good;
            info.text = used != null ? $"Bought {o.label} for {price:N0} with your {used.percent}% coupon!" : $"Bought {o.label}!";
            selected = null;
            Refresh();
            DrawCoupons();
            DrawOffers();
            StartCoroutine(Celebrate(o.packs, o.type));
        }

        IEnumerator Celebrate(int n, PackType type)
        {
            var t = UIKit.Label(fx, $"+{n} {(type == PackType.Booster ? "booster " : "")}pack{(n > 1 ? "s" : "")}", 64, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.gameObject.AddComponent<Outline>().effectColor = Color.black;
            t.rectTransform.PlaceCenter(PackX, 450, 500, 100);
            yield return Fx.Tween(1.1f, k =>
            {
                if (t == null) return;
                t.rectTransform.anchoredPosition = new Vector2(PackX, -450 + k * 160);
                t.color = new Color(1, 0.77f, 0.18f, 1 - k * k);
            }, Fx.EaseOut);
            if (t != null) Destroy(t.gameObject);
        }
    }
}

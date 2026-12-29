// Trade-in: 5 spare copies of one rarity → 1 random card of the next rarity up, from the same album.
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public class TradeScreen : MonoBehaviour
    {
        App app;
        RectTransform root, body;
        Album album;
        readonly System.Random rng = new System.Random();

        CollectionData Col => CollectionStore.Data;

        public static TradeScreen Create(App app, Transform parent, Album album)
        {
            var r = UIKit.Rect(parent, "Trade").Stretch();
            var s = r.gameObject.AddComponent<TradeScreen>();
            s.app = app;
            s.root = r;
            var all = Album.All(CardLibrary.Instance.db);
            s.album = album ?? all.FirstOrDefault(a => a.id == CollectionScreen.selectedId) ?? all[0];
            s.Build();
            return s;
        }

        int TotalTrades(Album a) => Progress.TradeLadder.Count(r => Progress.NextRarity(a, r) != null && Progress.Spares(Col, a, r) >= Progress.TradeCost);

        void Build()
        {
            UIKit.Clear(root);
            UIKit.Background(root, new Color32(16, 30, 34, 255));
            UIKit.Title(root, "Trade-in");
            UIKit.Label(root, $"Trade {Progress.TradeCost} spare copies of one rarity for a random card of the next rarity up from the same album. " +
                              "Your last copy of every card is always kept, and cards you're missing come up more often.",
                20, UIKit.TextDim, TextAnchor.MiddleCenter).rectTransform.Place(100, 84, 1720, 50);
            Coins.Hud(root, 1660, 30);
            UIKit.NavButton(root, "Collection", () => app.ShowCollection());

            var albums = Album.All(CardLibrary.Instance.db);
            AlbumList.Create(root, "trade", 30, 150, 600, 900, albums, null, album.id, AlbumList.Thumb.Cover,
                a => { album = a; CollectionScreen.selectedId = a.id; Build(); },
                a => { int n = TotalTrades(a); return n > 0 ? $"<color=#7fe39a>{n} trade{(n == 1 ? "" : "s")} available</color>" : "no trades yet"; },
                null, a => TotalTrades(a), "trade");

            body = UIKit.Rect(root, "Body").Place(670, 150, 1220, 900);
            UIKit.Label(body, album.title, 34, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(0, 0, 1220, 50);
            float y = 64;
            foreach (var r in Progress.TradeLadder)
            {
                var next = Progress.NextRarity(album, r);
                if (next == null || !album.slots.Any(c => c.rarity == r || (r == "Rare" && c.rarity == "Rare Holo"))) continue;
                var from = r;
                int spares = Progress.Spares(Col, album, r);
                bool ok = spares >= Progress.TradeCost;
                var row = UIKit.Box(body, r, ok ? new Color32(40, 80, 70, 255) : new Color(1, 1, 1, 0.05f), UIKit.Rounded);
                row.rectTransform.Place(0, y, 1220, 96);
                UIKit.Label(row.transform, $"{Progress.TradeCost} × {r}", 26, Fx.RarityColor(r, false), TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(24, 8, 420, 44);
                UIKit.Label(row.transform, "→  1 × " + next, 24, Fx.RarityColor(next, false), TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(450, 8, 460, 44);
                UIKit.Label(row.transform, $"You have {spares} spare {r} card{(spares == 1 ? "" : "s")} in this album", 18, UIKit.TextDim, TextAnchor.MiddleLeft).rectTransform.Place(24, 54, 800, 32);
                var b = UIKit.MakeButton(row.transform, ok ? "Trade" : $"Need {Progress.TradeCost - spares} more", () => DoTrade(from), ok ? UIKit.ButtonHot : RewardUI.Done, 22);
                b.GetComponent<RectTransform>().Place(940, 22, 260, 52);
                b.interactable = ok;
                y += 106;
            }
            if (y == 64)
                UIKit.Label(body, "This album has no rarities to trade between.", 24, UIKit.TextDim, TextAnchor.MiddleLeft).rectTransform.Place(0, 70, 1220, 40);
        }

        void DoTrade(string rarity)
        {
            var got = Progress.TradeIn(Col, album, rarity, rng);
            if (got == null) return;
            CollectionStore.Save();
            StartCoroutine(Reveal(got));
        }

        IEnumerator Reveal(CardData c)
        {
            var layer = UIKit.Box(root, "Reveal", new Color(0, 0, 0, 0.75f), null);
            layer.sprite = null;
            layer.rectTransform.Stretch();
            var glow = Fx.Raw(layer.transform, "Glow", Fx.Glow, Fx.RarityColor(c.rarity, false) * new Color(1, 1, 1, 0.6f));
            glow.rectTransform.PlaceCenter(960, 500, 900, 900);
            var holder = UIKit.Rect(layer.transform, "Card");
            holder.PlaceCenter(960, 480, 400, 558);
            var v = CardView.Create(holder, c, 400, 558);
            v.Rect.Stretch();
            bool isNew = Col.Owned(c.id) == 1;
            UIKit.Label(layer.transform, $"{c.name} - {c.rarity}{(isNew ? "  ·  NEW!" : "")}", 32, Fx.RarityColor(c.rarity, false), TextAnchor.MiddleCenter, FontStyle.Bold)
                .rectTransform.Place(0, 790, 1920, 50);
            UIKit.Label(layer.transform, "Click to continue · put it in the album from the Collection", 20, UIKit.TextDim, TextAnchor.MiddleCenter).rectTransform.Place(0, 846, 1920, 34);
            holder.localScale = new Vector3(0, 1, 1);
            yield return Fx.Tween(0.35f, k => { if (holder != null) holder.localScale = new Vector3(k, 1, 1); }, Fx.Back);
            layer.Events().onClick = () => { Destroy(layer.gameObject); Build(); };
            foreach (var e in holder.GetComponentsInChildren<UIEvents>()) e.onClick = () => { Destroy(layer.gameObject); Build(); };
        }
    }
}

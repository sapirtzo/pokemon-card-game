// Browse every card and build / save your own 60-card decks.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public class DeckBuilderScreen : MonoBehaviour
    {
        App app;
        CardDatabase db;
        DeckList deck;

        InputField nameInput, searchInput;
        RectTransform grid, deckContent, previewHolder, overlay;
        Text pageText, countText, problemsText, previewText;
        RectTransform previewBox;
        Button supertypeBtn, typeBtn, setBtn, autoBtn, uniqueBtn, ownBtn;
        int page;
        string supertype = "All", type = "All", setId = "All", search = "";
        bool automatedOnly, uniqueNames = true;
        List<CardData> filtered = new List<CardData>();
        List<(string id, string name)> sets;
        const int Cols = 7, Rows = 3;
        const float CW = 176, CH = 245;

        static readonly string[] Supertypes = { "All", "Pokemon", "Trainer", "Energy" };
        static readonly string[] TypeFilter = { "All", "Grass", "Fire", "Water", "Lightning", "Psychic", "Fighting", "Darkness", "Metal", "Dragon", "Colorless" };

        public static DeckBuilderScreen Create(App app, Transform parent, DeckList deck)
        {
            var root = UIKit.Rect(parent, "DeckBuilder").Stretch();
            var s = root.gameObject.AddComponent<DeckBuilderScreen>();
            s.app = app;
            s.db = CardLibrary.Instance.db;
            s.deck = deck?.Clone() ?? new DeckList { name = "My Deck" };
            s.Build(root);
            return s;
        }

        void Build(RectTransform root)
        {
            sets = db.all.Where(c => c.set != "energy").GroupBy(c => c.set).OrderBy(g => g.Min(c => c.order)).Select(g => (g.Key, g.First().setName)).ToList();

            // ---- top bar
            UIKit.TitleAt(root, "Deck Builder", 20, 12, 260, 32);
            nameInput = UIKit.MakeInput(root, "Deck name", 24);
            nameInput.GetComponent<RectTransform>().Place(280, 14, 420, 50);
            nameInput.text = deck.name;
            nameInput.onEndEdit.AddListener(v => deck.name = string.IsNullOrWhiteSpace(v) ? "My Deck" : v.Trim());
            float bx = 716;
            foreach (var (label, act, col) in new (string, Action, Color)[]
            {
                ("New", NewDeck, UIKit.Button), ("Load…", ShowLoad, UIKit.Button), ("Save", Save, UIKit.ButtonHot),
                ("Delete", DeleteDeck, new Color32(140, 60, 60, 255)), ("Start from theme…", ShowThemes, UIKit.Button), ("Back", () => app.ShowMainMenu(), new Color32(80, 80, 80, 255)),
            })
            {
                var b = UIKit.MakeButton(root, label, act, col, 20);
                float w = label.Length > 10 ? 220 : 120;
                b.GetComponent<RectTransform>().Place(bx, 14, w, 50);
                bx += w + 10;
            }

            // collection mode: only cards you own (and as many copies as you own) - wins with it give bonus rewards
            ownBtn = UIKit.MakeButton(root, "", () =>
            {
                deck.collectionOnly = !deck.collectionOnly;
                page = 0;
                Refilter();
                DrawDeck();
            }, new Color32(60, 120, 120, 255), 18);
            ownBtn.GetComponent<RectTransform>().Place(1606, 14, 298, 50);

            // ---- filters
            searchInput = UIKit.MakeInput(root, "Search name or text…", 20);
            searchInput.GetComponent<RectTransform>().Place(20, 78, 330, 46);
            searchInput.onValueChanged.AddListener(v => { search = v; page = 0; Refilter(); });
            supertypeBtn = UIKit.MakeButton(root, "", () => { supertype = Next(Supertypes, supertype); page = 0; Refilter(); }, UIKit.Button, 18);
            supertypeBtn.GetComponent<RectTransform>().Place(360, 78, 190, 46);
            typeBtn = UIKit.MakeButton(root, "", () => { type = Next(TypeFilter, type); page = 0; Refilter(); }, UIKit.Button, 18);
            typeBtn.GetComponent<RectTransform>().Place(560, 78, 190, 46);
            setBtn = UIKit.MakeButton(root, "", () =>
            {
                var ids = new[] { "All" }.Concat(sets.Select(x => x.id)).ToArray();
                setId = Next(ids, setId); page = 0; Refilter();
            }, UIKit.Button, 18);
            setBtn.GetComponent<RectTransform>().Place(760, 78, 270, 46);
            autoBtn = UIKit.MakeButton(root, "", () => { automatedOnly = !automatedOnly; page = 0; Refilter(); }, UIKit.Button, 18);
            autoBtn.GetComponent<RectTransform>().Place(1040, 78, 200, 46);
            uniqueBtn = UIKit.MakeButton(root, "", () => { uniqueNames = !uniqueNames; page = 0; Refilter(); }, UIKit.Button, 18);
            uniqueBtn.GetComponent<RectTransform>().Place(1250, 78, 180, 46);

            // ---- grid
            var gridBg = UIKit.Box(root, "GridBg", new Color(0, 0, 0, 0.2f));
            gridBg.rectTransform.Place(20, 134, 1410, 820);
            grid = UIKit.Rect(root, "Grid").Place(30, 140, 1400, 800);
            var prev = UIKit.MakeButton(root, "Prev", () => { if (page > 0) { page--; DrawGrid(); } }, UIKit.Button, 22);
            prev.GetComponent<RectTransform>().Place(420, 966, 180, 54);
            pageText = UIKit.Label(root, "", 22, UIKit.Text, TextAnchor.MiddleCenter);
            pageText.rectTransform.Place(610, 966, 420, 54);
            var next = UIKit.MakeButton(root, "Next", () => { if ((page + 1) * Cols * Rows < filtered.Count) { page++; DrawGrid(); } }, UIKit.Button, 22);
            next.GetComponent<RectTransform>().Place(1040, 966, 180, 54);
            var hint = UIKit.Label(root, "Click a card to add it · right-click to enlarge", 16, UIKit.TextDim);
            hint.rectTransform.Place(20, 1030, 600, 30);

            // ---- right side: preview + deck list
            var side = UIKit.Box(root, "Side", UIKit.Panel);
            side.rectTransform.Place(1444, 78, 460, 990);
            previewHolder = UIKit.Rect(side.transform, "Preview").Place(28, 28, 172, 240);
            previewBox = UIKit.Rect(side.transform, "PreviewText").Place(210, 28, 224, 240);
            UIKit.VList(previewBox, 1, 0).childAlignment = TextAnchor.UpperLeft;
            previewText = UIKit.Label(previewBox, "Hover over a card to preview it.", 15, UIKit.Text, TextAnchor.UpperLeft);
            countText = UIKit.Label(side.transform, "", 26, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            countText.rectTransform.Place(28, 280, 130, 44);
            var fill = UIKit.MakeButton(side.transform, "Fill with Energy", FillEnergy, UIKit.Button, 17);
            fill.GetComponent<RectTransform>().Place(160, 282, 176, 42);
            var clear = UIKit.MakeButton(side.transform, "Clear", () => { deck.cards.Clear(); DrawDeck(); }, new Color32(110, 70, 70, 255), 17);
            clear.GetComponent<RectTransform>().Place(342, 282, 90, 42);
            problemsText = UIKit.Label(side.transform, "", 15, UIKit.Bad, TextAnchor.UpperLeft);
            problemsText.rectTransform.Place(28, 330, 404, 56);
            var sr = UIKit.MakeScroll(side.transform, true, out deckContent, new Color(0, 0, 0, 0.25f));
            sr.GetComponent<RectTransform>().Place(26, 392, 408, 572);
            UIKit.VList(deckContent, 4, 6);

            overlay = UIKit.Rect(root, "Overlay").Stretch();
            Refilter();
            DrawDeck();
        }

        static string Next(string[] arr, string cur) => arr[(Array.IndexOf(arr, cur) + 1) % arr.Length];

        void Refilter()
        {
            supertypeBtn.SetLabel("Show: " + (supertype == "Pokemon" ? "Pokémon" : supertype));
            typeBtn.SetLabel("Type: " + type);
            setBtn.SetLabel("Set: " + (setId == "All" ? "All sets" : sets.First(x => x.id == setId).name));
            autoBtn.SetLabel(automatedOnly ? "Automated: ON" : "Automated: off");
            uniqueBtn.SetLabel(uniqueNames ? "1 per name: ON" : "1 per name: off");
            ownBtn.SetLabel(deck.collectionOnly ? "My cards only: ON (bonus)" : "My cards only: off");
            var q = search.Trim().ToLowerInvariant();
            IEnumerable<CardData> list = db.all;
            if (supertype != "All") list = list.Where(c => c.supertype == supertype);
            if (type != "All") list = list.Where(c => c.types.Contains(type));
            if (setId != "All") list = list.Where(c => c.set == setId);
            if (automatedOnly) list = list.Where(IsAutomated);
            if (deck.collectionOnly) list = list.Where(c => c.IsBasicEnergy || CollectionStore.Data.Owned(c.id) > 0);
            if (q != "") list = list.Where(c => c.name.ToLowerInvariant().Contains(q) || c.AllText().ToLowerInvariant().Contains(q));
            list = list.OrderBy(c => c.IsBasicEnergy ? 0 : 1).ThenBy(c => c.order);
            if (uniqueNames) list = list.GroupBy(c => c.name).Select(g => g.First());
            filtered = list.ToList();
            DrawGrid();
        }

        static bool IsAutomated(CardData c)
        {
            if (c.IsPokemon) return c.abilities.Length == 0 && c.attacks.All(a => !Effects.HasManual(a.ops));
            if (c.IsTrainer) return c.trainerFullyAutomated;
            return c.IsBasicEnergy;
        }

        void DrawGrid()
        {
            UIKit.Clear(grid);
            int per = Cols * Rows;
            int pages = Math.Max(1, (filtered.Count + per - 1) / per);
            page = Mathf.Clamp(page, 0, pages - 1);
            pageText.text = $"Page {page + 1} / {pages}   ({filtered.Count} cards)";
            for (int i = 0; i < per; i++)
            {
                int idx = page * per + i;
                if (idx >= filtered.Count) break;
                var d = filtered[idx];
                float x = (i % Cols) * (CW + 22), y = (i / Cols) * (CH + 16);
                var v = CardView.Create(grid, d, CW, CH);
                v.Rect.Place(x, y, CW, CH);
                int have = deck.cards.Count(id => db.Get(id)?.name == d.name);
                if (have > 0)
                {
                    var badge = UIKit.Box(v.Rect, "Count", UIKit.ButtonHot, UIKit.Circle);
                    badge.rectTransform.PlaceCenter(CW - 18, 18, 38, 38);
                    badge.raycastTarget = false;
                    UIKit.Label(badge.transform, have.ToString(), 20, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();
                }
                if (deck.collectionOnly && !d.IsBasicEnergy)
                {
                    var own = UIKit.Box(v.Rect, "Owned", new Color32(30, 90, 90, 230), UIKit.RoundedSmall);
                    own.rectTransform.Place(CW - 92, CH - 26, 88, 22);
                    own.raycastTarget = false;
                    UIKit.Label(own.transform, $"own {CollectionStore.Data.Owned(d.id)}", 12, Color.white, TextAnchor.MiddleCenter).rectTransform.Stretch();
                }
                if (!IsAutomated(d))
                {
                    var tag = UIKit.Box(v.Rect, "Manual", new Color32(160, 90, 30, 220), UIKit.RoundedSmall);
                    tag.rectTransform.Place(4, CH - 26, 80, 22);
                    tag.raycastTarget = false;
                    UIKit.Label(tag.transform, "partly manual", 11, Color.white, TextAnchor.MiddleCenter).rectTransform.Stretch();
                }
                var ev = v.Events();
                ev.onEnter = () => Preview(d);
                ev.onClick = () => AddCard(d);
                ev.onRightClick = () => Zoom(d);
            }
        }

        void Preview(CardData d)
        {
            UIKit.Clear(previewHolder);
            var v = CardView.Create(previewHolder, d, 172, 240);
            v.Rect.Place(0, 0, 172, 240);
            UIKit.Clear(previewBox);
            void T(string text)
            {
                var l = UIKit.Label(previewBox, text, 15, UIKit.Text, TextAnchor.UpperLeft);
                l.horizontalOverflow = HorizontalWrapMode.Wrap;
                l.verticalOverflow = VerticalWrapMode.Overflow;
            }
            T($"<b>{d.name}</b>");
            if (d.IsPokemon)
            {
                var head = new List<object> { $"{d.StageLabel}{(d.IsEx ? " · ex" : "")} · HP {d.hp}  " };
                foreach (var t in d.types) head.Add(UIKit.Energy(t));
                UIKit.IconRow(previewBox, 15, head.ToArray());
                foreach (var a in d.attacks)
                {
                    var row = new List<object>();
                    foreach (var c in a.cost) row.Add(UIKit.Energy(c));
                    if (a.cost.Length == 0) row.Add("<color=#a0a0a0>[free]</color>");
                    row.Add($" {a.name} <b>{a.damage}</b>");
                    UIKit.IconRow(previewBox, 15, row.ToArray());
                }
                if (d.abilities.Length > 0) T("<color=#ffb070>Has an Ability (manual)</color>");
                var rr = new List<object> { "Retreat " };
                if (d.retreat == 0) rr.Add("0");
                for (int i = 0; i < d.retreat; i++) rr.Add(UIKit.Energy("Colorless"));
                if (d.weakness != "") { rr.Add(" · Weak: "); rr.Add(UIKit.Energy(d.weakness)); }
                UIKit.IconRow(previewBox, 15, rr.ToArray());
            }
            else if (d.IsTrainer) T(string.Join(" · ", d.subtypes) + (d.trainerFullyAutomated ? "" : "\n<color=#ffb070>Effect not fully automated</color>"));
            else if (d.IsBasicEnergy) UIKit.IconRow(previewBox, 15, "Provides ", UIKit.Energy(d.ProvidedEnergy));
            T($"<color=#8898a8>{d.setName} {(d.set != "energy" ? "#" + d.number : "")}</color>");
        }

        void AddCard(CardData d)
        {
            int same = deck.cards.Count(id => db.Get(id)?.name == d.name);
            if (same >= Decks.CopiesAllowed(d)) { Flash($"You can only have {Decks.CopiesAllowed(d)} copies of {d.name}."); return; }
            if (d.IsAceSpec && deck.cards.Any(id => db.Get(id)?.IsAceSpec == true)) { Flash("Only 1 ACE SPEC card is allowed."); return; }
            if (deck.cards.Count >= 60) { Flash("The deck already has 60 cards."); return; }
            if (deck.collectionOnly && !d.IsBasicEnergy && deck.cards.Count(id => id == d.id) >= CollectionStore.Data.Owned(d.id))
            {
                Flash($"You own {CollectionStore.Data.Owned(d.id)} of this {d.name} - open more packs to use more copies (or turn off \"My cards only\").");
                return;
            }
            deck.cards.Add(d.id);
            DrawDeck();
            DrawGrid();
        }

        void RemoveCard(string id)
        {
            deck.cards.Remove(id);
            DrawDeck();
            DrawGrid();
        }

        void DrawDeck()
        {
            UIKit.Clear(deckContent);
            countText.text = $"{deck.cards.Count} / 60";
            var probs = Decks.Validate(db, deck);
            if (deck.collectionOnly) probs.AddRange(Decks.CollectionProblems(db, deck, CollectionStore.Data));
            problemsText.color = probs.Count == 0 ? UIKit.Good : UIKit.Bad;
            problemsText.text = probs.Count == 0 ? (deck.collectionOnly ? "Legal collection deck - bonus rewards when you win!" : "Legal deck - ready to play!") : string.Join("\n", probs.Take(2));
            var cards = deck.cards.Select(db.Get).Where(c => c != null).ToList();
            void Section(string title, IEnumerable<CardData> cs)
            {
                var groups = cs.GroupBy(c => c.id).OrderBy(g => g.First().name).ToList();
                if (groups.Count == 0) return;
                var h = UIKit.Label(deckContent, $"<b>{title} ({groups.Sum(g => g.Count())})</b>", 18, UIKit.Accent);
                h.Layout(-1, 26);
                foreach (var g in groups)
                {
                    var d = g.First();
                    var row = UIKit.Box(deckContent, "Row", new Color(1, 1, 1, 0.06f));
                    row.Layout(-1, 40);
                    var t = UIKit.Label(row.transform, $"{g.Count()}×  {d.name}  <color=#8898a8><size=13>{(d.set != "energy" ? d.setName : "")}</size></color>", 17, UIKit.Text);
                    t.rectTransform.Stretch(10, 0, 100, 0);
                    t.raycastTarget = true;
                    var ev = t.Events();
                    ev.onEnter = () => Preview(d);
                    ev.onRightClick = () => Zoom(d);
                    var minus = UIKit.MakeButton(row.transform, "−", () => RemoveCard(d.id), new Color32(120, 60, 60, 255), 22);
                    minus.GetComponent<RectTransform>().anchorMin = minus.GetComponent<RectTransform>().anchorMax = new Vector2(1, 0.5f);
                    minus.GetComponent<RectTransform>().pivot = new Vector2(1, 0.5f);
                    minus.GetComponent<RectTransform>().anchoredPosition = new Vector2(-50, 0);
                    minus.GetComponent<RectTransform>().sizeDelta = new Vector2(40, 32);
                    var plus = UIKit.MakeButton(row.transform, "+", () => AddCard(d), new Color32(60, 120, 80, 255), 22);
                    plus.GetComponent<RectTransform>().anchorMin = plus.GetComponent<RectTransform>().anchorMax = new Vector2(1, 0.5f);
                    plus.GetComponent<RectTransform>().pivot = new Vector2(1, 0.5f);
                    plus.GetComponent<RectTransform>().anchoredPosition = new Vector2(-6, 0);
                    plus.GetComponent<RectTransform>().sizeDelta = new Vector2(40, 32);
                }
            }
            Section("Pokémon", cards.Where(c => c.IsPokemon));
            Section("Trainers", cards.Where(c => c.IsTrainer));
            Section("Energy", cards.Where(c => c.IsEnergy));
        }

        void FillEnergy()
        {
            var cards = deck.cards.Select(db.Get).Where(c => c != null).ToList();
            var need = cards.Where(c => c.IsPokemon).SelectMany(c => c.attacks.SelectMany(a => a.cost)).Where(t => t != "Colorless" && t != "Dragon")
                .GroupBy(t => t).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
            if (need.Count == 0) need = cards.Where(c => c.IsPokemon).Select(c => c.MainType).Where(t => Decks.ThemeTypes.Contains(t)).Distinct().ToList();
            if (need.Count == 0) need.Add("Fire");
            need = need.Where(t => db.BasicEnergy(t) != null).Take(2).ToList();
            // main type gets two of every three Energy, the second type (if any) the rest
            for (int i = 0; deck.cards.Count < 60 && need.Count > 0; i++)
            {
                var t = need.Count > 1 && i % 3 == 2 ? need[1] : need[0];
                deck.cards.Add(db.BasicEnergy(t).id);
            }
            DrawDeck();
            DrawGrid();
        }

        void NewDeck()
        {
            deck = new DeckList { name = "My Deck", collectionOnly = deck.collectionOnly };
            nameInput.text = deck.name;
            DrawDeck();
            DrawGrid();
        }

        void Save()
        {
            deck.name = string.IsNullOrWhiteSpace(nameInput.text) ? "My Deck" : nameInput.text.Trim();
            DeckStore.Save(deck);
            var probs = Decks.Validate(db, deck);
            Flash(probs.Count == 0 ? $"Saved \"{deck.name}\". It now appears under Play vs Computer." : $"Saved \"{deck.name}\" - but it isn't legal yet: {probs[0]}");
        }

        void DeleteDeck()
        {
            DeckStore.Delete(deck.name);
            Flash($"Deleted \"{deck.name}\".");
        }

        void ShowLoad()
        {
            var decks = DeckStore.All();
            if (decks.Count == 0) { Flash("No saved decks yet."); return; }
            var opts = decks.Select(d => $"{d.name}  ({d.cards.Count} cards)").ToList();
            Choose("Load which deck?", opts, i =>
            {
                deck = decks[i].Clone();
                nameInput.text = deck.name;
                Refilter();
                DrawDeck();
            });
        }

        void ShowThemes()
        {
            Choose("Start from which theme deck?", Decks.ThemeTypes.Select(t => t + " theme deck").ToList(), i =>
            {
                var t = Decks.Theme(db, Decks.ThemeTypes[i], 1);
                if (t == null) return;
                t.collectionOnly = false;
                deck = t;
                deck.name = "My " + Decks.ThemeTypes[i] + " Deck";
                Refilter();
                nameInput.text = deck.name;
                DrawDeck();
                DrawGrid();
            });
        }

        // ------------------------------------------------------------------ small overlays

        RectTransform Layer(bool closeOnClick)
        {
            var l = UIKit.Box(overlay, "Layer", new Color(0, 0, 0, 0.6f), null);
            l.sprite = null;
            l.rectTransform.Stretch();
            if (closeOnClick) l.Events().onClick = () => Destroy(l.gameObject);
            return l.rectTransform;
        }

        void Choose(string title, List<string> options, Action<int> pick)
        {
            var layer = Layer(true);
            var panel = UIKit.Box(layer, "Panel", UIKit.Panel);
            float h = Math.Min(900, 100 + options.Count * 60);
            panel.rectTransform.PlaceCenter(960, 540, 700, h);
            var t = UIKit.Label(panel.transform, title, 26, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(10, 8, 680, 50);
            var sr = UIKit.MakeScroll(panel.transform, true, out var content);
            sr.GetComponent<RectTransform>().Place(20, 64, 660, h - 80);
            UIKit.VList(content, 8, 6);
            for (int i = 0; i < options.Count; i++)
            {
                int idx = i;
                var b = UIKit.MakeButton(content, options[i], () => { Destroy(layer.gameObject); pick(idx); }, UIKit.Button, 20);
                b.Layout(-1, 50);
            }
        }

        void Zoom(CardData d)
        {
            var layer = Layer(true);
            var v = CardView.Create(layer, d, 520, 724);
            v.Rect.PlaceCenter(960, 540, 520, 724);
            v.Events().onClick = () => Destroy(layer.gameObject);
        }

        void Flash(string msg)
        {
            var layer = Layer(true);
            var panel = UIKit.Box(layer, "Msg", UIKit.Panel);
            panel.rectTransform.PlaceCenter(960, 540, 900, 180);
            var t = UIKit.Label(panel.transform, msg, 24, UIKit.Text, TextAnchor.MiddleCenter);
            t.rectTransform.Stretch(20, 10, 20, 60);
            var ok = UIKit.MakeButton(panel.transform, "OK", () => Destroy(layer.gameObject), UIKit.ButtonHot, 22);
            ok.GetComponent<RectTransform>().Place(370, 120, 160, 48);
        }
    }
}

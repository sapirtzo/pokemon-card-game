// Pack opening (booster packs and regular packs) with animations: idle float + shine, tear-open, cards rise, flip-to-reveal, summary.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public class PackOpeningScreen : MonoBehaviour
    {
        const float RevealW = 330, RevealH = 460, ThumbW = 108, ThumbH = 151;
        const float CenterX = 960, CenterY = 470;

        App app;
        Album album;
        CardDatabase db;
        RectTransform root, stage, row, fxLayer, buttons, typeBar;
        PackType type;
        Text title, hint, packsText, rarityText;
        RectTransform pack, packTop, packBody, shine;
        RawImage backGlow;
        bool busy, revealing, packIdle;
        List<PulledCard> pulled;
        int index;
        RectTransform currentCard;
        readonly System.Random rng = new System.Random();
        float idleTime;

        public static PackOpeningScreen Create(App app, Transform parent, Album album, PackType? type = null)
        {
            var r = UIKit.Rect(parent, "PackOpening").Stretch();
            var s = r.gameObject.AddComponent<PackOpeningScreen>();
            s.app = app;
            s.album = album;
            var col = CollectionStore.Data;
            s.type = type ?? (col.PacksOf(album.id, PackType.Booster) > 0 ? PackType.Booster : PackType.Pack);
            s.db = CardLibrary.Instance.db;
            s.root = r;
            s.Build();
            return s;
        }

        void Build()
        {
            UIKit.Background(root, new Color32(10, 16, 28, 255));
            backGlow = Fx.Raw(root, "BackGlow", Fx.Glow, new Color(0.25f, 0.45f, 0.9f, 0.35f));
            backGlow.rectTransform.PlaceCenter(CenterX, CenterY, 1300, 1300);

            title = UIKit.Title(root, album.title, 8, 46);
            packsText = UIKit.Label(root, "", 24, UIKit.TextDim, TextAnchor.MiddleCenter);
            packsText.rectTransform.Place(0, 66, 1920, 34);

            stage = UIKit.Rect(root, "Stage").Stretch();
            fxLayer = UIKit.Rect(root, "Fx").Stretch();
            row = UIKit.Rect(root, "Row").Place(0, 880, 1920, 180);

            rarityText = UIKit.Label(root, "", 34, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            rarityText.rectTransform.Place(0, 100, 1920, 60);
            rarityText.gameObject.AddComponent<Outline>().effectColor = Color.black;

            hint = UIKit.Label(root, "", 24, UIKit.Text, TextAnchor.MiddleCenter);
            hint.rectTransform.Place(0, 820, 1920, 40);

            buttons = UIKit.Rect(root, "Buttons").Stretch();
            typeBar = UIKit.Rect(root, "PackTypes").Place(30, 110, 330, 200);
            UIKit.NavButton(root, "Back", () => app.ShowCollection());

            // clicking anywhere on the stage advances the reveal
            var click = UIKit.Box(stage, "ClickCatcher", new Color(0, 0, 0, 0), null);
            click.sprite = null;
            click.rectTransform.Stretch();
            click.Events().onClick = OnStageClick;

            ShowPack();
        }

        static string TypeName(PackType t, int n = 1) => t == PackType.Booster ? (n == 1 ? "booster pack" : "booster packs") : (n == 1 ? "pack" : "packs");

        void UpdatePacksText()
        {
            var col = CollectionStore.Data;
            int b = col.PacksOf(album.id, PackType.Booster), p = col.PacksOf(album.id, PackType.Pack);
            packsText.text = $"Booster packs left: {b}   ·   Packs left: {p}";
            title.text = album.title + (type == PackType.Booster ? " - Booster Pack" : " - Pack") + $"  ({Album.CardRange(type)} cards)";
        }

        /// <summary>Buttons on the left to switch between opening booster packs and regular packs.</summary>
        void BuildTypeBar()
        {
            UIKit.Clear(typeBar);
            var col = CollectionStore.Data;
            float y = 0;
            foreach (var t in new[] { PackType.Booster, PackType.Pack })
            {
                var tt = t;
                int n = col.PacksOf(album.id, t);
                bool on = t == type;
                var b = UIKit.MakeButton(typeBar, $"{(t == PackType.Booster ? "Booster packs" : "Packs")}: {n}\n<size=16>{Album.CardRange(t)} cards each</size>", () =>
                {
                    if (busy || !packIdle || type == tt) return;
                    type = tt;
                    if (pack != null) Destroy(pack.gameObject);
                    ShowPack();
                }, on ? UIKit.ButtonHot : UIKit.Button, 21);
                b.GetComponent<RectTransform>().Place(0, y, 300, 76);
                var lbl = b.GetComponentInChildren<Text>();
                if (lbl != null) lbl.supportRichText = true;
                if (on)
                {
                    var outline = b.gameObject.AddComponent<Outline>();
                    outline.effectColor = Color.white;
                    outline.effectDistance = new Vector2(2, -2);
                }
                y += 88;
            }
        }

        // ------------------------------------------------------------------ pack (idle)

        void ShowPack()
        {
            UIKit.Clear(row);
            UIKit.Clear(buttons);
            rarityText.text = "";
            // nothing left of this kind? switch to the other kind
            var col0 = CollectionStore.Data;
            if (col0.PacksOf(album.id, type) == 0)
            {
                var other = type == PackType.Booster ? PackType.Pack : PackType.Booster;
                if (col0.PacksOf(album.id, other) > 0) type = other;
            }
            UpdatePacksText();
            BuildTypeBar();
            var texs = PackArt.Textures(album);
            var tex = texs.Count > 0 ? texs[PackCycler.Current(texs.Count)] : null;
            float h = type == PackType.Booster ? 700 : 600, w = tex != null ? h * tex.width / tex.height : 390;

            pack = UIKit.Rect(stage, "Pack");
            pack.PlaceCenter(CenterX, CenterY, w, h);
            pack.gameObject.AddComponent<RectMask2D>();
            const float split = 0.12f; // the strip that gets torn off
            packBody = Fx.Raw(pack, "Body", tex, Color.white).rectTransform;
            packBody.GetComponent<RawImage>().uvRect = new Rect(0, 0, 1, 1 - split);
            packBody.Place(0, h * split, w, h * (1 - split));
            packTop = Fx.Raw(pack, "Top", tex, Color.white).rectTransform;
            packTop.GetComponent<RawImage>().uvRect = new Rect(0, 1 - split, 1, split);
            packTop.Place(0, 0, w, h * split);
            PackCycler cycler = null;
            if (texs.Count > 1) cycler = PackCycler.Attach(texs, packBody.GetComponent<RawImage>(), packTop.GetComponent<RawImage>());
            if (tex == null)
            {
                packBody.GetComponent<RawImage>().color = new Color32(200, 160, 50, 255);
                packTop.GetComponent<RawImage>().color = new Color32(160, 120, 30, 255);
            }
            // tear line hint
            var line = UIKit.Box(pack, "TearLine", new Color(1, 1, 1, 0.5f), null);
            line.sprite = null;
            line.rectTransform.Place(8, h * split - 1, w - 16, 2);

            shine = Fx.Raw(pack, "Shine", Fx.Streak, new Color(1, 1, 1, 0.8f)).rectTransform;
            shine.anchorMin = shine.anchorMax = new Vector2(0, 1);
            shine.sizeDelta = new Vector2(160, h * 1.6f);
            shine.localRotation = Quaternion.Euler(0, 0, -22);

            var hit = UIKit.Box(pack, "Hit", new Color(0, 0, 0, 0), null);
            hit.sprite = null;
            hit.rectTransform.Stretch();
            hit.Events().onClick = () =>
            {
                if (busy || !packIdle) return;
                if (cycler != null) cycler.enabled = false;   // keep the wrapper you clicked on
                StartCoroutine(OpenSequence());
            };

            packIdle = true;
            idleTime = 0;
            bool any = CollectionStore.Data.PacksOf(album.id, type) > 0;
            hint.text = any ? $"Click the {TypeName(type)} to tear it open!" : "No packs left - win games against the computer or buy more in the Store.";
            if (!any) pack.GetComponent<RectTransform>().localScale = Vector3.one * 0.9f;
#if UNITY_EDITOR
            if (!any)
            {
                var dbg = UIKit.MakeButton(buttons, "Editor only: +5 packs", () => { CollectionStore.AddPacks(album.id, 5, type); Destroy(pack.gameObject); ShowPack(); }, new Color32(90, 90, 90, 255), 18);
                dbg.GetComponent<RectTransform>().Place(1680, 20, 220, 52);
            }
#endif
        }

        void Update()
        {
            if (packIdle && pack != null)
            {
                idleTime += Time.unscaledDeltaTime;
                pack.anchoredPosition = new Vector2(CenterX, -CenterY + Mathf.Sin(idleTime * 2f) * 10);
                pack.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(idleTime * 1.3f) * 1.5f);
                float cycle = (idleTime % 3.2f) / 1.1f; // sweep, then pause
                if (shine != null) shine.anchoredPosition = new Vector2(Mathf.Lerp(-200, pack.sizeDelta.x + 200, Mathf.Clamp01(cycle)), -pack.sizeDelta.y / 2);
            }
            if (backGlow != null)
            {
                float s = 1 + Mathf.Sin(Time.unscaledTime * 0.8f) * 0.04f;
                backGlow.rectTransform.localScale = new Vector3(s, s, 1);
            }
        }

        // ------------------------------------------------------------------ opening

        IEnumerator OpenSequence()
        {
            if (CollectionStore.Data.PacksOf(album.id, type) <= 0) yield break;
            busy = true;
            packIdle = false;
            hint.text = "";
            UIKit.Clear(typeBar);
            pulled = album.OpenPack(db, CollectionStore.Data, rng, type);
            finished = false;
            CollectionStore.Save();
            UpdatePacksText();
            // preload the card images while the pack animates
            foreach (var p in pulled) if (p.data != null) CardLibrary.Instance.Request(p.data, _ => { }, RevealW >= CardLibrary.HiResWidth);

            // shake
            var basePos = new Vector2(CenterX, -CenterY);
            yield return Fx.Tween(0.55f, k =>
            {
                float amp = 7 * (1 - k * 0.3f);
                pack.anchoredPosition = basePos + new Vector2(Mathf.Sin(k * 60) * amp, Mathf.Cos(k * 47) * amp * 0.5f);
                pack.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(k * 50) * 2.5f);
            });
            pack.anchoredPosition = basePos;
            pack.localRotation = Quaternion.identity;

            // tear the top strip off (move it out of the masked pack so it can fly away)
            if (shine != null) Destroy(shine.gameObject);
            var topWorld = packTop;
            topWorld.SetParent(stage, true);
            var flash = Fx.Raw(fxLayer, "Flash", Fx.Glow, new Color(1, 0.95f, 0.8f, 0));
            flash.rectTransform.PlaceCenter(CenterX, CenterY - pack.sizeDelta.y * 0.45f, 200, 200);
            var topStart = topWorld.anchoredPosition;
            StartCoroutine(Fx.Tween(0.6f, k =>
            {
                flash.color = new Color(1, 0.95f, 0.8f, Mathf.Sin(k * Mathf.PI) * 0.9f);
                flash.rectTransform.sizeDelta = Vector2.one * (200 + k * 700);
            }));
            yield return Fx.Tween(0.6f, k =>
            {
                topWorld.anchoredPosition = topStart + new Vector2(k * 260, k * 220 - k * k * 80);
                topWorld.localRotation = Quaternion.Euler(0, 0, -k * 35);
                topWorld.GetComponent<RawImage>().color = new Color(1, 1, 1, 1 - k);
            }, Fx.EaseOut);
            Destroy(topWorld.gameObject);
            Destroy(flash.gameObject);

            // the cards rise out of the pack while the pack drops away
            var stack = UIKit.Rect(stage, "Stack");
            stack.SetSiblingIndex(pack.GetSiblingIndex()); // behind the pack body
            stack.PlaceCenter(CenterX, CenterY + 120, RevealW, RevealH);
            for (int i = 0; i < 4; i++)
            {
                var back = CardView.Create(stack, null, RevealW, RevealH, true);
                back.Rect.PlaceCenter(RevealW / 2 + i * 2, RevealH / 2 - i * 2, RevealW, RevealH);
            }
            var packStart = pack.anchoredPosition;
            yield return Fx.Tween(0.9f, k =>
            {
                stack.anchoredPosition = new Vector2(CenterX, -(CenterY + 120 - 120 * Fx.EaseOut(k)));
                float drop = Mathf.Clamp01((k - 0.25f) / 0.75f);
                pack.anchoredPosition = packStart + new Vector2(0, -drop * drop * 900);
                pack.GetComponent<RectTransform>().localScale = Vector3.one * (1 - drop * 0.15f);
            });
            Destroy(pack.gameObject);
            pack = null;
            Destroy(stack.gameObject);

            index = 0;
            revealing = true;
            busy = false;
            ShowNextFaceDown();
        }

        // ------------------------------------------------------------------ reveal

        void ShowNextFaceDown()
        {
            if (index >= pulled.Count) { StartCoroutine(Finish()); return; }
            currentCard = UIKit.Rect(stage, "Reveal");
            currentCard.PlaceCenter(CenterX, CenterY, RevealW, RevealH);
            var back = CardView.Create(currentCard, null, RevealW, RevealH, true);
            back.Rect.Stretch();
            back.Events().onClick = OnStageClick;
            int left = pulled.Count - index;
            hint.text = $"Click to flip  ·  {left} card{(left == 1 ? "" : "s")} left";
            if (index == pulled.Count - 1) hint.text = "Last card… click to reveal!";
            if (buttons.childCount == 0)
            {
                var skip = UIKit.MakeButton(buttons, "Reveal all", RevealAll, UIKit.Button, 22);
                skip.GetComponent<RectTransform>().Place(1700, 20, 190, 52);
            }
        }

        void OnStageClick()
        {
            if (!revealing || busy || currentCard == null) return;
            StartCoroutine(RevealCurrent());
        }

        IEnumerator RevealCurrent()
        {
            busy = true;
            var p = pulled[index];
            var card = currentCard;
            bool last = index == pulled.Count - 1;
            if (last || p.IsHit)
            {
                // a little suspense for the rare slot
                yield return Fx.Tween(0.5f, k => card.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(k * 40) * 2 * k));
                card.localRotation = Quaternion.identity;
            }
            yield return Fx.Tween(0.14f, k => card.localScale = new Vector3(1 - k, 1 + k * 0.05f, 1));
            UIKit.Clear(card);
            BuildFace(card, p, RevealW, RevealH);
            Celebrate(p);
            yield return Fx.Tween(0.22f, k => card.localScale = new Vector3(k, 1.05f - k * 0.05f, 1), Fx.Back);
            card.localScale = Vector3.one;
            index++;
            hint.text = index < pulled.Count ? "Click to continue" : "Click to finish";
            busy = false;
            // the next click moves this card to the row and shows the next one
            revealing = false;
            yield return WaitForClick();
            revealing = true;
            yield return MoveToRow(card, index - 1);
            rarityText.text = "";
            ShowNextFaceDown();
        }

        bool clicked;
        IEnumerator WaitForClick()
        {
            clicked = false;
            var catcher = UIKit.Box(fxLayer, "Next", new Color(0, 0, 0, 0), null);
            catcher.sprite = null;
            catcher.rectTransform.Stretch();
            catcher.Events().onClick = () => clicked = true;
            while (!clicked) yield return null;
            Destroy(catcher.gameObject);
        }

        /// <summary>Skip the animations: show all the cards in the row at once.</summary>
        void RevealAll()
        {
            if (pulled == null || finished || !(revealing || busy)) return;
            StopAllCoroutines();
            UIKit.Clear(fxLayer);
            if (currentCard != null) Destroy(currentCard.gameObject);
            currentCard = null;
            UIKit.Clear(row);
            for (int i = 0; i < pulled.Count; i++)
            {
                var c = UIKit.Rect(row, "Quick");
                PlaceInRow(c, i);
                BuildFace(c, pulled[i], ThumbW, ThumbH);
            }
            index = pulled.Count;
            StartCoroutine(Finish());
        }

        IEnumerator MoveToRow(RectTransform card, int i)
        {
            var from = card.anchoredPosition;
            var to = RowPos(i);
            float s0 = 1, s1 = ThumbW / RevealW;
            yield return Fx.Tween(0.3f, k =>
            {
                card.anchoredPosition = Vector2.Lerp(from, to, k);
                card.localScale = Vector3.one * Mathf.Lerp(s0, s1, k);
            }, Fx.EaseInOut);
            card.SetParent(row, true);
        }

        Vector2 RowPos(int i)
        {
            int n = pulled != null ? Mathf.Max(1, pulled.Count) : 6;
            float gap = 24, total = n * ThumbW + (n - 1) * gap;
            float x = (1920 - total) / 2 + i * (ThumbW + gap) + ThumbW / 2;
            return new Vector2(x, -(880 + 12 + ThumbH / 2));
        }

        void PlaceInRow(RectTransform c, int i)
        {
            c.SetParent(row, false);
            var pos = RowPos(i);
            c.anchorMin = c.anchorMax = new Vector2(0, 1);
            c.pivot = new Vector2(0.5f, 0.5f);
            c.sizeDelta = new Vector2(ThumbW, ThumbH);
            c.anchoredPosition = new Vector2(pos.x, pos.y + 880);
        }

        /// <summary>Front of a pulled card: the card image (with holo shimmer), an Energy, or the code card.</summary>
        void BuildFace(RectTransform holder, PulledCard p, float w, float h)
        {
            if (p.kind == PulledCard.Kind.Code)
            {
                CodeCard(holder, p.code, p.discount, w, h);
            }
            else
            {
                var v = CardView.Create(holder, p.data, w, h);
                v.Rect.Stretch();
                if (p.holo) HoloShimmer.Add(v.Rect, 0.45f);
                var ev = v.Events();
                ev.onClick = OnStageClick;
            }
            if (p.isNew)
            {
                var badge = UIKit.Box(holder, "New", new Color32(230, 60, 60, 255), UIKit.RoundedSmall);
                float bw = Mathf.Max(40, w * 0.3f), bh = Mathf.Max(18, h * 0.07f);
                badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(1, 1);
                badge.rectTransform.pivot = new Vector2(1, 1);
                badge.rectTransform.anchoredPosition = new Vector2(4, 4);
                badge.rectTransform.sizeDelta = new Vector2(bw, bh);
                badge.raycastTarget = false;
                UIKit.Label(badge.transform, "NEW", (int)(bh * 0.7f), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();
            }
        }

        public static Color CouponColor(int percent)
        {
            if (percent >= 30) return new Color32(255, 200, 40, 255);
            if (percent >= 20) return new Color32(255, 110, 220, 255);
            if (percent >= 10) return new Color32(180, 120, 255, 255);
            if (percent >= 7) return new Color32(90, 200, 255, 255);
            if (percent >= 3) return new Color32(110, 220, 140, 255);
            return new Color32(200, 210, 220, 255);
        }

        /// <summary>The code card: an original in-game design that works as a one-use store coupon.</summary>
        public static void CodeCard(RectTransform holder, string code, int discount, float w, float h)
        {
            float s = w / 330f;
            var tier = CouponColor(discount);
            bool jackpot = discount >= 30;
            var bg = UIKit.Box(holder, "CodeCard", jackpot ? new Color32(90, 60, 10, 255) : new Color32(22, 44, 92, 255), UIKit.RoundedSmall);
            bg.rectTransform.Stretch();
            var inner = UIKit.Box(holder, "Inner", jackpot ? new Color32(150, 105, 20, 255) : new Color32(34, 72, 150, 255), UIKit.RoundedSmall);
            inner.rectTransform.Stretch(12 * s, 12 * s, 12 * s, 12 * s);
            var glow = Fx.Raw(holder, "Glow", Fx.Glow, new Color(tier.r, tier.g, tier.b, 0.45f));
            glow.rectTransform.Stretch(-20 * s, 40 * s, -20 * s, 140 * s);
            if (jackpot) HoloShimmer.Add(inner.rectTransform, 0.35f);
            var t0 = UIKit.Label(holder, jackpot ? "JACKPOT  STORE COUPON" : "STORE COUPON", (int)(20 * s), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            t0.rectTransform.Stretch(16 * s, 30 * s, 16 * s, 380 * s);
            var t1 = UIKit.Label(holder, $"{discount}%\nOFF", (int)(70 * s), tier, TextAnchor.MiddleCenter, FontStyle.Bold);
            t1.rectTransform.Stretch(16 * s, 64 * s, 16 * s, 236 * s);
            t1.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.6f);
            var box = UIKit.Box(holder, "CodeBox", new Color32(245, 245, 240, 255), UIKit.RoundedSmall);
            box.rectTransform.Stretch(26 * s, 230 * s, 26 * s, 170 * s);
            var t2 = UIKit.Label(box.transform, code, (int)(26 * s), new Color32(20, 30, 50, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
            t2.rectTransform.Stretch(4, 2, 4, 2);
            t2.resizeTextForBestFit = true;
            t2.resizeTextMinSize = 6;
            t2.resizeTextMaxSize = (int)(26 * s);
            var t3 = UIKit.Label(holder, "One-time discount on any\npack purchase in the Store", (int)(18 * s), new Color32(220, 230, 245, 255), TextAnchor.MiddleCenter);
            t3.rectTransform.Stretch(16 * s, 310 * s, 16 * s, 40 * s);
        }

        void Celebrate(PulledCard p)
        {
            string label;
            Color col;
            switch (p.kind)
            {
                case PulledCard.Kind.Code:
                    label = p.discount >= 30 ? $"JACKPOT!  {p.discount}% Store Coupon" : $"Store Coupon: {p.discount}% off";
                    col = CouponColor(p.discount);
                    break;
                case PulledCard.Kind.Energy: label = p.data.name; col = UIKit.TypeColor(p.data.ProvidedEnergy); break;
                default:
                    label = p.holo ? "Reverse Holo" : p.slotName == "Classic Collection" ? "Classic Collection · " + p.data.rarity : p.data.rarity;
                    col = Fx.RarityColor(p.data.rarity, p.holo);
                    break;
            }
            if (p.isNew) label += "   -   NEW!";
            rarityText.text = label;
            rarityText.color = col;

            bool hit = p.IsHit || (p.kind == PulledCard.Kind.Code && p.discount >= 20);
            var glow = Fx.Raw(fxLayer, "RevealGlow", Fx.Glow, new Color(col.r, col.g, col.b, 0));
            glow.rectTransform.PlaceCenter(CenterX, CenterY, 700, 700);
            glow.transform.SetAsFirstSibling();
            StartCoroutine(GlowPulse(glow, hit ? 0.95f : p.holo ? 0.55f : 0.3f, hit ? 1.6f : 0.8f));
            if (p.kind == PulledCard.Kind.Code) { if (hit) StartCoroutine(Sparks(col, p.discount >= 30 ? 70 : 32)); }
            else if (hit) StartCoroutine(Sparks(col, Album.TierOf(p.data.rarity) >= 3 && (p.data.rarity.Contains("Special") || p.data.rarity.Contains("Secret") || p.data.rarity.Contains("Hyper")) ? 60 : 32));
            else if (p.holo) StartCoroutine(Sparks(new Color32(170, 230, 255, 255), 14));
        }

        IEnumerator GlowPulse(RawImage glow, float peak, float seconds)
        {
            yield return Fx.Tween(seconds, k =>
            {
                float a = k < 0.2f ? k / 0.2f : 1 - (k - 0.2f) / 0.8f;
                var c = glow.color;
                glow.color = new Color(c.r, c.g, c.b, a * peak);
                glow.rectTransform.localScale = Vector3.one * (0.8f + k * 0.6f);
            });
            Destroy(glow.gameObject);
        }

        IEnumerator Sparks(Color col, int count)
        {
            var parts = new List<(RectTransform rt, Image img, Vector2 v, float spin)>();
            for (int i = 0; i < count; i++)
            {
                var img = UIKit.Box(fxLayer, "Spark", col, UIKit.Circle);
                float size = UnityEngine.Random.Range(6f, 16f);
                img.rectTransform.PlaceCenter(CenterX, CenterY, size, size);
                img.raycastTarget = false;
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2);
                float sp = UnityEngine.Random.Range(380f, 900f);
                parts.Add((img.rectTransform, img, new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * sp, UnityEngine.Random.Range(-1f, 1f)));
            }
            yield return Fx.Tween(1.1f, k =>
            {
                foreach (var (rt, img, v, spin) in parts)
                {
                    rt.anchoredPosition = new Vector2(CenterX, -CenterY) + v * Fx.EaseOut(k) + new Vector2(0, -k * k * 120);
                    img.color = new Color(col.r, col.g, col.b, 1 - k);
                }
            });
            foreach (var p in parts) Destroy(p.rt.gameObject);
        }

        // ------------------------------------------------------------------ summary

        bool finished;

        IEnumerator Finish()
        {
            if (finished) yield break;
            finished = true;
            revealing = false;
            busy = true;
            UIKit.Clear(buttons);
            int newCount = pulled.Count(p => p.isNew);
            var best = pulled.Where(p => p.kind == PulledCard.Kind.Card).OrderByDescending(p => Album.TierOf(p.data.rarity)).FirstOrDefault();
            rarityText.color = UIKit.Accent;
            rarityText.text = newCount > 0 ? $"{newCount} new card{(newCount == 1 ? "" : "s")} for your album!" : "No new cards this time - duplicates are kept in your collection.";
            hint.text = best != null ? $"Best pull: {best.data.name} ({best.data.rarity})" : "";

            // make the row cards hoverable / zoomable
            for (int i = 0; i < row.childCount && i < pulled.Count; i++)
            {
                var p = pulled[i];
                var item = (RectTransform)row.GetChild(i);
                if (p.data == null) continue;
                foreach (var ev in item.GetComponentsInChildren<UIEvents>()) ev.onClick = () => Zoom(p);
            }

            float y = 300;
            int left = CollectionStore.Data.PacksOf(album.id);
            int sameLeft = CollectionStore.Data.PacksOf(album.id, type);
            var nextType = sameLeft > 0 ? type : type == PackType.Booster ? PackType.Pack : PackType.Booster;
            int nextLeft = CollectionStore.Data.PacksOf(album.id, nextType);
            var again = UIKit.MakeButton(buttons, left > 0 ? $"Open another {TypeName(nextType)} ({nextLeft} left)" : "No packs left", () =>
            {
                if (CollectionStore.Data.PacksOf(album.id) <= 0) return;
                UIKit.Clear(stage);
                var click = UIKit.Box(stage, "ClickCatcher", new Color(0, 0, 0, 0), null);
                click.sprite = null;
                click.rectTransform.Stretch();
                click.Events().onClick = OnStageClick;
                busy = false;
                ShowPack();
            }, UIKit.ButtonHot, 26);
            again.interactable = left > 0;
            again.GetComponent<RectTransform>().Place(710, y, 500, 70);
            var albumBtn = UIKit.MakeButton(buttons, "Put the new cards in the album", () => app.ShowAlbum(album), UIKit.Button, 24);
            albumBtn.GetComponent<RectTransform>().Place(710, y + 90, 500, 64);
            var backBtn = UIKit.MakeButton(buttons, "Back to collection", () => app.ShowCollection(), new Color32(80, 80, 80, 255), 22);
            backBtn.GetComponent<RectTransform>().Place(710, y + 170, 500, 58);
            var toAnimate = new List<RectTransform>();
            foreach (Transform b in buttons) toAnimate.Add((RectTransform)b);
            foreach (var rt in toAnimate)
            {
                if (rt == null) continue; // the screen moved on (e.g. "Open another pack") mid-animation
                rt.localScale = Vector3.zero;
                StartCoroutine(Fx.Tween(0.3f, k => { if (rt != null) rt.localScale = Vector3.one * k; }, Fx.Back));
                yield return Fx.Wait(0.08f);
            }
            busy = false;
        }

        void Zoom(PulledCard p)
        {
            var layer = UIKit.Box(fxLayer, "Zoom", new Color(0, 0, 0, 0.7f), null);
            layer.sprite = null;
            layer.rectTransform.Stretch();
            layer.Events().onClick = () => Destroy(layer.gameObject);
            var holder = UIKit.Rect(layer.transform, "Card");
            holder.PlaceCenter(960, 540, 520, 724);
            BuildFace(holder, p, 520, 724);
            foreach (var e in holder.GetComponentsInChildren<UIEvents>()) e.onClick = () => Destroy(layer.gameObject);
        }
    }
}

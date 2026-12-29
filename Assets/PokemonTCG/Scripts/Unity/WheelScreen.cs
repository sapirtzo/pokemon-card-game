// Lucky wheel: one free spin a day for Pokecoins, packs or (rarely) a booster pack.
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public class WheelScreen : MonoBehaviour
    {
        App app;
        RectTransform root, wheel;
        Text coinsText, info;
        Button spinBtn;
        bool spinning;
        readonly System.Random rng = new System.Random();
        static Texture2D wheelTex;

        static readonly Color32[] SegColors =
        {
            new Color32(230, 90, 80, 255), new Color32(70, 140, 230, 255), new Color32(240, 180, 50, 255), new Color32(80, 190, 110, 255),
            new Color32(170, 100, 220, 255), new Color32(250, 210, 80, 255), new Color32(60, 180, 200, 255), new Color32(240, 120, 170, 255),
        };

        public static WheelScreen Create(App app, Transform parent)
        {
            var r = UIKit.Rect(parent, "Wheel").Stretch();
            var s = r.gameObject.AddComponent<WheelScreen>();
            s.app = app;
            s.root = r;
            s.Build();
            return s;
        }

        /// <summary>The wheel face: coloured slices with a rim, drawn once in code.</summary>
        static Texture2D WheelTexture()
        {
            if (wheelTex != null) return wheelTex;
            const int S = 512;
            int n = Progress.Wheel.Length;
            wheelTex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color32[S * S];
            float c = (S - 1) / 2f, r = S / 2f - 2;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = x - c, dy = y - c, d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d > r) { px[y * S + x] = new Color32(0, 0, 0, 0); continue; }
                    // angle measured clockwise from the top, so slice 0 starts at 12 o'clock
                    float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;
                    if (ang < 0) ang += 360;
                    int seg = (int)(ang / (360f / n)) % n;
                    Color32 col = SegColors[seg % SegColors.Length];
                    float edge = Mathf.Abs(ang % (360f / n));
                    if (edge < 0.8f || 360f / n - edge < 0.8f) col = new Color32(255, 255, 255, 255);   // slice borders
                    if (d > r - 14) col = new Color32(60, 40, 20, 255);                                // rim
                    else if (d < 46) col = new Color32(250, 245, 230, 255);                            // hub
                    byte a = (byte)(Mathf.Clamp01(r - d) * 255);
                    px[y * S + x] = new Color32(col.r, col.g, col.b, a);
                }
            wheelTex.SetPixels32(px);
            wheelTex.Apply();
            wheelTex.wrapMode = TextureWrapMode.Clamp;
            return wheelTex;
        }

        // ------------------------------------------------------------------ artwork version
        // The wheel art (Resources/Wheel) comes from one picture laid out on the 1920×1080 screen at 1.875× scale.
        // Only the slices turn; the rim, pointer and centre hub stay still on top. The slices are in the same
        // order as Progress.Wheel (25, 1 Pack, 50, 2 Packs, 75, BOOSTER, 100, 150), each exactly 1/8 of the wheel,
        // starting at the top and going clockwise - the same layout the spin animation has always used.
        const float ArtScale = 1.875f, ArtY = 3f;
        static Vector2 Art(float x, float y) => new Vector2(x * ArtScale, y * ArtScale + ArtY);
        static Texture2D Tex(string name) => Resources.Load<Texture2D>("Wheel/" + name);

        void Build()
        {
            var bgTex = Tex("bg");
            var faceTex = Tex("face");
            var spinTex = Tex("spin");
            if (bgTex == null || faceTex == null || spinTex == null || Progress.Wheel.Length != 8) { BuildClassic(); return; }

            var bg = Fx.Raw(root, "Background", bgTex, Color.white);
            bg.rectTransform.Place(0, 0, 1920, 1080);

            // the turning slices
            var c = Art(275.27f, 299.58f);
            float d = 206.5f * 2 * ArtScale;
            wheel = Fx.Raw(root, "WheelFace", faceTex, Color.white).rectTransform;
            wheel.PlaceCenter(c.x, c.y, d, d);
            // still parts on top
            var hub = Tex("hub");
            if (hub != null) { var h = Fx.Raw(root, "Hub", hub, Color.white); var p = Art(211, 235); h.rectTransform.Place(p.x, p.y, 128 * ArtScale, 128 * ArtScale); }
            var ptr = Tex("pointer");
            if (ptr != null) { var pt = Fx.Raw(root, "Pointer", ptr, Color.white); var p = Art(238, 36); pt.rectTransform.Place(p.x, p.y, ptr.width * ArtScale, ptr.height * ArtScale); }

            // the same title, coin counter and button as every other screen
            UIKit.Title(root, "Lucky Wheel");
            coinsText = Coins.Hud(root, 1660, 30);
            UIKit.NavButton(root, "Main menu", () => { if (!spinning) app.ShowMainMenu(); });

            // prize list: the dots are in the picture; names and chances come from the game
            float total = 0;
            foreach (var w in Progress.Wheel) total += w.weight;
            for (int i = 0; i < Progress.Wheel.Length; i++)
            {
                var w = Progress.Wheel[i];
                var row = Art(652, 182.5f + 30 * i);
                var name = UIKit.Label(root, w.reward.Short(), 28, new Color32(240, 242, 245, 255), TextAnchor.MiddleLeft, FontStyle.Bold);
                name.rectTransform.Place(row.x, row.y - 24, 470, 48);
                var pct = UIKit.Label(root, $"{100 * w.weight / total:0}%", 28, new Color32(150, 225, 215, 255), TextAnchor.MiddleRight, FontStyle.Bold);
                var right = Art(955, 0);
                pct.rectTransform.Place(right.x - 120, row.y - 24, 120, 48);
            }

            var ip = Art(785, 435);
            info = UIKit.Label(root, "", 26, new Color32(130, 220, 210, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
            info.rectTransform.PlaceCenter(ip.x, ip.y, 760, 46);

            // the SPIN! button: the picture's button, greyed out when there's no spin left today
            var bp = Art(656, 452);
            var btnImg = Fx.Raw(root, "SpinButton", spinTex, Color.white);
            btnImg.raycastTarget = true;
            btnImg.rectTransform.Place(bp.x, bp.y, spinTex.width * ArtScale, spinTex.height * ArtScale);
            spinBtn = btnImg.gameObject.AddComponent<Button>();
            spinBtn.targetGraphic = btnImg;
            var colors = spinBtn.colors;
            colors.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 1);
            spinBtn.colors = colors;
            spinBtn.onClick.AddListener(Spin);
            var label = UIKit.Label(btnImg.transform, "SPIN!", 64, new Color32(255, 214, 90, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
            label.rectTransform.Stretch(0, 0, 0, 6);
            var o = label.gameObject.AddComponent<Outline>();
            o.effectColor = new Color32(90, 20, 10, 255);
            o.effectDistance = new Vector2(3, -3);
            spinLabel = label;
            Refresh();
        }

        Text spinLabel;

        // ------------------------------------------------------------------ the original drawn-in-code version (used if the artwork is missing)
        void BuildClassic()
        {
            var bg = UIKit.Box(root, "Bg", new Color32(26, 18, 40, 255), null);
            bg.sprite = null;
            bg.rectTransform.Stretch();
            var glow = Fx.Raw(root, "Glow", Fx.Glow, new Color(0.8f, 0.5f, 1f, 0.22f));
            glow.rectTransform.PlaceCenter(700, 540, 1300, 1100);
            UIKit.Title(root, "Lucky Wheel");
            coinsText = Coins.Hud(root, 1660, 30);
            UIKit.NavButton(root, "Main menu", () => { if (!spinning) app.ShowMainMenu(); });

            const float W = 760, cx = 700, cy = 560;
            wheel = Fx.Raw(root, "WheelFace", WheelTexture(), Color.white).rectTransform;
            wheel.PlaceCenter(cx, cy, W, W);
            int n = Progress.Wheel.Length;
            for (int i = 0; i < n; i++)
            {
                // label in the middle of each slice, rotated to read outward
                float mid = (i + 0.5f) * 360f / n;
                var holder = UIKit.Rect(wheel, "Slice" + i);
                holder.anchorMin = holder.anchorMax = new Vector2(0.5f, 0.5f);
                holder.pivot = new Vector2(0.5f, 0.5f);
                holder.sizeDelta = new Vector2(10, 10);
                holder.anchoredPosition = Vector2.zero;
                holder.localRotation = Quaternion.Euler(0, 0, -mid);
                var prize = Progress.Wheel[i];
                bool coins = prize.reward.coins > 0;
                var t = UIKit.Label(holder, coins ? prize.label : prize.label.Replace(" ", "\n"), coins ? 46 : 28, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                t.rectTransform.sizeDelta = new Vector2(170, 90);
                t.rectTransform.anchoredPosition = new Vector2(0, W * 0.32f);
                var o = t.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0, 0, 0, 0.6f);
                o.effectDistance = new Vector2(2, -2);
                if (coins)
                {
                    var icon = Coins.Icon(holder, 34);
                    icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 0.5f);
                    icon.anchoredPosition = new Vector2(0, W * 0.32f - 52);
                }
            }
            // the pointer at the top
            var pointer = UIKit.Box(root, "Pointer", new Color32(250, 250, 250, 255), UIKit.RoundedSmall);
            pointer.rectTransform.PlaceCenter(cx, cy - W / 2 - 6, 30, 70);
            pointer.rectTransform.localRotation = Quaternion.Euler(0, 0, 0);
            var tip = UIKit.Box(pointer.transform, "Tip", new Color32(220, 50, 50, 255), UIKit.RoundedSmall);
            tip.rectTransform.Stretch(4, 4, 4, 20);

            // right side: prizes and the spin button
            var panel = UIKit.Box(root, "Side", UIKit.Panel, UIKit.Rounded);
            panel.rectTransform.Place(1180, 150, 680, 820);
            UIKit.Label(panel.transform, "One free spin every day", 32, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Place(0, 20, 680, 50);
            UIKit.Label(panel.transform, "Possible prizes", 22, UIKit.TextDim, TextAnchor.MiddleCenter).rectTransform.Place(0, 74, 680, 32);
            float total = 0;
            foreach (var w in Progress.Wheel) total += w.weight;
            float y = 116;
            for (int i = 0; i < n; i++)
            {
                var w = Progress.Wheel[i];
                var dot = UIKit.Box(panel.transform, "Dot", SegColors[i % SegColors.Length], UIKit.Circle);
                dot.rectTransform.Place(80, y + 6, 26, 26);
                UIKit.Label(panel.transform, w.reward.Short(), 22, UIKit.Text, TextAnchor.MiddleLeft).rectTransform.Place(120, y, 360, 38);
                UIKit.Label(panel.transform, $"{100 * w.weight / total:0}%", 22, UIKit.TextDim, TextAnchor.MiddleRight).rectTransform.Place(440, y, 160, 38);
                y += 44;
            }
            info = UIKit.Label(panel.transform, "", 22, UIKit.Text, TextAnchor.MiddleCenter);
            info.rectTransform.Place(20, 600, 640, 60);
            spinBtn = UIKit.MakeButton(panel.transform, "SPIN!", Spin, UIKit.ButtonHot, 40);
            spinBtn.GetComponent<RectTransform>().Place(140, 680, 400, 100);
            Refresh();
        }

        void Refresh()
        {
            bool can = Progress.CanSpin(CollectionStore.Data, DateTime.Now);
            spinBtn.interactable = can && !spinning;
            if (spinLabel != null) spinLabel.color = spinBtn.interactable ? new Color32(255, 214, 90, 255) : new Color32(150, 140, 120, 255);
            if (!spinning) info.text = can ? "Your free spin is ready!" : "Come back tomorrow for another free spin.";
            Coins.Refresh(coinsText);
        }

        void Spin()
        {
            if (spinning || !Progress.CanSpin(CollectionStore.Data, DateTime.Now)) return;
            int prize = Progress.Spin(CollectionStore.Data, DateTime.Now, rng);
            CollectionStore.Save();
            StartCoroutine(SpinTo(prize));
        }

        IEnumerator SpinTo(int prize)
        {
            spinning = true;
            Refresh();
            info.text = "Spinning…";
            int n = Progress.Wheel.Length;
            float slice = 360f / n;
            // land somewhere inside the prize's slice (not on a border), after several full turns
            float inSlice = (float)(0.2 + rng.NextDouble() * 0.6) * slice;
            float target = 360f * 6 + prize * slice + inSlice;   // clockwise turn so that this point ends at the top
            float start = 0;
            yield return Fx.Tween(5f, k =>
            {
                float e = 1 - Mathf.Pow(1 - k, 4);   // fast start, long slow finish
                if (wheel != null) wheel.localRotation = Quaternion.Euler(0, 0, start + e * target);
            });
            if (wheel != null) wheel.localRotation = Quaternion.Euler(0, 0, target);
            var albums = Album.All(CardLibrary.Instance.db);
            var got = Progress.Grant(CollectionStore.Data, albums, Progress.Wheel[prize].reward, rng);
            CollectionStore.Save();
            spinning = false;
            Refresh();
            info.text = "You won " + got + "!";
            RewardUI.Popup(root, Progress.Wheel[prize].reward.boosters > 0 ? "JACKPOT!" : "You won!", got);
        }
    }
}

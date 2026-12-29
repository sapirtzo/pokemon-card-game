// Rewards hub: daily login streak, daily missions, album milestones and achievements.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    /// <summary>Small shared pieces for the reward screens.</summary>
    public static class RewardUI
    {
        public static readonly Color Claim = new Color32(60, 170, 90, 255);
        public static readonly Color Done = new Color32(70, 80, 90, 255);

        /// <summary>A centred message box ("You got …") that closes on click.</summary>
        public static void Popup(Transform parent, string title, string text, Action onClose = null)
        {
            var layer = UIKit.Box(parent, "Popup", new Color(0, 0, 0, 0.65f), null);
            layer.sprite = null;
            layer.rectTransform.Stretch();
            var panel = UIKit.Box(layer.transform, "Panel", UIKit.Panel);
            panel.rectTransform.PlaceCenter(960, 540, 860, 300);
            var glow = Fx.Raw(panel.transform, "Glow", Fx.Glow, new Color(1f, 0.8f, 0.3f, 0.25f));
            glow.rectTransform.PlaceCenter(430, 150, 900, 500);
            var t = UIKit.Label(panel.transform, title, 40, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(10, 20, 840, 60);
            var b = UIKit.Label(panel.transform, text, 26, UIKit.Text, TextAnchor.MiddleCenter);
            b.rectTransform.Place(30, 86, 800, 120);
            void Close() { if (layer != null) UnityEngine.Object.Destroy(layer.gameObject); onClose?.Invoke(); }
            var ok = UIKit.MakeButton(panel.transform, "Great!", Close, UIKit.ButtonHot, 26);
            ok.GetComponent<RectTransform>().Place(330, 220, 200, 60);
            layer.Events().onClick = Close;
            panel.rectTransform.localScale = Vector3.one * 0.6f;
            var host = layer.gameObject.AddComponent<PopupAnim>();
            host.target = panel.rectTransform;
        }

        /// <summary>A small red "!" badge with a number in the top-right corner of a button.</summary>
        public static void Badge(RectTransform button, int n)
        {
            if (n <= 0) return;
            var b = UIKit.Box(button, "Badge", new Color32(220, 50, 50, 255), UIKit.Circle);
            b.rectTransform.anchorMin = b.rectTransform.anchorMax = new Vector2(1, 1);
            b.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            b.rectTransform.anchoredPosition = new Vector2(-8, -8);
            b.rectTransform.sizeDelta = new Vector2(40, 40);
            b.raycastTarget = false;
            UIKit.Label(b.transform, n > 9 ? "9+" : n.ToString(), 20, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();
        }

        // ---- artwork (Resources/UI): framed tiles in four colours, a glowing progress bar and pack icons.
        // Everything falls back to the plain look if a picture is missing.
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        static Sprite Art(string name, float border, float ppu)
        {
            if (sprites.TryGetValue(name, out var sp)) return sp;
            var tex = Resources.Load<Texture2D>("UI/" + name);
            sp = tex == null ? null : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            sprites[name] = sp;
            return sp;
        }

        /// <summary>The framed glass tile: "green" (claimed), "cyan" (ready / today), "teal" (normal) or "gold" (special).</summary>
        public static Image Framed(Transform parent, string name, string color, Color fallback)
        {
            var sp = Art("frame_" + color, 40, 100f * 40f / 22f);
            if (sp == null) return UIKit.Box(parent, name, fallback, UIKit.Rounded);
            var img = UIKit.Box(parent, name, Color.white, sp);
            return img;
        }

        /// <summary>A soft breathing glow behind something that can be claimed now.</summary>
        public static void GlowBehind(Transform parent, RectTransform target, Color color, float grow = 60)
        {
            var sp = Art("glow", 0, 100);
            if (sp == null) return;
            var rt = UIKit.Rect(parent, "Glow");
            rt.SetSiblingIndex(target.GetSiblingIndex());
            rt.anchorMin = target.anchorMin; rt.anchorMax = target.anchorMax; rt.pivot = target.pivot;
            rt.anchoredPosition = target.anchoredPosition + new Vector2(-grow / 2, grow / 2);   // targets are placed from their top-left corner
            rt.sizeDelta = target.sizeDelta + new Vector2(grow, grow);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sp;
            img.type = Image.Type.Simple;
            img.raycastTarget = false;
            img.color = color;
            img.gameObject.AddComponent<Breathe>().graphic = img;
        }

        /// <summary>A pack picture (gold = booster pack). Null if the picture is missing.</summary>
        public static Image PackIcon(Transform parent, bool booster, float cx, float cy, float h, float angle = 0)
        {
            var sp = Art(booster ? "pack_gold" : "pack_blue", 0, 100);
            if (sp == null) return null;
            var rt = UIKit.Rect(parent, "Pack").PlaceCenter(cx, cy, h * 0.71f, h);
            rt.localEulerAngles = new Vector3(0, 0, angle);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sp;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>What a reward looks like: coins, one or two packs, or a booster with coins - centred at (cx, cy).</summary>
        public static void RewardIcon(Transform parent, Reward r, float cx, float cy, float size)
        {
            if (r.packs + r.boosters == 0)
            {
                Coins.Icon(parent, size * 0.8f).PlaceCenter(cx, cy, size * 0.8f, size * 0.8f);
                return;
            }
            bool gold = r.boosters > 0;
            int n = Math.Min(2, r.packs + r.boosters);
            if (n == 2)
            {
                if (PackIcon(parent, gold, cx - size * 0.16f, cy, size, 10) == null) return;
                PackIcon(parent, gold, cx + size * 0.16f, cy, size, -10);
            }
            else if (PackIcon(parent, gold, cx - (r.coins > 0 ? size * 0.12f : 0), cy, size, r.coins > 0 ? 8 : 0) == null) return;
            if (r.coins > 0) Coins.Icon(parent, size * 0.45f).PlaceCenter(cx + size * 0.28f, cy + size * 0.2f, size * 0.45f, size * 0.45f);
        }

        /// <summary>A progress bar with text (e.g. "3 / 6").</summary>
        public static void Bar(Transform parent, float x, float y, float w, float h, float k, string text, Color fill)
        {
            var bgSprite = Art("bar_bg", 10, 100f * 10f / 7f);
            var fillSprite = Art("bar_fill", 10, 100f * 10f / 7f);
            var bg = UIKit.Box(parent, "Bar", bgSprite != null ? Color.white : new Color(1, 1, 1, 0.12f), bgSprite ?? UIKit.RoundedSmall);
            bg.rectTransform.Place(x, y, w, h);
            bg.raycastTarget = false;
            if (k > 0)
            {
                // the glowing cyan fill; other colours (claimable, album complete) tint it
                var f = UIKit.Box(bg.transform, "Fill", fillSprite == null ? fill : fill == UIKit.Button ? Color.white : Color.Lerp(fill, Color.white, 0.35f), fillSprite ?? UIKit.RoundedSmall);
                f.raycastTarget = false;
                f.rectTransform.anchorMin = Vector2.zero;
                f.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(k), 1);
                f.rectTransform.offsetMin = f.rectTransform.offsetMax = Vector2.zero;
            }
            var t = UIKit.Label(bg.transform, text, (int)(h * 0.62f), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.raycastTarget = false;
            t.rectTransform.Stretch();
            t.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
        }
    }

    /// <summary>Pops a panel in with a little bounce.</summary>
    public class PopupAnim : MonoBehaviour
    {
        public RectTransform target;
        float t;
        void Update()
        {
            if (target == null) { Destroy(this); return; }
            t += Time.unscaledDeltaTime / 0.25f;
            float k = Mathf.Clamp01(t);
            float s = 0.6f + 0.4f * Fx.Back(k);
            target.localScale = new Vector3(s, s, 1);
            if (k >= 1) Destroy(this);
        }
    }

    public class RewardsScreen : MonoBehaviour
    {
        App app;
        RectTransform root, body;
        Text coinsText;
        string tab = "daily";
        readonly System.Random rng = new System.Random();
        List<Album> albums;
        static string lastTab = "daily";

        CollectionData Col => CollectionStore.Data;

        public static RewardsScreen Create(App app, Transform parent, string tab = null)
        {
            var r = UIKit.Rect(parent, "Rewards").Stretch();
            var s = r.gameObject.AddComponent<RewardsScreen>();
            s.app = app;
            s.root = r;
            s.tab = tab ?? lastTab;
            s.albums = Album.All(CardLibrary.Instance.db);
            s.Build();
            return s;
        }

        void Build()
        {
            UIKit.Clear(root);
            lastTab = tab;
            Progress.EnsureMissions(Col, DateTime.Now);
            UIKit.Background(root, new Color32(18, 24, 40, 255));
            var glow = Fx.Raw(root, "Glow", Fx.Glow, new Color(0.4f, 0.6f, 1f, 0.18f));
            glow.rectTransform.PlaceCenter(960, 480, 1700, 1100);
            UIKit.Title(root, "Rewards");
            coinsText = Coins.Hud(root, 1660, 30);
            UIKit.NavButton(root, "Main menu", () => app.ShowMainMenu());

            var now = DateTime.Now;
            int daily = (Progress.LoginDayAvailable(Col, now) > 0 ? 1 : 0) + Col.progress.missions.Count(m => !m.claimed && m.progress >= m.target)
                        + (Progress.MissionBonusAvailable(Col, now) ? 1 : 0);
            int alb = albums.Sum(a => Progress.Milestones.Count(p => Progress.MilestoneReady(Col, a, p)));
            int ach = Progress.Achievements.Count(a => Progress.AchievementReady(Col, albums, a));
            float tx = 960 - 3 * 160 - 20;
            foreach (var (id, label, n) in new[] { ("daily", "Daily", daily), ("albums", "Album Rewards", alb), ("achievements", "Achievements", ach) })
            {
                var tid = id;
                var b = UIKit.MakeButton(root, label, () => { tab = tid; Build(); }, tab == id ? UIKit.ButtonHot : UIKit.Button, 24);
                var rt = b.GetComponent<RectTransform>();
                rt.Place(tx, 100, 320, 60);
                RewardUI.Badge(rt, n);
                tx += 340;
            }

            body = UIKit.Rect(root, "Body").Place(160, 180, 1600, 880);
            switch (tab)
            {
                case "albums": DrawAlbums(); break;
                case "achievements": DrawAchievements(); break;
                default: DrawDaily(); break;
            }
        }

        void Claimed(string what)
        {
            CollectionStore.Save();
            Coins.Refresh(coinsText);
            RewardUI.Popup(root, "Reward claimed!", what, Build);
        }

        // ------------------------------------------------------------------ daily

        void DrawDaily()
        {
            var now = DateTime.Now;
            var head = UIKit.Label(body, "Daily login - come back every day for bigger rewards (the 7-day cycle restarts if you miss a day)", 21, UIKit.TextDim, TextAnchor.MiddleLeft);
            head.rectTransform.Place(0, 0, 1600, 36);
            var claimedColor = new Color32(160, 240, 180, 255);
            int avail = Progress.LoginDayAvailable(Col, now), shown = Progress.LoginDayShown(Col, now);
            for (int i = 0; i < 7; i++)
            {
                int day = i + 1;
                bool claimedToday = avail == 0 && day <= shown;
                bool past = avail > 0 && day < avail;
                bool isToday = avail == day;
                bool done = claimedToday || past;
                // claimed = green, today = glowing cyan, day 7 = gold, the rest = teal
                string frame = done ? "green" : isToday ? "cyan" : day == 7 ? "gold" : "teal";
                var tile = RewardUI.Framed(body, "Day" + day, frame, isToday ? new Color32(200, 140, 40, 255) : done ? new Color32(50, 90, 70, 255) : UIKit.Panel);
                tile.rectTransform.Place(i * 228, 46, 214, 238);
                if (isToday) RewardUI.GlowBehind(body, tile.rectTransform, new Color(0.35f, 0.9f, 1f, 0.9f), 110);
                var dl = UIKit.Label(tile.transform, "Day " + day, 28, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                dl.rectTransform.Place(0, 12, 214, 38);
                dl.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
                var r = Progress.LoginRewards[i];
                RewardUI.RewardIcon(tile.transform, r, 107, 100, 84);
                UIKit.Label(tile.transform, r.Short(), 17, Color.white, TextAnchor.MiddleCenter).rectTransform.Place(12, 140, 190, 44);
                if (isToday)
                {
                    var b = UIKit.MakeButton(tile.transform, "Claim!", () => Claimed(Progress.ClaimLogin(Col, albums, DateTime.Now, rng)), RewardUI.Claim, 22);
                    b.GetComponent<RectTransform>().Place(27, 188, 160, 40);
                }
                else if (done)
                    UIKit.Label(tile.transform, "Claimed", 18, claimedColor, TextAnchor.MiddleCenter).rectTransform.Place(0, 190, 214, 32);
            }

            var mh = UIKit.Label(body, $"Today's missions  <size=18><color=#a0afbe>- new missions every day at midnight</color></size>", 30, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            mh.rectTransform.Place(0, 304, 1600, 44);
            mh.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
            float y = 352;
            foreach (var m in Col.progress.missions)
            {
                var mm = m;
                bool ready = !m.claimed && m.progress >= m.target;
                var row = RewardUI.Framed(body, "Mission", m.claimed ? "green" : ready ? "cyan" : "teal", new Color(1, 1, 1, 0.06f));
                row.rectTransform.Place(0, y, 1600, 96);
                if (ready) RewardUI.GlowBehind(body, row.rectTransform, new Color(0.35f, 0.9f, 1f, 0.5f), 40);
                UIKit.Label(row.transform, Progress.MissionText(m), 26, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(28, 10, 760, 42);
                UIKit.Label(row.transform, "Reward: " + Progress.MissionReward(m).Short(), 19, UIKit.Accent, TextAnchor.MiddleLeft).rectTransform.Place(28, 52, 700, 32);
                RewardUI.RewardIcon(row.transform, Progress.MissionReward(m), 800, 48, 70);
                RewardUI.Bar(row.transform, 900, 30, 360, 36, (float)m.progress / m.target, $"{m.progress} / {m.target}", m.progress >= m.target ? RewardUI.Claim : UIKit.Button);
                if (m.claimed) UIKit.Label(row.transform, "Claimed", 22, claimedColor, TextAnchor.MiddleCenter).rectTransform.Place(1300, 24, 280, 48);
                else
                {
                    var b = UIKit.MakeButton(row.transform, ready ? "Claim" : "In progress", () => { var w = Progress.ClaimMission(Col, albums, mm, rng); if (w != null) Claimed(w); },
                        ready ? RewardUI.Claim : RewardUI.Done, 22);
                    b.GetComponent<RectTransform>().Place(1300, 22, 270, 52);
                    b.interactable = ready;
                }
                y += 106;
            }
            var bonus = RewardUI.Framed(body, "Bonus", "gold", new Color32(60, 50, 20, 230));
            bonus.rectTransform.Place(0, y + 8, 1600, 84);
            bool bonusDone = Col.progress.missionsBonusDay == Progress.Day(now);
            bool bonusOk = !bonusDone && Progress.MissionBonusAvailable(Col, now);
            RewardUI.GlowBehind(body, bonus.rectTransform, new Color(1f, 0.78f, 0.25f, bonusOk ? 0.8f : 0.4f), 40);
            UIKit.Label(bonus.transform, $"Finish all 3 missions today: bonus {Progress.MissionBonus.Short()}", 24, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(28, 0, 700, 84);
            RewardUI.RewardIcon(bonus.transform, Progress.MissionBonus, 760, 42, 62);
            if (bonusDone) UIKit.Label(bonus.transform, "Claimed", 22, claimedColor, TextAnchor.MiddleCenter).rectTransform.Place(1300, 18, 280, 48);
            else
            {
                var b = UIKit.MakeButton(bonus.transform, bonusOk ? "Claim bonus" : $"{Col.progress.missions.Count(m => m.claimed)} / 3 done", () =>
                {
                    var w = Progress.ClaimMissionBonus(Col, albums, DateTime.Now, rng);
                    if (w != null) Claimed(w);
                }, bonusOk ? RewardUI.Claim : RewardUI.Done, 22);
                b.GetComponent<RectTransform>().Place(1300, 16, 270, 52);
                b.interactable = bonusOk;
            }
        }

        // ------------------------------------------------------------------ albums

        void DrawAlbums()
        {
            var head = UIKit.Label(body, "Put cards in your albums to reach 25% · 50% · 75% · 100% - each step has a prize (boosters are for that album)", 22, UIKit.TextDim, TextAnchor.MiddleLeft);
            head.rectTransform.Place(0, 0, 1600, 36);
            var sr = UIKit.MakeScroll(body, true, out var content, new Color(0, 0, 0, 0.0f));
            sr.GetComponent<RectTransform>().Place(0, 44, 1600, 830);
            sr.scrollSensitivity = 40;
            UIKit.VList(content, 8, 8);
            // albums with something to claim first, then by progress
            var order = albums.Select((a, i) => (a, i)).OrderByDescending(x => Progress.Milestones.Any(p => Progress.MilestoneReady(Col, x.a, p)) ? 1 : 0).ThenBy(x => x.i);
            foreach (var (a, i) in order)
            {
                var aa = a;
                bool anyReady = Progress.Milestones.Any(p => Progress.MilestoneReady(Col, a, p));
                var row = RewardUI.Framed(content, "Album", anyReady ? "cyan" : Progress.Percent(Col, a) >= 100 ? "gold" : "teal", new Color(1, 1, 1, 0.06f));
                row.Layout(-1, 112);
                var tex = CollectionStore.LoadArt(a.coverImage);
                if (tex != null)
                {
                    float h = 96, w = h * tex.width / tex.height;
                    Fx.Raw(row.transform, "Cover", tex, Color.white).rectTransform.Place(16 + (80 - w) / 2, 8, w, h);
                }
                float pct = Progress.Percent(Col, a);
                UIKit.Label(row.transform, $"{i + 1:00} · {a.title}", 24, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(110, 10, 440, 40);
                RewardUI.Bar(row.transform, 110, 60, 420, 28, pct / 100f, $"{Progress.Placed(Col, a)} / {a.slots.Count}  ({pct:0}%)", pct >= 100 ? UIKit.Accent : UIKit.Good);
                float x = 560;
                foreach (var p in Progress.Milestones)
                {
                    int pp = p;
                    bool claimed = Progress.MilestoneClaimed(Col, a, p), ready = Progress.MilestoneReady(Col, a, p);
                    var cell = UIKit.Box(row.transform, "M" + p, claimed ? new Color32(40, 110, 70, 200) : ready ? new Color32(30, 130, 150, 220) : new Color(1, 1, 1, 0.05f), UIKit.RoundedSmall);
                    cell.rectTransform.Place(x, 12, 244, 88);
                    UIKit.Label(cell.transform, p + "%", 22, ready || claimed ? Color.white : UIKit.TextDim, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(10, 4, 80, 30);
                    RewardUI.RewardIcon(cell.transform, Progress.MilestoneReward(a, p), 28, 62, 40);
                    UIKit.Label(cell.transform, Progress.MilestoneReward(a, p).Short(), 15, ready || claimed ? Color.white : UIKit.TextDim, TextAnchor.UpperLeft).rectTransform.Place(52, 38, 186, 44);
                    if (claimed) UIKit.Label(cell.transform, "Claimed", 16, new Color32(160, 240, 180, 255), TextAnchor.MiddleRight).rectTransform.Place(144, 4, 90, 30);
                    else if (ready)
                    {
                        var b = UIKit.MakeButton(cell.transform, "Claim", () => { var w = Progress.ClaimMilestone(Col, albums, aa, pp, rng); if (w != null) Claimed(w); }, RewardUI.Claim, 18);
                        b.GetComponent<RectTransform>().Place(144, 4, 94, 34);
                    }
                    x += 258;
                }
            }
        }

        // ------------------------------------------------------------------ achievements

        void DrawAchievements()
        {
            int done = Col.progress.achievementsClaimed.Count;
            var head = UIKit.Label(body, $"{done} / {Progress.Achievements.Length} achievements unlocked - one-time rewards for milestones across the whole game", 22, UIKit.TextDim, TextAnchor.MiddleLeft);
            head.rectTransform.Place(0, 0, 1600, 36);
            var sr = UIKit.MakeScroll(body, true, out var content, new Color(0, 0, 0, 0.0f));
            sr.GetComponent<RectTransform>().Place(0, 44, 1600, 830);
            sr.scrollSensitivity = 40;
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(780, 120);
            grid.spacing = new Vector2(12, 10);
            grid.padding = new RectOffset(8, 8, 8, 8);
            var order = Progress.Achievements.OrderByDescending(a => Progress.AchievementReady(Col, albums, a) ? 2 : Col.progress.achievementsClaimed.Contains(a.id) ? 0 : 1);
            foreach (var a in order)
            {
                var aa = a;
                bool claimed = Col.progress.achievementsClaimed.Contains(a.id), ready = Progress.AchievementReady(Col, albums, a);
                int v = Math.Min(a.target, a.value(Col, albums));
                var cell = RewardUI.Framed(content, a.id, claimed ? "green" : ready ? "cyan" : "teal", claimed ? new Color32(40, 70, 55, 255) : ready ? new Color32(80, 110, 50, 255) : new Color(1, 1, 1, 0.06f));
                var medal = UIKit.Box(cell.transform, "Medal", claimed || ready ? UIKit.Accent : new Color(1, 1, 1, 0.15f), UIKit.Circle);
                medal.rectTransform.Place(22, 24, 72, 72);
                medal.raycastTarget = false;
                UIKit.Label(medal.transform, claimed ? "OK" : ready ? "!" : "?", 36, claimed || ready ? new Color32(90, 60, 10, 255) : UIKit.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch();
                UIKit.Label(cell.transform, a.title, 24, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(110, 10, 450, 34);
                UIKit.Label(cell.transform, a.text, 17, UIKit.TextDim, TextAnchor.MiddleLeft).rectTransform.Place(110, 42, 450, 28);
                UIKit.Label(cell.transform, "Reward: " + a.reward.Short(), 16, UIKit.Accent, TextAnchor.MiddleLeft).rectTransform.Place(110, 72, 420, 28);
                if (claimed) UIKit.Label(cell.transform, "Unlocked", 20, new Color32(160, 240, 180, 255), TextAnchor.MiddleCenter).rectTransform.Place(570, 40, 180, 40);
                else if (ready)
                {
                    var b = UIKit.MakeButton(cell.transform, "Claim", () => { var w = Progress.ClaimAchievement(Col, albums, aa, rng); if (w != null) Claimed(w); }, RewardUI.Claim, 22);
                    b.GetComponent<RectTransform>().Place(580, 34, 170, 52);
                }
                else RewardUI.Bar(cell.transform, 570, 44, 180, 32, (float)v / a.target, $"{v:N0} / {a.target:N0}", UIKit.Button);
            }
        }
    }
}

// Saves the player's collection, and provides generated effect textures + small animation helpers.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public static class CollectionStore
    {
        static CollectionData data;
        public static string FilePath => Path.Combine(Application.persistentDataPath, "PTCGCollection.json");

        /// <summary>Raised whenever the progress is saved (cloud save uploads it a moment later).</summary>
        public static event Action Changed;
        public static void RaiseChanged() => Changed?.Invoke();

        /// <summary>Forget the loaded progress so it's read again from the file (after the cloud copy replaced it).</summary>
        public static void Reload() => data = null;

        public static CollectionData Data
        {
            get
            {
                if (data != null) return data;
                try
                {
                    if (File.Exists(FilePath)) data = JsonUtility.FromJson<CollectionData>(File.ReadAllText(FilePath));
                }
                catch (Exception e) { Debug.LogWarning("[PTCG] Could not read collection: " + e.Message); }
                if (data == null) data = new CollectionData();
                if (data.cards == null) data.cards = new List<OwnedCard>();
                if (data.codes == null) data.codes = new List<string>();
                if (data.coupons == null) data.coupons = new List<Coupon>();
                if (data.albumPacks == null) data.albumPacks = new List<AlbumPacks>();
                // older saves had one shared pack count: those packs become 30th Celebration packs
                if (data.packs > 0) { data.AddPacks("30th-celebration", data.packs, PackType.Booster); data.packs = 0; }
                if (data.welcomeGifts == null) data.welcomeGifts = new List<string>();
                // older saves have no reward progress yet
                if (data.progress == null) data.progress = new ProgressData();
                var pr = data.progress;
                if (pr.missions == null) pr.missions = new List<MissionState>();
                if (pr.albumRewards == null) pr.albumRewards = new List<string>();
                if (pr.achievementsClaimed == null) pr.achievementsClaimed = new List<string>();
                if (pr.stats == null) pr.stats = new List<StatEntry>();
                if (pr.stats.Count == 0 && data.packsOpened > 0) pr.SetStat("open", data.packsOpened);   // count packs opened before this update
                // a few free packs the first time a new album appears
                foreach (var gift in new[] { ("pitch-black", 3) })
                    if (!data.welcomeGifts.Contains(gift.Item1)) { data.AddPacks(gift.Item1, gift.Item2, PackType.Booster); data.welcomeGifts.Add(gift.Item1); }
                // code cards pulled before coupons existed become 1% coupons
                foreach (var code in data.codes)
                    if (!data.coupons.Exists(c => c.code == code)) data.coupons.Add(new Coupon { code = code, percent = 1 });
                return data;
            }
        }

        public static void Save() => Save(true);

        public static void Save(bool notify)
        {
            try { File.WriteAllText(FilePath, JsonUtility.ToJson(Data, true)); }
            catch (Exception e) { Debug.LogWarning("[PTCG] Could not save collection: " + e.Message); }
            if (notify) Changed?.Invoke();
        }

        public static void AddPacks(string albumId, int n, PackType type)
        {
            Data.AddPacks(albumId, n, type);
            Save();
        }

        /// <summary>Loads a picture from the "Pokemon Images" folder (album covers, pack art). Cached.</summary>
        static readonly Dictionary<string, Texture2D> fileCache = new Dictionary<string, Texture2D>();
        public static Texture2D LoadArt(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;
            if (fileCache.TryGetValue(relativePath, out var t) && t != null) return t;
            byte[] bytes;
            if (GameFiles.Mobile)
            {
                bytes = GameFiles.PackedRead(relativePath);   // Android: packed into the app
                if (bytes == null) { Debug.LogWarning("[PTCG] Missing image: " + relativePath); return null; }
            }
            else
            {
                var root = CardLibrary.Instance != null ? CardLibrary.Instance.imageRoot : Application.dataPath;
                var full = Path.Combine(root, relativePath);
                if (!File.Exists(full)) { Debug.LogWarning("[PTCG] Missing image: " + full); return null; }
                bytes = File.ReadAllBytes(full);
            }
            t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.LoadImage(bytes);
            t.wrapMode = TextureWrapMode.Clamp;
            fileCache[relativePath] = t;
            return t;
        }
    }

    /// <summary>Procedural effect textures and tiny tween helpers (coroutines).</summary>
    public static class Fx
    {
        static Texture2D glow, rainbow, streak;

        /// <summary>Soft white radial glow (tint it with RawImage.color).</summary>
        public static Texture2D Glow
        {
            get
            {
                if (glow != null) return glow;
                const int n = 128;
                glow = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(1 - d);
                        a = a * a * (3 - 2 * a);
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                    }
                glow.SetPixels32(px);
                glow.Apply();
                return glow;
            }
        }

        /// <summary>Tileable diagonal rainbow bands for holo / reverse-holo shimmer.</summary>
        public static Texture2D Rainbow
        {
            get
            {
                if (rainbow != null) return rainbow;
                const int n = 128;
                rainbow = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float t = ((x + y) % n) / (float)n;
                        var c = Color.HSVToRGB(t, 0.55f, 1f);
                        float band = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 4);
                        px[y * n + x] = new Color32((byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), (byte)(60 + band * 70));
                    }
                rainbow.SetPixels32(px);
                rainbow.Apply();
                return rainbow;
            }
        }

        /// <summary>A soft diagonal light streak used for the "shine" sweep.</summary>
        public static Texture2D Streak
        {
            get
            {
                if (streak != null) return streak;
                const int w = 64, h = 8;
                streak = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float d = Mathf.Abs((x + 0.5f) / w * 2 - 1);
                        px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(1 - d) * 160));
                    }
                streak.SetPixels32(px);
                streak.Apply();
                return streak;
            }
        }

        public static RawImage Raw(Transform parent, string name, Texture tex, Color color)
        {
            var r = UIKit.Rect(parent, name).gameObject.AddComponent<RawImage>();
            r.texture = tex;
            r.color = color;
            r.raycastTarget = false;
            return r;
        }

        public static float EaseOut(float t) => 1 - (1 - t) * (1 - t) * (1 - t);
        public static float EaseInOut(float t) => t < 0.5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2;
        public static float Back(float t) { const float c1 = 1.70158f, c3 = c1 + 1; return 1 + c3 * Mathf.Pow(t - 1, 3) + c1 * Mathf.Pow(t - 1, 2); }

        /// <summary>Runs step(0..1) over the given time, eased.</summary>
        public static IEnumerator Tween(float seconds, Action<float> step, Func<float, float> ease = null)
        {
            float t = 0;
            while (t < seconds)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / seconds);
                step(ease != null ? ease(k) : k);
                yield return null;
            }
            step(1);
        }

        public static IEnumerator Wait(float seconds)
        {
            float t = 0;
            while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
        }

        public static Color RarityColor(string rarity, bool holo)
        {
            if (holo) return new Color32(150, 220, 255, 255);
            switch (Album.TierOf(rarity))
            {
                case 0: return new Color32(200, 205, 210, 255);
                case 1: return new Color32(120, 220, 140, 255);
                case 2: return new Color32(110, 170, 255, 255);
            }
            if (rarity.Contains("Special") || rarity.Contains("Secret") || rarity.Contains("Hyper") || rarity.Contains("Futuristic"))
                return new Color32(255, 120, 230, 255);
            if (rarity.Contains("Illustration") || rarity.Contains("Pikachu")) return new Color32(255, 205, 70, 255);
            return new Color32(190, 130, 255, 255);
        }
    }

    /// <summary>Scrolls a rainbow texture across a card (reverse-holo shimmer).</summary>
    public class HoloShimmer : MonoBehaviour
    {
        RawImage img;
        public float speed = 0.25f;

        public static HoloShimmer Add(RectTransform card, float alpha = 0.55f)
        {
            var r = Fx.Raw(card, "Holo", Fx.Rainbow, new Color(1, 1, 1, alpha));
            r.rectTransform.Stretch(1, 1, 1, 1);
            var h = r.gameObject.AddComponent<HoloShimmer>();
            h.img = r;
            return h;
        }

        void Update()
        {
            if (img == null) return;
            float t = Time.unscaledTime * speed;
            img.uvRect = new Rect(t, t * 0.5f, 0.8f, 0.8f);
        }
    }
}

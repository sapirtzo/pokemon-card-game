// Loads the card database and the card images from the project's "Pokemon Images" folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PTCG
{
    [Serializable]
    class CardDatabaseFile
    {
        public List<CardData> cards = new List<CardData>();
    }

    /// <summary>
    /// Card database + card images.
    /// Images load fast because of a disk cache: the first time a card is shown, its big PNG (660×920, ~1 MB)
    /// is shrunk once to a small JPG (440×612, ~60 KB) in the cache folder. After that the card loads from
    /// the JPG, which is many times quicker to decode. Big zoomed-in views still use the original PNG.
    /// </summary>
    public class CardLibrary
    {
        public static CardLibrary Instance { get; private set; }

        public CardDatabase db;
        public string imageRoot = "";
        public int cardsWithoutImage;
        public string loadError;

        // small images (grids, board, album pages) and full-size images (zoom / big previews)
        readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();
        readonly LinkedList<string> lru = new LinkedList<string>();
        readonly Dictionary<string, List<Action<Texture2D>>> pending = new Dictionary<string, List<Action<Texture2D>>>();
        readonly LinkedList<(CardData card, bool hi)> queue = new LinkedList<(CardData, bool)>();
        const int CacheLimit = 400, HiCacheLimit = 24;
        int hiCount;

        public const int ThumbW = 440, ThumbH = 612;      // multiples of 4
        const int CacheVersion = 1;
        public static string CacheFolder => Path.Combine(Application.persistentDataPath, "PTCGImageCache", "v" + CacheVersion);
        /// <summary>A read-only copy of the cache shipped with a build (filled by the post-build step).</summary>
        public static string ShippedCacheFolder => Path.Combine(Application.streamingAssetsPath, "PTCG Card Cache");

        public static CardLibrary Load()
        {
            var lib = new CardLibrary();
            Instance = lib;
            try
            {
                var ta = Resources.Load<TextAsset>("CardDatabase");
                if (ta == null) throw new Exception("Resources/CardDatabase.json is missing.");
                var file = JsonUtility.FromJson<CardDatabaseFile>(ta.text);
                if (GameFiles.Mobile)
                {
                    // Android: card images are the prepared copies packed into the app
                    var mobileCards = new List<CardData>();
                    foreach (var c in file.cards)
                    {
                        if (string.IsNullOrEmpty(c.image) || GameFiles.PackedExists(PackedThumb(c))) mobileCards.Add(c);
                        else lib.cardsWithoutImage++;
                    }
                    lib.db = new CardDatabase(mobileCards);
                    Directory.CreateDirectory(CacheFolder);
                    Debug.Log($"[PTCG] Loaded {lib.db.all.Count} cards from the app ({lib.cardsWithoutImage} skipped without an image).");
                    return lib;
                }
                lib.imageRoot = FindImageRoot();
                // one folder listing instead of thousands of File.Exists calls
                var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var imgDir = Path.Combine(lib.imageRoot, "Pokemon Images");
                if (Directory.Exists(imgDir))
                    foreach (var f in Directory.EnumerateFiles(imgDir, "*.png", SearchOption.AllDirectories))
                        existing.Add(Path.GetFullPath(f));
                var usable = new List<CardData>();
                foreach (var c in file.cards)
                {
                    if (string.IsNullOrEmpty(c.image) || existing.Contains(Path.GetFullPath(Path.Combine(lib.imageRoot, c.image)))) usable.Add(c);
                    else lib.cardsWithoutImage++;
                }
                lib.db = new CardDatabase(usable);
                Directory.CreateDirectory(CacheFolder);
                Debug.Log($"[PTCG] Loaded {lib.db.all.Count} cards (images from {lib.imageRoot}; {lib.cardsWithoutImage} cards skipped without an image). Image cache: {CacheFolder}");
            }
            catch (Exception e)
            {
                lib.loadError = e.Message;
                Debug.LogException(e);
                lib.db = new CardDatabase(new List<CardData>());
            }
            return lib;
        }

        static string FindImageRoot()
        {
            // In the editor the images live in Assets/Pokemon Images; in a build they are copied to StreamingAssets.
            var inAssets = Application.dataPath;
            if (Directory.Exists(Path.Combine(inAssets, "Pokemon Images"))) return inAssets;
            return Application.streamingAssetsPath;
        }

        static string Key(CardData c, bool hi) => hi ? c.id + "@hi" : c.id;

        /// <summary>Views wider than this (on the 1920×1080 layout) get the full-size image.</summary>
        public const float HiResWidth = 300;

        public Texture2D GetIfLoaded(CardData c, bool hi = false)
        {
            if (c == null || string.IsNullOrEmpty(c.image)) return null;
            if (cache.TryGetValue(Key(c, hi), out var t) && t != null)
            {
                Touch(Key(c, hi));
                return t;
            }
            return null;
        }

        void Touch(string key)
        {
            lru.Remove(key);
            lru.AddFirst(key);
        }

        /// <summary>
        /// Asks for a card image; the callback runs when it is ready (possibly in a later frame).
        /// hi = full-size image (for zoom). While it loads, the small image is delivered first if it's ready.
        /// </summary>
        public void Request(CardData c, Action<Texture2D> onReady, bool hi = false)
        {
            if (c == null || string.IsNullOrEmpty(c.image)) return;
            if (GameFiles.Mobile) hi = false;   // phones use the prepared copy everywhere (it's about screen size there)
            var t = GetIfLoaded(c, hi);
            if (t != null) { onReady(t); return; }
            if (hi)
            {
                var small = GetIfLoaded(c, false);
                if (small != null) onReady(small);
            }
            var key = Key(c, hi);
            if (!pending.TryGetValue(key, out var list))
            {
                pending[key] = list = new List<Action<Texture2D>>();
                // newest requests first: whatever is on screen right now loads before older requests
                queue.AddFirst((c, hi));
            }
            list.Add(onReady);
        }

        /// <summary>
        /// Loads queued images within a time budget per frame. Cached images take about a millisecond,
        /// so a whole album page usually appears in one or two frames.
        /// </summary>
        public void Pump(float budgetMs = 8)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int slowLoads = 0;
            while (queue.Count > 0 && sw.Elapsed.TotalMilliseconds < budgetMs)
            {
                var (c, hi) = queue.First.Value;
                bool cached = !hi && IsCached(c);
                if (!cached && slowLoads >= 1) break;   // at most one slow (PNG) load per frame
                queue.RemoveFirst();
                var key = Key(c, hi);
                if (!pending.ContainsKey(key)) continue;
                if (!cached) slowLoads++;
                Texture2D tex = null;
                try { tex = hi ? LoadFull(c) : LoadThumb(c); }
                catch (Exception e) { Debug.LogWarning($"[PTCG] Could not load image for {c.name}: {e.Message}"); }
                if (tex != null) Store(key, tex, hi);
                if (pending.TryGetValue(key, out var cbs))
                {
                    pending.Remove(key);
                    if (tex != null)
                        foreach (var cb in cbs)
                            try { cb(tex); } catch (Exception e) { Debug.LogException(e); }
                }
            }
        }

        void Store(string key, Texture2D tex, bool hi)
        {
            cache[key] = tex;
            lru.AddFirst(key);
            if (hi) hiCount++;
            // evict least-recently-used images (full-size ones have their own, smaller limit)
            var node = lru.Last;
            while (node != null && (lru.Count > CacheLimit || hiCount > HiCacheLimit))
            {
                var prev = node.Previous;
                bool isHi = node.Value.EndsWith("@hi");
                if (lru.Count > CacheLimit || isHi)
                {
                    if (cache.TryGetValue(node.Value, out var ot) && ot != null) Kill(ot);
                    cache.Remove(node.Value);
                    lru.Remove(node);
                    if (isHi) hiCount--;
                }
                node = prev;
            }
        }

        // ------------------------------------------------------------------ disk cache

        string SourcePath(CardData c) => Path.Combine(imageRoot, c.image);

        static string SafeName(string id) => new string(id.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());

        string CachePath(CardData c) => Path.Combine(CacheFolder, SafeName(c.id) + ".jpg");

        /// <summary>The cached JPG to read, or null if there is none (or the original image changed since).</summary>
        string CachedFile(CardData c)
        {
            var p = CachePath(c);
            if (File.Exists(p))
            {
                var src = SourcePath(c);
                if (!File.Exists(src) || File.GetLastWriteTimeUtc(p) >= File.GetLastWriteTimeUtc(src)) return p;
            }
            var shipped = Path.Combine(ShippedCacheFolder, SafeName(c.id) + ".jpg");
            return File.Exists(shipped) ? shipped : null;
        }

        /// <summary>Where a card's prepared copy sits among the files packed into the Android app.</summary>
        static string PackedThumb(CardData c) => "PTCG Card Cache/" + SafeName(c.id) + ".jpg";

        public bool IsCached(CardData c) => c != null && !string.IsNullOrEmpty(c.image) &&
                                            (GameFiles.Mobile ? GameFiles.PackedExists(PackedThumb(c)) : CachedFile(c) != null);

        Texture2D LoadThumb(CardData c)
        {
            if (GameFiles.Mobile)
            {
                var bytes = GameFiles.PackedRead(PackedThumb(c));
                if (bytes == null) return null;
                var mt = new Texture2D(2, 2, TextureFormat.RGB24, true);
                if (mt.LoadImage(bytes, true)) return Finish(mt, c);
                Kill(mt);
                return null;
            }
            var file = CachedFile(c);
            if (file != null)
            {
                var t = new Texture2D(2, 2, TextureFormat.RGB24, true);
                if (t.LoadImage(File.ReadAllBytes(file), true)) return Finish(t, c);
                Kill(t);
            }
            // not cached yet: make the small copy from the original once, then use it
            return MakeThumb(c, true);
        }

        /// <summary>Decodes the original PNG, shrinks it, saves the JPG to the cache. Returns the small texture (or null when keep = false).</summary>
        public Texture2D MakeThumb(CardData c, bool keep)
        {
            var full = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!full.LoadImage(File.ReadAllBytes(SourcePath(c)))) return null;
                var rt = RenderTexture.GetTemporary(ThumbW, ThumbH, 0, RenderTextureFormat.ARGB32);
                var prevActive = RenderTexture.active;
                full.filterMode = FilterMode.Bilinear;
                Graphics.Blit(full, rt);
                RenderTexture.active = rt;
                var small = new Texture2D(ThumbW, ThumbH, TextureFormat.RGBA32, false);
                small.ReadPixels(new Rect(0, 0, ThumbW, ThumbH), 0, 0);
                small.Apply();
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
                // JPG has no transparency: blend the rounded corners onto the card frame's colour
                var px = small.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    var p = px[i];
                    if (p.a == 255) continue;
                    int a = p.a, ia = 255 - a;
                    px[i] = new Color32((byte)((p.r * a + 30 * ia) / 255), (byte)((p.g * a + 30 * ia) / 255), (byte)((p.b * a + 30 * ia) / 255), 255);
                }
                small.SetPixels32(px);
                small.Apply();
                var jpg = small.EncodeToJPG(90);
                Kill(small);
                Directory.CreateDirectory(CacheFolder);
                File.WriteAllBytes(CachePath(c), jpg);
                if (!keep) return null;
                var t = new Texture2D(2, 2, TextureFormat.RGB24, true);
                t.LoadImage(jpg, true);
                return Finish(t, c);
            }
            finally { Kill(full); }
        }

        Texture2D LoadFull(CardData c)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!t.LoadImage(File.ReadAllBytes(SourcePath(c)), true)) { Kill(t); return null; }
            return Finish(t, c);
        }

        /// <summary>Destroy works only while playing; the editor's "prepare images" menu runs outside play mode.</summary>
        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        static Texture2D Finish(Texture2D t, CardData c)
        {
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Trilinear;   // mipmaps keep small cards sharp instead of grainy
            t.anisoLevel = 2;
            t.name = c.name;
            return t;
        }
    }

    /// <summary>Saves and loads the player's own decks (JSON files in the persistent data folder).</summary>
    public static class DeckStore
    {
        public static string Folder => Path.Combine(Application.persistentDataPath, "PTCGDecks");

        public static List<DeckList> All()
        {
            var list = new List<DeckList>();
            if (!Directory.Exists(Folder)) return list;
            foreach (var f in Directory.GetFiles(Folder, "*.json").OrderBy(f => f))
            {
                try
                {
                    var d = JsonUtility.FromJson<DeckList>(File.ReadAllText(f));
                    if (d != null && d.cards != null) list.Add(d);
                }
                catch (Exception e) { Debug.LogWarning($"[PTCG] Could not read deck {f}: {e.Message}"); }
            }
            return list;
        }

        static string FileFor(string name)
        {
            var safe = new string(name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray()).Trim();
            if (safe == "") safe = "Deck";
            return Path.Combine(Folder, safe + ".json");
        }

        public static void Save(DeckList d)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FileFor(d.name), JsonUtility.ToJson(d, true));
            CollectionStore.RaiseChanged();
        }

        public static void Delete(string name)
        {
            var f = FileFor(name);
            if (File.Exists(f)) File.Delete(f);
            CollectionStore.RaiseChanged();
        }
    }
}

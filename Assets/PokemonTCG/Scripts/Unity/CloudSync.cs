// Cloud save: the player's progress (collection, coins, rewards, Gyms, decks …) is kept online in their account
// (Unity Gaming Services: Authentication + Cloud Save), so the same progress is on every computer and phone.
//
// Safety rules - progress is never thrown away:
//  • The first time an account is used, the progress already on this device is uploaded as-is.
//  • A device that has played since it last synced is never overwritten silently: if both sides changed,
//    the player is asked which one to keep (with a summary of each).
//  • Before anything replaces the progress on this device, a backup copy is written to PTCGBackups.
//  • Without internet (or before signing in) everything works exactly as before, saved on the device.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.CloudSave;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    [Serializable]
    public class CloudBundle
    {
        public long savedAt;             // UTC ticks
        public string device = "";
        public string collection = "";   // PTCGCollection.json as text
        public List<string> deckFiles = new List<string>();   // file names in PTCGDecks
        public List<string> decks = new List<string>();       // their contents
    }

    public class CloudSync : MonoBehaviour
    {
        const string Key = "progress";
        const string PrefSynced = "ptcg_cloud_synced";       // savedAt of the cloud copy this device last matched
        const string PrefChanged = "ptcg_local_changed";     // when this device's progress last changed
        const string PrefPlayer = "ptcg_cloud_player";       // which account those two belong to
        const string PrefUser = "ptcg_cloud_username";

        public static CloudSync Instance { get; private set; }
        public static string Status { get; private set; } = "Cloud save: off";
        public static bool SignedIn => ready && AuthenticationService.Instance.IsSignedIn;
        public static string Username => PlayerPrefs.GetString(PrefUser, "");
        public static Action Refresh;
        public static Transform UiRoot;   // the game's screen area (dialogs go here)   // the app redraws its screen after progress was replaced from the cloud

        static bool ready, busy, dirty, applying;
        static float uploadAt;

        public static void Start(GameObject host)
        {
            if (Instance != null) return;
            Instance = host.AddComponent<CloudSync>();
            CollectionStore.Changed += OnLocalChanged;
            Instance.Init();
        }

        static void OnLocalChanged()
        {
            if (applying) return;
            SetLong(PrefChanged, DateTime.UtcNow.Ticks);
            dirty = true;
            uploadAt = Time.unscaledTime + 4f;   // upload a few seconds after the last change
        }

        async void Init()
        {
            try
            {
                Status = "Cloud save: connecting…";
                await UnityServices.InitializeAsync();
                ready = true;
                if (AuthenticationService.Instance.SessionTokenExists)
                {
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();   // the cached account from last time
                    await SyncAfterSignIn();
                }
                else Status = "Cloud save: off";
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PTCG] Cloud save unavailable: " + e.Message);
                Status = ready ? "Cloud save: offline" : "Cloud save: offline";
            }
        }

        void Update()
        {
            if (dirty && SignedIn && !busy && Time.unscaledTime >= uploadAt) _ = Upload();
        }

        void OnApplicationPause(bool paused) { if (paused && dirty && SignedIn && !busy) _ = Upload(); }
        void OnApplicationQuit() { if (dirty && SignedIn && !busy) _ = Upload(); }

        // ------------------------------------------------------------------ account

        public static async Task<string> SignUp(string user, string pass)
        {
            if (!ready) return "Cloud save isn't available (no internet?).";
            try
            {
                await AuthenticationService.Instance.SignUpWithUsernamePasswordAsync(user.Trim(), pass);
                PlayerPrefs.SetString(PrefUser, user.Trim());
                await SyncAfterSignIn();
                return null;
            }
            catch (Exception e) { return Friendly(e, true); }
        }

        public static async Task<string> SignIn(string user, string pass)
        {
            if (!ready) return "Cloud save isn't available (no internet?).";
            try
            {
                await AuthenticationService.Instance.SignInWithUsernamePasswordAsync(user.Trim(), pass);
                PlayerPrefs.SetString(PrefUser, user.Trim());
                await SyncAfterSignIn();
                return null;
            }
            catch (Exception e) { return Friendly(e, false); }
        }

        public static void SignOut()
        {
            if (!ready) return;
            AuthenticationService.Instance.SignOut(true);
            PlayerPrefs.DeleteKey(PrefUser);
            Status = "Cloud save: off";
        }

        static string Friendly(Exception e, bool signUp)
        {
            var m = e.Message ?? "";
            if (m.IndexOf("provider is not available", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("PERMISSION_DENIED", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Accounts aren't switched on for this game yet (the game's maker needs to enable Username & Password in the Unity dashboard).";
            if (m.IndexOf("exist", StringComparison.OrdinalIgnoreCase) >= 0) return "That username is taken - choose another, or press Sign in.";
            if (m.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0 && signUp)
                return "The password needs 8-30 characters with a lowercase letter, an uppercase letter, a number and a symbol.";
            if (m.IndexOf("username", StringComparison.OrdinalIgnoreCase) >= 0 && signUp)
                return "The username needs 3-20 letters or numbers (. - @ _ are allowed too).";
            if (!signUp && (m.IndexOf("invalid", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("credential", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0))
                return "Wrong username or password.";
            if (m.IndexOf("network", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("connect", StringComparison.OrdinalIgnoreCase) >= 0)
                return "No connection - check the internet and try again.";
            return (signUp ? "Couldn't create the account: " : "Couldn't sign in: ") + m;
        }

        // ------------------------------------------------------------------ syncing

        static async Task SyncAfterSignIn()
        {
            busy = true;
            Status = "Cloud save: syncing…";
            try
            {
                string player = AuthenticationService.Instance.PlayerId;
                if (PlayerPrefs.GetString(PrefPlayer, "") != player)
                {
                    // a different (or first) account on this device: nothing here has been synced with it yet
                    PlayerPrefs.SetString(PrefPlayer, player);
                    SetLong(PrefSynced, 0);
                }
                var cloud = await Download();
                long synced = GetLong(PrefSynced), changed = GetLong(PrefChanged);
                bool localPlayedSinceSync = changed > synced;

                if (cloud == null) { busy = false; await Upload(); return; }               // new account: this device's progress goes up
                if (LocalIsEmpty()) { Apply(cloud); return; }                               // fresh install: take the cloud progress
                if (cloud.savedAt == synced) { busy = false; if (localPlayedSinceSync) await Upload(); else Done(); return; }
                if (!localPlayedSinceSync && synced != 0) { Apply(cloud); return; }         // only the other device played
                // both sides have progress the other doesn't know about: the player decides
                busy = false;
                Status = "Cloud save: choose which progress to keep";
                Instance.AskWhichToKeep(cloud);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PTCG] Cloud sync failed: " + e.Message);
                Status = "Cloud save: couldn't sync (will retry)";
                dirty = true; uploadAt = Time.unscaledTime + 30f;
            }
            finally { busy = false; }
        }

        static async Task<CloudBundle> Download()
        {
            var got = await CloudSaveService.Instance.Data.Player.LoadAsync(new HashSet<string> { Key });
            if (!got.TryGetValue(Key, out var item)) return null;
            var packed = item.Value.GetAs<string>();
            if (string.IsNullOrEmpty(packed)) return null;
            return JsonUtility.FromJson<CloudBundle>(Unpack(packed));
        }

        public static async Task Upload()
        {
            if (busy || !SignedIn) return;
            busy = true;
            try
            {
                dirty = false;
                CollectionStore.Save(false);
                var b = Local();
                await CloudSaveService.Instance.Data.Player.SaveAsync(new Dictionary<string, object> { { Key, Pack(JsonUtility.ToJson(b)) } });
                SetLong(PrefSynced, b.savedAt);
                Done();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PTCG] Cloud upload failed: " + e.Message);
                Status = "Cloud save: offline (saved on this device)";
                dirty = true; uploadAt = Time.unscaledTime + 30f;
            }
            finally { busy = false; }
        }

        static void Done() => Status = "Cloud save: on" + (Username != "" ? $" ({Username})" : "");

        /// <summary>Replace this device's progress with the cloud copy (after backing this device's up).</summary>
        static void Apply(CloudBundle c)
        {
            Backup("before-cloud");
            applying = true;
            try
            {
                File.WriteAllText(CollectionStore.FilePath, c.collection ?? "");
                Directory.CreateDirectory(DeckStore.Folder);
                foreach (var f in Directory.GetFiles(DeckStore.Folder, "*.json")) File.Delete(f);
                for (int i = 0; i < c.deckFiles.Count && i < c.decks.Count; i++)
                    File.WriteAllText(Path.Combine(DeckStore.Folder, Path.GetFileName(c.deckFiles[i])), c.decks[i]);
                CollectionStore.Reload();
                SetLong(PrefSynced, c.savedAt);
                SetLong(PrefChanged, c.savedAt);
                dirty = false;
            }
            finally { applying = false; busy = false; }
            Done();
            Refresh?.Invoke();
        }

        static CloudBundle Local()
        {
            var b = new CloudBundle { savedAt = DateTime.UtcNow.Ticks, device = SystemInfo.deviceModel };
            b.collection = File.Exists(CollectionStore.FilePath) ? File.ReadAllText(CollectionStore.FilePath) : JsonUtility.ToJson(CollectionStore.Data);
            if (Directory.Exists(DeckStore.Folder))
                foreach (var f in Directory.GetFiles(DeckStore.Folder, "*.json").OrderBy(f => f))
                {
                    b.deckFiles.Add(Path.GetFileName(f));
                    b.decks.Add(File.ReadAllText(f));
                }
            return b;
        }

        static bool LocalIsEmpty()
        {
            var d = CollectionStore.Data;
            return d.cards.Count == 0 && d.packsOpened == 0 && d.progress.gymCleared == 0 && DeckStore.All().Count == 0;
        }

        /// <summary>A copy of this device's progress in PTCGBackups/&lt;date&gt;-&lt;reason&gt; (never deleted by the game).</summary>
        static void Backup(string reason, CloudBundle extra = null)
        {
            try
            {
                var dir = Path.Combine(Application.persistentDataPath, "PTCGBackups", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + "-" + reason);
                Directory.CreateDirectory(dir);
                if (File.Exists(CollectionStore.FilePath)) File.Copy(CollectionStore.FilePath, Path.Combine(dir, "PTCGCollection.json"), true);
                if (Directory.Exists(DeckStore.Folder))
                {
                    var dd = Path.Combine(dir, "PTCGDecks");
                    Directory.CreateDirectory(dd);
                    foreach (var f in Directory.GetFiles(DeckStore.Folder, "*.json")) File.Copy(f, Path.Combine(dd, Path.GetFileName(f)), true);
                }
                if (extra != null) File.WriteAllText(Path.Combine(dir, "cloud-copy.json"), JsonUtility.ToJson(extra));
            }
            catch (Exception e) { Debug.LogWarning("[PTCG] Backup failed: " + e.Message); }
        }

        static string Pack(string text)
        {
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, System.IO.Compression.CompressionLevel.Optimal, true))
                {
                    var bytes = Encoding.UTF8.GetBytes(text);
                    gz.Write(bytes, 0, bytes.Length);
                }
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        static string Unpack(string packed)
        {
            using (var ms = new MemoryStream(Convert.FromBase64String(packed)))
            using (var gz = new GZipStream(ms, CompressionMode.Decompress))
            using (var r = new StreamReader(gz, Encoding.UTF8))
                return r.ReadToEnd();
        }

        static long GetLong(string k) => long.TryParse(PlayerPrefs.GetString(k, "0"), out var v) ? v : 0;
        static void SetLong(string k, long v) { PlayerPrefs.SetString(k, v.ToString()); PlayerPrefs.Save(); }

        // ------------------------------------------------------------------ screens

        /// <summary>The small "Cloud save" button (main menu, under the Pokecoins).</summary>
        public static void MenuButton(Transform parent, float x, float y)
        {
            var b = UIKit.MakeButton(parent, "", () => ShowPanel(parent), new Color32(40, 90, 120, 255), 18);
            b.GetComponent<RectTransform>().Place(x, y, 260, 50);
            var t = b.GetComponentInChildren<Text>();
            t.text = Status;
            b.gameObject.AddComponent<StatusLabel>().label = t;
        }

        class StatusLabel : MonoBehaviour
        {
            public Text label;
            void Update() { if (label != null && label.text != Status) label.text = Status; }
        }

        static RectTransform Layer(Transform parent)
        {
            var layer = UIKit.Box(parent, "CloudLayer", new Color(0, 0, 0, 0.7f), null);
            layer.sprite = null;
            layer.rectTransform.Stretch();
            layer.raycastTarget = true;
            // always on top, even when the screen behind changes
            var c = layer.gameObject.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = 100;
            layer.gameObject.AddComponent<GraphicRaycaster>();
            return layer.rectTransform;
        }

        public static void ShowPanel(Transform parent)
        {
            var layer = Layer(parent);
            var panel = UIKit.Box(layer, "Cloud", UIKit.Panel);
            panel.rectTransform.PlaceCenter(960, 540, 900, 620);
            var p = panel.transform;
            UIKit.TitleAt(p, "Cloud save", 0, 26, 900, 44, TextAnchor.MiddleCenter);
            void Close() { if (layer != null) Destroy(layer.gameObject); }

            if (!ready)
            {
                var t = UIKit.Label(p, "Cloud save isn't available right now - check the internet connection and restart the game.\n\nYour progress is still saved on this device.", 24, UIKit.Text, TextAnchor.MiddleCenter);
                t.rectTransform.Place(60, 120, 780, 300);
                UIKit.MakeButton(p, "Close", Close, UIKit.Button, 24).GetComponent<RectTransform>().Place(330, 520, 240, 64);
                return;
            }
            if (SignedIn)
            {
                var t = UIKit.Label(p, $"Signed in as <b>{(Username != "" ? Username : "your account")}</b>.\n\nYour progress is saved online automatically. Sign in with the same username and password on another computer or phone to continue there.\n\n<size=20><color=#a0afbe>{Status}</color></size>", 24, UIKit.Text, TextAnchor.MiddleCenter);
                t.rectTransform.Place(60, 100, 780, 320);
                UIKit.MakeButton(p, "Sync now", () => { _ = Upload(); Close(); }, UIKit.ButtonHot, 24).GetComponent<RectTransform>().Place(90, 470, 230, 64);
                UIKit.MakeButton(p, "Sign out", () => { SignOut(); Close(); }, new Color32(110, 70, 70, 255), 24).GetComponent<RectTransform>().Place(335, 470, 230, 64);
                UIKit.MakeButton(p, "Close", Close, UIKit.Button, 24).GetComponent<RectTransform>().Place(580, 470, 230, 64);
                return;
            }
            var info = UIKit.Label(p, "Create an account to keep your progress online and play it on your computer and your phone. Your current progress on this device is kept and uploaded.", 21, UIKit.Text, TextAnchor.MiddleCenter);
            info.rectTransform.Place(50, 84, 800, 80);
            UIKit.Label(p, "Username", 22, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(90, 180, 200, 50);
            var user = UIKit.MakeInput(p, "3-20 letters or numbers", 24);
            user.GetComponent<RectTransform>().Place(290, 180, 520, 54);
            user.text = Username;
            UIKit.Label(p, "Password", 22, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(90, 250, 200, 50);
            var pass = UIKit.MakeInput(p, "8-30 characters", 24);
            pass.GetComponent<RectTransform>().Place(290, 250, 520, 54);
            pass.contentType = InputField.ContentType.Password;
            var rules = UIKit.Label(p, "Password: 8-30 characters with a lowercase letter, an uppercase letter, a number and a symbol (like Pikachu#2026).", 17, UIKit.TextDim, TextAnchor.MiddleCenter);
            rules.rectTransform.Place(50, 312, 800, 50);
            var msg = UIKit.Label(p, "", 21, new Color32(255, 140, 140, 255), TextAnchor.MiddleCenter);
            msg.rectTransform.Place(50, 368, 800, 70);
            bool working = false;
            async void Go(bool create)
            {
                if (working) return;
                working = true;
                msg.color = UIKit.TextDim;
                msg.text = create ? "Creating your account…" : "Signing in…";
                var err = create ? await SignUp(user.text, pass.text) : await SignIn(user.text, pass.text);
                working = false;
                if (msg == null) return;
                if (err != null) { msg.color = new Color32(255, 140, 140, 255); msg.text = err; return; }
                Close();
            }
            UIKit.MakeButton(p, "Create account", () => Go(true), UIKit.ButtonHot, 24).GetComponent<RectTransform>().Place(90, 470, 240, 64);
            UIKit.MakeButton(p, "Sign in", () => Go(false), new Color32(60, 130, 80, 255), 24).GetComponent<RectTransform>().Place(345, 470, 210, 64);
            UIKit.MakeButton(p, "Close", Close, UIKit.Button, 24).GetComponent<RectTransform>().Place(570, 470, 240, 64);
        }

        static string Summary(string collectionJson, int decks, long savedAt)
        {
            CollectionData d = null;
            try { d = JsonUtility.FromJson<CollectionData>(collectionJson); } catch { }
            if (d == null) return "(no progress)";
            int cards = d.cards != null ? d.cards.Count : 0;
            int gyms = d.progress != null ? d.progress.gymCleared : 0;
            string when = savedAt > 0 ? new DateTime(savedAt, DateTimeKind.Utc).ToLocalTime().ToString("d MMM yyyy, HH:mm") : "-";
            return $"{cards} different cards · {d.coins:N0} Pokecoins\n{d.packsOpened} packs opened · {gyms} Gyms beaten · {decks} decks\nLast saved: {when}";
        }

        void AskWhichToKeep(CloudBundle cloud)
        {
            var parent = UiRoot;
            if (parent == null) return;
            var layer = Layer(parent);
            var panel = UIKit.Box(layer, "Choose", UIKit.Panel);
            panel.rectTransform.PlaceCenter(960, 540, 1100, 620);
            var p = panel.transform;
            UIKit.TitleAt(p, "Which progress do you want?", 0, 24, 1100, 40, TextAnchor.MiddleCenter);
            UIKit.Label(p, "This device and your online account both have progress. Pick the one to keep - it will be used on both.\nThe other one is kept as a backup copy on this device, so nothing is deleted.", 20, UIKit.Text, TextAnchor.MiddleCenter)
                .rectTransform.Place(40, 80, 1020, 70);
            var local = Local();
            void Column(string title, string body, float x, Action pick, string label)
            {
                var box = UIKit.Box(p, title, new Color(0, 0, 0, 0.3f), UIKit.Rounded);
                box.rectTransform.Place(x, 170, 480, 300);
                UIKit.Label(box.transform, title, 26, UIKit.Accent, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Place(0, 14, 480, 40);
                UIKit.Label(box.transform, body, 20, UIKit.Text, TextAnchor.MiddleCenter).rectTransform.Place(20, 64, 440, 140);
                var b = UIKit.MakeButton(box.transform, label, () => { if (layer != null) Destroy(layer.gameObject); pick(); }, UIKit.ButtonHot, 22);
                b.GetComponent<RectTransform>().Place(60, 214, 360, 64);
            }
            Column("This device", Summary(local.collection, local.decks.Count, GetLong(PrefChanged)), 50,
                () => { Backup("cloud-copy-replaced", cloud); _ = Upload(); }, "Keep this device's");
            Column("Online account", Summary(cloud.collection, cloud.decks.Count, cloud.savedAt), 570,
                () => Apply(cloud), "Use the online one");
        }
    }
}

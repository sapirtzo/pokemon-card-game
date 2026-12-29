// Editor menu: creates the game scene and prepares card images for standalone builds.
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PTCG.EditorTools
{
    [InitializeOnLoad]
    public static class PokemonTCGEditor
    {
        public const string ScenePath = "Assets/PokemonTCG/PokemonTCG.unity";

        static PokemonTCGEditor()
        {
            // Create the scene once, right after the scripts are first imported.
            EditorApplication.delayCall += () =>
            {
                // Only possible in the background when the open scene is saved (Unity can't add a scene next to an untitled one).
                if (!File.Exists(ScenePath) && !EditorApplication.isPlayingOrWillChangePlaymode &&
                    !string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                {
                    CreateScene(single: false);
                    Debug.Log("[PTCG] Created " + ScenePath + ". Use the menu Pokémon TCG > Play to start the game.");
                }
            };
        }

        [MenuItem("Pokémon TCG/Play", false, 0)]
        public static void Play()
        {
            if (EditorApplication.isPlaying) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(ScenePath)) CreateScene(single: true);
            else EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Pokémon TCG/Open Game Scene", false, 1)]
        public static void OpenScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(ScenePath)) CreateScene(single: true);
            else EditorSceneManager.OpenScene(ScenePath);
        }

        /// <summary>single = replace the open scene with the new one (and leave it open); otherwise create it in the background.</summary>
        static void CreateScene(bool single)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, single ? NewSceneMode.Single : NewSceneMode.Additive);
            var cam = new GameObject("Main Camera", typeof(Camera));
            cam.tag = "MainCamera";
            var c = cam.GetComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color32(18, 30, 40, 255);
            c.orthographic = true;
            SceneManager.MoveGameObjectToScene(cam, scene);
            var app = new GameObject("Pokemon TCG", typeof(App));
            SceneManager.MoveGameObjectToScene(app, scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            if (!single) EditorSceneManager.CloseScene(scene, true);

            var list = EditorBuildSettings.scenes.ToList();
            if (!list.Any(s => s.path == ScenePath))
            {
                list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = list.ToArray();
            }
            AssetDatabase.Refresh();
        }

        [MenuItem("Pokémon TCG/Copy Card Images For Build", false, 20)]
        public static void CopyImagesForBuild()
        {
            var src = Path.Combine(Application.dataPath, "Pokemon Images");
            var dst = Path.Combine(Application.streamingAssetsPath, "Pokemon Images");
            if (!Directory.Exists(src))
            {
                EditorUtility.DisplayDialog("Pokémon TCG", "Could not find " + src, "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Pokémon TCG",
                    "This copies all card images into Assets/StreamingAssets so a standalone build can load them " +
                    "(the editor doesn't need this). It doubles the disk space used by the images. Continue?", "Copy", "Cancel"))
                return;
            var files = Directory.GetFiles(src, "*.png", SearchOption.AllDirectories);
            try
            {
                for (int i = 0; i < files.Length; i++)
                {
                    var rel = files[i].Substring(src.Length + 1);
                    var to = Path.Combine(dst, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    if (!File.Exists(to)) File.Copy(files[i], to);
                    if (i % 25 == 0 && EditorUtility.DisplayCancelableProgressBar("Copying card images", rel, (float)i / files.Length)) break;
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog("Pokémon TCG", $"Copied {files.Length} images to StreamingAssets.", "OK");
        }

        /// <summary>
        /// Makes the small fast-loading copy of every card image now, so nothing has to be prepared while playing.
        /// (Otherwise each card is prepared the first time it's shown.) Can be stopped and resumed any time.
        /// </summary>
        [MenuItem("Pokémon TCG/Prepare All Card Images (faster loading)", false, 10)]
        public static void PrepareCardImages()
        {
            var lib = CardLibrary.Load();
            var todo = lib.db.all.Where(c => !string.IsNullOrEmpty(c.image) && !lib.IsCached(c)).ToList();
            if (todo.Count == 0)
            {
                EditorUtility.DisplayDialog("Pokémon TCG", $"All {lib.db.all.Count} card images are already prepared.\n\nCache folder:\n{CardLibrary.CacheFolder}", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Pokémon TCG",
                    $"{todo.Count} card images still need a small fast-loading copy (about 60 KB each).\n\n" +
                    "This takes a few minutes; you can cancel and continue later. Cards are also prepared automatically the first time they're shown.",
                    "Prepare now", "Cancel"))
                return;
            int done = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                foreach (var c in todo)
                {
                    try { lib.MakeThumb(c, false); }
                    catch (System.Exception e) { Debug.LogWarning($"[PTCG] {c.name}: {e.Message}"); }
                    done++;
                    if (done % 5 == 0)
                    {
                        double left = sw.Elapsed.TotalSeconds / done * (todo.Count - done);
                        if (EditorUtility.DisplayCancelableProgressBar("Preparing card images",
                                $"{done} / {todo.Count}  ·  about {left / 60:0.0} min left  ·  {c.setName}: {c.name}", (float)done / todo.Count))
                            break;
                    }
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            Debug.Log($"[PTCG] Prepared {done} card images in {sw.Elapsed.TotalSeconds:0}s ({CardLibrary.CacheFolder}).");
        }

        [MenuItem("Pokémon TCG/Open Card Image Cache Folder", false, 11)]
        public static void OpenCacheFolder()
        {
            Directory.CreateDirectory(CardLibrary.CacheFolder);
            EditorUtility.RevealInFinder(CardLibrary.CacheFolder);
        }

        [MenuItem("Pokémon TCG/Open Saved Decks Folder", false, 21)]
        public static void OpenDecksFolder()
        {
            var f = Path.Combine(Application.persistentDataPath, "PTCGDecks");
            Directory.CreateDirectory(f);
            EditorUtility.RevealInFinder(f);
        }
    }
}

namespace PTCG.EditorTools
{
    /// <summary>
    /// After every build, copies "Assets/Pokemon Images" next to the built game
    /// (into its StreamingAssets folder) so the cards, Energy, pack and album art load in the build too.
    /// </summary>
    public class CopyImagesAfterBuild : UnityEditor.Build.IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            var src = Path.Combine(Application.dataPath, "Pokemon Images");
            if (!Directory.Exists(src)) return;
            var output = report.summary.outputPath;
            string streaming;
            switch (report.summary.platform)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                case BuildTarget.StandaloneLinux64:
                    streaming = Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) + "_Data", "StreamingAssets");
                    break;
                case BuildTarget.StandaloneOSX:
                    streaming = Path.Combine(output, "Contents", "Resources", "Data", "StreamingAssets");
                    break;
                case BuildTarget.Android:
                    return;   // Android builds get their images packed into the app (see AndroidContent)
                default:
                    Debug.LogWarning("[PTCG] Card images are only copied automatically for desktop and Android builds. Use Pokémon TCG > Copy Card Images For Build for this platform.");
                    return;
            }
            var dst = Path.Combine(streaming, "Pokemon Images");
            var files = Directory.GetFiles(src, "*.png", SearchOption.AllDirectories);
            int copied = 0;
            try
            {
                for (int i = 0; i < files.Length; i++)
                {
                    var rel = files[i].Substring(src.Length + 1);
                    var to = Path.Combine(dst, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    if (!File.Exists(to) || new FileInfo(to).Length != new FileInfo(files[i]).Length)
                    {
                        File.Copy(files[i], to, true);
                        copied++;
                    }
                    if (i % 50 == 0) EditorUtility.DisplayProgressBar("Pokémon TCG", "Copying card images into the build… " + rel, (float)i / files.Length);
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            Debug.Log($"[PTCG] Copied {copied} card images into the build ({files.Length} total) at {dst}");

            // ship the prepared fast-loading copies too, so the build loads cards quickly from the first run
            var cache = CardLibrary.CacheFolder;
            if (Directory.Exists(cache))
            {
                var cdst = Path.Combine(streaming, "PTCG Card Cache");
                Directory.CreateDirectory(cdst);
                int n = 0;
                foreach (var f in Directory.GetFiles(cache, "*.jpg"))
                {
                    var to = Path.Combine(cdst, Path.GetFileName(f));
                    if (!File.Exists(to) || File.GetLastWriteTimeUtc(to) < File.GetLastWriteTimeUtc(f)) { File.Copy(f, to, true); n++; }
                }
                Debug.Log($"[PTCG] Copied {n} prepared card images into the build. (Use Pokémon TCG > Prepare All Card Images first to include every card.)");
            }
        }
    }

    /// <summary>The game's icon (Assets/PokemonTCG/Icon/GameIcon.png): set it from the menu, and builds use it if no icon is set.</summary>
    public class GameIcon : UnityEditor.Build.IPreprocessBuildWithReport
    {
        public const string Path = "Assets/PokemonTCG/Icon/GameIcon.png";
        public int callbackOrder => 0;

        [MenuItem("Pokémon TCG/Use Game Icon", false, 30)]
        public static void Apply() => Apply(true);

        static void Apply(bool tell)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Path);
            if (tex == null)
            {
                if (tell) EditorUtility.DisplayDialog("Pokémon TCG", "Could not find " + Path, "OK");
                return;
            }
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { tex }, IconKind.Any);
            AssetDatabase.SaveAssets();
            if (tell) EditorUtility.DisplayDialog("Pokémon TCG", "The game icon is set. Your next build will use it.", "OK");
        }

        public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            var icons = PlayerSettings.GetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, IconKind.Any);
            if (icons == null || icons.Length == 0 || icons[0] == null) Apply(false);
        }
    }

    /// <summary>
    /// Android builds: the phone-sized images (the prepared card copies plus album, pack and coin art) are put into
    /// Assets/StreamingAssets/PTCG Mobile just before the build, so they're packed into the app, and removed right after.
    /// PC builds never include them.
    /// </summary>
    public class AndroidContent : UnityEditor.Build.IPreprocessBuildWithReport, UnityEditor.Build.IPostprocessBuildWithReport
    {
        public int callbackOrder => 1;

        static string StreamingDir => Path.Combine(Application.dataPath, "StreamingAssets");
        static string MobileDir => Path.Combine(StreamingDir, GameFiles.MobileFolder);

        public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            Cleanup();   // never leave phone images in a PC build (e.g. after a failed Android build)
            if (report.summary.platform != BuildTarget.Android) return;

            var lib = CardLibrary.Load();
            if (lib.loadError != null) throw new UnityEditor.Build.BuildFailedException("Cards could not be loaded: " + lib.loadError);

            // 1 - every card needs its prepared copy (it's the only card image a phone gets)
            var todo = lib.db.all.Where(c => !string.IsNullOrEmpty(c.image) && !lib.IsCached(c)).ToList();
            try
            {
                for (int i = 0; i < todo.Count; i++)
                {
                    try { lib.MakeThumb(todo[i], false); }
                    catch (System.Exception e) { Debug.LogWarning($"[PTCG] {todo[i].name}: {e.Message}"); }
                    if (i % 5 == 0 && EditorUtility.DisplayCancelableProgressBar("Pokémon TCG - Android",
                            $"Preparing card images {i + 1} / {todo.Count}", (float)i / todo.Count))
                        throw new UnityEditor.Build.BuildFailedException("Stopped while preparing card images.");
                }

                // 2 - copy into StreamingAssets/PTCG Mobile
                var cacheDst = Path.Combine(MobileDir, "PTCG Card Cache");
                Directory.CreateDirectory(cacheDst);
                var cards = lib.db.all.Where(c => !string.IsNullOrEmpty(c.image)).ToList();
                int missing = 0;
                for (int i = 0; i < cards.Count; i++)
                {
                    var name = SafeName(cards[i].id) + ".jpg";
                    var from = Path.Combine(CardLibrary.CacheFolder, name);
                    if (!File.Exists(from)) from = Path.Combine(CardLibrary.ShippedCacheFolder, name);
                    if (File.Exists(from)) File.Copy(from, Path.Combine(cacheDst, name), true);
                    else missing++;
                    if (i % 50 == 0) EditorUtility.DisplayProgressBar("Pokémon TCG - Android", "Packing card images for the phone…", (float)i / cards.Count);
                }
                var src = Path.Combine(Application.dataPath, "Pokemon Images");
                foreach (var folder in new[] { "Collection", "Energy" })
                {
                    var dir = Path.Combine(src, folder);
                    if (!Directory.Exists(dir)) continue;
                    foreach (var f in Directory.GetFiles(dir, "*.png", SearchOption.AllDirectories))
                    {
                        var to = Path.Combine(MobileDir, "Pokemon Images", f.Substring(src.Length + 1));
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        File.Copy(f, to, true);
                    }
                }
                if (missing > 0) Debug.LogWarning($"[PTCG] {missing} cards have no prepared image and won't appear on Android.");
                Debug.Log($"[PTCG] Packed {cards.Count - missing} card images and the album/pack art for Android.");
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.Refresh();
        }

        public void OnPostprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            if (report.summary.platform == BuildTarget.Android) Cleanup();
        }

        static string SafeName(string id) => new string(id.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());

        /// <summary>Removes the temporary phone images (and StreamingAssets itself if that leaves it empty).</summary>
        static void Cleanup()
        {
            bool changed = false;
            if (Directory.Exists(MobileDir)) { Directory.Delete(MobileDir, true); changed = true; }
            if (File.Exists(MobileDir + ".meta")) { File.Delete(MobileDir + ".meta"); changed = true; }
            if (Directory.Exists(StreamingDir) && !Directory.EnumerateFileSystemEntries(StreamingDir).Any())
            {
                Directory.Delete(StreamingDir);
                if (File.Exists(StreamingDir + ".meta")) File.Delete(StreamingDir + ".meta");
                changed = true;
            }
            if (changed) AssetDatabase.Refresh();
        }

        /// <summary>One click for the Android settings this game needs: landscape, 64-bit ARM, IL2CPP, a package name, an .apk file.</summary>
        [MenuItem("Pokémon TCG/Set Up Android Settings", false, 40)]
        public static void SetUpAndroid()
        {
            var android = UnityEditor.Build.NamedBuildTarget.Android;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            AndroidSigning.Apply();
            EditorUserBuildSettings.buildAppBundle = false;   // a single .apk you can send to a phone
            AssetDatabase.SaveAssets();
            EditorUtility.DisplayDialog("Pokémon TCG",
                "Android settings are set:\n\n• Landscape only\n• 64-bit ARM (IL2CPP)\n• Package name: " + PlayerSettings.GetApplicationIdentifier(android) +
                "\n• Signed with your permanent key (Keystore folder - keep a backup!)\n• Builds an .apk file\n\nNow switch to Android in File > Build Profiles and press Build.", "OK");
        }
    }

    /// <summary>
    /// The Android app's permanent identity: its package name and its signing key (Keystore/pokemonjat.keystore in the
    /// project folder). Android only installs an update over an existing app if both are the same as before, so they
    /// must never change - otherwise the phone treats it as a different app and the player's progress there starts over.
    /// Unity doesn't remember keystore passwords between sessions, so they are set again every time the editor loads.
    /// </summary>
    [InitializeOnLoad]
    public static class AndroidSigning
    {
        public const string PackageName = "com.jat.pokemonjat";
        const string KeystoreFile = "Keystore/pokemonjat.keystore";
        const string KeyAlias = "pokemonjat";
        const string PasswordFile = "Keystore/password.txt";

        static AndroidSigning() { EditorApplication.delayCall += Apply; }

        public static void Apply()
        {
            var android = UnityEditor.Build.NamedBuildTarget.Android;
            if (PlayerSettings.GetApplicationIdentifier(android) != PackageName)
                PlayerSettings.SetApplicationIdentifier(android, PackageName);
            PlayerSettings.Android.forceInternetPermission = true;   // cloud save needs the internet
            if (!File.Exists(KeystoreFile) || !File.Exists(PasswordFile))
            {
                Debug.LogWarning("[PTCG] The Android signing key is missing (Keystore folder). Restore it from your backup before building for Android.");
                return;
            }
            var pass = File.ReadAllText(PasswordFile).Trim();
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = Path.GetFullPath(KeystoreFile);
            PlayerSettings.Android.keystorePass = pass;
            PlayerSettings.Android.keyaliasName = KeyAlias;
            PlayerSettings.Android.keyaliasPass = pass;
        }
    }

    /// <summary>The wheel and intro pictures are imported without compression or resizing, so they stay sharp.</summary>
    public class ArtImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            var path = assetPath.Replace('\\', '/');
            if (!path.Contains("/Resources/Wheel/") && !path.Contains("/Resources/Intro/") && !path.Contains("/Resources/Modes/") && !path.Contains("/Resources/UI/") && !path.Contains("/Resources/Menu/") && !path.Contains("/Resources/Gym/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.alphaIsTransparency = true;
            ti.maxTextureSize = 2048;
        }
    }
}

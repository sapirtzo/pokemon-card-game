// Reading the game's packed files on Android. There, everything in StreamingAssets lives inside the app file
// (the .apk, a zip), so normal file access can't see it. This reads those files straight out of the app.
// On PC nothing here is used: the game reads its image folders as before.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace PTCG
{
    public static class GameFiles
    {
        /// <summary>True on an Android phone/tablet (not in the editor, even with the Android platform selected).</summary>
        public static bool Mobile => Application.platform == RuntimePlatform.Android;

        /// <summary>The folder (inside StreamingAssets) the Android build step fills with the phone-sized images.</summary>
        public const string MobileFolder = "PTCG Mobile";

        static ZipArchive apk;
        static Dictionary<string, ZipArchiveEntry> entries;

        static void Open()
        {
            if (entries != null) return;
            entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            try
            {
                // Application.dataPath is the path of the installed .apk on Android
                apk = new ZipArchive(File.OpenRead(Application.dataPath), ZipArchiveMode.Read);
                const string prefix = "assets/" + MobileFolder + "/";
                foreach (var e in apk.Entries)
                    if (e.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        entries[e.FullName.Substring(prefix.Length)] = e;
                Debug.Log($"[PTCG] {entries.Count} packed files found in the app.");
            }
            catch (Exception ex)
            {
                Debug.LogError("[PTCG] Could not read the packed game files: " + ex.Message);
            }
        }

        static string Key(string relativePath) => relativePath.Replace('\\', '/').TrimStart('/');

        /// <summary>Does the packed file exist? relativePath like "Pokemon Images/Collection/x.png" or "PTCG Card Cache/x.jpg".</summary>
        public static bool PackedExists(string relativePath)
        {
            Open();
            return entries.ContainsKey(Key(relativePath));
        }

        /// <summary>The packed file's bytes, or null if it isn't there.</summary>
        public static byte[] PackedRead(string relativePath)
        {
            Open();
            if (!entries.TryGetValue(Key(relativePath), out var e)) return null;
            try
            {
                using (var s = e.Open())
                {
                    var buf = new byte[e.Length];
                    int read = 0;
                    while (read < buf.Length)
                    {
                        int n = s.Read(buf, read, buf.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    return buf;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PTCG] Could not read {relativePath}: {ex.Message}");
                return null;
            }
        }

    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RealmBound.Core.Persistence;
using UnityEngine;

namespace RealmBound.Game.App
{
    /// <summary>
    /// Realm copies that outlive the game on Android. Everything in the app's own folder goes when it's uninstalled, so the game keeps copies in
    /// Downloads/RealmBound by itself (Android 10+), and the player can put one anywhere (Drive too) or bring one back with the phone's file picker.
    /// </summary>
    public static class PhoneFiles
    {
        const float Every = 600f;   // seconds between the copies the game keeps by itself
        static readonly Dictionary<string, float> _last = new Dictionary<string, float>();
        static string _autoPath;

        /// <summary>What happened last, in words for the saves screen.</summary>
        public static string Status = "";
        public static bool OnPhone => Application.platform == RuntimePlatform.Android;
        static string Picked => Path.Combine(Application.persistentDataPath, "picked.tmp");

        static AndroidJavaClass _java; static AndroidJavaObject _activity; static bool? _downloads;
        static AndroidJavaClass Java => _java ??= new AndroidJavaClass("com.realmbound.files.RealmFiles");
        static AndroidJavaObject Activity
        {
            get { if (_activity == null) using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer")) _activity = up.GetStatic<AndroidJavaObject>("currentActivity"); return _activity; }
        }

        /// <summary>Whether this phone lets the game write to Downloads (Android 10+). Older ones use the file picker.</summary>
        public static bool HasDownloads
        {
            get
            {
                if (!OnPhone) return false;
                if (_downloads == null) try { _downloads = Java.CallStatic<bool>("canSaveToDownloads"); } catch (Exception e) { Debug.LogWarning("Phone files: " + e.Message); _downloads = false; }
                return _downloads.Value;
            }
        }

        /// <summary>After a save: put a copy in Downloads if the last one is ten minutes old (and at the first save after starting).</summary>
        public static void KeepCopy(string path)
        {
            if (!HasDownloads || !GameSettings.DownloadsCopy) return;
            if (_last.TryGetValue(path, out var t) && Time.realtimeSinceStartup - t < Every) return;
            _last[path] = Time.realtimeSinceStartup; _autoPath = path;
            Send("save", path, SaveSystem.CopyName(path, DateTime.Now, true), "auto");
        }

        /// <summary>Names of the copies this install has in Downloads/RealmBound, newest first. (Copies from before a reinstall belong to the phone's Files app.)</summary>
        public static List<string> Copies()
        {
            if (!HasDownloads) return new List<string>();
            try { return Java.CallStatic<string>("list", Activity).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).OrderByDescending(When, StringComparer.Ordinal).ToList(); }
            catch (Exception e) { Debug.LogWarning("Phone files: " + e.Message); return new List<string>(); }
        }
        static string When(string name) { int i = name.IndexOf("_20", StringComparison.Ordinal); return i < 0 ? name : name.Substring(i); }

        public static void DeleteCopy(string name)
        {
            try { Java.CallStatic("drop", Activity, name); Status = $"Deleted {name} from Downloads."; }
            catch (Exception e) { Status = "The phone couldn't do that: " + e.Message; }
        }

        public static void SaveToDownloads(string path) { Status = "Saving a copy to Downloads..."; Send("save", path, SaveSystem.CopyName(path, DateTime.Now, false), "saved"); }
        public static void SaveSomewhere(string path) { Status = "Choose where to keep the copy."; Send("pickToSave", path, SaveSystem.CopyName(path, DateTime.Now, false)); }
        public static void BringBack() { Status = "Choose a realm file (its name ends in .rbworld)."; Send("pickToOpen", Picked); }

        static void Send(string method, params string[] args)
        {
            try
            {
                var all = new List<object> { Activity }; all.AddRange(args);
                all.Add(GameApp.I.gameObject.name); all.Add(nameof(GameApp.OnPhoneFile));
                Java.CallStatic(method, all.ToArray());
            }
            catch (Exception e) { Status = "The phone couldn't do that: " + e.Message; Debug.LogWarning("Phone files: " + e.Message); }
        }

        /// <summary>Handles "kind|text" from the phone; true when the saves screen should show it.</summary>
        public static bool Answer(string message)
        {
            int cut = message.IndexOf('|'); string kind = cut < 0 ? message : message.Substring(0, cut), text = cut < 0 ? "" : message.Substring(cut + 1);
            switch (kind)
            {
                case "auto":
                    PlayerPrefs.SetString("rb.lastphonecopy", DateTime.Now.ToString("g"));
                    try { Java.CallStatic("drop", Activity, string.Join("\n", SaveSystem.CopiesToDrop(_autoPath, Copies()))); }
                    catch (Exception e) { Debug.LogWarning("Phone files: " + e.Message); }
                    return false;
                case "auto-failed": Debug.LogWarning("Copy to Downloads failed: " + text); return false;
                case "saved": Status = $"Saved to your phone: Downloads/RealmBound/{text}"; return true;
                case "picked-save": Status = "Saved a copy as " + text + "."; return true;
                case "pick-cancelled": Status = ""; return true;
                case "picked-open":
                    try
                    {
                        var p = SaveSystem.Import(Picked, GameApp.SavesDir, text);
                        Status = $"Brought back {Path.GetFileNameWithoutExtension(p).Replace('_', ' ')}.";
                        if (GameApp.I.Sim == null && !GameApp.I.Busy) GameApp.I.LoadRealm(p); else Status += " Load it below.";
                    }
                    catch (SaveSystem.NewerVersionException e) { Status = "Nothing was changed: " + e.Message; }
                    catch (Exception) { Status = "That isn't a RealmBound realm, or the file is damaged. Nothing was changed."; }
                    try { File.Delete(Picked); } catch (IOException) { }
                    return true;
                default: Status = "That didn't work: " + text; return true;
            }
        }

        public static string LastCopy => PlayerPrefs.GetString("rb.lastphonecopy", "");
    }
}

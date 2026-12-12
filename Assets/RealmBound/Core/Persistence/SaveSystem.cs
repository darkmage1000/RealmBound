using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;

namespace RealmBound.Core.Persistence
{
    public class SaveEnvelope
    {
        public string Format = "RealmBound.World";
        public int Version;
        public string Platform;
        /// <summary>Which build of the game wrote this (null before build 54).</summary>
        public string Build;
        public DateTime SavedUtc;
        public string WorldName = "";
        public int Population;
        public string HumanName;
        public long Tick;
        public string Checksum;
        public string Json;
    }

    public class SaveInfo
    {
        public string Path;
        public string WorldName;
        public string HumanName;
        public int Population;
        public DateTime SavedUtc;
        public int Version;
        public bool Valid;
        public string Error;
    }

    /// <summary>
    /// One gzip file per world: versioned JSON envelope + SHA-256 checksum. Identical on Windows and Android,
    /// so a save exported on PC imports on a phone (and back) with every adventurer intact.
    /// Writes are atomic (temp file + replace) and rotate backups.
    /// </summary>
    public static class SaveSystem
    {
        public const string Extension = ".rbworld";
        public const int BackupsKept = 5;
        public const int UpdateCopiesKept = 3;
        const string UpdateMark = "_before_update_";

        /// <summary>This build of the game, set at startup. When a realm was last saved by another build, the file is copied aside before this
        /// build ever writes to it (the rotating backups only reach back about ten minutes).</summary>
        public static string AppBuild;

        static readonly Dictionary<int, Action<JObject>> Migrations = new Dictionary<int, Action<JObject>>
        {
            // v1 → v2: 0.2.0 rescaled the xp curve to RuneScape totals (99 = 13,034,431); scale stored xp so every level is kept.
            { 1, o =>
                {
                    if (!(o["Adventurers"] is JArray advs)) return;
                    foreach (var a in advs)
                        if (a["Skills"]?["Xp"] is JObject xp)
                            foreach (var p in xp.Properties().ToList())
                                p.Value = XpTable.FromLegacy((long)p.Value);
                }
            },
            // v2 → v3: a starter-dagger bug had made every AI adventurer a melee fighter; restore the intended 70/15/15 melee/ranged/magic mix
            { 2, o =>
                {
                    if (!(o["Adventurers"] is JArray advs)) return;
                    foreach (var a in advs)
                    {
                        if ((bool?)a["IsHuman"] == true) continue;
                        uint h = (uint)((int?)a["Id"] ?? 0) * 2654435761u;
                        double roll = (h % 10000) / 10000.0;
                        a["PreferredStyle"] = roll < 0.70 ? "Melee" : roll < 0.85 ? "Ranged" : "Magic";
                    }
                }
            },
        };

        /// <summary>"Name" for one character, "Name +2" when the realm holds others too (the one played last comes first).</summary>
        static string HumanLabel(WorldState state)
        {
            var humans = state.Adventurers.Where(a => a.IsHuman).ToList();
            if (humans.Count == 0) return null;
            var main = humans.FirstOrDefault(a => a.Id == state.HumanId) ?? humans[0];
            return humans.Count > 1 ? $"{main.Name} +{humans.Count - 1}" : main.Name;
        }

        public static byte[] Serialize(WorldState state, string platform, string worldName)
        {
            state.LastSavedUtc = DateTime.UtcNow;
            state.Platform = platform;
            var json = JsonConvert.SerializeObject(state, ContentDb.JsonSettings());
            var env = new SaveEnvelope
            {
                Version = SaveFormat.CurrentVersion, Platform = platform, Build = AppBuild, SavedUtc = state.LastSavedUtc, WorldName = worldName,
                Population = state.Adventurers.Count, Tick = state.Tick,
                HumanName = HumanLabel(state), Checksum = Sha(json), Json = json
            };
            var envJson = JsonConvert.SerializeObject(env);
            using (var ms = new MemoryStream())
            {
                using (var gz = new GZipStream(ms, CompressionLevel.Optimal, true))
                {
                    var bytes = Encoding.UTF8.GetBytes(envJson);
                    gz.Write(bytes, 0, bytes.Length);
                }
                return ms.ToArray();
            }
        }

        public static SaveEnvelope ReadEnvelope(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var gz = new GZipStream(ms, CompressionMode.Decompress))
            using (var sr = new StreamReader(gz, Encoding.UTF8))
                return JsonConvert.DeserializeObject<SaveEnvelope>(sr.ReadToEnd());
        }

        /// <summary>The realm was saved by a later version of the game: nothing is wrong with the file, the game needs updating.</summary>
        public class NewerVersionException : IOException { public NewerVersionException(string m) : base(m) { } }

        public static WorldState Deserialize(byte[] data) => Deserialize(data, out _);

        static WorldState Deserialize(byte[] data, out SaveEnvelope env)
        {
            env = ReadEnvelope(data);
            if (env == null || env.Format != "RealmBound.World") throw new InvalidDataException("Not a RealmBound world file.");
            if (Sha(env.Json) != env.Checksum) throw new InvalidDataException("World file is corrupted (checksum mismatch).");
            if (env.Version > SaveFormat.CurrentVersion) throw new NewerVersionException("this realm was saved by a newer version of the game. Update the game to open it.");
            string json = env.Json;
            if (env.Version < SaveFormat.CurrentVersion)
            {
                var o = JObject.Parse(json);
                for (int v = env.Version; v < SaveFormat.CurrentVersion; v++)
                    if (Migrations.TryGetValue(v, out var m)) m(o);
                o["Version"] = SaveFormat.CurrentVersion;
                json = o.ToString(Formatting.None);
            }
            return JsonConvert.DeserializeObject<WorldState>(json, ContentDb.JsonSettings());
        }

        static string Sha(string s)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "");
        }

        public static void Write(string path, WorldState state, string platform, string worldName)
        {
            var bytes = Serialize(state, platform, worldName);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            // verify what we wrote before replacing anything
            Deserialize(File.ReadAllBytes(tmp));
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            RotateBackups(path);
            SwapIn(tmp, path);
        }

        /// <summary>Puts the new file in place of the old one in a single step, so the realm never goes missing if the game is killed mid-save.</summary>
        static void SwapIn(string tmp, string path)
        {
            try { File.Replace(tmp, path, null); }
            catch (Exception) when (File.Exists(tmp))   // a disk that can't swap: the two-step way (RecoverInterrupted covers the gap)
            {
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
        }

        /// <summary>Realms whose main file went missing because the game was killed in the middle of a save come back from the new file or the newest good backup.</summary>
        public static List<string> RecoverInterrupted(string savesDir)
        {
            var back = new List<string>();
            if (!Directory.Exists(savesDir)) return back;
            var names = Directory.GetFiles(savesDir).Select(f => { int i = f.LastIndexOf(Extension + ".", StringComparison.Ordinal); return i < 0 ? null : f.Substring(0, i + Extension.Length); })
                .Where(f => f != null).Distinct().ToList();
            foreach (var path in names)
            {
                if (File.Exists(path)) continue;
                foreach (var from in new[] { path + ".tmp" }.Concat(Enumerable.Range(1, BackupsKept).Select(i => $"{path}.bak{i}")))
                {
                    if (!File.Exists(from)) continue;
                    try { if (!Inspect(from).Valid) continue; File.Copy(from, path); back.Add(path); break; } catch { }
                }
            }
            return back;
        }

        /// <summary>Deletes a realm for good, with its rotating backups (or it would be taken for an interrupted save and come back).
        /// The main file goes last, so stopping halfway leaves a whole realm. Copies in the Backups folder or elsewhere stay.</summary>
        public static void DeleteRealm(string path)
        {
            foreach (var f in new[] { path + ".tmp" }.Concat(Enumerable.Range(1, BackupsKept).Select(i => $"{path}.bak{i}")).Append(path))
                if (File.Exists(f)) File.Delete(f);
        }

        public static string BackupsDir(string savesDir) => Path.Combine(savesDir, "Backups");

        /// <summary>Keeps the realm exactly as the previous build left it (the newest few per realm).</summary>
        static void KeepBeforeUpdate(string path, SaveEnvelope env)
        {
            if (AppBuild == null || env.Build == AppBuild) return;
            try
            {
                var dir = BackupsDir(Path.GetDirectoryName(path)); Directory.CreateDirectory(dir);
                var mark = Path.GetFileNameWithoutExtension(path) + UpdateMark;
                var dst = Path.Combine(dir, mark + env.SavedUtc.ToString("yyyyMMdd_HHmmss") + Extension);
                if (!File.Exists(dst)) File.Copy(path, dst);
                foreach (var old in Directory.GetFiles(dir, mark + "*" + Extension).OrderByDescending(f => f, StringComparer.Ordinal).Skip(UpdateCopiesKept)) File.Delete(old);
            }
            catch (IOException) { }   // no room for a copy: the realm still opens
            catch (UnauthorizedAccessException) { }
        }

        static void RotateBackups(string path)
        {
            for (int i = BackupsKept - 1; i >= 1; i--)
            {
                var src = $"{path}.bak{i}"; var dst = $"{path}.bak{i + 1}";
                if (File.Exists(dst)) File.Delete(dst);
                if (File.Exists(src)) File.Move(src, dst);
            }
            File.Copy(path, path + ".bak1", true);
        }

        /// <summary>Loads a world; if the main file is damaged, falls back to the newest valid backup.</summary>
        public static WorldState Load(string path, out string recoveredFrom)
        {
            recoveredFrom = null;
            try { var st = Deserialize(File.ReadAllBytes(path), out var env); KeepBeforeUpdate(path, env); return st; }
            catch (NewerVersionException) { throw; }   // an older copy would open, then overwrite the newer realm
            catch (Exception)
            {
                for (int i = 1; i <= BackupsKept; i++)
                {
                    var b = $"{path}.bak{i}";
                    if (!File.Exists(b)) continue;
                    try { var st = Deserialize(File.ReadAllBytes(b)); recoveredFrom = b; return st; } catch { }
                }
                throw;
            }
        }

        public static SaveInfo Inspect(string path)
        {
            var info = new SaveInfo { Path = path };
            try
            {
                var env = ReadEnvelope(File.ReadAllBytes(path));
                info.WorldName = env.WorldName; info.HumanName = env.HumanName; info.Population = env.Population;
                info.SavedUtc = env.SavedUtc; info.Version = env.Version;
                info.Valid = env.Checksum == Sha(env.Json);
                if (!info.Valid) info.Error = "checksum mismatch";
            }
            catch (Exception e) { info.Valid = false; info.Error = e.Message; }
            return info;
        }

        public static string ManualBackup(string path)
        {
            var dst = Path.Combine(Path.GetDirectoryName(path), "Backups", Path.GetFileNameWithoutExtension(path) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + Extension);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(path, dst, true);
            return dst;
        }

        // ---------------- copies outside the game's own folder (the phone's Downloads) ----------------
        const string AutoMark = "_auto_", SavedMark = "_saved_", Stamp = "yyyy-MM-dd_HHmmss";
        public const int AutoCopyDays = 3;

        /// <summary>The name for a copy of a realm: one the game keeps by itself, or one the player asked for (never tidied away).</summary>
        public static string CopyName(string path, DateTime now, bool auto) => Path.GetFileNameWithoutExtension(path) + (auto ? AutoMark : SavedMark) + now.ToString(Stamp, System.Globalization.CultureInfo.InvariantCulture) + Extension;

        /// <summary>Which of the game's own copies of a realm are no longer needed: it keeps the last one of each of the newest three days.</summary>
        public static List<string> CopiesToDrop(string path, IEnumerable<string> names)
        {
            var mark = Path.GetFileNameWithoutExtension(path) + AutoMark; int dayEnd = mark.Length + 10;
            var mine = names.Where(n => n.StartsWith(mark, StringComparison.Ordinal) && n.Length > dayEnd).OrderByDescending(n => n, StringComparer.Ordinal).ToList();
            var keep = new HashSet<string>(mine.GroupBy(n => n.Substring(0, dayEnd)).Take(AutoCopyDays).Select(g => g.First()));
            return mine.Where(n => !keep.Contains(n)).ToList();
        }

        /// <summary>The realm a copy was made from: "Thornvale_auto_2026-12-12_115400 (1).rbworld" → "Thornvale".</summary>
        public static string RealmNameOf(string file)
        {
            var name = Path.GetFileNameWithoutExtension(file);
            foreach (var mark in new[] { AutoMark, SavedMark, UpdateMark }) { int i = name.LastIndexOf(mark, StringComparison.Ordinal); if (i > 0) name = name.Substring(0, i); }
            name = new string(name.Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '_').ToArray()).Trim().Replace(' ', '_');
            return name.Length == 0 ? "Realm" : name;
        }

        /// <summary>Import validates the file fully before copying it into the saves folder, always as a separate realm.</summary>
        public static string Import(string source, string savesDir, string called = null)
        {
            var st = Deserialize(File.ReadAllBytes(source));
            var name = RealmNameOf(called ?? source);
            var dst = Path.Combine(savesDir, name + Extension);
            int n = 1;
            while (File.Exists(dst)) dst = Path.Combine(savesDir, $"{name}_{n++}{Extension}");
            Directory.CreateDirectory(savesDir);
            File.Copy(source, dst);
            return dst;
        }
    }
}

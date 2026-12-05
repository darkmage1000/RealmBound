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
                Version = SaveFormat.CurrentVersion, Platform = platform, SavedUtc = state.LastSavedUtc, WorldName = worldName,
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

        public static WorldState Deserialize(byte[] data)
        {
            var env = ReadEnvelope(data);
            if (env == null || env.Format != "RealmBound.World") throw new InvalidDataException("Not a RealmBound world file.");
            if (Sha(env.Json) != env.Checksum) throw new InvalidDataException("World file is corrupted (checksum mismatch).");
            if (env.Version > SaveFormat.CurrentVersion) throw new InvalidDataException($"World was saved by a newer version (v{env.Version}).");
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
            if (File.Exists(path)) RotateBackups(path);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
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
            try { return Deserialize(File.ReadAllBytes(path)); }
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

        /// <summary>Import validates the file fully before copying it into the saves folder.</summary>
        public static string Import(string source, string savesDir)
        {
            var st = Deserialize(File.ReadAllBytes(source));
            var name = Path.GetFileNameWithoutExtension(source);
            var dst = Path.Combine(savesDir, name + Extension);
            int n = 1;
            while (File.Exists(dst)) dst = Path.Combine(savesDir, $"{name}_{n++}{Extension}");
            Directory.CreateDirectory(savesDir);
            File.Copy(source, dst);
            return dst;
        }
    }
}

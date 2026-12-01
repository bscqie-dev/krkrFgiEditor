using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace krkrFgiEditor
{
    internal sealed class Profile
    {
        public int Version { get; set; }
        public string Id { get; set; }
        public string Name { get; set; }
        public List<CoordinateSpec> Coordinates { get; set; }
        [ScriptIgnore] public string ImportFile { get; set; }
        [ScriptIgnore] public string SessionFolder { get; set; }
        public override string ToString() => Name + (SessionFolder == null ? "" : "（临时）");
    }

    internal sealed class CoordinateSpec
    {
        public string Path { get; set; }
        public int CodePage { get; set; }
        public List<Asset> Images { get; set; }
        public List<Combination> Combinations { get; set; }

        public CoordinateDocument Open(string root)
        {
            var sources = Images.ToDictionary(a => a.LayerId, a => Paths.Resolve(root, a.Path));
            var doc = CoordinateDocument.Load(Paths.Resolve(root, Path), CodePage, sources);
            try
            {
                var layers = doc.Layers.ToDictionary(l => l.layerId);
                Check.That(layers.Count == sources.Count && layers.Count > 0, "图片清单与坐标不一致：" + Path);
                Check.Names(Combinations.Select(c => c.Name));
                foreach (var combo in Combinations)
                {
                    Check.That(combo.Groups != null && combo.Groups.Count > 0, "组合缺少组：" + combo.Name);
                    foreach (var group in combo.Groups)
                    {
                        Check.That(!string.IsNullOrWhiteSpace(group.Name) && group.Layers != null &&
                            group.Layers.Any(r => r != null && !r.Blank) && group.Selected >= 0 &&
                            group.Selected < group.Layers.Count, "组或选择索引无效：" + group.Name);
                        foreach (var r in group.Layers)
                            Check.That(r != null && (r.Blank || (layers.TryGetValue(r.LayerId, out var layer) &&
                                layer.sourceGroup == r.GroupId)), "无效图层引用：" + Path + " / " + group.Name);
                    }
                }
                return doc;
            }
            catch { doc.Dispose(); throw; }
        }
    }

    internal sealed class Asset
    {
        public int LayerId { get; set; } = int.MinValue;
        public string Path { get; set; }
    }

    internal sealed class Combination
    {
        public string Name { get; set; }
        public List<ChoiceGroup> Groups { get; set; }
    }

    internal sealed class ChoiceGroup
    {
        public string Name { get; set; }
        public List<LayerRef> Layers { get; set; }
        public int Selected { get; set; } = -1;
    }

    internal sealed class LayerRef
    {
        public bool Blank { get; set; }
        public int GroupId { get; set; } = int.MinValue;
        public int LayerId { get; set; } = int.MinValue;
    }

    internal static class Check
    {
        public static void That(bool condition, string error)
        {
            if (!condition) throw new InvalidDataException(error);
        }

        public static void Names(IEnumerable<string> names)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in names)
                That(!string.IsNullOrWhiteSpace(name) && seen.Add(name), "名称为空或重名，请改名：" + name);
        }
    }

    internal static class Paths
    {
        public static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;
        public static string Inside(string root, string relative)
        {
            Check.That(!string.IsNullOrWhiteSpace(relative) && !Path.IsPathRooted(relative) &&
                !relative.Contains(":"), "无效的相对路径：" + relative);
            string full = Path.GetFullPath(Path.Combine(root, relative));
            Check.That(full.StartsWith(Prefix(root), StringComparison.OrdinalIgnoreCase), "路径超出目录：" + relative);
            return full;
        }

        private static string Prefix(string root) => Path.GetFullPath(root).TrimEnd('\\', '/') + "\\";
        public static string Store(string root, string path)
        {
            string full = Path.GetFullPath(path);
            string prefix = Prefix(root);
            return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full.Substring(prefix.Length) : full;
        }

        public static string Resolve(string root, string path)
        {
            if (!Path.IsPathRooted(path)) return Inside(root, path);
            Check.That(path.StartsWith(@"\\") || (path.Length > 2 && path[1] == ':' &&
                (path[2] == '\\' || path[2] == '/')), "需要完整的绝对路径：" + path);
            return Path.GetFullPath(path);
        }
    }

    internal static class ProfileFormat
    {
        private static JavaScriptSerializer Serializer => new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public static T Read<T>(string file)
        {
            try { return Serializer.Deserialize<T>(File.ReadAllText(file)); }
            catch (Exception ex) { throw new InvalidDataException("读取清单失败：" + file, ex); }
        }
        public static string Json<T>(T item) => Serializer.Serialize(item);
        public static T Parse<T>(string json) => Serializer.Deserialize<T>(json);
        public static T Copy<T>(T item) => Serializer.Deserialize<T>(Serializer.Serialize(item));
        public static void Write<T>(string file, T item) => File.WriteAllText(file, Serializer.Serialize(item), new UTF8Encoding(false));

        public static void Validate(Profile profile, string root)
        {
            Check.That(profile != null && profile.Version == 1, "不支持的配置格式或版本");
            Check.That(Guid.TryParseExact(profile.Id, "N", out _) && !string.IsNullOrWhiteSpace(profile.Name), "无效的配置标识或名称");
            Check.That(profile.Coordinates != null && profile.Coordinates.Count > 0, "配置没有坐标文件");
            var paths = new HashSet<string>(Paths.Same);
            foreach (var c in profile.Coordinates)
            {
                Check.That(c != null && c.Images != null && c.Combinations != null && c.Combinations.Count > 0,
                    "坐标条目不完整");
                Check.That(paths.Add(Paths.Resolve(root, c.Path)), "重复的坐标文件：" + c.Path);
                string ext = Path.GetExtension(c.Path).ToLowerInvariant();
                Check.That(ext == ".json" || (ext == ".txt" && new[] { 932, 65001, 1200 }.Contains(c.CodePage)),
                    "无效的坐标格式或编码：" + c.Path);
                try { using (c.Open(root)) { } }
                catch (Exception ex) { throw new InvalidDataException(c.Path + Environment.NewLine + ex.Message, ex); }
            }
        }
    }

    internal sealed class Library : IDisposable
    {
        public readonly string Root;
        private readonly List<Profile> Temporary = new List<Profile>();
        public event Action<string> ProfileDeleted;
        private readonly List<string> sessionCaches = new List<string>();
        private string Folder => Path.Combine(Root, "configs");
        public Library(string root) { Root = Path.GetFullPath(root); }

        public List<Profile> All()
        {
            var profiles = Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.json")
                .OrderBy(f => f, Paths.Same).Select(ProfileFormat.Read<Profile>).ToList() : new List<Profile>();
            profiles.AddRange(Temporary);
            return profiles;
        }

        public void Commit(Profile profile, string expected = null)
        {
            ProfileFormat.Validate(profile, Root);
            Directory.CreateDirectory(Folder);
            var target = Path.Combine(Folder, profile.Id + ".json");
            using (File.Open(Path.Combine(Folder, "catalog.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            {
                Check.That(!All().Any(p => Paths.Same.Equals(p.Name, profile.Name) && (expected == null || p.Id != profile.Id)),
                    "配置已重名，请改名：" + profile.Name);
                string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    ProfileFormat.Write(temp, profile);
                    if (expected != null)
                    {
                        Check.That(ProfileFormat.Json(ProfileFormat.Read<Profile>(target)) == expected, "配置已更改，请重新打开后追加。");
                        File.Replace(temp, target, null);
                    }
                    else File.Move(temp, target);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }

        public void RegisterTemporary(Profile profile)
        {
            Temporary.Add(profile);
            sessionCaches.Add(profile.SessionFolder);
        }

        public void Delete(Profile profile)
        {
            if (!Temporary.Remove(profile))
            {
                Check.That(profile.SessionFolder == null && Guid.TryParseExact(profile.Id, "N", out _), "配置标识无效。");
                string file = Path.Combine(Folder, profile.Id + ".json");
                using (File.Open(Path.Combine(Folder, "catalog.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
                {
                    Check.That(ProfileFormat.Json(ProfileFormat.Read<Profile>(file)) == ProfileFormat.Json(profile),
                        "配置已更改，请重新打开后确认删除。");
                    File.Delete(file);
                }
            }
            ProfileDeleted?.Invoke(profile.Id);
        }

        public void Dispose()
        {
            foreach (var folder in sessionCaches)
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            sessionCaches.Clear();
            Temporary.Clear();
        }
    }
}

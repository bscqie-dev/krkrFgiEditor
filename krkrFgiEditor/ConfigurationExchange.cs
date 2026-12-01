using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace krkrFgiEditor
{
    internal sealed class PackageManifest
    {
        public Profile Profile { get; set; }
        public string Folder { get; set; }
        public Dictionary<string, string> Hashes { get; set; }
    }

    internal static class ConfigurationExchange
    {
        private static IEnumerable<string> Files(Profile p) =>
            p.Coordinates.SelectMany(c => new[] { c.Path }.Concat(c.Images.Select(a => a.Path)));

        private static void Translate(Profile p, Func<string, string> convert)
        {
            foreach (var c in p.Coordinates)
            {
                c.Path = convert(c.Path);
                foreach (var a in c.Images) a.Path = convert(a.Path);
            }
        }

        private static string Digest(string file)
        {
            using (var hash = SHA256.Create())
            using (var input = File.OpenRead(file))
                return BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "");
        }

        private static string SafeLeaf(string name)
        {
            Check.That(!string.IsNullOrWhiteSpace(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                name.TrimEnd('.', ' ') == name && !System.Text.RegularExpressions.Regex.IsMatch(name,
                @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase),
                "无效的文件夹或文件名：" + name);
            return name;
        }

        private static string Cache()
        {
            string path = Path.Combine(Path.GetTempPath(), "krkrFgi-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        public static bool HasExternal(Profile p, string root) =>
            Files(p).Any(f => Path.IsPathRooted(Paths.Store(root, Paths.Resolve(root, f))));

        public static void Export(Profile original, string root, string file, bool package)
        {
            Check.That(package || original.SessionFolder == null, "临时配置请使用文件方式导出。");
            ProfileFormat.Validate(original, root);
            var p = ProfileFormat.Copy(original);
            Translate(p, f => Paths.Resolve(root, f));
            string target = Path.GetFullPath(file);
            Check.That(!Files(p).Contains(target, Paths.Same) && !Paths.Same.Equals(target, original.ImportFile),
                "请选择新的导出文件，避免覆盖源文件。");
            string stage = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                if (package) WritePackage(p, stage);
                else
                {
                    Translate(p, f => Paths.Store(root, f));
                    ProfileFormat.Write(stage, p);
                }
                if (File.Exists(target)) File.Replace(stage, target, null);
                else File.Move(stage, target);
            }
            finally { if (File.Exists(stage)) File.Delete(stage); }
        }

        private static void WritePackage(Profile p, string file)
        {
            string[] files = Files(p).Distinct(Paths.Same).ToArray();
            var dirs = files.Select(Path.GetDirectoryName).Distinct(Paths.Same).ToList();
            string folder = dirs.Count == 1 ? new DirectoryInfo(dirs[0]).Name : p.Name;
            // A display name may contain characters that cannot be used for a Windows directory.
            try { SafeLeaf(folder); }
            catch (InvalidDataException) { folder = p.Id; }
            var manifest = new PackageManifest { Profile = p, Folder = SafeLeaf(folder), Hashes = new Dictionary<string, string>() };
            var names = new Dictionary<string, string>(Paths.Same);
            using (var archive = ZipFile.Open(file, ZipArchiveMode.Create))
            {
                foreach (string source in files)
                {
                    string sub = dirs.Count == 1 ? "" : "set-" + (dirs.FindIndex(d => Paths.Same.Equals(d, Path.GetDirectoryName(source))) + 1) + "/";
                    string name = sub + Path.GetFileName(source);
                    names.Add(source, name);
                    using (var input = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var hash = SHA256.Create())
                    {
                        manifest.Hashes.Add(name, BitConverter.ToString(hash.ComputeHash(input)).Replace("-", ""));
                        input.Position = 0;
                        using (var output = archive.CreateEntry("resources/" + manifest.Folder + "/" + name).Open()) input.CopyTo(output);
                    }
                }
                Translate(p, f => names[f]);
                using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open()))
                    writer.Write(ProfileFormat.Json(manifest));
            }
        }

        public static Profile ImportPath(string file, Library library, Func<string, string> uniqueName)
        {
            var p = ProfileFormat.Read<Profile>(file);
            ProfileFormat.Validate(p, library.Root);
            Translate(p, f => Paths.Store(library.Root, Paths.Resolve(library.Root, f)));
            p.Name = uniqueName(p.Name);
            if (p.Name == null) return null;
            p.Id = Guid.NewGuid().ToString("N");
            p.ImportFile = Path.GetFullPath(file);
            library.Commit(p);
            return p;
        }

        public static Profile ImportPackage(string file, Library library, Func<bool?> keep,
            Func<string, string> uniqueName, Func<string, string> chooseFolder)
        {
            string stage = Cache();
            string destination = null;
            bool created = false;
            try
            {
                PackageManifest m;
                using (var archive = ZipFile.OpenRead(file))
                {
                    var entry = archive.GetEntry("manifest.json");
                    Check.That(entry != null && entry.Length <= 32 * 1024 * 1024, "配置包清单缺失或过大");
                    using (var reader = new StreamReader(entry.Open()))
                        m = ProfileFormat.Parse<PackageManifest>(reader.ReadToEnd());
                    Check.That(m != null && m.Profile != null && m.Hashes != null, "配置包清单不完整");
                    SafeLeaf(m.Folder);
                    var needed = new HashSet<string>(Files(m.Profile), Paths.Same);
                    Check.That(needed.SetEquals(m.Hashes.Keys) && archive.Entries.Count == needed.Count + 1,
                        "配置包资源与清单不一致");
                    foreach (string name in needed)
                    {
                        foreach (string part in name.Split('/')) SafeLeaf(part);
                        string path = Paths.Inside(stage, name);
                        var asset = archive.GetEntry("resources/" + m.Folder + "/" + name);
                        Check.That(asset != null, "缺少资源：" + name);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        asset.ExtractToFile(path);
                        Check.That(Paths.Same.Equals(Digest(path), m.Hashes[name]), "文件校验失败：" + name);
                    }
                }
                var p = m.Profile;
                ProfileFormat.Validate(p, stage);
                bool? persist = keep();
                if (persist == null) return null;
                p.Name = uniqueName(p.Name);
                if (p.Name == null) return null;
                p.Id = Guid.NewGuid().ToString("N");
                p.ImportFile = Path.GetFullPath(file);
                if (!persist.Value)
                {
                    Translate(p, f => Paths.Inside(stage, f));
                    p.SessionFolder = stage;
                    library.RegisterTemporary(p);
                    stage = null;
                    return p;
                }
                string folder = chooseFolder(m.Folder);
                if (folder == null) return null;
                destination = Paths.Inside(Path.Combine(library.Root, "Charactor"), SafeLeaf(folder));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                // Stage on the destination volume so the final directory rename is atomic across drives.
                string local = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                Directory.CreateDirectory(local);
                try
                {
                    foreach (string name in m.Hashes.Keys)
                    {
                        string to = Paths.Inside(local, name);
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        File.Copy(Paths.Inside(stage, name), to);
                    }
                    Directory.Move(local, destination);
                    created = true;
                }
                finally { if (Directory.Exists(local)) Directory.Delete(local, true); }
                Translate(p, f => Paths.Store(library.Root, Paths.Inside(destination, f)));
                library.Commit(p);
                created = false;
                return p;
            }
            finally
            {
                if (created) Directory.Delete(destination, true);
                if (stage != null && Directory.Exists(stage)) Directory.Delete(stage, true);
            }
        }
    }
}

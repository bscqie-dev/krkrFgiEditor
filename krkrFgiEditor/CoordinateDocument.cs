using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace krkrFgiEditor
{
    internal sealed class CoordinateDocument : IDisposable
    {
        public string FileName;
        public string Character;
        public int CodePage;
        public readonly List<GroupLayer> Groups = new List<GroupLayer>();
        public readonly List<string> Missing = new List<string>();

        public IEnumerable<Layer> Layers => Groups.SelectMany(g => g.layers);

        public static CoordinateDocument Load(string path, int codePage, IDictionary<int, string> sources = null)
        {
            var doc = new CoordinateDocument { FileName = Path.GetFullPath(path), CodePage = codePage };
            bool json = string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);
            doc.Character = Path.GetFileNameWithoutExtension(path);
            doc.Group(-1).name = "(none)";
            try
            {
                if (json)
                {
                    doc.Character = Path.GetFileNameWithoutExtension(doc.Character);
                    foreach (var item in ReadRecords(path, sources == null))
                    {
                        string type = Convert.ToString(item["layer_type"]);
                        int id = Convert.ToInt32(item["layer_id"]);
                        if (type == "2") doc.Group(id).name = Convert.ToString(item["name"]);
                        if (type == "0")
                            doc.Add(Convert.ToString(item["name"]), id,
                                item.ContainsKey("group_layer_id") && item["group_layer_id"] != null ? Convert.ToInt32(item["group_layer_id"]) : -1,
                                Convert.ToInt32(item["left"]), Convert.ToInt32(item["top"]),
                                Convert.ToByte(item["opacity"]), sources, Convert.ToString(item["layer_id"]));
                    }
                }
                else
                {
                    foreach (string line in File.ReadLines(path, Encoding.GetEncoding(codePage)))
                    {
                        string[] a = line.Split('\t');
                        if (a[0] == "2") doc.Group(int.Parse(a[9])).name = a[1];
                        if (a[0] == "0")
                            doc.Add(a[1], int.Parse(a[9]), string.IsNullOrEmpty(a[10]) ? -1 : int.Parse(a[10]),
                                int.Parse(a[2]), int.Parse(a[3]), byte.Parse(a[7]), sources, a[9]);
                    }
                }
                return doc;
            }
            catch (Exception ex)
            {
                doc.Dispose();
                throw new InvalidDataException(path + Environment.NewLine + ex.Message, ex);
            }
        }

        private static IEnumerable<Dictionary<string, object>> ReadRecords(string path, bool allowLegacy)
        {
            string json = File.ReadAllText(path);
            var parser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            try { return Records(parser.DeserializeObject(json)); }
            catch (ArgumentException) when (allowLegacy)
            {
                // Original coordinate dumps can contain loose object records outside a JSON array.
                var matches = Regex.Matches(json,
                    "{(?:\\s*\"(?:(?:\\\\.)|[^\\\\\"])*\"\\s*:\\s*(?:\"(?:(?:\\\\.)|[^\\\\\"])*\"|-?\\d+)\\s*,?\\s*)*}");
                return matches.Cast<Match>().Select(m => parser.Deserialize<Dictionary<string, object>>(m.Value))
                    .Where(record => record.ContainsKey("layer_type"));
            }
        }

        private static IEnumerable<Dictionary<string, object>> Records(object value)
        {
            var map = value as Dictionary<string, object>;
            if (map != null && map.ContainsKey("layer_type")) yield return map;
            IEnumerable children = map != null ? (IEnumerable)map.Values : value as object[];
            if (children == null) yield break;
            foreach (object child in children)
                foreach (var row in Records(child)) yield return row;
        }

        private GroupLayer Group(int id)
        {
            var group = Groups.Find(g => g.groupLayerId == id);
            if (group == null)
            {
                group = new GroupLayer { groupLayerId = id, name = id.ToString(), layers = new List<Layer>() };
                Groups.Add(group);
            }
            return group;
        }

        private void Add(string name, int id, int group, int x, int y, byte alpha, IDictionary<int, string> sources, string fileId)
        {
            string stem = Character + "_" + fileId;
            string path;
            if (sources == null)
                path = Directory.GetFiles(Path.GetDirectoryName(FileName), stem + ".*").FirstOrDefault();
            else if (!sources.TryGetValue(id, out path))
                throw new InvalidDataException("清单缺少图层 " + id);
            if (path == null)
            {
                Missing.Add(Path.Combine(Path.GetDirectoryName(FileName), stem + ".*"));
                return;
            }
            if (!string.Equals(Path.GetFileNameWithoutExtension(path), stem, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("图层文件名与坐标不符：" + path);
            Group(group).layers.Add(new Layer { name = name, layerId = id, sourceGroup = group, sourcePath = path,
                left = x, top = y, opacity = alpha, Image = ReadImage(path) });
        }

        public static Image ReadImage(string path)
        {
            try
            {
                using (var stream = File.OpenRead(path))
                using (var image = Image.FromStream(stream, true, true))
                    return new Bitmap(image);
            }
            catch (Exception ex) { throw new InvalidDataException(path + Environment.NewLine + ex.Message, ex); }
        }

        public void Dispose()
        {
            foreach (var layer in Layers) layer.Image = null;
        }
    }
}

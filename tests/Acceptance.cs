using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using krkrFgiEditor;

internal static class Acceptance
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static object Invoke(object owner, string name, params object[] args) =>
        owner.GetType().GetMethod(name, Private).Invoke(owner, args);
    static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
    static void Assert(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }
    static void Reject(Action action, string name)
    {
        try { action(); }
        catch (InvalidDataException) { Console.WriteLine("PASS " + name); return; }
        catch (IOException) { Console.WriteLine("PASS " + name); return; }
        throw new Exception("应该拒绝：" + name);
    }

    static void Pixels(Image actual, Image expected, string name)
    {
        using (var a = new Bitmap(actual))
        using (var b = new Bitmap(expected))
        {
            if (a.Size != b.Size) throw new Exception(name + " 尺寸不同");
            for (int x = 0; x < a.Width; ++x)
                for (int y = 0; y < a.Height; ++y)
                    if (a.GetPixel(x, y) != b.GetPixel(x, y)) throw new Exception(name + " 像素不同");
        }
        Assert(true, name);
    }

    static void Solid(string path, Color color, int size = 8)
    {
        using (var bitmap = new Bitmap(size, size))
        using (var g = Graphics.FromImage(bitmap))
        { g.Clear(color); bitmap.Save(path, ImageFormat.Png); }
    }
    static string Fixture(string dir, bool json)
    {
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, json ? "人物.pbd.json" : "人物.txt");
        for (int id = 1; id <= 3; ++id)
            Solid(Path.Combine(dir, "人物_" + id + ".png"), new[] { Color.Red, Color.FromArgb(160, 0, 127, 255), Color.Green }[id - 1]);
        if (json) Solid(Path.Combine(dir, "人物_1.png"), Color.Purple);
        if (json)
            File.WriteAllText(path, ProfileFormat.Json(Enumerable.Range(1, 3).Select(id => new { layer_type = 0,
                name = "图层" + id, layer_id = id, left = id - 1, top = 2, opacity = id == 2 ? 128 : 255 }).ToArray()));
        else
            File.WriteAllLines(path, Enumerable.Range(1, 3).Select(id => string.Join("\t", new[] { "0", "图层" + id,
                (id - 1).ToString(), "2", "8", "8", "0", id == 2 ? "128" : "255", "0", id.ToString(), "" })), Encoding.Unicode);
        return path;
    }

    static CoordinateSpec Spec(string root, string path)
    {
        int code = path.EndsWith(".txt") ? 1200 : 0;
        using (var doc = CoordinateDocument.Load(path, code))
        {
            var layers = doc.Layers.ToArray();
            Func<int, LayerRef> pick = i => new LayerRef { GroupId = -1, LayerId = layers[i].layerId };
            return new CoordinateSpec { Path = Paths.Store(root, path), CodePage = code,
                Images = layers.Select(l => new Asset { Path = Paths.Store(root, l.sourcePath), LayerId = l.layerId }).ToList(),
                Combinations = new List<Combination> { new Combination { Name = "日常", Groups = new List<ChoiceGroup>
                { new ChoiceGroup { Name = "底图", Selected = 0, Layers = new List<LayerRef> { pick(0), pick(2) } },
                  new ChoiceGroup { Name = "饰品", Selected = 0, Layers = new List<LayerRef> { pick(1), new LayerRef { Blank = true } } } } } } };
        }
    }

    static void OriginalAndBatch(string root, string path, string baseline)
    {
        using (var doc = CoordinateDocument.Load(path, 1200))
        using (var main = new MainWin())
        using (var batch = new BatchWin(box => box.Items.Add("来源"), (box, i) => {}, (s, e) => {},
            (a, b, e) => {}, (i, j) => doc.Layers.ElementAt(j), list => string.Join("_", list.Where(l => l.Image != null).Select(l => l.layerId))))
        using (var library = new Library(root))
        {
            Invoke(main, "LoadDocument", path, 1200);
            var layers = doc.Layers.ToList();
            var wanted = new List<Layer> { layers[0], layers[1] };
            var selection = Field<List<Layer>>(main, "selectedLayers");
            selection.AddRange(wanted);
            Invoke(main, "SelectedBox_ItemsChanged", main, EventArgs.Empty);
            var single = Field<Image>(main, "resultImage");
            if (baseline != null)
            {
                var assembly = Assembly.LoadFile(Path.GetFullPath(baseline));
                var type = assembly.GetType("krkrFgiEditor.Layer");
                var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type));
                foreach (var l in wanted)
                {
                    object old = Activator.CreateInstance(type);
                    foreach (string f in new[] { "layerId", "left", "top", "opacity" })
                        type.GetField(f).SetValue(old, typeof(Layer).GetField(f).GetValue(l));
                    type.GetProperty("Image").SetValue(old, Image.FromFile(l.sourcePath));
                    list.Add(old);
                }
                using (var expected = (Image)type.GetMethod("GenerateImage").Invoke(null, new object[] { list }))
                    Pixels(single, expected, "原版本与当前单张像素一致");
                foreach (object old in list) type.GetProperty("Image").SetValue(old, null);
            }
            batch.AttachPreview(doc, library);
            var groups = Field<List<List<Layer>>>(batch, "groups");
            var names = Field<ListBox>(batch, "groupList");
            groups.Add(new List<Layer> { layers[0], layers[2] }); names.Items.Add("底图");
            groups.Add(new List<Layer> { layers[1], new Layer { name = "(none)", layerId = -1 } }); names.Items.Add("饰品");
            Invoke(batch, "RefreshPreview");
            Pixels(Field<Image>(batch, "composed"), single, "批量预览与单张原图一致");
            CheckBatchWindow(batch);
            string singleFile = Path.Combine(root, "single.png");
            SingleImage.WritePng(Field<Image>(batch, "composed"), singleFile);
            using (var png = Image.FromFile(singleFile)) Pixels(png, single, "单张导出 PNG 保留原尺寸与像素");
            var controls = Field<FlowLayoutPanel>(batch, "selectors");
            var buttons = controls.Controls[0].Controls.OfType<Button>().ToArray();
            InvokeClick(buttons[0]);
            var choices = Field<Dictionary<List<Layer>, Layer>>(batch, "choices");
            Assert(choices[groups[0]] == layers[2] && choices[groups[1]] == layers[1], "首尾循环与独立选择");
            InvokeClick(controls.Controls[0].Controls.OfType<Button>().Last());
            Pick(controls.Controls[1], 1);
            Assert(choices[groups[1]].Image == null && choices[groups[0]] == layers[0], "批量下拉直选空白候选且保留其他组选项");
            Pick(controls.Controls[1], 0);
            Invoke(batch, "MoveSelected", 1, true);
            Invoke(batch, "RefreshPreview");
            using (var reversed = Layer.GenerateImage(new List<Layer> { layers[1], layers[0] }))
                Pixels(Field<Image>(batch, "composed"), reversed, "手动移动批量组立即改变叠放顺序");
            string output = Path.Combine(root, "batch");
            Directory.CreateDirectory(output);
            Field<TextBox>(batch, "savePath").Text = output;
            var handle = batch.Handle;
            using (var progress = new ProgressWin(4))
            {
                Invoke(batch, "GenerateImage", new List<Layer>(), 0, progress, CancellationToken.None);
                Application.DoEvents();
                Assert(Directory.GetFiles(output).Length == 4, "原批量递归完整导出含空白候选的四种组合");
                using (var image = Image.FromFile(Path.Combine(output, "2_1.png")))
                    Pixels(image, Field<Image>(batch, "composed"), "实际批量 PNG 与当前预览一致");
            }
            groups.Clear(); names.Items.Clear(); Invoke(batch, "RefreshPreview");
            Assert(Field<Image>(batch, "composed") == null && !Field<Button>(batch, "exportOne").Enabled, "删空组后禁止空图导出");
        }
    }

    static void CheckBatchWindow(BatchWin batch)
    {
        var preview = Field<PictureBox>(batch, "preview");
        var groups = Field<ListBox>(batch, "groupList");
        var layers = Field<ListBox>(batch, "layerList");
        var path = Field<TextBox>(batch, "savePath");
        using (var original = new Bitmap(Field<Image>(batch, "composed")))
        {
            batch.Size = batch.MinimumSize;
            var smallPreview = preview.Size;
            var smallImage = preview.Image.Size;
            var smallGroups = groups.Size;
            var smallLayers = layers.Size;
            int smallPath = path.Width;
            batch.Size += new Size(280, 180);
            Assert(batch.FormBorderStyle == FormBorderStyle.Sizable && batch.MaximizeBox &&
                preview.Width > smallPreview.Width && preview.Height > smallPreview.Height &&
                groups.Width > smallGroups.Width && groups.Height > smallGroups.Height &&
                layers.Width > smallLayers.Width && layers.Height > smallLayers.Height && path.Width > smallPath,
                "调整窗口时两侧列表、路径栏和预览区域随之伸缩");
            Assert(preview.Image.Width > smallImage.Width && preview.Image.Height > smallImage.Height,
                "当前预览按新尺寸重新显示");
            Pixels(Field<Image>(batch, "composed"), original, "调整窗口保持原尺寸合成图");
            bool opened = false;
            using (var timer = new System.Windows.Forms.Timer { Interval = 50 })
            {
                timer.Tick += (s, e) =>
                {
                    var large = Application.OpenForms.OfType<PictureWin>().FirstOrDefault();
                    if (large == null) return;
                    opened = large.Text == "1_2" && Field<PictureBox>(large, "fgiBox").Image != null;
                    large.Close();
                };
                timer.Start();
                typeof(Control).GetMethod("OnClick", Private).Invoke(preview, new object[] { EventArgs.Empty });
            }
            Assert(opened && Field<ToolTip>(batch, "listBoxTip").GetToolTip(preview) == "点击查看大图",
                "点击当前批量预览打开原大图窗口且有悬停提示");
        }
    }

    [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    static void ChooseDelete(ListBox list, bool yes)
    {
        bool prompted = false;
        using (var timer = new System.Windows.Forms.Timer { Interval = 50 })
        {
            timer.Tick += (s, e) =>
            {
                var window = GetActiveWindow();
                var title = new StringBuilder(128);
                GetWindowText(window, title, title.Capacity);
                if (title.ToString() != "确认删除配置") return;
                prompted = true;
                PostMessage(window, 0x111, (IntPtr)(yes ? DialogResult.Yes : DialogResult.No), IntPtr.Zero);
            };
            timer.Start();
            list.ContextMenuStrip.Items.Cast<ToolStripItem>().Single(item => item.Text.StartsWith("删除配置")).PerformClick();
        }
        Assert(prompted, "右键删除显示确认框");
    }

    static void DeleteProfile(Library library, Profile profile)
    {
        using (var save = new SaveProfileWin(library, profile.Coordinates[0], profile.Coordinates[0].Combinations[0]))
        using (var viewer = new ViewerWin(library, profile.Id))
        {
            var list = Field<ListBox>(save, "profiles");
            var catalog = Field<CheckedListBox>(viewer, "catalog");
            var canvas = Field<SceneCanvas>(viewer, "canvas");
            list.SelectedIndex = list.Items.Cast<Profile>().ToList().FindIndex(p => p.Id == profile.Id);
            ChooseDelete(list, false);
            Assert(library.All().Any(p => p.Id == profile.Id) && canvas.Objects.Count == 1, "取消删除保留配置和画布对象");
            ChooseDelete(list, true);
            Assert(library.All().All(p => p.Id != profile.Id) && canvas.Objects.Count == 0 &&
                !list.Items.Cast<Profile>().Any(p => p.Id == profile.Id) && !catalog.Items.Cast<Profile>().Any(p => p.Id == profile.Id),
                "确认删除后两个配置列表和画布同步移除");
            Assert(profile.Coordinates.All(c => File.Exists(Paths.Resolve(library.Root, c.Path)) &&
                c.Images.All(a => File.Exists(Paths.Resolve(library.Root, a.Path)))), "删除配置保留坐标和图片");
        }
    }

    static void Pick(Control row, int index)
    {
        var picker = row.Controls.OfType<ComboBox>().Single();
        picker.SelectedIndex = index;
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", Private).Invoke(picker, new object[] { EventArgs.Empty });
    }

    static void InvokeClick(Button b) => typeof(Button).GetMethod("OnClick", Private).Invoke(b, new object[] { EventArgs.Empty });

    static void Viewer(Library library, Profile first, Profile second)
    {
        string bg = Path.Combine(library.Root, "background"); Directory.CreateDirectory(bg);
        Solid(Path.Combine(bg, "01.png"), Color.White, 64); Solid(Path.Combine(bg, "02.png"), Color.Black, 64);
        using (var viewer = new ViewerWin(library, first.Id))
        {
            var list = Field<CheckedListBox>(viewer, "catalog");
            var canvas = Field<SceneCanvas>(viewer, "canvas");
            int idx = list.Items.Cast<Profile>().ToList().FindIndex(p => p.Id == second.Id);
            list.SetItemChecked(idx, true);
            Assert(canvas.Objects.Count == 2, "两个配置对应两个对象");
            var a = canvas.Objects[0]; var b = canvas.Objects[1];
            a.Position = new PointF(4, 6); a.Scale = 2;
            var actions = Field<FlowLayoutPanel>(viewer, "controls");
            Func<string, Control> row = title => actions.Controls.Cast<Control>()
                .First(c => c.Controls.OfType<Label>().Any(l => l.Text == title));
            Pick(row("坐标"), 1);
            Pick(row(a.Combination.Groups[0].Name), 1);
            Assert(a.Coordinate == 1 && a.Combination.Groups[0].Selected == 1, "查看窗口下拉直选坐标和图层");
            Pick(row("坐标"), 0);
            Pick(row("组合"), 1);
            Assert(a.Combination == a.Spec.Combinations[1], "查看窗口下拉直选组合");
            Assert(canvas.Objects.Count == 2 && b.Coordinate == 0 && b.Scale == 1 && b.Position.IsEmpty &&
                a.Scale == 2 && a.Position == new PointF(4, 6), "坐标、组合、图层切换保留各自对象及变换");
            canvas.Dock = DockStyle.None;
            canvas.Size = canvas.Pixels;
            var handle = canvas.Handle;
            Invoke(canvas, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 11, 12, 0));
            Invoke(canvas, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, 21, 22, 0));
            Invoke(canvas, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 21, 22, 0));
            Assert(a.Position == new PointF(14, 16) && b.Position.IsEmpty, "鼠标拖动独立对象");
            Invoke(canvas, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 21, 22, 120));
            Assert(a.Scale > 2 && b.Scale == 1, "滚轮缩放独立对象");
            var z = row("对象层级");
            Assert(!z.Controls.OfType<ComboBox>().Any(), "对象层级仅使用加减按钮");
            InvokeClick(z.Controls.OfType<Button>().Last());
            Assert(canvas.Objects.Last() == a, "对象层级加号调整绘制顺序");
            var pos = a.Position; var scale = a.Scale;
            Pick(row("背景"), 1);
            using (var bitmap = canvas.Snapshot())
            {
                Assert(bitmap.Size == new Size(64,64) && bitmap.GetPixel(63,63).ToArgb() == Color.Black.ToArgb() &&
                    bitmap.GetPixel(2,2).ToArgb() != Color.Black.ToArgb() && pos == a.Position && scale == a.Scale,
                    "背景位于底层，画布原尺寸导出并保持变换");
                using (var screen = new Bitmap(64,64))
                using (var g = Graphics.FromImage(screen))
                {
                    Invoke(canvas, "OnPaint", new PaintEventArgs(g, new Rectangle(0,0,64,64)));
                    Pixels(bitmap, screen, "导出与画布实际绘制相同，无窗口控件");
                }
            }
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--reopen")
        {
            using (var main = new MainWin())
            {
                var lib = Field<Library>(main, "library");
                var restored = lib.All().Single();
                ProfileFormat.Validate(restored, lib.Root);
                using (var viewer = new ViewerWin(lib, restored.Id))
                {
                    var canvas = Field<SceneCanvas>(viewer, "canvas");
                    using (var image = canvas.Snapshot())
                        Assert(canvas.Backdrop == null && image.GetPixel(image.Width - 1, image.Height - 1).A == 0,
                            "新进程从 EXE 目录恢复配置，缺少背景时导出透明画布");
                }
            }
            return 0;
        }
        string temp = Path.Combine(Path.GetTempPath(), "krkr-acceptance-" + Guid.NewGuid().ToString("N"));
        try
        {
            string root = Path.Combine(temp, "应用 A");
            string txt = Fixture(Path.Combine(root, "素材 #1"), false);
            string json = Fixture(Path.Combine(temp, "外部素材"), true);
            OriginalAndBatch(root, txt, args.FirstOrDefault());
            var p = new Profile { Version = 1, Id = Guid.NewGuid().ToString("N"), Name = "配置甲",
                Coordinates = new List<CoordinateSpec> { Spec(root, txt) } };
            string zip = Path.Combine(temp, "transfer.zip");
            using (var lib = new Library(root))
            {
                lib.Commit(p);
                string before = ProfileFormat.Json(p);
                p.Coordinates.Add(Spec(root, json));
                var combo = ProfileFormat.Copy(p.Coordinates[0].Combinations[0]); combo.Name = "礼服";
                p.Coordinates[0].Combinations.Add(combo);
                lib.Commit(p, before);
                Assert(lib.All().Single().Coordinates[0].Combinations.Count == 2, "新建及追加后重载，原组合保留");
                Reject(() => lib.Commit(p, before), "过时的追加操作不能覆盖其他修改");
                Assert(!Path.IsPathRooted(p.Coordinates[0].Path) && Path.IsPathRooted(p.Coordinates[1].Path), "内外素材使用相对和绝对路径");
                string path = Path.Combine(temp, "transfer.json");
                ConfigurationExchange.Export(p, root, path, false);
                var imported = ConfigurationExchange.ImportPath(path, lib, n => n + "乙");
                Assert(lib.All().Count == 2 && imported.Coordinates.Count == 2, "路径导入自动持久化多个坐标");
                Viewer(lib, p, imported);
                var removable = ConfigurationExchange.ImportPath(path, lib, n => n + "删除测试");
                DeleteProfile(lib, removable);
                Assert(!File.Exists(Path.Combine(root, "configs", removable.Id + ".json")) && File.Exists(path),
                    "本地配置清单已删除，原导出文件仍在");
                ConfigurationExchange.Export(p, root, zip, true);
                var invalid = ProfileFormat.Copy(p);
                invalid.Coordinates[0].Combinations[0].Groups[0].Layers[0].LayerId = 999;
                Reject(() => lib.Commit(invalid), "拒绝无效图层");
                var badPath = ProfileFormat.Copy(p);
                badPath.Coordinates[0].Path = @"..\走出项目.txt";
                Reject(() => ProfileFormat.Validate(badPath, root), "无效相对路径拒绝导入");
                invalid.Version = 2;
                Reject(() => lib.Commit(invalid), "拒绝未知版本");
                var unseen = p.Coordinates[0].Images.Last();
                string imagePath = Paths.Resolve(root, unseen.Path);
                File.Delete(imagePath);
                Reject(() => ConfigurationExchange.ImportPath(path, lib, n => n), "缺图阻止路径导入");
                File.WriteAllText(imagePath, "corrupt");
                Reject(() => ConfigurationExchange.ImportPath(path, lib, n => n), "损坏图片阻止路径导入");
                Assert(lib.All().Count == 2, "导入失败不污染仓库");
            }
            Directory.Move(root, root + "-offline");
            Directory.Move(Path.GetDirectoryName(json), Path.GetDirectoryName(json) + "-offline");
            string moved = Path.Combine(temp, "新应用");
            byte[] original = File.ReadAllBytes(zip);
            string tempFolder;
            string reexport = Path.Combine(temp, "new.zip");
            using (var fresh = new Library(moved))
            {
                var session = ConfigurationExchange.ImportPackage(zip, fresh, () => false, n => n, n => n);
                tempFolder = session.SessionFolder;
                Assert(!Directory.Exists(moved) && fresh.All().Count == 1, "会话导入不落入正式目录");
                using (var obj = new SceneObject(session, moved))
                {
                    Assert(obj.Image != null, "隔离原素材后可预览");
                    obj.SelectCoordinate(1);
                    using (var sample = new Bitmap(obj.Document.Layers.First().Image))
                        Assert(sample.GetPixel(0,0).ToArgb() == Color.Purple.ToArgb(), "不同目录下的同名图片保留独立内容");
                    using (var restored = BatchWin.ForDocument(obj.Document, fresh, obj.Combination, true))
                    {
                        Invoke(restored, "RefreshPreview");
                        Pixels(Field<Image>(restored,"composed"), obj.Image, "导入配置恢复批量组、候选顺序及单张预览");
                        Assert(!Field<Button>(restored,"saveProfile").Enabled && Field<Button>(restored,"exportOne").Enabled,
                            "临时素材可导出当前图且不写入正式配置");
                    }
                }
                Reject(() => ConfigurationExchange.Export(session, moved, reexport, false), "临时配置阻止失效路径导出");
                ConfigurationExchange.Export(session, moved, reexport, true);
                var saved = ConfigurationExchange.ImportPackage(zip, fresh, () => true, n => n + "本地", n => n);
                Assert(saved.Coordinates.All(c => c.Path.StartsWith("Charactor\\")) && fresh.All().Count == 2, "持久导入复制到 Charactor 并更新路径");
                Reject(() => ConfigurationExchange.ImportPackage(zip, fresh, () => true, n => n + "冲突", n => n), "重名素材目录禁止覆盖");
                DeleteProfile(fresh, session);
                Assert(original.SequenceEqual(File.ReadAllBytes(zip)), "两种导入均保持原包逐字节不变");
            }
            Assert(!Directory.Exists(tempFolder), "会话结束清理临时素材");
            using (var reopened = new Library(moved))
            {
                var stored = reopened.All().Single(); ProfileFormat.Validate(stored, moved);
                var again = ConfigurationExchange.ImportPackage(reexport, reopened, () => false, n => n, n => n);
                Assert(again.Coordinates.Count == 2, "清理原临时目录后再导出的包仍可用");
                string damaged = Path.Combine(temp, "damaged.zip"); File.Copy(zip, damaged);
                using (var archive = ZipFile.Open(damaged, ZipArchiveMode.Update))
                {
                    var entry = archive.Entries.First(x => x.FullName.EndsWith(".png"));
                    string name = entry.FullName; entry.Delete();
                    using (var writer = new StreamWriter(archive.CreateEntry(name).Open())) writer.Write("damaged");
                }
                Reject(() => ConfigurationExchange.ImportPackage(damaged, reopened, () => true, n => n, n => n), "破损文件包被拒绝");
            }
            string exe = Assembly.GetExecutingAssembly().Location;
            string child = Path.Combine(moved, Path.GetFileName(exe));
            File.Copy(exe, child);
            File.Copy(typeof(MainWin).Assembly.Location, Path.Combine(moved, "krkrFgiEditor.exe"));
            using (var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(child, "--reopen")
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = temp }))
            {
                Assert(proc.WaitForExit(30000) && proc.ExitCode == 0, "更换应用目录及工作目录后跨进程重启成功");
            }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace krkrFgiEditor
{
    internal sealed class SceneObject : IDisposable
    {
        public readonly Profile Profile;
        private readonly string root;
        private CoordinateDocument document;
        private readonly int[] combinations;
        private Dictionary<int, Layer> layers;
        public int Coordinate { get; private set; }
        public Image Image { get; private set; }
        public PointF Position;
        public float Scale = 1;
        public CoordinateDocument Document => document;
        public CoordinateSpec Spec => Profile.Coordinates[Coordinate];
        public Combination Combination => Spec.Combinations[combinations[Coordinate]];
        public RectangleF Bounds => Image == null ? RectangleF.Empty :
            new RectangleF(Position.X, Position.Y, Image.Width * Scale, Image.Height * Scale);

        public SceneObject(Profile profile, string root)
        {
            Profile = ProfileFormat.Copy(profile);
            this.root = root;
            combinations = new int[Profile.Coordinates.Count];
            SelectCoordinate(0);
        }

        public void SelectCoordinate(int index)
        {
            var next = Profile.Coordinates[index].Open(root);
            document?.Dispose(); document = next;
            layers = next.Layers.ToDictionary(l => l.layerId);
            Coordinate = index;
            Render();
        }

        public void SelectCombination(int index)
        {
            combinations[Coordinate] = index;
            Render();
        }

        public Layer Selected(ChoiceGroup group)
        {
            return Resolve(group.Layers[group.Selected]);
        }

        public Layer Resolve(LayerRef r) => r.Blank ? null : layers[r.LayerId];

        public void SelectLayer(ChoiceGroup group, int index)
        {
            group.Selected = index;
            Render();
        }

        private void Render()
        {
            var next = Layer.GenerateImage(Combination.Groups.Select(Selected).Where(l => l != null).ToList());
            Image?.Dispose(); Image = next;
        }

        public void Dispose() { Image?.Dispose(); document?.Dispose(); }
    }

    internal sealed class SceneCanvas : Panel
    {
        public readonly List<SceneObject> Objects = new List<SceneObject>();
        public Image Backdrop;
        public Size EmptySize { get; set; } = new Size(1280, 720);
        public Size Pixels => Backdrop?.Size ?? EmptySize;
        public event Action<SceneObject> Picked;
        private SceneObject dragging;
        private PointF anchor;
        private float Ratio => Math.Max(.0001f, Math.Min((float)ClientSize.Width / Pixels.Width, (float)ClientSize.Height / Pixels.Height));
        private PointF Offset => new PointF((ClientSize.Width - Pixels.Width * Ratio) / 2, (ClientSize.Height - Pixels.Height * Ratio) / 2);
        private PointF Logical(Point p) => new PointF((p.X - Offset.X) / Ratio, (p.Y - Offset.Y) / Ratio);

        public SceneCanvas()
        {
            DoubleBuffered = true; ResizeRedraw = true; Dock = DockStyle.Fill; BackColor = SystemColors.AppWorkspace;
        }

        internal void Draw(Graphics g)
        {
            var state = g.Save();
            g.SetClip(new Rectangle(Point.Empty, Pixels), CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (Backdrop != null) g.DrawImage(Backdrop, new Rectangle(Point.Empty, Pixels));
            foreach (var obj in Objects)
                if (obj.Image != null) g.DrawImage(obj.Image, obj.Bounds);
            g.Restore(state);
        }

        public Bitmap Snapshot()
        {
            var result = new Bitmap(Pixels.Width, Pixels.Height);
            using (var g = Graphics.FromImage(result)) Draw(g);
            return result;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.TranslateTransform(Offset.X, Offset.Y);
            e.Graphics.ScaleTransform(Ratio, Ratio);
            e.Graphics.FillRectangle(Brushes.White, new Rectangle(Point.Empty, Pixels));
            Draw(e.Graphics);
        }

        private SceneObject Hit(PointF p) => new RectangleF(PointF.Empty, Pixels).Contains(p)
            ? Objects.LastOrDefault(o => o.Bounds.Contains(p)) : null;
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            anchor = Logical(e.Location); dragging = Hit(anchor);
            if (dragging != null) { Capture = true; Picked?.Invoke(dragging); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging == null || !Capture) return;
            var p = Logical(e.Location);
            dragging.Position = new PointF(dragging.Position.X + p.X - anchor.X, dragging.Position.Y + p.Y - anchor.Y);
            anchor = p; Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = null; Capture = false; }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            var p = Logical(e.Location);
            var obj = Hit(p);
            if (obj == null) return;
            float scale = obj.Scale;
            obj.Scale = Math.Max(.02f, Math.Min(32, scale * (float)Math.Pow(1.1, e.Delta / 120.0)));
            float ratio = obj.Scale / scale;
            obj.Position = new PointF(p.X + (obj.Position.X - p.X) * ratio, p.Y + (obj.Position.Y - p.Y) * ratio);
            Picked?.Invoke(obj); Invalidate();
        }
    }

    internal sealed class ViewerWin : Form
    {
        private readonly SceneCanvas canvas = new SceneCanvas();
        private readonly CheckedListBox catalog = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = false };
        private readonly FlowLayoutPanel controls = Ui.Column();
        private readonly Library library;
        private readonly string[] backgrounds;
        private int background = -1;

        public ViewerWin(Library library, string initial = null)
        {
            this.library = library;
            Icon = (Icon)new ComponentResourceManager(typeof(MainWin)).GetObject("$this.Icon");
            Text = "多配置组合查看"; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1000, 650); MinimumSize = new Size(700, 460);
            var split = new SplitContainer { Dock = DockStyle.Fill, Size = ClientSize, SplitterDistance = 340 };
            var sidebar = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
            sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize)); sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 28));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 72));
            sidebar.Controls.Add(Ui.Label("勾选配置加入画布，右键导出或删除配置"), 0, 0);
            sidebar.Controls.Add(catalog, 0, 1); sidebar.Controls.Add(controls, 0, 2);
            split.Panel1.Controls.Add(sidebar); split.Panel2.Controls.Add(canvas); Controls.Add(split);
            CatalogUi.AttachMenu(this, catalog, library);
            foreach (var p in library.All()) catalog.Items.Add(p);
            string dir = Path.Combine(library.Root, "background");
            backgrounds = Directory.Exists(dir) ? Directory.GetFiles(dir)
                .Where(f => new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(f => Path.GetFileName(f), Paths.Same).ToArray() : new string[0];
            if (backgrounds.Length > 0) ChangeBackground(1);
            catalog.ItemCheck += Toggle;
            catalog.SelectedIndexChanged += (s, e) => RefreshControls();
            canvas.Picked += obj =>
            {
                catalog.SelectedIndex = catalog.Items.Cast<Profile>().ToList().FindIndex(p => p.Id == obj.Profile.Id);
            };
            int index = catalog.Items.Cast<Profile>().ToList().FindIndex(p => p.Id == initial);
            if (index >= 0) { catalog.SelectedIndex = index; catalog.SetItemChecked(index, true); }
            RefreshControls();
        }

        private void Toggle(object sender, ItemCheckEventArgs e)
        {
            var p = (Profile)catalog.Items[e.Index];
            try
            {
                if (e.NewValue == CheckState.Checked)
                {
                    var obj = new SceneObject(p, library.Root);
                    canvas.Objects.Add(obj);
                }
                else
                {
                    var obj = canvas.Objects.Find(o => o.Profile.Id == p.Id);
                    canvas.Objects.Remove(obj); obj?.Dispose();
                }
            }
            catch (Exception ex) { e.NewValue = e.CurrentValue; Ui.Error(this, ex); }
            RefreshControls();
        }

        private void ChangeBackground(int delta)
        {
            for (int i = 0; i < backgrounds.Length; i++)
            {
                int candidate = Ui.Step(background, delta, backgrounds.Length);
                try
                {
                    SelectBackground(candidate);
                    return;
                }
                catch (InvalidDataException) { background = candidate; }
            }
            canvas.Backdrop?.Dispose(); canvas.Backdrop = null; background = -1;
        }

        private void SelectBackground(int index)
        {
            var image = CoordinateDocument.ReadImage(backgrounds[index]);
            canvas.Backdrop?.Dispose();
            canvas.Backdrop = image;
            background = index;
        }

        private void RefreshControls()
        {
            Ui.Clear(controls);
            controls.Controls.Add(Ui.ChoiceSwitch("背景", backgrounds.Select(Path.GetFileName), background,
                i => { SelectBackground(i); RefreshControls(); }, empty: "透明", step:
                d => { ChangeBackground(d); RefreshControls(); }));
            if (canvas.Backdrop == null)
            {
                var row = Ui.Row();
                row.Controls.Add(Ui.Label("透明画布"));
                var w = Dimension(canvas.EmptySize.Width); var h = Dimension(canvas.EmptySize.Height);
                row.Controls.Add(w); row.Controls.Add(Ui.Label("×")); row.Controls.Add(h);
                EventHandler resize = (s, e) => { canvas.EmptySize = new Size((int)w.Value, (int)h.Value); canvas.Invalidate(); };
                w.ValueChanged += resize; h.ValueChanged += resize; controls.Controls.Add(row);
            }
            var selected = catalog.SelectedItem as Profile;
            var obj = canvas.Objects.Find(o => o.Profile.Id == selected?.Id);
            if (obj != null)
            {
                controls.Controls.Add(Ui.Switch("对象层级", Ui.Label((canvas.Objects.IndexOf(obj) + 1) + " / " + canvas.Objects.Count),
                    canvas.Objects.Count, d =>
                    {
                        int index = Ui.Step(canvas.Objects.IndexOf(obj), d, canvas.Objects.Count);
                        canvas.Objects.Remove(obj); canvas.Objects.Insert(index, obj); RefreshControls();
                    }));
                controls.Controls.Add(Ui.ChoiceSwitch("坐标", obj.Profile.Coordinates.Select(c => Path.GetFileName(c.Path)),
                    obj.Coordinate, i => { obj.SelectCoordinate(i); RefreshControls(); }));
                controls.Controls.Add(Ui.ChoiceSwitch("组合", obj.Spec.Combinations.Select(c => c.Name),
                    obj.Spec.Combinations.IndexOf(obj.Combination), i => { obj.SelectCombination(i); RefreshControls(); }));
                controls.Controls.Add(Ui.Button("打开当前组合的批量预览", () =>
                {
                    using (var document = obj.Spec.Open(library.Root))
                    using (var batch = BatchWin.ForDocument(document, library, obj.Combination, selected.SessionFolder != null))
                        batch.ShowDialog(this);
                }));
                foreach (var group in obj.Combination.Groups)
                {
                    var layer = obj.Selected(group);
                    controls.Controls.Add(Ui.ChoiceSwitch(group.Name, group.Layers.Select(r => obj.Resolve(r)?.name ?? "(none)"),
                        group.Selected, i => { obj.SelectLayer(group, i); RefreshControls(); }, layer?.Image));
                }
            }
            controls.Controls.Add(Ui.Label("拖动对象移动，滚轮缩放"));
            controls.Controls.Add(Ui.Button("导出当前画布 PNG", () =>
            { using (var image = canvas.Snapshot()) SingleImage.Save(this, image, "组合立绘"); }));
            canvas.Invalidate();
        }

        private static NumericUpDown Dimension(int value) => new NumericUpDown { Minimum = 1, Maximum = 8192, Value = value, Width = 68 };
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var obj in canvas.Objects) obj.Dispose();
                canvas.Objects.Clear(); canvas.Backdrop?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

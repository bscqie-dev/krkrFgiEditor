using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace krkrFgiEditor
{
    internal static class SingleImage
    {
        public static void Show(PictureBox box, Image image)
        {
            var previous = box.Image;
            box.Image = image == null ? null : Program.ResizeImage(image, Math.Max(1, box.ClientSize.Width), Math.Max(1, box.ClientSize.Height));
            previous?.Dispose();
        }

        public static void ShowLarge(IWin32Window owner, Image image, string title)
        {
            if (image == null) return;
            using (var window = new PictureWin(image) { Text = title })
                window.ShowDialog(owner);
        }

        internal static void WritePng(Image image, string path) => image.Save(path, ImageFormat.Png);

        public static void Save(IWin32Window owner, Image image, string name)
        {
            if (image == null) return;
            using (var dialog = new SaveFileDialog { Filter = "PNG 图片|*.png", DefaultExt = "png", FileName = name })
                if (dialog.ShowDialog(owner) == DialogResult.OK)
                    Ui.Run(owner, () => { WritePng(image, dialog.FileName); MessageBox.Show(owner, "保存成功！"); });
        }
    }

    internal static class Ui
    {
        public static void Error(IWin32Window owner, Exception ex) =>
            MessageBox.Show(owner, ex.Message, "操作失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        public static void Run(IWin32Window owner, Action action)
        {
            try { action(); }
            catch (Exception ex) { Error(owner, ex); }
        }
        public static Button Button(string text, Action click)
        {
            var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            b.Click += (s, e) => Run(b.FindForm(), click);
            return b;
        }
        public static FlowLayoutPanel Column() => new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true,
            FlowDirection = FlowDirection.TopDown, WrapContents = false };
        public static FlowLayoutPanel Row() => new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        public static Label Label(string text) => new Label { AutoSize = true, Text = text, Margin = new Padding(4, 8, 4, 2) };

        public static string Ask(IWin32Window owner, string title, string value)
        {
            using (var f = new Form { Text = title, StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ClientSize = new Size(360, 90) })
            {
                var input = new TextBox { Dock = DockStyle.Top, Text = value };
                var ok = new Button { Text = "确定", Dock = DockStyle.Bottom, DialogResult = DialogResult.OK };
                f.Controls.Add(input); f.Controls.Add(ok); f.AcceptButton = ok;
                f.Shown += (s, e) => input.SelectAll();
                if (f.ShowDialog(owner) != DialogResult.OK) return null;
                string name = input.Text.Trim();
                Check.That(name.Length > 0, "请输入名称");
                return name;
            }
        }

        public static int Step(int current, int delta, int count) => count == 0 ? -1 : (current + delta + count) % count;
        public static void Clear(Control parent)
        {
            while (parent.Controls.Count > 0) parent.Controls[0].Dispose();
        }

        public static Control ChoiceSwitch(string title, IEnumerable<string> names, int current, Action<int> select,
            Image image = null, string empty = "空组", Action<int> step = null)
        {
            string[] items = names.ToArray();
            var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = title,
                Width = 128, Enabled = items.Length > 1 };
            picker.Items.AddRange(items);
            if (current < 0)
            {
                picker.Items.Insert(0, empty);
                picker.SelectedIndex = 0;
            }
            else picker.SelectedIndex = current;
            picker.SelectionChangeCommitted += (s, e) =>
            {
                int selected = picker.SelectedIndex - (current < 0 ? 1 : 0);
                if (selected < 0 || selected == current) return;
                Run(picker.FindForm(), () => select(selected));
                // A successful change rebuilds the row. Restore the displayed choice if loading failed.
                if (!picker.IsDisposed) picker.SelectedIndex = Math.Max(0, current);
            };
            return Switch(title, picker, items.Length, step ?? (d => select(Step(current, d, items.Length))), image);
        }

        public static Control Switch(string title, Control value, int count, Action<int> step, Image image = null)
        {
            var row = Row();
            row.Controls.Add(Label(title));
            var previous = Button("−", () => step(-1));
            var next = Button("+", () => step(1));
            previous.Enabled = next.Enabled = count > 1;
            row.Controls.Add(previous);
            if (image != null) row.Controls.Add(new PictureBox { Width = 38, Height = 34, Image = image, SizeMode = PictureBoxSizeMode.Zoom });
            row.Controls.Add(value);
            row.Controls.Add(next);
            return row;
        }
    }
}

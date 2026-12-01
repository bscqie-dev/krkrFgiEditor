using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace krkrFgiEditor
{
    public partial class MainWin
    {
        private readonly Library library = new Library(AppDomain.CurrentDomain.BaseDirectory);

        private void InstallConfigurationCommands()
        {
            int y = ClientSize.Height;
            var buttons = Ui.Row();
            buttons.Location = new Point(savePanel.Left, y);
            buttons.Controls.Add(Ui.Button("导入配置", ImportProfile));
            buttons.Controls.Add(Ui.Button("查看", () => { using (var viewer = new ViewerWin(library)) viewer.ShowDialog(this); }));
            Controls.Add(buttons);
            ClientSize = new Size(ClientSize.Width, y + buttons.PreferredSize.Height + 6);
            FormClosed += (s, e) => { document?.Dispose(); ResultImage = null; library.Dispose(); };
        }

        private void ImportProfile()
        {
            using (var dialog = new OpenFileDialog { Filter = "配置文件|*.fgiconfig.json;*.json;*.fgipack.zip;*.zip" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Func<string, string> name = proposed => CatalogUi.Unique(this, proposed,
                    n => library.All().Any(p => Paths.Same.Equals(p.Name, n)), "配置名称已存在，请改名");
                Profile imported;
                if (Paths.Same.Equals(Path.GetExtension(dialog.FileName), ".zip"))
                    imported = ConfigurationExchange.ImportPackage(dialog.FileName, library, () =>
                    {
                        var result = MessageBox.Show(this, "文件已通过检查。是否保存到本地？选择“否”可在本次会话中使用。", "导入配置",
                            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                        if (result == DialogResult.Cancel) return null;
                        return result == DialogResult.Yes;
                    }, name, folder => CatalogUi.Unique(this, folder, n =>
                    {
                        string target = Path.Combine(library.Root, "Charactor", n);
                        return Directory.Exists(target) || File.Exists(target);
                    }, "素材目录已存在，请选择新目录名"));
                else imported = ConfigurationExchange.ImportPath(dialog.FileName, library, name);
                if (imported != null)
                    using (var viewer = new ViewerWin(library, imported.Id)) viewer.ShowDialog(this);
            }
        }
    }

    internal static class CatalogUi
    {
        public static string Unique(Form owner, string value, Func<string, bool> exists, string title)
        {
            while (value != null && exists(value)) value = Ui.Ask(owner, title, value);
            return value;
        }

        public static void AttachMenu(Form owner, ListBox list, Library library)
        {
            var menu = new ContextMenuStrip();
            var export = new ToolStripMenuItem("导出");
            menu.Items.Add(export);
            export.DropDownItems.Add("路径方式…", null, (s, e) => Ui.Run(owner, () => Export(owner, (Profile)list.SelectedItem, library, false)));
            export.DropDownItems.Add("文件方式（ZIP）…", null, (s, e) => Ui.Run(owner, () => Export(owner, (Profile)list.SelectedItem, library, true)));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("删除配置…", null, (s, e) => Ui.Run(owner, () =>
            {
                if (!(list.SelectedItem is Profile profile)) return;
                string question = $"确定删除配置“{profile.Name}”吗？坐标文件、图片及已导出的配置包会保留。";
                if (MessageBox.Show(owner, question, "确认删除配置", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                    library.Delete(profile);
            }));

            Action<string> remove = id =>
            {
                for (int i = 0; i < list.Items.Count; ++i)
                {
                    if (((Profile)list.Items[i]).Id != id) continue;
                    if (list is CheckedListBox checkedList && checkedList.GetItemChecked(i))
                        checkedList.SetItemChecked(i, false);
                    list.Items.RemoveAt(i);
                    break;
                }
            };
            library.ProfileDeleted += remove;
            list.MouseDown += (s, e) => { if (e.Button == MouseButtons.Right) list.SelectedIndex = list.IndexFromPoint(e.Location); };
            menu.Opening += (s, e) => e.Cancel = !(list.SelectedItem is Profile);
            list.ContextMenuStrip = menu;
            owner.Disposed += (s, e) => { library.ProfileDeleted -= remove; menu.Dispose(); };
        }

        private static void Export(Form owner, Profile profile, Library library, bool package)
        {
            Check.That(package || profile.SessionFolder == null, "此配置使用临时素材，请选择文件方式导出。");
            if (!package && ConfigurationExchange.HasExternal(profile, library.Root) &&
                MessageBox.Show(owner, "部分素材位于程序目录外，将保存为绝对路径。换机后这些路径可能失效，是否继续？",
                "导出配置", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            string suffix = package ? "fgipack.zip" : "fgiconfig.json";
            using (var dialog = new SaveFileDialog { FileName = string.Concat(profile.Name.Select(c =>
                Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + "." + suffix, Filter = "配置文件|*." + suffix })
                if (dialog.ShowDialog(owner) == DialogResult.OK)
                    ConfigurationExchange.Export(profile, library.Root, dialog.FileName, package);
        }
    }

    internal sealed class SaveProfileWin : Form
    {
        private readonly ListBox profiles = new ListBox { Dock = DockStyle.Fill };
        public SaveProfileWin(Library library, CoordinateSpec coordinate, Combination combination)
        {
            Text = "配置保存"; ClientSize = new Size(430, 320); StartPosition = FormStartPosition.CenterParent;
            var actions = Ui.Row(); actions.Dock = DockStyle.Bottom;
            foreach (var profile in library.All()) profiles.Items.Add(profile);
            CatalogUi.AttachMenu(this, profiles, library);
            Action<bool> save = append =>
            {
                Profile selected = profiles.SelectedItem as Profile;
                Check.That(!append || (selected != null && selected.SessionFolder == null), "请选择已有的本地配置。");
                string expected = append ? ProfileFormat.Json(selected) : null;
                var target = append ? ProfileFormat.Copy(selected) : new Profile { Id = Guid.NewGuid().ToString("N"),
                    Version = 1, Coordinates = new List<CoordinateSpec>() };
                if (!append)
                {
                    string proposed = Ui.Ask(this, "新建配置名称", Path.GetFileNameWithoutExtension(coordinate.Path));
                    target.Name = CatalogUi.Unique(this, proposed, n => library.All().Any(p => Paths.Same.Equals(p.Name, n)), "配置名称已存在，请改名");
                    if (target.Name == null) return;
                }
                var saved = target.Coordinates.Find(c => Paths.Same.Equals(Paths.Resolve(library.Root, c.Path), Paths.Resolve(library.Root, coordinate.Path)));
                if (saved == null)
                {
                    saved = ProfileFormat.Copy(coordinate);
                    target.Coordinates.Add(saved);
                }
                else
                {
                    saved.CodePage = coordinate.CodePage;
                    saved.Images = coordinate.Images;
                }
                var copy = ProfileFormat.Copy(combination);
                copy.Name = Ui.Ask(this, "本套图层组合的名称", "组合 " + (saved.Combinations.Count + 1));
                copy.Name = CatalogUi.Unique(this, copy.Name, n => saved.Combinations.Any(c => Paths.Same.Equals(c.Name, n)), "组合名称已存在，请改名");
                if (copy.Name == null) return;
                saved.Combinations.Add(copy);
                library.Commit(target, expected);
                DialogResult = DialogResult.OK;
            };
            actions.Controls.Add(Ui.Button("新建配置", () => save(false)));
            actions.Controls.Add(Ui.Button("追加到选中配置", () => save(true)));
            Controls.Add(profiles); Controls.Add(actions);
        }
    }
}

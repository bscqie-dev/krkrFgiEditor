using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace krkrFgiEditor
{
    public partial class BatchWin
    {
        private readonly Dictionary<List<Layer>, Layer> choices = new Dictionary<List<Layer>, Layer>();
        private FlowLayoutPanel selectors;
        private PictureBox preview;
        private Image composed;
        private Button exportOne, saveProfile;
        private bool refreshPending;
        private CoordinateDocument coordinate;
        private Library library;

        private bool sessionOnly;

        internal static BatchWin ForDocument(CoordinateDocument document, Library library,
            Combination restored = null, bool temporary = false)
        {
            var picker = new LayerPicker(document);
            var window = new BatchWin(picker.InitializeGroupBox, picker.SetLayerBox, LayerPicker.Measure,
                picker.DrawItem, (i, j) => document.Groups[i].layers[j], picker.GetResultName);
            window.sessionOnly = temporary;
            window.AttachPreview(document, library);
            if (restored != null)
            {
                var byId = document.Layers.ToDictionary(l => l.layerId);
                foreach (var saved in restored.Groups)
                {
                    var group = saved.Layers.Select(r => r.Blank ? new Layer { name = "(none)", layerId = -1 }
                        : byId[r.LayerId]).ToList();
                    window.groups.Add(group);
                    window.choices[group] = group[saved.Selected];
                    window.groupList.Items.Add(saved.Name);
                }
                window.count = restored.Groups.Count + 1;
                window.groupList.SelectedIndex = 0;
            }
            return window;
        }

        internal void AttachPreview(CoordinateDocument doc, Library profiles)
        {
            coordinate = doc;
            library = profiles;
            var panel = new GroupBox { Text = "组合预览", Dock = DockStyle.Fill };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 34));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 66));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            selectors = Ui.Column();
            preview = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.CenterImage };
            listBoxTip.SetToolTip(preview, "点击查看大图");
            preview.Click += (s, e) =>
            {
                if (composed != null) SingleImage.ShowLarge(this, composed, GetName(CurrentLayers()));
            };
            preview.ClientSizeChanged += (s, e) => SingleImage.Show(preview, composed);
            var actions = Ui.Row();
            exportOne = Ui.Button("单张导出", () => SingleImage.Save(this, composed, GetName(CurrentLayers())));
            saveProfile = Ui.Button("配置保存", SaveCombination);
            actions.Controls.Add(exportOne); actions.Controls.Add(saveProfile);
            layout.Controls.Add(selectors, 0, 0); layout.Controls.Add(preview, 0, 1); layout.Controls.Add(actions, 0, 2);
            panel.Controls.Add(layout);
            ArrangeBatchWindow(panel);
            Shown += (s, e) => RefreshPreview();
            groupList.ItemsChanged += QueuePreview;
            layerList.ItemsChanged += QueuePreview;
            preview.Disposed += (s, e) => { preview.Image?.Dispose(); composed?.Dispose(); composed = null; };
        }

        private void QueuePreview(object sender, EventArgs e)
        {
            if (refreshPending || !IsHandleCreated) return;
            refreshPending = true;
            BeginInvoke(new Action(() =>
            {
                refreshPending = false;
                if (!IsDisposed) RefreshPreview();
            }));
        }

        private List<Layer> CurrentLayers() => groups.Where(g => g.Count > 0).Select(g => choices[g]).ToList();

        private void RefreshPreview()
        {
            Ui.Clear(selectors);
            foreach (var removed in choices.Keys.Except(groups).ToList()) choices.Remove(removed);
            for (int i = 0; i < groups.Count; ++i)
            {
                var group = groups[i];
                if (!choices.TryGetValue(group, out Layer layer) || !group.Contains(layer))
                    choices[group] = layer = group.FirstOrDefault();
                selectors.Controls.Add(Ui.Switch(groupList.Items[i].ToString(), layer?.name ?? "空组", group.Count, delta =>
                {
                    choices[group] = group[Ui.Step(group.IndexOf(choices[group]), delta, group.Count)];
                    RefreshPreview();
                }, layer?.Image));
            }
            var previous = composed;
            composed = groups.All(g => g.Count > 0) ? Layer.GenerateImage(CurrentLayers()) : null;
            previous?.Dispose();
            SingleImage.Show(preview, composed);
            preview.Enabled = composed != null;
            preview.Cursor = composed == null ? Cursors.Default : Cursors.Hand;
            exportOne.Enabled = composed != null;
            saveProfile.Enabled = !sessionOnly && IsCompleted();
        }

        private void SaveCombination()
        {
            Check.That(coordinate.Missing.Count == 0, "坐标仍有缺图：" + string.Join(", ", coordinate.Missing));
            var spec = new CoordinateSpec
            {
                Path = Paths.Store(library.Root, coordinate.FileName), CodePage = coordinate.CodePage,
                Images = coordinate.Layers.Select(l => new Asset { LayerId = l.layerId, Path = Paths.Store(library.Root, l.sourcePath) }).ToList(),
                Combinations = new List<Combination>()
            };
            var combo = new Combination { Groups = groups.Select((g, i) => new ChoiceGroup
            {
                Name = groupList.Items[i].ToString(), Selected = g.IndexOf(choices[g]),
                Layers = g.Select(l => new LayerRef { Blank = l.Image == null, GroupId = l.sourceGroup, LayerId = l.layerId }).ToList()
            }).ToList() };
            using (var window = new SaveProfileWin(library, spec, combo)) window.ShowDialog(this);
        }
    }
}

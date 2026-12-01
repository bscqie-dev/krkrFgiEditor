using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace krkrFgiEditor
{
    public partial class MainWin : Form
    {
        public MainWin()
        {
            InitializeComponent();
            encodings = new Encoding[]
            {
                Encoding.GetEncoding(932),
                Encoding.UTF8,
                Encoding.Unicode,
            };
            selectedBoxTip.SetToolTip(selectedBox, "按backspace删除当前项");
            fgiBoxTip.SetToolTip(fgiBox, "点击查看大图");
            groupLayers = new List<GroupLayer>();
            selectedLayers = new List<Layer>();
            layerAlphas = new Dictionary<int, int>();
            InstallConfigurationCommands();
        }

        private Image resultImage;

        private readonly Encoding[] encodings;
        private readonly List<GroupLayer> groupLayers;
        private readonly List<Layer> selectedLayers;
        private Image ResultImage
        {
            get
            {
                return resultImage;
            }
            set
            {
                if (resultImage != null)
                    resultImage.Dispose();
                resultImage = value;
            }
        }
        private LayerPicker picker;
        private readonly Dictionary<int, int> layerAlphas;

        private void OpenFile_Click(object sender, EventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = "文本文件|*.txt;*.json"
            };
            if (ofd.ShowDialog() == DialogResult.OK)
                Initialize(filePath.Text = ofd.FileName);
            ofd.Dispose();
        }

        private void FilePath_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == '\r')
                if (!File.Exists(filePath.Text))
                    MessageBox.Show("文件不存在！", "",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                else
                    Initialize(filePath.Text);
        }

        private void ClearAll()
        {
            encodingLabel.Enabled = false;
            encodingBox.Enabled = false;
            encodingBox.DropDownStyle = ComboBoxStyle.DropDownList;
            detectEncoding.Enabled = false;
            layerPanel.Enabled = false;
            saveButton.Enabled = false;
            batchButton.Enabled = false;
            SingleImage.Show(fgiBox, null);
            ResultImage = null;
            picker = null;
            groupBox.Items.Clear();
            layerBox.Items.Clear();
            layerAlphas.Clear();
            selectedLayers.Clear();
            selectedBox.Items.Clear();
            groupLayers.Clear();
            document?.Dispose();
            document = null;
        }

        private CoordinateDocument document;

        private void Initialize(string path)
        {
            encodingBox.SelectedIndex = -1;
            if (string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
                LoadDocument(path, 0);
            else
                encodingBox.SelectedIndex = DetectEncoding(path);
        }

        private void LoadDocument(string path, int codePage)
        {
            ClearAll();
            try
            {
                document = CoordinateDocument.Load(path, codePage);
                groupLayers.AddRange(document.Groups);
                picker = new LayerPicker(document);
                if (document.Missing.Count > 0)
                    MessageBox.Show("图片读取失败：" + Environment.NewLine + string.Join(Environment.NewLine, document.Missing));
                if (!document.Layers.Any()) throw new InvalidDataException("坐标文件没有可读取的图层：" + path);
                if (codePage == 0)
                {
                    encodingBox.DropDownStyle = ComboBoxStyle.DropDown;
                    encodingBox.Text = "ASCII";
                }
                else encodingLabel.Enabled = encodingBox.Enabled = detectEncoding.Enabled = true;
                picker.InitializeGroupBox(groupBox);
                layerPanel.Enabled = batchButton.Enabled = true;
            }
            catch (Exception ex) { Ui.Error(this, ex); }
        }

        private void Layer_HoveredIndexChanged(object sender, EventArgs e)
        {
            if (groupBox.SelectedIndex < 0 || groupBox.SelectedIndex >= groupLayers.Count ||
                layerBox.HoveredIndex < 0 || layerBox.HoveredIndex >= groupLayers[groupBox.SelectedIndex].layers.Count ||
                selectedLayers.Contains(groupLayers[groupBox.SelectedIndex].layers[layerBox.HoveredIndex]))
                ShowFgi(ResultImage);
            else
            {
                List<Layer> layers = new List<Layer>(selectedLayers)
                {
                    groupLayers[groupBox.SelectedIndex].layers[layerBox.HoveredIndex]
                };
                if (autoSort.Checked)
                    SortLayers(layers);
                Image tempImage = Layer.GenerateImage(layers);
                ShowFgi(tempImage);
                tempImage.Dispose();
            }
        }

        private void LayerBox_DrawItem(object sender, DrawItemEventArgs e)
        {
            picker?.DrawItem(layerBox, groupBox, e);
        }

        private void LayerBox_MeasureItem(object sender, MeasureItemEventArgs e) => LayerPicker.Measure(sender, e);

        private void LayerBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            CheckAdd();
            if (layerBox.SelectedIndex == -1)
                cancelButton.Enabled = false;
            else
                cancelButton.Enabled = true;
        }

        private void GroupBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            picker?.SetLayerBox(layerBox, groupBox.SelectedIndex);
        }

        private void CancelButton_Click(object sender, EventArgs e)
        {
            layerBox.SelectedIndex = -1;
            ShowFgi(ResultImage);
        }

        private void AddButton_Click(object sender, EventArgs e)
        {
            selectedLayers.Add(groupLayers[groupBox.SelectedIndex].layers[layerBox.SelectedIndex]);
            if (autoSort.Checked)
                SortSelectedLayers();
            else
                selectedBox.Items.Add(layerBox.SelectedItem);
        }

        private void SelectedBox_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (selectedBox.SelectedIndex != -1 && e.KeyChar == '\b')
            {
                selectedLayers.RemoveAt(selectedBox.SelectedIndex);
                selectedBox.Items.RemoveAt(selectedBox.SelectedIndex);
            }
        }

        private void CheckAdd()
        {
            if (layerBox.SelectedIndex != -1 &&
                !selectedBox.Items.Contains(layerBox.SelectedItem))
                addButton.Enabled = true;
            else
                addButton.Enabled = false;
        }

        private void SelectedBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            CheckSelected();
        }

        private void CheckSelected()
        {
            if (selectedBox.SelectedIndex == -1)
            {
                upButton.Enabled = false;
                downButton.Enabled = false;
                deleteButton.Enabled = false;
            }
            else
            {
                deleteButton.Enabled = true;
                if (selectedBox.SelectedIndex > 0)
                    upButton.Enabled = true;
                else
                    upButton.Enabled = false;
                if (selectedBox.SelectedIndex < selectedBox.Items.Count - 1)
                    downButton.Enabled = true;
                else
                    downButton.Enabled = false;
            }
        }

        private void DeleteButton_Click(object sender, EventArgs e)
        {
            selectedLayers.RemoveAt(selectedBox.SelectedIndex);
            selectedBox.Items.RemoveAt(selectedBox.SelectedIndex);
        }

        private void SelectedBox_ItemsChanged(object sender, EventArgs e)
        {
            if (!selectedBox.Enabled)
                return;
            CheckAdd();
            CheckSelected();
            if (selectedBox.Items.Count > 0)
            {
                saveButton.Enabled = true;
                fgiBox.Enabled = true;
            }
            else
            {
                saveButton.Enabled = false;
                fgiBox.Enabled = false;
            }
            ResultImage = Layer.GenerateImage(selectedLayers);
            ShowFgi(ResultImage);
        }

        private void UpButton_Click(object sender, EventArgs e)
        {
            MoveSelected(selectedBox.SelectedIndex, true);
        }

        private void DownButton_Click(object sender, EventArgs e)
        {
            MoveSelected(selectedBox.SelectedIndex, false);
        }

        private void MoveSelected(int index, bool isUp)
        {
            Layer layer = selectedLayers[index];
            string item = selectedBox.Items[index].ToString();
            selectedLayers.RemoveAt(index);
            selectedBox.Enabled = false;
            selectedBox.Items.RemoveAt(index);
            if (isUp)
                index--;
            else
                index++;
            selectedBox.Enabled = true;
            selectedLayers.Insert(index, layer);
            selectedBox.Items.Insert(index, item);
            selectedBox.SelectedIndex = index;
        }

        private void ShowFgi(Image image)
        {
            SingleImage.Show(fgiBox, image);
        }

        private void FgiBox_Click(object sender, EventArgs e)
        {
            PictureWin pw = new PictureWin(ResultImage)
            {
                Text = picker.GetResultName(selectedLayers)
            };
            pw.ShowDialog();
            pw.Dispose();
        }

        private void SaveButton_Click(object sender, EventArgs e)
        {
            SingleImage.Save(this, ResultImage, picker.GetResultName(selectedLayers));
        }

        private void EncodingBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (encodingBox.SelectedIndex == -1)
                return;
            if (!File.Exists(filePath.Text))
            {
                MessageBox.Show("文件不存在！", "",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            LoadDocument(filePath.Text, encodings[encodingBox.SelectedIndex].CodePage);
        }

        private int DetectEncoding(string path)
        {
            Dictionary<int, int> errorChars = new Dictionary<int, int>();
            for (int i = 0; i < encodings.Length; i++)
            {
                errorChars.Add(i, 0);
                using (StreamReader sr = new StreamReader(path, encodings[i]))
                {
                    foreach (char c in sr.ReadToEnd())
                    {
                        int unicode = c;
                        if (unicode < 0x0009 ||
                            unicode > 0x000a && unicode < 0x000d ||
                            unicode > 0x000d && unicode < 0x0020 ||
                            unicode > 0x007e && unicode < 0x3000 ||
                            unicode > 0x301f && unicode < 0x3041 ||
                            unicode > 0x30ff && unicode < 0x4e00 ||
                            unicode > 0x9fff && unicode < 0xff01 ||
                            unicode > 0xff9f)
                            errorChars[i]++;
                    }
                }
            }
            return errorChars.Aggregate((a, b) => a.Value < b.Value ? a : b).Key;
        }

        private void DetectEncoding_Click(object sender, EventArgs e)
        {
            if (!File.Exists(filePath.Text))
            {
                MessageBox.Show("文件不存在！", "",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            encodingBox.SelectedIndex = DetectEncoding(filePath.Text);
        }

        private void AutoSort_CheckedChanged(object sender, EventArgs e)
        {
            if (autoSort.Checked)
                SortSelectedLayers();
        }

        private void SortSelectedLayers()
        {
            if (selectedLayers.Count == 0)
                return;
            SortLayers(selectedLayers);
            selectedBox.Enabled = false;
            selectedBox.Items.Clear();
            for (int i = 0; i < selectedLayers.Count; i++)
            {
                if (i == selectedLayers.Count - 1)
                    selectedBox.Enabled = true;
                selectedBox.Items.Add(selectedLayers[i].name);
            }
        }

        private void SortLayers(List<Layer> layers)
        {
            foreach (Layer layer in layers)
                if (!layerAlphas.ContainsKey(layer.layerId))
                    layerAlphas.Add(layer.layerId,
                        (int)((long)Program.AddAlphas(layer.Image) * layer.opacity / 255));
            layers.Sort(new Comparison<Layer>((Layer a, Layer b)
                => layerAlphas[b.layerId] - layerAlphas[a.layerId]));
        }

        private void BatchButton_Click(object sender, EventArgs e)
        {
            using (var window = BatchWin.ForDocument(document, library))
                window.ShowDialog(this);
        }
    }
}

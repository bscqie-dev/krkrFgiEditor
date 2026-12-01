using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace krkrFgiEditor
{
    internal sealed class LayerPicker
    {
        private readonly CoordinateDocument document;
        private List<GroupLayer> groupLayers => document.Groups;
        public LayerPicker(CoordinateDocument document) { this.document = document; }

        public void InitializeGroupBox(ComboBox box)
        {
            foreach (GroupLayer groupLayer in groupLayers)
                box.Items.Add(groupLayer.name);
            box.SelectedIndex = 0;
        }

        public void SetLayerBox(ComboBox box, int index)
        {
            box.Items.Clear();
            if (index < 0 || index >= groupLayers.Count) return;
            foreach (Layer layer in groupLayers[index].layers)
                box.Items.Add(layer.name);
            box.DropDownHeight = Math.Min(box.Items.Count, 10) * 100 + 2;
            box.SelectedIndex = -1;
        }

        public void DrawItem(ComboBox layerBox, ComboBox groupBox, DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (groupBox.SelectedIndex < 0 || groupBox.SelectedIndex >= groupLayers.Count || e.Index < 0 ||
                e.Index >= groupLayers[groupBox.SelectedIndex].layers.Count) return;
            using (var brush = new SolidBrush(e.ForeColor))
            {
                string name = layerBox.Items[e.Index].ToString();
                if ((e.State & DrawItemState.ComboBoxEdit) != 0)
                {
                    e.Graphics.DrawString(name, e.Font, brush, e.Bounds, StringFormat.GenericDefault);
                    return;
                }
                int height = layerBox.GetItemHeight(e.Index);
                int barWidth = layerBox.Items.Count > 10 ? SystemInformation.VerticalScrollBarWidth : 0;
                using (var icon = Program.ResizeImage(groupLayers[groupBox.SelectedIndex].layers[e.Index].Image, height, height))
                    e.Graphics.DrawImage(icon, e.Bounds.Left + (height - icon.Width) / 2, e.Bounds.Top + (height - icon.Height) / 2);
                var bounds = new Rectangle(e.Bounds.Left + height, e.Bounds.Top, layerBox.ClientSize.Width - height - barWidth, height);
                using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    e.Graphics.DrawString(name, e.Font, brush, bounds, format);
            }
        }

        public static void Measure(object sender, MeasureItemEventArgs e)
        {
            if (e.Index > -1)
                e.ItemHeight = 100;
        }

        public string GetResultName(List<Layer> layers)
        {
            string name = document.Character;
            foreach (Layer layer in layers)
                if (layer.Image != null)
                    name += "_" + layer.layerId;
            return name;
        }

    }
}

using System;
using System.Drawing;
using System.Windows.Forms;

namespace krkrFgiEditor
{
    public partial class BatchWin
    {
        private static TableLayoutPanel Grid(params ColumnStyle[] columns)
        {
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns.Length, Margin = Padding.Empty };
            foreach (var column in columns) grid.ColumnStyles.Add(column);
            return grid;
        }

        private void ArrangeBatchWindow(GroupBox previewPanel)
        {
            SuspendLayout();
            var pickers = Grid(new ColumnStyle(SizeType.AutoSize), new ColumnStyle(SizeType.Percent, 100),
                new ColumnStyle(SizeType.AutoSize));
            pickers.AutoSize = true;
            pickers.Controls.Add(groupLabel, 0, 0);
            pickers.Controls.Add(groupBox, 1, 0);
            pickers.Controls.Add(addGroupButton, 2, 0);
            pickers.Controls.Add(layerLabel, 0, 1);
            pickers.Controls.Add(layerBox, 1, 1);
            pickers.Controls.Add(addButton, 2, 1);
            groupBox.Anchor = layerBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            groupLabel.Anchor = layerLabel.Anchor = AnchorStyles.Left;

            var editButtons = Ui.Column();
            editButtons.Dock = DockStyle.Top;
            editButtons.AutoSize = true;
            editButtons.AutoScroll = false;
            editButtons.Controls.AddRange(new Control[] { createButton, deleteButton, upButton, downButton });
            var lists = Grid(new ColumnStyle(SizeType.Percent, 50), new ColumnStyle(SizeType.AutoSize),
                new ColumnStyle(SizeType.Percent, 50));
            lists.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            groupList.IntegralHeight = layerList.IntegralHeight = false;
            groupList.Dock = layerList.Dock = DockStyle.Fill;
            lists.Controls.Add(groupList, 0, 0);
            lists.Controls.Add(editButtons, 1, 0);
            lists.Controls.Add(layerList, 2, 0);

            var editor = Grid(new ColumnStyle(SizeType.Percent, 100));
            editor.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            editor.Controls.Add(pickers, 0, 0);
            editor.Controls.Add(lists, 0, 1);
            layerPanel.Controls.Add(editor);

            var pathRow = Grid(new ColumnStyle(SizeType.Percent, 100), new ColumnStyle(SizeType.AutoSize));
            pathRow.Controls.Add(savePath, 0, 0);
            pathRow.Controls.Add(openFolder, 1, 0);
            savePath.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            savePanel.Controls.Add(pathRow);

            var commands = Ui.Row();
            commands.Anchor = AnchorStyles.None;
            commands.Controls.Add(confirmButton);
            commands.Controls.Add(Ui.Button("帮助", ShowBatchHelp));
            var left = Grid(new ColumnStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, Math.Max(savePanel.Height, openFolder.Height + 2 * Font.Height)));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layerPanel.Dock = savePanel.Dock = DockStyle.Fill;
            left.Controls.Add(layerPanel, 0, 0);
            left.Controls.Add(savePanel, 0, 1);
            left.Controls.Add(commands, 0, 2);

            var content = Grid(new ColumnStyle(SizeType.Percent, 49), new ColumnStyle(SizeType.Percent, 51));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            content.Padding = new Padding(6);
            content.Controls.Add(left, 0, 0);
            content.Controls.Add(previewPanel, 1, 0);
            Controls.Add(content);

            var area = Screen.FromControl(this).WorkingArea.Size;
            var minimum = SizeFromClientSize(new Size(Math.Max(720, Font.Height * 42), Math.Max(390, Font.Height * 24)));
            MinimumSize = new Size(Math.Min(area.Width, minimum.Width), Math.Min(area.Height, minimum.Height));
            Size = new Size(Math.Max(MinimumSize.Width, area.Width * 82 / 100),
                Math.Max(MinimumSize.Height, area.Height * 82 / 100));
            ResumeLayout(true);
        }
    }
}

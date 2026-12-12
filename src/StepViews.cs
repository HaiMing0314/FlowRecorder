namespace FlowRecorder
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    internal sealed partial class PanelForm
    {
        private readonly ImageList previews = new ImageList { ColorDepth = ColorDepth.Depth32Bit };

        private void InstallPreviewColumn()
        {
            previews.ImageSize = new Size(Math.Min(256,S(72)),Math.Min(144,S(41)));
            stepList.SmallImageList = previews;
            // Create the native list before the first thumbnail source gets disposed.
            IntPtr handle = previews.Handle;
            Disposed += delegate { previews.Dispose(); };
            stepList.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (Busy || e.Button != MouseButtons.Left || Selected == null || e.X > stepList.Columns[0].Width) return;
                var hit = stepList.HitTest(e.Location);
                if (hit.Item == null || hit.Item.ImageIndex < 0 || hit.Item.Index >= Selected.Steps.Count) return;
                Step step = Selected.Steps[hit.Item.Index];
                using (var image = RenderStep(Selected,step))
                    Captures.Preview(this,image,hit.Item.Index+1,step.Region != null);
            };
            stepList.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                var hit = stepList.HitTest(e.Location);
                stepList.Cursor = hit.Item != null && hit.Item.ImageIndex >= 0 && e.X <= stepList.Columns[0].Width
                    ? Cursors.Hand : Cursors.Default;
            };
        }

        private Image RenderStep(TaskDefinition task, Step step)
        {
            return captures.Annotate(step.PreviewId,task.WindowWidth,task.WindowHeight,
                step.X,step.Y,step.Region,!String.IsNullOrEmpty(step.Key));
        }

        private int AddThumbnail(TaskDefinition task, Step step)
        {
            using (var image = RenderStep(task,step))
            {
                if (image == null) return -1;
                using (var tile = new Bitmap(previews.ImageSize.Width, previews.ImageSize.Height))
                {
                    using (Graphics g = Graphics.FromImage(tile))
                    {
                        double ratio = Math.Min((tile.Width-2.0)/image.Width,(tile.Height-4.0)/image.Height);
                        int w = Math.Max(1,(int)(ratio*image.Width)), h = Math.Max(1,(int)(ratio*image.Height));
                        g.DrawImage(image,(tile.Width-w)/2,(tile.Height-h)/2,w,h);
                    }
                    previews.Images.Add(tile);
                    return previews.Images.Count-1;
                }
            }
        }
    }

    internal sealed partial class TaskEditor
    {
        internal int InitialStep = -1;
        internal int SavedStep = -1;
        private readonly List<Image> ownedImages = new List<Image>();
        private readonly ToolTip hints = new ToolTip { AutoPopDelay = 12000 };

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            foreach (DataGridViewRow row in grid.Rows) if (!row.IsNewRow) UpdatePreview(row);
            if (InitialStep >= 0 && InitialStep < grid.Rows.Count && !grid.Rows[InitialStep].IsNewRow)
            {
                bool offscreen = !grid.Rows[InitialStep].Displayed;
                grid.CurrentCell = grid.Rows[InitialStep].Cells[0];
                grid.Rows[InitialStep].Selected = true;
                if (offscreen) grid.FirstDisplayedScrollingRowIndex = Math.Max(0, InitialStep-2);
            }
        }

        private Image RowImage(DataGridViewRow row)
        {
            var info = row.Tag as StepChecks;
            if (info == null || Images == null || String.IsNullOrEmpty(info.PreviewId)) return null;
            int x, y;
            if (!Int32.TryParse(Convert.ToString(row.Cells[1].Value),out x)
                || !Int32.TryParse(Convert.ToString(row.Cells[2].Value),out y)) return null;
            if (!info.MatchesImage(x,y)) return null;
            return Images.Annotate(info.PreviewId,sourceTask.WindowWidth,sourceTask.WindowHeight,
                x,y,info.Region,!String.IsNullOrEmpty(info.Key));
        }

        private void UpdatePreview(DataGridViewRow row)
        {
            var cell = row.Cells["Preview"];
            var old = cell.Value as Image;
            using (Image image = RowImage(row))
            {
                Image next = null;
                if (image != null)
                {
                    double ratio = Math.Min(1.0, Math.Min(200.0/image.Width,112.0/image.Height));
                    next = new Bitmap(image,Math.Max(1,(int)(image.Width*ratio)),Math.Max(1,(int)(image.Height*ratio)));
                    ownedImages.Add(next);
                }
                cell.Value = next;
                cell.ToolTipText = next == null ? "没有本地截图" : "单击查看大图，金色轮廓为点击浮动范围";
            }
            if (old != null && ownedImages.Remove(old)) old.Dispose();
        }

        // DataGridView otherwise renders a red error glyph on the blank add-row.
        private sealed class PreviewCell : DataGridViewImageCell
        {
            public override object DefaultNewRowValue { get { return null; } }
        }

        private void InstallEditorPreviews(Func<int,int> scale, bool canPick)
        {
            var preview = new DataGridViewImageColumn {
                CellTemplate = new PreviewCell(), Name = "Preview", HeaderText = "截图", ReadOnly = true, ImageLayout = DataGridViewImageCellLayout.Zoom
            };
            preview.DefaultCellStyle.NullValue = null;
            preview.DefaultCellStyle.Padding = new Padding(2);
            grid.Columns.Add(preview);
            preview.DisplayIndex = 0;
            grid.Columns["ClickRegion"].MinimumWidth = scale(94);
            preview.MinimumWidth = scale(65);
            grid.CellEndEdit += delegate(object sender, DataGridViewCellEventArgs e) {
                if (e.RowIndex >= 0 && (e.ColumnIndex == 1 || e.ColumnIndex == 2)) UpdatePreview(grid.Rows[e.RowIndex]);
            };
            grid.CellMouseEnter += delegate(object sender,DataGridViewCellEventArgs e) {
                grid.Cursor = e.RowIndex >= 0 && (e.ColumnIndex == preview.Index || e.ColumnIndex == 10 || e.ColumnIndex == 11)
                    ? Cursors.Hand : Cursors.Default;
            };
            grid.CellClick += delegate(object sender,DataGridViewCellEventArgs e) {
                if (e.RowIndex < 0 || grid.Rows[e.RowIndex].IsNewRow || e.ColumnIndex < 0) return;
                DataGridViewRow row = grid.Rows[e.RowIndex];
                if (e.ColumnIndex == 11) { checkTabs.SelectedIndex = 2; return; }
                if (e.ColumnIndex == preview.Index)
                {
                    var info = row.Tag as StepChecks;
                    using (Image image = RowImage(row))
                        if (image != null) Captures.Preview(this,image,e.RowIndex+1,info.Region != null);
                }
                else if (e.ColumnIndex == 10 && row == grid.CurrentRow)
                    ShowRangeMenu(row,canPick);
            };
            Disposed += delegate {
                foreach (var image in ownedImages) image.Dispose();
                hints.Dispose();
            };
        }

        private static void RefreshRangeCell(DataGridViewRow row)
        {
            var info = row.Tag as StepChecks;
            if (info == null) return;
            string value = Convert.ToString(row.Cells[9].Value);
            var cell = row.Cells["ClickRegion"];
            cell.Value = !String.IsNullOrEmpty(info.Key) ? "不适用" : info.Region != null ? FormatRegion(info) :
                String.IsNullOrEmpty(value) ? "设置范围 ▾" : value == "0" ? "固定点 ▾" : "±" + value + " px ▾";
            cell.ToolTipText = info.Region != null ? info.Region + "。清除圈定后才能设置单步偏移。" : "单击设置。单步偏移留空时沿用全局设置，0 表示固定点位。";
        }

        private void ShowRangeMenu(DataGridViewRow row, bool canPick)
        {
            if (actionKey.SelectedIndex > 0)
            {
                pickStatusLabel.Text = "按键步骤没有点击浮动范围。";
                return;
            }
            bool click = String.IsNullOrWhiteSpace(Convert.ToString(row.Cells[4].Value))
                && String.IsNullOrWhiteSpace(Convert.ToString(row.Cells[5].Value))
                && String.IsNullOrWhiteSpace(Convert.ToString(row.Cells[7].Value));
            var info = row.Tag as StepChecks;
            bool hasRegion = info != null && info.Region != null;
            var menu = new ContextMenuStrip();
            menu.Items.Add("圈定长方形",null,delegate { RunRangeCommand(() => BeginRegionPick(false)); }).Enabled = click && canPick;
            menu.Items.Add("圈定椭圆",null,delegate { RunRangeCommand(() => BeginRegionPick(true)); }).Enabled = click && canPick;
            menu.Items.Add("清除圈定",null,delegate { RunRangeCommand(ClearClickRegion); }).Enabled = hasRegion;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(hasRegion ? "清除圈定后可设置偏移" : "单步偏移（像素）…",null,
                delegate { RunRangeCommand(() => EditOffset(row)); }).Enabled = !hasRegion;
            menu.Closed += delegate { BeginInvoke(new Action(menu.Dispose)); };
            var rect = grid.GetCellDisplayRectangle(10,row.Index,true);
            menu.Show(grid,rect.Left,rect.Bottom);
        }

        private void RunRangeCommand(Action command)
        {
            try { command(); }
            catch (Exception e) { MessageBox.Show(this,e.Message,"点击浮动范围"); }
        }

        private void EditOffset(DataGridViewRow row)
        {
            using (var dialog = new Form { Text = "单步偏移", Font = Font, StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink })
            {
                var body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(14) };
                dialog.Controls.Add(body);
                int? px = OptionalInteger(row,9,"单步偏移");
                var inherit = new CheckBox { Text = "沿用设置里的点位随机值", AutoSize = true, Checked = !px.HasValue };
                var amount = new NumericUpDown { Minimum = 0, Maximum = 200, Value = px ?? 0, Enabled = px.HasValue };
                inherit.CheckedChanged += delegate { amount.Enabled = !inherit.Checked; };
                body.Controls.Add(inherit);
                body.Controls.Add(new Label { AutoSize = true, Text = "取消勾选后填像素数。0 表示固定点位。\n仅开启拟人操作且没有圈定时生效。" });
                body.Controls.Add(amount);
                var ok = new Button { AutoSize = true, Text = "确定", DialogResult = DialogResult.OK };
                body.Controls.Add(ok);
                dialog.AcceptButton = ok;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                row.Cells[9].Value = inherit.Checked ? null : (object)(int)amount.Value;
                RefreshRangeCell(row);
            }
        }
    }
}

namespace FlowRecorder
{
    using System;
    using System.Drawing;
    using System.Drawing.Imaging;
    using System.IO;
    using System.Linq;
    using System.Windows.Forms;
    using FlowRecorder.Windows;

    // Only local GUIDs are persisted. Never resolve a path supplied by a task pack.
    internal sealed class Captures
    {
        private readonly RunLogger logger;
        internal readonly string DirectoryPath;
        internal Captures(RunLogger log)
        {
            logger = log;
            DirectoryPath = Path.Combine(Path.GetDirectoryName(log.LogPath), "screenshots");
        }

        internal static Rectangle Crop(int width, int height, int x, int y, int w, int h)
        {
            w = Math.Min(w, width);
            h = Math.Min(h, height);
            return new Rectangle(Math.Max(0, Math.Min(x - w/2, width - w)),
                Math.Max(0, Math.Min(y - h/2, height - h)), w, h);
        }

        // The client DC can contain an old render layer. Read the composited screen
        // for both thumbnails and color checks, before the mouse event is forwarded.
        internal static Bitmap VisiblePixels(Window target, Rectangle area)
        {
            if (target == null || area.Width < 1 || area.Height < 1 || (long)area.Width * area.Height > 40000000
                || !new Rectangle(0,0,target.Width,target.Height).Contains(area)) return null;
            Point origin;
            if (!Native.IsReady(target) || !PanelInput.TryGetClientOrigin(target.Handle, out origin)) return null;
            var rect = new Rectangle(origin.X + area.X, origin.Y + area.Y, area.Width, area.Height);
            if (!SystemInformation.VirtualScreen.Contains(rect)) return null;
            foreach (int px in new[] { area.Left, area.Left + area.Width/2, area.Right-1 })
                foreach (int py in new[] { area.Top, area.Top + area.Height/2, area.Bottom-1 })
                {
                    var p = new Native.Point { X = px, Y = py };
                    if (!Native.TryScreenPoint(target, ref p) || p.X != origin.X + px || p.Y != origin.Y + py) return null;
                }
            Bitmap result = null;
            try
            {
                result = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb);
                using (Graphics g = Graphics.FromImage(result))
                    g.CopyFromScreen(rect.Location, Point.Empty, rect.Size, CopyPixelOperation.SourceCopy);
                Point after;
                if (!Native.IsReady(target) || !PanelInput.TryGetClientOrigin(target.Handle, out after) || after != origin) return null;
                var captured = result;
                result = null;
                return captured;
            }
            catch (Exception) { return null; }
            finally { if (result != null) result.Dispose(); }
        }

        internal static Rectangle StepArea(int width, int height, int x, int y, ClickRegion region)
        {
            int w = 320, h = 180;
            if (region != null)
            {
                w = Math.Max(w, 2 * (Math.Max(x-region.X, region.X+region.Width-x) + 12));
                h = Math.Max(h, 2 * (Math.Max(y-region.Y, region.Y+region.Height-y) + 12));
            }
            return Crop(width, height, x, y, w, h);
        }

        internal static Bitmap Grab(Window target, int x, int y, bool full)
        {
            if (target == null) return null;
            return VisiblePixels(target, full ? new Rectangle(0,0,target.Width,target.Height)
                : StepArea(target.Width, target.Height, x, y, null));
        }

        internal string Save(Bitmap image, bool failure)
        {
            if (image == null) return null;
            string id = Guid.NewGuid().ToString("N");
            try
            {
                string dir = Path.Combine(DirectoryPath, failure ? "failures" : "steps");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, failure ? DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + id + ".jpg" : id + ".jpg");
                image.Save(file, ImageFormat.Jpeg);
                if (failure)
                {
                    logger.Write("失败截图", file);
                    foreach (var old in new DirectoryInfo(dir).GetFiles("*.jpg").Where(f => IsFailure(f.Name))
                        .OrderByDescending(f => f.Name).Skip(30)) old.Delete();
                }
                return id;
            }
            catch (Exception error) { logger.Write("截图失败", error.Message); return null; }
        }

        private static bool IsFailure(string name)
        {
            Guid id;
            return name.Length == 56 && Guid.TryParseExact(name.Substring(20,32), "N", out id);
        }

        internal Image Read(string id)
        {
            Guid parsed;
            if (!Guid.TryParseExact(id, "N", out parsed)) return null;
            try
            {
                using (var source = Image.FromFile(Path.Combine(DirectoryPath, "steps", parsed.ToString("N") + ".jpg")))
                    return new Bitmap(source);
            }
            catch (Exception) { return null; }
        }

        internal Image Annotate(string id, int width, int height, int x, int y, ClickRegion region, bool key)
        {
            Image image = Read(id);
            if (image == null || key) return image;
            Rectangle crop = Crop(width, height, x, y, image.Width, image.Height);
            using (Graphics g = Graphics.FromImage(image))
            using (var edge = new Pen(Color.FromArgb(20,33,58), 4))
            using (var dot = new Pen(Color.FromArgb(79,249,214), 2))
            using (var area = new Pen(Color.FromArgb(255,202,56), 3))
            using (var fill = new SolidBrush(Color.FromArgb(45,255,202,56)))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TranslateTransform(-crop.X, -crop.Y);
                if (region != null)
                {
                    Rectangle r = new Rectangle(region.X,region.Y,region.Width-1,region.Height-1);
                    if (region.Ellipse) { g.FillEllipse(fill,r); g.DrawEllipse(edge,r); g.DrawEllipse(area,r); }
                    else { g.FillRectangle(fill,r); g.DrawRectangle(edge,r); g.DrawRectangle(area,r); }
                }
                g.DrawEllipse(edge,x-10,y-10,20,20);
                g.DrawEllipse(dot,x-10,y-10,20,20);
            }
            return image;
        }

        internal static void Preview(IWin32Window owner, Image image, int number, bool hasRegion)
        {
            if (image == null) { MessageBox.Show(owner, "这一步没有本地截图。请在设置中开启步骤截图后录制。"); return; }
            Rectangle work = Screen.FromControl((Control)owner).WorkingArea;
            using (var dialog = new Form { Text = "第 " + number + " 步 · 操作前截图" + (hasRegion ? "   金色轮廓为点击浮动范围" : ""),
                StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(Math.Min(work.Width-60,Math.Max(640,image.Width)), Math.Min(work.Height-100,Math.Max(360,image.Height))),
                BackColor = Color.FromArgb(23,32,54), MinimizeBox = false, KeyPreview = true })
            {
                var picture = new PictureBox { Dock = DockStyle.Fill, Image = image, SizeMode = PictureBoxSizeMode.Zoom, Cursor = Cursors.Hand };
                picture.Click += delegate { dialog.Close(); };
                dialog.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) dialog.Close(); };
                dialog.Controls.Add(picture);
                dialog.ShowDialog(owner);
            }
        }
    }
}
namespace FlowRecorder
{
    using System;
    using System.Drawing;
    using System.Diagnostics;
    using System.IO;
    using System.Windows.Forms;

    internal sealed partial class PanelForm
    {
        private readonly Captures captures;
        private readonly CheckBox captureSteps = new CheckBox { AutoSize = true, Text = "步骤截图" };
        private readonly CheckBox captureFailures = new CheckBox { AutoSize = true, Text = "失败截图" };

        private FlowLayoutPanel CaptureOptions()
        {
            var row = ButtonRow();
            row.WrapContents = true;
            captureSteps.Checked = settings.CaptureSteps;
            captureFailures.Checked = settings.CaptureFailures;
            captureSteps.Margin = captureFailures.Margin = new Padding(0, S(6), S(12), 0);
            captureSteps.CheckedChanged += ChangeCapture;
            captureFailures.CheckedChanged += ChangeCapture;
            row.Controls.Add(captureSteps);
            row.Controls.Add(captureFailures);
            AddButton(row, "打开截图目录", delegate {
                Directory.CreateDirectory(captures.DirectoryPath);
                Process.Start(new ProcessStartInfo(captures.DirectoryPath) { UseShellExecute = true });
            });
            row.Controls.Add(new Label { Text = "仅存本机，分享包不含截图。失败截图保留最近 30 张。", AutoSize = true,
                ForeColor = MutedInk, Margin = new Padding(0,S(7),0,0) });
            return row;
        }

        private void ChangeCapture(object sender, EventArgs args)
        {
            if (syncingSettings) return;
            bool oldSteps = settings.CaptureSteps, oldFailures = settings.CaptureFailures;
            settings.CaptureSteps = captureSteps.Checked;
            settings.CaptureFailures = captureFailures.Checked;
            try { settingsStore.Save(settings); }
            catch (Exception error)
            {
                syncingSettings = true;
                captureSteps.Checked = settings.CaptureSteps = oldSteps;
                captureFailures.Checked = settings.CaptureFailures = oldFailures;
                syncingSettings = false;
                ShowError(error.Message);
            }
        }

        private void SaveFailure()
        {
            if (!settings.CaptureFailures) return;
            using (var frame = Captures.Grab(target, 0, 0, true))
                if (captures.Save(frame, true) == null) logger.Write("失败截图", "未获得目标窗口画面");
        }
    }
}

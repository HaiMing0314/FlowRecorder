namespace FlowRecorder
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Web.Script.Serialization;
    using System.Windows.Forms;
    using FlowRecorder.Windows;

    public sealed class TaskPackage
    {
        public string Format { get; set; }
        public int Version { get; set; }
        public string Executable { get; set; }
        public List<TaskDefinition> Tasks { get; set; }

        internal void Validate()
        {
            if (Format != "FlowRecorder" || (Version < 1 || Version > 4))
                throw new InvalidDataException("无法识别任务包版本，请检查文件或更新 FlowRecorder。");
            if (String.IsNullOrWhiteSpace(Executable) || Executable.Length > 255
                || Executable.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || !Executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("任务包缺少有效的程序文件名。");
            if (Tasks == null || Tasks.Count == 0) throw new InvalidDataException("任务包为空。");
            foreach (var task in Tasks)
            {
                if (task == null || task.WindowWidth > 65535 || task.WindowHeight > 65535 || task.WindowDpi > 4096)
                    throw new InvalidDataException("任务或窗口参数无效。");
                task.Validate();
                if (Version < 4 && task.Steps.Any(s => !String.IsNullOrEmpty(s.Key) || s.AlternativeTarget.HasValue || s.NextTarget.HasValue))
                    throw new InvalidDataException("按键或条件分支需要第 4 版任务包。");
                if (Version < 3 && task.Steps.Any(s => s.SkipIfAbsent || s.Alternative != null))
                    throw new InvalidDataException("备选画面与可选步骤需要第 3 版任务包。");
                if (Version == 1 && task.Steps.Any(s => s.RightClick)) throw new InvalidDataException("右键任务需要第 2 版任务包。");
            }
        }

        public void Save(string path)
        {
            Validate();
            var portable = new TaskPackage { Format = Format, Version = Version, Executable = Executable,
                Tasks = Tasks.ConvertAll(t => {
                    var copy = t.Copy(t.Name);
                    copy.Enabled = t.Enabled;
                    foreach (Step step in copy.Steps) step.PreviewId = null;
                    return copy;
                }) };
            string json = new JavaScriptSerializer().Serialize(portable);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static TaskPackage Load(string path)
        {
            if (new FileInfo(path).Length > 8 * 1024 * 1024)
                throw new InvalidDataException("任务包超过 8 MB，请分批导出。");
            TaskPackage pack;
            try
            {
                pack = new JavaScriptSerializer { RecursionLimit = 16 }
                    .Deserialize<TaskPackage>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (ArgumentException) { throw new InvalidDataException("任务包 JSON 无效或过大。"); }
            if (pack == null) throw new InvalidDataException("读取不到任务包。");
            pack.Validate();
            foreach (var task in pack.Tasks)
                foreach (var step in task.Steps) step.PreviewId = null;
            return pack;
        }

        public static bool CanScale(TaskDefinition t, int w, int h)
        {
            return w >= 4 && h >= 4 && Math.Abs((double)w * t.WindowHeight / ((double)h * t.WindowWidth) - 1) <= 0.005;
        }

        private static int Pixel(int x, double ratio, int limit)
        {
            return Math.Min(limit - 1, (int)Math.Floor((x + 0.5) * ratio));
        }

        private static void ScaleCheck(ScreenCheck c, double sx, double sy, int w, int h)
        {
            if (c == null) return;
            c.X = Pixel(c.X, sx, w);
            c.Y = Pixel(c.Y, sy, h);
            c.Size = Math.Max(4, Math.Min(Math.Min(120, Math.Min(w,h)), (int)Math.Round(c.Size * Math.Min(sx,sy))));
            int half = c.Size / 2;
            c.X = Math.Max(half, Math.Min(w - c.Size + half, c.X));
            c.Y = Math.Max(half, Math.Min(h - c.Size + half, c.Y));
        }

        public static TaskDefinition Adapt(TaskDefinition source, int w, int h, uint dpi)
        {
            source.Validate();
            if (!CanScale(source, w, h))
                throw new InvalidDataException("窗口宽高比不同，请先调整为接近原比例的窗口，或重录任务。");
            var t = source.Copy(source.Name);
            double sx = (double)w / t.WindowWidth, sy = (double)h / t.WindowHeight;
            ScaleCheck(t.StartCheck, sx, sy, w, h);
            foreach (var s in t.Steps)
            {
                if (w != t.WindowWidth || h != t.WindowHeight) s.PreviewId = null;
                s.X = Pixel(s.X, sx, w);
                s.Y = Pixel(s.Y, sy, h);
                if (s.IsDrag)
                {
                    s.X2 = Pixel(s.X2.Value, sx, w);
                    s.Y2 = Pixel(s.Y2.Value, sy, h);
                }
                var r = s.Region;
                if (r != null)
                {
                    r.Width = Math.Max(2, (int)Math.Round(r.Width * sx));
                    r.Height = Math.Max(2, (int)Math.Round(r.Height * sy));
                    r.X = Math.Min(w - r.Width, (int)Math.Round(r.X * sx));
                    r.Y = Math.Min(h - r.Height, (int)Math.Round(r.Y * sy));
                }
                ScaleCheck(s.PreCheck, sx, sy, w, h);
                ScaleCheck(s.Alternative, sx, sy, w, h);
                ScaleCheck(s.Check, sx, sy, w, h);
            }
            t.WindowWidth = w;
            t.WindowHeight = h;
            t.WindowDpi = dpi;
            t.Validate();
            return t;
        }

        public static List<TaskDefinition> Merge(List<TaskDefinition> existing, List<TaskDefinition> additions)
        {
            var updated = new List<TaskDefinition>(existing);
            var names = new HashSet<string>(existing.Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var t in additions)
            {
                t.Validate();
                string name = t.Name;
                for (int i = 2; !names.Add(name); i++)
                {
                    string suffix = " (" + i + ")";
                    int n = Math.Min(t.Name.Length, 80 - suffix.Length);
                    if (Char.IsHighSurrogate(t.Name[n-1])) n--;
                    name = t.Name.Substring(0, n) + suffix;
                }
                updated.Add(t.Copy(name));
            }
            return updated;
        }
    }

    internal sealed partial class PanelForm
    {
        private readonly Button importTasks, exportTasks, adaptTask;
        private const string PackageFilter = "FlowRecorder 任务包 (*.flow.json)|*.flow.json|JSON 文件 (*.json)|*.json";

        private void ExportMenu()
        {
            if (Busy) return;
            var menu = new ContextMenuStrip();
            menu.Items.Add("选中任务", null, delegate { Guard(() => ExportTasks(new List<TaskDefinition> { Selected })); }).Enabled = Selected != null;
            menu.Items.Add("已启用任务", null, delegate { Guard(() => ExportTasks(tasks.Where(t => t.Enabled).ToList())); }).Enabled = tasks.Any(t => t.Enabled);
            menu.Items.Add("当前程序全部任务", null, delegate { Guard(() => ExportTasks(tasks)); });
            menu.Closed += delegate { BeginInvoke(new Action(menu.Dispose)); };
            menu.Show(exportTasks, 0, exportTasks.Height);
        }

        private void ExportTasks(List<TaskDefinition> selection)
        {
            if (Busy) return;
            using (var dialog = new SaveFileDialog { Filter = PackageFilter, DefaultExt = "flow.json",
                FileName = program + ".flow.json", Title = "导出 " + selection.Count + " 个任务（包含名称和备注）" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                new TaskPackage { Format = "FlowRecorder", Version = selection.Any(t => t.Steps.Any(s => !String.IsNullOrEmpty(s.Key) || s.AlternativeTarget.HasValue || s.NextTarget.HasValue)) ? 4
                    : selection.Any(t => t.Steps.Any(s => s.SkipIfAbsent || s.Alternative != null)) ? 3
                    : selection.Any(t => t.Steps.Any(s => s.RightClick)) ? 2 : 1,
                    Executable = Path.GetFileName(program.Executable), Tasks = selection }.Save(dialog.FileName);
                ShowStatus("已导出 " + selection.Count + " 个任务到 " + dialog.FileName);
            }
        }

        private string LayoutAdvice(TaskDefinition t, Window win)
        {
            if (win == null) return "未找到可用窗口。打开游戏后点「校准窗口」，优先使用原尺寸。";
            var info = "当前内容区 " + FormatSize(win.Width, win.Height, win.Dpi) + "。";
            if (win.Dpi != t.WindowDpi)
                info += String.Format(" 建议在 Windows 显示设置中使用 {0:0.#}% 缩放。", t.WindowDpi * 100.0 / 96);
            var bounds = Screen.FromHandle(win.Handle).Bounds;
            int outerW, outerH;
            if (Native.RequiredOuterSize(win, t.WindowWidth, t.WindowHeight, out outerW, out outerH)
                && (bounds.Width < outerW || bounds.Height < outerH))
                info += String.Format(" 当前屏幕 {0}×{1} 放不下窗口，建议使用至少 {2}×{3} 的显示分辨率（含边框）。",
                    bounds.Width, bounds.Height, outerW, outerH);
            return info;
        }

        private void ImportTasks()
        {
            if (Busy) return;
            TaskPackage pack;
            using (var dialog = new OpenFileDialog { Filter = PackageFilter, Title = "导入到 " + program })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                pack = TaskPackage.Load(dialog.FileName);
            }
            string exe = Path.GetFileName(program.Executable);
            if (!String.Equals(pack.Executable, exe, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("任务包属于 " + pack.Executable + "，当前为 " + exe + "。请先拾取对应游戏窗口。");
            string reason;
            Window win = ResolveGameWindow(out reason);
            if (win != null && (!Native.IsVisibleWindow(win) || win.Dpi == 0)) win = null;
            var layouts = pack.Tasks.GroupBy(t => new { t.WindowWidth, t.WindowHeight, t.WindowDpi }).Select(g => g.First()).ToList();
            var first = layouts.OrderByDescending(t => (long)t.WindowWidth * t.WindowHeight).First();
            string advice = layouts.Count == 1 ? LayoutAdvice(first, win)
                : "包含多种录制尺寸。请逐个校准，需要换算时选中任务点「适配窗口」。";
            if (pack.Tasks.Any(t => t.Steps.Any(s => !String.IsNullOrEmpty(s.Key)))) advice += " 此包包含键盘操作，请先核对各步按键。";
            bool differs = win != null && layouts.Count == 1
                && (win.Width != first.WindowWidth || win.Height != first.WindowHeight || win.Dpi != first.WindowDpi);
            bool offer = differs && TaskPackage.CanScale(first, win.Width, win.Height);
            if (differs && !offer) advice += " 宽高比差异超过 0.5%，请先调整窗口比例。";
            DialogResult answer;
            using (var preview = new Form { Text = "导入到「" + program + "」 · " + exe + " · " + pack.Tasks.Count + " 个任务",
                StartPosition = FormStartPosition.CenterParent, Font = Font, MinimizeBox = false, MaximizeBox = false,
                ClientSize = new Size(S(580), S(350)), MinimumSize = new Size(S(500), S(340)) })
            {
                var layout = Stack(SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize, SizeType.AutoSize);
                layout.Padding = new Padding(S(12));
                preview.Controls.Add(layout);
                layout.Controls.Add(new Label { AutoSize = true, Dock = DockStyle.Fill, Text = advice, MaximumSize = new Size(S(450),0) }, 0, 0);
                var list = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false };
                foreach (var t in pack.Tasks)
                    list.Items.Add(String.Format("{0}  ·  {1} 步 × {2} 轮  ·  {3}",
                        t.Name.Replace("\r"," ").Replace("\n"," "), t.Steps.Count, t.Rounds, FormatSize(t.WindowWidth,t.WindowHeight,t.WindowDpi)));
                layout.Controls.Add(list, 0, 1);
                layout.Controls.Add(new Label { AutoSize = true, Dock = DockStyle.Fill, MaximumSize = new Size(S(450),0),
                    Text = "推荐保留原尺寸，校准或回放时会尝试调整游戏窗口。\n导入后默认停用，同名任务另存。"
                        + (offer ? "换算可能有偏差，请核对按钮和取色。" : "") }, 0, 2);
                var actions = ButtonRow();
                layout.Controls.Add(actions, 0, 3);
                preview.AcceptButton = AddButton(actions, "保留原尺寸导入", () => preview.DialogResult = DialogResult.Yes, Blue);
                if (offer) AddButton(actions, "换算到当前窗口", () => preview.DialogResult = DialogResult.No);
                preview.CancelButton = AddButton(actions, "取消", () => preview.DialogResult = DialogResult.Cancel);
                answer = preview.ShowDialog(this);
            }
            if (answer != DialogResult.Yes && answer != DialogResult.No) return;
            var additions = answer == DialogResult.No
                ? pack.Tasks.ConvertAll(t => TaskPackage.Adapt(t, win.Width, win.Height, win.Dpi)) : pack.Tasks;
            SaveTaskList(TaskPackage.Merge(tasks, additions), tasks.Count, "已导入 " + additions.Count + " 个任务。请先校准窗口、测试步骤，再勾选启用。");
        }

        private void AdaptTask()
        {
            if (Busy || Selected == null) return;
            Window win = GetTargetWindow();
            if (win == null) return;
            var t = Selected;
            if (t.WindowWidth == win.Width && t.WindowHeight == win.Height && t.WindowDpi == win.Dpi)
            {
                ShowStatus("当前内容区和 DPI 与录制一致，无需换算。");
                return;
            }
            string info = "原尺寸 " + FormatSize(t.WindowWidth,t.WindowHeight,t.WindowDpi) + "。建议先点「校准窗口」。\n" + LayoutAdvice(t, win);
            if (!TaskPackage.CanScale(t, win.Width, win.Height))
            {
                MessageBox.Show(this, info + "\n宽高比差异超过 0.5%，请先调到接近原比例的窗口。", "无法直接换算");
                return;
            }
            if (MessageBox.Show(this, info + "\n\n不调整显示设置，按当前窗口生成换算副本？请重新检查按钮位置和取色。",
                "适配窗口", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            var adapted = TaskPackage.Adapt(t, win.Width, win.Height, win.Dpi);
            SaveTaskList(TaskPackage.Merge(tasks, new List<TaskDefinition> { adapted }), tasks.Count, "已生成停用的换算副本，原任务保持不变。");
        }
    }
}

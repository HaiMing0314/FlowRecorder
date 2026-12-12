namespace FlowRecorder
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Web.Script.Serialization;

    public sealed class ScreenCheck
    {
        public bool Enabled { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Size { get; set; }
        public int Color { get; set; }
        public int Tolerance { get; set; }
        public int TimeoutMs { get; set; }

        public const int DefaultSize = 24;

        public ScreenCheck()
        {
            Size = DefaultSize;
            Tolerance = 12;
            TimeoutMs = 10000;
        }

        public ScreenCheck Copy()
        {
            return (ScreenCheck)MemberwiseClone();
        }

        internal bool FitLegacyRegion(int width, int height)
        {
            if (!Enabled || Size < 4 || Size > 120
                || X < 0 || X >= width || Y < 0 || Y >= height || Size > width || Size > height)
                return false;

            int half = Size / 2;
            int x = Math.Max(half, Math.Min(X, width - Size + half));
            int y = Math.Max(half, Math.Min(Y, height - Size + half));
            if (x == X && y == Y) return false;
            X = x;
            Y = y;
            return true;
        }

        public void Validate(int width, int height)
        {
            if (!Enabled) return;
            if (X < 0 || X >= width || Y < 0 || Y >= height)
                throw new InvalidDataException("校验区域超出窗口内容区。");
            if (Size < 4 || Size > 120)
                throw new InvalidDataException("校验区域边长需要在 4 到 120 像素之间。");
            int half = Size / 2;
            if (X - half < 0 || Y - half < 0 || X - half > width - Size || Y - half > height - Size)
                throw new InvalidDataException("校验区域（含边长范围）超出窗口内容区。");
            if (Tolerance < 0 || Tolerance > 255)
                throw new InvalidDataException("校验容差需要在 0 到 255 之间。");
            if (TimeoutMs < 0 || TimeoutMs > TaskDefinition.MaxWait)
                throw new InvalidDataException("校验超时需要在 0 到 600000 毫秒之间。");
            if (Color < 0 || Color > 0xFFFFFF)
                throw new InvalidDataException("校验期望色需要是 RRGGBB 形式的十六进制颜色。");
        }
    }

    public sealed class ClickRegion
    {
        public bool Ellipse { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }

        internal ClickRegion Copy() { return (ClickRegion)MemberwiseClone(); }

        internal bool Fits(int width, int height)
        {
            return Width >= 2 && Height >= 2 && X >= 0 && Y >= 0
                && Width <= width && Height <= height && X <= width - Width && Y <= height - Height;
        }

        internal bool Contains(int x, int y)
        {
            if (x < X || y < Y || x - X >= Width || y - Y >= Height) return false;
            if (!Ellipse) return true;
            double dx = (2.0 * (x - X) + 1) / Width - 1;
            double dy = (2.0 * (y - Y) + 1) / Height - 1;
            return dx * dx + dy * dy <= 1.0;
        }

        public override string ToString()
        {
            return String.Format("{0} {1}×{2}", Ellipse ? "椭圆" : "长方形", Width, Height);
        }
    }

    public sealed class Step
    {
        public string Name { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int? X2 { get; set; }
        public int? Y2 { get; set; }
        public int? DragMs { get; set; }
        public string PreviewId { get; set; }
        public bool RightClick { get; set; }
        public string Key { get; set; }
        public int? AlternativeTarget { get; set; }
        public int? NextTarget { get; set; }
        public static readonly string[] ControlKeys = { "Tab", "Enter", "Esc", "Space", "Left", "Up", "Right", "Down", "F1", "F2", "F3", "F4" };
        private static readonly int[] KeyCodes = { 9, 13, 27, 32, 37, 38, 39, 40, 112, 113, 114, 115 };
        internal static int Code(string key)
        {
            int index = Array.IndexOf(ControlKeys, key);
            return index < 0 ? 0 : KeyCodes[index];
        }
        public int? WheelDelta { get; set; }
        public int? WaitMs { get; set; }
        public bool Confirm { get; set; }
        public int? JitterPx { get; set; }
        public ClickRegion Region { get; set; }
        public ScreenCheck PreCheck { get; set; }
        public ScreenCheck Alternative { get; set; }
        public bool SkipIfAbsent { get; set; }
        public ScreenCheck Check { get; set; }

        [ScriptIgnore]
        public bool IsDrag { get { return X2.HasValue && Y2.HasValue; } }
        [ScriptIgnore]
        public bool IsWheel { get { return WheelDelta.HasValue && WheelDelta.Value != 0; } }
    }

    public sealed class TaskDefinition
    {
        internal const int LegacyWidth = 1948;
        internal const int LegacyHeight = 1095;
        internal const int LegacyDpi = 144;
        public const int MaxWait = 600000;
        public const int MaxDrag = 5000;
        public const int MaxRetry = 20;
        public const int MaxRuns = 100;
        public string Name { get; set; }
        public string Notes { get; set; }
        public bool Enabled { get; set; }
        public int StartMs { get; set; }
        public int IntervalMs { get; set; }
        public int Rounds { get; set; }
        public int RoundMs { get; set; }
        public bool ReturnsHome { get; set; }
        public ScreenCheck StartCheck { get; set; }
        public int RetryLimit { get; set; }
        public string OnFailure { get; set; }
        public int LoopStart { get; set; }
        public int LoopEnd { get; set; }
        public int LoopRuns { get; set; }
        public int LoopIntervalMs { get; set; }
        public int WindowWidth { get; set; }
        public int WindowHeight { get; set; }
        public uint WindowDpi { get; set; }
        public List<Step> Steps { get; set; }

        public TaskDefinition()
        {
            Name = "新任务";
            Notes = "";
            Enabled = true;
            StartMs = 5000;
            IntervalMs = 3000;
            Rounds = 1;
            RoundMs = 5000;
            RetryLimit = 3;
            OnFailure = "stop";
            LoopStart = LoopEnd = LoopRuns = 1;
            LoopIntervalMs = 3000;
            WindowWidth = LegacyWidth;
            WindowHeight = LegacyHeight;
            WindowDpi = LegacyDpi;
            Steps = new List<Step>();
        }

        public void Validate()
        {
            if (WindowWidth < 1 || WindowHeight < 1 || WindowDpi == 0)
                throw new InvalidDataException("任务的窗口尺寸或 DPI 无效。");
            if (String.IsNullOrWhiteSpace(Name) || Name.Length > 80)
                throw new InvalidDataException("任务名需要 1 到 80 个字符。");
            if (Rounds < 1 || Rounds > MaxRuns)
                throw new InvalidDataException("执行轮数需要在 1 到 100 之间。");
            if (RetryLimit < 0 || RetryLimit > MaxRetry)
                throw new InvalidDataException("重试次数需要在 0 到 20 之间。");
            if (OnFailure != "stop" && OnFailure != "restart" && OnFailure != "skip")
                throw new InvalidDataException("失败处理方式无效。");
            ValidateWait(StartMs);
            ValidateWait(IntervalMs);
            ValidateWait(RoundMs);
            if (StartCheck != null) StartCheck.Validate(WindowWidth, WindowHeight);
            if (Steps == null || Steps.Count == 0)
                throw new InvalidDataException("请至少添加一个步骤。");
            if (LoopRuns < 1 || LoopRuns > MaxRuns)
                throw new InvalidDataException("步骤循环次数需要在 1 到 100 之间。");
            if (LoopRuns > 1 && (LoopStart < 1 || LoopStart > LoopEnd || LoopEnd > Steps.Count))
                throw new InvalidDataException("请填写有效的循环起止步骤，起点不能晚于终点。");
            ValidateWait(LoopIntervalMs);
            for (int stepIndex = 0; stepIndex < Steps.Count; stepIndex++)
            {
                Step step = Steps[stepIndex];
                if (step == null || step.X < 0 || step.X >= WindowWidth || step.Y < 0 || step.Y >= WindowHeight)
                    throw new InvalidDataException("步骤坐标超出窗口内容区。");
                if (!String.IsNullOrEmpty(step.Key) && (Step.Code(step.Key) == 0 || step.IsDrag || step.IsWheel || step.RightClick || step.Region != null))
                    throw new InvalidDataException(String.Format("第 {0} 步按键无效或同时指定了鼠标操作。", stepIndex + 1));
                if (step.AlternativeTarget.HasValue && (step.Alternative == null || !step.Alternative.Enabled))
                    throw new InvalidDataException(String.Format("第 {0} 步需启用「操作前 · 另一种画面」才能设置备选跳转。", stepIndex + 1));
                foreach (int? dest in new[] { step.NextTarget, step.AlternativeTarget })
                    if (dest.HasValue && dest != 0 && (dest <= stepIndex + 1 || dest > Steps.Count))
                        throw new InvalidDataException(String.Format("第 {0} 步只能跳到后面的有效步骤，或填 0 结束本轮。", stepIndex + 1));
                if (step.Name != null && step.Name.Length > 80)
                    throw new InvalidDataException("步骤名称不能超过 80 个字符。");
                if (step.X2.HasValue != step.Y2.HasValue)
                    throw new InvalidDataException("拖拽步骤需要同时填写终点 X 和终点 Y。");
                if (step.IsDrag && (step.X2.Value < 0 || step.X2.Value >= WindowWidth || step.Y2.Value < 0 || step.Y2.Value >= WindowHeight))
                    throw new InvalidDataException("拖拽终点超出窗口内容区。");
                if (step.DragMs.HasValue && (step.DragMs.Value < 0 || step.DragMs.Value > MaxDrag))
                    throw new InvalidDataException("拖动时长需要在 0 到 5000 毫秒之间。");
                if (step.WheelDelta.HasValue)
                {
                    if (step.WheelDelta.Value == 0)
                        throw new InvalidDataException("滚轮增量不能为 0（正数向上，负数向下，通常每格为 120）。");
                    if (step.WheelDelta.Value < -12000 || step.WheelDelta.Value > 12000)
                        throw new InvalidDataException("滚轮增量需要在 -12000 到 12000 之间。");
                }
                if (step.RightClick && (step.IsDrag || step.IsWheel))
                    throw new InvalidDataException("右键单击不能同时设置拖拽或滚轮。");
                if (step.IsDrag && step.IsWheel)
                    throw new InvalidDataException("同一步不能同时设置拖拽和滚轮。");
                if (step.Region != null && (step.IsDrag || step.IsWheel || !step.Region.Fits(WindowWidth, WindowHeight)))
                    throw new InvalidDataException(String.Format("第 {0} 步的点击浮动范围无效。请在窗口内容区内为点击步骤圈定范围。", stepIndex + 1));
                if (step.WaitMs.HasValue) ValidateWait(step.WaitMs.Value);
                if (step.JitterPx.HasValue && (step.JitterPx.Value < 0 || step.JitterPx.Value > 200))
                    throw new InvalidDataException("步骤随机范围需要在 0 到 200 像素之间。");
                if ((step.SkipIfAbsent || (step.Alternative != null && step.Alternative.Enabled))
                    && (step.PreCheck == null || !step.PreCheck.Enabled))
                    throw new InvalidDataException(String.Format("第 {0} 步使用备选画面或超时跳过时，请先启用「操作前 · 等画面」。", stepIndex + 1));
                if (step.Alternative != null) step.Alternative.Validate(WindowWidth, WindowHeight);
                if (step.PreCheck != null) step.PreCheck.Validate(WindowWidth, WindowHeight);
                if (step.Check != null) step.Check.Validate(WindowWidth, WindowHeight);
            }
        }

        internal TaskDefinition Copy(string name)
        {
            var duplicate = (TaskDefinition)MemberwiseClone();
            duplicate.Name = name;
            duplicate.Enabled = false;
            duplicate.StartCheck = StartCheck == null ? null : StartCheck.Copy();
            duplicate.Steps = Steps.ConvertAll(step => new Step {
                Name = step.Name,
                X = step.X, Y = step.Y, X2 = step.X2, Y2 = step.Y2, DragMs = step.DragMs,
                PreviewId = step.PreviewId, Key = step.Key, AlternativeTarget = step.AlternativeTarget, NextTarget = step.NextTarget,
                RightClick = step.RightClick, WheelDelta = step.WheelDelta,
                WaitMs = step.WaitMs, Confirm = step.Confirm, JitterPx = step.JitterPx,
                Region = step.Region == null ? null : step.Region.Copy(),
                SkipIfAbsent = step.SkipIfAbsent, Alternative = step.Alternative == null ? null : step.Alternative.Copy(),
                PreCheck = step.PreCheck == null ? null : step.PreCheck.Copy(),
                Check = step.Check == null ? null : step.Check.Copy()
            });
            return duplicate;
        }

        private static void ValidateWait(int wait)
        {
            if (wait < 0 || wait > MaxWait)
                throw new InvalidDataException("等待时间需要在 0 到 600000 毫秒之间。");
        }

        public override string ToString()
        {
            return Enabled ? Name : Name + "（已停用）";
        }
    }

    internal static class RecorderStorage
    {
        public static string PrepareDirectory(string localData)
        {
            string root = Path.GetFullPath(localData);
            string destination = Path.Combine(root, "FlowRecorder");
            string legacy = Path.Combine(root, "TDJ-TaskPanel");
            if (Directory.Exists(destination) || !Directory.Exists(legacy)) return destination;

            string staging = Path.Combine(root, "FlowRecorder.migration-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                CopyFiles(legacy, staging, "settings.json", "tasks.json", "tasks.json.bak", "run.log", "run.log.1");
                string legacyPrograms = Path.Combine(legacy, "programs");
                if (Directory.Exists(legacyPrograms))
                {
                    foreach (string source in Directory.GetDirectories(legacyPrograms))
                    {
                        string id = Path.GetFileName(source);
                        Guid parsed;
                        if (!Guid.TryParseExact(id, "N", out parsed)) continue;
                        string target = Path.Combine(staging, "programs", id);
                        Directory.CreateDirectory(target);
                        CopyFiles(source, target, "tasks.json", "tasks.json.bak");
                    }
                }
                Directory.Move(staging, destination);
                return destination;
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }

        private static void CopyFiles(string source, string target, params string[] names)
        {
            foreach (string name in names)
            {
                string path = Path.Combine(source, name);
                if (File.Exists(path)) File.Copy(path, Path.Combine(target, name));
            }
        }
    }

    internal sealed class TaskStore
    {
        private readonly string path;

        private readonly JavaScriptSerializer json = new JavaScriptSerializer();

        public string Notice { get; private set; }

        public TaskStore(string path)
        {
            this.path = path;

        }

        internal bool HasLegacyTasks { get { return File.Exists(path) || File.Exists(path + ".bak"); } }

        public TaskStore ForProgram(ProgramProfile program)
        {
            if (program.Id == ProgramProfile.LegacyId) return this;
            return new TaskStore(Path.Combine(Path.GetDirectoryName(path), "programs", program.Id, "tasks.json"));
        }

        public List<TaskDefinition> Load()
        {
            Notice = null;
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return new List<TaskDefinition>();
            try
            {
                return Read(path);
            }
            catch (Exception)
            {
                string backup = path + ".bak";
                if (File.Exists(backup))
                {
                    try
                    {
                        var restored = Read(backup);
                        File.Copy(backup, path, true);
                        Notice = "任务文件损坏，已从上一次的备份恢复。" + Notice;
                        return restored;
                    }
                    catch (Exception) { }
                }
                string aside = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                try { File.Move(path, aside); }
                catch (IOException) { aside = null; }
                Notice = aside == null
                    ? "任务文件无法读取，请检查 " + path + "。"
                    : "任务文件无法读取，已另存为 " + Path.GetFileName(aside) + "，并从空列表开始。";
                return new List<TaskDefinition>();
            }
        }

        private List<TaskDefinition> Read(string file)
        {
            var loaded = json.Deserialize<List<TaskDefinition>>(File.ReadAllText(file, Encoding.UTF8));
            if (loaded == null) throw new InvalidDataException("任务文件格式无效。");
            var tasksToReview = new List<string>();
            foreach (TaskDefinition task in loaded)
            {
                if (task == null) throw new InvalidDataException("任务文件中存在空任务。");
                bool adjusted = task.StartCheck != null && task.StartCheck.FitLegacyRegion(task.WindowWidth, task.WindowHeight);
                if (task.Steps != null)
                {
                    foreach (Step step in task.Steps)
                    {
                        if (step == null) continue;
                        adjusted |= step.PreCheck != null && step.PreCheck.FitLegacyRegion(task.WindowWidth, task.WindowHeight);
                        adjusted |= step.Check != null && step.Check.FitLegacyRegion(task.WindowWidth, task.WindowHeight);
                    }
                }
                task.Validate();
                if (!adjusted) continue;
                task.Enabled = false;
                tasksToReview.Add(task.Name);
            }
            if (tasksToReview.Count > 0)
                Notice = "已调整旧任务的贴边取色区域并停用相关任务。请重新取色后启用：" + String.Join("、", tasksToReview);
            return loaded;
        }

        public void Save(List<TaskDefinition> tasks)
        {
            foreach (TaskDefinition task in tasks) task.Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json.Serialize(tasks), new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
                else File.Move(temp, path);
                try { File.Copy(path, path + ".bak", true); }
                catch (IOException) { }
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }

    public sealed class ProgramProfile
    {
        internal const string LegacyId = "tdj";
        public string Id { get; set; }
        public string Executable { get; set; }
        public string Launcher { get; set; }
        public bool ExplicitLauncher { get; set; }
        [ScriptIgnore]
        public string LaunchPath { get { return String.IsNullOrWhiteSpace(Launcher) ? Executable : Launcher; } }
        public string WindowTitle { get; set; }
        public int WindowWidth { get; set; }
        public int WindowHeight { get; set; }
        public uint WindowDpi { get; set; }

        public override string ToString()
        {
            if (String.IsNullOrEmpty(Executable)) return "请选择程序";
            if (Id == LegacyId) return "天地劫";
            return Path.GetFileNameWithoutExtension(Executable);
        }
    }

    public sealed class PanelSettings
    {
        // Only used when importing the original single-program configuration.
        private static readonly string LegacyGameExe = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "TDJ", "client", "TDJ.exe");
        private const string LegacyLauncherSuffix = @"\Program Files\PGLauncher\PGLauncher.exe";
        public const int DefaultPointJitterPx = 4;
        public const int MaxPointJitterPx = 20;
        public const int DefaultTimeJitterPct = 15;
        public const int MaxTimeJitterPct = 50;

        public string GameExe { get; set; }
        public string LauncherExe { get; set; }
        public string ActiveProgramId { get; set; }
        public List<ProgramProfile> Programs { get; set; }
        public bool ShowOverlay { get; set; }
        public bool CaptureSteps { get; set; }
        public bool CaptureFailures { get; set; }
        public bool Humanize { get; set; }
        public int PointJitterPx { get; set; }
        public int TimeJitterPct { get; set; }
        public bool HumanMotion { get; set; }
        public bool OccasionalPause { get; set; }
        public bool ShuffleQueue { get; set; }

        public PanelSettings()
        {
            GameExe = null;
            LauncherExe = null;
            ShowOverlay = true;
            Humanize = true;
            PointJitterPx = DefaultPointJitterPx;
            TimeJitterPct = DefaultTimeJitterPct;
            HumanMotion = true;
            OccasionalPause = true;
            ShuffleQueue = false;
        }

        public void Normalize()
        {
            if (String.IsNullOrWhiteSpace(GameExe)) GameExe = null;
            else GameExe = GameExe.Trim();
            if (String.IsNullOrWhiteSpace(LauncherExe)) LauncherExe = null;
            else LauncherExe = LauncherExe.Trim();
            if (PointJitterPx < 0) PointJitterPx = 0;
            if (PointJitterPx > MaxPointJitterPx) PointJitterPx = MaxPointJitterPx;
            if (TimeJitterPct < 0) TimeJitterPct = 0;
            if (TimeJitterPct > MaxTimeJitterPct) TimeJitterPct = MaxTimeJitterPct;
        }

        internal void InitializePrograms(bool hasLegacyTasks)
        {
            if (Programs == null) Programs = new List<ProgramProfile>();
            Programs.RemoveAll(delegate(ProgramProfile program)
            {
                Guid id;
                return program == null || String.IsNullOrWhiteSpace(program.Executable)
                    || (program.Id != ProgramProfile.LegacyId && !Guid.TryParseExact(program.Id, "N", out id));
            });

            ProgramProfile legacy = Programs.Find(program => program.Id == ProgramProfile.LegacyId);
            if (legacy == null && hasLegacyTasks)
            {
                legacy = new ProgramProfile {
                    Id = ProgramProfile.LegacyId, Executable = String.IsNullOrWhiteSpace(GameExe) ? LegacyGameExe : GameExe, Launcher = LauncherExe,
                    WindowWidth = TaskDefinition.LegacyWidth, WindowHeight = TaskDefinition.LegacyHeight, WindowDpi = TaskDefinition.LegacyDpi
                };
                Programs.Insert(0, legacy);
            }
            foreach (ProgramProfile item in Programs)
                if (String.Equals(item.Executable, item.Launcher, StringComparison.OrdinalIgnoreCase)
                    || (item.Id == ProgramProfile.LegacyId && !item.ExplicitLauncher
                        && item.Launcher != null && item.Launcher.EndsWith(LegacyLauncherSuffix, StringComparison.OrdinalIgnoreCase)))
                    item.Launcher = null;
            if (!Programs.Exists(program => program.Id == ActiveProgramId))
                ActiveProgramId = Programs.Count == 0 ? null : Programs[0].Id;
        }

        internal ProgramProfile FindOrAddProgram(string executable)
        {
            executable = Path.GetFullPath(executable);
            ProgramProfile found = Programs.Find(program => String.Equals(program.Executable, executable, StringComparison.OrdinalIgnoreCase));
            if (found != null) return found;
            var added = new ProgramProfile { Id = Guid.NewGuid().ToString("N"), Executable = executable };
            Programs.Add(added);
            return added;
        }
    }

    internal sealed class Humanizer
    {
        private readonly Random rng = new Random();
        private readonly PanelSettings settings;

        public Humanizer(PanelSettings settings)
        {
            this.settings = settings;
        }

        public bool Enabled { get { return settings != null && settings.Humanize; } }
        public bool MotionEnabled { get { return Enabled && settings.HumanMotion; } }

        public int JitterWait(int ms)
        {
            if (!Enabled || ms <= 0) return ms;
            int delta = 0;
            if (settings.TimeJitterPct > 0)
            {
                double factor = (rng.NextDouble() + rng.NextDouble() - 1.0) * (settings.TimeJitterPct / 100.0);
                delta = (int)Math.Round(ms * factor);
                if (ms >= 100) delta += rng.Next(-25, 26);
            }
            if (settings.OccasionalPause && ms >= 300 && rng.Next(100) < 6)
                delta += rng.Next(700, 2201);
            return Math.Max(0, Math.Min(TaskDefinition.MaxWait, ms + delta));
        }

        public int JitterDrag(int ms)
        {
            if (!Enabled || settings.TimeJitterPct <= 0) return ms;
            double factor = (rng.NextDouble() + rng.NextDouble() - 1.0) * (settings.TimeJitterPct / 100.0);
            return Math.Max(60, Math.Min(TaskDefinition.MaxDrag, ms + (int)Math.Round(ms * factor)));
        }

        public int PollDelay(int baseMs)
        {
            if (!Enabled) return baseMs;
            return Math.Max(80, baseMs + rng.Next(-30, 61));
        }

        public int ReactionDelay()
        {
            if (!Enabled) return 0;
            return rng.Next(80, 241);
        }

        public int JitterCoord(int value, int maxExclusive, int? overridePx = null)
        {
            if (!Enabled) return value;
            int range = overridePx ?? settings.PointJitterPx;
            if (range <= 0) return value;
            int offset = (int)Math.Round((rng.NextDouble() + rng.NextDouble() - 1.0) * range);
            return Math.Max(0, Math.Min(maxExclusive - 1, value + offset));
        }

        public void ResolveClickPoint(Step step, int width, int height, out int x, out int y)
        {
            if (step == null)
            {
                x = 0;
                y = 0;
                return;
            }
            ClickRegion region = step.Region;
            if (region != null && region.Fits(width, height))
            {
                if (Enabled)
                {
                    for (int i = 0; i < 32; i++)
                    {
                        x = region.X + rng.Next(region.Width);
                        y = region.Y + rng.Next(region.Height);
                        if (region.Contains(x, y)) return;
                    }
                }
                x = region.X + region.Width / 2;
                y = region.Y + region.Height / 2;
                return;
            }
            x = JitterCoord(step.X, width, step.JitterPx);
            y = JitterCoord(step.Y, height, step.JitterPx);
        }

        public int NextInt(int minInclusive, int maxExclusive)
        {
            return rng.Next(minInclusive, maxExclusive);
        }
    }

    internal sealed class SettingsStore
    {
        private readonly string path;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();

        public SettingsStore(string path)
        {
            this.path = path;
        }

        public PanelSettings Load()
        {
            var settings = new PanelSettings();
            if (!File.Exists(path)) return settings;
            try
            {
                var loaded = json.Deserialize<PanelSettings>(File.ReadAllText(path, Encoding.UTF8));
                if (loaded != null) settings = loaded;
            }
            catch (Exception) { }
            settings.Normalize();
            return settings;
        }

        public void Save(PanelSettings settings)
        {
            settings.Normalize();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json.Serialize(settings), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }

    internal sealed class RunLogger
    {
        private const long MaxBytes = 2 * 1024 * 1024;
        private readonly object sync = new object();
        public string LogPath { get; private set; }

        public RunLogger(string path)
        {
            LogPath = path;
        }

        public void Write(string category, string message)
        {
            if (String.IsNullOrEmpty(LogPath) || String.IsNullOrEmpty(message)) return;
            try
            {
                lock (sync)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                    if (File.Exists(LogPath) && new FileInfo(LogPath).Length >= MaxBytes)
                    {
                        string archive = LogPath + ".1";
                        if (File.Exists(archive)) File.Delete(archive);
                        File.Move(LogPath, archive);
                    }
                    string line = String.Format("{0} [{1}] {2}{3}",
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                        category, message, Environment.NewLine);
                    File.AppendAllText(LogPath, line, new UTF8Encoding(false));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal sealed class CheckOutcome
    {
        public bool Passed { get; set; }
        public bool Sampled { get; set; }
        public int ActualColor { get; set; }
        public int MaxDiff { get; set; }
        public string Summary { get; set; }

        public static CheckOutcome Pass()
        {
            return new CheckOutcome { Passed = true };
        }
    }

    internal enum PlaybackPhase
    {
        AwaitingStart, RoundDelay, VerifyingStart, Playing, WaitingPreCheck, Acting, VerifyingStep, AwaitingStep, AwaitingRound, Finished, Stopped
    }

    internal sealed class Playback
    {
        private const int SettleMs = 300;
        private const int PollMs = 150;
        private readonly Func<ScreenCheck, CheckOutcome> match;
        private readonly Action prepareStartCheck;
        private readonly Action<string, string> log;
        private readonly Humanizer humanizer;
        private bool confirmedStep;
        private bool preCheckDone;
        private long deadline;
        private CheckOutcome lastOutcome;

        internal Action FailureCapture { get; set; }
        public PlaybackPhase Phase { get; private set; }
        public int Round { get; private set; }
        public int Position { get; private set; }
        public int Attempt { get; private set; }
        public int LoopRun { get; private set; }
        public bool Skipped { get; private set; }
        public string StopReason { get; private set; }
        public string Note { get; private set; }
        public long Due { get; private set; }
        public long Deadline { get { return deadline; } }
        public TaskDefinition Task { get; private set; }

        public Playback(TaskDefinition task, Func<ScreenCheck, CheckOutcome> match,
            Action prepareStartCheck = null, Action<string, string> log = null, Humanizer humanizer = null)
        {
            task.Validate();
            if (!task.Enabled) throw new InvalidOperationException("请先启用这个任务。");
            Task = task;
            this.match = match;
            this.prepareStartCheck = prepareStartCheck;
            this.log = log;
            this.humanizer = humanizer;
            Phase = PlaybackPhase.AwaitingStart;
            Round = 1;
            Attempt = 1;
            LoopRun = 1;
            Log("回放", String.Format("准备任务「{0}」（{1} 步，{2} 轮，循环 {3} 次）",
                task.Name, task.Steps.Count, task.Rounds, task.LoopRuns));
        }

        private void Log(string category, string message)
        {
            if (log != null) log(category, message);
        }

        internal void StartAt(int index)
        {
            if (Phase != PlaybackPhase.AwaitingStart || index < 0 || index >= Task.Steps.Count)
                throw new InvalidOperationException("试跑起点无效。");
            Position = index;
            Note = String.Format("请切到第 {0} 步操作前的页面，按 Ctrl+Shift+F8 从此处试跑一次。", index + 1);
            Log("试跑", Note);
        }

        public void StartAuto(long now)
        {
            if (Phase != PlaybackPhase.AwaitingStart) return;
            if (Task.StartCheck == null || !Task.StartCheck.Enabled)
            {
                Log("队列", String.Format("任务「{0}」没有启用开局校验，等待手动确认", Task.Name));
                return;
            }
            Note = null;
            Log("自动开始", String.Format("任务「{0}」第 {1}/{2} 轮自动接续开始", Task.Name, Round, Task.Rounds));
            BeginRound(now);
        }

        public void Confirm(long now, bool ready)
        {
            if (!ready) return;
            if (Phase == PlaybackPhase.AwaitingStart || Phase == PlaybackPhase.AwaitingRound)
            {
                Note = null;
                Log("确认", String.Format("任务「{0}」第 {1}/{2} 轮已确认", Task.Name, Round, Task.Rounds));
                if (now < Due) Phase = PlaybackPhase.RoundDelay;
                else BeginRound(now);
            }
            else if (Phase == PlaybackPhase.AwaitingStep)
            {
                confirmedStep = true;
                preCheckDone = false;
                Due = Math.Max(Due, now);
                Note = null;
                Log("确认", String.Format("任务「{0}」第 {1} 轮第 {2} 步（第 {3} 次尝试）已确认",
                    Task.Name, Round, Position + 1, Attempt));
                Phase = PlaybackPhase.Playing;
            }
        }

        private int WaitDelay(int ms)
        {
            return humanizer == null ? ms : humanizer.JitterWait(ms);
        }

        private int NextPollDelay()
        {
            return humanizer == null ? PollMs : humanizer.PollDelay(PollMs);
        }

        private void BeginRound(long now)
        {
            preCheckDone = false;
            if (Task.StartCheck != null && Task.StartCheck.Enabled)
            {
                if (prepareStartCheck != null) prepareStartCheck();
                lastOutcome = null;
                Phase = PlaybackPhase.VerifyingStart;
                Due = now + SettleMs;
                deadline = Due + Task.StartCheck.TimeoutMs;
                return;
            }
            Due = now + WaitDelay(Task.Steps[Position].WaitMs ?? (Position == 0 ? Task.StartMs : Task.IntervalMs));
            Phase = PlaybackPhase.Playing;
        }

        public void Tick(Func<long> clock, bool ready, Func<Step, bool?> act)
        {
            long now = clock();
            if (Phase == PlaybackPhase.AwaitingStart || Phase == PlaybackPhase.AwaitingStep
                || Phase == PlaybackPhase.AwaitingRound || Phase == PlaybackPhase.Finished || Phase == PlaybackPhase.Stopped) return;
            if (!ready)
            {
                Stop("目标窗口失去焦点，或窗口尺寸、缩放发生变化。");
                return;
            }

            if (Phase == PlaybackPhase.RoundDelay)
            {
                if (now >= Due) BeginRound(now);
                return;
            }

            if (Phase == PlaybackPhase.VerifyingStart)
            {
                if (now < Due) return;
                CheckOutcome outcome = match(Task.StartCheck);
                lastOutcome = outcome;
                if (outcome != null && outcome.Passed)
                {
                    Log("开局校验", String.Format("通过（{0}）", outcome.Summary ?? "匹配"));
                    Due = now + WaitDelay(Task.Steps[Position].WaitMs ?? (Position == 0 ? Task.StartMs : Task.IntervalMs));
                    Phase = PlaybackPhase.Playing;
                    return;
                }
                if (now >= deadline)
                {
                    string detail = outcome != null && !String.IsNullOrEmpty(outcome.Summary)
                        ? "（" + outcome.Summary + "）" : String.Empty;
                    if (FailureCapture != null) FailureCapture();
                    Stop("当前画面未匹配设定的起点" + detail + "。请切到任务起始画面再开始。");
                    return;
                }
                Due = Math.Min(deadline, now + NextPollDelay());
                return;
            }

            if (Phase == PlaybackPhase.WaitingPreCheck)
            {
                if (now < Due) return;
                Step waiting = Task.Steps[Position];
                CheckOutcome outcome = match(waiting.PreCheck);
                if ((outcome == null || !outcome.Passed) && waiting.Alternative != null && waiting.Alternative.Enabled)
                {
                    CheckOutcome second = match(waiting.Alternative);
                    if (second != null && second.Passed)
                    {
                        if (waiting.AlternativeTarget.HasValue)
                        {
                            Advance(clock, waiting.AlternativeTarget);
                            return;
                        }
                        outcome = second;
                        Log("点前等待", String.Format("第 {0} 步匹配备选画面", Position + 1));
                    }
                    else
                    {
                        outcome = new CheckOutcome {
                            Sampled = outcome != null && outcome.Sampled && second != null && second.Sampled,
                            Summary = "主画面：" + (outcome == null ? "未采样" : outcome.Summary)
                                + "；备选：" + (second == null ? "未采样" : second.Summary)
                        };
                    }
                }
                lastOutcome = outcome;
                if (outcome != null && outcome.Passed)
                {
                    int reaction = humanizer == null ? 0 : humanizer.ReactionDelay();
                    Log("点前等待", String.Format("第 {0} 步目标画面已出现（{1}）", Position + 1, outcome.Summary ?? "匹配"));
                    preCheckDone = true;
                    Due = now + reaction;
                    Phase = PlaybackPhase.Playing;
                    return;
                }
                if (now >= deadline)
                {
                    if (waiting.SkipIfAbsent && outcome != null && outcome.Sampled)
                    {
                        Log("可选步骤", String.Format("第 {0} 步等待超时，跳过操作和点后校验", Position + 1));
                        Advance(clock, null, true);
                        return;
                    }
                    RetryOrFail(clock, lastOutcome, true);
                    return;
                }
                Due = Math.Min(deadline, now + NextPollDelay());
                return;
            }

            if (Phase == PlaybackPhase.VerifyingStep)
            {
                if (now < Due) return;
                CheckOutcome outcome = match(Task.Steps[Position].Check);
                lastOutcome = outcome;
                if (outcome != null && outcome.Passed)
                {
                    Log("步骤校验", String.Format("第 {0} 步通过（{1}）", Position + 1, outcome.Summary ?? "匹配"));
                    Advance(clock);
                    return;
                }
                if (now >= deadline)
                {
                    RetryOrFail(clock, lastOutcome, false);
                    return;
                }
                Due = Math.Min(deadline, now + NextPollDelay());
                return;
            }

            if ((Phase != PlaybackPhase.Playing && Phase != PlaybackPhase.Acting) || now < Due) return;
            Step step = Task.Steps[Position];
            if (Phase == PlaybackPhase.Playing && !preCheckDone && step.PreCheck != null && step.PreCheck.Enabled)
            {
                lastOutcome = null;
                Phase = PlaybackPhase.WaitingPreCheck;
                Due = now;
                deadline = now + step.PreCheck.TimeoutMs;
                Log("点前等待", String.Format("第 {0} 步开始等待目标画面（超时 {1} ms）", Position + 1, step.PreCheck.TimeoutMs));
                return;
            }
            if (Phase == PlaybackPhase.Playing && step.Confirm && !confirmedStep)
            {
                Log("步骤", String.Format("第 {0} 轮第 {1} 步等待点击前确认", Round, Position + 1));
                Phase = PlaybackPhase.AwaitingStep;
                return;
            }
            if (Phase == PlaybackPhase.Playing)
            {
                string stepLabel = String.IsNullOrWhiteSpace(step.Name) ? String.Empty : "「" + step.Name.Trim() + "」";
                string actionDesc = !String.IsNullOrEmpty(step.Key) ? "按键 " + step.Key : step.IsDrag
                    ? String.Format("拖拽 ({0},{1})->({2},{3}) {4}ms", step.X, step.Y, step.X2.Value, step.Y2.Value, step.DragMs ?? 300)
                    : step.IsWheel
                        ? String.Format("滚轮 ({0},{1}) 增量 {2}", step.X, step.Y, step.WheelDelta.Value)
                        : String.Format("{0} ({1},{2})", step.RightClick ? "右键" : "左键", step.X, step.Y);
                Log("步骤", String.Format("第 {0}/{1} 轮 第 {2}/{3} 步{4}（循环 {5}/{6}，尝试 {7}）执行：{8}",
                    Round, Task.Rounds, Position + 1, Task.Steps.Count, stepLabel, LoopRun, Task.LoopRuns, Attempt, actionDesc));
            }
            bool? result = act(step);
            if (!result.HasValue)
            {
                Phase = PlaybackPhase.Acting;
                return;
            }
            if (!result.Value)
            {
                if (FailureCapture != null) FailureCapture();
                Stop("目标点未能接收输入。请确认目标窗口无遮挡。");
                return;
            }
            confirmedStep = false;
            preCheckDone = false;
            if (step.Check != null && step.Check.Enabled)
            {
                lastOutcome = null;
                Phase = PlaybackPhase.VerifyingStep;
                Due = clock() + SettleMs;
                deadline = Due + step.Check.TimeoutMs;
                return;
            }
            Advance(clock);
        }

        public void Shift(long delta)
        {
            if (Due > 0) Due += delta;
            deadline += delta;
            if (Phase == PlaybackPhase.Playing) preCheckDone = false;
        }

        public void InterruptDrag()
        {
            if (Phase != PlaybackPhase.Acting) return;
            Phase = PlaybackPhase.AwaitingStep;
            confirmedStep = false;
            preCheckDone = false;
            Note = "操作已中断。恢复对应页面后按 Ctrl+Shift+F8 重做这一步。";
            Log("中断", String.Format("第 {0} 轮第 {1} 步操作被暂停中断", Round, Position + 1));
        }

        public void Stop(string reason)
        {
            StopReason = reason;
            Phase = PlaybackPhase.Stopped;
            Log("停止", String.Format("任务「{0}」第 {1} 轮第 {2} 步停止：{3}", Task.Name, Round, Position + 1, reason));
        }

        private void Advance(Func<long> clock, int? redirect = null, bool skipped = false)
        {
            long now = clock();
            confirmedStep = false;
            Attempt = 1;
            preCheckDone = false;
            int? destination = skipped ? null : redirect ?? Task.Steps[Position].NextTarget;
            if (destination.HasValue)
            {
                Log("分支", String.Format("第 {0} 步{1} → {2}", Position + 1, redirect.HasValue ? "备选命中" : "完成",
                    destination == 0 ? "结束本轮" : "第 " + destination + " 步"));
                Position = destination == 0 ? Task.Steps.Count - 1 : destination.Value - 2;
            }
            else if (Task.LoopRuns > LoopRun && Position + 1 == Task.LoopEnd)
            {
                LoopRun++;
                Position = Task.LoopStart - 1;
                Due = now + WaitDelay(Task.LoopIntervalMs);
                Phase = PlaybackPhase.Playing;
                Log("循环", String.Format("进入第 {0}/{1} 次区间循环，回到第 {2} 步", LoopRun, Task.LoopRuns, Task.LoopStart));
                return;
            }
            Position++;
            if (Position < Task.Steps.Count)
            {
                Due = now + WaitDelay(Task.Steps[Position].WaitMs ?? Task.IntervalMs);
                Phase = PlaybackPhase.Playing;
                return;
            }
            if (Round == Task.Rounds)
            {
                Phase = PlaybackPhase.Finished;
                Log("完成", String.Format("任务「{0}」全部 {1} 轮执行完成", Task.Name, Task.Rounds));
                return;
            }
            Round++;
            LoopRun = 1;
            Position = 0;
            Due = now + WaitDelay(Task.RoundMs);
            Phase = Task.ReturnsHome ? PlaybackPhase.RoundDelay : PlaybackPhase.AwaitingRound;
            Log("轮次", String.Format("任务「{0}」准备第 {1}/{2} 轮（{3}）",
                Task.Name, Round, Task.Rounds, Task.ReturnsHome ? "自动连续" : "等待确认"));
        }

        private void RetryOrFail(Func<long> clock, CheckOutcome outcome, bool isPreCheck)
        {
            if (FailureCapture != null) FailureCapture();
            long now = clock();
            confirmedStep = false;
            preCheckDone = false;
            string detail = outcome != null && !String.IsNullOrEmpty(outcome.Summary)
                ? "（" + outcome.Summary + "）" : String.Empty;
            string kind = isPreCheck ? "操作前等待超时，本步尚未执行" : "本步操作已发出，等待结果超时，尚未继续";
            if (Attempt <= Task.RetryLimit)
            {
                Attempt++;
                Phase = PlaybackPhase.AwaitingStep;
                Due = now;
                Note = kind + detail + "。回到本步操作前的页面后按 Ctrl+Shift+F8 重试本步。";
                Log("重试", String.Format("第 {0} 步{1}{2}，等待第 {3} 次尝试", Position + 1, kind, detail, Attempt));
                return;
            }
            string reason = isPreCheck
                ? String.Format("第 {0} 步等待目标画面超时{1}。", Position + 1, detail)
                : String.Format("第 {0} 步已发出操作，结果未匹配手动设置的画面{1}。", Position + 1, detail);
            if (Task.OnFailure == "restart")
            {
                Round = 1;
                LoopRun = 1;
                Position = 0;
                Attempt = 1;
                Due = 0;
                preCheckDone = false;
                Note = reason + "切到任务起始画面后按 Ctrl+Shift+F8 重跑。";
                Phase = PlaybackPhase.AwaitingStart;
                Log("失败策略", reason + "按策略重跑本任务");
                return;
            }
            if (Task.OnFailure == "skip")
            {
                Skipped = true;
                Note = reason + "已跳过这个任务。";
                Phase = PlaybackPhase.Finished;
                Log("失败策略", reason + "按策略跳过本任务");
                return;
            }
            Stop(reason);
        }
    }
}

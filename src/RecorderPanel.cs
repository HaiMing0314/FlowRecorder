namespace FlowRecorder
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.Drawing;
    using System.Drawing.Imaging;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Windows.Forms;
    using FlowRecorder.Windows;

    public static class PanelApp
    {
        public static void Run(string program, string localData)
        {
            // Share the original lock so migration cannot race an older panel instance.
            using (var mutex = new Mutex(false, @"Local\TDJ-TaskPanel"))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) throw new InvalidOperationException("任务面板已经打开。");
                IntPtr dpi = Native.SetThreadDpiAwarenessContext(Native.PerMonitorAwareV2);
                try
                {
                    if (dpi == IntPtr.Zero) throw new InvalidOperationException("无法初始化每显示器 DPI 支持。");
                    Application.EnableVisualStyles();
                    string dir = RecorderStorage.PrepareDirectory(localData);
                    var settingsStore = new SettingsStore(Path.Combine(dir, "settings.json"));
                    var logger = new RunLogger(Path.Combine(dir, "run.log"));
                    using (var panel = new PanelForm(program, new TaskStore(Path.Combine(dir, "tasks.json")), settingsStore, logger))
                        Application.Run(panel);
                }
                finally
                {
                    if (dpi != IntPtr.Zero) Native.SetThreadDpiAwarenessContext(dpi);
                    mutex.ReleaseMutex();
                }
            }
        }
    }

    internal sealed partial class PanelForm : Form
    {
        private const int ConfirmKey = 1;
        private const int StopKey = 2;
        private const int PauseKey = 3;
        private static readonly Color Ink = Color.FromArgb(28, 42, 59);
        private static readonly Color MutedInk = Color.FromArgb(72, 91, 112);
        private static readonly Color Border = Color.FromArgb(214, 224, 233);
        private static readonly Color Blue = Color.FromArgb(48, 79, 202);
        private static readonly Color Amber = Color.FromArgb(184, 116, 12);
        private static readonly Color Green = Color.FromArgb(30, 126, 52);
        private static readonly Color Red = Color.FromArgb(172, 43, 52);
        private readonly TaskStore legacyStore;
        private TaskStore store;
        private readonly SettingsStore settingsStore;
        private readonly PanelSettings settings;
        private ProgramProfile program;
        private readonly RunLogger logger;
        private List<TaskDefinition> tasks;
        private readonly ListView taskList = new ListView {
            View = View.Details, CheckBoxes = true, FullRowSelect = true, MultiSelect = false, HideSelection = false
        };
        private readonly ListView stepList = new ListView {
            View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false
        };
        private readonly Label status = new Label();
        private readonly Label details = new Label();
        private readonly Label queueTitle = new Label();
        private readonly Label stepTitle = new Label();
        private readonly Label gamePathLabel = new Label();
        private readonly Label launcherPathLabel = new Label();
        private readonly Label windowSizeLabel = new Label();
        private readonly ComboBox programList = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private bool syncingPrograms;
        private readonly ToolTip tips = new ToolTip();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 16 };
        private readonly MouseRecording mouse = new MouseRecording();
        private readonly Button calibrate, record, reRecordTask, replace, insert, test, edit, play, playQueue, moveUp, moveDown, copy, remove, stop, pause;
        private readonly Button launchGame, chooseLauncher, pickWindow, chooseGame, openLog, chooseSize;
        private readonly NumericUpDown rounds = new NumericUpDown { Minimum = 1, Maximum = 100, Width = 52, Margin = new Padding(0, 5, 0, 0) };
        private readonly CheckBox showOverlay = new CheckBox { Text = "悬浮状态条", AutoSize = true, Margin = new Padding(4, 6, 8, 0) };
        private readonly CheckBox humanizeCheck = new CheckBox { Text = "拟人操作", AutoSize = true, Margin = new Padding(0, 4, 8, 0) };
        private readonly NumericUpDown pointJitter = new NumericUpDown {
            Minimum = 0, Maximum = PanelSettings.MaxPointJitterPx, Width = 48, Margin = new Padding(0, 2, 4, 0)
        };
        private readonly NumericUpDown timeJitter = new NumericUpDown {
            Minimum = 0, Maximum = PanelSettings.MaxTimeJitterPct, Increment = 5, Width = 50, Margin = new Padding(0, 2, 4, 0)
        };
        private readonly CheckBox humanMotionCheck = new CheckBox { Text = "轨迹与按压", AutoSize = true, Margin = new Padding(4, 4, 8, 0) };
        private readonly CheckBox occasionalPauseCheck = new CheckBox { Text = "偶发停顿", AutoSize = true, Margin = new Padding(0, 4, 8, 0) };
        private readonly CheckBox shuffleQueueCheck = new CheckBox { Text = "乱序队列", AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        private readonly Humanizer humanizer;
        private readonly Queue<TaskDefinition> pendingTasks = new Queue<TaskDefinition>();
        private StatusOverlay overlay;
        private Window overlayAnchor;
        private long overlayHoldUntil;
        private string overlayHoldText;
        private Color overlayHoldAccent;
        private int queueTotal;
        private bool loadingTasks;
        private bool syncingSettings;
        private bool keysReady;
        private Window target;
        private Action calibrated;
        private long calibrationDeadline;
        private long stableSince;
        private Playback playback;
        private bool recordArmed;
        private bool windowPickArmed;
        private Action regionPick;
        private RegionSelectionForm regionDialog;
        private IntPtr pinnedHandle;
        private uint pinnedProcessId;
        private string pinnedTitle;
        private TaskDefinition replaceTask;
        private int replaceIndex;
        private bool insertAfter;
        private bool replaceWhole;
        private Step testStep;
        private int testIndex;
        private bool testing;
        private bool sampleOnly;
        private readonly Button probeStep, runFrom, directLaunch;
        private readonly CheckBox recordKeys = new CheckBox { AutoSize = true, Text = "录制控制键", Margin = new Padding(6, 6, 0, 0) };
        private bool testVerifying;
        private long testDue;
        private long testDeadline;
        private CheckOutcome testOutcome;
        private int pickSampleSize;
        private Action<int, int, int> pickSuccess;
        private Action<string, bool> pickStatus;
        private Native.DragInput drag;
        private Native.ClickInput clickInput;
        private Native.WheelInput wheelInput;
        private long keyDeadline;
        private bool syncingRounds;
        private bool paused;
        private long pausedAt;
        private string queueNote;
        private TaskDefinition Selected
        {
            get { return taskList.SelectedItems.Count == 0 ? null : (TaskDefinition)taskList.SelectedItems[0].Tag; }
        }
        private int SelectedIndex
        {
            get { return taskList.SelectedIndices.Count == 0 ? -1 : taskList.SelectedIndices[0]; }
        }
        private int SelectedStep
        {
            get { return stepList.SelectedIndices.Count == 0 ? -1 : stepList.SelectedIndices[0]; }
        }
        private bool Busy
        {
            get { return calibrated != null || playback != null || recordArmed || windowPickArmed || regionPick != null || mouse.Active || testStep != null || pickSuccess != null; }
        }

        private readonly float dpiScale;
        private int S(int px) { return (int)Math.Round(px * dpiScale); }

        public PanelForm(string gameOverride, TaskStore store, SettingsStore settingsStore, RunLogger logger)
        {
            legacyStore = store;
            this.settingsStore = settingsStore;
            this.logger = logger;
            captures = new Captures(logger);
            settings = settingsStore.Load();
            settings.InitializePrograms(store.HasLegacyTasks);
            program = String.IsNullOrWhiteSpace(gameOverride)
                ? settings.Programs.Find(item => item.Id == settings.ActiveProgramId)
                : settings.FindOrAddProgram(gameOverride.Trim());
            if (program == null) program = new ProgramProfile { Executable = "" };
            settings.ActiveProgramId = program.Id;
            humanizer = new Humanizer(settings);
            this.store = program.Id == null ? legacyStore : legacyStore.ForProgram(program);
            tasks = program.Id == null ? new List<TaskDefinition>() : this.store.Load();
            Text = "FlowRecorder  ·  流程录制器";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Microsoft YaHei UI", 9);
            AutoScaleMode = AutoScaleMode.None;
            dpiScale = PanelInput.DpiScale(this);
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle work = Screen.FromControl(this).WorkingArea;
            int targetW = Math.Min(work.Width - S(24), S(970));
            int targetH = Math.Min(work.Height - S(24), S(664));
            int minW = Math.Min(targetW, S(780));
            int minH = Math.Min(targetH, S(560));
            ClientSize = new Size(targetW, targetH);
            MinimumSize = new Size(minW, minH);
            BackColor = Color.FromArgb(239, 243, 251);
            ForeColor = Ink;

            rounds.Width = S(54);
            rounds.Margin = new Padding(0, S(4), 0, 0);
            pointJitter.Width = S(48);
            timeJitter.Width = S(50);

            var layout = Stack(SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize);
            layout.Padding = new Padding(S(16), S(12), S(16), S(12));
            Controls.Add(layout);

            FlowLayoutPanel windowActions;
            var brand = new Label { Text = "FlowRecorder", ForeColor = Color.FromArgb(30, 48, 116) };
            var header = Heading(brand, out windowActions, 15);
            header.Padding = new Padding(S(4), S(3), 0, S(3));
            windowSizeLabel.AutoSize = true;
            windowSizeLabel.ForeColor = MutedInk;
            windowSizeLabel.Margin = new Padding(0, S(6), S(10), 0);
            windowActions.Controls.Add(windowSizeLabel);
            ClientSizeChanged += delegate { windowSizeLabel.Visible = ClientSize.Width >= S(885); };
            importTasks = AddButton(windowActions, "导入任务", ImportTasks);
            exportTasks = AddButton(windowActions, "导出任务 ▾", ExportMenu);
            adaptTask = AddButton(windowActions, "适配窗口", AdaptTask);
            tips.SetToolTip(adaptTask, "按当前窗口尺寸和 DPI 生成选中任务的副本");
            chooseSize = AddButton(windowActions, "录制尺寸…", ChooseRecordingSize);
            calibrate = AddButton(windowActions, "校准窗口", delegate
            {
                Calibrate(delegate { ShowStatus("已校准窗口内容区 " + FormatSize(target.Width, target.Height, target.Dpi) + "。"); }, Selected);
            });
            header.Margin = new Padding(0, 0, 0, S(6));
            layout.Controls.Add(header, 0, 0);
            var help = AddButton(windowActions, "? 使用帮助", delegate { ShowGuide(this); });
            tips.SetToolTip(help, "录制与回放、PVP 结算等待、失败处理和窗口校准");

            var settingsBar = new TableLayoutPanel {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, AutoSize = true,
                BackColor = Color.White, Padding = new Padding(S(10), S(6), S(10), S(6)), Margin = new Padding(0, 0, 0, S(9))
            };
            settingsBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            settingsBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settingsBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settingsBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settingsBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            settingsBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var launcherRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, AutoSize = true, Margin = Padding.Empty };
            launcherRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            launcherRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            launcherRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var shortcuts = ButtonRow();
            launchGame = AddButton(shortcuts, "启动程序", LaunchGame, Blue);
            launchGame.MinimumSize = new Size(0, S(24));
            launchGame.Padding = new Padding(S(6), S(2), S(6), S(2));
            chooseLauncher = AddButton(launcherRow, "选择启动器", ChooseLauncherExe);
            chooseLauncher.MinimumSize = new Size(0, S(24));
            chooseLauncher.Padding = new Padding(S(6), S(2), S(6), S(2));
            launcherPathLabel.AutoSize = false;
            launcherPathLabel.Height = S(24);
            launcherPathLabel.Dock = DockStyle.Fill;
            launcherPathLabel.AutoEllipsis = true;
            launcherPathLabel.TextAlign = ContentAlignment.MiddleLeft;
            launcherPathLabel.ForeColor = MutedInk;
            launcherPathLabel.Margin = new Padding(S(4), 0, S(10), 0);
            directLaunch = AddButton(launcherRow, "恢复直启", delegate { SetLauncher(null); });
            launcherRow.Controls.Add(launcherPathLabel, 2, 0);
            settingsBar.Controls.Add(launcherRow, 0, 1);

            var prefRow = ButtonRow();
            prefRow.Controls.Add(showOverlay);
            openLog = AddButton(shortcuts, "查看日志", OpenRunLog);
            openLog.MinimumSize = new Size(0, S(24));
            openLog.Padding = new Padding(S(6), S(2), S(6), S(2));
            openLog.Margin = new Padding(0, S(2), S(5), S(2));
            settingsBar.Controls.Add(prefRow, 1, 1);

            var pathRow = new TableLayoutPanel {
                Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, AutoSize = true,
                Margin = new Padding(0, S(3), 0, 0)
            };
            pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            programList.Width = S(145);
            programList.Margin = new Padding(0, S(3), S(8), 0);
            programList.AccessibleName = "当前程序配置";
            pathRow.Controls.Add(programList, 0, 0);
            pickWindow = AddButton(pathRow, "拾取目标窗口", ArmPickWindow);
            pickWindow.MinimumSize = new Size(0, S(24));
            pickWindow.Padding = new Padding(S(6), S(2), S(6), S(2));
            chooseGame = AddButton(pathRow, "选择窗口程序", ChooseGameExe);
            chooseGame.MinimumSize = new Size(0, S(24));
            chooseGame.Padding = new Padding(S(6), S(2), S(6), S(2));
            gamePathLabel.AutoSize = false;
            gamePathLabel.Height = S(24);
            gamePathLabel.Dock = DockStyle.Fill;
            gamePathLabel.AutoEllipsis = true;
            gamePathLabel.TextAlign = ContentAlignment.MiddleLeft;
            gamePathLabel.ForeColor = MutedInk;
            gamePathLabel.Margin = new Padding(S(4), 0, S(4), 0);
            pathRow.Controls.Add(gamePathLabel, 3, 0);
            settingsBar.Controls.Add(pathRow, 0, 0);

            var humanRow = ButtonRow();
            humanRow.Margin = new Padding(0, S(4), 0, 0);
            humanRow.Controls.Add(humanizeCheck);
            humanRow.Controls.Add(new Label { Text = "点位随机 ±", AutoSize = true, ForeColor = MutedInk, Margin = new Padding(S(2), S(5), S(3), 0) });
            humanRow.Controls.Add(pointJitter);
            humanRow.Controls.Add(new Label { Text = "px", AutoSize = true, ForeColor = MutedInk, Margin = new Padding(0, S(5), S(10), 0) });
            humanRow.Controls.Add(new Label { Text = "时间波动 ±", AutoSize = true, ForeColor = MutedInk, Margin = new Padding(0, S(5), S(3), 0) });
            humanRow.Controls.Add(timeJitter);
            humanRow.Controls.Add(new Label { Text = "%", AutoSize = true, ForeColor = MutedInk, Margin = new Padding(0, S(5), S(8), 0) });
            humanRow.Controls.Add(humanMotionCheck);
            humanRow.Controls.Add(occasionalPauseCheck);
            humanRow.Controls.Add(shuffleQueueCheck);
            humanRow.WrapContents = true;
            settingsBar.Controls.Add(humanRow, 0, 2);
            var captureRow = CaptureOptions();
            settingsBar.Controls.Add(captureRow, 0, 3);
            settingsBar.SetColumnSpan(captureRow, 2);
            captureRow.Visible = launcherRow.Visible = prefRow.Visible = humanRow.Visible = false;
            settingsBar.Controls.Add(shortcuts, 1, 0);
            bool expanded = false;
            Button prefs = null;
            prefs = AddButton(shortcuts, "设置 ▾", delegate {
                expanded = !expanded;
                captureRow.Visible = launcherRow.Visible = prefRow.Visible = humanRow.Visible = expanded;
                prefs.Text = expanded ? "收起 ▴" : "设置 ▾";
            });
            tips.SetToolTip(prefs, "启动器、悬浮状态条和回放偏好");
            tips.SetToolTip(rounds, "整个任务执行的轮数。局部重复请在编辑任务中设置步骤循环。");
            settingsBar.SetColumnSpan(humanRow, 2);

            layout.Controls.Add(settingsBar, 0, 1);

            syncingSettings = true;
            try
            {
                showOverlay.Checked = settings.ShowOverlay;
                humanizeCheck.Checked = settings.Humanize;
                pointJitter.Value = settings.PointJitterPx;
                timeJitter.Value = settings.TimeJitterPct;
                humanMotionCheck.Checked = settings.HumanMotion;
                occasionalPauseCheck.Checked = settings.OccasionalPause;
                shuffleQueueCheck.Checked = settings.ShuffleQueue;
            }
            finally { syncingSettings = false; }
            RefreshProgramControls();
            programList.SelectedIndexChanged += delegate
            {
                ProgramProfile selected = programList.SelectedItem as ProgramProfile;
                if (syncingPrograms || Busy || selected == null || selected == program) return;
                try { UseProgram(selected); }
                catch (Exception error) { ShowError("无法切换程序配置。 " + error.Message); }
                finally { RefreshProgramControls(); }
            };
            showOverlay.CheckedChanged += ChangeShowOverlay;
            humanizeCheck.CheckedChanged += ChangeHumanize;
            pointJitter.ValueChanged += ChangeHumanize;
            timeJitter.ValueChanged += ChangeHumanize;
            humanMotionCheck.CheckedChanged += ChangeHumanize;
            occasionalPauseCheck.CheckedChanged += ChangeHumanize;
            shuffleQueueCheck.CheckedChanged += ChangeHumanize;

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(326)));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(body, 0, 3);
            var left = Stack(SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize);
            var right = Stack(SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent);
            left.BackColor = right.BackColor = Color.White;
            left.Padding = right.Padding = new Padding(S(10));
            left.Margin = new Padding(0, 0, S(7), 0);
            right.Margin = new Padding(S(7), 0, 0, 0);
            body.Controls.Add(left, 0, 0);
            body.Controls.Add(right, 1, 0);

            FlowLayoutPanel taskActions;
            left.Controls.Add(Heading(queueTitle, out taskActions, 10), 0, 0);
            taskActions.Controls.Add(new Label { Text = "执行次数", AutoSize = true, ForeColor = MutedInk, Margin = new Padding(0, S(6), S(4), 0) });
            taskActions.Controls.Add(rounds);
            taskActions = ButtonRow();
            taskActions.WrapContents = true;
            left.Controls.Add(taskActions, 0, 1);
            record = AddButton(taskActions, "录制新任务", delegate { ArmRecording(null, -1, false); }, Blue);
            reRecordTask = AddButton(taskActions, "重录任务", delegate { ArmRecording(Selected, -1, false, true); });
            taskActions.Controls.Add(recordKeys);
            tips.SetToolTip(recordKeys, "仅记录目标窗口前台的单键轻按：方向键、空格、回车、Esc、Tab、F1–F4。不记录文本、长按和组合键。");
            FlowLayoutPanel stepActions;
            right.Controls.Add(Heading(stepTitle, out stepActions, 10), 0, 0);
            probeStep = AddButton(stepActions, "只验画面", delegate { ArmTestStep(true); });
            tips.SetToolTip(probeStep, "只读取一次点前画面和备选颜色。未设点前等待时，改验点后画面。不会点击。");
            AddButton(stepActions, "? 等待画面", delegate { ShowWaitHelp(this); });
            stepActions = ButtonRow();
            stepActions.WrapContents = true;
            right.Controls.Add(stepActions, 0, 2);
            edit = AddButton(stepActions, "编辑任务", delegate { EditTask(Selected, SelectedIndex); });
            replace = AddButton(stepActions, "重录选中步", delegate { ArmRecording(Selected, SelectedStep, false); });
            insert = AddButton(stepActions, "插入录制", delegate { ArmRecording(Selected, SelectedStep, true); });
            runFrom = AddButton(stepActions, "从此步回放", RunFromStep);
            tips.SetToolTip(runFrom, "从选中步骤开始试跑一次，保留分支，忽略开局校验、轮次和区间循环。");
            test = AddButton(stepActions, "测试此步", delegate { ArmTestStep(false); });
            tips.SetToolTip(test, "立即执行选中操作并检查点后画面，跳过点前等待。只检查取色请用「只验画面」。");
            details.Dock = DockStyle.Fill;
            details.Height = S(23);
            details.AutoEllipsis = true;
            details.ForeColor = MutedInk;
            details.Margin = new Padding(0, S(4), 0, S(5));
            right.Controls.Add(details, 0, 1);
            taskList.Dock = stepList.Dock = DockStyle.Fill;
            taskList.BorderStyle = stepList.BorderStyle = BorderStyle.None;
            taskList.BackColor = stepList.BackColor = Color.White;
            taskList.ForeColor = stepList.ForeColor = Ink;
            taskList.HeaderStyle = ColumnHeaderStyle.None;
            stepList.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            stepList.ShowItemToolTips = true;
            InstallPreviewColumn();
            taskList.Columns.Add("任务", S(220));
            stepList.Columns.Add("截图", S(78));
            stepList.Columns.Add("步骤", S(44));
            stepList.Columns.Add("名称", S(105));
            stepList.Columns.Add("操作 / 坐标", S(140));
            stepList.Columns.Add("执行前等待", S(92));
            stepList.Columns.Add("步骤规则", S(136));
            taskList.SizeChanged += delegate { taskList.Columns[0].Width = Math.Max(S(80), taskList.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 2); };
            stepList.SizeChanged += delegate { SizeStepColumns(); };
            var rows = new ImageList { ImageSize = new Size(1, S(26)) };
            taskList.SmallImageList = rows;
            Disposed += delegate { rows.Dispose(); };
            left.Controls.Add(taskList, 0, 2);
            right.Controls.Add(stepList, 0, 3);
            var orderBar = ButtonRow();
            orderBar.Margin = new Padding(0, S(7), 0, 0);
            moveUp = AddButton(orderBar, "上移", delegate { MoveTask(-1); });
            moveDown = AddButton(orderBar, "下移", delegate { MoveTask(1); });
            copy = AddButton(orderBar, "复制", CopyTask);
            remove = AddButton(orderBar, "删除", ConfirmRemoveTask);
            orderBar.WrapContents = true;
            rounds.ValueChanged += ChangeTaskRounds;
            left.Controls.Add(orderBar, 0, 3);

            var footer = Stack(SizeType.AutoSize);
            footer.Height = S(54);
            footer.Margin = new Padding(0, S(10), 0, 0);
            footer.Padding = new Padding(S(10), S(6), S(10), S(6));
            footer.BackColor = Color.White;
            layout.Controls.Add(footer, 0, 4);
            status.Dock = DockStyle.Fill;
            status.AutoSize = true;
            status.MinimumSize = new Size(0, S(32));
            status.UseMnemonic = false;
            status.Margin = new Padding(0, 0, 0, S(9));
            status.Padding = new Padding(S(10), S(7), S(10), S(7));
            status.TextAlign = ContentAlignment.MiddleLeft;
            layout.SizeChanged += delegate { status.MaximumSize = new Size(Math.Max(S(250), layout.ClientSize.Width - layout.Padding.Horizontal), 0); };
            status.ForeColor = Blue;
            layout.Controls.Add(status, 0, 2);
            FlowLayoutPanel playbackActions;
            var controls = Heading(new Label { Text = "Ctrl+Shift+F8 确认    Ctrl+Shift+F7 暂停    Ctrl+Shift+F9 停止" }, out playbackActions, 9);
            controls.GetControlFromPosition(0, 0).ForeColor = MutedInk;
            stop = AddButton(playbackActions, "停止", StopOrSaveRecording, Red);
            pause = AddButton(playbackActions, "暂停", TogglePause);
            playQueue = AddButton(playbackActions, "回放已启用任务", delegate { PreparePlayback(tasks); }, Blue);
            play = AddButton(playbackActions, "回放选中任务", delegate { PreparePlayback(new[] { Selected }); });
            playbackActions.FlowDirection = FlowDirection.RightToLeft;
            footer.Controls.Add(controls, 0, 0);
            taskList.SelectedIndexChanged += delegate { if (!loadingTasks) ShowTask(); };
            taskList.ItemCheck += ChangeTaskEnabled;
            stepList.SelectedIndexChanged += delegate { UpdateButtons(); };
            timer.Tick += delegate { Guard(Tick); };
            ReloadTasks(0);
            logger.Write("启动", "面板已打开，目标程序：" + program.Executable);
            if (!String.IsNullOrEmpty(this.store.Notice)) logger.Write("启动", this.store.Notice);
            ShowStatus(program.Id == null ? "请先选择窗口程序或拾取窗口。任务按程序分组，默认直接启动所选程序。" : this.store.Notice ?? "就绪。请打开目标窗口并切到任务的起始画面。");
        }

        private static string FormatSize(int width, int height, uint dpi)
        {
            return String.Format("{0} × {1} · {2} DPI", width, height, dpi);
        }

        private void RefreshProgramControls()
        {
            syncingPrograms = true;
            try
            {
                programList.Items.Clear();
                foreach (ProgramProfile item in settings.Programs) programList.Items.Add(item);
                if (program.Id == null) programList.Items.Add(program.ToString());
                programList.SelectedItem = program.Id == null ? (object)program.ToString() : program;
            }
            finally { syncingPrograms = false; }
            RefreshLauncherPathLabel();
            RefreshGamePathLabel();
            tips.SetToolTip(programList, program.Executable);
            windowSizeLabel.Text = program.WindowWidth > 0
                ? "录制尺寸 " + FormatSize(program.WindowWidth, program.WindowHeight, program.WindowDpi)
                : "录制尺寸跟随当前窗口";
        }

        private void UseProgram(ProgramProfile selected, Window window = null, string title = null, bool setTarget = false)
        {
            TaskStore nextStore = selected == program ? store : legacyStore.ForProgram(selected);
            List<TaskDefinition> nextTasks = selected == program ? tasks : nextStore.Load();
            string previousId = settings.ActiveProgramId;
            string previousTitle = selected.WindowTitle;
            settings.ActiveProgramId = selected.Id;
            if (setTarget) selected.WindowTitle = title;
            try { settingsStore.Save(settings); }
            catch
            {
                settings.ActiveProgramId = previousId;
                selected.WindowTitle = previousTitle;
                throw;
            }
            program = selected;
            store = nextStore;
            tasks = nextTasks;
            pinnedHandle = window == null ? IntPtr.Zero : window.Handle;
            pinnedProcessId = window == null ? 0 : window.ProcessId;
            pinnedTitle = title;
            overlayAnchor = window;
            HideOverlay();
            ReloadTasks(0);
            ShowStatus(store.Notice ?? "当前程序配置为「" + program + "」。");
        }

        private void SelectExecutable(string path, Window window = null, string title = null)
        {
            int count = settings.Programs.Count;
            ProgramProfile selected = settings.FindOrAddProgram(path);
            try { UseProgram(selected, window, title, true); }
            catch
            {
                if (settings.Programs.Count > count && selected != program) settings.Programs.Remove(selected);
                throw;
            }
            finally { RefreshProgramControls(); }
        }

        private void RefreshLauncherPathLabel()
        {
            launcherPathLabel.Text = String.IsNullOrEmpty(program.Launcher) ? "直接启动窗口程序" : "启动器：" + program.Launcher;
            directLaunch.Enabled = !Busy && !String.IsNullOrEmpty(program.Launcher);
            tips.SetToolTip(launcherPathLabel, program.LaunchPath);
            tips.SetToolTip(launchGame, program.LaunchPath);
        }

        private void RefreshGamePathLabel()
        {
            string suffix = pinnedHandle == IntPtr.Zero
                ? (String.IsNullOrEmpty(program.WindowTitle) ? String.Empty : "（匹配标题：" + program.WindowTitle + "）")
                : (String.IsNullOrWhiteSpace(pinnedTitle) ? "（已指定当前窗口）" : "（已指定：" + pinnedTitle + "）");
            gamePathLabel.Text = program.Id == null ? "尚未选择窗口程序" : "目标窗口：" + program.Executable + suffix;
            tips.SetToolTip(gamePathLabel, program.Executable + suffix);
        }

        private void LaunchGame()
        {
            if (Busy) return;
            if (!File.Exists(program.LaunchPath))
            {
                string msg = "找不到启动程序：" + program.LaunchPath + (String.IsNullOrEmpty(program.Launcher) ? "。请重新选择窗口程序。" : "。请在设置中更换启动器或恢复直启。");
                logger.Write("启动程序", msg);
                ShowError(msg);
                return;
            }
            var info = new ProcessStartInfo {
                FileName = program.LaunchPath,
                WorkingDirectory = Path.GetDirectoryName(program.LaunchPath),
                UseShellExecute = true
            };
            Process.Start(info);
            logger.Write("启动程序", "已启动：" + program.LaunchPath);
            ShowStatus("已启动：" + Path.GetFileName(program.LaunchPath));
        }

        private void ChooseLauncherExe()
        {
            if (Busy) return;
            using (var dialog = new OpenFileDialog {
                Title = "选择启动程序",
                Filter = "可执行程序 (*.exe)|*.exe|所有文件 (*.*)|*.*",
                CheckFileExists = true
            })
            {
                try
                {
                    string dir = Path.GetDirectoryName(program.LaunchPath);
                    if (!String.IsNullOrEmpty(dir) && Directory.Exists(dir)) dialog.InitialDirectory = dir;
                    if (File.Exists(program.LaunchPath)) dialog.FileName = Path.GetFileName(program.LaunchPath);
                }
                catch (ArgumentException) { }
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                SetLauncher(dialog.FileName);
            }
        }

        private void SetLauncher(string path)
        {
            if (Busy || program.Id == null) return;
            string previous = program.Launcher;
            bool explicitBefore = program.ExplicitLauncher;
            program.Launcher = String.Equals(program.Executable, path, StringComparison.OrdinalIgnoreCase) ? null : path;
            program.ExplicitLauncher = program.Launcher != null;
            try { settingsStore.Save(settings); }
            catch { program.Launcher = previous; program.ExplicitLauncher = explicitBefore; throw; }
            RefreshLauncherPathLabel();
            ShowStatus("已保存启动路径：" + program.LaunchPath);
        }

        private void ChooseGameExe()
        {
            if (Busy) return;
            using (var dialog = new OpenFileDialog {
                Title = "选择目标窗口程序",
                Filter = "可执行程序 (*.exe)|*.exe",
                CheckFileExists = true
            })
            {
                try
                {
                    string dir = Path.GetDirectoryName(program.Executable);
                    if (!String.IsNullOrEmpty(dir) && Directory.Exists(dir)) dialog.InitialDirectory = dir;
                    if (File.Exists(program.Executable)) dialog.FileName = Path.GetFileName(program.Executable);
                }
                catch (ArgumentException) { }
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                SelectExecutable(dialog.FileName);
            }
        }

        private void ChangeShowOverlay(object sender, EventArgs args)
        {
            if (syncingSettings) return;
            bool previous = settings.ShowOverlay;
            try
            {
                settings.ShowOverlay = showOverlay.Checked;
                settingsStore.Save(settings);
                if (!settings.ShowOverlay)
                {
                    overlayHoldUntil = 0;
                    HideOverlay();
                }
            }
            catch (Exception error)
            {
                settings.ShowOverlay = previous;
                syncingSettings = true;
                try { showOverlay.Checked = previous; }
                finally { syncingSettings = false; }
                ShowError("无法保存悬浮状态条设置。 " + error.Message);
            }
        }

        private void ChangeHumanize(object sender, EventArgs args)
        {
            if (syncingSettings || Busy) return;
            bool prevHumanize = settings.Humanize;
            int prevPoint = settings.PointJitterPx;
            int prevTime = settings.TimeJitterPct;
            bool prevMotion = settings.HumanMotion;
            bool prevPause = settings.OccasionalPause;
            bool prevShuffle = settings.ShuffleQueue;
            try
            {
                settings.Humanize = humanizeCheck.Checked;
                settings.PointJitterPx = (int)pointJitter.Value;
                settings.TimeJitterPct = (int)timeJitter.Value;
                settings.HumanMotion = humanMotionCheck.Checked;
                settings.OccasionalPause = occasionalPauseCheck.Checked;
                settings.ShuffleQueue = shuffleQueueCheck.Checked;
                settingsStore.Save(settings);
                UpdateButtons();
            }
            catch (Exception error)
            {
                settings.Humanize = prevHumanize;
                settings.PointJitterPx = prevPoint;
                settings.TimeJitterPct = prevTime;
                settings.HumanMotion = prevMotion;
                settings.OccasionalPause = prevPause;
                settings.ShuffleQueue = prevShuffle;
                syncingSettings = true;
                try
                {
                    humanizeCheck.Checked = prevHumanize;
                    pointJitter.Value = prevPoint;
                    timeJitter.Value = prevTime;
                    humanMotionCheck.Checked = prevMotion;
                    occasionalPauseCheck.Checked = prevPause;
                    shuffleQueueCheck.Checked = prevShuffle;
                }
                finally { syncingSettings = false; }
                ShowError("无法保存拟人设置。 " + error.Message);
            }
        }

        private void OpenRunLog()
        {
            if (!File.Exists(logger.LogPath))
            {
                ShowStatus("暂无运行日志。执行一次回放、录制或测试后会生成日志文件。");
                return;
            }
            Process.Start("notepad.exe", logger.LogPath);
        }

        private static TableLayoutPanel Stack(params SizeType[] rows)
        {
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length, Margin = Padding.Empty };
            foreach (SizeType style in rows) table.RowStyles.Add(new RowStyle(style, 100));
            return table;
        }

        private static FlowLayoutPanel ButtonRow()
        {
            return new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        }

        private TableLayoutPanel Heading(Label label, out FlowLayoutPanel actions, float fontSize)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true, Margin = Padding.Empty };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.AutoEllipsis = true;
            label.Font = new Font(Font.FontFamily, fontSize, fontSize == 9 ? FontStyle.Regular : FontStyle.Bold);
            label.Margin = new Padding(0, 0, 8, 0);
            row.Controls.Add(label, 0, 0);
            actions = ButtonRow();
            row.Controls.Add(actions, 1, 0);
            return row;
        }

        private void SizeStepColumns()
        {
            if (stepList.Columns.Count < 6) return;
            int w = Math.Max(S(490), stepList.Width - SystemInformation.VerticalScrollBarWidth - 4);
            int[] widths = { S(81), S(42), Math.Max(S(72), w * 19 / 100),
                Math.Max(S(100),w * 21 / 100), S(86), 0 };
            widths[5] = Math.Max(S(109), w - widths.Sum());
            for (int i=0; i<6; i++) stepList.Columns[i].Width = widths[i];
        }

        private Button AddButton(Control bar, string label, Action action, Color? emphasis = null)
        {
            var button = new Button {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Text = label, FlatStyle = FlatStyle.Flat,
                MinimumSize = new Size(0, S(28)),
                Padding = new Padding(S(6), S(2), S(6), S(2)), Margin = new Padding(0, S(2), S(5), S(2)),
                BackColor = Color.White, ForeColor = emphasis ?? Ink
            };
            bool primary = emphasis == Blue;
            button.FlatAppearance.BorderColor = primary ? Blue : Border;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(232, 241, 252);
            if (primary)
            {
                button.BackColor = Blue;
                button.ForeColor = Color.White;
                button.EnabledChanged += delegate { button.BackColor = button.Enabled ? Blue : Color.FromArgb(229, 236, 244); };
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(22, 70, 135);
            }
            button.Click += delegate { Guard(action); };
            bar.Controls.Add(button);
            return button;
        }

        protected override void OnShown(EventArgs args)
        {
            base.OnShown(args);
            keysReady = PanelInput.Register(Handle, ConfirmKey, 0x77);
            if (keysReady && !PanelInput.Register(Handle, StopKey, 0x78))
            {
                PanelInput.Unregister(Handle, ConfirmKey);
                keysReady = false;
            }
            if (keysReady && !PanelInput.Register(Handle, PauseKey, 0x76))
            {
                PanelInput.Unregister(Handle, ConfirmKey);
                PanelInput.Unregister(Handle, StopKey);
                keysReady = false;
            }
            if (keysReady) timer.Start();
            else ShowError("无法注册 Ctrl+Shift+F8 / F7 / F9。请关闭旧坐标脚本或其他占用快捷键的程序，再重新打开面板。");
            UpdateButtons();
        }

        protected override void OnFormClosing(FormClosingEventArgs args)
        {
            base.OnFormClosing(args);
            if (!Busy) return;
            string question = mouse.Active && mouse.Steps.Count > 0
                ? "录制还没有保存。确定关闭面板？"
                : "任务还在进行中。确定关闭面板？";
            if (MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                args.Cancel = true;
        }

        protected override void OnFormClosed(FormClosedEventArgs args)
        {
            ReleaseAction();
            timer.Stop();
            timer.Dispose();
            mouse.Dispose();
            if (overlay != null)
            {
                overlay.Dispose();
                overlay = null;
            }
            tips.Dispose();
            if (keysReady)
            {
                PanelInput.Unregister(Handle, ConfirmKey);
                PanelInput.Unregister(Handle, StopKey);
                PanelInput.Unregister(Handle, PauseKey);
            }
            logger.Write("关闭", "面板已关闭");
            base.OnFormClosed(args);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0312)
            {
                int key = message.WParam.ToInt32();
                if (key == ConfirmKey) Guard(Confirm);
                if (key == StopKey) Guard(StopOrSaveRecording);
                if (key == PauseKey) Guard(TogglePause);
                return;
            }
            base.WndProc(ref message);
        }

        private void Guard(Action action)
        {
            try { action(); }
            catch (Exception error)
            {
                ResetRun();
                ShowError(error.Message);
            }
        }

        private Window ResolveGameWindow(out string reason)
        {
            if (pinnedHandle != IntPtr.Zero)
            {
                string pinnedReason;
                Window pinned = Native.FindWindowByHandle(pinnedHandle, program.Executable, out pinnedReason);
                if (pinned != null && pinned.ProcessId == pinnedProcessId)
                {
                    reason = null;
                    return pinned;
                }
                pinnedHandle = IntPtr.Zero;
                pinnedProcessId = 0;
                pinnedTitle = null;
                RefreshGamePathLabel();
            }
            return Native.FindTargetWindow(program.Executable, program.WindowTitle, out reason);
        }

        private void ChooseRecordingSize()
        {
            if (Busy) return;
            DialogResult mode = MessageBox.Show(this,
                "选「是」记住目标窗口现在的尺寸与 DPI，供以后新录制使用。" + Environment.NewLine
                + "选「否」在每次新录制时读取目标窗口的当前尺寸。",
                "录制尺寸", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (mode == DialogResult.Cancel) return;
            Window window = mode == DialogResult.Yes ? GetTargetWindow() : null;
            if (mode == DialogResult.Yes && window == null) return;
            int oldWidth = program.WindowWidth;
            int oldHeight = program.WindowHeight;
            uint oldDpi = program.WindowDpi;
            program.WindowWidth = window == null ? 0 : window.Width;
            program.WindowHeight = window == null ? 0 : window.Height;
            program.WindowDpi = window == null ? 0 : window.Dpi;
            try { settingsStore.Save(settings); }
            catch
            {
                program.WindowWidth = oldWidth;
                program.WindowHeight = oldHeight;
                program.WindowDpi = oldDpi;
                throw;
            }
            RefreshProgramControls();
            ShowStatus("已保存「" + program + "」的录制尺寸设置。");
        }

        private Window GetTargetWindow()
        {
            string reason;
            Window window = ResolveGameWindow(out reason);
            if (window == null || !Native.IsVisibleWindow(window) || window.Dpi == 0)
            {
                string msg = reason == "multiple"
                    ? "找到多个匹配窗口，请用「拾取目标窗口」指定。"
                    : "找不到配置的窗口。请打开或还原窗口。如果标题已变，请重新拾取。";
                logger.Write("校准", msg + " (" + (reason ?? "") + ")");
                ShowError(msg);
                return null;
            }
            if (Native.IsElevated((uint)Process.GetCurrentProcess().Id) == false && Native.IsElevated(window.ProcessId) == true)
            {
                string msg = "目标程序以管理员权限运行。请以管理员身份重新打开面板。";
                logger.Write("校准", msg);
                ShowError(msg);
                return null;
            }
            return window;
        }

        private bool Calibrate(Action after, TaskDefinition task = null)
        {
            if (Busy) return false;
            Window window = GetTargetWindow();
            if (window == null) return false;
            bool usePreset = program.WindowWidth > 0 && program.WindowHeight > 0 && program.WindowDpi > 0;
            int width = task != null ? task.WindowWidth : usePreset ? program.WindowWidth : window.Width;
            int height = task != null ? task.WindowHeight : usePreset ? program.WindowHeight : window.Height;
            uint dpi = task != null ? task.WindowDpi : usePreset ? program.WindowDpi : window.Dpi;
            if (window.Dpi != dpi)
            {
                string msg = String.Format("当前 {0} DPI，建议使用 {1:0.#}% 显示缩放（{2} DPI）。", window.Dpi, dpi * 100.0 / 96, dpi)
                    + (task == null ? "也可重新设置录制尺寸。" : "保留当前缩放可选「适配窗口」。");
                logger.Write("校准", msg);
                ShowError(msg);
                return false;
            }
            if (window.Width != width || window.Height != height)
            {
                Screen display = Screen.FromHandle(window.Handle);
                if (!RequestSize(window, width, height, display.WorkingArea) && !RequestSize(window, width, height, display.Bounds))
                {
                    string msg = "无法调整到 " + FormatSize(width, height, dpi) + "。请还原窗口。";
                    if (task != null) msg += LayoutAdvice(task, window) + " 也可选「适配窗口」。";
                    logger.Write("校准", msg);
                    ShowError(msg);
                    return false;
                }
            }
            target = new Window { Handle = window.Handle, ProcessId = window.ProcessId, Width = width, Height = height, Dpi = dpi };
            overlayAnchor = target;
            overlayHoldUntil = 0;
            calibrated = after;
            stableSince = -1;
            calibrationDeadline = clock.ElapsedMilliseconds + 3000;
            ShowStatus("正在校验窗口尺寸…");
            UpdateOverlay("正在校验窗口尺寸…", Blue);
            UpdateButtons();
            return true;
        }

        private static bool RequestSize(Window window, int width, int height, Rectangle bounds)
        {
            return Native.RequestClientSize(window, width, height,
                bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        }

        private void PreparePlayback(IEnumerable<TaskDefinition> selection)
        {
            if (!keysReady || Busy) return;
            var enabled = selection.Where(task => task != null && task.Enabled).ToList();
            if (enabled.Count == 0) return;
            if (enabled.Count > 1 && settings.ShuffleQueue)
            {
                for (int i = enabled.Count - 1; i > 0; i--)
                {
                    int swap = humanizer.NextInt(0, i + 1);
                    TaskDefinition tmp = enabled[i];
                    enabled[i] = enabled[swap];
                    enabled[swap] = tmp;
                }
                logger.Write("队列", "已打乱本次执行顺序：" + String.Join(" -> ", enabled.Select(t => t.Name).ToArray()));
            }
            queueTotal = enabled.Count;
            foreach (TaskDefinition task in enabled) pendingTasks.Enqueue(task);
            logger.Write("队列", String.Format("开始回放队列，共 {0} 个已启用任务", queueTotal));
            StartNextTask();
        }

        private void RunFromStep()
        {
            if (Busy || !keysReady || Selected == null || !Selected.Enabled || SelectedStep < 0) return;
            var trial = Selected.Copy(Selected.Name);
            trial.Enabled = true;
            trial.Rounds = trial.LoopRuns = 1;
            trial.StartCheck = null;
            trial.OnFailure = "stop";
            queueTotal = 1;
            pendingTasks.Enqueue(trial);
            StartNextTask(false, SelectedStep);
        }

        private void StartNextTask(bool autoStart = false, int fromStep = -1)
        {
            playback = null;
            TaskDefinition task = pendingTasks.Dequeue();
            if (!Calibrate(delegate
            {
                Window window = target;
                playback = new Playback(task,
                    delegate(ScreenCheck check) { return ScreenProbe.Evaluate(window, check); },
                    delegate { if (String.IsNullOrEmpty(task.Steps[0].Key)) Native.TryMove(window, new Native.Point { X = task.Steps[0].X, Y = task.Steps[0].Y }); },
                    logger.Write, humanizer);
                paused = false;
                playback.FailureCapture = SaveFailure;
                if (fromStep >= 0) playback.StartAt(fromStep);
                if (autoStart) playback.StartAuto(clock.ElapsedMilliseconds);
                ShowPlayback();
            }, task)) ResetRun();
        }

        private void TogglePause()
        {
            if (playback == null) return;
            if (!paused && (playback.Phase == PlaybackPhase.AwaitingStart
                || playback.Phase == PlaybackPhase.AwaitingStep
                || playback.Phase == PlaybackPhase.AwaitingRound))
                return;
            long now = clock.ElapsedMilliseconds;
            if (!paused)
            {
                if (drag != null || clickInput != null || wheelInput != null)
                {
                    ReleaseAction();
                    playback.InterruptDrag();
                }
                paused = true;
                pausedAt = now;
                logger.Write("暂停", String.Format("任务「{0}」第 {1} 轮第 {2} 步已暂停",
                    playback.Task.Name, playback.Round, playback.Position + 1));
                ShowStatus("已暂停。按 Ctrl+Shift+F7 或点「继续」恢复。");
                UpdateOverlay("已暂停 · 按 Ctrl+Shift+F7 或点「继续」恢复", Amber);
            }
            else
            {
                if (!Native.IsReady(target))
                {
                    ShowStatus("请先切回目标窗口，再按 Ctrl+Shift+F7 继续。");
                    UpdateOverlay("请先切回目标窗口，再按 Ctrl+Shift+F7 继续", Amber);
                    return;
                }
                paused = false;
                playback.Shift(now - pausedAt);
                logger.Write("继续", String.Format("任务「{0}」已恢复", playback.Task.Name));
                ShowPlayback();
            }
            UpdateButtons();
        }

        private void ArmRecording(TaskDefinition task, int index, bool insert, bool whole = false)
        {
            if (!keysReady || (task != null && !whole && index < 0)) return;
            Calibrate(delegate
            {
                replaceTask = task;
                replaceIndex = index;
                insertAfter = insert;
                replaceWhole = whole;
                recordArmed = true;
                string msg = task == null ? "切到目标窗口的起始画面，按 Ctrl+Shift+F8 开始录制。" :
                    whole ? String.Format("切到起始画面，按 Ctrl+Shift+F8 开始重录「{0}」，录完按 Ctrl+Shift+F9。", task.Name) :
                    insert ? "切到要插入的页面，按 Ctrl+Shift+F8 开始录制，录完按 Ctrl+Shift+F9。" :
                    "切到要重录的步骤所在页面，按 Ctrl+Shift+F8，然后执行一次操作。";
                ShowStatus(msg);
                UpdateOverlay(msg, Amber);
            }, whole ? null : task);
        }

        private void ArmTestStep(bool inspect)
        {
            if (!keysReady || Selected == null || SelectedStep < 0) return;
            TaskDefinition task = Selected;
            int index = SelectedStep;
            Calibrate(delegate
            {
                testStep = task.Steps[index];
                testIndex = index;
                sampleOnly = inspect;
                string msg = inspect ? String.Format("第 {0} 步 · 切到{1}画面，按 Ctrl+Shift+F8 取色一次，不会点击。", index + 1,
                    testStep.PreCheck != null && testStep.PreCheck.Enabled ? "点前" : "点后") : String.Format("切到第 {0} 步所在的页面，按 Ctrl+Shift+F8 试一次。", index + 1);
                ShowStatus(msg);
                UpdateOverlay(msg, Amber);
            }, task);
        }

        private void StartPick(TaskDefinition task, int sampleSize, Action<int, int, int> onPicked, Action<string, bool> onStatus)
        {
            if (!keysReady)
            {
                if (onStatus != null) onStatus("全局快捷键未就绪，无法拾取。", false);
                return;
            }
            CancelPick();
            pickSampleSize = Math.Min(120, Math.Max(4, sampleSize));
            pickStatus = onStatus;
            if (!Calibrate(delegate
            {
                pickSuccess = onPicked;
                string msg = "切到目标窗口，悬停在目标位置后按 Ctrl+Shift+F8 取色。";
                ShowStatus(msg);
                UpdateOverlay(msg, Amber);
                if (pickStatus != null) pickStatus(msg, true);
            }, task))
            {
                pickStatus = null;
                if (onStatus != null) onStatus(status.Text, false);
            }
        }

        private void CancelPick()
        {
            if (pickSuccess == null && regionPick == null && pickStatus == null && calibrated == null) return;
            pickSuccess = null;
            regionPick = null;
            pickStatus = null;
            if (calibrated != null) calibrated = null;
            target = null;
            HideOverlay();
            UpdateButtons();
        }

        private void StartRegionPick(TaskDefinition task, Form owner, bool ellipse,
            Action<ClickRegion, Bitmap> onPicked, Action<string, bool> onStatus)
        {
            CancelPick();
            pickStatus = onStatus;
            if (!Calibrate(delegate
            {
                regionPick = delegate { DrawClickRegion(owner, ellipse, onPicked, onStatus); };
                string msg = "切到目标页面，按 Ctrl+Shift+F8 开始圈定范围。";
                ShowStatus(msg);
                UpdateOverlay(msg, Amber);
                onStatus(msg, true);
            }, task))
            {
                pickStatus = null;
                onStatus(status.Text, false);
            }
        }

        private void DrawClickRegion(Form owner, bool ellipse, Action<ClickRegion, Bitmap> onPicked, Action<string, bool> onStatus)
        {
            HideOverlay();
            Point origin;
            if (!Native.IsReady(target) || !PanelInput.TryGetClientOrigin(target.Handle, out origin))
                return;
            var bounds = new Rectangle(origin.X, origin.Y, target.Width, target.Height);
            if (!SystemInformation.VirtualScreen.Contains(bounds))
            {
                const string msg = "请让目标窗口的内容区完整显示，再按 Ctrl+Shift+F8。";
                ShowStatus(msg);
                onStatus(msg, true);
                return;
            }
            ClickRegion result = null;
            using (var preview = Captures.Grab(target, 0, 0, true))
            {
                if (preview == null)
                {
                    CancelPick();
                    onStatus("无法读取画面，请检查目标窗口是否被遮挡。", false);
                    return;
                }
                try
                {
                    using (var dialog = new RegionSelectionForm(preview, bounds, ellipse))
                    {
                        regionDialog = dialog;
                        if (dialog.ShowDialog(owner) == DialogResult.OK) result = dialog.Selection;
                    }
                }
                catch (Win32Exception)
                {
                    onStatus("无法截取目标窗口。请确认窗口可见后再试。", false);
                    CancelPick();
                    return;
                }
                finally { regionDialog = null; }
                if (result != null) onPicked(result, preview);
            }
            CancelPick();
            onStatus(result == null ? "已取消圈定。" : "已圈定 " + result + "。保存任务后生效。", false);
        }

        private void ExecutePick()
        {
            Native.Point point;
            if (!Native.RecordPoint(target, out point))
            {
                string err = "请把鼠标移到窗口内容区内后再按 Ctrl+Shift+F8 拾取。";
                ShowError(err);
                UpdateOverlay(err, Amber);
                return;
            }
            int half = pickSampleSize / 2;
            int x = Math.Min(target.Width - pickSampleSize + half, Math.Max(half, point.X));
            int y = Math.Min(target.Height - pickSampleSize + half, Math.Max(half, point.Y));
            int color;
            if (!ScreenProbe.TrySample(target, x, y, pickSampleSize, out color))
            {
                string err = "取色失败，请确认目标窗口未被遮挡。";
                ShowError(err);
                UpdateOverlay(err, Amber);
                return;
            }
            Action<int, int, int> cb = pickSuccess;
            Action<string, bool> notify = pickStatus;
            ResetRun();
            string msg = String.Format("已拾取 ({0}, {1}) 期望色 #{2:X6}。", x, y, color);
            logger.Write("拾取", msg);
            ShowStatus(msg);
            HoldOverlay(msg, Green);
            cb(x, y, color);
            if (notify != null) notify(msg, false);
        }

        private void ArmPickWindow()
        {
            if (!keysReady || Busy) return;
            windowPickArmed = true;
            string msg = "切到你要采样的目标窗口，按 Ctrl+Shift+F8 直接指定（Ctrl+Shift+F9 取消）。";
            ShowStatus(msg);
            UpdateOverlay(msg, Amber);
            UpdateButtons();
        }

        private void ExecuteWindowPick()
        {
            string exePath;
            string title;
            string reason;
            Window win = Native.InspectForeground(out exePath, out title, out reason);
            if (win == null || String.IsNullOrWhiteSpace(exePath))
            {
                string err = "无法识别当前前台窗口：" + (reason ?? "请切换到有效的目标窗口后再试。");
                ShowError(err);
                UpdateOverlay(err, Amber);
                return;
            }
            if (win.ProcessId == (uint)Process.GetCurrentProcess().Id)
            {
                string err = "当前前台是任务面板自己，请先切到目标窗口再按 Ctrl+Shift+F8。";
                ShowError(err);
                UpdateOverlay(err, Amber);
                return;
            }
            if (Native.IsElevated((uint)Process.GetCurrentProcess().Id) == false && Native.IsElevated(win.ProcessId) == true)
            {
                ResetRun();
                string err = "目标窗口以管理员权限运行，请以管理员身份重新打开面板后再指定。";
                logger.Write("指定窗口", err);
                HoldOverlay(err, Red);
                ShowError(err);
                return;
            }
            ResetRun();
            SelectExecutable(exePath, win, title);
            string displayTitle = String.IsNullOrWhiteSpace(title) ? Path.GetFileName(exePath) : title;
            string okMsg = String.Format("已指定目标窗口：{0}（{1}，{2}×{3} @ {4} DPI）。",
                displayTitle, Path.GetFileName(exePath), win.Width, win.Height, win.Dpi);
            logger.Write("指定窗口", okMsg + " -> " + exePath);
            HoldOverlay(okMsg, Green);
            ShowStatus(okMsg);
        }

        private void Confirm()
        {
            if (paused || testing || testVerifying || regionDialog != null) return;
            if (windowPickArmed)
            {
                ExecuteWindowPick();
                return;
            }
            if (playback == null && !recordArmed && regionPick == null && testStep == null && pickSuccess == null) return;
            if (!Native.IsReady(target))
            {
                string msg = "请切回尺寸正确的目标窗口后再按 Ctrl+Shift+F8。";
                ShowError(msg);
                UpdateOverlay(msg, Amber);
                return;
            }
            if (regionPick != null)
            {
                regionPick();
                return;
            }
            if (pickSuccess != null)
            {
                ExecutePick();
                return;
            }
            if (testStep != null)
            {
                if (sampleOnly)
                {
                    bool pre = testStep.PreCheck != null && testStep.PreCheck.Enabled;
                    CheckOutcome primary = ScreenProbe.Evaluate(target, pre ? testStep.PreCheck : testStep.Check);
                    CheckOutcome other = pre && testStep.Alternative != null && testStep.Alternative.Enabled
                        ? ScreenProbe.Evaluate(target, testStep.Alternative) : null;
                    bool passed = primary.Passed || (other != null && other.Passed);
                    string summary = String.Format("第 {0} 步 · {1} {2}（{3}）", testIndex + 1,
                        pre ? "点前" : "点后", primary.Passed ? "匹配" : "未匹配", primary.Summary);
                    if (other != null) summary += " · 备选" + (other.Passed ? "匹配" : "未匹配") + "（" + other.Summary + "）";
                    logger.Write("只验画面", summary);
                    ResetRun();
                    HoldOverlay(passed ? "画面匹配，未执行操作" : "画面未匹配，请检查取色", passed ? Green : Red);
                    ShowStatus(summary, !passed);
                    return;
                }
                testing = true;
                RunTestStep();
                return;
            }
            if (recordArmed)
            {
                mouse.Images = settings.CaptureSteps ? captures : null;
                mouse.Start(target, replaceTask != null && !insertAfter && !replaceWhole);
                recordArmed = false;
                logger.Write("录制", replaceTask == null ? "开始录制新任务" :
                    (replaceWhole ? String.Format("开始重录任务「{0}」", replaceTask.Name) :
                    (insertAfter ? "开始插入录制" : String.Format("开始重录第 {0} 步", replaceIndex + 1))));
                ShowStatus("正在录制鼠标操作" + (recordKeys.Checked ? "和控制键" : "") + "。按 Ctrl+Shift+F9 结束。");
                UpdateOverlay("正在录制 · 操作目标窗口（点击/拖拽/滚轮），按 Ctrl+Shift+F9 结束", Red);
            }
            else
            {
                queueNote = null;
                playback.Confirm(clock.ElapsedMilliseconds, true);
                ShowPlayback();
            }
            UpdateButtons();
        }

        private void RunTestStep()
        {
            Step step = testStep;
            int index = testIndex;
            Window window = target;
            bool? sent = Send(window, step);
            if (!sent.HasValue)
            {
                string kind = !String.IsNullOrEmpty(step.Key) ? "按键 " + step.Key : step.IsDrag ? "拖拽" : step.IsWheel ? "滚轮" : step.RightClick ? "右键单击" : "左键单击";
                ShowStatus("正在测试" + kind + "。按 Ctrl+Shift+F9 停止。");
                UpdateOverlay("正在测试" + kind + " · Ctrl+Shift+F9 停止", Blue);
                return;
            }
            if (!sent.Value)
            {
                SaveFailure();
                string failMsg = "测试输入没有送达目标窗口。";
                logger.Write("测试", String.Format("第 {0} 步发送失败", index + 1));
                ResetRun();
                HoldOverlay(failMsg, Red);
                ShowError(failMsg);
                return;
            }
            if (step.Check != null && step.Check.Enabled)
            {
                testing = false;
                testVerifying = true;
                testOutcome = null;
                testDue = clock.ElapsedMilliseconds + 300;
                testDeadline = testDue + step.Check.TimeoutMs;
                logger.Write("测试", String.Format("第 {0} 步已执行，开始校验（期望 #{1:X6}，容差 {2}）",
                    index + 1, step.Check.Color, step.Check.Tolerance));
                string waitMsg = String.Format("已执行第 {0} 步，正在校验画面…", index + 1);
                ShowStatus(waitMsg);
                UpdateOverlay(waitMsg, Blue);
                return;
            }
            string okMsg = String.Format("已试过第 {0} 步，请看窗口画面是否正确。", index + 1);
            logger.Write("测试", String.Format("第 {0} 步已执行（无校验）", index + 1));
            ResetRun();
            HoldOverlay(okMsg, Green);
            ShowStatus(okMsg);
        }

        private bool? Send(Window window, Step step)
        {
            if (!String.IsNullOrEmpty(step.Key))
            {
                // The F8 confirmation may still have Ctrl and Shift held down.
                if (Native.Modified())
                {
                    if (keyDeadline == 0) keyDeadline = clock.ElapsedMilliseconds + 1500;
                    return clock.ElapsedMilliseconds < keyDeadline ? (bool?)null : false;
                }
                keyDeadline = 0;
                return Native.Tap(window, Step.Code(step.Key));
            }
            if (step.IsWheel)
            {
                if (!humanizer.MotionEnabled)
                {
                    var pt = new Native.Point {
                        X = humanizer.JitterCoord(step.X, window.Width, step.JitterPx),
                        Y = humanizer.JitterCoord(step.Y, window.Height, step.JitterPx)
                    };
                    return Native.TryWheel(window, pt, step.WheelDelta.Value);
                }
                if (wheelInput == null)
                {
                    var pt = new Native.Point {
                        X = humanizer.JitterCoord(step.X, window.Width, step.JitterPx),
                        Y = humanizer.JitterCoord(step.Y, window.Height, step.JitterPx)
                    };
                    int hoverMs = humanizer.NextInt(15, 51);
                    int seed = humanizer.NextInt(1, Int32.MaxValue);
                    wheelInput = Native.BeginHumanWheel(window, pt, step.WheelDelta.Value, hoverMs, seed);
                    return wheelInput == null ? false : (bool?)null;
                }
                bool? wheelResult = wheelInput.Update();
                if (wheelResult.HasValue) ReleaseAction();
                return wheelResult;
            }
            if (!step.IsDrag)
            {
                if (step.RightClick) return Native.TryClick(window, ResolveClickPoint(window, step), true);
                if (!humanizer.MotionEnabled)
                {
                    return Native.TryClick(window, ResolveClickPoint(window, step));
                }
                if (clickInput == null)
                {
                    Native.Point pt = ResolveClickPoint(window, step);
                    int holdMs = humanizer.NextInt(40, 105);
                    int hoverMs = humanizer.NextInt(15, 56);
                    int seed = humanizer.NextInt(1, Int32.MaxValue);
                    clickInput = Native.BeginHumanClick(window, pt, holdMs, hoverMs, seed);
                    return clickInput == null ? false : (bool?)null;
                }
                bool? clickResult = clickInput.Update();
                if (clickResult.HasValue) ReleaseAction();
                return clickResult;
            }
            if (drag == null)
            {
                var from = new Native.Point {
                    X = humanizer.JitterCoord(step.X, window.Width, step.JitterPx),
                    Y = humanizer.JitterCoord(step.Y, window.Height, step.JitterPx)
                };
                var to = new Native.Point {
                    X = humanizer.JitterCoord(step.X2.Value, window.Width, step.JitterPx),
                    Y = humanizer.JitterCoord(step.Y2.Value, window.Height, step.JitterPx)
                };
                int dragMs = humanizer.JitterDrag(step.DragMs ?? 300);
                if (!humanizer.MotionEnabled)
                {
                    drag = Native.BeginDrag(window, from, to, dragMs);
                }
                else
                {
                    int dx = to.X - from.X;
                    int dy = to.Y - from.Y;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    double scale = (humanizer.NextInt(0, 2) == 0 ? 1.0 : -1.0) * (0.08 + humanizer.NextInt(0, 10) / 100.0);
                    int curveX = len > 1 ? (int)Math.Round(-dy * scale) : 0;
                    int curveY = len > 1 ? (int)Math.Round(dx * scale) : 0;
                    int preHold = humanizer.NextInt(25, 75);
                    int postHold = humanizer.NextInt(25, 75);
                    drag = Native.BeginHumanDrag(window, from, to, dragMs, curveX, curveY, preHold, postHold,
                        humanizer.NextInt(1, Int32.MaxValue));
                }
                return drag == null ? false : (bool?)null;
            }
            bool? result = drag.Update();
            if (result.HasValue) ReleaseAction();
            return result;
        }

        private Native.Point ResolveClickPoint(Window window, Step step)
        {
            int x, y;
            humanizer.ResolveClickPoint(step, window.Width, window.Height, out x, out y);
            return new Native.Point { X = x, Y = y };
        }

        private void ReleaseAction()
        {
            keyDeadline = 0;
            if (drag != null)
            {
                drag.Dispose();
                drag = null;
            }
            if (clickInput != null)
            {
                clickInput.Dispose();
                clickInput = null;
            }
            wheelInput = null;
        }

        private void Tick()
        {
            long now = clock.ElapsedMilliseconds;
            if (!Busy && overlayHoldUntil > 0 && now >= overlayHoldUntil)
            {
                overlayHoldUntil = 0;
                HideOverlay();
            }
            if (calibrated != null)
            {
                if (Native.HasLayout(target))
                {
                    if (stableSince < 0) stableSince = now;
                    if (now - stableSince >= 200)
                    {
                        Action next = calibrated;
                        calibrated = null;
                        next();
                        UpdateButtons();
                        return;
                    }
                }
                else stableSince = -1;
                if (now >= calibrationDeadline)
                {
                    Action<string, bool> notify = pickStatus;
                    string expected = FormatSize(target.Width, target.Height, target.Dpi);
                    ResetRun();
                    string msg = "目标窗口没有稳定达到 " + expected + "。请检查窗口模式和显示器缩放。";
                    logger.Write("校准", msg);
                    HoldOverlay(msg, Red);
                    ShowError(msg);
                    if (notify != null) notify(msg, false);
                }
                return;
            }
            if (mouse.Active)
            {
                if (!Native.HasLayout(target))
                {
                    EndRecording();
                    return;
                }
                if (recordKeys.Checked) mouse.PollControls();
                mouse.FlushImages();
                if (replaceTask != null && !insertAfter && !replaceWhole && mouse.SingleStepFinished)
                {
                    EndRecording();
                    return;
                }
                string recMsg = String.Format("正在录制，已记下 {0} 步" + (recordKeys.Checked ? "（含控制键）" : "") + "。Ctrl+Shift+F9 结束。", mouse.Steps.Count);
                ShowStatus(recMsg);
                UpdateOverlay(recMsg, Red);
                return;
            }
            if (testStep != null)
            {
                if (!Native.HasLayout(target) || ((testing || testVerifying) && !Native.IsReady(target)))
                {
                    string cancelMsg = "目标窗口焦点、尺寸或缩放发生变化，测试已取消。";
                    logger.Write("测试", cancelMsg);
                    ResetRun();
                    HoldOverlay(cancelMsg, Red);
                    ShowError(cancelMsg);
                }
                else if (testing) RunTestStep();
                else if (testVerifying && now >= testDue)
                {
                    testOutcome = ScreenProbe.Evaluate(target, testStep.Check);
                    if (testOutcome.Passed)
                    {
                        string okMsg = String.Format("第 {0} 步测试通过（{1}）。", testIndex + 1, testOutcome.Summary);
                        logger.Write("测试", okMsg);
                        ResetRun();
                        HoldOverlay(okMsg, Green);
                        ShowStatus(okMsg);
                    }
                    else if (now >= testDeadline)
                    {
                        SaveFailure();
                        string failMsg = String.Format("第 {0} 步已触发，但画面校验超时（{1}）。", testIndex + 1, testOutcome.Summary);
                        logger.Write("测试", failMsg);
                        ResetRun();
                        HoldOverlay(failMsg, Red);
                        ShowError(failMsg);
                    }
                    else testDue = Math.Min(testDeadline, now + 150);
                }
                return;
            }
            if (playback == null) return;
            if (paused) return;
            Window window = target;
            playback.Tick(delegate { return clock.ElapsedMilliseconds; }, Native.IsReady(target),
                delegate(Step step) { return Send(window, step); });
            ShowPlayback();
        }

        private void ShowPlayback()
        {
            string task = queueTotal > 1
                ? String.Format("任务 {0}/{1} · {2}", queueTotal - pendingTasks.Count, queueTotal, playback.Task.Name)
                : playback.Task.Name;
            Step currentStep = playback.Position < playback.Task.Steps.Count ? playback.Task.Steps[playback.Position] : null;
            string stepTag = currentStep == null || String.IsNullOrWhiteSpace(currentStep.Name)
                ? String.Empty : " (" + currentStep.Name.Trim() + ")";
            string progress = task + String.Format(" · 第 {0}/{1} 轮 · 第 {2}/{3} 步{4}", playback.Round, playback.Task.Rounds,
                playback.Position + 1, playback.Task.Steps.Count, stepTag);
            if (playback.Attempt > 1) progress += String.Format(
                playback.Phase == PlaybackPhase.AwaitingStep ? " · 等待第 {0} 次尝试" : " · 第 {0} 次尝试", playback.Attempt);
            if (playback.Task.LoopRuns > 1 && playback.Position + 1 >= playback.Task.LoopStart
                && playback.Position + 1 <= playback.Task.LoopEnd)
                progress += String.Format(" · 循环 {0}/{1}", playback.LoopRun, playback.Task.LoopRuns);
            switch (playback.Phase)
            {
                case PlaybackPhase.AwaitingStart:
                {
                    string prefix = String.IsNullOrEmpty(queueNote) ? String.Empty : queueNote + "  ";
                    string msg = playback.Note ?? (prefix + task + " · 切到任务起始画面，按 Ctrl+Shift+F8 确认后开始倒计时。");
                    ShowStatus(msg);
                    UpdateOverlay(msg, Amber);
                    break;
                }
                case PlaybackPhase.VerifyingStart:
                {
                    string msg = task + " · 正在检查设定的起始画面…";
                    ShowStatus(msg);
                    UpdateOverlay(msg, Blue);
                    break;
                }
                case PlaybackPhase.RoundDelay:
                {
                    long rem = Math.Max(0, playback.Due - clock.ElapsedMilliseconds);
                    string msg = String.Format("{0} · {1:0.0} 秒后开始下一轮…", progress, rem / 1000.0);
                    ShowStatus(msg);
                    UpdateOverlay(msg, Blue);
                    break;
                }
                case PlaybackPhase.AwaitingStep:
                {
                    string msg = progress + " · " + (playback.Note ?? "检查当前页面后按 Ctrl+Shift+F8 继续。");
                    ShowStatus(msg);
                    UpdateOverlay(msg, Amber);
                    break;
                }
                case PlaybackPhase.Acting:
                {
                    string msg = progress + " · 正在操作。Ctrl+Shift+F7 暂停，Ctrl+Shift+F9 停止。";
                    ShowStatus(msg);
                    UpdateOverlay(msg, Blue);
                    break;
                }
                case PlaybackPhase.VerifyingStep:
                {
                    string msg = progress + " · 本步操作已发出，正在检查结果，尚未继续。";
                    ShowStatus(msg);
                    UpdateOverlay(msg, Blue);
                    break;
                }
                case PlaybackPhase.WaitingPreCheck:
                {
                    long left = Math.Max(0, playback.Deadline - clock.ElapsedMilliseconds);
                    string msg = String.Format("{0} · 正在等待目标画面出现（剩余 {1:0.0} 秒）…", progress, left / 1000.0);
                    ShowStatus(msg);
                    UpdateOverlay(msg, Blue);
                    break;
                }
                case PlaybackPhase.AwaitingRound:
                {
                    string msg = progress + " · 切到任务起始画面后按 Ctrl+Shift+F8 开始下一轮。";
                    ShowStatus(msg);
                    UpdateOverlay(msg, Amber);
                    break;
                }
                case PlaybackPhase.Playing:
                {
                    long remaining = Math.Max(0, playback.Due - clock.ElapsedMilliseconds);
                    string msg = String.Format("{0} · {1:0.0} 秒后操作。Ctrl+Shift+F9 停止。", progress, remaining / 1000.0);
                    ShowStatus(msg);
                    UpdateOverlay(msg, Blue);
                    break;
                }
                case PlaybackPhase.Finished:
                    if (playback.Skipped)
                    {
                        string note = playback.Note;
                        if (pendingTasks.Count > 0)
                        {
                            queueNote = note;
                            StartNextTask();
                        }
                        else
                        {
                            ResetRun();
                            HoldOverlay(note, Amber);
                            ShowStatus(note);
                        }
                        break;
                    }
                    if (pendingTasks.Count > 0)
                    {
                        StartNextTask(true);
                        break;
                    }
                    bool wasQueue = queueTotal > 1;
                    string doneMsg = wasQueue ? "队列点击序列已完成，请检查结果。" : "点击序列已完成，请检查结果。";
                    logger.Write("队列", doneMsg);
                    ResetRun();
                    HoldOverlay(doneMsg, Green);
                    ShowStatus(doneMsg);
                    break;
                case PlaybackPhase.Stopped:
                    string reason = playback.StopReason;
                    string stopMsg = "已停止。 " + reason;
                    ResetRun();
                    HoldOverlay(stopMsg, Red);
                    ShowError(stopMsg);
                    break;
            }
            UpdateButtons();
        }

        private void StopOrSaveRecording()
        {
            if (regionDialog != null)
            {
                regionDialog.DialogResult = DialogResult.Cancel;
                return;
            }
            if (mouse.Active) EndRecording();
            else if (Busy)
            {
                if (playback != null) logger.Write("停止", String.Format("用户手动停止任务「{0}」", playback.Task.Name));
                else if (testStep != null) logger.Write("测试", "用户手动停止测试");
                else if (pickSuccess != null) logger.Write("拾取", "用户取消拾取");
                else if (windowPickArmed) logger.Write("指定窗口", "用户取消指定窗口");
                else if (regionPick != null) logger.Write("拾取", "用户取消圈定点击浮动范围");
                Action<string, bool> notify = pickStatus;
                ResetRun();
                string msg = "已停止。";
                HoldOverlay(msg, Amber);
                ShowStatus(msg);
                if (notify != null) notify("已取消拾取。", false);
            }
        }

        private void EndRecording()
        {
            Window recordedWindow = target;
            var steps = new List<Step>(mouse.Steps);
            TaskDefinition edited = replaceTask;
            int position = replaceIndex;
            bool insert = insertAfter;
            bool whole = replaceWhole;
            ResetRun();
            if (steps.Count == 0)
            {
                logger.Write("录制", "录制结束，未采集到步骤");
                ShowStatus(whole ? "录制结束，没有采集到目标窗口内的操作，原任务保持不变。" : "录制结束，没有采集到目标窗口内的点击。");
                return;
            }
            logger.Write("录制", String.Format("录制结束，采集 {0} 步", steps.Count));
            if (edited == null)
            {
                var draft = new TaskDefinition {
                    Name = UniqueName("新录制任务"), Steps = steps,
                    WindowWidth = recordedWindow.Width, WindowHeight = recordedWindow.Height, WindowDpi = recordedWindow.Dpi
                };
                ShowStatus(String.Format("录制结束，共 {0} 步。", steps.Count));
                if (EditTask(draft, -1)) return;
                if (MessageBox.Show(this, "录制还没有保存。是否直接保存为任务？", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1) != DialogResult.Yes)
                {
                    ShowStatus("录制已放弃。");
                    return;
                }
                var kept = new List<TaskDefinition>(tasks);
                kept.Add(draft);
                SaveTaskList(kept, kept.Count - 1, "已保存为「" + draft.Name + "」，可以稍后编辑。");
                return;
            }
            int taskIndex = tasks.IndexOf(edited);
            if (whole)
            {
                if (taskIndex < 0)
                {
                    ShowStatus("要重录的任务已经不存在，这次录制没有保存。");
                    return;
                }
                TaskDefinition draft = edited.Copy(edited.Name);
                draft.Enabled = edited.Enabled;
                draft.Steps = steps;
                draft.WindowWidth = recordedWindow.Width;
                draft.WindowHeight = recordedWindow.Height;
                draft.WindowDpi = recordedWindow.Dpi;
                draft.StartCheck = null;
                if (draft.LoopRuns > 1 && draft.LoopEnd > steps.Count)
                {
                    if (draft.LoopStart <= steps.Count) draft.LoopEnd = steps.Count;
                    else { draft.LoopRuns = 1; draft.LoopStart = 1; draft.LoopEnd = 1; }
                }
                ShowStatus(String.Format("重录完成，共 {0} 步。", steps.Count));
                if (EditTask(draft, taskIndex, "重录任务 - 确认保存")) return;
                if (MessageBox.Show(this, "重录结果还没有保存。是否直接覆盖原任务「" + edited.Name + "」？", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    ShowStatus("已放弃重录，原任务保持不变。");
                    return;
                }
                var updated = new List<TaskDefinition>(tasks);
                updated[taskIndex] = draft;
                SaveTaskList(updated, taskIndex, "已用重录结果更新「" + draft.Name + "」。");
                return;
            }
            if (taskIndex < 0 || position < 0 || position >= edited.Steps.Count)
            {
                ShowStatus("要重录的步骤已经不存在，这次录制没有保存。");
                return;
            }
            if (insert)
            {
                List<Step> previousSteps = edited.Steps;
                int previousLoopStart = edited.LoopStart;
                int previousLoopEnd = edited.LoopEnd;
                try
                {
                    var merged = edited.Copy(edited.Name).Steps;
                    foreach (Step original in merged)
                    {
                        if (original.NextTarget > position + 1) original.NextTarget += steps.Count;
                        if (original.AlternativeTarget > position + 1) original.AlternativeTarget += steps.Count;
                    }
                    merged.InsertRange(position + 1, steps);
                    edited.Steps = merged;
                    if (position + 1 < edited.LoopStart) edited.LoopStart += steps.Count;
                    if (position + 1 < edited.LoopEnd) edited.LoopEnd += steps.Count;
                    store.Save(tasks);
                }
                catch
                {
                    edited.Steps = previousSteps;
                    edited.LoopStart = previousLoopStart;
                    edited.LoopEnd = previousLoopEnd;
                    throw;
                }
                ReloadTasks(taskIndex);
                stepList.Items[position + 1].Selected = true;
                stepList.Items[position + 1].EnsureVisible();
                ShowStatus(String.Format("已在第 {0} 步之后插入 {1} 步。", position + 1, steps.Count));
                return;
            }
            Step previous = edited.Steps[position];
            try
            {
                edited.Steps[position] = new Step {
                    Name = previous.Name,
                    X = steps[0].X, Y = steps[0].Y, X2 = steps[0].X2, Y2 = steps[0].Y2, DragMs = steps[0].DragMs,
                    PreviewId = steps[0].PreviewId, Key = steps[0].Key, NextTarget = previous.NextTarget, AlternativeTarget = previous.AlternativeTarget,
                    RightClick = steps[0].RightClick, WheelDelta = steps[0].WheelDelta,
                    WaitMs = previous.WaitMs, Confirm = previous.Confirm, JitterPx = previous.JitterPx,
                    Region = String.IsNullOrEmpty(steps[0].Key) && !steps[0].IsDrag && !steps[0].IsWheel && previous.Region != null
                        && previous.Region.Contains(steps[0].X, steps[0].Y) ? previous.Region : null,
                    Alternative = previous.Alternative, SkipIfAbsent = previous.SkipIfAbsent,
                    PreCheck = previous.PreCheck, Check = previous.Check
                };
                store.Save(tasks);
            }
            catch
            {
                edited.Steps[position] = previous;
                throw;
            }
            ReloadTasks(taskIndex);
            stepList.Items[position].Selected = true;
            stepList.Items[position].EnsureVisible();
            ShowStatus(String.Format("已保存第 {0} 步的新坐标。", position + 1));
        }

        private string UniqueName(string baseName)
        {
            string name = baseName;
            for (int number = 2; tasks.Any(task => task.Name == name); number++)
                name = baseName + " " + number;
            return name;
        }

        private bool EditTask(TaskDefinition task, int index, string dialogTitle = null)
        {
            if (task == null || Busy) return false;
            int keepStep = task == Selected ? SelectedStep : -1;
            string title = dialogTitle ?? (index < 0 ? "保存新任务" : "编辑任务");
            using (var editor = new TaskEditor(task, title,
                delegate(TaskDefinition edited)
                {
                    var updated = new List<TaskDefinition>(tasks);
                    if (index < 0) updated.Add(edited);
                    else updated[index] = edited;
                    store.Save(updated);
                    tasks = updated;
                },
                delegate(int size, Action<int, int, int> picked, Action<string, bool> status) { StartPick(task, size, picked, status); },
                CancelPick, keysReady,
                delegate(Form owner, bool ellipse, Action<ClickRegion, Bitmap> picked, Action<string, bool> status)
                {
                    StartRegionPick(task, owner, ellipse, picked, status);
                }))
            {
                editor.Images = captures;
                editor.InitialStep = keepStep;
                if (editor.ShowDialog(this) != DialogResult.OK) return false;
                keepStep = editor.SavedStep;
            }
            ReloadTasks(index < 0 ? tasks.Count - 1 : index);
            if (keepStep >= 0 && keepStep < stepList.Items.Count)
            {
                stepList.Items[keepStep].Selected = true;
                stepList.Items[keepStep].EnsureVisible();
            }
            ShowStatus("任务已保存。");
            return true;
        }

        private void ResetRun()
        {
            ReleaseAction();
            mouse.Dispose();
            calibrated = null;
            playback = null;
            pendingTasks.Clear();
            queueTotal = 0;
            recordArmed = false;
            windowPickArmed = false;
            regionPick = null;
            replaceTask = null;
            insertAfter = false;
            replaceWhole = false;
            testStep = null;
            sampleOnly = false;
            testIndex = 0;
            testing = false;
            testVerifying = false;
            testOutcome = null;
            pickSuccess = null;
            pickStatus = null;
            paused = false;
            queueNote = null;
            target = null;
            if (overlayHoldUntil == 0) HideOverlay();
            UpdateButtons();
        }

        private void ReloadTasks(int index)
        {
            loadingTasks = true;
            taskList.BeginUpdate();
            try
            {
                taskList.Items.Clear();
                for (int position = 0; position < tasks.Count; position++)
                {
                    TaskDefinition task = tasks[position];
                    var row = new ListViewItem(String.Format("{0}. {1}", position + 1, task.Name)) { Tag = task };
                    row.BackColor = position % 2 == 0 ? Color.FromArgb(243,246,253) : Color.White;
                    taskList.Items.Add(row);
                    row.Checked = task.Enabled;
                }
                if (index >= 0 && index < tasks.Count)
                {
                    taskList.Items[index].Selected = true;
                    taskList.Items[index].Focused = true;
                    taskList.Items[index].EnsureVisible();
                }
            }
            finally
            {
                taskList.EndUpdate();
                loadingTasks = false;
            }
            UpdateQueueTitle();
            ShowTask();
        }

        private void ChangeTaskEnabled(object sender, ItemCheckEventArgs args)
        {
            if (loadingTasks || args.CurrentValue == args.NewValue) return;
            if (Busy)
            {
                args.NewValue = args.CurrentValue;
                return;
            }
            var task = (TaskDefinition)taskList.Items[args.Index].Tag;
            bool previous = task.Enabled;
            try
            {
                task.Enabled = args.NewValue == CheckState.Checked;
                store.Save(tasks);
                ShowStatus(task.Name + (task.Enabled ? " 已启用。" : " 已停用。"));
                UpdateQueueTitle();
                UpdateButtons();
            }
            catch (Exception error)
            {
                task.Enabled = previous;
                args.NewValue = args.CurrentValue;
                ShowError("无法保存启用状态。 " + error.Message);
            }
        }

        private void MoveTask(int direction)
        {
            int index = SelectedIndex;
            int next = index + direction;
            if (Busy || index < 0 || next < 0 || next >= tasks.Count) return;
            var reordered = new List<TaskDefinition>(tasks);
            TaskDefinition task = reordered[index];
            reordered.RemoveAt(index);
            reordered.Insert(next, task);
            SaveTaskList(reordered, next, "已保存任务执行顺序。");
        }

        private void CopyTask()
        {
            int index = SelectedIndex;
            if (Busy || index < 0) return;
            TaskDefinition source = tasks[index];
            string name = source.Name.Length > 68 ? source.Name.Substring(0, 68) : source.Name;
            string copyName = name + "（副本）";
            for (int number = 2; tasks.Any(task => task.Name == copyName); number++)
                copyName = name + String.Format("（副本 {0}）", number);
            var updated = new List<TaskDefinition>(tasks);
            updated.Insert(index + 1, source.Copy(copyName));
            SaveTaskList(updated, index + 1, "副本已保存，勾选后可加入回放队列。");
        }

        private void ConfirmRemoveTask()
        {
            int index = SelectedIndex;
            if (Busy || index < 0) return;
            if (MessageBox.Show(this, "删除任务「" + tasks[index].Name + "」？", "删除任务",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            DeleteTask(index);
        }

        private void DeleteTask(int index)
        {
            var updated = new List<TaskDefinition>(tasks);
            updated.RemoveAt(index);
            SaveTaskList(updated, Math.Min(index, updated.Count - 1), "任务已删除。");
        }

        private void SaveTaskList(List<TaskDefinition> updated, int index, string message)
        {
            store.Save(updated);
            tasks = updated;
            ReloadTasks(index);
            ShowStatus(message);
        }

        private void UpdateQueueTitle()
        {
            queueTitle.Text = String.Format("任务队列  {0}/{1}", tasks.Count(task => task.Enabled), tasks.Count);
        }

        private void ShowTask()
        {
            stepList.Items.Clear();
            previews.Images.Clear();
            TaskDefinition task = Selected;
            stepTitle.Text = task == null ? "任务步骤" : task.Name;
            if (task == null) details.Text = "选择一个任务查看步骤，或录制新任务。";
            else
            {
                details.Text = String.Format("{0}  ·  {1} 步  ·  执行 {2} 次",
                    FormatSize(task.WindowWidth, task.WindowHeight, task.WindowDpi), task.Steps.Count, task.Rounds);
                if (task.LoopRuns > 1)
                    details.Text += String.Format("  ·  步骤 {0}–{1} 循环 {2} 次", task.LoopStart, task.LoopEnd, task.LoopRuns);
                if (!String.IsNullOrWhiteSpace(task.Notes)) details.Text += Environment.NewLine + task.Notes;
                details.Height = S(String.IsNullOrWhiteSpace(task.Notes) ? 23 : 40);
                for (int index = 0; index < task.Steps.Count; index++)
                {
                    Step step = task.Steps[index];
                    int wait = step.WaitMs ?? (index == 0 ? task.StartMs : task.IntervalMs);
                    string position = String.Format("{0}, {1}", step.X, step.Y);
                    string timing = String.Format("{0:0.###} 秒", wait / 1000.0);
                    if (step.IsDrag)
                    {
                        position += String.Format(" → {0}, {1}", step.X2.Value, step.Y2.Value);
                        timing += String.Format(" · 拖 {0:0.###} 秒", (step.DragMs ?? 300) / 1000.0);
                    }
                    else if (step.IsWheel)
                    {
                        int d = step.WheelDelta.Value;
                        string dir = d > 0 ? "上滚" : "下滚";
                        timing += Math.Abs(d) % 120 == 0
                            ? String.Format(" · {0} {1}格 ({2})", dir, Math.Abs(d) / 120, d)
                            : String.Format(" · {0} ({1})", dir, d);
                    }
                    position = (step.RightClick ? "右键  " : step.IsWheel ? "滚轮  " : step.IsDrag ? "" : "左键  ") + position;
                    if (!String.IsNullOrEmpty(step.Key)) position = "按键  " + step.Key;
                    string stepName = String.IsNullOrWhiteSpace(step.Name) ? "—" : step.Name.Trim();
                    stepList.Items.Add(new ListViewItem(new[] {
                        String.Empty, (index + 1).ToString(), stepName, position, timing, StepFlags(step)
                    }) { ImageIndex = AddThumbnail(task,step), BackColor = index % 2 == 0 ? Color.FromArgb(243,246,253) : Color.White, ToolTipText = String.Join("  ·  ", stepName, position, timing, StepFlags(step)) + (String.IsNullOrEmpty(step.PreviewId) ? "" : " · 单击缩略图放大") });
                }
            }
            tips.SetToolTip(details, details.Text);
            tips.SetToolTip(stepTitle, stepTitle.Text);
            syncingRounds = true;
            try { rounds.Value = task == null ? 1 : Math.Min(100, Math.Max(1, task.Rounds)); }
            finally { syncingRounds = false; }
            UpdateButtons();
        }

        private static string StepFlags(Step step)
        {
            var flags = new List<string>();
            if (step.Region != null) flags.Add(step.Region.Ellipse ? "椭圆范围" : "长方形范围");
            if (step.PreCheck != null && step.PreCheck.Enabled && !step.AlternativeTarget.HasValue) flags.Add(step.Alternative != null && step.Alternative.Enabled ? "等任一画面" : "等画面再操作");
            if (step.SkipIfAbsent) flags.Add("超时跳过");
            if (step.AlternativeTarget.HasValue) flags.Add(step.AlternativeTarget == 0 ? "备选时结束" : "备选到第" + step.AlternativeTarget + "步");
            if (step.NextTarget.HasValue) flags.Add(step.NextTarget == 0 ? "完成后结束" : "完成到第" + step.NextTarget + "步");
            if (step.Confirm) flags.Add("手动确认");
            if (step.Check != null && step.Check.Enabled) flags.Add("操作后检查结果");
            return flags.Count == 0 ? "—" : String.Join(" · ", flags);
        }

        private void ChangeTaskRounds(object sender, EventArgs args)
        {
            if (syncingRounds) return;
            TaskDefinition task = Selected;
            int value = (int)rounds.Value;
            if (task == null || Busy || task.Rounds == value) return;
            int previous = task.Rounds;
            try
            {
                task.Rounds = value;
                store.Save(tasks);
            }
            catch (Exception error)
            {
                task.Rounds = previous;
                syncingRounds = true;
                try { rounds.Value = previous; }
                finally { syncingRounds = false; }
                ShowError("无法保存次数。 " + error.Message);
                return;
            }
            ShowStatus(String.Format("「{0}」执行次数改为 {1}。", task.Name, value));
            ShowTask();
        }

        internal static void ShowWaitHelp(IWin32Window owner)
        {
            MessageBox.Show(owner,
                "PVP 每局时长不同，建议让「点击结算」这一步等到结算画面出现。\n\n"
                + "1. 编辑任务，选中「点击结算」这一步。把「步前等待」改为 1000 毫秒，避免重复等待录制时的整场战斗。\n\n"
                + "2. 启用「操作前 · 等画面」。在结算页用「从窗口拾取」，把鼠标放在稳定的色块上，按 Ctrl+Shift+F8。尽量选胜负两种页面共有的区域，避开动画和透明背景。\n\n"
                + "3. 超时可填 240000 毫秒（4 分钟），最长 600000 毫秒。颜色匹配后才执行，超时按任务的重试策略处理。\n\n"
                + "胜负界面颜色不同、继续按钮位置相同时，可再启用「操作前 · 另一种画面」拾取另一种结果，任一匹配即可。如果按钮位置不同，点编辑器里的「? 分支示例」查看如何分别处理。\n\n偶尔出现的奖励弹窗可勾选「没等到就跳过本步」，并给下一步设置独立的点前等待。\n\n"
                + "新录制的任务默认不检查颜色。玩家头像、倒计时和动画经常变化，请避开这些位置。",
                "等待画面 · PVP 与不定时加载", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static void ShowGuide(IWin32Window owner)
        {
            MessageBox.Show(owner,
                "选择窗口\n点「拾取目标窗口」，切到实际游戏窗口，按 Ctrl+Shift+F8。找不到窗口时请还原窗口并重新拾取。启动器路径在「设置」里。\n\n"
                + "录制任务\n点「录制新任务」，到起始画面按 Ctrl+Shift+F8。支持左右键单击、左键拖拽和垂直滚轮。勾选「录制控制键」还可记录方向键、Space、Enter、Esc、Tab 和 F1–F4。按 Ctrl+Shift+F9 结束，建议在备注里写明起始页。\n\n"
                + "回放与循环\n勾选任务后选择回放，切回起始页按 Ctrl+Shift+F8。默认按坐标和等待时间回放，画面检查需手动启用。F7 暂停或继续，F9 停止，均需同时按住 Ctrl+Shift。执行次数作用于整条任务，局部循环在「编辑任务」里设置。「从此步回放」从选中位置试跑一次，不重复。\n\n"
                + "时间不固定或出现弹窗\n点「? 等待画面」查看 PVP 示例。先用「测试此步」核对按钮和取色，测试会实际操作窗口。",
                "流程录制器 · 使用帮助", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowError(string message)
        {
            ShowStatus(message, true);
        }

        private void ShowStatus(string message, bool error = false)
        {
            string text = error ? "需要处理  ·  " + message : message;
            if (status.Text != text)
            {
                status.BackColor = error ? Color.FromArgb(255, 228, 224) : Color.FromArgb(223, 234, 255);
                status.ForeColor = error ? Color.FromArgb(153, 32, 24) : Blue;
                status.Text = text;
            }
            if (pickStatus != null && calibrated == null && pickSuccess == null) pickStatus(message, false);
        }

        private void UpdateOverlay(string message, Color accent)
        {
            if (!settings.ShowOverlay || IsDisposed) return;
            overlayHoldUntil = 0;
            if (overlay == null || overlay.IsDisposed) overlay = new StatusOverlay();
            overlay.ShowMessage(message, accent, target ?? overlayAnchor, this);
        }

        private void HoldOverlay(string message, Color accent)
        {
            if (!settings.ShowOverlay || IsDisposed) return;
            overlayHoldText = message;
            overlayHoldAccent = accent;
            overlayHoldUntil = clock.ElapsedMilliseconds + 5000;
            if (overlay == null || overlay.IsDisposed) overlay = new StatusOverlay();
            overlay.ShowMessage(message, accent, overlayAnchor, this);
        }

        private void HideOverlay()
        {
            if (overlay != null && !overlay.IsDisposed && overlay.Visible) overlay.Hide();
        }

        private void UpdateButtons()
        {
            bool idle = !Busy;
            bool configured = program.Id != null;
            pickWindow.Enabled = idle && keysReady;
            calibrate.Enabled = record.Enabled = pickWindow.Enabled && configured;
            recordKeys.Enabled = captureSteps.Enabled = captureFailures.Enabled = idle;
            directLaunch.Enabled = idle && !String.IsNullOrEmpty(program.Launcher);
            chooseSize.Enabled = idle && configured;
            programList.Enabled = idle;
            launchGame.Enabled = chooseLauncher.Enabled = idle && configured;
            chooseGame.Enabled = humanizeCheck.Enabled = shuffleQueueCheck.Enabled = idle;
            pointJitter.Enabled = timeJitter.Enabled = humanMotionCheck.Enabled = occasionalPauseCheck.Enabled = idle && settings.Humanize;
            edit.Enabled = idle && Selected != null;
            reRecordTask.Enabled = edit.Enabled && keysReady;
            replace.Enabled = edit.Enabled && keysReady && SelectedStep >= 0;
            insert.Enabled = replace.Enabled;
            test.Enabled = replace.Enabled;
            runFrom.Enabled = test.Enabled && Selected.Enabled;
            Step inspected = test.Enabled && SelectedStep < Selected.Steps.Count ? Selected.Steps[SelectedStep] : null;
            probeStep.Enabled = inspected != null && ((inspected.PreCheck != null && inspected.PreCheck.Enabled)
                || (inspected.Check != null && inspected.Check.Enabled));
            rounds.Enabled = idle && Selected != null;
            copy.Enabled = remove.Enabled = edit.Enabled;
            importTasks.Enabled = idle && configured;
            exportTasks.Enabled = idle && tasks.Count > 0;
            adaptTask.Enabled = edit.Enabled;
            play.Enabled = edit.Enabled && keysReady && Selected.Enabled;
            playQueue.Enabled = idle && keysReady && tasks.Any(task => task.Enabled);
            moveUp.Enabled = idle && SelectedIndex > 0;
            moveDown.Enabled = idle && SelectedIndex >= 0 && SelectedIndex < tasks.Count - 1;
            taskList.Enabled = stepList.Enabled = idle;
            stop.Enabled = !idle;
            stop.Text = mouse.Active ? "结束录制" : "停止";
            bool canPause = playback != null && (paused || (playback.Phase != PlaybackPhase.AwaitingStart
                && playback.Phase != PlaybackPhase.AwaitingStep && playback.Phase != PlaybackPhase.AwaitingRound));
            pause.Enabled = canPause;
            pause.Text = paused ? "继续" : "暂停";
        }
    }

    internal sealed class StatusOverlay : Form
    {
        private readonly Panel accentBar = new Panel { Dock = DockStyle.Left, Width = 6 };
        private readonly Label textLabel = new Label {
            AutoSize = true, ForeColor = Color.White, BackColor = Color.Transparent,
            Padding = new Padding(10, 6, 14, 6), MaximumSize = new Size(860, 48)
        };
        private readonly float scale;
        private string lastText;
        private Color lastAccent;
        private Point lastLocation = new Point(int.MinValue, int.MinValue);

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_TRANSPARENT = 0x00000020;
                const int WS_EX_TOOLWINDOW = 0x00000080;
                const int WS_EX_TOPMOST = 0x00000008;
                const int WS_EX_NOACTIVATE = 0x08000000;
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public StatusOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            scale = PanelInput.DpiScale(this);
            accentBar.Width = (int)Math.Round(6 * scale);
            textLabel.Padding = new Padding((int)Math.Round(10 * scale), (int)Math.Round(6 * scale), (int)Math.Round(14 * scale), (int)Math.Round(6 * scale));
            textLabel.MaximumSize = new Size((int)Math.Round(900 * scale), (int)Math.Round(60 * scale));
            BackColor = Color.FromArgb(24, 34, 48);
            Opacity = 0.92;
            Controls.Add(textLabel);
            Controls.Add(accentBar);
        }

        public void ShowMessage(string message, Color accent, Window anchorWindow, Form fallback)
        {
            bool changed = lastText != message || lastAccent != accent;
            if (changed)
            {
                lastText = message;
                lastAccent = accent;
                accentBar.BackColor = accent;
                textLabel.Text = message;
                Size preferred = textLabel.GetPreferredSize(textLabel.MaximumSize);
                ClientSize = new Size(accentBar.Width + preferred.Width, Math.Max((int)Math.Round(30 * scale), preferred.Height));
            }
            Point location = ComputeLocation(anchorWindow, fallback);
            if (!Visible)
            {
                Location = location;
                lastLocation = location;
                Show();
            }
            else if (location != lastLocation)
            {
                Location = location;
                lastLocation = location;
            }
        }

        private Point ComputeLocation(Window anchorWindow, Form fallback)
        {
            Rectangle outer;
            int clientTop;
            if (anchorWindow != null && PanelInput.TryGetBounds(anchorWindow.Handle, out outer, out clientTop))
            {
                Rectangle area = Screen.FromHandle(anchorWindow.Handle).WorkingArea;
                int x = outer.Left + (outer.Width - Width) / 2;
                x = Math.Max(area.Left + 8, Math.Min(x, area.Right - Width - 8));
                int titleHeight = clientTop - outer.Top;
                int y = titleHeight >= Height + 6
                    ? outer.Top + (titleHeight - Height) / 2
                    : Math.Max(area.Top + 6, outer.Top + 6);
                y = Math.Min(y, area.Bottom - Height - 6);
                return new Point(x, y);
            }
            Rectangle screenArea = fallback != null
                ? Screen.FromControl(fallback).WorkingArea
                : Screen.PrimaryScreen.WorkingArea;
            return new Point(screenArea.Left + (screenArea.Width - Width) / 2, screenArea.Top + 8);
        }
    }

    internal sealed class MouseRecording : IDisposable
    {
        private const int LeftDown = 0x0201;
        private const int LeftUp = 0x0202;
        private const int RightDown = 0x0204;
        private const int RightUp = 0x0205;
        private bool pendingRight;
        private const int MouseWheel = 0x020A;
        private const int DragThreshold = 6;
        private const int WheelMergeMs = 350;
        private const int WheelMergeDist = 40;
        private readonly PanelInput.MouseCallback callback;
        private readonly Stopwatch clock = new Stopwatch();
        private Window window;
        private IntPtr hook;
        private long last;
        private Native.Point? pending;
        private long pendingAt;
        private bool singleStep;
        private readonly HashSet<int> heldKeys = new HashSet<int>();
        private bool keysPrimed;
        internal Captures Images;
        private Bitmap pendingImage;
        private readonly Queue<KeyValuePair<Step,Bitmap>> frames = new Queue<KeyValuePair<Step,Bitmap>>();
        private void QueueImage(Step step, Bitmap picture)
        {
            if (picture != null) frames.Enqueue(new KeyValuePair<Step,Bitmap>(step, picture));
        }
        internal void FlushImages()
        {
            while (frames.Count > 0)
            {
                var pair = frames.Dequeue();
                using (pair.Value) pair.Key.PreviewId = Images.Save(pair.Value, false);
            }
        }

        internal void PollControls()
        {
            if (!Active || !Native.IsReady(window))
            {
                keysPrimed = false;
                heldKeys.Clear();
                return;
            }
            bool accept = keysPrimed && !pending.HasValue && !Native.Modified();
            foreach (string name in Step.ControlKeys)
            {
                int code = Step.Code(name);
                if (!Native.Held(code)) { heldKeys.Remove(code); continue; }
                if (!heldKeys.Add(code) || !accept || (singleStep && Steps.Count != 0)) continue;
                long now = clock.ElapsedMilliseconds;
                Steps.Add(new Step { Key = name, WaitMs = Steps.Count == 0 ? (int?)null :
                    (int)Math.Min(TaskDefinition.MaxWait, now - last) });
                if (Images != null) QueueImage(Steps[Steps.Count-1], Captures.Grab(window, window.Width/2, window.Height/2, false));
                last = now;
            }
            keysPrimed = true;
        }
        public readonly List<Step> Steps = new List<Step>();
        public bool Active { get { return hook != IntPtr.Zero; } }
        // Let closely spaced wheel messages merge before finishing a one-step re-record.
        public bool SingleStepFinished
        {
            get { return Steps.Count > 0 && (!Steps[0].IsWheel || clock.ElapsedMilliseconds - last > WheelMergeMs); }
        }

        public MouseRecording() { callback = Observe; }

        public void Start(Window target, bool singleStep = false)
        {
            window = target;
            this.singleStep = singleStep;
            heldKeys.Clear();
            keysPrimed = false;
            last = 0;
            pending = null;
            Steps.Clear();
            clock.Restart();
            hook = PanelInput.Install(callback);
            if (!Active) throw new Win32Exception(Marshal.GetLastWin32Error(), "无法启动鼠标录制。");
        }

        private IntPtr Observe(int code, IntPtr message, IntPtr data)
        {
            IntPtr previous = IntPtr.Zero;
            int type = message.ToInt32();
            if (code == 0 && Active && (type == LeftDown || type == LeftUp || type == RightDown || type == RightUp || type == MouseWheel))
            {
                // The system switches the thread DPI context while it calls a low level hook,
                // so window metrics read here are scaled. Restore per monitor values first.
                previous = Native.SetThreadDpiAwarenessContext(Native.PerMonitorAwareV2);
                try
                {
                    if (type == LeftDown || type == RightDown)
                    {
                        if (pending.HasValue) return PanelInput.Next(hook, code, message, data);
                        pendingRight = type == RightDown;
                        if (singleStep && Steps.Count > 0) return PanelInput.Next(hook, code, message, data);
                        var point = new Native.Point { X = Marshal.ReadInt32(data), Y = Marshal.ReadInt32(data, 4) };
                        if (Native.TryRecordAt(window, ref point))
                        {
                            pending = point;
                            pendingAt = clock.ElapsedMilliseconds;
                            if (pendingImage != null) pendingImage.Dispose();
                            pendingImage = Images == null ? null : Captures.Grab(window, point.X, point.Y, false);
                        }
                        else pending = null;
                    }
                    else if (pending.HasValue && type == (pendingRight ? RightUp : LeftUp))
                    {
                        Native.Point start = pending.Value;
                        long pressedAt = pendingAt;
                        pending = null;
                        var point = new Native.Point { X = Marshal.ReadInt32(data), Y = Marshal.ReadInt32(data, 4) };
                        if ((!singleStep || Steps.Count == 0) && Native.TryRecordAt(window, ref point))
                        {
                            long now = clock.ElapsedMilliseconds;
                            var step = new Step {
                                X = start.X, Y = start.Y, RightClick = pendingRight,
                                WaitMs = Steps.Count == 0 ? (int?)null : (int)Math.Min(TaskDefinition.MaxWait, pressedAt - last)
                            };
                            int dx = point.X - start.X, dy = point.Y - start.Y;
                            if (dx * dx + dy * dy > DragThreshold * DragThreshold)
                            {
                                if (pendingRight) return PanelInput.Next(hook, code, message, data);
                                step.X2 = point.X;
                                step.Y2 = point.Y;
                                step.DragMs = (int)Math.Min(TaskDefinition.MaxDrag, now - pressedAt);
                            }
                            Steps.Add(step);
                            QueueImage(step, pendingImage);
                            pendingImage = null;
                            last = now;
                        }
                    }
                    else if (type == MouseWheel && !pending.HasValue)
                    {
                        int delta = (short)(Marshal.ReadInt32(data, 8) >> 16);
                        if (delta != 0)
                        {
                            var point = new Native.Point { X = Marshal.ReadInt32(data), Y = Marshal.ReadInt32(data, 4) };
                            if (Native.TryRecordAt(window, ref point))
                            {
                                long now = clock.ElapsedMilliseconds;
                                bool merged = false;
                                if (Steps.Count > 0)
                                {
                                    Step prev = Steps[Steps.Count - 1];
                                    int dx = point.X - prev.X, dy = point.Y - prev.Y;
                                    if (prev.IsWheel && (now - last) <= WheelMergeMs
                                        && Math.Sign(delta) == Math.Sign(prev.WheelDelta.Value)
                                        && (dx * dx + dy * dy) <= WheelMergeDist * WheelMergeDist)
                                    {
                                        int combined = prev.WheelDelta.Value + delta;
                                        if (Math.Abs(combined) <= 12000)
                                        {
                                            prev.WheelDelta = combined;
                                            last = now;
                                            merged = true;
                                        }
                                    }
                                }
                                if (!merged && (!singleStep || Steps.Count == 0))
                                {
                                    Steps.Add(new Step {
                                        X = point.X, Y = point.Y,
                                        WheelDelta = delta,
                                        WaitMs = Steps.Count == 0 ? (int?)null : (int)Math.Min(TaskDefinition.MaxWait, now - last)
                                    });
                                    if (Images != null) QueueImage(Steps[Steps.Count-1], Captures.Grab(window, point.X, point.Y, false));
                                    last = now;
                                }
                            }
                        }
                    }
                }
                finally
                {
                    if (previous != IntPtr.Zero) Native.SetThreadDpiAwarenessContext(previous);
                }
            }
            return PanelInput.Next(hook, code, message, data);
        }

        public void Dispose()
        {
            if (Active) PanelInput.Remove(hook);
            hook = IntPtr.Zero;
            FlushImages();
            if (pendingImage != null) pendingImage.Dispose();
            pendingImage = null;
            clock.Stop();
        }
    }

    internal sealed class RegionSelectionForm : Form
    {
        private readonly Bitmap preview;
        private readonly bool ellipse;
        private Point start;
        private Rectangle outline;
        private bool dragging;

        public ClickRegion Selection { get; private set; }

        public RegionSelectionForm(Bitmap preview, Rectangle bounds, bool ellipse)
        {
            this.preview = preview;
            this.ellipse = ellipse;
            Text = ellipse ? "圈定椭圆" : "圈定长方形";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = bounds;
            Cursor = Cursors.Cross;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData != Keys.Escape) return base.ProcessDialogKey(keyData);
            DialogResult = DialogResult.Cancel;
            return true;
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            Graphics graphics = args.Graphics;
            graphics.DrawImageUnscaled(preview, Point.Empty);
            if (!outline.IsEmpty)
            {
                using (var fill = new SolidBrush(Color.FromArgb(62, 31, 142, 255)))
                using (var edge = new Pen(Color.FromArgb(37, 145, 255), 2))
                {
                    Rectangle boundary = new Rectangle(outline.X, outline.Y, outline.Width - 1, outline.Height - 1);
                    if (ellipse)
                    {
                        graphics.FillEllipse(fill, outline);
                        graphics.DrawEllipse(edge, boundary);
                    }
                    else
                    {
                        graphics.FillRectangle(fill, outline);
                        graphics.DrawRectangle(edge, boundary);
                    }
                }
            }
            if (dragging) return;
            const string hint = "拖动左键圈定范围，松开确认。Esc 或右键取消。";
            Size label = TextRenderer.MeasureText(hint, Font);
            graphics.FillRectangle(Brushes.Black, 0, 0, label.Width + 12, label.Height + 8);
            TextRenderer.DrawText(graphics, hint, Font, new Point(6, 4), Color.White);
        }

        protected override void OnMouseDown(MouseEventArgs args)
        {
            base.OnMouseDown(args);
            if (args.Button == MouseButtons.Right) DialogResult = DialogResult.Cancel;
            if (args.Button != MouseButtons.Left) return;
            start = Clamp(args.Location);
            dragging = true;
            Capture = true;
            UpdateOutline(args.Location);
        }

        protected override void OnMouseMove(MouseEventArgs args)
        {
            base.OnMouseMove(args);
            if (dragging) UpdateOutline(args.Location);
        }

        protected override void OnMouseCaptureChanged(EventArgs args)
        {
            base.OnMouseCaptureChanged(args);
            if (!dragging || Capture) return;
            dragging = false;
            outline = Rectangle.Empty;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs args)
        {
            base.OnMouseUp(args);
            if (args.Button != MouseButtons.Left || !dragging) return;
            UpdateOutline(args.Location);
            dragging = false;
            Capture = false;
            if (outline.Width < 2 || outline.Height < 2) return;
            Selection = new ClickRegion { Ellipse = ellipse, X = outline.X, Y = outline.Y, Width = outline.Width, Height = outline.Height };
            DialogResult = DialogResult.OK;
        }

        private void UpdateOutline(Point end)
        {
            Point clamped = Clamp(end);
            outline = Rectangle.FromLTRB(Math.Min(start.X, clamped.X), Math.Min(start.Y, clamped.Y),
                Math.Max(start.X, clamped.X) + 1, Math.Max(start.Y, clamped.Y) + 1);
            Invalidate();
        }

        private Point Clamp(Point point)
        {
            return new Point(Math.Max(0, Math.Min(preview.Width - 1, point.X)), Math.Max(0, Math.Min(preview.Height - 1, point.Y)));
        }
    }

    internal static class ScreenProbe
    {
        public static bool TrySample(Window window, int x, int y, int size, out int color)
        {
            color = 0;
            if (window == null || size < 1) return false;
            int half = size / 2;
            using (var bitmap = Captures.VisiblePixels(window, new Rectangle(x-half,y-half,size,size)))
            {
                if (bitmap == null) return false;
                long red = 0, green = 0, blue = 0;
                for (int row = 0; row < size; row++)
                {
                    for (int column = 0; column < size; column++)
                    {
                        Color pixel = bitmap.GetPixel(column, row);
                        red += pixel.R;
                        green += pixel.G;
                        blue += pixel.B;
                    }
                }
                int count = size * size;
                color = ((int)(red / count) << 16) | ((int)(green / count) << 8) | (int)(blue / count);
                return true;
            }
        }

        public static CheckOutcome Evaluate(Window window, ScreenCheck check)
        {
            if (check == null || !check.Enabled) return CheckOutcome.Pass();
            int actual;
            if (!TrySample(window, check.X, check.Y, check.Size, out actual))
            {
                return new CheckOutcome {
                    Passed = false,
                    Sampled = false,
                    Summary = "无法采样（窗口被遮挡、越界或失去焦点）"
                };
            }
            int dr = Math.Abs(((actual >> 16) & 255) - ((check.Color >> 16) & 255));
            int dg = Math.Abs(((actual >> 8) & 255) - ((check.Color >> 8) & 255));
            int db = Math.Abs((actual & 255) - (check.Color & 255));
            int maxDiff = Math.Max(dr, Math.Max(dg, db));
            bool passed = maxDiff <= check.Tolerance;
            return new CheckOutcome {
                Passed = passed,
                Sampled = true,
                ActualColor = actual,
                MaxDiff = maxDiff,
                Summary = String.Format("实测 #{0:X6}，期望 #{1:X6}，最大色差 {2} {3} 容差 {4}",
                    actual, check.Color, maxDiff, passed ? "<=" : ">", check.Tolerance)
            };
        }

        public static bool Matches(int actual, int expected, int tolerance)
        {
            return Math.Abs(((actual >> 16) & 255) - ((expected >> 16) & 255)) <= tolerance
                && Math.Abs(((actual >> 8) & 255) - ((expected >> 8) & 255)) <= tolerance
                && Math.Abs((actual & 255) - (expected & 255)) <= tolerance;
        }
    }

    internal static class PanelInput
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct WinPoint { public int X, Y; }
        internal delegate IntPtr MouseCallback(int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int type, MouseCallback callback, IntPtr module, uint threadId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr window, ref WinPoint point);
        internal static bool Register(IntPtr window, int id, uint key) { return RegisterHotKey(window, id, 0x4006, key); }
        internal static void Unregister(IntPtr window, int id) { UnregisterHotKey(window, id); }
        internal static IntPtr Install(MouseCallback callback) { return SetWindowsHookEx(14, callback, GetModuleHandle(null), 0); }
        internal static void Remove(IntPtr hook) { UnhookWindowsHookEx(hook); }
        internal static IntPtr Next(IntPtr hook, int code, IntPtr message, IntPtr data) { return CallNextHookEx(hook, code, message, data); }
        internal static float DpiScale(Control control)
        {
            using (Graphics g = control.CreateGraphics()) return Math.Max(1.0f, g.DpiX / 96.0f);
        }
        internal static bool TryGetClientOrigin(IntPtr window, out Point point)
        {
            var origin = new WinPoint();
            bool success = ClientToScreen(window, ref origin);
            point = new Point(origin.X, origin.Y);
            return success;
        }
        internal static bool TryGetBounds(IntPtr window, out Rectangle outer, out int clientTop)
        {
            outer = Rectangle.Empty;
            clientTop = 0;
            Rect rect;
            var origin = new WinPoint { X = 0, Y = 0 };
            if (!GetWindowRect(window, out rect) || !ClientToScreen(window, ref origin)) return false;
            outer = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            clientTop = origin.Y;
            return true;
        }
    }

    internal sealed class CheckEditor : FlowLayoutPanel
    {
        private readonly CheckBox enabled = new CheckBox { AutoSize = true, Text = "启用", Margin = new Padding(0, 4, 6, 0) };
        private readonly TextBox x = new TextBox { Width = 46 };
        private readonly TextBox y = new TextBox { Width = 46 };
        private readonly TextBox size = new TextBox { Width = 36 };
        private readonly TextBox color = new TextBox { Width = 62, MaxLength = 7 };
        private readonly Panel swatch = new Panel {
            Width = 22, Height = 20, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(4, 2, 2, 0), BackColor = SystemColors.Control
        };
        private readonly TextBox tolerance = new TextBox { Width = 36 };
        private readonly TextBox timeout = new TextBox { Width = 56 };
        private readonly Button pick = new Button { Text = "从窗口拾取", AutoSize = true, Margin = new Padding(6, 0, 0, 0) };
        private bool loading;

        public event EventHandler Changed;

        public CheckEditor(string title, Action<CheckEditor> onPick = null, bool canPick = true, float scale = 1.0f, bool sharedTimeout = false)
        {
            Dock = DockStyle.Fill;
            AutoSize = true;
            WrapContents = true;
            Margin = new Padding(0, 3, 0, 3);
            x.Width = (int)Math.Round(48 * scale);
            y.Width = (int)Math.Round(48 * scale);
            size.Width = (int)Math.Round(38 * scale);
            color.Width = (int)Math.Round(66 * scale);
            swatch.Width = (int)Math.Round(22 * scale);
            swatch.Height = (int)Math.Round(20 * scale);
            tolerance.Width = (int)Math.Round(38 * scale);
            timeout.Width = (int)Math.Round(58 * scale);
            Controls.Add(new Label {
                Text = title, AutoSize = true, Margin = new Padding(0, 7, 6, 0),
                Font = new Font("Microsoft YaHei UI", 9, FontStyle.Bold)
            });
            Controls.Add(enabled);
            Add("中心 X", x);
            Add("Y", y);
            Add("边长", size);
            Add("目标色", color);
            Controls.Add(swatch);
            Add("允许色差", tolerance);
            if (!sharedTimeout) Add("最多等 ms", timeout);
            else Controls.Add(new Label { Text = "共用等待时间", AutoSize = true, Margin = new Padding(6, 7, 2, 0) });
            if (onPick != null)
            {
                pick.Enabled = canPick;
                pick.Click += delegate { onPick(this); };
                Controls.Add(pick);
            }
            enabled.CheckedChanged += delegate { Toggle(); NotifyChanged(); };
            color.TextChanged += delegate { UpdateSwatch(); NotifyChanged(); };
            EventHandler onEdit = delegate { NotifyChanged(); };
            x.TextChanged += onEdit;
            y.TextChanged += onEdit;
            size.TextChanged += onEdit;
            tolerance.TextChanged += onEdit;
            timeout.TextChanged += onEdit;
            Toggle();
        }

        public int CurrentSize()
        {
            int value;
            if (!Int32.TryParse(size.Text.Trim(), out value)) return ScreenCheck.DefaultSize;
            return Math.Min(120, Math.Max(4, value));
        }

        public void ApplyPick(int pickX, int pickY, int pickColor)
        {
            loading = true;
            try
            {
                enabled.Checked = true;
                x.Text = pickX.ToString();
                y.Text = pickY.ToString();
                color.Text = pickColor.ToString("X6");
                if (String.IsNullOrWhiteSpace(size.Text)) size.Text = ScreenCheck.DefaultSize.ToString();
                if (String.IsNullOrWhiteSpace(tolerance.Text)) tolerance.Text = "12";
                if (String.IsNullOrWhiteSpace(timeout.Text)) timeout.Text = "10000";
                Toggle();
                UpdateSwatch();
            }
            finally { loading = false; }
            NotifyChanged();
        }

        public void Load(ScreenCheck check)
        {
            loading = true;
            try
            {
                Enabled = check != null;
                ScreenCheck value = check ?? new ScreenCheck();
                enabled.Checked = value.Enabled;
                x.Text = value.X.ToString();
                y.Text = value.Y.ToString();
                size.Text = value.Size.ToString();
                color.Text = value.Color.ToString("X6");
                tolerance.Text = value.Tolerance.ToString();
                timeout.Text = value.TimeoutMs.ToString();
                Toggle();
                UpdateSwatch();
            }
            finally { loading = false; }
        }

        public void Store(ScreenCheck check)
        {
            if (check == null) return;
            check.Enabled = enabled.Checked;
            if (!check.Enabled) return;
            check.X = Integer(x, "区域中心 X");
            check.Y = Integer(y, "区域中心 Y");
            check.Size = Integer(size, "区域边长");
            check.Color = Hex(color, "期望色");
            check.Tolerance = Integer(tolerance, "容差");
            check.TimeoutMs = Integer(timeout, "超时");
        }

        public ScreenCheck Read()
        {
            if (!enabled.Checked) return null;
            var check = new ScreenCheck { Enabled = true };
            Store(check);
            return check;
        }

        public bool IsChecked { get { return enabled.Checked; } }

        private void NotifyChanged()
        {
            if (!loading && Changed != null) Changed(this, EventArgs.Empty);
        }

        private void UpdateSwatch()
        {
            string text = color.Text.Trim().TrimStart('#');
            int value;
            if (text.Length == 6 && Int32.TryParse(text, System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out value))
                swatch.BackColor = Color.FromArgb((value >> 16) & 255, (value >> 8) & 255, value & 255);
            else swatch.BackColor = SystemColors.Control;
        }

        private void Add(string label, Control input)
        {
            Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(6, 7, 2, 0) });
            Controls.Add(input);
        }

        private void Toggle()
        {
            bool on = enabled.Checked;
            x.Enabled = y.Enabled = size.Enabled = color.Enabled = tolerance.Enabled = timeout.Enabled = on;
        }

        private static int Integer(TextBox box, string label)
        {
            int value;
            if (!Int32.TryParse(box.Text.Trim(), out value))
                throw new InvalidDataException(label + "需要填写整数。");
            return value;
        }

        private static int Hex(TextBox box, string label)
        {
            string text = box.Text.Trim().TrimStart('#');
            int value;
            if (!Int32.TryParse(text, System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out value))
                throw new InvalidDataException(label + "需要填写 RRGGBB 形式的十六进制颜色。");
            return value;
        }
    }

    internal sealed partial class TaskEditor : Form
    {
        private readonly TaskDefinition sourceTask;
        internal Captures Images { get; set; }
        private readonly TextBox name = new TextBox { Width = 295, MaxLength = 80 };
        private readonly TextBox notes = new TextBox { Width = 470, MaxLength = 400 };
        private readonly CheckBox enabled = new CheckBox { AutoSize = true, Text = "启用任务" };
        private readonly CheckBox returnsHome = new CheckBox { AutoSize = true, Text = "流程会返回起始画面，允许连续回放" };
        private readonly NumericUpDown start = Number(0, TaskDefinition.MaxWait);
        private readonly NumericUpDown interval = Number(0, TaskDefinition.MaxWait);
        private readonly NumericUpDown rounds = Number(1, 100);
        private readonly NumericUpDown roundDelay = Number(0, TaskDefinition.MaxWait);
        private readonly NumericUpDown retryLimit = Number(0, TaskDefinition.MaxRetry);
        private readonly NumericUpDown loopStart = Number(1, Int32.MaxValue);
        private readonly NumericUpDown loopEnd = Number(1, Int32.MaxValue);
        private readonly NumericUpDown loopRuns = Number(1, TaskDefinition.MaxRuns);
        private readonly NumericUpDown loopInterval = Number(0, TaskDefinition.MaxWait);
        private readonly ComboBox onFailure = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        private sealed class StepChecks
        {
            public ScreenCheck Pre;
            public ScreenCheck Alternative;
            public bool Optional;
            public int? AlternativeTarget, NextTarget;
            public string Key, PreviewId;
            public int ImageX, ImageY;
            public bool ImageIsKey;
            public bool MatchesImage(int x, int y)
            {
                return ImageIsKey ? !String.IsNullOrEmpty(Key) : String.IsNullOrEmpty(Key) && x == ImageX && y == ImageY;
            }
            public ScreenCheck Post;
            public ClickRegion Region;
        }

        private readonly TabControl checkTabs = new TabControl();
        private readonly CheckEditor preCheck;
        private readonly CheckEditor alternative;
        private readonly TextBox alternativeTarget = new TextBox();
        private readonly TextBox nextTarget = new TextBox();
        private readonly ComboBox actionKey = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly CheckBox optional = new CheckBox { Text = "没等到就跳过本步", AutoSize = true, Margin = new Padding(10, 6, 0, 0) };
        private readonly CheckEditor stepCheck;
        private readonly CheckEditor startCheck;
        private readonly DataGridView grid = new DataGridView();
        private readonly Label pickStatusLabel = new Label {
            AutoSize = true, ForeColor = Color.FromArgb(48, 79, 202), Margin = new Padding(8, 6, 0, 0)
        };
        private readonly Button cancelPickButton;
        private readonly Action<TaskDefinition> save;
        private readonly Action<int, Action<int, int, int>, Action<string, bool>> startPick;
        private readonly Action<Form, bool, Action<ClickRegion, Bitmap>, Action<string, bool>> startRegionPick;
        private readonly Action cancelPick;
        private int boundRow = -1;
        private bool rebinding;

        public TaskEditor(TaskDefinition task, string title, Action<TaskDefinition> save,
            Action<int, Action<int, int, int>, Action<string, bool>> startPick = null, Action cancelPick = null,
            bool canPick = true, Action<Form, bool, Action<ClickRegion, Bitmap>, Action<string, bool>> startRegionPick = null)
        {
            this.save = save;
            sourceTask = task;
            this.startPick = startPick;
            this.startRegionPick = startRegionPick;
            this.cancelPick = cancelPick;
            Font = new Font("Microsoft YaHei UI", 9);
            AutoScaleMode = AutoScaleMode.None;
            float scale = PanelInput.DpiScale(this);
            Func<int, int> s = delegate(int px) { return (int)Math.Round(px * scale); };
            Action<CheckEditor> pickAction = startPick == null ? (Action<CheckEditor>)null : BeginPick;
            preCheck = new CheckEditor("操作前 · 等画面", pickAction, canPick, scale);
            alternative = new CheckEditor("操作前 · 另一种画面", pickAction, canPick, scale, true);
            stepCheck = new CheckEditor("操作后 · 检查结果", pickAction, canPick, scale);
            startCheck = new CheckEditor("每轮开始 · 检查起点", pickAction, canPick, scale);
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            Rectangle work = Screen.FromControl(this).WorkingArea;
            int targetW = Math.Min(work.Width - s(24), s(1120));
            int targetH = Math.Min(work.Height - s(24), s(700));
            ClientSize = new Size(targetW, targetH);
            MinimumSize = new Size(Math.Min(targetW, s(820)), Math.Min(targetH, s(580)));
            name.Width = s(295);
            notes.Width = s(470);
            onFailure.Width = s(160);
            start.Width = interval.Width = roundDelay.Width = loopStart.Width = loopEnd.Width = loopInterval.Width = s(80);
            rounds.Width = retryLimit.Width = loopRuns.Width = s(54);
            name.Text = task.Name;
            notes.Text = task.Notes;
            enabled.Checked = task.Enabled;
            returnsHome.Checked = task.ReturnsHome;
            start.Value = task.StartMs;
            interval.Value = task.IntervalMs;
            rounds.Value = task.Rounds;
            roundDelay.Value = task.RoundMs;
            retryLimit.Value = task.RetryLimit;
            onFailure.Items.AddRange(new object[] { "停止并提示", "回到起始画面重跑本任务", "跳过，继续下一个任务" });
            onFailure.SelectedIndex = task.OnFailure == "restart" ? 1 : task.OnFailure == "skip" ? 2 : 0;
            startCheck.Load(task.StartCheck ?? new ScreenCheck { Enabled = false });
            loopStart.Value = Math.Max(1, task.LoopStart);
            loopEnd.Value = Math.Max(1, task.LoopEnd);
            loopRuns.Value = task.LoopRuns;
            loopInterval.Value = task.LoopIntervalMs;

            BackColor = Color.FromArgb(239,243,251);
            ForeColor = Color.FromArgb(32,47,88);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(s(12)) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, s(254)));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            var identity = Flow();
            Field(identity, "任务名称", name);
            identity.Controls.Add(enabled);
            AddAction(identity, "? PVP 等待设置", delegate { PanelForm.ShowWaitHelp(this); });
            layout.Controls.Add(identity, 0, 0);
            var config = Flow();
            Field(config, "开始等待 ms", start);
            Field(config, "步骤间隔 ms", interval);
            Field(config, "执行次数", rounds);
            Field(config, "轮间等待 ms", roundDelay);
            Field(config, "失败重试次数", retryLimit);
            Field(config, "失败后", onFailure);
            config.Controls.Add(returnsHome);

            var noteLine = Flow();
            Field(noteLine, "备注", notes);
            actionKey.Width = s(85);
            actionKey.Items.Add("鼠标");
            actionKey.Items.AddRange(Step.ControlKeys);
            alternativeTarget.Width = nextTarget.Width = s(44);
            var loopLine = Flow();
            Field(loopLine, "步骤循环 · 次数", loopRuns);
            Field(loopLine, "从第几步", loopStart);
            Field(loopLine, "到第几步", loopEnd);
            Field(loopLine, "循环间隔 ms", loopInterval);
            loopRuns.ValueChanged += delegate { UpdateLoopControls(); };
            UpdateLoopControls();

            var routes = Flow();
            Field(routes, "选中步骤 · 动作", actionKey);
            Field(routes, "备选命中跳到", alternativeTarget);
            Field(routes, "操作完成跳到", nextTarget);
            routes.Controls.Add(new Label { AutoSize = true, Margin = new Padding(8, 6, 0, 0), Text = "填后续步骤编号，0 结束本轮，留空按顺序" });
            AddAction(routes, "? 分支示例", delegate {
                MessageBox.Show(this, "例如第 3 步判断结算画面。主画面命中时执行第 3 步的胜利操作，完成跳到 5。备选画面命中时不操作，直接跳到第 4 步执行失败操作。第 5 步为共同后续。\n\n备选跳转留空时，两个画面都执行当前动作。跳转优先于区间循环。调整步骤后请核对编号。\n\n选按键时忽略坐标，请先清空右键、拖拽、滚轮和点击浮动范围。", "条件分支");
            });


            grid.Dock = DockStyle.Fill;
            grid.RowHeadersWidth = s(52);
            grid.RowTemplate.Height = s(44);
            grid.ColumnHeadersHeight = s(41);
            grid.EnableHeadersVisualStyles = false;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.GridColor = Color.FromArgb(219,226,241);
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(32,47,88);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(245,248,255);
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(205,224,255);
            grid.DefaultCellStyle.SelectionForeColor = Color.FromArgb(26,44,96);
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.AllowUserToResizeRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.Columns.Add("Name", "步骤名称");
            grid.Columns.Add("X", "窗口 X");
            grid.Columns.Add("Y", "窗口 Y");
            grid.Columns.Add("WaitMs", "等待 ms");
            grid.Columns["WaitMs"].ToolTipText = "留空使用任务默认值";
            grid.Columns.Add("X2", "终点 X");
            grid.Columns.Add("Y2", "终点 Y");
            grid.Columns.Add("DragMs", "拖动 ms");
            grid.Columns.Add("WheelDelta", "滚轮增量");
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "手动确认" });
            grid.Columns.Add("JitterPx", "单步偏移");
            grid.Columns["JitterPx"].Visible = false;
            var regionColumn = new DataGridViewButtonColumn {
                Name = "ClickRegion", HeaderText = "点击浮动范围", ReadOnly = true, FlatStyle = FlatStyle.Flat,
                ToolTipText = "单击设置长方形、椭圆或单步偏移。已圈定时优先使用圈定区域。"
            };
            grid.Columns.Add(regionColumn);
            var checkCol = new DataGridViewTextBoxColumn { HeaderText = "步骤规则", ReadOnly = true, ToolTipText = "单击此列打开画面校验。跳转在「循环与分支」设置。" };
            checkCol.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            checkCol.DefaultCellStyle.ForeColor = Color.FromArgb(72, 91, 112);
            grid.Columns.Add(checkCol);
            grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "RightClick", HeaderText = "右键",
                ToolTipText = "勾选后改为右键单击。拖拽和滚轮步骤不可勾选。" });
            grid.Columns["RightClick"].DisplayIndex = 1;
            InstallEditorPreviews(s, canPick && startRegionPick != null);
            float[] weights = { 112f, 59f, 59f, 82f, 59f, 59f, 70f, 73f, 76f, 60f, 130f, 158f, 50f, 86f };
            for (int c = 0; c < grid.Columns.Count; c++)
            {
                grid.Columns[c].SortMode = DataGridViewColumnSortMode.NotSortable;
                grid.Columns[c].FillWeight = weights[c];
            }
            var detailed = new CheckBox { Text = "显示拖拽和滚轮列", AutoSize = true, Margin = new Padding(s(10),s(6),0,0),
                Checked = task.Steps.Any(step => step.IsDrag || step.IsWheel) };
            identity.Controls.Add(detailed);
            EventHandler setColumns = delegate {
                for (int c = 4; c <= 7; c++) grid.Columns[c].Visible = detailed.Checked;
            };
            detailed.CheckedChanged += setColumns;
            setColumns(null,EventArgs.Empty);
            foreach (Step step in task.Steps)
            {
                var checks = new StepChecks {
                    ImageX = step.X, ImageY = step.Y, ImageIsKey = !String.IsNullOrEmpty(step.Key),
                    PreviewId = step.PreviewId, Key = step.Key, AlternativeTarget = step.AlternativeTarget, NextTarget = step.NextTarget,
                    Alternative = step.Alternative == null ? null : step.Alternative.Copy(), Optional = step.SkipIfAbsent,
                    Pre = step.PreCheck == null ? null : step.PreCheck.Copy(),
                    Post = step.Check == null ? null : step.Check.Copy(),
                    Region = step.Region == null ? null : step.Region.Copy()
                };
                int index = grid.Rows.Add(step.Name, step.X, step.Y, step.WaitMs, step.X2, step.Y2, step.DragMs,
                    step.WheelDelta, step.Confirm, step.JitterPx, FormatRegion(checks), FormatChecks(checks), step.RightClick);
                grid.Rows[index].Tag = checks;
                RefreshRangeCell(grid.Rows[index]);
            }
            grid.RowsAdded += delegate { UpdateStepNumbers(); };
            grid.RowsRemoved += delegate { UpdateStepNumbers(); };
            grid.UserAddedRow += delegate { BindStepCheck(); };
            grid.CurrentCellChanged += delegate { BindStepCheck(); };
            EventHandler updateSummary = delegate
            {
                if (!rebinding && boundRow >= 0 && boundRow < grid.Rows.Count && !grid.Rows[boundRow].IsNewRow)
                    grid.Rows[boundRow].Cells[11].Value = RuleText(actionKey.SelectedIndex > 0 ? actionKey.Text : null,
                        alternativeTarget.Text, nextTarget.Text, preCheck.IsChecked, stepCheck.IsChecked, alternative.IsChecked, optional.Checked);
            };
            actionKey.SelectedIndexChanged += updateSummary;
            actionKey.SelectedIndexChanged += delegate {
                if (!rebinding && boundRow >= 0 && boundRow < grid.Rows.Count)
                {
                    var row = grid.Rows[boundRow];
                    var checks = row.Tag as StepChecks;
                    if (checks != null) {
                        checks.Key = actionKey.SelectedIndex > 0 ? (string)actionKey.SelectedItem : null;
                        RefreshRangeCell(row);
                        UpdatePreview(row);
                    }
                }
            };
            alternativeTarget.TextChanged += updateSummary;
            nextTarget.TextChanged += updateSummary;
            preCheck.Changed += updateSummary;
            alternative.Changed += updateSummary;
            optional.CheckedChanged += updateSummary;
            optional.Margin = new Padding(6,6,0,0);
            stepCheck.Changed += updateSummary;
            UpdateStepNumbers();
            layout.Controls.Add(grid, 0, 1);
            var tabs = checkTabs;
            tabs.Dock = DockStyle.Fill;
            tabs.Padding = new Point(s(16), s(7));
            layout.Controls.Add(tabs, 0, 2);
            AddPage(tabs, "任务设置", config, noteLine);
            AddPage(tabs, "循环与分支", loopLine, routes);
            var guide = Flow();
            guide.Controls.Add(new Label { Text = "默认按坐标和等待时间回放。仅在需要时拾取稳定色块，避开头像和动画。",
                Margin = new Padding(2,6,6,0), ForeColor = Color.FromArgb(48,79,202), AutoSize = true });
            AddAction(guide, "? 怎么设置", delegate { ShowChecksHelp(); });
            guide.Controls.Add(optional);
            hints.SetToolTip(optional, "仅适用于操作前等待。例如没有奖励弹窗时跳过领取步骤。");
            AddPage(tabs, "画面校验", guide, startCheck, preCheck, alternative, stepCheck);
            hints.SetToolTip(startCheck, "每轮开始前检查一次，适用于整个任务。");
            hints.SetToolTip(preCheck, "当前步骤执行前等待目标画面。");
            hints.SetToolTip(alternative, "主画面未匹配时再看这里。");
            hints.SetToolTip(stepCheck, "当前步骤执行后检查操作是否成功。");
            var current = new Label { AutoSize = true, ForeColor = Color.FromArgb(48,79,202), Margin = new Padding(s(16), s(6), 0, 0) };
            identity.Controls.Add(current);
            grid.CurrentCellChanged += delegate { current.Text = grid.CurrentRow == null || grid.CurrentRow.IsNewRow ? "" : "正在编辑  ·  第 " + (grid.CurrentRow.Index+1) + " 步"; };

            var actions = Flow();
            AddAction(actions, "上移", delegate { MoveRow(-1); });
            AddAction(actions, "下移", delegate { MoveRow(1); });
            AddAction(actions, "删除步骤", delegate
            {
                if (!grid.EndEdit() || grid.CurrentRow == null || grid.CurrentRow.IsNewRow) return;
                FlushStepCheck();
                int removed = grid.CurrentRow.Index + 1;
                RemapTargets(delegate(int n) {
                    if (n == removed) throw new InvalidDataException("其他步骤会跳到此步，请先修改跳转目标。");
                    return n > removed ? n - 1 : n;
                });
                boundRow = -1;
                grid.Rows.Remove(grid.CurrentRow);
                BindStepCheck();
            });
            cancelPickButton = AddAction(actions, "取消拾取", delegate
            {
                if (this.cancelPick != null) this.cancelPick();
                cancelPickButton.Enabled = false;
                pickStatusLabel.Text = "已取消拾取。";
            });
            cancelPickButton.Enabled = false;
            Button saveButton = AddAction(actions, "保存任务", Save);
            Button cancel = AddAction(actions, "取消", delegate { DialogResult = DialogResult.Cancel; });
            actions.Controls.Add(pickStatusLabel);
            AcceptButton = saveButton;
            CancelButton = cancel;
            layout.Controls.Add(actions, 0, 3);
            BindStepCheck();
        }

        protected override void OnFormClosed(FormClosedEventArgs args)
        {
            if (cancelPick != null) cancelPick();
            base.OnFormClosed(args);
        }

        private static string FormatChecks(StepChecks checks)
        {
            if (checks == null) return "—";
            return RuleText(checks.Key, checks.AlternativeTarget.ToString(), checks.NextTarget.ToString(),
                checks.Pre != null && checks.Pre.Enabled, checks.Post != null && checks.Post.Enabled,
                checks.Alternative != null && checks.Alternative.Enabled, checks.Optional);
        }

        private static string RuleText(string key, string alternate, string next, bool pre, bool post, bool other, bool skip)
        {
            var rules = new List<string>();
            if (!String.IsNullOrEmpty(key)) rules.Add("按键 " + key);
            if (pre) rules.Add(other ? "等任一画面" : "等画面再操作");
            if (skip) rules.Add("超时跳过");
            if (post) rules.Add("操作后检查结果");
            if (alternate.Length > 0) rules.Add(alternate == "0" ? "备选时结束" : "备选到第" + alternate + "步");
            if (next.Length > 0) rules.Add(next == "0" ? "完成后结束" : "完成到第" + next + "步");
            return rules.Count == 0 ? "—" : String.Join(" · ",rules);
        }

        private void ShowChecksHelp()
        {
            MessageBox.Show(this,
                "新录制的任务默认不检查颜色。头像、倒计时或动画经常变化，建议只设置等待时间。先选中表格里的一步，再点「从窗口拾取」，切回程序，把鼠标悬停在稳定色块上按 Ctrl+Shift+F8。\n\n"
                + "每轮开始 · 检查起点　整条任务共用。在首页选一个固定图标，避免从错误页面开始。\n\n"
                + "操作前 · 等画面　例如等到结算按钮出现才点击。把本步等待改短，最长等待可填 240000 毫秒（4 分钟）。\n\n"
                + "操作前 · 另一种画面　例如失败结算。配合上一项使用，两种画面任一匹配即可。只有偶发弹窗才建议勾选超时跳过。\n\n"
                + "操作后 · 检查结果　例如打开邮件后，检查邮件标题是否出现。超时后按重试和失败设置处理。\n\n"
                + "中心 X、Y 和边长确定取色方块。目标色是方块内的平均颜色。#28260E 表示红 40、绿 38、蓝 14。允许色差 12 表示每个通道相差不超过 12。数值越大越宽松。\n\n"
                + "「只验画面」可在不点击的情况下检查颜色。步骤截图是操作前的参考图，不用于取色。",
                "画面校验怎么用",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }

        private void BeginPick(CheckEditor editor)
        {
            if (startPick == null) return;
            DataGridViewRow pickedRow = null;
            if (editor == stepCheck || editor == preCheck || editor == alternative)
            {
                if (grid.CurrentRow == null || grid.CurrentRow.IsNewRow) return;
                pickedRow = grid.CurrentRow;
            }
            cancelPickButton.Enabled = true;
            pickStatusLabel.Text = "正在校准目标窗口…";
            startPick(editor.CurrentSize(),
                delegate(int px, int py, int pcolor)
                {
                    if (IsDisposed) return;
                    cancelPickButton.Enabled = false;
                    if (pickedRow != null)
                    {
                        if (pickedRow.DataGridView != grid) return;
                        grid.CurrentCell = pickedRow.Cells[0];
                        BindStepCheck();
                    }
                    editor.ApplyPick(px, py, pcolor);
                    Activate();
                },
                delegate(string statusText, bool stillPicking)
                {
                    if (IsDisposed) return;
                    pickStatusLabel.Text = statusText;
                    cancelPickButton.Enabled = stillPicking;
                });
        }

        private void BeginRegionPick(bool ellipse)
        {
            if (!grid.EndEdit() || grid.CurrentRow == null || grid.CurrentRow.IsNewRow) return;
            DataGridViewRow row = grid.CurrentRow;
            if (OptionalInteger(row, 4, "拖拽终点").HasValue || OptionalInteger(row, 5, "拖拽终点").HasValue
                || OptionalInteger(row, 7, "滚轮增量").GetValueOrDefault() != 0)
                throw new InvalidDataException("请选中一个点击步骤。");
            pickStatusLabel.Text = "正在校准目标窗口…";
            cancelPickButton.Enabled = true;
            startRegionPick(this, ellipse, delegate(ClickRegion region, Bitmap frame)
            {
                if (IsDisposed || row.DataGridView != grid) return;
                SetClickRegion(row, region);
                var info = (StepChecks)row.Tag;
                int x, y;
                if (Images != null && !String.IsNullOrEmpty(info.PreviewId)
                    && Int32.TryParse(Convert.ToString(row.Cells[1].Value),out x) && x >= 0 && x < frame.Width
                    && Int32.TryParse(Convert.ToString(row.Cells[2].Value),out y) && y >= 0 && y < frame.Height)
                {
                    // Keep the actual recording whenever the outline fits the original crop.
                    using (Image original = Images.Read(info.PreviewId))
                    {
                        if (original == null || !info.MatchesImage(x,y) ||
                            !Captures.Crop(frame.Width,frame.Height,x,y,original.Width,original.Height)
                                .Contains(new Rectangle(region.X,region.Y,region.Width,region.Height)))
                        {
                            Rectangle crop = Captures.StepArea(frame.Width,frame.Height,x,y,region);
                            using (var picture = frame.Clone(crop, PixelFormat.Format24bppRgb))
                                info.PreviewId = Images.Save(picture, false);
                            info.ImageX = x;
                            info.ImageY = y;
                            info.ImageIsKey = false;
                        }
                    }
                }
                UpdatePreview(row);
            }, delegate(string message, bool active)
            {
                if (IsDisposed) return;
                pickStatusLabel.Text = message;
                cancelPickButton.Enabled = active;
            });
        }

        private void ClearClickRegion()
        {
            if (grid.CurrentRow == null || grid.CurrentRow.IsNewRow) return;
            if (cancelPick != null) cancelPick();
            cancelPickButton.Enabled = false;
            SetClickRegion(grid.CurrentRow, null);
            UpdatePreview(grid.CurrentRow);
            pickStatusLabel.Text = "已清除点击浮动范围。";
        }

        private static void SetClickRegion(DataGridViewRow row, ClickRegion region)
        {
            var checks = row.Tag as StepChecks ?? new StepChecks();
            checks.Region = region;
            row.Tag = checks;
            RefreshRangeCell(row);
        }

        private static string FormatRegion(StepChecks checks)
        {
            return checks.Region == null ? "设置 ▾" : checks.Region.ToString() + " ▾";
        }

        private void UpdateLoopControls()
        {
            loopStart.Enabled = loopEnd.Enabled = loopInterval.Enabled = loopRuns.Value > 1;
        }

        private void UpdateStepNumbers()
        {
            foreach (DataGridViewRow row in grid.Rows)
                if (!row.IsNewRow) row.HeaderCell.Value = (row.Index + 1).ToString();
        }

        private static void AddPage(TabControl tabs, string title, params Control[] controls)
        {
            var page = new TabPage(title) { BackColor = Color.White, AutoScroll = true, Padding = new Padding(8) };
            var rows = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = controls.Length };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for (int i = 0; i < controls.Length; i++)
            {
                rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                rows.Controls.Add(controls[i], 0, i);
            }
            page.Controls.Add(rows);
            tabs.TabPages.Add(page);
        }

        private static FlowLayoutPanel Flow()
        {
            return new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        }

        private static NumericUpDown Number(int min, int max)
        {
            return new NumericUpDown { Minimum = min, Maximum = max, Width = max <= 100 ? 52 : 80 };
        }

        private static void Field(FlowLayoutPanel layout, string label, Control input)
        {
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(4, 6, 2, 0) });
            layout.Controls.Add(input);
        }

        private Button AddAction(FlowLayoutPanel row, string label, Action action)
        {
            var button = new Button { Text = label, AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(6,3,6,3),
                ForeColor = label == "保存任务" ? Color.White : Color.FromArgb(32,47,88),
                BackColor = label == "保存任务" ? Color.FromArgb(48,79,202) : Color.White };
            button.FlatAppearance.BorderColor = Color.FromArgb(208,218,238);
            button.Click += delegate
            {
                try { action(); }
                catch (Exception error)
                {
                    MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            row.Controls.Add(button);
            return button;
        }

        private void RemapTargets(Func<int, int> map)
        {
            var changes = new List<Action>();
            foreach (DataGridViewRow row in grid.Rows)
            {
                var info = row.Tag as StepChecks;
                if (info == null) continue;
                int? alt = info.AlternativeTarget.HasValue ? (int?)map(info.AlternativeTarget.Value) : null;
                int? next = info.NextTarget.HasValue ? (int?)map(info.NextTarget.Value) : null;
                changes.Add(delegate {
                    info.AlternativeTarget = alt;
                    info.NextTarget = next;
                    row.Cells[11].Value = FormatChecks(info);
                });
            }
            foreach (var apply in changes) apply();
        }

        private void MoveRow(int direction)
        {
            if (!grid.EndEdit()) return;
            if (grid.CurrentRow == null || grid.CurrentRow.IsNewRow) return;
            int current = grid.CurrentRow.Index;
            int next = current + direction;
            if (next < 0 || next >= grid.NewRowIndex) return;
            FlushStepCheck();
            RemapTargets(n => n == current + 1 ? next + 1 : n == next + 1 ? current + 1 : n);
            object[] values = grid.Rows[current].Cells.Cast<DataGridViewCell>().Select(cell => cell.Value).ToArray();
            object tag = grid.Rows[current].Tag;
            boundRow = -1;
            rebinding = true;
            try
            {
                grid.Rows.RemoveAt(current);
                grid.Rows.Insert(next, values);
                grid.Rows[next].Tag = tag;
                grid.CurrentCell = grid.Rows[next].Cells[0];
            }
            finally
            {
                rebinding = false;
                BindStepCheck();
            }
        }

        private static int? ReadTarget(TextBox box)
        {
            int value;
            if (String.IsNullOrWhiteSpace(box.Text)) return null;
            if (!Int32.TryParse(box.Text, out value) || value < 0)
                throw new InvalidDataException("跳转请输入后续步骤编号、0 或留空。");
            return value;
        }

        private void FlushStepCheck()
        {
            if (boundRow < 0 || boundRow >= grid.Rows.Count || grid.Rows[boundRow].IsNewRow) return;
            var checks = grid.Rows[boundRow].Tag as StepChecks;
            if (checks != null)
            {
                if (checks.Pre == null) checks.Pre = new ScreenCheck { Enabled = false };
                if (checks.Post == null) checks.Post = new ScreenCheck { Enabled = false };
                preCheck.Store(checks.Pre);
                if (checks.Alternative == null) checks.Alternative = new ScreenCheck();
                alternative.Store(checks.Alternative);
                checks.Optional = optional.Checked;
                checks.AlternativeTarget = ReadTarget(alternativeTarget);
                checks.NextTarget = ReadTarget(nextTarget);
                checks.Key = actionKey.SelectedIndex > 0 ? (string)actionKey.SelectedItem : null;
                RefreshRangeCell(grid.Rows[boundRow]);
                stepCheck.Store(checks.Post);
                grid.Rows[boundRow].Cells[11].Value = FormatChecks(checks);
            }
        }

        private void BindStepCheck()
        {
            if (rebinding) return;
            if (grid.CurrentRow != null && !grid.CurrentRow.IsNewRow && grid.CurrentRow.Index == boundRow) return;
            rebinding = true;
            try
            {
                try
                {
                    FlushStepCheck();
                }
                catch (InvalidDataException error)
                {
                    MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    if (boundRow >= 0 && boundRow < grid.Rows.Count && IsHandleCreated)
                    {
                        DataGridViewRow previous = grid.Rows[boundRow];
                        BeginInvoke((Action)delegate
                        {
                            if (previous.DataGridView == grid) grid.CurrentCell = previous.Cells[0];
                        });
                    }
                    return;
                }
                if (grid.CurrentRow != null && !grid.CurrentRow.IsNewRow)
                {
                    boundRow = grid.CurrentRow.Index;
                    var checks = grid.CurrentRow.Tag as StepChecks;
                    if (checks == null)
                    {
                        checks = new StepChecks();
                        grid.CurrentRow.Tag = checks;
                    }
                    if (checks.Pre == null) checks.Pre = new ScreenCheck { Enabled = false };
                    if (checks.Post == null) checks.Post = new ScreenCheck { Enabled = false };
                    preCheck.Load(checks.Pre);
                    alternative.Load(checks.Alternative ?? new ScreenCheck());
                    optional.Checked = checks.Optional;
                    actionKey.Enabled = nextTarget.Enabled = alternativeTarget.Enabled = true;
                    actionKey.SelectedIndex = String.IsNullOrEmpty(checks.Key) ? 0 : actionKey.Items.IndexOf(checks.Key);
                    nextTarget.Text = checks.NextTarget.ToString();
                    alternativeTarget.Text = checks.AlternativeTarget.ToString();
                    stepCheck.Load(checks.Post);
                }
                else
                {
                    boundRow = -1;
                    preCheck.Load(null);
                    alternative.Load(null);
                    optional.Checked = false;
                    actionKey.Enabled = nextTarget.Enabled = alternativeTarget.Enabled = false;
                    actionKey.SelectedIndex = 0;
                    nextTarget.Clear();
                    alternativeTarget.Clear();
                    stepCheck.Load(null);
                }
            }
            finally
            {
                rebinding = false;
            }
        }

        private void Save()
        {
            try
            {
                if (cancelPick != null) cancelPick();
                if (!grid.EndEdit()) return;
                FlushStepCheck();
                var task = new TaskDefinition {
                    Name = name.Text.Trim(), Notes = notes.Text.Trim(), Enabled = enabled.Checked,
                    WindowWidth = sourceTask.WindowWidth, WindowHeight = sourceTask.WindowHeight, WindowDpi = sourceTask.WindowDpi,
                    StartMs = (int)start.Value, IntervalMs = (int)interval.Value, Rounds = (int)rounds.Value,
                    RoundMs = (int)roundDelay.Value, ReturnsHome = returnsHome.Checked,
                    RetryLimit = (int)retryLimit.Value,
                    OnFailure = onFailure.SelectedIndex == 1 ? "restart" : onFailure.SelectedIndex == 2 ? "skip" : "stop",
                    LoopStart = (int)loopStart.Value, LoopEnd = (int)loopEnd.Value,
                    LoopRuns = (int)loopRuns.Value, LoopIntervalMs = (int)loopInterval.Value,
                    StartCheck = startCheck.Read()
                };
                foreach (DataGridViewRow row in grid.Rows)
                {
                    if (row.IsNewRow) continue;
                    string stepName = Convert.ToString(row.Cells[0].Value).Trim();
                    string wait = Convert.ToString(row.Cells[3].Value).Trim();
                    int? x2 = OptionalInteger(row, 4);
                    int? y2 = OptionalInteger(row, 5);
                    if (x2.HasValue != y2.HasValue)
                        throw new InvalidDataException(String.Format("第 {0} 步的拖拽终点需要同时填写 X 和 Y。", row.Index + 1));
                    var checks = row.Tag as StepChecks;
                    ScreenCheck pre = checks != null && checks.Pre != null && checks.Pre.Enabled ? checks.Pre : null;
                    ScreenCheck post = checks != null && checks.Post != null && checks.Post.Enabled ? checks.Post : null;
                    bool key = checks != null && !String.IsNullOrEmpty(checks.Key);
                    int x = key ? 0 : CellInteger(row,1), y = key ? 0 : CellInteger(row,2);
                    task.Steps.Add(new Step {
                        Name = stepName.Length > 0 ? stepName : null,
                        PreviewId = checks != null && checks.MatchesImage(x,y) ? checks.PreviewId : null,
                        Key = checks == null ? null : checks.Key,
                        AlternativeTarget = checks == null ? null : checks.AlternativeTarget,
                        NextTarget = checks == null ? null : checks.NextTarget,
                        X = x, Y = y,
                        X2 = x2, Y2 = y2, DragMs = OptionalInteger(row, 6, "拖拽终点和拖动时长"),
                        RightClick = Object.Equals(row.Cells["RightClick"].Value, true),
                        WheelDelta = OptionalInteger(row, 7, "滚轮增量"),
                        WaitMs = wait.Length > 0 ? CellInteger(row, 3) : (int?)null,
                        Confirm = Object.Equals(row.Cells[8].Value, true),
                        JitterPx = OptionalInteger(row, 9, "随机范围"),
                        Region = checks == null ? null : checks.Region,
                        PreCheck = pre,
                        Alternative = checks != null && checks.Alternative != null && checks.Alternative.Enabled ? checks.Alternative : null,
                        SkipIfAbsent = checks != null && checks.Optional,
                        Check = post
                    });
                }
                task.Validate();
                SavedStep = grid.CurrentRow == null || grid.CurrentRow.IsNewRow ? -1 : grid.CurrentRow.Index;
                save(task);
                DialogResult = DialogResult.OK;
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static int CellInteger(DataGridViewRow row, int column)
        {
            int value;
            if (!Int32.TryParse(Convert.ToString(row.Cells[column].Value), out value))
                throw new InvalidDataException(String.Format("请检查第 {0} 步的坐标和等待时间。", row.Index + 1));
            return value;
        }

        private static int? OptionalInteger(DataGridViewRow row, int column, string fieldName = "拖拽终点和拖动时长")
        {
            string text = Convert.ToString(row.Cells[column].Value).Trim();
            if (text.Length == 0) return null;
            int value;
            if (!Int32.TryParse(text, out value))
                throw new InvalidDataException(String.Format("请检查第 {0} 步的{1}。", row.Index + 1, fieldName));
            return value;
        }
    }
}

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace FlowRecorder.Windows
{
    public sealed class Window
    {
        public IntPtr Handle;
        public uint ProcessId;
        public int Width;
        public int Height;
        public uint Dpi;
    }

    public static class Native
    {
        public static readonly IntPtr PerMonitorAwareV2 = new IntPtr(-4);

        [StructLayout(LayoutKind.Sequential)]
        public struct Point { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Message
        {
            public IntPtr Window;
            public uint Id;
            public UIntPtr WParam;
            public IntPtr LParam;
            public uint Time;
            public Point Position;
            public uint Private;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int X, Y;
            public uint Data, Flags, Time;
            public UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input { public uint Type; public MouseInput Mouse; }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            public ushort VirtualKey, Scan;
            public uint Flags, Time;
            public UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputPayload
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyboardInput Keyboard;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyInput { public uint Type; public InputPayload Payload; }

        [DllImport("user32.dll", EntryPoint = "SendInput")]
        private static extern uint SendKeysNative(uint count, KeyInput[] inputs, int size);

        internal static bool Held(int code) { return (GetAsyncKeyState(code) & 0x8000) != 0; }
        internal static bool Modified() { return Held(16) || Held(17) || Held(18) || Held(91) || Held(92); }

        internal static bool Tap(Window window, int code)
        {
            if (code == 0 || !IsReady(window) || Modified() || Held(code)) return false;
            KeyInput down = new KeyInput { Type = 1 };
            down.Payload.Keyboard.VirtualKey = (ushort)code;
            if (code >= 37 && code <= 40) down.Payload.Keyboard.Flags = 1;
            KeyInput up = down;
            up.Payload.Keyboard.Flags |= 2;
            int size = Marshal.SizeOf(typeof(KeyInput));
            uint sent = SendKeysNative(2, new[] { down, up }, size);
            if (sent == 1) SendKeysNative(1, new[] { up }, size);
            return sent == 2;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref uint length);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32.dll")]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll")]
        private static extern bool GetTokenInformation(IntPtr token, int info, out int value, uint size, out uint needed);
        [DllImport("user32.dll")]
        public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int maxCount);
        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr window);
        private delegate bool EnumWindowsCallback(IntPtr window, IntPtr data);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr data);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")]
        private static extern bool ScreenToClient(IntPtr window, ref Point point);
        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")]
        private static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")]
        private static extern bool PeekMessage(out Message message, IntPtr window, uint first, uint last, uint flags);

        public static bool Register(int id, uint key)
        {
            const uint ControlShiftNoRepeat = 0x4006;
            return RegisterHotKey(IntPtr.Zero, id, ControlShiftNoRepeat, key);
        }

        public static void Unregister(int id)
        {
            UnregisterHotKey(IntPtr.Zero, id);
        }

        public static int NextHotkey()
        {
            const uint HotkeyMessage = 0x0312;
            Message message;
            return PeekMessage(out message, IntPtr.Zero, HotkeyMessage, HotkeyMessage, 1)
                ? (int)message.WParam.ToUInt64() : 0;
        }

        private static string ReadExecutablePath(uint processId)
        {
            const uint QueryLimitedInformation = 0x1000;
            IntPtr process = OpenProcess(QueryLimitedInformation, false, processId);
            if (process == IntPtr.Zero) return null;
            try
            {
                var path = new StringBuilder(32768);
                uint length = (uint)path.Capacity;
                return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : null;
            }
            finally { CloseHandle(process); }
        }

        public static bool? IsElevated(uint processId)
        {
            const uint QueryLimitedInformation = 0x1000;
            const uint TokenQuery = 8;
            const int TokenElevation = 20;
            IntPtr process = OpenProcess(QueryLimitedInformation, false, processId);
            if (process == IntPtr.Zero) return null;
            try
            {
                IntPtr token;
                if (!OpenProcessToken(process, TokenQuery, out token)) return null;
                try
                {
                    int elevation;
                    uint needed;
                    if (!GetTokenInformation(token, TokenElevation, out elevation, sizeof(int), out needed)) return null;
                    return elevation != 0;
                }
                finally { CloseHandle(token); }
            }
            finally { CloseHandle(process); }
        }

        public static Window InspectForeground(out string executablePath, out string title, out string reason)
        {
            executablePath = null;
            title = null;
            reason = "No foreground window is available.";
            IntPtr handle = GetForegroundWindow();
            if (handle == IntPtr.Zero) return null;
            IntPtr root = GetAncestor(handle, 2);
            if (root != IntPtr.Zero) handle = root;

            uint processId;
            if (GetWindowThreadProcessId(handle, out processId) == 0) return null;
            executablePath = ReadExecutablePath(processId);
            if (executablePath == null)
            {
                reason = "Could not read the executable path of the foreground process (PID " + processId + ").";
                return null;
            }
            title = ReadWindowTitle(handle);
            Rect rect;
            if (!GetClientRect(handle, out rect) || rect.Right < 1 || rect.Bottom < 1)
            {
                reason = "Could not read the window client area.";
                return null;
            }
            reason = null;
            return new Window {
                Handle = handle, ProcessId = processId, Width = rect.Right,
                Height = rect.Bottom, Dpi = GetDpiForWindow(handle)
            };
        }

        public static Window FindWindowByHandle(IntPtr handle, string executablePath, out string reason)
        {
            reason = "Pinned window unavailable.";
            if (handle == IntPtr.Zero || !IsWindow(handle)) return null;
            uint processId;
            if (GetWindowThreadProcessId(handle, out processId) == 0) return null;
            string actualPath = ReadExecutablePath(processId);
            if (actualPath == null || !String.Equals(actualPath, executablePath, StringComparison.OrdinalIgnoreCase))
                return null;
            Rect rect;
            if (!GetClientRect(handle, out rect) || rect.Right < 1 || rect.Bottom < 1) return null;
            reason = null;
            return new Window {
                Handle = handle, ProcessId = processId, Width = rect.Right,
                Height = rect.Bottom, Dpi = GetDpiForWindow(handle)
            };
        }

        private static string ReadWindowTitle(IntPtr handle)
        {
            int length = GetWindowTextLength(handle);
            if (length <= 0) return String.Empty;
            var buffer = new StringBuilder(length + 1);
            GetWindowText(handle, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        public static Window FindTargetWindow(string executablePath, string windowTitle, out string reason)
        {
            Window found = null;
            bool multiple = false;
            bool hasTitle = !String.IsNullOrEmpty(windowTitle);
            EnumWindows(delegate(IntPtr handle, IntPtr data)
            {
                if (!IsWindowVisible(handle) || IsIconic(handle)) return true;
                if (!hasTitle && GetWindow(handle, 4 /* GW_OWNER */) != IntPtr.Zero) return true;
                string title = ReadWindowTitle(handle);
                if (hasTitle ? !String.Equals(title, windowTitle, StringComparison.Ordinal) : title.Length == 0) return true;
                string ignored;
                Window candidate = FindWindowByHandle(handle, executablePath, out ignored);
                if (candidate == null) return true;
                if (found != null)
                {
                    multiple = true;
                    return false;
                }
                found = candidate;
                return true;
            }, IntPtr.Zero);
            reason = multiple ? "multiple" : found == null ? "missing" : null;
            return multiple ? null : found;
        }

        public static bool IsVisibleWindow(Window window)
        {
            return IsWindowVisible(window.Handle) && !IsIconic(window.Handle);
        }

        public static bool RequiredOuterSize(Window window, int width, int height, out int outerWidth, out int outerHeight)
        {
            outerWidth = outerHeight = 0;
            Rect outer;
            if (!GetWindowRect(window.Handle, out outer)) return false;
            outerWidth = outer.Right - outer.Left + width - window.Width;
            outerHeight = outer.Bottom - outer.Top + height - window.Height;
            return true;
        }

        public static bool RequestClientSize(Window window, int width, int height,
            int left, int top, int right, int bottom)
        {
            Rect outer;
            if (!HasLayout(window) || IsIconic(window.Handle) || IsZoomed(window.Handle)
                || !GetWindowRect(window.Handle, out outer)) return false;
            int outerWidth = outer.Right - outer.Left + width - window.Width;
            int outerHeight = outer.Bottom - outer.Top + height - window.Height;
            if (outerWidth > right - left || outerHeight > bottom - top) return false;
            int x = Math.Max(left, Math.Min(outer.Left, right - outerWidth));
            int y = Math.Max(top, Math.Min(outer.Top, bottom - outerHeight));
            if (width == window.Width && height == window.Height && x == outer.Left && y == outer.Top) return true;
            const uint KeepOrderAndActivation = 0x0004 | 0x0010 | 0x4000;
            return SetWindowPos(window.Handle, IntPtr.Zero, x, y, outerWidth, outerHeight, KeepOrderAndActivation);
        }

        public static bool HasLayout(Window window)
        {
            uint processId;
            Rect rect;
            return GetWindowThreadProcessId(window.Handle, out processId) != 0
                && processId == window.ProcessId
                && GetClientRect(window.Handle, out rect)
                && rect.Right == window.Width && rect.Bottom == window.Height
                && GetDpiForWindow(window.Handle) == window.Dpi;
        }

        public static bool IsReady(Window window)
        {
            return GetForegroundWindow() == window.Handle && HasLayout(window);
        }

        private static bool Contains(Window window, Point point)
        {
            return point.X >= 0 && point.X < window.Width
                && point.Y >= 0 && point.Y < window.Height;
        }

        private static bool HitsWindow(Window window, Point screenPoint)
        {
            const uint Root = 2;
            return GetAncestor(WindowFromPoint(screenPoint), Root) == window.Handle;
        }

        public static bool RecordPoint(Window window, out Point point)
        {
            point = new Point();
            return IsReady(window) && GetCursorPos(out point)
                && HitsWindow(window, point)
                && ScreenToClient(window.Handle, ref point) && Contains(window, point);
        }

        public static bool TryRecordAt(Window window, ref Point point)
        {
            return IsReady(window) && HitsWindow(window, point)
                && ScreenToClient(window.Handle, ref point) && Contains(window, point);
        }

        public static bool TryScreenPoint(Window window, ref Point point)
        {
            return IsReady(window) && Contains(window, point)
                && ClientToScreen(window.Handle, ref point) && HitsWindow(window, point);
        }

        public static bool TryMove(Window window, Point point)
        {
            return TryScreenPoint(window, ref point) && SetCursorPos(point.X, point.Y);
        }

        public static bool TryClick(Window window, Point point)
        {
            return TryClick(window, point, false);
        }

        public static bool TryClick(Window window, Point point, bool right)
        {
            if ((GetAsyncKeyState(2) & 0x8000) != 0) return false;
            if (!IsReady(window) || !Contains(window, point)
                || (GetAsyncKeyState(1) & 0x8000) != 0
                || !ClientToScreen(window.Handle, ref point)
                || !HitsWindow(window, point)
                || !SetCursorPos(point.X, point.Y)) return false;

            Point cursor;
            if (!IsReady(window) || !GetCursorPos(out cursor)
                || cursor.X != point.X || cursor.Y != point.Y || !HitsWindow(window, cursor)) return false;

            Input down = new Input { Mouse = new MouseInput { Flags = right ? 0x0008u : 0x0002u } };
            Input up = new Input { Mouse = new MouseInput { Flags = right ? 0x0010u : 0x0004u } };
            int size = Marshal.SizeOf(typeof(Input));
            uint sent = SendInput(2, new[] { down, up }, size);
            if (sent == 1) SendInput(1, new[] { up }, size);
            return sent == 2;
        }

        public static DragInput BeginDrag(Window window, Point from, Point to, int durationMs)
        {
            return BeginDragInternal(window, from, to, durationMs, 0, 0, 0, 0, true, 0);
        }

        public static DragInput BeginHumanDrag(Window window, Point from, Point to, int durationMs,
            int curveX, int curveY, int preHoldMs, int postHoldMs, int seed)
        {
            return BeginDragInternal(window, from, to, durationMs, curveX, curveY, preHoldMs, postHoldMs, false, seed);
        }

        private static DragInput BeginDragInternal(Window window, Point from, Point to, int durationMs,
            int curveX, int curveY, int preHoldMs, int postHoldMs, bool linear, int seed)
        {
            Point origin = from;
            Point toClient = to;
            if ((GetAsyncKeyState(1) & 0x8000) != 0
                || !TryScreenPoint(window, ref from) || !TryScreenPoint(window, ref to)
                || !SetCursorPos(from.X, from.Y)) return null;

            Point cursor;
            if (!IsReady(window) || !GetCursorPos(out cursor)
                || cursor.X != from.X || cursor.Y != from.Y || !HitsWindow(window, cursor)) return null;

            var drag = new DragInput(window, origin, toClient, from, to, durationMs, curveX, curveY, preHoldMs, postHoldMs, linear, seed);
            return SendMouseButton(0x0002) ? drag : null;
        }

        public static bool TryWheel(Window window, Point point, int delta)
        {
            if (delta == 0 || !IsReady(window) || !Contains(window, point)
                || (GetAsyncKeyState(1) & 0x8000) != 0
                || !ClientToScreen(window.Handle, ref point)
                || !HitsWindow(window, point)
                || !SetCursorPos(point.X, point.Y)) return false;

            Point cursor;
            if (!IsReady(window) || !GetCursorPos(out cursor)
                || cursor.X != point.X || cursor.Y != point.Y || !HitsWindow(window, cursor)) return false;

            return SendMouseWheel(delta);
        }

        private static void ComputeMoveParams(Point startScreen, Point targetScreen, int seed, ref int hoverMs,
            out int moveMs, out int curveX, out int curveY, out int overshootPx)
        {
            uint s = (uint)(seed == 0 ? 1 : seed);
            Func<int> nextByte = delegate { s = s * 1664525u + 1013904223u; return (int)((s >> 16) & 255); };
            int dx = targetScreen.X - startScreen.X;
            int dy = targetScreen.Y - startScreen.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            moveMs = 0; curveX = 0; curveY = 0; overshootPx = 0;
            if (dist >= 12.0)
            {
                double speedJitter = 0.85 + (nextByte() / 255.0) * 0.30;
                moveMs = Math.Max(85, Math.Min(420, (int)Math.Round((70.0 + 11.0 * Math.Sqrt(dist)) * speedJitter)));
                double sign = (nextByte() & 1) == 0 ? 1.0 : -1.0;
                double arcRatio = sign * (0.04 + (nextByte() / 255.0) * 0.11);
                curveX = (int)Math.Round(Math.Max(-110.0, Math.Min(110.0, -dy * arcRatio)));
                curveY = (int)Math.Round(Math.Max(-110.0, Math.Min(110.0, dx * arcRatio)));
                if (dist > 260.0 && (nextByte() & 3) == 0)
                    overshootPx = 5 + (nextByte() % 8);
            }
            else
            {
                hoverMs = Math.Min(hoverMs, 25);
            }
        }

        private static bool MoveAlongCurve(Point startScreen, Point targetScreen, long elapsed, int moveMs,
            int curveX, int curveY, int overshootPx)
        {
            double u = (double)elapsed / moveMs;
            double t = u * u * (3.0 - 2.0 * u);
            double omt = 1.0 - t;
            double ctrlX = (startScreen.X + targetScreen.X) * 0.5 + curveX;
            double ctrlY = (startScreen.Y + targetScreen.Y) * 0.5 + curveY;
            double bx = omt * omt * startScreen.X + 2.0 * omt * t * ctrlX + t * t * targetScreen.X;
            double by = omt * omt * startScreen.Y + 2.0 * omt * t * ctrlY + t * t * targetScreen.Y;
            if (overshootPx > 0)
            {
                double dx = targetScreen.X - startScreen.X;
                double dy = targetScreen.Y - startScreen.Y;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist > 1.0)
                {
                    double bump = Math.Sin(Math.PI * u) * u * u * overshootPx;
                    bx += (dx / dist) * bump;
                    by += (dy / dist) * bump;
                }
            }
            return SetCursorPos((int)Math.Round(bx), (int)Math.Round(by));
        }

        public static ClickInput BeginHumanClick(Window window, Point targetClient, int holdMs, int hoverMs, int seed)
        {
            Point targetScreen = targetClient;
            if ((GetAsyncKeyState(1) & 0x8000) != 0 || !TryScreenPoint(window, ref targetScreen)) return null;

            Point startScreen;
            if (!GetCursorPos(out startScreen)) startScreen = targetScreen;

            int moveMs, curveX, curveY, overshootPx;
            ComputeMoveParams(startScreen, targetScreen, seed, ref hoverMs, out moveMs, out curveX, out curveY, out overshootPx);

            var click = new ClickInput(window, targetClient, startScreen, moveMs, hoverMs, holdMs, curveX, curveY, overshootPx);
            if (moveMs <= 0 && hoverMs <= 0)
            {
                if (!click.TryPress(targetScreen)) return null;
            }
            return click;
        }

        public static WheelInput BeginHumanWheel(Window window, Point targetClient, int delta, int hoverMs, int seed)
        {
            Point targetScreen = targetClient;
            if (delta == 0 || (GetAsyncKeyState(1) & 0x8000) != 0 || !TryScreenPoint(window, ref targetScreen)) return null;

            Point startScreen;
            if (!GetCursorPos(out startScreen)) startScreen = targetScreen;

            int moveMs, curveX, curveY, overshootPx;
            ComputeMoveParams(startScreen, targetScreen, seed, ref hoverMs, out moveMs, out curveX, out curveY, out overshootPx);

            return new WheelInput(window, targetClient, startScreen, moveMs, hoverMs, delta, curveX, curveY, overshootPx, seed);
        }

        private static bool SendMouseButton(uint flags)
        {
            Input input = new Input { Mouse = new MouseInput { Flags = flags } };
            return SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Input))) == 1;
        }

        private static bool SendMouseWheel(int delta)
        {
            Input input = new Input { Mouse = new MouseInput { Flags = 0x0800, Data = unchecked((uint)delta) } };
            return SendInput(1, new[] { input }, Marshal.SizeOf(typeof(Input))) == 1;
        }

        public sealed class ClickInput : IDisposable
        {
            private readonly Window window;
            private readonly Point targetClient, startScreen;
            private readonly int moveMs, hoverMs, holdMs, curveX, curveY, overshootPx;
            private readonly Stopwatch clock = Stopwatch.StartNew();
            private readonly Stopwatch stageClock = new Stopwatch();
            private int stage; // 0: moving, 1: hovering, 2: pressed, 3: released

            internal ClickInput(Window window, Point targetClient, Point startScreen,
                int moveMs, int hoverMs, int holdMs, int curveX, int curveY, int overshootPx)
            {
                this.window = window;
                this.targetClient = targetClient;
                this.startScreen = startScreen;
                this.moveMs = Math.Max(0, moveMs);
                this.hoverMs = Math.Max(0, hoverMs);
                this.holdMs = Math.Max(15, holdMs);
                this.curveX = curveX;
                this.curveY = curveY;
                this.overshootPx = overshootPx;
            }

            internal bool TryPress(Point targetScreen)
            {
                if (!SetCursorPos(targetScreen.X, targetScreen.Y)) return false;
                Point cursor;
                if (!IsReady(window) || !GetCursorPos(out cursor)
                    || cursor.X != targetScreen.X || cursor.Y != targetScreen.Y
                    || !HitsWindow(window, cursor) || (GetAsyncKeyState(1) & 0x8000) != 0) return false;
                if (!SendMouseButton(0x0002)) return false;
                stage = 2;
                stageClock.Restart();
                return true;
            }

            public bool? Update()
            {
                if (stage == 3) return false;
                if (!IsReady(window))
                {
                    if (stage == 2) Release();
                    return false;
                }
                Point targetScreen = targetClient;
                if (stage < 2 && (!Contains(window, targetClient) || !ClientToScreen(window.Handle, ref targetScreen)))
                    return false;

                if (stage == 0)
                {
                    long elapsed = clock.ElapsedMilliseconds;
                    if (elapsed < moveMs)
                        return MoveAlongCurve(startScreen, targetScreen, elapsed, moveMs, curveX, curveY, overshootPx) ? (bool?)null : false;
                    if (!HitsWindow(window, targetScreen) || !SetCursorPos(targetScreen.X, targetScreen.Y)) return false;
                    if (hoverMs > 0)
                    {
                        stage = 1;
                        stageClock.Restart();
                        return null;
                    }
                    return TryPress(targetScreen) ? (bool?)null : false;
                }
                if (stage == 1)
                {
                    if (stageClock.ElapsedMilliseconds < hoverMs) return null;
                    return TryPress(targetScreen) ? (bool?)null : false;
                }
                return stageClock.ElapsedMilliseconds < holdMs ? (bool?)null : Release();
            }

            private bool Release()
            {
                if (stage == 2)
                {
                    stage = 3;
                    return SendMouseButton(0x0004);
                }
                return false;
            }

            public void Dispose() { Release(); }
        }

        public sealed class WheelInput
        {
            private readonly Window window;
            private readonly Point targetClient, startScreen;
            private readonly int moveMs, hoverMs, curveX, curveY, overshootPx;
            private readonly Stopwatch clock = Stopwatch.StartNew();
            private readonly Stopwatch stageClock = new Stopwatch();
            private int remaining;
            private int nextWait;
            private uint rng;
            private int stage; // 0: moving, 1: hovering, 2: scrolling, 3: done

            internal WheelInput(Window window, Point targetClient, Point startScreen,
                int moveMs, int hoverMs, int delta, int curveX, int curveY, int overshootPx, int seed)
            {
                this.window = window;
                this.targetClient = targetClient;
                this.startScreen = startScreen;
                this.moveMs = Math.Max(0, moveMs);
                this.hoverMs = Math.Max(0, hoverMs);
                this.remaining = delta;
                this.curveX = curveX;
                this.curveY = curveY;
                this.overshootPx = overshootPx;
                this.rng = (uint)(seed == 0 ? 1 : seed);
            }

            private int NextGap()
            {
                rng = rng * 1664525u + 1013904223u;
                return 35 + (int)((rng >> 16) % 61u);
            }

            public bool? Update()
            {
                if (stage == 3 || remaining == 0) return false;
                Point targetScreen = targetClient;
                if (!IsReady(window) || !Contains(window, targetClient) || !ClientToScreen(window.Handle, ref targetScreen))
                    return false;

                if (stage == 0)
                {
                    long elapsed = clock.ElapsedMilliseconds;
                    if (elapsed < moveMs)
                        return MoveAlongCurve(startScreen, targetScreen, elapsed, moveMs, curveX, curveY, overshootPx) ? (bool?)null : false;
                    if (!HitsWindow(window, targetScreen) || !SetCursorPos(targetScreen.X, targetScreen.Y)) return false;
                    stage = 1;
                    stageClock.Restart();
                    if (hoverMs > 0) return null;
                }
                if (stage == 1)
                {
                    if (stageClock.ElapsedMilliseconds < hoverMs) return null;
                    stage = 2;
                    nextWait = 0;
                    stageClock.Restart();
                }
                if (stageClock.ElapsedMilliseconds < nextWait) return null;

                if (!HitsWindow(window, targetScreen) || !SetCursorPos(targetScreen.X, targetScreen.Y)) return false;
                Point cursor;
                if (!GetCursorPos(out cursor) || cursor.X != targetScreen.X || cursor.Y != targetScreen.Y || !HitsWindow(window, cursor))
                    return false;

                int step = remaining > 0 ? Math.Min(120, remaining) : -Math.Min(120, -remaining);
                if (!SendMouseWheel(step)) return false;
                remaining -= step;
                if (remaining == 0)
                {
                    stage = 3;
                    return true;
                }
                nextWait = NextGap();
                stageClock.Restart();
                return null;
            }
        }

        public sealed class DragInput : IDisposable
        {
            private readonly Window window;
            private readonly Point origin, toClient, from, to, ctrlClient;
            private readonly int durationMs, preHoldMs, postHoldMs;
            private readonly bool linear;
            private uint rngState;
            private readonly Stopwatch clock = Stopwatch.StartNew();
            private bool released;

            internal DragInput(Window window, Point origin, Point toClient, Point from, Point to,
                int durationMs, int curveX, int curveY, int preHoldMs, int postHoldMs, bool linear, int seed)
            {
                this.window = window;
                this.origin = origin;
                this.toClient = toClient;
                this.from = from;
                this.to = to;
                this.durationMs = Math.Max(1, durationMs);
                this.preHoldMs = Math.Max(0, preHoldMs);
                this.postHoldMs = Math.Max(0, postHoldMs);
                this.linear = linear;
                this.rngState = (uint)(seed == 0 ? 1 : seed);
                int cx = (origin.X + toClient.X) / 2 + curveX;
                int cy = (origin.Y + toClient.Y) / 2 + curveY;
                this.ctrlClient = new Point {
                    X = Math.Max(0, Math.Min(window.Width - 1, cx)),
                    Y = Math.Max(0, Math.Min(window.Height - 1, cy))
                };
            }

            private int Tremor()
            {
                rngState = rngState * 1664525u + 1013904223u;
                return (int)(rngState % 3u) - 1;
            }

            public bool? Update()
            {
                if (released) return false;
                if (linear)
                {
                    long elapsed = Math.Min(clock.ElapsedMilliseconds, durationMs);
                    Point currentOrigin = origin;
                    Point next = new Point {
                        X = from.X + (int)((to.X - from.X) * elapsed / durationMs),
                        Y = from.Y + (int)((to.Y - from.Y) * elapsed / durationMs)
                    };
                    if (!TryScreenPoint(window, ref currentOrigin) || currentOrigin.X != from.X || currentOrigin.Y != from.Y
                        || !HitsWindow(window, next) || !SetCursorPos(next.X, next.Y))
                    {
                        Release();
                        return false;
                    }
                    return elapsed < durationMs ? (bool?)null : Release();
                }

                long total = clock.ElapsedMilliseconds;
                Point checkOrigin = origin;
                if (!TryScreenPoint(window, ref checkOrigin) || checkOrigin.X != from.X || checkOrigin.Y != from.Y)
                {
                    Release();
                    return false;
                }
                if (total < preHoldMs) return null;

                long moveElapsed = Math.Min(total - preHoldMs, durationMs);
                double u = (double)moveElapsed / durationMs;
                double t = u * u * (3.0 - 2.0 * u);
                double omt = 1.0 - t;
                int nx = (int)Math.Round(omt * omt * origin.X + 2.0 * omt * t * ctrlClient.X + t * t * toClient.X);
                int ny = (int)Math.Round(omt * omt * origin.Y + 2.0 * omt * t * ctrlClient.Y + t * t * toClient.Y);
                if (u > 0.12 && u < 0.88)
                {
                    nx += Tremor();
                    ny += Tremor();
                }
                var clientNext = new Point {
                    X = Math.Max(0, Math.Min(window.Width - 1, nx)),
                    Y = Math.Max(0, Math.Min(window.Height - 1, ny))
                };
                Point screenNext = clientNext;
                if (!TryScreenPoint(window, ref screenNext) || !SetCursorPos(screenNext.X, screenNext.Y))
                {
                    Release();
                    return false;
                }
                return total < (long)preHoldMs + durationMs + postHoldMs ? (bool?)null : Release();
            }

            private bool Release()
            {
                if (!released) released = SendMouseButton(0x0004);
                return released;
            }

            public void Dispose() { Release(); }
        }
    }
}

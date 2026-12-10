using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace HuaweiTurbo
{
    static class Log
    {
        static readonly object Sync = new object();

        public static string Dir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HuaweiTurbo");
            }
        }

        public static void Write(string message)
        {
            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(Dir);
                    string path = Path.Combine(Dir, "button.log");
                    try
                    {
                        if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
                        {
                            string old = Path.Combine(Dir, "button.old.log");
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(path, old);
                        }
                    }
                    catch { }
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine, System.Text.Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    static class Turbo
    {
        static ManagementObject _instance;
        static readonly object Sync = new object();

        static ManagementObject GetInstance()
        {
            if (_instance != null) return _instance;
            ManagementClass cls = new ManagementClass("root\\wmi", "OemWMIMethod", null);
            foreach (ManagementObject item in cls.GetInstances())
            {
                _instance = item;
                break;
            }
            if (_instance == null) throw new InvalidOperationException("OemWMIMethod instance not found");
            return _instance;
        }

        static void ResetInstance()
        {
            lock (Sync)
            {
                if (_instance != null)
                {
                    try { _instance.Dispose(); } catch { }
                    _instance = null;
                }
            }
        }

        public static byte[] Wmaa(byte sfid, byte arg)
        {
            lock (Sync)
            {
                byte[] last = null;
                for (int i = 0; i < 2; i++)
                {
                    ManagementObject instance = GetInstance();
                    ManagementBaseObject inParams = instance.GetMethodParameters("OemWMIfun");
                    byte[] buffer = new byte[64];
                    buffer[0] = 0x04;
                    buffer[1] = sfid;
                    buffer[2] = arg;
                    buffer[3] = 0x00;
                    inParams["u8Input"] = buffer;
                    ManagementBaseObject outParams = instance.InvokeMethod("OemWMIfun", inParams, null);
                    last = (byte[])outParams["u8Output"];
                    if (i == 0) Thread.Sleep(150);
                }
                return last;
            }
        }

        public static int GetState()
        {
            try
            {
                byte[] output = Wmaa(0x0E, 0x00);
                if (output == null || output.Length < 2) return -1;
                return output[1];
            }
            catch
            {
                ResetInstance();
                throw;
            }
        }

        public static bool SetState(bool on)
        {
            try
            {
                Wmaa(0x0F, (byte)(on ? 1 : 0));
                Thread.Sleep(600);
                return GetState() == (on ? 1 : 0);
            }
            catch
            {
                ResetInstance();
                throw;
            }
        }

        public static int ToggleOnce()
        {
            try
            {
                int before = GetState();
                bool target = before != 1;
                Log.Write("TOGGLE start before=" + before + " target=" + (target ? 1 : 0));
                bool ok = SetState(target);
                int after = GetState();
                Log.Write("TOGGLE done ok=" + ok + " after=" + after);
                return ok ? 0 : 2;
            }
            catch (Exception ex)
            {
                Log.Write("TOGGLE error " + ex);
                return ex is UnauthorizedAccessException ? 4 : 3;
            }
        }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int CX;
            public int CY;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public int bmiColors;
        }

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;

        public const uint GW_CHILD = 5;
        public const uint GW_HWNDNEXT = 2;

        public const int WS_POPUP = unchecked((int)0x80000000);
        public const int WS_CHILD = 0x40000000;
        public const int WS_CLIPSIBLINGS = 0x04000000;

        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const int SW_HIDE = 0;
        public const int SW_SHOW = 5;
        public const int SW_SHOWNA = 8;
        public const int SW_SHOWNOACTIVATE = 4;

        public static readonly IntPtr HWND_TOP = IntPtr.Zero;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_NOOWNERZORDER = 0x0200;

        public const int ULW_ALPHA = 2;
        public const byte AC_SRC_OVER = 0;
        public const byte AC_SRC_ALPHA = 1;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string windowName);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        public static extern bool ScreenToClient(IntPtr hWnd, ref POINT point);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder name, int maxCount);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern IntPtr SetParent(IntPtr child, IntPtr parent);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint command);

        [DllImport("user32.dll")]
        public static extern IntPtr GetTopWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int command);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
        static extern int GetWindowLong32(IntPtr hWnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int index, IntPtr value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
        static extern int SetWindowLong32(IntPtr hWnd, int index, int value);

        public static IntPtr GetWindowLongPtr(IntPtr hWnd, int index)
        {
            if (IntPtr.Size == 8) return GetWindowLongPtr64(hWnd, index);
            return new IntPtr(GetWindowLong32(hWnd, index));
        }

        public static IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value)
        {
            if (IntPtr.Size == 8) return SetWindowLongPtr64(hWnd, index, value);
            return new IntPtr(SetWindowLong32(hWnd, index, value.ToInt32()));
        }

        public static int GetStyle(IntPtr hWnd, int index)
        {
            long value = GetWindowLongPtr(hWnd, index).ToInt64();
            return unchecked((int)(uint)value);
        }

        public static void SetStyle(IntPtr hWnd, int index, int value)
        {
            SetWindowLongPtr(hWnd, index, new IntPtr((long)(uint)value));
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO info, uint usage, out IntPtr bits, IntPtr section, uint offset);

        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        public static extern void CopyMemory(IntPtr destination, IntPtr source, UIntPtr length);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hWnd, IntPtr hdcDst, IntPtr pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION blend, int flags);
    }

    static class Taskbar
    {
        // Explorer's taskbar is the Shell_TrayWnd that contains TrayNotifyWnd. Other shells may
        // create their own Shell_TrayWnd in front of it, so do not stop at the first match.
        public static IntPtr FindExplorerTaskbar()
        {
            IntPtr taskbar = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
            while (taskbar != IntPtr.Zero)
            {
                if (Native.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null) != IntPtr.Zero)
                    return taskbar;
                taskbar = Native.FindWindowEx(IntPtr.Zero, taskbar, "Shell_TrayWnd", null);
            }
            return IntPtr.Zero;
        }
    }

    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Log.Write("UIEX " + e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) { Log.Write("APPDOMAIN " + e.ExceptionObject); };

            string[] args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && string.Equals(args[1], "--toggle", StringComparison.OrdinalIgnoreCase))
            {
                Environment.ExitCode = Turbo.ToggleOnce();
                return;
            }

            bool created = false;
            Mutex mutex = null;
            try
            {
                mutex = new Mutex(true, "Local\\HuaweiTurboButtonUI_v2", out created);
            }
            catch
            {
                created = false;
            }
            if (!created) return;

            try
            {
                Application.Run(new TurboContext());
            }
            finally
            {
                if (mutex != null)
                {
                    try { mutex.ReleaseMutex(); } catch { }
                    mutex.Dispose();
                }
            }
        }
    }

    // Owns the visible window. The button lives as a child of Explorer's taskbar; when Explorer
    // restarts that window dies with its parent, so a new one is created and re-attached.
    class TurboContext : ApplicationContext
    {
        TurboForm _form;
        readonly WinTimer _watch = new WinTimer();
        bool _exiting;

        public TurboContext()
        {
            _watch.Interval = 1000;
            _watch.Tick += delegate { Reconcile(); };
            _watch.Start();
            Reconcile();
        }

        void Reconcile()
        {
            if (_exiting) return;
            IntPtr taskbar = Taskbar.FindExplorerTaskbar();
            if (taskbar == IntPtr.Zero) return;

            if (_form != null && !_form.NeedsRebuild(taskbar)) return;

            TurboForm old = _form;
            _form = null;
            if (old != null)
            {
                try { old.PrepareDispose(); } catch { }
                try { old.Dispose(); } catch { }
                Log.Write("REBUILD old window disposed");
            }

            TurboForm form = new TurboForm();
            form.FormClosed += delegate
            {
                if (object.ReferenceEquals(_form, form))
                {
                    _exiting = true;
                    _watch.Stop();
                    ExitThread();
                }
            };
            _form = form;
            try
            {
                form.Show();
                Log.Write("REBUILD window shown taskbar=" + taskbar.ToString("X"));
            }
            catch (Exception ex)
            {
                Log.Write("SHOW error " + ex);
            }
        }
    }

    class TurboForm : Form
    {
        readonly float _scale = 1f;
        readonly ToolTip _tip = new ToolTip();
        readonly ContextMenuStrip _menu = new ContextMenuStrip();
        readonly ContextMenuStrip _trayMenu = new ContextMenuStrip();
        readonly WinTimer _pollTimer = new WinTimer();
        readonly WinTimer _dockTimer = new WinTimer();
        ToolStripMenuItem _toggleItem;
        ToolStripMenuItem _trayToggleItem;
        ToolStripMenuItem _showItem;
        ToolStripMenuItem _dockModeItem;
        ToolStripMenuItem _trayDockModeItem;
        NotifyIcon _notify;

        int _state = -1;
        volatile bool _polling;
        volatile bool _busy;
        volatile bool _hover;
        bool _pressed;
        bool _lightTaskbar;
        bool _docked = true;
        bool _userHidden;
        bool _dragging;
        bool _dragMoved;
        Point _dragStartCursor;
        int _dragStartDockX;
        Point _dragStartFloat;
        DateTime _errorUntil = DateTime.MinValue;
        string _errorText;
        volatile bool _reallyExit;

        IntPtr _rawHandle = IntPtr.Zero;
        IntPtr _taskbarHwnd = IntPtr.Zero;
        bool _attached;
        int _size = 40;
        Rectangle _taskbarRect = Rectangle.Empty;
        Rectangle _trayRect = Rectangle.Empty;
        int _trayClientX;
        Size _taskbarClientSize = Size.Empty;
        int _dockClientX = -1;
        int _floatX;
        int _floatY;

        // The Windows China taskbar weather/"widgets" button is drawn by Explorer's XAML
        // island, not as a window, so a background watcher finds it through UI Automation
        // (UIA calls can take seconds; doing them on the UI thread would freeze the app).
        readonly object _shellWidgetSync = new object();
        Rectangle _shellWidgetRect = Rectangle.Empty;
        bool _shellWidgetKnown;

        int _savedDockX = -1;
        Point _savedFloat = Point.Empty;
        bool _hasSavedFloat;

        public TurboForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = false;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);

            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _scale = Math.Max(1f, Math.Min(3f, g.DpiX / 96f));
            }
            catch { }

            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) this.Icon = icon;
            }
            catch { }

            _savedDockX = ReadInt("dockx.txt", -1);
            _docked = ReadInt("dock.txt", 1) != 0;
            ReadFloatPosition();
            _size = _docked ? DockSize : FloatSize;
            _dockClientX = _savedDockX;

            BuildMenu();
            BuildTray();
            _tip.InitialDelay = 300;
            _tip.ReshowDelay = 100;
            _tip.SetToolTip(this, "高能模式");

            _pollTimer.Interval = 3000;
            _pollTimer.Tick += delegate { PollAsync(); };
            _pollTimer.Start();

            _dockTimer.Interval = 500;
            _dockTimer.Tick += delegate { OnDockTimer(); };
            _dockTimer.Start();

            Thread watcher = new Thread(ShellWidgetWatcher);
            watcher.IsBackground = true;
            watcher.Name = "HuaweiTurbo weather watcher";
            watcher.Start();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                cp.ExStyle |= Native.WS_EX_NOACTIVATE;
                cp.ExStyle |= Native.WS_EX_LAYERED;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _rawHandle = Handle;
        }

        int ReadInt(string name, int fallback)
        {
            try
            {
                string path = Path.Combine(Log.Dir, name);
                if (File.Exists(path))
                {
                    int value;
                    if (int.TryParse(File.ReadAllText(path).Trim(), out value)) return value;
                }
            }
            catch { }
            return fallback;
        }

        void ReadFloatPosition()
        {
            try
            {
                string path = Path.Combine(Log.Dir, "pos.txt");
                if (!File.Exists(path)) return;
                string[] parts = File.ReadAllText(path).Split(',');
                int x, y;
                if (parts.Length == 2 && int.TryParse(parts[0], out x) && int.TryParse(parts[1], out y))
                {
                    _savedFloat = new Point(x, y);
                    _hasSavedFloat = true;
                }
            }
            catch { }
        }

        void SaveMode()
        {
            try
            {
                Directory.CreateDirectory(Log.Dir);
                File.WriteAllText(Path.Combine(Log.Dir, "dock.txt"), _docked ? "1" : "0");
                if (_docked)
                {
                    File.WriteAllText(Path.Combine(Log.Dir, "dockx.txt"), _dockClientX.ToString());
                }
                else
                {
                    File.WriteAllText(Path.Combine(Log.Dir, "pos.txt"), _floatX + "," + _floatY);
                }
            }
            catch { }
        }

        void BuildMenu()
        {
            _toggleItem = new ToolStripMenuItem("开启高能模式", null, delegate { ToggleAsync(); });
            _menu.Items.Add(_toggleItem);
            _menu.Items.Add(new ToolStripMenuItem("刷新状态", null, delegate { PollAsync(); }));
            _menu.Items.Add(new ToolStripSeparator());
            _dockModeItem = new ToolStripMenuItem("改为悬浮模式", null, delegate { ToggleDockMode(); });
            _menu.Items.Add(_dockModeItem);
            _menu.Items.Add(new ToolStripMenuItem("隐藏按钮", null, delegate { SetButtonVisible(false); }));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem("退出", null, delegate { ExitApp(); }));
            _menu.Opening += delegate { UpdateUi(); };
        }

        void BuildTray()
        {
            _notify = new NotifyIcon();
            _notify.Icon = this.Icon != null ? this.Icon : SystemIcons.Application;
            _notify.Text = "高能模式开关";
            _notify.Visible = true;
            _notify.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ToggleAsync();
            };

            _trayToggleItem = new ToolStripMenuItem("开启高能模式", null, delegate { ToggleAsync(); });
            _trayMenu.Items.Add(_trayToggleItem);
            _trayMenu.Items.Add(new ToolStripMenuItem("刷新状态", null, delegate { PollAsync(); }));
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayDockModeItem = new ToolStripMenuItem("改为悬浮模式", null, delegate { ToggleDockMode(); });
            _trayMenu.Items.Add(_trayDockModeItem);
            _showItem = new ToolStripMenuItem("隐藏按钮", null, delegate { SetButtonVisible(!_userHidden ? false : true); });
            _trayMenu.Items.Add(_showItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(new ToolStripMenuItem("退出", null, delegate { ExitApp(); }));
            _trayMenu.Opening += delegate { UpdateUi(); };
            _notify.ContextMenuStrip = _trayMenu;
        }

        bool CanDockToTaskbar(IntPtr taskbar)
        {
            if (taskbar == IntPtr.Zero) return false;
            Native.RECT rect;
            if (!Native.GetWindowRect(taskbar, out rect)) return false;
            Screen screen = Screen.FromHandle(taskbar);
            Rectangle bounds = screen.Bounds;
            return rect.Top > bounds.Top + bounds.Height / 2;
        }

        void RefreshTaskbarRects()
        {
            if (_taskbarHwnd == IntPtr.Zero || !Native.IsWindow(_taskbarHwnd)) return;

            Native.RECT rect;
            if (!Native.GetWindowRect(_taskbarHwnd, out rect)) return;
            _taskbarRect = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);

            IntPtr tray = Native.FindWindowEx(_taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
            if (tray != IntPtr.Zero && Native.GetWindowRect(tray, out rect))
            {
                _trayRect = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            }
            else
            {
                int fallbackWidth = (int)Math.Round(320 * _scale);
                _trayRect = new Rectangle(_taskbarRect.Right - fallbackWidth, _taskbarRect.Top, fallbackWidth, _taskbarRect.Height);
            }

            Native.RECT client;
            if (Native.GetClientRect(_taskbarHwnd, out client))
            {
                _taskbarClientSize = new Size(client.Right - client.Left, client.Bottom - client.Top);
            }

            Native.POINT anchor;
            anchor.X = _trayRect.Left;
            anchor.Y = _trayRect.Top;
            Native.ScreenToClient(_taskbarHwnd, ref anchor);
            _trayClientX = anchor.X;
        }

        int DockSize
        {
            get { return (int)Math.Round(40 * _scale); }
        }

        int FloatSize
        {
            get { return (int)Math.Round(74 * _scale); }
        }

        void AttachToTaskbar(IntPtr taskbar)
        {
            if (_rawHandle == IntPtr.Zero || !Native.IsWindow(_rawHandle) || taskbar == IntPtr.Zero) return;

            _taskbarHwnd = taskbar;

            int style = Native.GetStyle(_rawHandle, Native.GWL_STYLE);
            style = (style & ~Native.WS_POPUP) | Native.WS_CHILD | Native.WS_CLIPSIBLINGS;
            Native.SetStyle(_rawHandle, Native.GWL_STYLE, style);

            int exStyle = Native.GetStyle(_rawHandle, Native.GWL_EXSTYLE);
            exStyle = (exStyle & ~Native.WS_EX_TOPMOST) | Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE;
            Native.SetStyle(_rawHandle, Native.GWL_EXSTYLE, exStyle);

            Native.SetParent(_rawHandle, taskbar);
            _attached = true;

            Native.SetWindowPos(_rawHandle, IntPtr.Zero, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER |
                Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
            Log.Write("ATTACH taskbar=" + taskbar.ToString("X"));
        }

        void DetachFromTaskbar()
        {
            if (!_attached || _rawHandle == IntPtr.Zero || !Native.IsWindow(_rawHandle)) return;

            int style = Native.GetStyle(_rawHandle, Native.GWL_STYLE);
            style = (style & ~(Native.WS_CHILD | Native.WS_CLIPSIBLINGS)) | Native.WS_POPUP;
            Native.SetStyle(_rawHandle, Native.GWL_STYLE, style);
            Native.SetParent(_rawHandle, IntPtr.Zero);
            _attached = false;
            Log.Write("DETACH");
        }

        void MoveDocked(int x, bool show)
        {
            if (!_attached || _rawHandle == IntPtr.Zero || !Native.IsWindow(_rawHandle)) return;

            int gap = Math.Max(1, (int)Math.Round(2 * _scale));
            int width = _taskbarClientSize.Width > 0 ? _taskbarClientSize.Width : _taskbarRect.Width;
            int height = _taskbarClientSize.Height > 0 ? _taskbarClientSize.Height : _taskbarRect.Height;

            int leftLimit = gap;
            int rightLimit = _trayClientX - _size - gap;

            bool widgetKnown;
            lock (_shellWidgetSync) { widgetKnown = _shellWidgetKnown; }
            if (!widgetKnown)
            {
                // Until the weather watcher reports the taskbar widgets, keep clear of
                // the area they normally occupy (avoids a flash over the weather button
                // while the first UI Automation lookup is still running).
                rightLimit -= (int)Math.Round(200 * _scale);
            }

            if (rightLimit < leftLimit) rightLimit = width - _size - gap;
            if (x < leftLimit) x = leftLimit;
            if (x > rightLimit) x = rightLimit;
            if (x < 0) x = 0;

            // Other apps (Wireless-Device-Battery-Monitor, network graphs, ...) parent small
            // windows to the taskbar too. While the mouse is held the button follows the cursor,
            // but once it settles it steps aside into a free slot instead of covering them.
            if (!_dragging)
            {
                int avoidGap = Math.Max(1, (int)Math.Round(1 * _scale));
                x = AvoidObstacles(x, leftLimit, rightLimit, avoidGap);
            }

            _dockClientX = x;
            int y = (height - _size) / 2;
            uint flags = Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;
            if (show) flags |= Native.SWP_SHOWWINDOW;
            Native.SetWindowPos(_rawHandle, Native.HWND_TOP, x, y, _size, _size, flags);
        }

        // Small visible windows sitting on the taskbar, owned by neither Explorer nor us.
        // Coordinates are the taskbar's client coordinates, same space as _dockClientX.
        List<Rectangle> GetOtherWidgetRects()
        {
            List<Rectangle> result = new List<Rectangle>();
            if (_taskbarHwnd == IntPtr.Zero || !Native.IsWindow(_taskbarHwnd)) return result;

            int span = _taskbarClientSize.Width > 0 ? _taskbarClientSize.Width : _taskbarRect.Width;
            int barHeight = _taskbarClientSize.Height > 0 ? _taskbarClientSize.Height : _taskbarRect.Height;
            if (span <= 0 || barHeight <= 0) return result;

            uint explorerPid;
            Native.GetWindowThreadProcessId(_taskbarHwnd, out explorerPid);
            uint selfPid = (uint)Process.GetCurrentProcess().Id;

            IntPtr child = Native.GetWindow(_taskbarHwnd, Native.GW_CHILD);
            while (child != IntPtr.Zero)
            {
                IntPtr next = Native.GetWindow(child, Native.GW_HWNDNEXT);
                AddObstacle(result, child, false, explorerPid, selfPid, span, barHeight);
                child = next;
            }

            // A few gadgets are top-level topmost windows floating over the taskbar.
            IntPtr top = Native.GetTopWindow(IntPtr.Zero);
            while (top != IntPtr.Zero)
            {
                IntPtr next = Native.GetWindow(top, Native.GW_HWNDNEXT);
                AddObstacle(result, top, true, explorerPid, selfPid, span, barHeight);
                top = next;
            }

            // Explorer's own XAML widgets (the China-edition weather button) have no HWND.
            Rectangle shellWidget;
            lock (_shellWidgetSync) { shellWidget = _shellWidgetRect; }
            if (!shellWidget.IsEmpty && shellWidget.Width > 0 && shellWidget.Width <= span / 3)
            {
                Native.POINT p;
                p.X = shellWidget.Left;
                p.Y = shellWidget.Top;
                Native.ScreenToClient(_taskbarHwnd, ref p);
                Rectangle rect = new Rectangle(p.X, p.Y, shellWidget.Width, shellWidget.Height);
                if (rect.Bottom > 0 && rect.Top < barHeight) result.Add(rect);
            }

            return result;
        }

        void ShellWidgetWatcher()
        {
            IntPtr lastTaskbar = IntPtr.Zero;
            int lastTrayLeft = int.MinValue;
            DateTime lastQuery = DateTime.MinValue;

            while (!_reallyExit)
            {
                IntPtr taskbar = Taskbar.FindExplorerTaskbar();
                bool query = false;

                if (taskbar != lastTaskbar)
                {
                    lastTaskbar = taskbar;
                    lastTrayLeft = int.MinValue;
                    lock (_shellWidgetSync)
                    {
                        _shellWidgetRect = Rectangle.Empty;
                        _shellWidgetKnown = false;
                    }
                    query = taskbar != IntPtr.Zero;
                }

                if (taskbar != IntPtr.Zero)
                {
                    int trayLeft = GetTrayLeft(taskbar);
                    if (trayLeft < 0 || trayLeft != lastTrayLeft ||
                        DateTime.Now - lastQuery >= TimeSpan.FromSeconds(15))
                    {
                        lastTrayLeft = trayLeft;
                        query = true;
                    }
                }

                if (query)
                {
                    Rectangle found = Rectangle.Empty;
                    try
                    {
                        found = QueryShellWidgetRect(taskbar);
                    }
                    catch { }
                    lastQuery = DateTime.Now;
                    lock (_shellWidgetSync)
                    {
                        _shellWidgetRect = found;
                        _shellWidgetKnown = true;
                    }
                }

                for (int i = 0; i < 5 && !_reallyExit; i++) Thread.Sleep(100);
            }
        }

        static int GetTrayLeft(IntPtr taskbar)
        {
            IntPtr tray = Native.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (tray == IntPtr.Zero) return -1;
            Native.RECT r;
            if (!Native.GetWindowRect(tray, out r)) return -1;
            return r.Left;
        }

        // Runs on the watcher thread: find the taskbar's weather button (the China
        // edition exposes it as "WidgetsButton") and return its screen rectangle.
        static Rectangle QueryShellWidgetRect(IntPtr taskbar)
        {
            AutomationElement bar = AutomationElement.FromHandle(taskbar);
            if (bar == null) return Rectangle.Empty;

            AutomationElement widget = bar.FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, "WidgetsButton"));
            if (widget == null) return Rectangle.Empty;

            System.Windows.Rect wr = widget.Current.BoundingRectangle;
            if (wr.IsEmpty || wr.Width < 1 || wr.Height < 1) return Rectangle.Empty;
            return Rectangle.FromLTRB(
                (int)Math.Round(wr.Left), (int)Math.Round(wr.Top),
                (int)Math.Round(wr.Right), (int)Math.Round(wr.Bottom));
        }

        void AddObstacle(List<Rectangle> result, IntPtr hwnd, bool topLevel,
            uint explorerPid, uint selfPid, int span, int barHeight)
        {
            if (hwnd == IntPtr.Zero || hwnd == _rawHandle || !Native.IsWindowVisible(hwnd)) return;

            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == explorerPid || pid == selfPid) return;

            Native.RECT r;
            if (!Native.GetWindowRect(hwnd, out r)) return;
            int w = r.Right - r.Left;
            int h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0 || w > span / 3) return; // not a small taskbar widget

            if (topLevel)
            {
                // Only gadgets that float over the taskbar itself; ordinary windows that
                // merely touch the bottom of the screen are ignored.
                if ((Native.GetStyle(hwnd, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) == 0) return;
                if (r.Left < _taskbarRect.Left || r.Right > _taskbarRect.Right ||
                    r.Top < _taskbarRect.Top || r.Bottom > _taskbarRect.Bottom) return;
            }

            Native.POINT p;
            p.X = r.Left;
            p.Y = r.Top;
            Native.ScreenToClient(_taskbarHwnd, ref p);
            Rectangle rect = new Rectangle(p.X, p.Y, w, h);
            if (rect.Bottom <= 0 || rect.Top >= barHeight) return;
            result.Add(rect);
        }

        int AvoidObstacles(int x, int leftLimit, int rightLimit, int gap)
        {
            List<Rectangle> obstacles = GetOtherWidgetRects();
            if (obstacles.Count == 0 || rightLimit < leftLimit) return x;

            // Merge the blocked x-intervals (each widget plus a small gap) so a desired
            // position that falls between two tightly packed widgets cannot bounce back
            // and forth between them.
            List<Point> blocked = new List<Point>();
            for (int i = 0; i < obstacles.Count; i++)
            {
                Rectangle o = obstacles[i];
                blocked.Add(new Point(o.Left - gap, o.Right + gap));
            }
            blocked.Sort(delegate(Point a, Point b) { return a.X.CompareTo(b.X); });

            List<Point> merged = new List<Point>();
            for (int i = 0; i < blocked.Count; i++)
            {
                Point b = blocked[i];
                if (merged.Count == 0)
                {
                    merged.Add(b);
                }
                else
                {
                    Point last = merged[merged.Count - 1];
                    if (b.X <= last.Y)
                    {
                        if (b.Y > last.Y) merged[merged.Count - 1] = new Point(last.X, b.Y);
                    }
                    else
                    {
                        merged.Add(b);
                    }
                }
            }

            // Pick the free slot whose clamped position is closest to where the user wanted it.
            int best = x;
            int bestDist = int.MaxValue;
            int cursor = leftLimit;
            for (int i = 0; i < merged.Count; i++)
            {
                ConsiderFreeSlot(cursor, merged[i].X, x, ref best, ref bestDist);
                if (merged[i].Y > cursor) cursor = merged[i].Y;
            }
            ConsiderFreeSlot(cursor, rightLimit + _size, x, ref best, ref bestDist);

            if (bestDist == int.MaxValue) best = x; // no room anywhere: leave it where asked
            if (best < leftLimit) best = leftLimit;
            if (best > rightLimit) best = rightLimit;

            if (best != x)
            {
                Rectangle widget;
                lock (_shellWidgetSync) { widget = _shellWidgetRect; }
                StringBuilder detail = new StringBuilder();
                detail.Append("AVOID x=").Append(x).Append(" -> ").Append(best)
                    .Append(" size=").Append(_size).Append(" limits=").Append(leftLimit).Append("..").Append(rightLimit)
                    .Append(" widget=").Append(widget);
                for (int i = 0; i < obstacles.Count; i++)
                {
                    detail.Append(" [").Append(obstacles[i].Left).Append(",").Append(obstacles[i].Right).Append("]");
                }
                Log.Write(detail.ToString());
            }

            return best;
        }

        void ConsiderFreeSlot(int start, int end, int desired, ref int best, ref int bestDist)
        {
            if (end - start < _size) return; // slot cannot fit the button
            int min = start;
            int max = end - _size;
            int candidate = desired < min ? min : (desired > max ? max : desired);
            int dist = Math.Abs(candidate - desired);
            if (dist < bestDist)
            {
                best = candidate;
                bestDist = dist;
            }
        }

        void EnterDockedMode(bool restore)
        {
            IntPtr taskbar = Taskbar.FindExplorerTaskbar();
            if (taskbar == IntPtr.Zero || !CanDockToTaskbar(taskbar))
            {
                _docked = false;
                EnterFloatingMode(restore);
                return;
            }

            _docked = true;
            _size = DockSize;
            AttachToTaskbar(taskbar);
            RefreshTaskbarRects();

            int x;
            if (restore && _savedDockX >= 0) x = _savedDockX;
            else if (!restore && _dockClientX >= 0) x = _dockClientX;
            else x = _trayClientX - _size - (int)Math.Round(12 * _scale);

            _dockClientX = x;
            MoveDocked(x, !_userHidden);
            if (_userHidden) Native.ShowWindow(_rawHandle, Native.SW_HIDE);
            Redraw();
            UpdateUi();
        }

        void EnterFloatingMode(bool restore)
        {
            _docked = false;
            DetachFromTaskbar();
            _size = FloatSize;

            Rectangle area = SystemInformation.VirtualScreen;
            Point pos;
            if (restore && _hasSavedFloat) pos = _savedFloat;
            else if (!restore && _floatX != 0) pos = new Point(_floatX, _floatY);
            else pos = new Point(area.Right - _size - (int)Math.Round(24 * _scale), area.Top + area.Height / 3);
            if (pos.X < area.Left || pos.X > area.Right - _size || pos.Y < area.Top || pos.Y > area.Bottom - _size)
            {
                pos = new Point(area.Right - _size - (int)Math.Round(24 * _scale), area.Top + area.Height / 3);
            }

            _floatX = pos.X;
            _floatY = pos.Y;
            Native.SetWindowPos(_rawHandle, Native.HWND_TOPMOST, _floatX, _floatY, _size, _size,
                Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            if (_userHidden) Native.ShowWindow(_rawHandle, Native.SW_HIDE);
            Redraw();
            UpdateUi();
        }

        void ToggleDockMode()
        {
            if (_docked) EnterFloatingMode(false);
            else EnterDockedMode(false);
            SaveMode();
        }

        void ShowButton()
        {
            if (_rawHandle == IntPtr.Zero || !Native.IsWindow(_rawHandle)) return;

            if (_docked)
            {
                if (!_attached)
                {
                    IntPtr taskbar = Taskbar.FindExplorerTaskbar();
                    if (taskbar == IntPtr.Zero) return;
                    _taskbarHwnd = taskbar;
                    _size = DockSize;
                    AttachToTaskbar(taskbar);
                }
                RefreshTaskbarRects();
                MoveDocked(_dockClientX, true);
            }
            else
            {
                Native.SetWindowPos(_rawHandle, Native.HWND_TOPMOST, _floatX, _floatY, _size, _size,
                    Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                Redraw();
            }
        }

        void HideButton()
        {
            if (_rawHandle != IntPtr.Zero && Native.IsWindow(_rawHandle))
                Native.ShowWindow(_rawHandle, Native.SW_HIDE);
        }

        void SetButtonVisible(bool visible)
        {
            _userHidden = !visible;
            if (visible) ShowButton();
            else HideButton();
            UpdateUi();
        }

        public bool NeedsRebuild(IntPtr taskbar)
        {
            if (_rawHandle == IntPtr.Zero) return false;
            if (!Native.IsWindow(_rawHandle)) return true;
            if (_docked && (!_attached || _taskbarHwnd != taskbar)) return true;
            return false;
        }

        public void PrepareDispose()
        {
            _reallyExit = true;
            try { _pollTimer.Stop(); } catch { }
            try { _dockTimer.Stop(); } catch { }
            if (_notify != null)
            {
                try { _notify.Visible = false; } catch { }
                try { _notify.Dispose(); } catch { }
                _notify = null;
            }
            HideButton();
        }

        void OnDockTimer()
        {
            if (_reallyExit) return;
            if (_dragging || _busy || _menu.Visible || _trayMenu.Visible) return;

            IntPtr taskbar = Taskbar.FindExplorerTaskbar();

            if (_docked)
            {
                if (taskbar == IntPtr.Zero) return;
                if (!_attached || taskbar != _taskbarHwnd) return; // context rebuilds shortly
                RefreshTaskbarRects();
                if (!CanDockToTaskbar(taskbar))
                {
                    EnterFloatingMode(false);
                    SaveMode();
                    return;
                }
                if (_userHidden) return;
                MoveDocked(_dockClientX, true);
            }
            else
            {
                if (taskbar != IntPtr.Zero && taskbar != _taskbarHwnd)
                {
                    _taskbarHwnd = taskbar;
                }
                RefreshTaskbarRects();
                if (IsBlockingForeground(true))
                {
                    HideButton();
                }
                else if (!_userHidden && !Native.IsWindowVisible(_rawHandle))
                {
                    ShowButton();
                }
            }
        }

        bool IsBlockingForeground(bool onlyFullscreen)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == _rawHandle) return false;

            uint pid;
            Native.GetWindowThreadProcessId(fg, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id) return false;

            StringBuilder sb = new StringBuilder(256);
            Native.GetClassName(fg, sb, 256);
            string cls = sb.ToString();

            if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "Progman" || cls == "WorkerW") return false;

            if (!onlyFullscreen)
            {
                if (cls == "NotifyIconOverflowWindow" || cls == "TopLevelWindowForOverflowXamlIsland" ||
                    cls == "Windows.UI.Core.CoreWindow" || cls == "XamlExplorerHostIslandWindow" ||
                    cls == "ControlCenterWindow" || cls == "MultitaskingViewFrame")
                {
                    return true;
                }
            }

            Native.RECT rect;
            if (!Native.GetWindowRect(fg, out rect)) return false;
            Rectangle bounds = Screen.FromHandle(fg).Bounds;
            if (rect.Right - rect.Left < bounds.Width / 2 || rect.Bottom - rect.Top < bounds.Height / 2) return false;
            return rect.Left <= bounds.Left + 2 && rect.Top <= bounds.Top + 2
                && rect.Right >= bounds.Right - 2 && rect.Bottom >= bounds.Bottom - 2;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _rawHandle = Handle;

            if (_docked)
            {
                IntPtr taskbar = Taskbar.FindExplorerTaskbar();
                if (taskbar != IntPtr.Zero && CanDockToTaskbar(taskbar)) EnterDockedMode(true);
                else { _docked = false; EnterFloatingMode(true); }
            }
            else
            {
                EnterFloatingMode(true);
            }

            UpdateUi();
            PollAsync();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyExit)
            {
                e.Cancel = true;
                SetButtonVisible(false);
                return;
            }
            SaveMode();
            base.OnFormClosing(e);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Cursor = Cursors.Hand;
            Redraw();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            if (!_dragging) Cursor = Cursors.Default;
            Redraw();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            // If another window takes the mouse capture mid-drag, keep the button where it is
            // instead of letting later mouse moves drag it without a held button.
            if (_dragging && !Capture)
            {
                _dragging = false;
                _dragMoved = false;
                Cursor = Cursors.Hand;
            }
            if (_pressed)
            {
                _pressed = false;
                Redraw();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                _dragging = true;
                _dragMoved = false;
                _dragStartCursor = Cursor.Position;
                _dragStartDockX = _dockClientX;
                _dragStartFloat = new Point(_floatX, _floatY);
                Capture = true;
                Redraw();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;

            Point now = Cursor.Position;
            int dx = now.X - _dragStartCursor.X;
            int dy = now.Y - _dragStartCursor.Y;
            if (!_dragMoved && Math.Abs(dx) + Math.Abs(dy) > 4)
            {
                _dragMoved = true;
                Cursor = _docked ? Cursors.SizeWE : Cursors.SizeAll;
            }
            if (!_dragMoved) return;

            if (_docked)
            {
                int centerY = _taskbarRect.Top + _taskbarRect.Height / 2;
                int threshold = Math.Max((int)Math.Round(30 * _scale), _taskbarRect.Height);
                if (Math.Abs(now.Y - centerY) > threshold)
                {
                    DetachFromTaskbar();
                    _docked = false;
                    _size = FloatSize;
                    _floatX = now.X - _size / 2;
                    _floatY = now.Y - _size / 2;
                    Cursor = Cursors.SizeAll;
                    Native.SetWindowPos(_rawHandle, Native.HWND_TOPMOST, _floatX, _floatY, _size, _size,
                        Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                    _dragStartCursor = now;
                    _dragStartFloat = new Point(_floatX, _floatY);
                    Redraw();
                    return;
                }
                MoveDocked(_dragStartDockX + dx, true);
            }
            else
            {
                _floatX = _dragStartFloat.X + dx;
                _floatY = _dragStartFloat.Y + dy;
                Native.SetWindowPos(_rawHandle, Native.HWND_TOPMOST, _floatX, _floatY, _size, _size,
                    Native.SWP_NOACTIVATE);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (e.Button == MouseButtons.Left && _pressed)
            {
                _pressed = false;
                Redraw();
            }

            if (e.Button == MouseButtons.Right)
            {
                UpdateUi();
                _menu.Show(Cursor.Position);
                return;
            }

            if (e.Button != MouseButtons.Left || !_dragging) return;
            _dragging = false;
            Capture = false;
            Cursor = Cursors.Hand;

            if (!_dragMoved)
            {
                ToggleAsync();
                return;
            }

            if (!_docked)
            {
                Rectangle hit = _taskbarRect;
                hit.Inflate(0, (int)Math.Round(8 * _scale));
                Point center = new Point(_floatX + _size / 2, _floatY + _size / 2);
                IntPtr taskbar = Taskbar.FindExplorerTaskbar();
                if (taskbar != IntPtr.Zero && hit.Contains(center) && CanDockToTaskbar(taskbar))
                {
                    _docked = true;
                    _size = DockSize;
                    AttachToTaskbar(taskbar);
                    RefreshTaskbarRects();
                    Native.POINT point;
                    point.X = center.X;
                    point.Y = center.Y;
                    Native.ScreenToClient(taskbar, ref point);
                    MoveDocked(point.X - _size / 2, true);
                    SaveMode();
                    Redraw();
                    return;
                }
            }
            else
            {
                // Settle into a free slot instead of resting on another taskbar widget.
                MoveDocked(_dockClientX, true);
            }
            SaveMode();
            Redraw();
        }

        void PollAsync()
        {
            if (_polling || _busy) return;
            _polling = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                int state = -2;
                string error = null;
                try
                {
                    state = Turbo.GetState();
                }
                catch (Exception ex)
                {
                    error = ex.GetType().Name;
                    Log.Write("POLL error " + ex.Message);
                }
                try
                {
                    BeginInvoke(new Action(delegate { OnPollDone(state, error); }));
                }
                catch { _polling = false; }
            });
        }

        void OnPollDone(int state, string error)
        {
            _polling = false;
            if (error != null)
            {
                if (_state >= 0) _state = -1;
                UpdateUi();
                return;
            }
            if (state >= 0)
            {
                _state = state == 1 ? 1 : 0;
                UpdateUi();
            }
        }

        void ToggleAsync()
        {
            if (_busy) return;
            _busy = true;
            _errorText = null;
            UpdateUi();
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                int after = -1;
                string error = null;
                try
                {
                    int before = Turbo.GetState();
                    bool target = before != 1;
                    ok = Turbo.SetState(target);
                    after = Turbo.GetState();
                    if (!ok) error = "REJECTED";
                    Log.Write("UI toggle before=" + before + " target=" + (target ? 1 : 0) + " ok=" + ok + " after=" + after);
                }
                catch (UnauthorizedAccessException ex)
                {
                    error = "DENIED";
                    Log.Write("UI toggle denied " + ex.Message);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    Log.Write("UI toggle error " + ex);
                }
                try
                {
                    BeginInvoke(new Action(delegate { OnToggleDone(ok, after, error); }));
                }
                catch { _busy = false; }
            });
        }

        void OnToggleDone(bool ok, int after, string error)
        {
            _busy = false;
            if (after >= 0) _state = after;
            if (ok)
            {
                UpdateUi();
                return;
            }

            _errorUntil = DateTime.Now.AddSeconds(4);
            if (error == "REJECTED")
            {
                _errorText = "切换失败：请接通电源（电量需≥21%）";
            }
            else if (error == "DENIED")
            {
                _errorText = "权限不足：需要管理员权限";
            }
            else
            {
                _errorText = "切换失败：硬件接口无响应";
            }
            Balloon(_errorText);
            UpdateUi();

            WinTimer flash = new WinTimer();
            flash.Interval = 4200;
            flash.Tick += delegate
            {
                flash.Stop();
                flash.Dispose();
                Redraw();
            };
            flash.Start();
        }

        void Balloon(string text)
        {
            try
            {
                if (_notify != null)
                {
                    _notify.BalloonTipTitle = "高能模式";
                    _notify.BalloonTipText = text;
                    _notify.ShowBalloonTip(3000);
                }
            }
            catch { }
        }

        void UpdateUi()
        {
            string stateText;
            if (_busy) stateText = "高能模式：正在切换…";
            else if (_state == 1) stateText = "高能模式：已开启";
            else if (_state == 0) stateText = "高能模式：已关闭";
            else stateText = "高能模式：状态未知";

            string tip = stateText + "\n左键切换 / 拖动移动 / 右键菜单";
            if (DateTime.Now < _errorUntil && _errorText != null) tip = _errorText + "\n" + tip;
            _tip.SetToolTip(this, tip);

            string actionText = _state == 1 ? "关闭高能模式" : "开启高能模式";
            if (_toggleItem != null) _toggleItem.Text = actionText;
            if (_trayToggleItem != null) _trayToggleItem.Text = actionText;
            if (_dockModeItem != null) _dockModeItem.Text = _docked ? "改为悬浮模式" : "停靠到任务栏";
            if (_trayDockModeItem != null) _trayDockModeItem.Text = _docked ? "改为悬浮模式" : "停靠到任务栏";
            if (_showItem != null) _showItem.Text = _userHidden ? "显示按钮" : "隐藏按钮";
            if (_notify != null) _notify.Text = stateText.Replace("高能模式：", "");

            Redraw();
        }

        // Draws the button into a premultiplied ARGB bitmap and hands it to UpdateLayeredWindow,
        // so the taskbar shows a smoothly anti-aliased circle with a true transparent surround.
        void Redraw()
        {
            if (_rawHandle == IntPtr.Zero || !Native.IsWindow(_rawHandle)) return;
            int size = _size;
            if (size <= 0) return;

            try
            {
                _lightTaskbar = ReadLightTheme();
                using (Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppPArgb))
                {
                    using (Graphics g = Graphics.FromImage(bitmap))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                        DrawContent(g, size);
                    }
                    Present(bitmap, size);
                }
            }
            catch (Exception ex)
            {
                Log.Write("PAINT error " + ex.Message);
            }
        }

        void Present(Bitmap bitmap, int size)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            IntPtr mem = Native.CreateCompatibleDC(screen);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr old = IntPtr.Zero;
            try
            {
                Native.BITMAPINFO info = new Native.BITMAPINFO();
                info.bmiHeader.biSize = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
                info.bmiHeader.biWidth = size;
                info.bmiHeader.biHeight = -size; // top-down
                info.bmiHeader.biPlanes = 1;
                info.bmiHeader.biBitCount = 32;
                info.bmiHeader.biCompression = 0; // BI_RGB

                IntPtr bits;
                hBitmap = Native.CreateDIBSection(mem, ref info, 0, out bits, IntPtr.Zero, 0);
                if (hBitmap == IntPtr.Zero) return;

                BitmapData data = bitmap.LockBits(new Rectangle(0, 0, size, size),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    int rowBytes = size * 4;
                    for (int y = 0; y < size; y++)
                    {
                        Native.CopyMemory(new IntPtr((long)bits + y * rowBytes),
                            new IntPtr((long)data.Scan0 + y * data.Stride),
                            (UIntPtr)(uint)rowBytes);
                    }
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }

                old = Native.SelectObject(mem, hBitmap);
                Native.SIZE blendSize = new Native.SIZE();
                blendSize.CX = size;
                blendSize.CY = size;
                Native.POINT source = new Native.POINT();
                source.X = 0;
                source.Y = 0;
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = Native.AC_SRC_OVER;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = Native.AC_SRC_ALPHA;

                Native.UpdateLayeredWindow(_rawHandle, screen, IntPtr.Zero, ref blendSize, mem, ref source, 0, ref blend, Native.ULW_ALPHA);
            }
            finally
            {
                if (old != IntPtr.Zero) Native.SelectObject(mem, old);
                if (hBitmap != IntPtr.Zero) Native.DeleteObject(hBitmap);
                if (mem != IntPtr.Zero) Native.DeleteDC(mem);
                if (screen != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        // Docked: a monochrome glyph on the taskbar with the rounded hover/press highlight
        // drawn behind it (like a Windows 11 tray icon). Floating: a small dark disc that
        // stays readable on any wallpaper.
        void DrawContent(Graphics g, float size)
        {
            bool error = DateTime.Now < _errorUntil;

            if (!_docked)
            {
                DrawFloatingContent(g, size, error);
                return;
            }

            bool light = _lightTaskbar;
            Color fg;
            if (error) fg = light ? Color.FromArgb(196, 43, 28) : Color.FromArgb(255, 118, 110);
            else if (_state == 0) fg = light ? Color.FromArgb(72, 72, 72) : Color.FromArgb(215, 215, 215);
            else fg = light ? Color.FromArgb(26, 26, 26) : Color.FromArgb(245, 245, 245);
            if (_busy) fg = Color.FromArgb(140, fg);

            // Nearly transparent film: the whole slot takes mouse input, like a tray icon
            // (alpha 0 pixels would be click-through).
            using (SolidBrush film = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
                g.FillRectangle(film, 0, 0, size, size);

            if (_hover || _pressed)
            {
                float inset = 4 * _scale;
                Color tint = light ? Color.Black : Color.White;
                int alpha = _pressed ? (light ? 34 : 46) : (light ? 18 : 26);
                using (GraphicsPath pill = RoundedRect(inset, inset, size - inset * 2, size - inset * 2, 5 * _scale))
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, tint)))
                {
                    g.FillPath(brush, pill);
                }
            }

            bool filled = _state == 1 && !error;
            DrawBolt(g, size / 2f, size / 2f, size * 0.42f, size * 0.55f, fg, filled, 1.6f * _scale);
        }

        void DrawFloatingContent(Graphics g, float size, bool error)
        {
            float inset = Math.Max(1f, 1.5f * _scale);
            RectangleF disc = new RectangleF(inset, inset, size - inset * 2, size - inset * 2);
            Color fill;
            if (_pressed) fill = Color.FromArgb(245, 74, 74, 74);
            else if (_hover) fill = Color.FromArgb(242, 54, 54, 54);
            else fill = Color.FromArgb(232, 32, 32, 32);

            using (SolidBrush brush = new SolidBrush(fill)) g.FillEllipse(brush, disc);
            using (Pen pen = new Pen(Color.FromArgb(40, 255, 255, 255), 1f * _scale))
                g.DrawEllipse(pen, disc);

            Color fg = error ? Color.FromArgb(255, 128, 118) : Color.FromArgb(245, 245, 245);
            if (_busy) fg = Color.FromArgb(140, fg);

            DrawBolt(g, size / 2f, size * 0.39f, size * 0.34f, size * 0.42f, fg, _state == 1 && !error, 1.8f * _scale);

            string text;
            if (_busy) text = "…";
            else if (_state == 1) text = "高能";
            else if (_state == 0) text = "均衡";
            else text = "?";

            using (Font font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point))
            {
                SizeF measured = g.MeasureString(text, font);
                float areaTop = size * 0.60f;
                float areaHeight = size * 0.30f;
                using (SolidBrush brush = new SolidBrush(fg))
                {
                    g.DrawString(text, font, brush, (size - measured.Width) / 2f,
                        areaTop + (areaHeight - measured.Height) / 2f);
                }
            }
        }

        void DrawBolt(Graphics g, float cx, float cy, float w, float h, Color color, bool filled, float stroke)
        {
            float x = cx - w / 2f;
            float y = cy - h / 2f;
            PointF[] bolt = new PointF[]
            {
                new PointF(x + w * 0.62f, y),
                new PointF(x + w * 0.02f, y + h * 0.60f),
                new PointF(x + w * 0.40f, y + h * 0.60f),
                new PointF(x + w * 0.28f, y + h),
                new PointF(x + w * 0.98f, y + h * 0.38f),
                new PointF(x + w * 0.56f, y + h * 0.38f)
            };

            if (filled)
            {
                using (SolidBrush brush = new SolidBrush(color)) g.FillPolygon(brush, bolt);
            }
            else
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddPolygon(bolt);
                    path.CloseFigure();
                    using (Pen pen = new Pen(color, stroke))
                    {
                        pen.LineJoin = LineJoin.Round;
                        g.DrawPath(pen, path);
                    }
                }
            }
        }

        static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath path = new GraphicsPath();
            float d = r * 2;
            if (d <= 0.1f)
            {
                path.AddRectangle(new RectangleF(x, y, w, h));
                return path;
            }
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        static bool ReadLightTheme()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    "Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"))
                {
                    if (key != null)
                    {
                        object value = key.GetValue("SystemUsesLightTheme");
                        if (value is int) return (int)value != 0;
                    }
                }
            }
            catch { }
            return false;
        }

        void ExitApp()
        {
            _reallyExit = true;
            try { _pollTimer.Stop(); } catch { }
            try { _dockTimer.Stop(); } catch { }
            if (_notify != null)
            {
                try { _notify.Visible = false; } catch { }
                try { _notify.Dispose(); } catch { }
                _notify = null;
            }
            SaveMode();
            try
            {
                if (IsHandleCreated) Close();
                else Application.ExitThread();
            }
            catch
            {
                Application.ExitThread();
            }
        }
    }
}
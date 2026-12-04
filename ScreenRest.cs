// ScreenRest - fake screen-off utility.
// Shows a borderless black window on every display and keeps the system
// awake (no automatic display-off, sleep or lock) while covered.
// Toggle with a global hotkey; exit from the tray menu.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// Version metadata. Unsigned binaries without it look anonymous to Windows
// (blank publisher in Task Manager) and are slightly more likely to trip
// heuristic antivirus detection, so keep it in step with the release tag.
[assembly: AssemblyTitle("ScreenRest")]
[assembly: AssemblyDescription("Fake screen-off for Windows: blackout all displays while the system stays awake")]
[assembly: AssemblyProduct("ScreenRest")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

namespace ScreenRest
{
    internal static class Native
    {
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint SetThreadExecutionState(uint esFlags);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int x, int y, int cx, int cy, uint uFlags);

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOACTIVATE = 0x0010;

        public const uint ES_CONTINUOUS = 0x80000000;
        public const uint ES_SYSTEM_REQUIRED = 0x00000001;
        public const uint ES_DISPLAY_REQUIRED = 0x00000002;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        public const int WM_HOTKEY = 0x0312;
        public const int WM_SYSCOMMAND = 0x0112;
        public const int SC_CLOSE = 0xF060;
        public const int WM_KEYDOWN = 0x0100;
        public const int WM_SYSKEYDOWN = 0x0104;
        [DllImport("user32.dll")]
        public static extern IntPtr SetCursor(IntPtr hCursor);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        // ---- power requests (process-wide, visible to powercfg /requests) ----
        // The parameter is a REASON_CONTEXT; only its simple-string variant is
        // used, so the struct holds Version, Flags and the string pointer.
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr PowerCreateRequest(ref REASON_CONTEXT context);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool PowerSetRequest(IntPtr request, uint type);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool PowerClearRequest(IntPtr request, uint type);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        public struct REASON_CONTEXT
        {
            public uint Version;
            public uint Flags;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string SimpleReasonString;
        }

        public const uint POWER_REQUEST_CONTEXT_VERSION = 0;
        public const uint POWER_REQUEST_CONTEXT_SIMPLE_STRING = 0x1;
        public const uint POWER_REQUEST_DISPLAY_REQUIRED = 0; // POWER_REQUEST_TYPE enum
        public const uint POWER_REQUEST_SYSTEM_REQUIRED = 1;

        public const int WM_SETCURSOR = 0x0020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        // ---- physical monitor / DDC-CI (dxva2) ----
        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, ref uint count);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor,
            uint arraySize, [Out] PHYSICAL_MONITOR[] monitors);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool DestroyPhysicalMonitors(uint arraySize,
            [In] PHYSICAL_MONITOR[] monitors);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr hMonitor, byte vcpCode,
            out uint type, out uint current, out uint maximum);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool SetVCPFeature(IntPtr hMonitor, byte vcpCode, uint value);

        // ---- DWM window attributes (Windows 11 corners / border) ----
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute,
            ref int value, int size);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct PHYSICAL_MONITOR
        {
            public IntPtr hPhysicalMonitor;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szPhysicalMonitorDescription;
        }

        public const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
        public const byte VCP_BRIGHTNESS = 0x10;

        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWCP_DONOTROUND = 1;
        public const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
    }

    // UI strings, following the Windows display language: Chinese when the
    // system is Chinese, English otherwise. Kept as a tiny switch instead of
    // resource files so the build stays a single csc.exe invocation.
    internal static class Strings
    {
        private static readonly bool zh =
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";

        public static string T(string en, string cn)
        {
            return zh ? cn : en;
        }

        // Hotkey
        public static string Off(object hotkey) { return T("Off", "关闭") + " (" + hotkey + ")"; }
        public static string Restore(object hotkey) { return T("Restore", "恢复") + " (" + hotkey + ")"; }
        public static string HotkeyMenu { get { return T("Hotkey", "热键"); } }
        public static string HotkeyTaken
        {
            get
            {
                return T(
                    "is already taken by another program. Pick a different hotkey from the tray menu.",
                    "已被其他程序占用。请在托盘菜单里换一个热键。");
            }
        }

        // Tray menu
        public static string DimBacklight { get { return T("Dim backlight while covered", "黑屏时降低背光"); } }
        public static string KillLeds { get { return T("Kill RGB LEDs (OpenRGB)", "关闭 RGB 灯光 (OpenRGB)"); } }
        public static string AnyKeyWakes { get { return T("Any key restores", "按任意键恢复"); } }
        public static string Exit { get { return T("Exit", "退出"); } }

        // Balloon tips
        public static string DimUnavailable
        {
            get
            {
                return T(
                    "Backlight dimming is not available on this display (DDC/CI may be disabled in the monitor menu).",
                    "此显示器不支持背光调节（显示器菜单里可能关闭了 DDC/CI）。");
            }
        }

        public static string DimNotSaved
        {
            get
            {
                return T(
                    "Could not save the original brightness; the backlight was left alone.",
                    "无法保存原始亮度，已保持背光不变。");
            }
        }

        public static string HotkeyInUseTitle { get { return "ScreenRest"; } }
    }

    // Message-only window that receives the global hotkey.
    internal sealed class HotKeyWindow : NativeWindow
    {
        public event EventHandler HotKeyPressed;

        public HotKeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                EventHandler handler = HotKeyPressed;
                if (handler != null) handler(this, EventArgs.Empty);
                return;
            }
            base.WndProc(ref m);
        }
    }

    // Borderless black window covering one display.
    internal sealed class CoverForm : Form
    {
        private readonly string deviceName;

        // Raised when a real (non-modifier) key is pressed and any-key restore
        // is enabled. Off by default so a stray keystroke cannot uncover.
        public event EventHandler AnyKeyPressed;
        public bool AnyKeyEnabled { get; set; }

        public CoverForm(Screen screen)
        {
            deviceName = screen.DeviceName;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = screen.Bounds;
            BackColor = Color.Black;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            Text = "ScreenRestCover";
        }

        public string DeviceName
        {
            get { return deviceName; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            // Windows 11 rounds borderless windows and paints a thin system
            // border; those cut-outs let the desktop show through at the
            // corners. Ask DWM for square corners and no border. Older Windows
            // versions simply reject these attributes.
            try
            {
                int corners = Native.DWMWCP_DONOTROUND;
                Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE,
                    ref corners, sizeof(int));
                int border = Native.DWMWA_COLOR_NONE;
                Native.DwmSetWindowAttribute(Handle, Native.DWMWA_BORDER_COLOR,
                    ref border, sizeof(int));
            }
            catch (Exception) { }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW; // keep out of Alt+Tab
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // Hide the mouse cursor while the pointer is over the cover.
            if (m.Msg == Native.WM_SETCURSOR)
            {
                Native.SetCursor(IntPtr.Zero);
                m.Result = (IntPtr)1;
                return;
            }
            // Block Alt+F4 / system close so the cover cannot be dismissed by accident.
            if (m.Msg == Native.WM_SYSCOMMAND && (m.WParam.ToInt64() & 0xFFF0) == Native.SC_CLOSE)
            {
                return;
            }
            // Optional: restore on a real key press. Modifier keys alone are
            // ignored, otherwise Ctrl+Alt+M would trip it on the way in.
            if (AnyKeyEnabled && (m.Msg == Native.WM_KEYDOWN || m.Msg == Native.WM_SYSKEYDOWN)
                && !IsModifier((int)m.WParam))
            {
                EventHandler handler = AnyKeyPressed;
                if (handler != null) handler(this, EventArgs.Empty);
            }
            base.WndProc(ref m);
        }

        private static bool IsModifier(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 // Shift, Ctrl, Alt
                || vk == 0x5B || vk == 0x5C            // LWin, RWin
                || vk == 0xA0 || vk == 0xA1            // LShift, RShift
                || vk == 0xA2 || vk == 0xA3            // LCtrl, RCtrl
                || vk == 0xA4 || vk == 0xA5;           // LAlt, RAlt
        }
    }

    // Drops the physical backlight to zero while the cover is up.
    // A black window is still lit by the LCD backlight; only the monitor's own
    // brightness setting can remove that glow. External displays are driven
    // through DDC/CI, the internal laptop panel through WMI. Original values
    // are written to a small state file before anything is changed, so a
    // crash or a forced kill can be repaired on the next launch.
    internal static class BrightnessController
    {
        private static readonly object gate = new object();
        private static bool dimmed;
        private static volatile bool wantDim;
        private static List<SavedValue> activeSaved;

        private sealed class SavedValue
        {
            public string DeviceName; // null for the WMI (laptop panel) entry
            public int Value;
        }

        // DDC/CI calls take tens of milliseconds per monitor, so run them in
        // the background; the cover must appear instantly.
        public static void DimAsync(Action<string> onProblem)
        {
            wantDim = true;
            ThreadPool.QueueUserWorkItem(delegate { Dim(onProblem); });
        }

        private static void Dim(Action<string> onProblem)
        {
            string problem = null;
            lock (gate)
            {
                if (!wantDim || dimmed) return;

                List<SavedValue> saved = new List<SavedValue>();
                List<Native.PHYSICAL_MONITOR[]> openHandles = new List<Native.PHYSICAL_MONITOR[]>();
                List<IntPtr> dimTargets = new List<IntPtr>();
                int screensHandled = 0;

                foreach (Screen screen in Screen.AllScreens)
                {
                    uint count;
                    Native.PHYSICAL_MONITOR[] monitors = OpenPhysicalMonitors(screen, out count);
                    if (monitors == null) continue;

                    bool savedThisScreen = false;
                    foreach (Native.PHYSICAL_MONITOR monitor in monitors)
                    {
                        uint type;
                        uint current;
                        uint maximum;
                        if (!Native.GetVCPFeatureAndVCPFeatureReply(monitor.hPhysicalMonitor,
                                Native.VCP_BRIGHTNESS, out type, out current, out maximum)
                            || maximum == 0)
                        {
                            continue;
                        }
                        saved.Add(new SavedValue
                        {
                            DeviceName = screen.DeviceName,
                            Value = (int)Math.Min(current, maximum)
                        });
                        dimTargets.Add(monitor.hPhysicalMonitor);
                        savedThisScreen = true;
                    }

                    if (savedThisScreen)
                    {
                        screensHandled++;
                        openHandles.Add(monitors);
                    }
                    else
                    {
                        Native.DestroyPhysicalMonitors(count, monitors);
                    }
                }

                // Some panel (usually the laptop's internal one) ignored DDC/CI;
                // WMI is the fallback for it. Read the old value first so it can
                // always be restored.
                bool savedWmi = false;
                if (screensHandled < Screen.AllScreens.Length)
                {
                    int wmiBrightness;
                    if (TryReadWmiBrightness(out wmiBrightness))
                    {
                        saved.Add(new SavedValue { DeviceName = null, Value = wmiBrightness });
                        savedWmi = true;
                    }
                }

                if (saved.Count == 0)
                {
                    problem = Strings.DimUnavailable;
                }
                else if (!SaveState(saved, saved))
                {
                    // Without a saved copy of the original values, a kill would leave
                    // the panel dark with nothing to restore from. The black cover
                    // already does its job, so leave the backlight alone.
                    foreach (Native.PHYSICAL_MONITOR[] monitors in openHandles)
                    {
                        Native.DestroyPhysicalMonitors((uint)monitors.Length, monitors);
                    }
                    problem = Strings.DimNotSaved;
                }
                else
                {
                    activeSaved = saved;

                    foreach (IntPtr handle in dimTargets)
                    {
                        Native.SetVCPFeature(handle, Native.VCP_BRIGHTNESS, 0);
                    }
                    foreach (Native.PHYSICAL_MONITOR[] monitors in openHandles)
                    {
                        Native.DestroyPhysicalMonitors((uint)monitors.Length, monitors);
                    }

                    if (savedWmi) TrySetWmiBrightness(0);

                    dimmed = true;
                }
            }
            if (onProblem != null) onProblem(problem);
        }

        public static void Restore()
        {
            wantDim = false;
            lock (gate)
            {
                if (!dimmed) return;
                List<SavedValue> tried = activeSaved;
                List<SavedValue> remaining = RestoreValues(tried);
                activeSaved = null;
                dimmed = false;
                SaveState(remaining, tried);
            }
        }

        // Repairs a brightness left at zero by an earlier crash or taskkill.
        public static void RestoreOnStartup()
        {
            lock (gate)
            {
                if (!File.Exists(StatePath())) return;
                List<SavedValue> tried = LoadState();
                SaveState(RestoreValues(tried), tried);
            }
        }

        private static List<SavedValue> RestoreValues(List<SavedValue> values)
        {
            List<SavedValue> remaining = new List<SavedValue>();
            if (values == null) return remaining;
            foreach (SavedValue value in values)
            {
                bool ok;
                if (value.DeviceName == null) ok = TrySetWmiBrightness(value.Value);
                else ok = TrySetDdcBrightness(value.DeviceName, value.Value);
                if (!ok) remaining.Add(value);
            }
            return remaining;
        }

        private static Native.PHYSICAL_MONITOR[] OpenPhysicalMonitors(Screen screen, out uint count)
        {
            count = 0;
            Native.POINT point = new Native.POINT();
            point.X = screen.Bounds.Left + screen.Bounds.Width / 2;
            point.Y = screen.Bounds.Top + screen.Bounds.Height / 2;
            IntPtr hMonitor = Native.MonitorFromPoint(point, Native.MONITOR_DEFAULTTONEAREST);
            if (hMonitor == IntPtr.Zero) return null;
            if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, ref count) || count == 0)
            {
                return null;
            }

            Native.PHYSICAL_MONITOR[] monitors = new Native.PHYSICAL_MONITOR[count];
            if (!Native.GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors)) return null;
            return monitors;
        }

        private static bool TrySetDdcBrightness(string deviceName, int value)
        {
            Screen target = null;
            foreach (Screen screen in Screen.AllScreens)
            {
                if (screen.DeviceName == deviceName)
                {
                    target = screen;
                    break;
                }
            }
            if (target == null) return false;

            uint count;
            Native.PHYSICAL_MONITOR[] monitors = OpenPhysicalMonitors(target, out count);
            if (monitors == null) return false;

            bool applied = false;
            try
            {
                foreach (Native.PHYSICAL_MONITOR monitor in monitors)
                {
                    if (Native.SetVCPFeature(monitor.hPhysicalMonitor,
                            Native.VCP_BRIGHTNESS, (uint)value))
                    {
                        applied = true;
                    }
                }
            }
            finally
            {
                Native.DestroyPhysicalMonitors(count, monitors);
            }
            return applied;
        }

        private static bool TryReadWmiBrightness(out int value)
        {
            value = -1;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementBaseObject item in results)
                    {
                        object current = item["CurrentBrightness"];
                        if (current != null)
                        {
                            value = Convert.ToInt32(current);
                            return true;
                        }
                    }
                }
            }
            catch (Exception) { }
            return false;
        }

        private static bool TrySetWmiBrightness(int value)
        {
            if (value < 0) value = 0;
            if (value > 100) value = 100;
            try
            {
                bool any = false;
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\wmi", "SELECT * FROM WmiMonitorBrightnessMethods"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject item in results)
                    {
                        try
                        {
                            item.InvokeMethod("WmiSetBrightness",
                                new object[] { (uint)0, (byte)value });
                            any = true;
                        }
                        catch (Exception) { }
                    }
                }
                return any;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string StatePath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ScreenRest", "brightness.state");
        }

        // Rewrites the pending state. Entries for the devices in superseded are
        // replaced; anything still waiting -- a screen that was unplugged when a
        // restore ran, for instance -- is kept. An empty result deletes the file.
        // Writes go through a temp file: a kill in the middle of a direct write
        // would leave a truncated file, and the saved values would be lost.
        private static bool SaveState(List<SavedValue> values, List<SavedValue> superseded)
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (SavedValue old in LoadState())
                {
                    if (!ContainsDevice(superseded, old.DeviceName)) lines.Add(FormatEntry(old));
                }
                foreach (SavedValue value in values) lines.Add(FormatEntry(value));

                if (lines.Count == 0)
                {
                    return DeleteState();
                }

                string path = StatePath();
                string temp = path + ".tmp";
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                lines.Insert(0, "v1");
                File.WriteAllLines(temp, lines.ToArray());
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (Exception) { return false; }
        }

        private static string FormatEntry(SavedValue value)
        {
            if (value.DeviceName == null) return "wmi|" + value.Value;
            return "ddc|" + value.DeviceName + "|" + value.Value;
        }

        private static bool ContainsDevice(List<SavedValue> values, string deviceName)
        {
            if (values == null) return false;
            foreach (SavedValue value in values)
            {
                if (value.DeviceName == deviceName) return true;
            }
            return false;
        }

        private static List<SavedValue> LoadState()
        {
            List<SavedValue> values = new List<SavedValue>();
            try
            {
                string path = StatePath();
                if (!File.Exists(path)) return values;
                foreach (string line in File.ReadAllLines(path))
                {
                    string[] parts = line.Split('|');
                    int value;
                    if (parts.Length == 3 && parts[0] == "ddc"
                        && int.TryParse(parts[2], out value))
                    {
                        values.Add(new SavedValue { DeviceName = parts[1], Value = value });
                    }
                    else if (parts.Length == 2 && parts[0] == "wmi"
                        && int.TryParse(parts[1], out value))
                    {
                        values.Add(new SavedValue { DeviceName = null, Value = value });
                    }
                }
            }
            catch (Exception) { }
            return values;
        }

        private static bool DeleteState()
        {
            try { File.Delete(StatePath()); return true; }
            catch (Exception) { return false; }
        }
    }

    internal sealed class MainContext : ApplicationContext
    {
        // Hotkey presets offered in the tray menu. Any of them can be picked at
        // runtime, so users never have to edit source and rebuild.
        private struct HotkeyPreset
        {
            public uint Modifiers;
            public uint Vk;
            public string Label;

            public HotkeyPreset(uint modifiers, uint vk, string label)
            {
                Modifiers = modifiers;
                Vk = vk;
                Label = label;
            }
        }

        private static readonly HotkeyPreset[] Presets = new[]
        {
            new HotkeyPreset(Native.MOD_CONTROL | Native.MOD_ALT, 0x4D, "Ctrl+Alt+M"),
            new HotkeyPreset(Native.MOD_CONTROL | Native.MOD_ALT, 0x42, "Ctrl+Alt+B"),
            new HotkeyPreset(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x4D, "Ctrl+Shift+M"),
            new HotkeyPreset(Native.MOD_CONTROL | Native.MOD_ALT, 0x7B, "Ctrl+Alt+F12"),
            new HotkeyPreset(Native.MOD_WIN | Native.MOD_ALT, 0x4D, "Win+Alt+M"),
        };

        private const int HotKeyId = 0x5C7; // any id unique within this process

        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem toggleItem;
        private readonly ToolStripMenuItem hotkeyMenu;
        private readonly HotKeyWindow hotKeyWindow;
        private readonly System.Windows.Forms.Timer topMostTimer;
        private readonly ToolStripMenuItem killLedsItem;
        private readonly ToolStripMenuItem dimItem;
        private readonly ToolStripMenuItem anyKeyItem;
        private bool covering;
        private bool killLeds = true; // turn off RGB LEDs via OpenRGB on blackout
        private bool dimBacklight = true; // drop monitor brightness while covered
        private bool anyKeyRestores; // off by default: keep the cover stray-proof
        private volatile string pendingBrightnessProblem;
        private bool warnedBrightnessProblem;
        private int currentPreset;
        private IntPtr powerRequest = IntPtr.Zero;
        private readonly SynchronizationContext uiContext;

        // Set when startup cannot finish; Main must not run a message loop then.
        public bool StartupFailed { get; private set; }

        public MainContext()
        {
            uiContext = SynchronizationContext.Current;
            hotKeyWindow = new HotKeyWindow();
            hotKeyWindow.HotKeyPressed += OnHotKey;

            toggleItem = new ToolStripMenuItem(Strings.Off(Presets[0].Label));
            toggleItem.Click += delegate { Toggle(); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem(Strings.Exit);
            exitItem.Click += delegate { ExitApp(); };

            killLedsItem = new ToolStripMenuItem(Strings.KillLeds);
            killLedsItem.CheckOnClick = true;
            killLedsItem.Checked = true;
            killLedsItem.Click += delegate { killLeds = killLedsItem.Checked; };

            dimItem = new ToolStripMenuItem(Strings.DimBacklight);
            dimItem.CheckOnClick = true;
            dimItem.Checked = true;
            dimItem.Click += delegate
            {
                dimBacklight = dimItem.Checked;
                if (!dimBacklight) BrightnessController.Restore();
                else if (covering) DimBacklightNow();
            };

            anyKeyItem = new ToolStripMenuItem(Strings.AnyKeyWakes);
            anyKeyItem.CheckOnClick = true;
            anyKeyItem.Checked = false;
            anyKeyItem.Click += delegate
            {
                anyKeyRestores = anyKeyItem.Checked;
                ApplyAnyKeyToCovers();
            };

            hotkeyMenu = new ToolStripMenuItem(Strings.HotkeyMenu);
            for (int i = 0; i < Presets.Length; i++)
            {
                int index = i;
                ToolStripMenuItem item = new ToolStripMenuItem(Presets[i].Label);
                item.Tag = index;
                item.Click += delegate { SwitchHotkey(index); };
                hotkeyMenu.DropDownItems.Add(item);
            }

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(toggleItem);
            menu.Items.Add(hotkeyMenu);
            menu.Items.Add(dimItem);
            menu.Items.Add(killLedsItem);
            menu.Items.Add(anyKeyItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            tray = new NotifyIcon();
            tray.Icon = MakeTrayIcon();
            tray.ContextMenuStrip = menu;
            tray.Text = ""; // no tooltip, keep a low profile
            tray.Visible = true;

            if (!RegisterHotkey(0))
            {
                MessageBox.Show(
                    Presets[0].Label + " " + Strings.HotkeyTaken,
                    Strings.HotkeyInUseTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tray.Visible = false;
                tray.Dispose();
                hotKeyWindow.DestroyHandle();
                StartupFailed = true;
                return;
            }
            UpdateHotkeyChecks();

            topMostTimer = new System.Windows.Forms.Timer();
            topMostTimer.Interval = 1000;
            topMostTimer.Tick += delegate { AssertTopMost(); ShowBrightnessProblem(); };
            topMostTimer.Start();

            // Displays added or removed while covered need covers too.
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        }

        private bool RegisterHotkey(int index)
        {
            HotkeyPreset preset = Presets[index];
            if (!Native.RegisterHotKey(hotKeyWindow.Handle, HotKeyId,
                    preset.Modifiers | Native.MOD_NOREPEAT, preset.Vk))
            {
                return false;
            }
            currentPreset = index;
            return true;
        }

        private void SwitchHotkey(int index)
        {
            if (index == currentPreset) return;

            HotkeyPreset wanted = Presets[index];
            HotkeyPreset old = Presets[currentPreset];

            // An id can only be registered once, so drop the old hotkey before
            // trying the new one, and put the old back if the new one is taken.
            Native.UnregisterHotKey(hotKeyWindow.Handle, HotKeyId);
            if (!Native.RegisterHotKey(hotKeyWindow.Handle, HotKeyId,
                    wanted.Modifiers | Native.MOD_NOREPEAT, wanted.Vk))
            {
                Native.RegisterHotKey(hotKeyWindow.Handle, HotKeyId,
                    old.Modifiers | Native.MOD_NOREPEAT, old.Vk);
                MessageBox.Show(
                    wanted.Label + " " + Strings.HotkeyTaken,
                    Strings.HotkeyInUseTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            currentPreset = index;
            UpdateHotkeyChecks();
            UpdateToggleText();
        }

        private void UpdateHotkeyChecks()
        {
            foreach (ToolStripItem item in hotkeyMenu.DropDownItems)
            {
                ToolStripMenuItem menuItem = item as ToolStripMenuItem;
                if (menuItem == null) continue;
                menuItem.Checked = (int)menuItem.Tag == currentPreset;
            }
        }

        private void UpdateToggleText()
        {
            string label = Presets[currentPreset].Label;
            toggleItem.Text = covering ? Strings.Restore(label) : Strings.Off(label);
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            // SystemEvents raises this on its own thread; cover forms may only
            // be touched on the UI thread.
            if (uiContext != null) uiContext.Post(delegate { SyncCovers(); }, null);
        }

        private void ApplyAnyKeyToCovers()
        {
            foreach (Form form in Application.OpenForms)
            {
                CoverForm cover = form as CoverForm;
                if (cover != null) cover.AnyKeyEnabled = anyKeyRestores;
            }
        }

        private void OnHotKey(object sender, EventArgs e)
        {
            Toggle();
        }

        private void Toggle()
        {
            if (covering) Restore();
            else Cover();
        }

        private void Cover()
        {
            // Keep the system awake: no display-off, no sleep, no lock while covered.
            AcquirePowerRequest();

            foreach (Screen screen in Screen.AllScreens)
            {
                AddCover(screen);
            }
            covering = true;
            UpdateToggleText();

            // The covers are already black; dim the backlights afterwards so
            // the screen goes dark without delaying the hotkey.
            if (dimBacklight) DimBacklightNow();

            if (killLeds) TryKillLeds();
        }

        private void AddCover(Screen screen)
        {
            CoverForm cover = new CoverForm(screen);
            cover.AnyKeyEnabled = anyKeyRestores;
            cover.AnyKeyPressed += OnAnyKeyPressed;
            cover.Show();
            cover.Activate(); // take focus so keystrokes land on the cover
        }

        private void OnAnyKeyPressed(object sender, EventArgs e)
        {
            if (!covering) return;
            // The key arrives inside a cover's WndProc; restoring closes and
            // disposes that very form. Post the restore so it runs after the
            // current message has been handled.
            Control source = sender as Control;
            if (source != null && source.IsHandleCreated)
            {
                source.BeginInvoke((MethodInvoker)delegate { if (covering) Restore(); });
            }
            else
            {
                Restore();
            }
        }

        // Process-wide power request, visible to `powercfg /requests`. Unlike
        // SetThreadExecutionState it is not tied to the calling thread.
        // Falls back to SetThreadExecutionState if the request cannot be made.
        private void AcquirePowerRequest()
        {
            if (powerRequest != IntPtr.Zero) return;
            try
            {
                Native.REASON_CONTEXT context = new Native.REASON_CONTEXT();
                context.Version = Native.POWER_REQUEST_CONTEXT_VERSION;
                context.Flags = Native.POWER_REQUEST_CONTEXT_SIMPLE_STRING;
                context.SimpleReasonString = "ScreenRest: display kept on while covered";

                IntPtr request = Native.PowerCreateRequest(ref context);
                if (request != IntPtr.Zero
                    && Native.PowerSetRequest(request, Native.POWER_REQUEST_DISPLAY_REQUIRED)
                    && Native.PowerSetRequest(request, Native.POWER_REQUEST_SYSTEM_REQUIRED))
                {
                    powerRequest = request;
                }
                else if (request != IntPtr.Zero)
                {
                    // Created but not applied: close it and use the fallback.
                    Native.CloseHandle(request);
                }
            }
            catch (Exception) { }

            if (powerRequest == IntPtr.Zero)
            {
                // Older Windows or a refused request: keep the original
                // thread-scoped guard so the machine cannot sleep anyway.
                Native.SetThreadExecutionState(
                    Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED | Native.ES_DISPLAY_REQUIRED);
            }
        }

        private void ReleasePowerRequest()
        {
            if (powerRequest != IntPtr.Zero)
            {
                try
                {
                    Native.PowerClearRequest(powerRequest, Native.POWER_REQUEST_DISPLAY_REQUIRED);
                    Native.PowerClearRequest(powerRequest, Native.POWER_REQUEST_SYSTEM_REQUIRED);
                }
                catch (Exception) { }
                finally
                {
                    Native.CloseHandle(powerRequest);
                    powerRequest = IntPtr.Zero;
                }
            }
            // Harmless if never set; clears the fallback path.
            Native.SetThreadExecutionState(Native.ES_CONTINUOUS);
        }

        private void DimBacklightNow()
        {
            BrightnessController.DimAsync(delegate(string problem)
            {
                pendingBrightnessProblem = problem;
            });
        }

        // Best-effort RGB blackout via OpenRGB. Silent on any failure:
        // LED control is a bonus and must never break the main function.
        private void TryKillLeds()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string exe = FindOpenRgb();
                    if (exe == null) return;
                    using (Process p = Process.Start(new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = "--mode static --color 000000",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }))
                    {
                        if (p != null && !p.WaitForExit(5000))
                        {
                            try { p.Kill(); } catch { }
                        }
                    }
                }
                catch { }
            });
        }

        private static string FindOpenRgb()
        {
            string[] candidates = new[]
            {
                "openrgb.exe", // resolved via PATH
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OpenRGB", "openrgb.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "OpenRGB", "openrgb.exe")
            };
            foreach (string path in candidates)
            {
                if (File.Exists(path)) return path;
            }
            return null;
        }

        private void Restore()
        {
            // Bring the backlights back while the covers are still black, then
            // remove the covers; otherwise the desktop would flash up at
            // brightness zero.
            BrightnessController.Restore();

            List<Form> toClose = new List<Form>();
            foreach (Form form in Application.OpenForms)
            {
                if (form is CoverForm) toClose.Add(form);
            }
            foreach (Form form in toClose)
            {
                form.Close();
                form.Dispose();
            }

            // Hand the idle timers back to Windows.
            ReleasePowerRequest();

            covering = false;
            UpdateToggleText();
        }

        private void AssertTopMost()
        {
            if (!covering) return;
            foreach (Form form in Application.OpenForms)
            {
                CoverForm cover = form as CoverForm;
                if (cover == null) continue;

                // Screen objects are immutable snapshots; look the display up
                // again so a resolution change is picked up instead of being
                // fought by this timer.
                Screen current = FindScreen(cover.DeviceName);
                if (current == null) continue; // unplugged; leave it to the cover
                if (cover.Bounds != current.Bounds) cover.Bounds = current.Bounds;

                Native.SetWindowPos(cover.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
        }

        private static Screen FindScreen(string deviceName)
        {
            foreach (Screen screen in Screen.AllScreens)
            {
                if (screen.DeviceName == deviceName) return screen;
            }
            return null;
        }

        // Adds covers for displays plugged in while covered and drops covers
        // for displays that went away. Called on the UI thread.
        private void SyncCovers()
        {
            if (!covering) return;

            List<string> wanted = new List<string>();
            foreach (Screen screen in Screen.AllScreens) wanted.Add(screen.DeviceName);

            List<Form> stale = new List<Form>();
            List<string> present = new List<string>();
            foreach (Form form in Application.OpenForms)
            {
                CoverForm cover = form as CoverForm;
                if (cover == null) continue;
                if (wanted.Contains(cover.DeviceName)) present.Add(cover.DeviceName);
                else stale.Add(cover);
            }

            foreach (Form form in stale)
            {
                form.Close();
                form.Dispose();
            }

            foreach (Screen screen in Screen.AllScreens)
            {
                if (present.Contains(screen.DeviceName)) continue;
                AddCover(screen);
            }
        }

        private void ShowBrightnessProblem()
        {
            string problem = pendingBrightnessProblem;
            if (problem == null) return;
            pendingBrightnessProblem = null;
            if (warnedBrightnessProblem) return;
            warnedBrightnessProblem = true;
            tray.BalloonTipTitle = "ScreenRest";
            tray.BalloonTipText = problem;
            tray.ShowBalloonTip(5000);
        }

        private void ExitApp()
        {
            if (covering) Restore();
            else BrightnessController.Restore();
            ReleasePowerRequest();
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            Native.UnregisterHotKey(hotKeyWindow.Handle, HotKeyId);
            if (tray != null)
            {
                tray.Visible = false;
                tray.Dispose();
            }
            Application.Exit();
        }

        private static Icon MakeTrayIcon()
        {
            // Pick the size the shell actually asks for so the pixel-art icon
            // is never scaled; fall back to a drawn dot if the resource is
            // missing (e.g. a build that did not embed app.ico).
            Size size = SystemInformation.SmallIconSize;
            try
            {
                using (Stream stream = typeof(MainContext).Assembly
                    .GetManifestResourceStream("ScreenRest.app.ico"))
                {
                    if (stream != null)
                    {
                        using (Icon loaded = new Icon(stream, size))
                        {
                            return (Icon)loaded.Clone();
                        }
                    }
                }
            }
            catch (Exception) { }

            using (Bitmap bmp = new Bitmap(size.Width, size.Height))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(96, 96, 96)))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    g.FillEllipse(brush, 1, 1, size.Width - 3, size.Height - 3);
                }
                IntPtr handle = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(handle))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    // Icon.FromHandle does not own the handle; the clone does.
                    Native.DestroyIcon(handle);
                }
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            // DPI awareness is declared in app.manifest, so the loader applies
            // it before any window is created.
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\ScreenRest.SingleInstance", out createdNew))
            {
                if (!createdNew) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                // A previous run may have been killed while the backlights were
                // at zero; put them back before doing anything else.
                BrightnessController.RestoreOnStartup();
                Application.ThreadException += delegate { BrightnessController.Restore(); };
                AppDomain.CurrentDomain.UnhandledException += delegate { BrightnessController.Restore(); };
                AppDomain.CurrentDomain.ProcessExit += delegate { BrightnessController.Restore(); };
                SystemEvents.SessionEnding += delegate { BrightnessController.Restore(); };

                // A hotkey clash is reported by the constructor; there is no
                // point starting a message loop after that.
                MainContext context = new MainContext();
                if (context.StartupFailed) return;
                Application.Run(context);
            }
        }
    }
}

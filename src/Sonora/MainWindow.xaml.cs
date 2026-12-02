using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Sonora.Services;
using Sonora.ViewModels;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace Sonora;

public partial class MainWindow : Window
{
    private WinForms.NotifyIcon? _tray;
    private WinForms.ToolStripMenuItem? _toggleItem;
    private WinForms.ToolStripMenuItem? _bypassItem;
    private bool _reallyClose;
    private bool _balloonShown;
    private bool _shuttingDown;
    private HwndSource? _hwndSource;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        StateChanged += (_, _) => UpdateMaximizeIcon();
        Loaded += (_, _) => CreateTrayIcon();
        Closing += OnClosing;
        Closed += OnClosed;
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(hwnd);
            _hwndSource?.AddHook(WndProc);
            ApplyDwmTheme();
            ThemeService.ThemeChanged += OnThemeChanged;
        }
        catch { }
    }

    private void OnThemeChanged()
    {
        Dispatcher.Invoke(() =>
        {
            ApplyDwmTheme();
            UpdateMaximizeIcon();
        });
    }

    private void ApplyDwmTheme()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var dark = ThemeService.IsLight ? 0 : 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            var corner = 2;
            DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));
        }
        catch { }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        ThemeService.ThemeChanged -= OnThemeChanged;
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO)
        {
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var work = info.rcWork;
                var mon = info.rcMonitor;
                mmi.ptMaxPosition.X = work.Left - mon.Left;
                mmi.ptMaxPosition.Y = work.Top - mon.Top;
                mmi.ptMaxSize.X = work.Right - work.Left;
                mmi.ptMaxSize.Y = work.Bottom - work.Top;
                Marshal.StructureToPtr(mmi, lParam, true);
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        try { DragMove(); } catch { }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void UpdateMaximizeIcon()
    {
        if (MaxIcon == null) return;
        MaxIcon.Data = WindowState == WindowState.Maximized
            ? Geometry.Parse("M2,0 L10,0 L10,8 M0,2 L8,2 L8,10 L0,10 Z")
            : Geometry.Parse("M0,0 L10,0 L10,10 L0,10 Z");
    }

    private void CreateTrayIcon()
    {
        try
        {
            var icon = LoadAppIcon();
            _tray = new WinForms.NotifyIcon
            {
                Icon = icon,
                Text = "声境 Sonora",
                Visible = true,
                ContextMenuStrip = BuildTrayMenu(),
            };
            _tray.DoubleClick += (_, _) => ShowFromTray();
        }
        catch (Exception ex)
        {
            Services.Log.Warn("创建托盘图标失败: " + ex.Message);
        }
    }

    private WinForms.ContextMenuStrip BuildTrayMenu()
    {
        var menu = new WinForms.ContextMenuStrip
        {
            BackColor = Drawing.Color.FromArgb(16, 26, 43),
            ForeColor = Drawing.Color.FromArgb(238, 245, 255),
            Renderer = new WinForms.ToolStripProfessionalRenderer(new DarkColorTable()),
            ShowImageMargin = false,
            Font = new Drawing.Font("Microsoft YaHei UI", 9f),
        };

        var show = new WinForms.ToolStripMenuItem("显示主界面");
        show.Click += (_, _) => ShowFromTray();

        _toggleItem = new WinForms.ToolStripMenuItem("开始处理");
        _toggleItem.Click += (_, _) => ViewModel?.TogglePowerCommand.Execute(null);

        _bypassItem = new WinForms.ToolStripMenuItem("旁路");
        _bypassItem.Click += (_, _) => ViewModel?.ToggleBypassCommand.Execute(null);

        var restore = new WinForms.ToolStripMenuItem("恢复系统输出");
        restore.Click += (_, _) => ViewModel?.RestoreDefaultCommand.Execute(null);

        var exit = new WinForms.ToolStripMenuItem("退出声境");
        exit.Click += (_, _) => ExitApplication();

        menu.Items.Add(show);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_toggleItem);
        menu.Items.Add(_bypassItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(restore);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(exit);

        menu.Opening += (_, _) =>
        {
            if (ViewModel == null) return;
            _toggleItem!.Text = ViewModel.IsRunning ? "停止处理" : "开始处理";
            _bypassItem!.Text = ViewModel.IsBypassed ? "恢复处理" : "旁路";
            _bypassItem.Enabled = ViewModel.IsRunning;
        };
        return menu;
    }

    private static Drawing.Icon? LoadAppIcon()
    {
        try
        {
            var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
            if (stream != null) return new Drawing.Icon(stream);
        }
        catch { }
        try
        {
            var path = Environment.ProcessPath;
            return path != null ? Drawing.Icon.ExtractAssociatedIcon(path) : null;
        }
        catch { return null; }
    }

    public void HideToTray()
    {
        Hide();
        if (_balloonShown || _tray == null) return;
        _balloonShown = true;
        try
        {
            _tray.ShowBalloonTip(2600, "声境 Sonora",
                "程序仍在后台运行，双击托盘图标可重新打开。", WinForms.ToolTipIcon.Info);
        }
        catch { }
    }

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void ExitApplication()
    {
        _reallyClose = true;
        Close();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_shuttingDown)
        {
            base.OnClosing(e);
            return;
        }

        if (!_reallyClose && ViewModel?.MinimizeToTray == true)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        _shuttingDown = true;
        _reallyClose = true;
        try { _tray?.Dispose(); } catch { }
        _tray = null;
        base.OnClosing(e);
        Application.Current?.Shutdown();
    }

    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMaxTrackSize;
        public POINT ptMinTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private sealed class DarkColorTable : WinForms.ProfessionalColorTable
    {
        public override Drawing.Color MenuItemSelected => Drawing.Color.FromArgb(30, 45, 68);
        public override Drawing.Color MenuItemBorder => Drawing.Color.FromArgb(34, 48, 74);
        public override Drawing.Color MenuBorder => Drawing.Color.FromArgb(34, 48, 74);
        public override Drawing.Color ToolStripDropDownBackground => Drawing.Color.FromArgb(16, 26, 43);
        public override Drawing.Color ImageMarginGradientBegin => Drawing.Color.FromArgb(16, 26, 43);
        public override Drawing.Color ImageMarginGradientMiddle => Drawing.Color.FromArgb(16, 26, 43);
        public override Drawing.Color ImageMarginGradientEnd => Drawing.Color.FromArgb(16, 26, 43);
        public override Drawing.Color SeparatorDark => Drawing.Color.FromArgb(34, 48, 74);
        public override Drawing.Color SeparatorLight => Drawing.Color.FromArgb(34, 48, 74);
    }
}

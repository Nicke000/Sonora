using System.IO.Pipes;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Sonora.Services;
using Sonora.ViewModels;

namespace Sonora;

public partial class App : Application
{
    private const string MutexName = "Sonora.SingleInstance.6E2C0A1B";
    private const string PipeName = "Sonora.Activate.6E2C0A1B";

    private Mutex? _mutex;
    private bool _createdNew;
    private Thread? _pipeThread;
    private bool _shuttingDown;

    public static MainViewModel? ViewModel { get; private set; }
    public static SettingsService SettingsService { get; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, MutexName, out _createdNew);
        if (!_createdNew)
        {
            ActivateExistingInstance();
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        SessionEnding += (_, _) => ViewModel?.Shutdown();

        ViewModel = new MainViewModel(SettingsService);
        ThemeService.Apply(ViewModel.Theme);
        var window = new MainWindow { DataContext = ViewModel };
        MainWindow = window;
        ViewModel.AttachWindow(window);
        window.Show();
        ViewModel.Initialize();

        if (e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase)) ||
            ViewModel.StartMinimized)
            window.HideToTray();

        var outputArg = e.Args.FirstOrDefault(a => a.StartsWith("--output=", StringComparison.OrdinalIgnoreCase));
        if (outputArg != null)
        {
            var name = outputArg["--output=".Length..].Trim('"');
            if (!ViewModel.SelectOutputByName(name))
                Log.Warn("命令行指定的输出设备未找到: " + name);
        }

        var pageArg = e.Args.FirstOrDefault(a => a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase));
        if (pageArg != null)
            ViewModel.SelectPage(pageArg["--page=".Length..].Trim('"'));

        if (e.Args.Any(a => string.Equals(a, "--start", StringComparison.OrdinalIgnoreCase)))
            ViewModel.TogglePowerCommand.Execute(null);

        StartPipeServer();
        Log.Info("声境 Sonora 已启动");
    }

    private static void ActivateExistingInstance()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(600);
            client.WriteByte(1);
            client.Flush();
        }
        catch
        {
            // ignore
        }
    }

    private void StartPipeServer()
    {
        _pipeThread = new Thread(() =>
        {
            while (!_shuttingDown)
            {
                try
                {
                    using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.None);
                    server.WaitForConnection();
                    server.ReadByte();
                    Dispatcher.Invoke(() =>
                    {
                        if (MainWindow is MainWindow w)
                        {
                            w.ShowFromTray();
                            w.Activate();
                        }
                    });
                }
                catch
                {
                    Thread.Sleep(250);
                }
            }
        })
        {
            IsBackground = true,
            Name = "Sonora.SingleInstancePipe"
        };
        _pipeThread.Start();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("未处理的 UI 异常", e.Exception);
        e.Handled = true;
        try
        {
            MessageBox.Show("发生了一个错误，已写入日志。\n\n" + e.Exception.Message,
                "声境 Sonora", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch { }
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Log.Error("未处理的后台异常", e.ExceptionObject as Exception);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shuttingDown = true;
        try { ViewModel?.Shutdown(); } catch (Exception ex) { Log.Error("退出清理失败", ex); }
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        Log.Info("声境 Sonora 已退出");
        base.OnExit(e);
    }
}

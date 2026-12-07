using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Scada.UI.Services;
using Scada.UI.ViewModels;
using Serilog;

namespace Scada.UI;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private bool _ownsMutex;
    private AppHost? _host;
    private MainViewModel? _mainViewModel;

    /// <summary>Windows đang tắt máy / đăng xuất: cho phép đóng phần mềm không cần quyền.</summary>
    public static bool IsSessionEnding { get; private set; }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        IsSessionEnding = true;
        base.OnSessionEnding(e);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Chỉ cho chạy 1 phần mềm cùng lúc (tránh 2 chương trình cùng ghi PLC)
        _singleInstance = new Mutex(true, "MinhBuild.Scada.SingleInstance", out _ownsMutex);
        if (!_ownsMutex)
        {
            // Đang chạy rồi: đưa cửa sổ đang mở lên trước thay vì chỉ báo
            if (!ActivateRunningInstance())
                MessageBox.Show("Phần mềm SCADA đang chạy rồi.", "MinhBuild SCADA", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Fatal(args.ExceptionObject as Exception, "Lỗi nghiêm trọng");
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error(args.Exception, "Lỗi tác vụ nền");
            args.SetObserved();
        };

        try
        {
            _host = await AppHost.CreateAsync();
            _mainViewModel = new MainViewModel(_host);
            // Ghi nhận thao tác chuột/bàn phím để tự đăng xuất khi không dùng
            var vm = _mainViewModel;
            InputManager.Current.PreProcessInput += (_, args) =>
            {
                if (args.StagingItem.Input is KeyboardEventArgs or MouseButtonEventArgs or TouchEventArgs) vm.NotifyActivity();
            };
            var window = new MainWindow { DataContext = _mainViewModel };
            MainWindow = window;
            window.Show();
            _host.Start();
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Không khởi động được phần mềm");
            MessageBox.Show($"Không khởi động được phần mềm:\n{ex.Message}", "Lỗi khởi động", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    /// <summary>Tìm cửa sổ chính của phiên SCADA đang chạy, khôi phục nếu thu nhỏ và đưa lên trước.</summary>
    private static bool ActivateRunningInstance()
    {
        try
        {
            using var me = System.Diagnostics.Process.GetCurrentProcess();
            foreach (var p in System.Diagnostics.Process.GetProcessesByName(me.ProcessName))
            {
                using (p)
                {
                    if (p.Id == me.Id || p.MainWindowHandle == IntPtr.Zero) continue;
                    if (NativeMethods.IsIconic(p.MainWindowHandle)) NativeMethods.ShowWindow(p.MainWindowHandle, NativeMethods.SwRestore);
                    NativeMethods.SetForegroundWindow(p.MainWindowHandle);
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Không đưa được cửa sổ SCADA đang chạy lên trước");
        }
        return false;
    }

    private static class NativeMethods
    {
        public const int SwRestore = 9;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        public static extern bool IsIconic(IntPtr hWnd);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _mainViewModel?.Stop();
        if (_host is not null)
        {
            // Dừng đọc PLC, tối đa 5 giây
            Task.Run(() => _host.StopAsync()).Wait(TimeSpan.FromSeconds(5));
        }
        Log.CloseAndFlush();
        if (_ownsMutex) _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Lỗi giao diện");
        MessageBox.Show($"Có lỗi xảy ra:\n{e.Exception.Message}\n\nChi tiết đã ghi vào log.", "Lỗi",
            MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}

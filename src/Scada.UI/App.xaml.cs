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

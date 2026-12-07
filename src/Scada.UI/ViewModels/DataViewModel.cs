using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Scada.Core.Devices;
using Scada.Core.Security;
using Scada.Data;
using Serilog;

namespace Scada.UI.ViewModels;

/// <summary>Trang Dữ liệu: xuất lịch sử ra Excel; nhập/xuất danh sách tag + alarm của PLC bằng Excel.</summary>
public sealed class DataViewModel : ObservableObject
{
    private const string ExcelFilter = "Excel (*.xlsx)|*.xlsx";
    private readonly MainViewModel _main;
    private DateTime _from = DateTime.Today;
    private DateTime _to = DateTime.Today;
    private string _status = "";
    private bool _busy;

    public DataViewModel(MainViewModel main)
    {
        _main = main;
        ExportAlarmsCommand = new AsyncRelayCommand(() => RunAsync(ExportAlarmsAsync), () => !Busy);
        ExportTagLogCommand = new AsyncRelayCommand(() => RunAsync(ExportTagLogAsync), () => !Busy);
        ExportDeviceCommand = new AsyncRelayCommand(() => RunAsync(ExportDeviceAsync), () => !Busy);
        ImportDeviceCommand = new AsyncRelayCommand(() => RunAsync(ImportDeviceAsync), () => !Busy);
        OpenDataFolderCommand = new RelayCommand(() => OpenFolder(_main.Host.DataDir));
    }

    public AsyncRelayCommand ExportAlarmsCommand { get; }
    public AsyncRelayCommand ExportTagLogCommand { get; }
    public AsyncRelayCommand ExportDeviceCommand { get; }
    public AsyncRelayCommand ImportDeviceCommand { get; }
    public RelayCommand OpenDataFolderCommand { get; }

    public DateTime From { get => _from; set => SetProperty(ref _from, value); }
    public DateTime To { get => _to; set => SetProperty(ref _to, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string DatabasePath => _main.Host.HistoryStore.DatabasePath;
    public string DeviceName => _main.SelectedDevice?.Name ?? "(chưa chọn PLC)";
    public bool CanImport => _main.Can(Permissions.EditTags);

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (!SetProperty(ref _busy, value)) return;
            ExportAlarmsCommand.NotifyCanExecuteChanged();
            ExportTagLogCommand.NotifyCanExecuteChanged();
            ExportDeviceCommand.NotifyCanExecuteChanged();
            ImportDeviceCommand.NotifyCanExecuteChanged();
        }
    }

    public void OnSessionChanged() => OnPropertyChanged(nameof(CanImport));

    private async Task ExportAlarmsAsync()
    {
        if (!_main.Demand(Permissions.ExportExcel, "xuất Excel")) return;
        var path = AskSavePath($"Alarm_{From:yyyyMMdd}-{To:yyyyMMdd}.xlsx");
        if (path is null) return;
        var list = await _main.Host.HistoryStore.GetAlarmsAsync(From.Date, To.Date.AddDays(1));
        await Task.Run(() => ExcelService.ExportAlarms(path, list));
        Status = $"Đã xuất {list.Count} alarm → {path}";
    }

    private async Task ExportTagLogAsync()
    {
        if (!_main.Demand(Permissions.ExportExcel, "xuất Excel")) return;
        var path = AskSavePath($"DuLieu_{From:yyyyMMdd}-{To:yyyyMMdd}.xlsx");
        if (path is null) return;
        var rows = await _main.Host.HistoryStore.GetTagLogAsync(From.Date, To.Date.AddDays(1));
        await Task.Run(() => ExcelService.ExportTagLog(path, rows));
        Status = $"Đã xuất {rows.Count} giá trị → {path}";
    }

    private async Task ExportDeviceAsync()
    {
        if (!_main.Demand(Permissions.ExportExcel, "xuất Excel")) return;
        var device = CurrentConfig();
        if (device is null) return;
        var path = AskSavePath($"Tag_Alarm_{device.Id}_{DateTime.Now:yyyyMMdd}.xlsx");
        if (path is null) return;
        await Task.Run(() => ExcelService.ExportDevice(path, device));
        Status = $"Đã xuất {device.Tags.Count} tag, {device.Alarms.Count} alarm của {device.Name} → {path}";
    }

    private async Task ImportDeviceAsync()
    {
        if (!_main.Demand(Permissions.EditTags, "nhập danh sách tag")) return;
        var current = CurrentConfig();
        if (current is null) return;
        var dlg = new OpenFileDialog { Filter = ExcelFilter, Title = $"Chọn file tag + alarm cho {current.Name}" };
        if (dlg.ShowDialog() != true) return;

        var result = await Task.Run(() => ExcelService.ImportDevice(dlg.FileName));
        var updated = current.Clone();
        updated.Tags = result.Tags;
        updated.Alarms = result.Alarms;
        var errors = result.Errors.Concat(DeviceValidator.Validate(updated)).ToList();
        if (errors.Count > 0)
        {
            var shown = string.Join("\n", errors.Take(20));
            if (errors.Count > 20) shown += $"\n... và {errors.Count - 20} lỗi khác";
            MessageBox.Show($"File có {errors.Count} lỗi, chưa nhập:\n\n{shown}", "Lỗi danh sách tag",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Status = $"Nhập thất bại: {errors.Count} lỗi";
            return;
        }

        var confirm = MessageBox.Show(
            $"{current.Name}: thay {current.Tags.Count} tag / {current.Alarms.Count} alarm hiện tại bằng " +
            $"{updated.Tags.Count} tag / {updated.Alarms.Count} alarm từ file?\nÁp dụng ngay sau khi xác nhận.",
            "Xác nhận nhập tag", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var all = _main.Host.DeviceConfigs.Select(d => d.Id == current.Id ? updated : d.Clone()).ToList();
        await _main.Host.ApplyDevicesAsync(all);
        _main.BuildDevices();
        await _main.Host.Audit.LogAsync("Nhập tag từ Excel",
            $"[{current.Name}] {updated.Tags.Count} tag, {updated.Alarms.Count} alarm từ {Path.GetFileName(dlg.FileName)}");
        Status = $"Đã nhập và áp dụng {updated.Tags.Count} tag, {updated.Alarms.Count} alarm cho {current.Name}";
    }

    private DeviceConfig? CurrentConfig()
    {
        var id = _main.SelectedDevice?.Id;
        var config = _main.Host.DeviceConfigs.FirstOrDefault(d => d.Id == id);
        if (config is null) Status = "Chọn PLC ở thanh trên trước";
        OnPropertyChanged(nameof(DeviceName));
        return config;
    }

    private async Task RunAsync(Func<Task> action)
    {
        Busy = true;
        try
        {
            await action();
        }
        catch (IOException ex)
        {
            Status = "Lỗi file (file đang mở trong Excel?): " + ex.Message;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Lỗi trang Dữ liệu");
            Status = "Lỗi: " + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    private static string? AskSavePath(string fileName)
    {
        var dlg = new SaveFileDialog { Filter = ExcelFilter, FileName = fileName, Title = "Lưu file Excel" };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    internal static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }
}

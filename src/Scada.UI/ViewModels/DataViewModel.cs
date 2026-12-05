using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Scada.Data;
using Scada.UI.Services;
using Serilog;

namespace Scada.UI.ViewModels;

/// <summary>Trang Dữ liệu: xuất lịch sử ra Excel, nhập/xuất danh sách tag.</summary>
public sealed class DataViewModel : ObservableObject
{
    private const string ExcelFilter = "Excel (*.xlsx)|*.xlsx";
    private readonly AppHost _host;
    private DateTime _from = DateTime.Today;
    private DateTime _to = DateTime.Today;
    private string _status = "";
    private bool _busy;

    public DataViewModel(AppHost host)
    {
        _host = host;
        ExportAlarmsCommand = new AsyncRelayCommand(ExportAlarmsAsync, () => !Busy);
        ExportTagLogCommand = new AsyncRelayCommand(ExportTagLogAsync, () => !Busy);
        ExportTagListCommand = new AsyncRelayCommand(ExportTagListAsync, () => !Busy);
        ImportTagListCommand = new AsyncRelayCommand(ImportTagListAsync, () => !Busy);
        OpenDataFolderCommand = new RelayCommand(() => OpenFolder(_host.DataDir));
    }

    public AsyncRelayCommand ExportAlarmsCommand { get; }
    public AsyncRelayCommand ExportTagLogCommand { get; }
    public AsyncRelayCommand ExportTagListCommand { get; }
    public AsyncRelayCommand ImportTagListCommand { get; }
    public RelayCommand OpenDataFolderCommand { get; }

    public DateTime From { get => _from; set => SetProperty(ref _from, value); }
    public DateTime To { get => _to; set => SetProperty(ref _to, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string DatabasePath => _host.HistoryStore.DatabasePath;

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (!SetProperty(ref _busy, value)) return;
            ExportAlarmsCommand.NotifyCanExecuteChanged();
            ExportTagLogCommand.NotifyCanExecuteChanged();
            ExportTagListCommand.NotifyCanExecuteChanged();
            ImportTagListCommand.NotifyCanExecuteChanged();
        }
    }

    private Task ExportAlarmsAsync() => RunAsync(async () =>
    {
        var path = AskSavePath($"Alarm_{From:yyyyMMdd}-{To:yyyyMMdd}.xlsx");
        if (path is null) return;
        var list = await _host.HistoryStore.GetAlarmsAsync(From.Date, To.Date.AddDays(1));
        await Task.Run(() => ExcelService.ExportAlarms(path, list));
        Status = $"Đã xuất {list.Count} alarm → {path}";
    });

    private Task ExportTagLogAsync() => RunAsync(async () =>
    {
        var path = AskSavePath($"DuLieu_{From:yyyyMMdd}-{To:yyyyMMdd}.xlsx");
        if (path is null) return;
        var rows = await _host.HistoryStore.GetTagLogAsync(From.Date, To.Date.AddDays(1));
        await Task.Run(() => ExcelService.ExportTagLog(path, rows));
        Status = $"Đã xuất {rows.Count} giá trị → {path}";
    });

    private Task ExportTagListAsync() => RunAsync(async () =>
    {
        var path = AskSavePath($"DanhSachTag_{DateTime.Now:yyyyMMdd}.xlsx");
        if (path is null) return;
        await Task.Run(() => ExcelService.ExportTagList(path, _host.TagDefinitions));
        Status = $"Đã xuất {_host.TagDefinitions.Count} tag → {path}";
    });

    private Task ImportTagListAsync() => RunAsync(async () =>
    {
        var dlg = new OpenFileDialog { Filter = ExcelFilter, Title = "Chọn file danh sách tag" };
        if (dlg.ShowDialog() != true) return;

        var result = await Task.Run(() => ExcelService.ImportTagList(dlg.FileName, _host.Options.Plc.XYOctal));
        if (result.Errors.Count > 0)
        {
            var shown = string.Join("\n", result.Errors.Take(20));
            if (result.Errors.Count > 20) shown += $"\n... và {result.Errors.Count - 20} lỗi khác";
            MessageBox.Show($"File có {result.Errors.Count} lỗi, chưa nhập:\n\n{shown}", "Lỗi danh sách tag",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Status = $"Nhập thất bại: {result.Errors.Count} lỗi";
            return;
        }

        var confirm = MessageBox.Show(
            $"Nhập {result.Tags.Count} tag, thay thế danh sách hiện tại ({_host.TagDefinitions.Count} tag)?\n" +
            "File cũ sẽ được sao lưu. Cần khởi động lại phần mềm để áp dụng.",
            "Xác nhận nhập tag", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        if (File.Exists(AppHost.TagsPath))
            File.Copy(AppHost.TagsPath, Path.Combine(AppHost.ConfigDir, $"tags.backup_{DateTime.Now:yyyyMMdd_HHmmss}.json"));
        JsonFile.Save(AppHost.TagsPath, result.Tags);
        Log.Information("Đã nhập {Count} tag từ {File}", result.Tags.Count, dlg.FileName);
        Status = $"Đã nhập {result.Tags.Count} tag. Khởi động lại phần mềm để áp dụng.";
    });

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

using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.Core.Config;
using Scada.Core.Plc;
using Scada.Data;
using Scada.UI.Services;
using Serilog;

namespace Scada.UI.ViewModels;

/// <summary>Trang Cài đặt: sửa appsettings.json. Áp dụng sau khi khởi động lại.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppHost _host;
    private string _status = "";

    public SettingsViewModel(AppHost host)
    {
        _host = host;
        Edit = JsonFile.Clone(host.Options);
        SaveCommand = new RelayCommand(Save);
        OpenConfigFolderCommand = new RelayCommand(() => DataViewModel.OpenFolder(AppHost.ConfigDir));
        OpenLogFolderCommand = new RelayCommand(() => DataViewModel.OpenFolder(_host.LogDir));
    }

    /// <summary>Bản sao để sửa; bản gốc đang chạy không đổi.</summary>
    public ScadaOptions Edit { get; }

    public RelayCommand SaveCommand { get; }
    public RelayCommand OpenConfigFolderCommand { get; }
    public RelayCommand OpenLogFolderCommand { get; }

    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string ConfigPath => AppHost.SettingsPath;
    public string TagsPath => AppHost.TagsPath;
    public string LogDir => _host.LogDir;
    public string DatabasePath => _host.HistoryStore.DatabasePath;

    private void Save()
    {
        var errors = new List<string>();
        var plc = Edit.Plc;
        if (string.IsNullOrWhiteSpace(Edit.MachineName)) errors.Add("Tên máy không được trống");
        if (!IPAddress.TryParse(plc.IpAddress, out _)) errors.Add($"IP '{plc.IpAddress}' không hợp lệ");
        if (plc.Port is < 1 or > 65535) errors.Add("Port phải từ 1 đến 65535");
        if (plc.TimeoutMs is < 100 or > 60000) errors.Add("Timeout phải từ 100 đến 60000 ms");
        if (Edit.PollIntervalMs is < 20 or > 60000) errors.Add("Chu kỳ quét phải từ 20 đến 60000 ms");
        if (Edit.TagLogIntervalSec is < 1 or > 86400) errors.Add("Chu kỳ lưu dữ liệu phải từ 1 đến 86400 giây");
        if (!string.IsNullOrWhiteSpace(plc.HeartbeatAddress) && !PlcAddress.TryParse(plc.HeartbeatAddress, out _, plc.XYOctal))
            errors.Add($"Địa chỉ heartbeat '{plc.HeartbeatAddress}' không hợp lệ");

        if (errors.Count > 0)
        {
            Status = "Chưa lưu: " + string.Join("; ", errors);
            return;
        }

        try
        {
            JsonFile.Save(AppHost.SettingsPath, Edit);
            Log.Information("Đã lưu cài đặt (PLC {Ip}:{Port}, mô phỏng = {Sim})", plc.IpAddress, plc.Port, plc.UseSimulator);
            Status = "Đã lưu. Khởi động lại phần mềm để áp dụng.";
        }
        catch (Exception ex)
        {
            Status = "Lỗi lưu: " + ex.Message;
        }
    }
}

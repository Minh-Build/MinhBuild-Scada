using System.IO;
using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Scada.Core.Config;
using Scada.Core.Devices;
using Scada.Core.Plc;
using Scada.Core.Security;
using Scada.Core.Tags;
using Scada.Data;
using Scada.Devices;
using Scada.Devices.Simulation;
using Scada.UI.Services;
using Serilog;

namespace Scada.UI.ViewModels;

/// <summary>Một dòng dải dữ liệu trong tab "Vùng dữ liệu". Sửa trực tiếp vào bản sao cấu hình.</summary>
public sealed class RangeRowViewModel(DeviceConfig config, RangeKind kind, string? currentStart, Action changed) : ObservableObject
{
    private DataRange Range => config.GetRange(kind);

    public RangeKind Kind => kind;
    public string Name => RangeMath.KindName(kind);
    public string Direction => kind is RangeKind.WriteBit or RangeKind.WriteWord ? "PC → PLC" : "PLC → PC";
    public string AllowedText => string.Join(" / ", RangeMath.AllowedDevices(kind));
    public string Unit => RangeMath.LengthUnit(kind);
    /// <summary>Tab INTERFACE dùng dải này (trang Chi tiết trạm).</summary>
    public string InterfaceTab => kind switch
    {
        RangeKind.ReadBit => "PLC_BIT",
        RangeKind.WriteBit => "PC_BIT",
        RangeKind.ReadWord => "PLC_WORD",
        RangeKind.WriteWord => "PC_WORD",
        _ => "—",
    };
    public string CurrentStart => currentStart ?? "(mới)";

    public string Start
    {
        get => Range.Start;
        set
        {
            var v = (value ?? "").Trim().ToUpperInvariant();
            if (v == Range.Start) return;
            Range.Start = v;
            OnPropertyChanged();
            OnPropertyChanged(nameof(End));
            OnPropertyChanged(nameof(IsChanged));
            changed();
        }
    }

    public int Length
    {
        get => Range.Length;
        set
        {
            if (value == Range.Length) return;
            Range.Length = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(End));
            changed();
        }
    }

    public int IntervalMs
    {
        get => Range.IntervalMs;
        set
        {
            if (value == Range.IntervalMs) return;
            Range.IntervalMs = value;
            OnPropertyChanged();
            changed();
        }
    }

    public string End => PlcAddress.TryParse(Range.Start, out var s) ? RangeMath.EndAddress(kind, s, Range.Length) : "?";
    public bool IsChanged => currentStart is not null && !string.Equals(currentStart, Range.Start, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Xem trước địa chỉ tag: cũ → mới.</summary>
public sealed record PreviewRow(string Name, string Range, string Offset, string OldAddress, string NewAddress, bool Changed);

public sealed record Option<T>(T Value, string Text);

/// <summary>
/// Trang Cài đặt: Truyền thông (danh sách PLC), Chung.
/// Sửa trên bản sao; bấm Lưu thì kiểm tra lỗi rồi áp dụng ngay. Cần quyền Kỹ thuật.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private DeviceConfig? _selected;
    private string _errors = "";
    private string _status = "";
    private bool _dirty;
    private ScadaOptions _options = new();
    private StationEditViewModel? _selectedStation;
    private string _changesText = "Không có thay đổi";
    private string _stationErrors = "";

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        AddDeviceCommand = new RelayCommand(AddDevice, () => CanEdit);
        CopyDeviceCommand = new RelayCommand(CopyDevice, () => CanEdit && Selected is not null);
        RemoveDeviceCommand = new RelayCommand(RemoveDevice, () => CanEdit && Selected is not null);
        TestCommand = new AsyncRelayCommand(() => SelectedStation?.TestAsync() ?? Task.CompletedTask, () => SelectedStation is not null);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => CanEdit && !HasErrors);
        RevertCommand = new RelayCommand(Reload);
        OpenConfigFolderCommand = new RelayCommand(() => Folders.Open(AppHost.ConfigDir));
        OpenDataFolderCommand = new RelayCommand(() => Folders.Open(_main.Host.DataDir));
        ExportTagsCommand = new RelayCommand(ExportTags, () => Selected is not null);
        ImportTagsCommand = new RelayCommand(ImportTags, () => Selected is not null && CanEdit);
        Reload();
    }

    public ObservableCollection<DeviceConfig> Devices { get; } = [];
    /// <summary>Danh sách trạm bên trái tab Truyền thông (cùng thứ tự với Devices).</summary>
    public ObservableCollection<StationEditViewModel> Stations { get; } = [];
    public ObservableCollection<RangeRowViewModel> RangeRows { get; } = [];
    public ObservableCollection<PreviewRow> Preview { get; } = [];

    public IReadOnlyList<string> PlcTypes => PlcFactory.Types;
    public IReadOnlyList<Option<UserLevel>> Levels =>
        [new(UserLevel.Viewer, Permissions.LevelName(UserLevel.Viewer)), new(UserLevel.Operator, Permissions.LevelName(UserLevel.Operator))];

    /// <summary>Cấp cần để sửa cài đặt, ví dụ "Cấp 2" (banner).</summary>
    public string EditLevelText => Permissions.LevelName(Permissions.EditAddress);

    public RelayCommand AddDeviceCommand { get; }
    public RelayCommand RemoveDeviceCommand { get; }
    public RelayCommand CopyDeviceCommand { get; }
    public AsyncRelayCommand TestCommand { get; }
    /// <summary>Nút "Đăng nhập" trên banner khi chưa đủ quyền.</summary>
    public RelayCommand LoginCommand => _main.LoginCommand;
    public AsyncRelayCommand SaveCommand { get; }
    public RelayCommand RevertCommand { get; }
    public RelayCommand OpenConfigFolderCommand { get; }
    public RelayCommand OpenDataFolderCommand { get; }
    public RelayCommand ExportTagsCommand { get; }
    public RelayCommand ImportTagsCommand { get; }

    /// <summary>"32 tag" — số tag của trạm đang sửa.</summary>
    public string TagCountText => Selected is null ? "" : $"{Selected.Tags.Count} tag";

    public bool CanEdit => _main.Can(Permissions.EditAddress);
    public bool IsReadOnly => !CanEdit;
    public ScadaOptions Options { get => _options; private set => SetProperty(ref _options, value); }

    /// <summary>PLC đang sửa.</summary>
    public DeviceConfig? Selected
    {
        get => _selected;
        set
        {
            if (!SetProperty(ref _selected, value)) return;
            OnPropertyChanged(nameof(TagCountText));
            ExportTagsCommand.NotifyCanExecuteChanged();
            ImportTagsCommand.NotifyCanExecuteChanged();
            var st = Stations.FirstOrDefault(x => x.Config == value);
            if (_selectedStation != st) { _selectedStation = st; OnPropertyChanged(nameof(SelectedStation)); OnPropertyChanged(nameof(HasSelection)); }
            RebuildRows();
            UpdateStationErrors();
            TestCommand.NotifyCanExecuteChanged();
            CopyDeviceCommand.NotifyCanExecuteChanged();
            RemoveDeviceCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Trạm đang chọn ở danh sách bên trái (form bên phải).</summary>
    public StationEditViewModel? SelectedStation
    {
        get => _selectedStation;
        set { if (value is not null) Selected = value.Config; }
    }

    public bool HasSelection => _selectedStation is not null;
    public string StationCountText => $"{Devices.Count(d => d.Enabled)} / {Devices.Count} đang dùng";

    /// <summary>Thanh dưới cùng: số lỗi + các thay đổi chưa lưu.</summary>
    public string ChangesText { get => _changesText; private set => SetProperty(ref _changesText, value); }
    public bool HasChanges => Dirty;

    /// <summary>Lỗi của trạm đang chọn (hiện dưới bảng dải địa chỉ). Rỗng = hợp lệ.</summary>
    public string StationErrors { get => _stationErrors; private set { if (SetProperty(ref _stationErrors, value)) OnPropertyChanged(nameof(StationOk)); } }
    public bool StationOk => StationErrors.Length == 0;

    /// <summary>Cập nhật chấm kết nối ở danh sách trạm (gọi mỗi 250 ms khi đang mở trang).</summary>
    public void RefreshStatus()
    {
        foreach (var st in Stations) st.RefreshStatus();
    }


    public int HeartbeatOffset
    {
        get => Selected?.HeartbeatOffset ?? -1;
        set
        {
            if (Selected is null || Selected.HeartbeatOffset == value) return;
            Selected.HeartbeatOffset = value;
            OnPropertyChanged();
            OnChanged();
        }
    }

    public int PlcHeartbeatOffset
    {
        get => Selected?.PlcHeartbeatOffset ?? -1;
        set
        {
            if (Selected is null || Selected.PlcHeartbeatOffset == value) return;
            Selected.PlcHeartbeatOffset = value;
            OnPropertyChanged();
            OnChanged();
        }
    }

    public string PlcHeartbeatAddress =>
        Selected is { PlcHeartbeatOffset: >= 0 } s && PlcAddress.TryParse(s.ReadWord.Start, out var rw)
            ? rw.Offset(s.PlcHeartbeatOffset).ToString() : "Tắt";

    public string HeartbeatAddress =>
        Selected is { HeartbeatOffset: >= 0 } s && PlcAddress.TryParse(s.WriteWord.Start, out var ws)
            ? ws.Offset(s.HeartbeatOffset).ToString() : "Tắt";


    public string Errors
    {
        get => _errors;
        private set
        {
            if (!SetProperty(ref _errors, value)) return;
            OnPropertyChanged(nameof(HasErrors));
            SaveCommand.NotifyCanExecuteChanged();
        }
    }
    public bool HasErrors => Errors.Length > 0;
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public bool Dirty { get => _dirty; private set => SetProperty(ref _dirty, value); }

    public void OnOpened() => Reload();

    /// <summary>
    /// Rời trang Cài đặt (bất kỳ tab nào) mà chưa bấm Lưu và áp dụng: bỏ mọi thay đổi, trả lại cài đặt đang chạy
    /// giống nút Hủy thay đổi. Không hiện thông báo (ghi trong hướng dẫn sử dụng).
    /// </summary>
    public void OnLeaving() => Reload();

    public void OnSessionChanged()
    {
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(IsReadOnly));
        AddDeviceCommand.NotifyCanExecuteChanged();
        CopyDeviceCommand.NotifyCanExecuteChanged();
        RemoveDeviceCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        ImportTagsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Gọi khi người dùng sửa bất kỳ ô nào: kiểm tra lỗi và cập nhật xem trước.</summary>
    public void OnChanged()
    {
        Dirty = true;
        RefreshPreview();
        OnPropertyChanged(nameof(HeartbeatAddress));
        OnPropertyChanged(nameof(PlcHeartbeatAddress));
        Errors = string.Join("\n", DeviceValidator.ValidateAll(Devices.ToList()));
        UpdateSummary();
    }

    /// <summary>Sửa cài đặt chung (tab Chung): chỉ đánh dấu có thay đổi khi khác cài đặt đang chạy.</summary>
    public void OnOptionsEdited()
    {
        if (DescribeOptionChanges(_main.Host.Options, Options).Count > 0) Dirty = true;
        UpdateSummary();
    }

    /// <summary>Lỗi của trạm đang chọn và dòng tóm tắt thay đổi ở thanh dưới.</summary>
    private void UpdateSummary()
    {
        UpdateStationErrors();
        int errCount = Errors.Length == 0 ? 0 : Errors.Split('\n').Length;
        var changes = Dirty
            ? DescribeChanges(_main.Host.DeviceConfigs, Devices.ToList()).Concat(DescribeOptionChanges(_main.Host.Options, Options)).ToList()
            : [];
        var parts = new List<string>();
        if (errCount > 0) parts.Add($"● {errCount} lỗi cần sửa trước khi lưu");
        if (changes.Count > 0) parts.Add($"● {changes.Count} thay đổi chưa lưu: " + string.Join(" · ", changes.Take(4)) + (changes.Count > 4 ? " …" : ""));
        ChangesText = parts.Count > 0 ? string.Join("   ", parts) : "Không có thay đổi";
        OnPropertyChanged(nameof(StationCountText));
        OnPropertyChanged(nameof(HasChanges));
    }

    private void UpdateStationErrors() =>
        StationErrors = Selected is null ? "" : string.Join("\n", DeviceValidator.Validate(Selected));

    /// <summary>Chỉ kiểm tra lỗi lại (không đánh dấu có thay đổi).</summary>
    public void Revalidate()
    {
        Errors = string.Join("\n", DeviceValidator.ValidateAll(Devices.ToList()));
        UpdateSummary();
    }

    private void Reload()
    {
        var selectedId = Selected?.Id ?? _main.SelectedDevice?.Id;
        Devices.Clear();
        Stations.Clear();
        foreach (var d in _main.Host.DeviceConfigs) AddStation(d.Clone());
        Options = JsonFile.Clone(_main.Host.Options);
        OnPropertyChanged(nameof(Levels));
        OnPropertyChanged(nameof(EditLevelText));
        _selected = null;
        Selected = Devices.FirstOrDefault(d => d.Id == selectedId) ?? Devices.FirstOrDefault();
        Dirty = false;
        Errors = string.Join("\n", DeviceValidator.ValidateAll(Devices.ToList()));
        UpdateSummary();
        Status = "";
    }

    private StationEditViewModel AddStation(DeviceConfig cfg)
    {
        Devices.Add(cfg);
        var st = new StationEditViewModel(cfg, OnChanged, id => _main.Devices.FirstOrDefault(d => d.Id == id)?.Service.IsAlive);
        Stations.Add(st);
        return st;
    }

    private void RebuildRows()
    {
        RangeRows.Clear();
        if (Selected is { } cfg)
        {
            var current = _main.Host.DeviceConfigs.FirstOrDefault(d => d.Id == cfg.Id);
            foreach (var kind in Enum.GetValues<RangeKind>())
                RangeRows.Add(new RangeRowViewModel(cfg, kind, current?.GetRange(kind).Start, OnChanged));
        }
        OnPropertyChanged(nameof(HeartbeatOffset));
        OnPropertyChanged(nameof(HeartbeatAddress));
        OnPropertyChanged(nameof(PlcHeartbeatOffset));
        OnPropertyChanged(nameof(PlcHeartbeatAddress));
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        Preview.Clear();
        if (Selected is not { } cfg) return;
        var current = _main.Host.DeviceConfigs.FirstOrDefault(d => d.Id == cfg.Id);
        foreach (var t in cfg.Tags.OrderBy(t => t.Range).ThenBy(t => t.Offset))
        {
            string newAddr = PlcAddress.TryParse(cfg.GetRange(t.Range).Start, out var ns) ? RangeMath.TagAddress(ns, t) : "?";
            string oldAddr = current is not null && PlcAddress.TryParse(current.GetRange(t.Range).Start, out var os)
                ? RangeMath.TagAddress(os, t) : "(mới)";
            Preview.Add(new PreviewRow(t.Name, RangeMath.KindName(t.Range), "+" + t.Offset, oldAddr, newAddr, oldAddr != newAddr));
        }
    }

    // ---------------- PLC ----------------

    /// <summary>Thêm trạm chuẩn (bản đồ tag/alarm chuẩn), dải địa chỉ lấy theo trạm đang chọn, IP tự tăng 1.</summary>
    private void AddDevice()
    {
        int n = NextNumber();
        var cfg = StationTemplate.Create($"PLC{n}", $"Trạm {n:00}", "", ip: NextIp(), port: Selected is { IsSimulator: false, Port: > 0 } sp ? sp.Port : 5000);
        if (Selected is { } src)
            foreach (var kind in Enum.GetValues<RangeKind>())
            {
                var from = src.GetRange(kind);
                var to = cfg.GetRange(kind);
                to.Start = from.Start;
                to.Length = Math.Max(to.Length, from.Length);
                to.IntervalMs = from.IntervalMs;
            }
        Selected = AddStation(cfg).Config;
        OnChanged();
    }

    /// <summary>Sao chép đầy đủ trạm đang chọn (dải, tag, alarm), IP tự tăng 1.</summary>
    private void CopyDevice()
    {
        if (Selected is not { } src) return;
        int n = NextNumber();
        var cfg = src.Clone();
        cfg.Id = $"PLC{n}";
        cfg.Name = $"Trạm {n:00}";
        if (!cfg.IsSimulator) cfg.IpAddress = NextIp();
        Selected = AddStation(cfg).Config;
        OnChanged();
    }

    private int NextNumber()
    {
        int n = 1;
        while (Devices.Any(d => d.Id.Equals($"PLC{n}", StringComparison.OrdinalIgnoreCase)
                                || d.Name.Equals($"Trạm {n:00}", StringComparison.OrdinalIgnoreCase))) n++;
        return n;
    }

    /// <summary>IP kế tiếp chưa dùng: tăng số cuối của trạm đang chọn (192.168.3.11 → .12).</summary>
    private string NextIp()
    {
        var baseIp = Selected is { IsSimulator: false } s && DeviceValidator.IsValidIPv4(s.IpAddress) ? s.IpAddress.Trim() : "192.168.3.10";
        var p = baseIp.Split('.').Select(int.Parse).ToArray();
        for (int last = p[3] + 1; last < 255; last++)
        {
            var ip = $"{p[0]}.{p[1]}.{p[2]}.{last}";
            if (Devices.All(d => d.IpAddress?.Trim() != ip)) return ip;
        }
        return baseIp;
    }

    private void RemoveDevice()
    {
        if (Selected is null) return;
        if (Devices.Count == 1)
        {
            MessageBox.Show("Phải có ít nhất 1 PLC.", "Không xóa được", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (MessageBox.Show($"Xóa PLC '{Selected.Name}' khỏi cấu hình?\n(Chỉ có hiệu lực khi bấm Lưu)", "Xóa PLC",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var old = Selected;
        Stations.Remove(Stations.First(x => x.Config == old));
        Devices.Remove(old);
        Selected = Devices.FirstOrDefault();
        OnChanged();
    }

    // ---------------- Danh sách tag (Excel) ----------------

    private void ExportTags()
    {
        if (Selected is not { } cfg || !_main.Demand(Permissions.ExportExcel, "xuất Excel")) return;
        var dlg = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = $"Tag_{cfg.Id}_{DateTime.Now:yyyyMMdd}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            ExcelService.ExportDevice(dlg.FileName, cfg);
            _ = _main.Host.Audit.LogAsync("Xuất danh sách tag", $"[{cfg.Name}] {cfg.Tags.Count} tag → {Path.GetFileName(dlg.FileName)}");
        }
        catch (IOException ex)
        {
            MessageBox.Show(ex.Message, "Không xuất được", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Nhập tag từ Excel vào trạm đang sửa. Chưa chạy: chờ bấm Lưu và áp dụng (rời trang = hủy).</summary>
    private void ImportTags()
    {
        if (Selected is not { } cfg || !_main.Demand(Permissions.EditTags, "nhập danh sách tag")) return;
        var dlg = new OpenFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", Title = $"Chọn file tag cho {cfg.Name}" };
        if (dlg.ShowDialog() != true) return;

        DeviceImportResult result;
        try { result = ExcelService.ImportDevice(dlg.FileName); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException)
        {
            MessageBox.Show(ex.Message, "Không đọc được file", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var test = cfg.Clone();
        test.Tags = result.Tags;
        var errors = result.Errors.Concat(DeviceValidator.Validate(test)).ToList();
        if (errors.Count > 0)
        {
            var shown = string.Join("\n", errors.Take(20)) + (errors.Count > 20 ? $"\n... và {errors.Count - 20} lỗi khác" : "");
            MessageBox.Show($"File có {errors.Count} lỗi, chưa nhập:\n\n{shown}", "Lỗi danh sách tag",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        cfg.Tags = result.Tags;
        OnPropertyChanged(nameof(TagCountText));
        OnChanged();
    }

    // ---------------- Lưu ----------------

    private async Task SaveAsync()
    {
        if (!_main.Demand(Permissions.EditAddress, "lưu cài đặt")) return;

        var list = Devices.ToList();
        foreach (var d in list) d.IpAddress = (d.IpAddress ?? "").Trim();   // bỏ khoảng trắng gõ thừa
        var errors = DeviceValidator.ValidateAll(list);
        if (string.IsNullOrWhiteSpace(Options.MachineName)) errors.Add("Tên máy không được trống");
        if (Options.AutoLogoutMinutes is < 0 or > 240) errors.Add("Tự đăng xuất: 0 đến 240 phút");
        Errors = string.Join("\n", errors);
        if (errors.Count > 0)
        {
            MessageBox.Show($"Có {errors.Count} lỗi, chưa lưu:\n\n{string.Join("\n", errors.Take(15))}",
                "Chưa lưu được", MessageBoxButton.OK, MessageBoxImage.Warning);
            Status = $"Chưa lưu: {errors.Count} lỗi";
            return;
        }

        var changes = DescribeChanges(_main.Host.DeviceConfigs, list);
        var optionChanges = DescribeOptionChanges(_main.Host.Options, Options);
        changes.AddRange(optionChanges);
        if (changes.Count == 0)
        {
            Status = "Không có thay đổi";
            Dirty = false;
            return;
        }
        if (MessageBox.Show($"Lưu và áp dụng ngay {changes.Count} thay đổi?\n\n{string.Join("\n", changes.Take(20))}" +
                (changes.Count > 20 ? $"\n... và {changes.Count - 20} thay đổi khác" : ""),
                "Xác nhận lưu cài đặt", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        try
        {
            if (optionChanges.Count > 0)
            {
                JsonFile.Save(AppHost.SettingsPath, Options);
                // Áp dụng ngay các mục không cần khởi động lại
                _main.Host.Options.MachineName = Options.MachineName;
                _main.Host.Options.AutoLogoutMinutes = Options.AutoLogoutMinutes;
                _main.Host.Options.Dashboard = Options.Dashboard;
                _main.Host.Options.Level1Name = Options.Level1Name;
                _main.Host.Options.Level2Name = Options.Level2Name;
                _main.Host.Options.Level3Name = Options.Level3Name;
                _main.Host.Options.Level4Name = Options.Level4Name;
                _main.Host.Options.ApplyLevelNames();
                _main.RefreshLevelTexts();
            }
            await _main.Host.ApplyDevicesAsync(list.Select(d => d.Clone()).ToList());
            _main.BuildDevices();
            foreach (var c in changes) await _main.Host.Audit.LogAsync("Đổi cài đặt", c);
            Reload();
            Status = $"Đã lưu và áp dụng {changes.Count} thay đổi lúc {DateTime.Now:HH:mm:ss}";
            _main.RaiseMachineName();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Lỗi lưu cài đặt");
            Status = "Lỗi lưu: " + ex.Message;
        }
    }

    /// <summary>Mô tả thay đổi giữa cấu hình cũ và mới (để xác nhận và ghi nhật ký).</summary>
    internal static List<string> DescribeChanges(IReadOnlyList<DeviceConfig> oldList, IReadOnlyList<DeviceConfig> newList)
    {
        var changes = new List<string>();
        foreach (var o in oldList.Where(o => newList.All(n => n.Id != o.Id))) changes.Add($"Xóa PLC {o.Name} ({o.Id})");
        foreach (var n in newList)
        {
            var o = oldList.FirstOrDefault(x => x.Id == n.Id);
            if (o is null) { changes.Add($"Thêm PLC {n.Name} ({n.Id}, {n.Type} {n.IpAddress}:{n.Port})"); continue; }
            string p = $"[{n.Name}]";
            if (o.Name != n.Name) changes.Add($"{p} Đổi tên: {o.Name} → {n.Name}");
            if (o.Process != n.Process) changes.Add($"{p} Công đoạn: {o.Process} → {n.Process}");
            if (o.Enabled != n.Enabled) changes.Add($"{p} {(n.Enabled ? "Bật" : "Tắt")} truyền thông");
            if (o.Type != n.Type || o.IpAddress != n.IpAddress || o.Port != n.Port || o.TimeoutMs != n.TimeoutMs)
                changes.Add($"{p} Kết nối: {o.Type} {o.IpAddress}:{o.Port} ({o.TimeoutMs} ms) → {n.Type} {n.IpAddress}:{n.Port} ({n.TimeoutMs} ms)");
            foreach (var kind in Enum.GetValues<RangeKind>())
            {
                var a = o.GetRange(kind);
                var b = n.GetRange(kind);
                if (!string.Equals(a.Start, b.Start, StringComparison.OrdinalIgnoreCase) || a.Length != b.Length || a.IntervalMs != b.IntervalMs)
                    changes.Add($"{p} Dải {RangeMath.KindName(kind)}: {a.Start} ×{a.Length} ({a.IntervalMs} ms) → {b.Start} ×{b.Length} ({b.IntervalMs} ms)");
            }
            if (o.HeartbeatOffset != n.HeartbeatOffset) changes.Add($"{p} Heartbeat: +{o.HeartbeatOffset} → +{n.HeartbeatOffset}");
            if (o.PlcHeartbeatOffset != n.PlcHeartbeatOffset) changes.Add($"{p} Heartbeat PLC: +{o.PlcHeartbeatOffset} → +{n.PlcHeartbeatOffset}");

            if (System.Text.Json.JsonSerializer.Serialize(o.Tags) != System.Text.Json.JsonSerializer.Serialize(n.Tags))
                changes.Add(o.Tags.Count == n.Tags.Count
                    ? $"{p} Danh sách tag: sửa ({n.Tags.Count} tag)"
                    : $"{p} Danh sách tag: {o.Tags.Count} → {n.Tags.Count} tag");
        }
        return changes;
    }

    private static List<string> DescribeOptionChanges(ScadaOptions o, ScadaOptions n)
    {
        var c = new List<string>();
        if (o.MachineName != n.MachineName) c.Add($"Tên máy: {o.MachineName} → {n.MachineName}");
        if (o.AutoLogoutMinutes != n.AutoLogoutMinutes) c.Add($"Tự đăng xuất: {o.AutoLogoutMinutes} → {n.AutoLogoutMinutes} phút");
        string[] on = [o.Level1Name, o.Level2Name, o.Level3Name, o.Level4Name], nn = [n.Level1Name, n.Level2Name, n.Level3Name, n.Level4Name];
        for (int i = 0; i < 4; i++)
            if ((on[i] ?? "").Trim() != (nn[i] ?? "").Trim()) c.Add($"Tên Cấp {i + 1}: \"{on[i]}\" → \"{nn[i]}\"");
        if (o.DefaultLevel != n.DefaultLevel) c.Add($"Cấp mặc định: {Permissions.LevelName(o.DefaultLevel)} → {Permissions.LevelName(n.DefaultLevel)} (áp dụng khi khởi động lại)");
        return c;
    }
}

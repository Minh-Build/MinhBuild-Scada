using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

/// <summary>Một dòng alarm trong tab "Danh sách Alarm".</summary>
public sealed class AlarmRowViewModel(AlarmDefinition def, DeviceConfig config, Action changed) : ObservableObject
{
    public AlarmDefinition Definition => def;

    public int No
    {
        get => def.No;
        set
        {
            if (value == def.No) return;
            def.No = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Address));
            changed();
        }
    }

    public string Text
    {
        get => def.Text;
        set
        {
            if (value == def.Text) return;
            def.Text = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsEmpty));
            changed();
        }
    }

    public AlarmSeverity Severity
    {
        get => def.Severity;
        set
        {
            if (value == def.Severity) return;
            def.Severity = value;
            OnPropertyChanged();
            changed();
        }
    }

    public string Address => PlcAddress.TryParse(config.Alarm.Start, out var s) ? RangeMath.AlarmAddress(s, def.No) : "?";
    public bool IsEmpty => string.IsNullOrWhiteSpace(def.Text);
    public void RefreshAddress() => OnPropertyChanged(nameof(Address));
}

/// <summary>Xem trước địa chỉ tag: cũ → mới.</summary>
public sealed record PreviewRow(string Name, string Range, string Offset, string OldAddress, string NewAddress, bool Changed);

public sealed record Option<T>(T Value, string Text);

/// <summary>
/// Trang Cài đặt: Truyền thông (danh sách PLC), Vùng dữ liệu, Danh sách Alarm, Chung.
/// Sửa trên bản sao; bấm Lưu thì kiểm tra lỗi rồi áp dụng ngay. Cần quyền Kỹ thuật.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private DeviceConfig? _selected;
    private AlarmRowViewModel? _selectedAlarm;
    private string _errors = "";
    private string _status = "";
    private bool _dirty;
    private ScadaOptions _options = new();

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        AddDeviceCommand = new RelayCommand(AddDevice, () => CanEdit);
        RemoveDeviceCommand = new RelayCommand(RemoveDevice, () => CanEdit && Selected is not null);
        AddAlarmCommand = new RelayCommand(AddAlarm, () => CanEdit && Selected is not null);
        RemoveAlarmCommand = new RelayCommand(RemoveAlarm, () => CanEdit && SelectedAlarm is not null);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => CanEdit);
        RevertCommand = new RelayCommand(Reload);
        OpenConfigFolderCommand = new RelayCommand(() => DataViewModel.OpenFolder(AppHost.ConfigDir));
        Reload();
    }

    public ObservableCollection<DeviceConfig> Devices { get; } = [];
    public ObservableCollection<RangeRowViewModel> RangeRows { get; } = [];
    public ObservableCollection<AlarmRowViewModel> AlarmRows { get; } = [];
    public ObservableCollection<PreviewRow> Preview { get; } = [];

    public IReadOnlyList<string> PlcTypes => PlcFactory.Types;
    public IReadOnlyList<AlarmSeverity> Severities { get; } = Enum.GetValues<AlarmSeverity>();
    public IReadOnlyList<Option<UserLevel>> Levels { get; } =
        [new(UserLevel.Viewer, "Xem"), new(UserLevel.Operator, "Vận hành")];

    public RelayCommand AddDeviceCommand { get; }
    public RelayCommand RemoveDeviceCommand { get; }
    public RelayCommand AddAlarmCommand { get; }
    public RelayCommand RemoveAlarmCommand { get; }
    public AsyncRelayCommand SaveCommand { get; }
    public RelayCommand RevertCommand { get; }
    public RelayCommand OpenConfigFolderCommand { get; }

    public bool CanEdit => _main.Can(Permissions.EditAddress);
    public bool IsReadOnly => !CanEdit;
    public ScadaOptions Options { get => _options; private set => SetProperty(ref _options, value); }

    /// <summary>PLC đang sửa (tab Vùng dữ liệu, Alarm).</summary>
    public DeviceConfig? Selected
    {
        get => _selected;
        set
        {
            if (!SetProperty(ref _selected, value)) return;
            RebuildRows();
            RemoveDeviceCommand.NotifyCanExecuteChanged();
            AddAlarmCommand.NotifyCanExecuteChanged();
        }
    }

    public AlarmRowViewModel? SelectedAlarm
    {
        get => _selectedAlarm;
        set { if (SetProperty(ref _selectedAlarm, value)) RemoveAlarmCommand.NotifyCanExecuteChanged(); }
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

    public string AlarmSummary => Selected is null ? "" :
        $"{Selected.Alarms.Count} alarm · dải {Selected.Alarm.Start} ({Selected.Alarm.Length} alarm)";

    public string Errors { get => _errors; private set { if (SetProperty(ref _errors, value)) OnPropertyChanged(nameof(HasErrors)); } }
    public bool HasErrors => Errors.Length > 0;
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public bool Dirty { get => _dirty; private set => SetProperty(ref _dirty, value); }

    public void OnOpened()
    {
        if (!Dirty) Reload();
    }

    public void OnSessionChanged()
    {
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(IsReadOnly));
        AddDeviceCommand.NotifyCanExecuteChanged();
        RemoveDeviceCommand.NotifyCanExecuteChanged();
        AddAlarmCommand.NotifyCanExecuteChanged();
        RemoveAlarmCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Gọi khi người dùng sửa bất kỳ ô nào: kiểm tra lỗi và cập nhật xem trước.</summary>
    public void OnChanged()
    {
        Dirty = true;
        RefreshPreview();
        foreach (var a in AlarmRows) a.RefreshAddress();
        OnPropertyChanged(nameof(HeartbeatAddress));
        OnPropertyChanged(nameof(PlcHeartbeatAddress));
        OnPropertyChanged(nameof(AlarmSummary));
        Errors = string.Join("\n", DeviceValidator.ValidateAll(Devices.ToList()));
    }

    /// <summary>Chỉ kiểm tra lỗi lại (không đánh dấu có thay đổi).</summary>
    public void Revalidate() => Errors = string.Join("\n", DeviceValidator.ValidateAll(Devices.ToList()));

    private void Reload()
    {
        var selectedId = Selected?.Id ?? _main.SelectedDevice?.Id;
        Devices.Clear();
        foreach (var d in _main.Host.DeviceConfigs) Devices.Add(d.Clone());
        Options = JsonFile.Clone(_main.Host.Options);
        _selected = null;
        Selected = Devices.FirstOrDefault(d => d.Id == selectedId) ?? Devices.FirstOrDefault();
        Dirty = false;
        Errors = string.Join("\n", DeviceValidator.ValidateAll(Devices.ToList()));
        Status = "";
    }

    private void RebuildRows()
    {
        RangeRows.Clear();
        AlarmRows.Clear();
        if (Selected is { } cfg)
        {
            var current = _main.Host.DeviceConfigs.FirstOrDefault(d => d.Id == cfg.Id);
            foreach (var kind in Enum.GetValues<RangeKind>())
                RangeRows.Add(new RangeRowViewModel(cfg, kind, current?.GetRange(kind).Start, OnChanged));
            foreach (var a in cfg.Alarms.OrderBy(a => a.No))
                AlarmRows.Add(new AlarmRowViewModel(a, cfg, OnChanged));
        }
        OnPropertyChanged(nameof(HeartbeatOffset));
        OnPropertyChanged(nameof(HeartbeatAddress));
        OnPropertyChanged(nameof(PlcHeartbeatOffset));
        OnPropertyChanged(nameof(PlcHeartbeatAddress));
        OnPropertyChanged(nameof(AlarmSummary));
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

    private void AddDevice()
    {
        int n = 1;
        while (Devices.Any(d => d.Id.Equals($"PLC{n}", StringComparison.OrdinalIgnoreCase))) n++;
        // PLC mới: sao chép tag/alarm/dải của PLC đang chọn (máy giống nhau chỉ cần đổi IP)
        var template = Selected?.Clone() ?? DemoDevice.Create();
        template.Id = $"PLC{n}";
        template.Name = $"Trạm {n:00}";
        Devices.Add(template);
        Selected = template;
        OnChanged();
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
        Devices.Remove(Selected);
        Selected = Devices.FirstOrDefault();
        OnChanged();
    }

    // ---------------- Alarm ----------------

    private void AddAlarm()
    {
        if (Selected is not { } cfg) return;
        int no = 0;
        var used = cfg.Alarms.Select(a => a.No).ToHashSet();
        while (used.Contains(no)) no++;
        if (no >= cfg.Alarm.Length)
        {
            MessageBox.Show($"Dải Alarm đã đủ {cfg.Alarm.Length} alarm. Tăng độ dài dải Alarm trước.", "Hết chỗ",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var def = new AlarmDefinition { No = no, Text = "", Severity = AlarmSeverity.Error };
        cfg.Alarms.Add(def);
        var row = new AlarmRowViewModel(def, cfg, OnChanged);
        AlarmRows.Add(row);
        SelectedAlarm = row;
        OnChanged();
    }

    private void RemoveAlarm()
    {
        if (Selected is not { } cfg || SelectedAlarm is not { } row) return;
        var label = row.IsEmpty ? $"số {row.No}" : $"số {row.No} \"{row.Text}\"";
        if (MessageBox.Show($"Xóa alarm {label}?\n(Chỉ có hiệu lực khi bấm Lưu)", "Xóa alarm",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        cfg.Alarms.Remove(row.Definition);
        AlarmRows.Remove(row);
        SelectedAlarm = null;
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
        if (Options.TagLogIntervalSec is < 1 or > 86400) errors.Add("Chu kỳ lưu dữ liệu: 1 đến 86400 giây");
        Errors = string.Join("\n", errors);
        if (errors.Count > 0)
        {
            var empty = list.SelectMany(d => d.Alarms.Where(a => string.IsNullOrWhiteSpace(a.Text)).Select(a => $"{d.Name}: alarm số {a.No}")).ToList();
            var msg = empty.Count > 0
                ? $"Không cho phép để trống nội dung alarm:\n{string.Join("\n", empty.Take(10))}\n\n"
                : "";
            MessageBox.Show(msg + $"Có {errors.Count} lỗi, chưa lưu:\n\n{string.Join("\n", errors.Take(15))}",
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

            var oldAlarms = o.Alarms.ToDictionary(x => x.No);
            var newAlarms = n.Alarms.ToDictionary(x => x.No);
            foreach (var x in n.Alarms.Where(x => !oldAlarms.ContainsKey(x.No))) changes.Add($"{p} Thêm alarm {x.No}: {x.Text}");
            foreach (var x in o.Alarms.Where(x => !newAlarms.ContainsKey(x.No))) changes.Add($"{p} Xóa alarm {x.No}: {x.Text}");
            foreach (var x in n.Alarms)
                if (oldAlarms.TryGetValue(x.No, out var y) && (y.Text != x.Text || y.Severity != x.Severity))
                    changes.Add($"{p} Sửa alarm {x.No}: \"{y.Text}\" ({y.Severity}) → \"{x.Text}\" ({x.Severity})");
            if (o.Tags.Count != n.Tags.Count) changes.Add($"{p} Số tag: {o.Tags.Count} → {n.Tags.Count}");
        }
        return changes;
    }

    private static List<string> DescribeOptionChanges(ScadaOptions o, ScadaOptions n)
    {
        var c = new List<string>();
        if (o.MachineName != n.MachineName) c.Add($"Tên máy: {o.MachineName} → {n.MachineName}");
        if (o.AutoLogoutMinutes != n.AutoLogoutMinutes) c.Add($"Tự đăng xuất: {o.AutoLogoutMinutes} → {n.AutoLogoutMinutes} phút");
        if (o.TagLogIntervalSec != n.TagLogIntervalSec) c.Add($"Chu kỳ lưu dữ liệu: {o.TagLogIntervalSec} → {n.TagLogIntervalSec} s (áp dụng khi khởi động lại)");
        if (o.DefaultLevel != n.DefaultLevel) c.Add($"Cấp mặc định: {Permissions.LevelName(o.DefaultLevel)} → {Permissions.LevelName(n.DefaultLevel)} (áp dụng khi khởi động lại)");
        return c;
    }
}

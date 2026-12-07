using CommunityToolkit.Mvvm.ComponentModel;
using Scada.Core.Devices;
using Scada.Core.Tags;

namespace Scada.UI.ViewModels;

/// <summary>Thông tin một dải trên giao diện: địa chỉ, chu kỳ, thời gian đọc.</summary>
public sealed class RangeInfoViewModel : ObservableObject
{
    private readonly RangeState? _state;
    private string _readText = "";
    private bool _isGood;

    public RangeInfoViewModel(RangeKind kind, RangeState? state)
    {
        Kind = kind;
        _state = state;
    }

    public RangeKind Kind { get; }
    public string Title => RangeMath.KindName(Kind);
    public bool IsUsed => _state is { Length: > 0 };

    public string RangeText => _state is { Length: > 0 } s
        ? $"{s.Start} – {s.EndAddress}  ({s.Length} {RangeMath.LengthUnit(Kind)})"
        : "Không dùng";

    public string IntervalText => _state is null ? "" : $"Chu kỳ {_state.IntervalMs} ms";
    public string ReadText { get => _readText; private set => SetProperty(ref _readText, value); }
    public bool IsGood { get => _isGood; private set => SetProperty(ref _isGood, value); }

    public void Refresh()
    {
        if (_state is null || _state.Length == 0) return;
        IsGood = _state.IsGood;
        ReadText = _state.Error is { } err ? $"⚠ {err}"
            : _state.IsGood ? $"Đọc {_state.LastReadMs:0} ms lúc {_state.LastReadTime:HH:mm:ss}"
            : "Chưa đọc được";
    }
}

/// <summary>Trạng thái một alarm trong tab Alarm của trang Giám sát.</summary>
public sealed class AlarmStateViewModel(AlarmDefinition def, string address) : ObservableObject
{
    private bool _isOn;
    private bool _isGood;

    public int No => def.No;
    public string Address => address;
    public string Text => def.Text;
    public AlarmSeverity Severity => def.Severity;
    public string SeverityText => AlarmItem.SeverityName(def.Severity);
    public bool IsOn { get => _isOn; private set => SetProperty(ref _isOn, value); }
    public bool IsGood { get => _isGood; private set => SetProperty(ref _isGood, value); }
    public string StateText => !IsGood ? "---" : IsOn ? "ĐANG LỖI" : "Bình thường";

    public bool Matches(string filter) =>
        string.IsNullOrWhiteSpace(filter)
        || Text.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Address.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || No.ToString() == filter.Trim();

    public void Refresh(DeviceService device)
    {
        var bit = device.GetAlarmBit(def.No);
        bool changed = IsGood != bit.HasValue || IsOn != (bit ?? false);
        IsGood = bit.HasValue;
        IsOn = bit ?? false;
        if (changed) OnPropertyChanged(nameof(StateText));
    }
}

/// <summary>Một PLC trên giao diện: tag chia theo dải, alarm, trạng thái kết nối.</summary>
public sealed class DeviceItemViewModel : ObservableObject
{
    private bool _isConnected;
    private string _statusText = "Đang kết nối...";

    public DeviceItemViewModel(DeviceService service)
    {
        Service = service;
        var all = service.Tags.Select(t => new TagItemViewModel(t)).ToList();
        AllTags = all;
        ReadBits = all.Where(t => t.Range == RangeKind.ReadBit).OrderBy(t => t.Definition.Offset).ToList();
        WriteBits = all.Where(t => t.Range == RangeKind.WriteBit).OrderBy(t => t.Definition.Offset).ToList();
        ReadWords = all.Where(t => t.Range == RangeKind.ReadWord).OrderBy(t => t.Definition.Offset).ToList();
        WriteWords = all.Where(t => t.Range == RangeKind.WriteWord).OrderBy(t => t.Definition.Offset).ToList();
        Cards = all.Where(t => t.Definition.ShowOnDashboard && !t.IsWritable).ToList();
        Controls = all.Where(t => t.Definition.ShowOnDashboard && t.IsWritable && t.IsBool).ToList();

        service.Ranges.TryGetValue(RangeKind.Alarm, out var alarmRange);
        Alarms = service.Config.Alarms.OrderBy(a => a.No)
            .Select(a => new AlarmStateViewModel(a, alarmRange is null ? "" : RangeMath.AlarmAddress(alarmRange.Start, a.No)))
            .ToList();

        RangeInfos = Enum.GetValues<RangeKind>()
            .ToDictionary(k => k, k => new RangeInfoViewModel(k, service.Ranges.GetValueOrDefault(k)));
    }

    public DeviceService Service { get; }
    public string Id => Service.Id;
    public string Name => Service.Name;
    public string DisplayName => Service.Config.DisplayName;
    public bool Enabled => Service.Config.Enabled;
    public bool IsSimulator => Service.Config.IsSimulator;

    public IReadOnlyList<TagItemViewModel> AllTags { get; }
    public IReadOnlyList<TagItemViewModel> ReadBits { get; }
    public IReadOnlyList<TagItemViewModel> WriteBits { get; }
    public IReadOnlyList<TagItemViewModel> ReadWords { get; }
    public IReadOnlyList<TagItemViewModel> WriteWords { get; }
    public IReadOnlyList<TagItemViewModel> Cards { get; }
    public IReadOnlyList<TagItemViewModel> Controls { get; }
    public IReadOnlyList<AlarmStateViewModel> Alarms { get; }
    public IReadOnlyDictionary<RangeKind, RangeInfoViewModel> RangeInfos { get; }

    public bool IsConnected { get => _isConnected; private set => SetProperty(ref _isConnected, value); }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }

    public TagState? Find(string name) => Service.Find(name);

    /// <summary>Chỉ cập nhật trạng thái kết nối (cho PLC không đang xem).</summary>
    public void RefreshStatus()
    {
        IsConnected = Service.IsAlive;
        StatusText = !Enabled ? "Đã tắt"
            : IsConnected ? (Service.Warning is { } w ? $"⚠ {w}" : Service.PlcName)
            : $"Mất kết nối: {Service.LostReason}";
    }

    /// <summary>Cập nhật toàn bộ giá trị (cho PLC đang xem).</summary>
    public void Refresh()
    {
        RefreshStatus();
        foreach (var t in AllTags) t.Refresh();
        foreach (var a in Alarms) a.Refresh(Service);
        foreach (var r in RangeInfos.Values) r.Refresh();
    }
}

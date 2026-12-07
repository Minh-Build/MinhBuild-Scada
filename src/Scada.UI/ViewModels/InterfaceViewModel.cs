using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.Core.Devices;
using Scada.Core.Security;
using Scada.Core.Tags;
using Scada.UI.Services;
using Scada.UI.Views;

namespace Scada.UI.ViewModels;

/// <summary>Một địa chỉ trong khu INTERFACE (mỗi địa chỉ một dòng, tăng dần).</summary>
public sealed class InterfaceRowViewModel(int offset, string address, string comment, bool isBit) : ObservableObject
{
    private string _value = "";
    private bool _isOn;

    public int Offset { get; } = offset;
    public string Address { get; } = address;
    public string Comment { get; } = comment;
    public bool IsUsed => Comment.Length > 0;
    public string CommentText => IsUsed ? Comment : "—";
    public bool IsBit { get; } = isBit;
    public short Raw { get; private set; }

    public string Value { get => _value; private set => SetProperty(ref _value, value); }
    public bool IsOn { get => _isOn; private set => SetProperty(ref _isOn, value); }

    internal void SetBit(bool? on)
    {
        IsOn = on == true;
        Value = on is null ? "---" : on.Value ? "ON" : "OFF";
    }

    internal void SetWord(short? raw, string format)
    {
        Raw = raw ?? 0;
        Value = raw is null ? "---" : InterfaceViewModel.FormatWord(raw.Value, format);
    }
}

/// <summary>
/// Khu INTERFACE ở trang Chi tiết trạm: 4 tab PC_BIT / PC_WORD (PC ghi) và PLC_BIT / PLC_WORD (PLC gửi lên).
/// Hiện đủ cả dải theo cấu hình, giá trị DEC / HEX / STRING. Dải PC: bấm đúp để ghi (quyền Kỹ thuật).
/// </summary>
public sealed class InterfaceViewModel : ObservableObject
{
    public const string PcBit = "PC_BIT", PcWord = "PC_WORD", PlcBit = "PLC_BIT", PlcWord = "PLC_WORD";

    private readonly MainViewModel _main;
    private DeviceItemViewModel? _device;
    private string _tab = PcWord;
    private string _format = "DEC";
    private string _rangeText = "";

    public InterfaceViewModel(MainViewModel main)
    {
        _main = main;
        WriteCommand = new AsyncRelayCommand<InterfaceRowViewModel>(WriteAsync);
    }

    public ObservableCollection<InterfaceRowViewModel> Rows { get; } = [];

    /// <summary>Danh sách vừa dựng lại (đổi trạm / tab): giao diện cuộn về đầu.</summary>
    public event EventHandler? Rebuilt;
    public AsyncRelayCommand<InterfaceRowViewModel> WriteCommand { get; }

    /// <summary>Tab đang chọn (RadioButton bind 2 chiều qua PageKeyConverter).</summary>
    public string Tab
    {
        get => _tab;
        set
        {
            if (value is null || !SetProperty(ref _tab, value)) return;
            OnPropertyChanged(nameof(IsBitTab));
            OnPropertyChanged(nameof(IsWritableTab));
            OnPropertyChanged(nameof(DirectionText));
            Build();
        }
    }

    /// <summary>Kiểu hiển thị dải word: DEC / HEX / STRING.</summary>
    public string Format
    {
        get => _format;
        set { if (value is not null && SetProperty(ref _format, value)) Refresh(); }
    }

    public bool IsBitTab => Tab is PcBit or PlcBit;
    public bool IsWritableTab => Tab is PcBit or PcWord;
    public string DirectionText => Loc.T(IsWritableTab ? "If.DirPc" : "If.DirPlc");
    public string RangeText { get => _rangeText; private set => SetProperty(ref _rangeText, value); }

    private RangeKind Kind => Tab switch
    {
        PcBit => RangeKind.WriteBit,
        PcWord => RangeKind.WriteWord,
        PlcBit => RangeKind.ReadBit,
        _ => RangeKind.ReadWord,
    };

    public void SetDevice(DeviceItemViewModel? device)
    {
        _device = device;
        Build();
    }

    /// <summary>Dựng lại danh sách dòng khi đổi trạm / tab / cấu hình.</summary>
    public void Build()
    {
        Rows.Clear();
        RangeText = "";
        if (_device is null || !_device.Service.Ranges.TryGetValue(Kind, out var range) || range.Length == 0) return;

        var comments = Comments(_device.Service, Kind, range.Length);
        bool bit = RangeMath.IsBitRange(Kind);
        for (int i = 0; i < range.Length; i++)
            Rows.Add(new InterfaceRowViewModel(i, range.Start.Offset(i).ToString(), comments[i], bit));

        RangeText = $"{range.Start} – {range.EndAddress} · {range.Length} {(bit ? "bit" : "word")}";
        OnPropertyChanged(nameof(DirectionText));
        Refresh();
        Rebuilt?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Cập nhật giá trị (gọi mỗi 250 ms khi trang Chi tiết trạm đang mở).</summary>
    public void Refresh()
    {
        if (_device is null || !_device.Service.Ranges.TryGetValue(Kind, out var range)) return;
        bool good = range.IsGood;
        foreach (var row in Rows)
        {
            if (row.IsBit) row.SetBit(good ? range.GetBit(row.Offset) : null);
            else row.SetWord(good ? range.GetWord(row.Offset) : null, Format);
        }
    }

    public static string FormatWord(short raw, string format)
    {
        ushort u = unchecked((ushort)raw);
        return format switch
        {
            "HEX" => u.ToString("X4", CultureInfo.InvariantCulture) + "H",
            "STRING" => "\"" + Ch(u & 0xFF) + Ch(u >> 8) + "\"",
            _ => raw.ToString(CultureInfo.InvariantCulture),
        };
        static string Ch(int b) => b is >= 32 and < 127 ? ((char)b).ToString() : "·";
    }

    /// <summary>Đọc giá trị người dùng nhập theo kiểu đang hiển thị. Null = không hợp lệ.</summary>
    public static int? ParseWord(string text, string format)
    {
        text = text.Trim();
        switch (format)
        {
            case "HEX":
                if (text.EndsWith('H') || text.EndsWith('h')) text = text[..^1];
                if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
                return int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var h) && h is >= 0 and <= 0xFFFF ? h : null;
            case "STRING":
                if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
                if (text.Length > 2 || text.Any(c => c > 126)) return null;
                int lo = text.Length > 0 ? text[0] : 0, hi = text.Length > 1 ? text[1] : 0;
                return lo | (hi << 8);
            default:
                return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) && d is >= short.MinValue and <= ushort.MaxValue ? d : null;
        }
    }

    private async Task WriteAsync(InterfaceRowViewModel? row)
    {
        if (row is null || _device is null || !IsWritableTab) return;
        if (!_main.Demand(UserLevel.Engineer, "ghi trực tiếp vào PLC")) return;

        int value;
        string shown;
        if (row.IsBit)
        {
            value = row.IsOn ? 0 : 1;
            shown = value == 1 ? "ON" : "OFF";
        }
        else
        {
            var input = WriteValueWindow.Ask(row.Address, row.CommentText, row.Value, Format);
            if (input is null) return;
            if (ParseWord(input, Format) is not { } parsed)
            {
                MessageBox.Show(Loc.F("Wr.Invalid", Format), Loc.T("Wr.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            value = parsed;
            shown = FormatWord(unchecked((short)value), Format);
        }

        var ok = MessageBox.Show(Loc.F("Wr.Confirm", row.Address, shown, _device.DisplayName), Loc.T("Wr.Title"),
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;

        try
        {
            string old = row.Value;
            await _device.Service.WriteRawAsync(Kind, row.Offset, value);
            await _main.Host.Audit.LogAsync("Ghi INTERFACE", $"[{_device.Name}] {row.Address} ({row.CommentText}): {old} → {shown}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.F("Wr.Error", ex.Message), Loc.T("Wr.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Comment cho từng vị trí trong dải, lấy từ tag (tag nhiều word: mỗi word một dòng).</summary>
    private static string[] Comments(DeviceService device, RangeKind kind, int length)
    {
        var result = Enumerable.Repeat("", length).ToArray();
        var cfg = device.Config;
        if (kind == RangeKind.WriteWord && cfg.HeartbeatOffset is >= 0 && cfg.HeartbeatOffset < length)
            result[cfg.HeartbeatOffset] = "Heartbeat PC";

        foreach (var t in cfg.Tags.Where(t => t.Range == kind))
        {
            if (t.Offset < 0 || t.Offset >= length) continue;
            string unit = t.Unit.Length == 0 ? "" : t.Scale != 1
                ? $" [×{t.Scale.ToString(CultureInfo.InvariantCulture)} {t.Unit}]" : $" [{t.Unit}]";
            if (t.IsBitRange || t.Length == 1)
            {
                result[t.Offset] = t.DisplayName + unit;
                continue;
            }
            for (int k = 0; k < t.Length && t.Offset + k < length; k++)
            {
                result[t.Offset + k] = t.DataType == TagDataType.String
                    ? $"{t.DisplayName} [{k * 2 + 1}–{k * 2 + 2}]"
                    : $"{t.DisplayName} ({(k == 0 ? "L" : "H")}){(k == 0 ? unit : "")}";
            }
        }
        return result;
    }
}

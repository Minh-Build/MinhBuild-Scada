using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Scada.Core.Alarms;
using Scada.Core.Tags;
using Scada.UI.Services;

namespace Scada.UI.ViewModels;

/// <summary>Trạng thái máy trên thẻ trạm. Mỗi kênh một nghĩa: viền + chữ góc phải = trạng thái máy.</summary>
public enum StationState { Auto, Manual, Heavy, Lost }

/// <summary>Loại dòng thông báo ở đáy thẻ.</summary>
public enum StationMessageKind { Normal, Info, Light, Heavy, Lost }

/// <summary>
/// Một thẻ trạm ở trang Tổng quan (bản chốt): tiêu đề, model, trạng thái, chấm heartbeat,
/// 4 số liệu, hao hụt, dòng alarm/thông báo.
/// </summary>
public sealed class StationCardViewModel : ObservableObject
{
    private const int PulseMs = 450;

    private StationState _state = StationState.Lost;
    private StationMessageKind _messageKind = StationMessageKind.Lost;
    private string _stateText = "KHÔNG RÕ";
    private string _model = "";
    private string _inText = "---";
    private string _outText = "---";
    private string _cycleText = "---";
    private string _availabilityText = "---";
    private string _lossText = "---";
    private bool _lossHigh;
    private string _message = "Đang kết nối...";
    private bool _isAlive;
    private bool _pulse;
    private int _lightCount;
    private bool _blinkDim;
    private int _rank;
    private DateTime? _lostSince;

    public StationCardViewModel(DeviceItemViewModel device, int index)
    {
        Device = device;
        Index = index;
    }

    public DeviceItemViewModel Device { get; }
    public int Index { get; }
    public string Title => Device.Service.Config.DisplayName;

    public StationState State { get => _state; private set => SetProperty(ref _state, value); }
    public string StateText { get => _stateText; private set => SetProperty(ref _stateText, value); }
    public string Model { get => _model; private set => SetProperty(ref _model, value); }
    public string InText { get => _inText; private set => SetProperty(ref _inText, value); }
    public string OutText { get => _outText; private set => SetProperty(ref _outText, value); }
    public string CycleText { get => _cycleText; private set => SetProperty(ref _cycleText, value); }
    public string AvailabilityText { get => _availabilityText; private set => SetProperty(ref _availabilityText, value); }
    public string LossText { get => _lossText; private set => SetProperty(ref _lossText, value); }

    /// <summary>Hao hụt trên 3 %: tô đỏ.</summary>
    public bool LossHigh { get => _lossHigh; private set => SetProperty(ref _lossHigh, value); }
    public string Message { get => _message; private set => SetProperty(ref _message, value); }
    public StationMessageKind MessageKind { get => _messageKind; private set => SetProperty(ref _messageKind, value); }

    /// <summary>Kết nối còn sống (mạng thông + heartbeat PLC còn đổi). False → chấm xám, số liệu mờ.</summary>
    public bool IsAlive { get => _isAlive; private set => SetProperty(ref _isAlive, value); }

    /// <summary>Chấm sáng ngay sau mỗi nhịp heartbeat PLC (nháy theo nhịp thật của PLC).</summary>
    public bool Pulse { get => _pulse; private set => SetProperty(ref _pulse, value); }

    public int LightCount
    {
        get => _lightCount;
        private set { if (SetProperty(ref _lightCount, value)) OnPropertyChanged(nameof(HasLight)); }
    }
    public bool HasLight => LightCount > 0;

    /// <summary>Heavy alarm chưa xác nhận: viền nháy (pha tối).</summary>
    public bool BlinkDim { get => _blinkDim; private set => SetProperty(ref _blinkDim, value); }

    /// <summary>Thứ tự trên lưới: Heavy → mất kết nối → Light → bình thường.</summary>
    public int Rank { get => _rank; private set => SetProperty(ref _rank, value); }

    public void Refresh(IReadOnlyList<AlarmRecord> alarms, bool blinkPhase)
    {
        var service = Device.Service;
        var card = service.Config.Card;
        var now = DateTime.Now;

        bool alive = service.IsAlive;
        IsAlive = alive;
        Pulse = alive && (!service.UsesPlcHeartbeat || (now - service.LastBeatTime).TotalMilliseconds < PulseMs);
        if (alive) _lostSince = null;
        else _lostSince ??= now;

        // Số liệu (giữ giá trị cuối khi mất kết nối, giao diện làm mờ)
        var tagIn = Tag(card.InTag);
        var tagOut = Tag(card.OutTag);
        InText = Number(tagIn, "N0");
        OutText = Number(tagOut, "N0");
        CycleText = Tag(card.CycleTag) is { } ct && HasValue(ct) ? ct.Value.ToString("0.0", CultureInfo.InvariantCulture) + " s" : "---";
        AvailabilityText = Tag(card.AvailabilityTag) is { } av && HasValue(av) ? av.Value.ToString("0.0", CultureInfo.InvariantCulture) + " %" : "---";
        Model = Tag(card.ModelTag) is { } m && HasValue(m) ? m.Text : "";
        if (tagIn is not null && tagOut is not null && HasValue(tagIn) && HasValue(tagOut))
        {
            double loss = Math.Max(0, tagIn.Value - tagOut.Value);
            double pct = tagIn.Value > 0 ? loss / tagIn.Value * 100 : 0;
            LossText = $"{loss.ToString("N0", CultureInfo.InvariantCulture)} pcs ({pct.ToString("0.0", CultureInfo.InvariantCulture)} %)";
            LossHigh = pct > 3;
        }
        else
        {
            LossText = "---";
            LossHigh = false;
        }

        // Alarm của trạm này (bỏ alarm mất kết nối: đã thể hiện bằng trạng thái Lost)
        string connKey = $"{service.Id}/CONN", stopKey = $"{service.Id}/{SystemAlarms.PlcStopped}";
        var mine = alarms.Where(a => a.IsActive && a.Source == service.Name
            && !a.TagName.Equals(connKey, StringComparison.OrdinalIgnoreCase) && !a.TagName.Equals(stopKey, StringComparison.OrdinalIgnoreCase)).ToList();
        var heavy = mine.Where(a => a.Severity == AlarmSeverity.Error).OrderByDescending(a => a.TimeOn).FirstOrDefault();
        var light = mine.Where(a => a.Severity != AlarmSeverity.Error).OrderByDescending(a => a.TimeOn).ToList();
        LightCount = alive ? light.Count : 0; // mất kết nối: không biết alarm hiện tại
        bool auto = Tag(card.AutoTag)?.IsOn == true;

        if (!alive)
        {
            State = StationState.Lost;
            StateText = Loc.T("St.Unknown");
            MessageKind = StationMessageKind.Lost;
            var lostFor = now - (_lostSince ?? now);
            Message = service.LastAliveTime == default
                ? Loc.F("Msg.NotConnected", service.LostReason)
                : Loc.F("Msg.Lost", Duration(lostFor), service.LastAliveTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            Rank = 1;
        }
        else if (heavy is not null)
        {
            State = StationState.Heavy;
            StateText = Loc.T("St.Heavy");
            MessageKind = StationMessageKind.Heavy;
            string ack = heavy.IsAcked ? Loc.F("Msg.Acked", heavy.AckUser) : Loc.T("Msg.NotAcked");
            Message = $"{Code(heavy)} {heavy.Text} · {Duration(now - heavy.TimeOn)} · {ack}";
            Rank = 0;
        }
        else
        {
            State = auto ? StationState.Auto : StationState.Manual;
            StateText = Loc.T(auto ? "St.Auto" : "St.Manual");
            if (light.Count > 0)
            {
                var l = light[0];
                MessageKind = StationMessageKind.Light;
                Message = $"{Code(l)} {l.Text} · " + Loc.F("Msg.Since", l.TimeOn.ToString("HH:mm:ss", CultureInfo.InvariantCulture)) + (light.Count > 1 ? $" (+{light.Count - 1})" : "");
                Rank = 2;
            }
            else
            {
                MessageKind = auto ? StationMessageKind.Normal : StationMessageKind.Info;
                Message = Loc.T(auto ? "Msg.Normal" : "Msg.Manual");
                Rank = 3;
            }
        }

        BlinkDim = State == StationState.Heavy && heavy is { IsAcked: false } && blinkPhase;
    }

    // Địa chỉ INTERFACE hiện khi chỉ chuột (null = tag chưa gán → không hiện)
    public string? InAddress => Addr(Device.Service.Config.Card.InTag);
    public string? OutAddress => Addr(Device.Service.Config.Card.OutTag);
    public string? CycleAddress => Addr(Device.Service.Config.Card.CycleTag);
    public string? AvailabilityAddress => Addr(Device.Service.Config.Card.AvailabilityTag);
    public string? ModelAddress => Addr(Device.Service.Config.Card.ModelTag);
    public string? StateAddress => Addr(Device.Service.Config.Card.AutoTag);
    public string? LossAddress => Join(InAddress, OutAddress);
    public string? PosAddress => Join(Addr(Device.Service.Config.Card.PosXTag), Addr(Device.Service.Config.Card.PosYTag));

    private string? Addr(string name) => Tag(name)?.Address;

    private static string? Join(params string?[] parts)
    {
        var list = parts.Where(p => !string.IsNullOrEmpty(p)).ToList();
        return list.Count == 0 ? null : string.Join(", ", list);
    }

    private TagState? Tag(string name) => string.IsNullOrWhiteSpace(name) ? null : Device.Service.Find(name);

    /// <summary>Đã từng đọc được giá trị (giữ giá trị cuối khi mất kết nối).</summary>
    private static bool HasValue(TagState t) => t.IsGood || t.Timestamp != default;

    private static string Number(TagState? t, string format) =>
        t is not null && HasValue(t) ? t.Value.ToString(format, CultureInfo.InvariantCulture) : "---";

    private static string Code(AlarmRecord a)
    {
        int slash = a.TagName.LastIndexOf('/');
        return slash >= 0 ? a.TagName[(slash + 1)..] : a.TagName;
    }

    private static string Duration(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}" : $"00:{t.Minutes:00}:{t.Seconds:00}";
}

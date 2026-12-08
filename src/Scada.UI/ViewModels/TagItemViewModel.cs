using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Scada.Core.Devices;
using Scada.Core.Security;
using Scada.Core.Tags;

namespace Scada.UI.ViewModels;

/// <summary>Một tag trên giao diện. Refresh() được gọi định kỳ trên luồng giao diện.</summary>
public sealed class TagItemViewModel : ObservableObject
{
    private string _displayValue = "---";
    private bool _isOn;
    private bool _isGood;
    private string _timeText = "";

    public TagItemViewModel(TagState state) => State = state;

    public TagState State { get; }
    public TagDefinition Definition => State.Definition;
    public string Name => Definition.Name;
    public string Address => State.Address;
    public string OffsetText => "+" + Definition.Offset;
    public RangeKind Range => Definition.Range;
    public string DataType => Definition.DataType.ToString();
    public string Description => Definition.Description;
    public string DisplayName => Definition.DisplayName;
    public string Unit => Definition.Unit;
    public string Group => Definition.Group;
    public bool IsWritable => Definition.IsWritable;
    public bool IsBool => Definition.DataType == TagDataType.Bool;
    public bool IsToggle => Definition.ButtonMode == ButtonMode.Toggle;
    public string ButtonModeText => IsToggle ? "Bật/tắt" : "Nhấn nhả";

    /// <summary>Màu nút theo quy ước (Start / Stop / Reset / Normal). Nút bật/tắt dùng màu ON / OFF.</summary>
    public ButtonRole Role => Definition.ButtonRole != ButtonRole.Auto ? Definition.ButtonRole
        : Name.ToUpperInvariant() switch
        {
            "BTNSTART" => ButtonRole.Start,
            "BTNSTOP" => ButtonRole.Stop,
            "BTNRESET" => ButtonRole.Reset,
            _ => ButtonRole.Normal,
        };

    /// <summary>Chữ trên nút; nút bật/tắt thêm ● (ON) / ○ (OFF) để không chỉ dựa vào màu.</summary>
    public string ButtonText => IsToggle ? $"{DisplayName} {(IsOn ? "●" : "○")}" : DisplayName;

    private bool _canPress = true;

    /// <summary>Được bấm: trạm còn kết nối, PLC chạy và đủ quyền. Sai → nút mờ.</summary>
    public bool CanPress { get => _canPress; set => SetProperty(ref _canPress, value); }
    public string WriteLevelText => Permissions.LevelName(Definition.WriteLevel);

    public string LimitText
    {
        get
        {
            var min = Definition.Min?.ToString(CultureInfo.InvariantCulture);
            var max = Definition.Max?.ToString(CultureInfo.InvariantCulture);
            return min is null && max is null ? "" : $"{min ?? "…"} – {max ?? "…"}";
        }
    }

    public string DisplayValue { get => _displayValue; private set => SetProperty(ref _displayValue, value); }
    public bool IsOn
    {
        get => _isOn;
        private set { if (SetProperty(ref _isOn, value)) OnPropertyChanged(nameof(ButtonText)); }
    }
    public bool IsGood { get => _isGood; private set => SetProperty(ref _isGood, value); }
    public string TimeText { get => _timeText; private set => SetProperty(ref _timeText, value); }

    public bool Matches(string filter) =>
        string.IsNullOrWhiteSpace(filter)
        || Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Address.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Description.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Group.Contains(filter, StringComparison.OrdinalIgnoreCase);

    public void Refresh()
    {
        DisplayValue = State.DisplayValue;
        IsOn = State.IsOn;
        IsGood = State.IsGood;
        TimeText = State.IsGood ? State.Timestamp.ToString("HH:mm:ss.f") : "";
    }
}

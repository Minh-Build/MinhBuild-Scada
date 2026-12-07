using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Scada.UI.ViewModels;

/// <summary>Trang Giám sát PLC: tag chia theo dải Đọc/Ghi × Bit/Word, và Alarm.</summary>
public sealed class MonitorViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private string _filter = "";
    private TagItemViewModel? _selectedWord;
    private string _writeValue = "";
    private string _status = "";

    public MonitorViewModel(MainViewModel main)
    {
        _main = main;
        PressCommand = new AsyncRelayCommand<TagItemViewModel>(t => t is null || Device is null ? Task.CompletedTask : _main.PressAsync(Device, t));
        WriteWordCommand = new AsyncRelayCommand(WriteWordAsync, () => SelectedWord is not null);
    }

    public DeviceItemViewModel? Device => _main.SelectedDevice;

    public IReadOnlyList<TagItemViewModel> ReadBits => Filtered(Device?.ReadBits);
    public IReadOnlyList<TagItemViewModel> ReadWords => Filtered(Device?.ReadWords);
    public IReadOnlyList<TagItemViewModel> WriteBits => Filtered(Device?.WriteBits);
    public IReadOnlyList<TagItemViewModel> WriteWords => Filtered(Device?.WriteWords);
    public IReadOnlyList<AlarmStateViewModel> Alarms =>
        Device?.Alarms.Where(a => a.Matches(_filter)).ToList() ?? [];

    public RangeInfoViewModel? ReadBitInfo => Device?.RangeInfos[Core.Devices.RangeKind.ReadBit];
    public RangeInfoViewModel? ReadWordInfo => Device?.RangeInfos[Core.Devices.RangeKind.ReadWord];
    public RangeInfoViewModel? WriteBitInfo => Device?.RangeInfos[Core.Devices.RangeKind.WriteBit];
    public RangeInfoViewModel? WriteWordInfo => Device?.RangeInfos[Core.Devices.RangeKind.WriteWord];
    public RangeInfoViewModel? AlarmInfo => Device?.RangeInfos[Core.Devices.RangeKind.Alarm];

    public AsyncRelayCommand<TagItemViewModel> PressCommand { get; }
    public AsyncRelayCommand WriteWordCommand { get; }

    public string Filter
    {
        get => _filter;
        set { if (SetProperty(ref _filter, value)) RaiseLists(); }
    }

    public TagItemViewModel? SelectedWord
    {
        get => _selectedWord;
        set
        {
            if (!SetProperty(ref _selectedWord, value)) return;
            WriteValue = value?.IsGood == true ? value.DisplayValue : "";
            Status = value is null ? "" : $"Quyền ghi: {value.WriteLevelText}" + (value.LimitText.Length > 0 ? $"  ·  Giới hạn: {value.LimitText} {value.Unit}" : "");
            WriteWordCommand.NotifyCanExecuteChanged();
        }
    }

    public string WriteValue { get => _writeValue; set => SetProperty(ref _writeValue, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public void OnDeviceChanged()
    {
        SelectedWord = null;
        OnPropertyChanged(nameof(Device));
        OnPropertyChanged(nameof(ReadBitInfo));
        OnPropertyChanged(nameof(ReadWordInfo));
        OnPropertyChanged(nameof(WriteBitInfo));
        OnPropertyChanged(nameof(WriteWordInfo));
        OnPropertyChanged(nameof(AlarmInfo));
        RaiseLists();
    }

    private void RaiseLists()
    {
        OnPropertyChanged(nameof(ReadBits));
        OnPropertyChanged(nameof(ReadWords));
        OnPropertyChanged(nameof(WriteBits));
        OnPropertyChanged(nameof(WriteWords));
        OnPropertyChanged(nameof(Alarms));
    }

    private IReadOnlyList<TagItemViewModel> Filtered(IReadOnlyList<TagItemViewModel>? list) =>
        list is null ? [] : string.IsNullOrWhiteSpace(_filter) ? list : list.Where(t => t.Matches(_filter.Trim())).ToList();

    private async Task WriteWordAsync()
    {
        if (Device is null || SelectedWord is null) return;
        Status = await _main.WriteWordAsync(Device, SelectedWord, WriteValue);
    }
}

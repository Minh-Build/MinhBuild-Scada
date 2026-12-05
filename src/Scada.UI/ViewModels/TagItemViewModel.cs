using CommunityToolkit.Mvvm.ComponentModel;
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
    public string Address => Definition.Address;
    public string DataType => Definition.DataType.ToString();
    public string Description => Definition.Description;
    public string DisplayName => Definition.DisplayName;
    public string Unit => Definition.Unit;
    public string Group => Definition.Group;
    public bool Writable => Definition.Writable;
    public bool IsBool => Definition.DataType == TagDataType.Bool;

    public string DisplayValue { get => _displayValue; private set => SetProperty(ref _displayValue, value); }
    public bool IsOn { get => _isOn; private set => SetProperty(ref _isOn, value); }
    public bool IsGood { get => _isGood; private set => SetProperty(ref _isGood, value); }
    public string TimeText { get => _timeText; private set => SetProperty(ref _timeText, value); }

    public void Refresh()
    {
        DisplayValue = State.DisplayValue;
        IsOn = State.IsOn;
        IsGood = State.IsGood;
        TimeText = State.IsGood ? State.Timestamp.ToString("HH:mm:ss.f") : "";
    }
}

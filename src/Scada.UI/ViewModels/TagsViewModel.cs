using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.UI.Services;

namespace Scada.UI.ViewModels;

/// <summary>Trang Giám sát tag: bảng toàn bộ tag, lọc, ghi giá trị.</summary>
public sealed class TagsViewModel : ObservableObject
{
    private readonly AppHost _host;
    private string _filter = "";
    private TagItemViewModel? _selected;
    private string _writeValue = "";
    private string _status = "";

    public TagsViewModel(AppHost host, IReadOnlyList<TagItemViewModel> tags)
    {
        _host = host;
        View = CollectionViewSource.GetDefaultView(tags);
        View.Filter = o => o is TagItemViewModel t && Matches(t);
        WriteCommand = new AsyncRelayCommand(WriteAsync, () => Selected?.Writable == true);
        ConfigErrors = host.TagService.ConfigErrors.Count == 0
            ? ""
            : "Lỗi cấu hình tag: " + string.Join("; ", host.TagService.ConfigErrors);
        Count = tags.Count;
    }

    public ICollectionView View { get; }
    public AsyncRelayCommand WriteCommand { get; }
    public string ConfigErrors { get; }
    public bool HasConfigErrors => ConfigErrors.Length > 0;
    public int Count { get; }

    public string Filter
    {
        get => _filter;
        set { if (SetProperty(ref _filter, value)) View.Refresh(); }
    }

    public TagItemViewModel? Selected
    {
        get => _selected;
        set
        {
            if (!SetProperty(ref _selected, value)) return;
            WriteValue = value?.IsGood == true ? value.DisplayValue : "";
            Status = value is null ? "" : value.Writable ? "" : "Tag này chỉ đọc";
            WriteCommand.NotifyCanExecuteChanged();
        }
    }

    public string WriteValue { get => _writeValue; set => SetProperty(ref _writeValue, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    private bool Matches(TagItemViewModel t)
    {
        if (string.IsNullOrWhiteSpace(_filter)) return true;
        var f = _filter.Trim();
        return t.Name.Contains(f, StringComparison.OrdinalIgnoreCase)
            || t.Address.Contains(f, StringComparison.OrdinalIgnoreCase)
            || t.Description.Contains(f, StringComparison.OrdinalIgnoreCase)
            || t.Group.Contains(f, StringComparison.OrdinalIgnoreCase);
    }

    private async Task WriteAsync()
    {
        var tag = Selected;
        if (tag is null) return;

        if (!TryParseValue(WriteValue, tag.IsBool, out double value))
        {
            Status = tag.IsBool ? "Nhập 1/0 hoặc ON/OFF" : "Giá trị không phải số";
            return;
        }

        var confirm = MessageBox.Show(
            $"Ghi giá trị {WriteValue} vào tag '{tag.DisplayName}' ({tag.Address})?",
            "Xác nhận ghi PLC", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            await _host.TagService.WriteAsync(tag.Name, value);
            Status = $"Đã ghi {tag.Name} = {WriteValue}";
        }
        catch (Exception ex)
        {
            Status = "Lỗi: " + ex.Message;
        }
    }

    private static bool TryParseValue(string text, bool isBool, out double value)
    {
        text = text.Trim();
        if (isBool)
        {
            switch (text.ToUpperInvariant())
            {
                case "1" or "ON" or "TRUE": value = 1; return true;
                case "0" or "OFF" or "FALSE": value = 0; return true;
                default: value = 0; return false;
            }
        }
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
    }
}

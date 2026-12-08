using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Scada.Core.Alarms;
using Scada.Core.Devices;
using Scada.Core.Plc;
using Scada.Core.Security;
using Scada.Core.Tags;
using Scada.Data;
using Scada.UI.Views;

namespace Scada.UI.ViewModels;

/// <summary>Một dòng trong bảng Danh sách Alarm (chỉ xem). IsSystem = alarm hệ thống SYS-xx / PC-xx.</summary>
public sealed class AlarmDefRow(AlarmDefinition def, string address, bool active, bool isSystem)
{
    public AlarmDefinition Definition => def;
    public string Code => def.Code;
    public string Address => address;
    public string Text => def.Text;
    public AlarmSeverity Severity => def.Severity;
    public string SeverityText => AlarmDefinition.SeverityName(def.Severity);
    public bool IsHeavy => def.Severity == AlarmSeverity.Error;
    public string GuideText => AlarmImportPlanner.GuideText(def.Steps.Count);
    public bool HasGuide => def.Steps.Count > 0;
    public bool IsActive => active;
    public bool IsSystem => isSystem;
}

public sealed record NumberedLine(int No, string Text);

/// <summary>Mục trong ô "Trạm": một trạm PLC, hoặc "Máy tính SCADA" (Config = null, chỉ có alarm hệ thống PC-xx).</summary>
public sealed record StationOption(string Id, string DisplayName, DeviceConfig? Config)
{
    public bool IsPc => Config is null;
}

/// <summary>
/// Tab "Danh sách Alarm" của trang Alarm: xem danh sách theo trạm, hướng dẫn xử lý, xuất/nhập Excel.
/// Mã, Bit, Nội dung, Mức độ chỉ đổi qua Excel. Hướng dẫn sửa được trực tiếp (Cấp 2 trở lên).
/// Alarm hệ thống nằm đầu bảng: không xóa, không đổi mã / nội dung, chỉ sửa hướng dẫn.
/// </summary>
public sealed class AlarmCatalogViewModel : ObservableObject
{
    private const string ExcelFilter = "Excel (*.xlsx)|*.xlsx";
    private readonly MainViewModel _main;
    private StationOption? _station;
    private AlarmDefRow? _selected;
    private string _search = "";
    private string _severityFilter = "Tất cả";
    private bool _isEditing;
    private string _causesText = "";
    private string _stepsText = "";
    private string _status = "";

    public AlarmCatalogViewModel(MainViewModel main)
    {
        _main = main;
        ExportCommand = new AsyncRelayCommand(ExportAsync, () => Station is not null);
        ImportCommand = new AsyncRelayCommand(ImportAsync, () => Station is not null && CanImport);
        EditCommand = new RelayCommand(StartEdit, () => Selected is not null && CanEditGuide && !IsEditing);
        SaveCommand = new AsyncRelayCommand(SaveGuideAsync, () => IsEditing);
        CancelCommand = new RelayCommand(CancelEdit, () => IsEditing);
        SetFilterCommand = new RelayCommand<string>(f => SeverityFilter = f ?? "Tất cả");
    }

    public ObservableCollection<StationOption> Stations { get; } = [];
    public ObservableCollection<AlarmDefRow> Rows { get; } = [];
    public ObservableCollection<string> Causes { get; } = [];
    public ObservableCollection<NumberedLine> Steps { get; } = [];

    public AsyncRelayCommand ExportCommand { get; }
    public AsyncRelayCommand ImportCommand { get; }
    public RelayCommand EditCommand { get; }
    public AsyncRelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand<string> SetFilterCommand { get; }

    public bool CanImport => _main.Can(Permissions.EditAlarms);
    public bool CanEditGuide => _main.Can(Permissions.EditAlarms);

    public StationOption? Station
    {
        get => _station;
        set
        {
            if (!SetProperty(ref _station, value)) return;
            CancelEdit();
            RebuildRows(keepCode: null);
            ExportCommand.NotifyCanExecuteChanged();
            ImportCommand.NotifyCanExecuteChanged();
        }
    }

    public string Search
    {
        get => _search;
        set { if (SetProperty(ref _search, value ?? "")) RebuildRows(Selected?.Code); }
    }

    public string SeverityFilter
    {
        get => _severityFilter;
        set
        {
            if (!SetProperty(ref _severityFilter, value)) return;
            OnPropertyChanged(nameof(FilterAll));
            OnPropertyChanged(nameof(FilterHeavy));
            OnPropertyChanged(nameof(FilterLight));
            RebuildRows(Selected?.Code);
        }
    }

    public bool FilterAll => SeverityFilter == "Tất cả";
    public bool FilterHeavy => SeverityFilter == "Heavy";
    public bool FilterLight => SeverityFilter == "Light";

    public AlarmDefRow? Selected
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            CancelEdit();                                   // đổi alarm khi chưa lưu = hủy thay đổi
            _selected = value;
            OnPropertyChanged();
            RefreshDetail();
        }
    }

    public bool IsEditing
    {
        get => _isEditing;
        private set
        {
            if (!SetProperty(ref _isEditing, value)) return;
            OnPropertyChanged(nameof(IsViewing));
            OnPropertyChanged(nameof(ShowNoGuide));
            EditCommand.NotifyCanExecuteChanged();
            SaveCommand.NotifyCanExecuteChanged();
            CancelCommand.NotifyCanExecuteChanged();
        }
    }

    public bool IsViewing => !IsEditing;
    public string CausesText { get => _causesText; set => SetProperty(ref _causesText, value ?? ""); }
    public string StepsText { get => _stepsText; set => SetProperty(ref _stepsText, value ?? ""); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public bool HasSelection => Selected is not null;
    public bool HasGuide => Selected?.Definition.HasGuide == true;
    public bool NoGuide => Selected is not null && !HasGuide;
    public bool ShowNoGuide => NoGuide && !IsEditing;
    public bool HasCauses => Causes.Count > 0;
    public bool HasSteps => Steps.Count > 0;
    public bool SelectedIsSystem => Selected?.IsSystem == true;
    public string EditButtonText => HasGuide ? "Sửa hướng dẫn" : "Thêm hướng dẫn";
    public string StationLabel => Station?.DisplayName ?? "";
    public string SelectedStateText => Selected is null ? "" : Selected.IsActive ? "Đang xảy ra" : "";

    public string CountText => Station?.Config is { } c ? $"{c.Alarms.Count} / {c.Alarm.Length} alarm đã khai báo" : "";

    public string EditedText
    {
        get
        {
            if (Selected?.Definition is not { GuideEditedAt: { } at } d) return "";
            var via = d.GuideEditedVia == "Excel" ? "nhập Excel" : "trên SCADA";
            return $"Sửa lần cuối: {d.GuideEditedBy} · {at:dd'/'MM'/'yyyy HH:mm} ({via})";
        }
    }

    /// <summary>Mở trang Alarm / cấu hình vừa áp dụng: nạp lại danh sách trạm.</summary>
    public void Reload()
    {
        var id = Station?.Id;
        var code = Selected?.Code;
        CancelEdit();
        Stations.Clear();
        foreach (var d in _main.Host.DeviceConfigs) Stations.Add(new StationOption(d.Id, d.DisplayName, d));
        Stations.Add(new StationOption(SystemAlarms.PcScope, SystemAlarms.PcSourceName, null));
        _station = Stations.FirstOrDefault(s => s.Id == id)
                   ?? Stations.FirstOrDefault(s => s.Config?.Enabled == true) ?? Stations.FirstOrDefault();
        OnPropertyChanged(nameof(Station));
        RebuildRows(code);
        ExportCommand.NotifyCanExecuteChanged();
        ImportCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Rời trang Alarm: sửa dở chưa lưu thì bỏ.</summary>
    public void OnLeaving() => CancelEdit();

    public void OnSessionChanged()
    {
        if (!CanEditGuide) CancelEdit();
        OnPropertyChanged(nameof(CanImport));
        OnPropertyChanged(nameof(CanEditGuide));
        ImportCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Cập nhật dấu "đang xảy ra" (gọi theo chu kỳ làm mới của trang Alarm).</summary>
    public void RefreshActive()
    {
        if (Station is null || IsEditing) return;
        var active = ActiveKeys(Station.Id);
        if (Rows.Any(r => r.IsActive != active.Contains(RowKey(Station.Id, r)))) RebuildRows(Selected?.Code);
    }

    private static string RowKey(string scopeId, AlarmDefRow r) =>
        r.IsSystem ? SystemAlarms.Key(scopeId, r.Code) : $"{scopeId}/A{r.Definition.No}";

    private HashSet<string> ActiveKeys(string scopeId)
    {
        var prefix = scopeId + "/";
        return _main.Host.AlarmService.GetCurrent()
            .Where(r => r.IsActive && r.TagName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(r => r.TagName).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private bool PassFilter(AlarmDefinition a)
    {
        if (FilterHeavy && a.Severity != AlarmSeverity.Error) return false;
        if (FilterLight && a.Severity == AlarmSeverity.Error) return false;
        var q = Search.Trim();
        return q.Length == 0 || a.Code.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Text.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private void RebuildRows(string? keepCode)
    {
        CancelEdit();
        Rows.Clear();
        if (Station is { } st)
        {
            var active = ActiveKeys(st.Id);
            string sysAddress = st.Config is { } cfg ? $"{cfg.IpAddress}:{cfg.Port}" : "—";
            foreach (var g in _main.Host.SystemGuides.Get(st.Id).Where(PassFilter))
                Rows.Add(new AlarmDefRow(g, sysAddress, active.Contains(SystemAlarms.Key(st.Id, g.Code)), true));
            if (st.Config is { } c)
            {
                PlcAddress.TryParse(c.Alarm.Start, out var start);
                foreach (var a in c.Alarms.OrderBy(a => a.No).Where(PassFilter))
                    Rows.Add(new AlarmDefRow(a, RangeMath.AlarmAddress(start, a.No), active.Contains($"{st.Id}/A{a.No}"), false));
            }
        }
        _selected = Rows.FirstOrDefault(r => keepCode is not null && r.Code == keepCode)
                    ?? Rows.FirstOrDefault(r => !r.IsSystem) ?? Rows.FirstOrDefault();
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(StationLabel));
        RefreshDetail();
    }

    private void RefreshDetail()
    {
        Causes.Clear();
        Steps.Clear();
        if (Selected?.Definition is { } d)
        {
            foreach (var c in d.Causes) Causes.Add(c);
            for (int i = 0; i < d.Steps.Count; i++) Steps.Add(new NumberedLine(i + 1, d.Steps[i]));
        }
        foreach (var name in new[] { nameof(HasSelection), nameof(HasGuide), nameof(NoGuide), nameof(ShowNoGuide), nameof(HasCauses),
                     nameof(HasSteps), nameof(SelectedIsSystem), nameof(EditButtonText), nameof(EditedText), nameof(SelectedStateText) })
            OnPropertyChanged(name);
        EditCommand.NotifyCanExecuteChanged();
    }

    // ---------------- Sửa hướng dẫn trực tiếp ----------------

    private void StartEdit()
    {
        if (Selected?.Definition is not { } d || !_main.Demand(Permissions.EditAlarms, "sửa hướng dẫn xử lý")) return;
        CausesText = string.Join(Environment.NewLine, d.Causes);
        StepsText = string.Join(Environment.NewLine, d.Steps);
        IsEditing = true;
    }

    private void CancelEdit()
    {
        if (!IsEditing) return;
        IsEditing = false;
        CausesText = "";
        StepsText = "";
    }

    private async Task SaveGuideAsync()
    {
        if (Station is not { } st || Selected is not { } row) return;
        if (!_main.Demand(Permissions.EditAlarms, "sửa hướng dẫn xử lý")) return;
        var d = row.Definition;

        var causes = AlarmDefinition.SplitLines(CausesText);
        var steps = AlarmDefinition.SplitLines(StepsText);
        if (causes.SequenceEqual(d.Causes) && steps.SequenceEqual(d.Steps)) { CancelEdit(); return; }

        try
        {
            if (row.IsSystem)
            {
                var g = d.Clone();
                g.Causes = causes;
                g.Steps = steps;
                g.GuideEditedBy = _main.Users.CurrentName;
                g.GuideEditedAt = DateTime.Now;
                g.GuideEditedVia = "SCADA";
                _main.Host.SystemGuides.Set(st.Id, [g]);
            }
            else
            {
                var all = _main.Host.DeviceConfigs.Select(c => c.Clone()).ToList();
                var target = all.First(c => c.Id == st.Id).Alarms.First(a => a.No == d.No && a.Code == d.Code);
                target.Causes = causes;
                target.Steps = steps;
                target.GuideEditedBy = _main.Users.CurrentName;
                target.GuideEditedAt = DateTime.Now;
                target.GuideEditedVia = "SCADA";
                await _main.Host.SaveDevicesAsync(all);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Chưa lưu được", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        await _main.Host.Audit.LogAsync("Sửa hướng dẫn alarm",
            $"[{st.DisplayName}] {Label(d)}: {d.Causes.Count} nguyên nhân / {d.Steps.Count} bước → {causes.Count} / {steps.Count}");
        IsEditing = false;
        Reload();
    }

    // ---------------- Excel ----------------

    private async Task ExportAsync()
    {
        if (Station is not { } st || !_main.Demand(Permissions.ExportExcel, "xuất Excel")) return;
        var dlg = new SaveFileDialog { Filter = ExcelFilter, FileName = $"Alarm_{st.Id}_{DateTime.Now:yyyy-MM-dd}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        var user = st.Config?.Alarms ?? [];
        var sys = _main.Host.SystemGuides.Get(st.Id);
        try
        {
            await Task.Run(() => AlarmListExcel.Export(dlg.FileName, st.Id, st.DisplayName, user, sys));
            Status = $"Đã xuất {user.Count + sys.Count} alarm → {dlg.FileName}";
            await _main.Host.Audit.LogAsync("Xuất danh sách Alarm", $"[{st.DisplayName}] {user.Count + sys.Count} alarm → {Path.GetFileName(dlg.FileName)}");
        }
        catch (IOException ex)
        {
            MessageBox.Show(ex.Message, "Không xuất được", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task ImportAsync()
    {
        if (Station is not { } st || !_main.Demand(Permissions.EditAlarms, "nhập danh sách Alarm")) return;
        CancelEdit();
        var dlg = new OpenFileDialog { Filter = ExcelFilter, Title = $"Chọn file danh sách Alarm của {st.DisplayName}" };
        if (dlg.ShowDialog() != true) return;

        AlarmFile file;
        try
        {
            file = await Task.Run(() => AlarmListExcel.Read(dlg.FileName));
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Không đọc được file", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // Thời điểm thay đổi = lúc nhấn nhập.
        var importTime = DateTime.Now;
        var plan = AlarmImportPlanner.Plan(st.Id, st.Config?.Alarm.Length ?? 0, st.Config?.Alarms ?? [],
            _main.Host.SystemGuides.Get(st.Id), file, _main.Users.CurrentName, importTime);
        var window = new AlarmImportWindow(plan, Path.GetFileName(dlg.FileName)) { Owner = Application.Current.MainWindow };
        if (window.ShowDialog() != true || !plan.CanApply) return;

        try
        {
            if (plan.SystemUpdates.Count > 0) _main.Host.SystemGuides.Set(st.Id, plan.SystemUpdates);
            if (plan.HasUserChanges && st.Config is not null)
            {
                var all = _main.Host.DeviceConfigs.Select(c => c.Id == st.Id ? WithAlarms(c, plan.Result) : c.Clone()).ToList();
                await _main.Host.ApplyDevicesAsync(all);
                _main.BuildDevices();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Chưa áp dụng được", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var detail = $"[{st.DisplayName}] {Path.GetFileName(dlg.FileName)}: Thêm {plan.Count(AlarmChangeKind.Add)}, " +
                     $"Sửa {plan.Count(AlarmChangeKind.Edit)}, Xóa {plan.Count(AlarmChangeKind.Delete)}";
        foreach (var c in plan.Changes.Take(30)) detail += $"\n{c.KindText} {c.Code} bit {c.Bit}: {c.Text}";
        await _main.Host.Audit.LogAsync("Nhập danh sách Alarm từ Excel", detail);
        Reload();
        Status = $"Đã áp dụng: Thêm {plan.Count(AlarmChangeKind.Add)}, Sửa {plan.Count(AlarmChangeKind.Edit)}, Xóa {plan.Count(AlarmChangeKind.Delete)}";
    }

    private static DeviceConfig WithAlarms(DeviceConfig c, List<AlarmDefinition> alarms)
    {
        var copy = c.Clone();
        copy.Alarms = alarms.Select(a => a.Clone()).ToList();
        return copy;
    }

    private static string Label(AlarmDefinition d) => d.Code.Length > 0 ? d.Code : $"bit {d.No}";
}

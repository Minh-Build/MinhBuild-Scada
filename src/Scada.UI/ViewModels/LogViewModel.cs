using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.UI.Services;

namespace Scada.UI.ViewModels;

/// <summary>Trang Log: các sự kiện gần nhất (đầy đủ trong thư mục logs).</summary>
public sealed class LogViewModel : ObservableObject
{
    private const int MaxLines = 1000;
    private readonly AppHost _host;
    private long _lastSeq;

    public LogViewModel(AppHost host)
    {
        _host = host;
        OpenLogFolderCommand = new RelayCommand(() => DataViewModel.OpenFolder(_host.LogDir));
        ClearCommand = new RelayCommand(() => Lines.Clear());
    }

    public ObservableCollection<LogLine> Lines { get; } = [];
    public RelayCommand OpenLogFolderCommand { get; }
    public RelayCommand ClearCommand { get; }

    public void Refresh()
    {
        if (_host.LogSink.LastSeq == _lastSeq) return;
        foreach (var line in _host.LogSink.GetAfter(_lastSeq))
        {
            _lastSeq = line.Seq;
            // Thao tác người dùng đã có ở Tài khoản & Nhật ký → không lặp lại ở đây (file log vẫn giữ)
            if (line.Text.StartsWith(AuditService.LogPrefix, StringComparison.Ordinal)) continue;
            Lines.Add(line);
        }
        while (Lines.Count > MaxLines) Lines.RemoveAt(0);
    }
}

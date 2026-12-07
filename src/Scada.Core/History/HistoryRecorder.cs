using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Scada.Core.Devices;

namespace Scada.Core.History;

/// <summary>Định kỳ lưu giá trị các tag có LogHistory = true của mọi PLC (tên: "PLC1.CountOK").</summary>
public sealed class HistoryRecorder : IAsyncDisposable
{
    private readonly Func<IEnumerable<DeviceService>> _devices;
    private readonly IHistoryStore _store;
    private readonly TimeSpan _interval;
    private readonly ILogger _log;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public HistoryRecorder(Func<IEnumerable<DeviceService>> devices, IHistoryStore store, int intervalSec, ILogger<HistoryRecorder>? log = null)
    {
        _devices = devices;
        _store = store;
        _interval = TimeSpan.FromSeconds(Math.Max(1, intervalSec));
        _log = (ILogger?)log ?? NullLogger.Instance;
    }

    public void Start()
    {
        if (_loop is not null) return;
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => RunAsync(_cts.Token));
    }

    public async Task RecordNowAsync()
    {
        var values = _devices()
            .SelectMany(d => d.Tags
                .Where(t => t.Definition.LogHistory && t.IsGood)
                .Select(t => ($"{d.Id}.{t.Definition.Name}", t.Value)))
            .ToList();
        if (values.Count > 0)
            await _store.SaveTagSnapshotAsync(DateTime.Now, values).ConfigureAwait(false);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_interval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                try { await RecordNowAsync().ConfigureAwait(false); }
                catch (Exception ex) { _log.LogError(ex, "Lỗi lưu lịch sử tag"); }
            }
        }
        catch (OperationCanceledException) { }
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is null || _loop is null) return;
        await _cts.CancelAsync().ConfigureAwait(false);
        await _loop.ConfigureAwait(false);
        _cts.Dispose();
        _cts = null;
        _loop = null;
    }
}

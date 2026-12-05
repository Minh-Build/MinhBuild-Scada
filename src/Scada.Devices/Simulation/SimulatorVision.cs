using Scada.Core.Vision;

namespace Scada.Devices.Simulation;

/// <summary>Vision mô phỏng: trả OK/NG ngẫu nhiên. Thay bằng camera thật khi đã chốt hãng.</summary>
public sealed class SimulatorVision(double okRate = 0.95) : IVisionDevice
{
    private readonly Random _random = new();
    private string _job = "DEFAULT";

    public string Name => "Vision mô phỏng";
    public bool IsConnected { get; private set; }

    public Task ConnectAsync(CancellationToken ct) { IsConnected = true; return Task.CompletedTask; }
    public Task DisconnectAsync() { IsConnected = false; return Task.CompletedTask; }

    public async Task<VisionResult> TriggerAsync(CancellationToken ct)
    {
        if (!IsConnected) throw new InvalidOperationException("Chưa kết nối vision");
        await Task.Delay(50, ct).ConfigureAwait(false);
        bool ok = _random.NextDouble() < okRate;
        var values = new Dictionary<string, double>
        {
            ["X"] = Math.Round(_random.NextDouble() * 0.2 - 0.1, 3),
            ["Y"] = Math.Round(_random.NextDouble() * 0.2 - 0.1, 3),
            ["Angle"] = Math.Round(_random.NextDouble() * 2 - 1, 2),
        };
        return new VisionResult(ok, values, null, DateTime.Now, $"Job {_job}");
    }

    public Task LoadJobAsync(string jobName, CancellationToken ct) { _job = jobName; return Task.CompletedTask; }

    public ValueTask DisposeAsync() { IsConnected = false; return ValueTask.CompletedTask; }
}

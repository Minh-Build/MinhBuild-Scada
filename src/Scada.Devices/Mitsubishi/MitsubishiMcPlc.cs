using System.Net.Sockets;
using Scada.Core.Plc;

namespace Scada.Devices.Mitsubishi;

/// <summary>
/// PLC Mitsubishi qua Ethernet, MC Protocol 3E binary (TCP).
/// Trong GX Works cần mở port: "Communication Data Code = Binary", giao thức TCP, "Enable online change".
/// </summary>
public sealed class MitsubishiMcPlc(string ipAddress, int port, int timeoutMs = 2000) : IPlc
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private TcpClient? _client;
    private NetworkStream? _stream;

    public string Name => $"Mitsubishi MC {ipAddress}:{port}";
    public bool IsConnected => _client?.Connected == true && _stream is not null;

    public async Task ConnectAsync(CancellationToken ct)
    {
        await DisconnectAsync().ConfigureAwait(false);
        var client = new TcpClient { NoDelay = true };
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try
        {
            await client.ConnectAsync(ipAddress, port, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            client.Dispose();
            throw new TimeoutException($"Không kết nối được PLC {ipAddress}:{port} (quá {timeoutMs} ms)");
        }
        catch
        {
            client.Dispose();
            throw;
        }
        _client = client;
        _stream = client.GetStream();
    }

    public Task DisconnectAsync()
    {
        _stream?.Dispose();
        _client?.Dispose();
        _stream = null;
        _client = null;
        return Task.CompletedTask;
    }

    public async Task<short[]> ReadWordsAsync(PlcAddress start, int count, CancellationToken ct)
    {
        var data = await ExchangeAsync(McFrame3E.BuildReadRequest(start, count, bitUnit: false), ct).ConfigureAwait(false);
        return McFrame3E.DecodeWords(data, count);
    }

    public async Task<bool[]> ReadBitsAsync(PlcAddress start, int count, CancellationToken ct)
    {
        var data = await ExchangeAsync(McFrame3E.BuildReadRequest(start, count, bitUnit: true), ct).ConfigureAwait(false);
        return McFrame3E.DecodeBits(data, count);
    }

    public Task WriteWordsAsync(PlcAddress start, IReadOnlyList<short> values, CancellationToken ct) =>
        ExchangeAsync(McFrame3E.BuildWriteWordsRequest(start, values), ct);

    public Task WriteBitsAsync(PlcAddress start, IReadOnlyList<bool> values, CancellationToken ct) =>
        ExchangeAsync(McFrame3E.BuildWriteBitsRequest(start, values), ct);

    /// <summary>Đọc tên loại CPU bằng lệnh SLMP 0101 (ví dụ "R02CPU").</summary>
    public async Task<string> ReadCpuTypeAsync(CancellationToken ct)
    {
        var data = await ExchangeAsync(McFrame3E.BuildReadTypeNameRequest(), ct).ConfigureAwait(false);
        return McFrame3E.DecodeTypeName(data);
    }

    private async Task<byte[]> ExchangeAsync(byte[] request, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var stream = _stream ?? throw new InvalidOperationException("Chưa kết nối PLC");
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);
            try
            {
                await stream.WriteAsync(request, cts.Token).ConfigureAwait(false);
                var header = new byte[McFrame3E.ResponseHeaderLength];
                await stream.ReadExactlyAsync(header, cts.Token).ConfigureAwait(false);
                var body = new byte[McFrame3E.GetBodyLength(header)];
                await stream.ReadExactlyAsync(body, cts.Token).ConfigureAwait(false);
                return McFrame3E.ParseResponseBody(body);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                await DisconnectAsync().ConfigureAwait(false);
                throw new TimeoutException($"PLC không phản hồi (quá {timeoutMs} ms)");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync().ConfigureAwait(false);
        _gate.Dispose();
    }
}

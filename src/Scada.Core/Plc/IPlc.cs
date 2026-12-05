namespace Scada.Core.Plc;

/// <summary>
/// Giao tiếp chung với mọi loại PLC. Mỗi hãng (Mitsubishi, Keyence, Omron...) và bản mô phỏng
/// đều cài đặt interface này, nên phần còn lại của phần mềm không phụ thuộc hãng PLC.
/// </summary>
public interface IPlc : IAsyncDisposable
{
    string Name { get; }
    bool IsConnected { get; }

    Task ConnectAsync(CancellationToken ct);
    Task DisconnectAsync();

    Task<short[]> ReadWordsAsync(PlcAddress start, int count, CancellationToken ct);
    Task<bool[]> ReadBitsAsync(PlcAddress start, int count, CancellationToken ct);
    Task WriteWordsAsync(PlcAddress start, IReadOnlyList<short> values, CancellationToken ct);
    Task WriteBitsAsync(PlcAddress start, IReadOnlyList<bool> values, CancellationToken ct);
}

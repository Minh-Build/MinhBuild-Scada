using Scada.Core.Devices;
using Scada.Core.Plc;

namespace Scada.Devices.Simulation;

/// <summary>
/// PLC mô phỏng trong bộ nhớ: dùng để chạy thử và kiểm thử khi không có PLC thật.
/// Khi bật demo, nó giả lập một máy sản xuất đơn giản (xem DemoDevice).
/// </summary>
public sealed class SimulatorPlc : IPlc
{
    private const int Size = 65536;
    private readonly object _lock = new();
    private readonly Dictionary<PlcDeviceType, short[]> _words = new();
    private readonly Dictionary<PlcDeviceType, bool[]> _bits = new();
    private readonly DemoMachine? _demo;
    private Timer? _timer;
    private bool _connected;

    /// <param name="demoConfig">Cấu hình PLC để chạy máy demo theo đúng dải địa chỉ. Null = không chạy demo.</param>
    public SimulatorPlc(DeviceConfig? demoConfig = null)
    {
        foreach (var device in Enum.GetValues<PlcDeviceType>())
        {
            if (new PlcAddress(device, 0).IsBitDevice) _bits[device] = new bool[Size];
            else _words[device] = new short[Size];
        }
        if (demoConfig is not null) _demo = new DemoMachine(this, demoConfig);
    }

    public string Name => "PLC mô phỏng";
    public bool IsConnected => _connected;

    /// <summary>Đặt true để giả lập mất kết nối (dùng khi kiểm thử).</summary>
    public bool SimulateFault { get; set; }

    public Task ConnectAsync(CancellationToken ct)
    {
        if (SimulateFault) throw new IOException("Mô phỏng: không kết nối được PLC");
        _connected = true;
        if (_demo is not null && _timer is null)
            _timer = new Timer(_ => _demo.Tick(0.2), null, 200, 200);
        return Task.CompletedTask;
    }

    public Task DisconnectAsync()
    {
        _connected = false;
        return Task.CompletedTask;
    }

    public Task<short[]> ReadWordsAsync(PlcAddress start, int count, CancellationToken ct)
    {
        EnsureReady();
        var result = new short[count];
        lock (_lock)
        {
            if (start.IsBitDevice)
            {
                // Đọc vùng bit theo word: 16 bit/word
                var bits = _bits[start.Device];
                for (int w = 0; w < count; w++)
                {
                    int value = 0;
                    for (int b = 0; b < 16; b++)
                        if (bits[Index(start.Number + w * 16 + b)]) value |= 1 << b;
                    result[w] = unchecked((short)value);
                }
            }
            else
            {
                var words = _words[start.Device];
                for (int i = 0; i < count; i++) result[i] = words[Index(start.Number + i)];
            }
        }
        return Task.FromResult(result);
    }

    public Task<bool[]> ReadBitsAsync(PlcAddress start, int count, CancellationToken ct)
    {
        EnsureReady();
        if (!start.IsBitDevice) throw new NotSupportedException($"Không đọc bit trên vùng word {start}");
        var result = new bool[count];
        lock (_lock)
        {
            var bits = _bits[start.Device];
            for (int i = 0; i < count; i++) result[i] = bits[Index(start.Number + i)];
        }
        return Task.FromResult(result);
    }

    public Task WriteWordsAsync(PlcAddress start, IReadOnlyList<short> values, CancellationToken ct)
    {
        EnsureReady();
        if (start.IsBitDevice) throw new NotSupportedException($"Không ghi word vào vùng bit {start}");
        lock (_lock)
        {
            var words = _words[start.Device];
            for (int i = 0; i < values.Count; i++) words[Index(start.Number + i)] = values[i];
        }
        return Task.CompletedTask;
    }

    public Task WriteBitsAsync(PlcAddress start, IReadOnlyList<bool> values, CancellationToken ct)
    {
        EnsureReady();
        if (!start.IsBitDevice) throw new NotSupportedException($"Không ghi bit vào vùng word {start}");
        lock (_lock)
        {
            var bits = _bits[start.Device];
            for (int i = 0; i < values.Count; i++) bits[Index(start.Number + i)] = values[i];
        }
        return Task.CompletedTask;
    }

    // ---- Truy cập trực tiếp (cho demo và kiểm thử) ----

    public bool GetBit(string address) { lock (_lock) { var a = PlcAddress.Parse(address); return _bits[a.Device][Index(a.Number)]; } }
    public void SetBit(string address, bool value) { lock (_lock) { var a = PlcAddress.Parse(address); _bits[a.Device][Index(a.Number)] = value; } }
    public short GetWord(string address) { lock (_lock) { var a = PlcAddress.Parse(address); return _words[a.Device][Index(a.Number)]; } }
    public void SetWord(string address, short value) { lock (_lock) { var a = PlcAddress.Parse(address); _words[a.Device][Index(a.Number)] = value; } }

    /// <summary>Đặt 1 bit trong word (ví dụ W200.5).</summary>
    public void SetWordBit(string address, int bit, bool value)
    {
        lock (_lock)
        {
            var a = PlcAddress.Parse(address);
            ref short w = ref _words[a.Device][Index(a.Number)];
            w = unchecked((short)(value ? (ushort)w | (1 << bit) : (ushort)w & ~(1 << bit)));
        }
    }

    public float GetFloat(string address)
    {
        lock (_lock)
        {
            var a = PlcAddress.Parse(address);
            var w = _words[a.Device];
            return BitConverter.Int32BitsToSingle((ushort)w[Index(a.Number)] | (w[Index(a.Number + 1)] << 16));
        }
    }

    public void SetFloat(string address, float value)
    {
        lock (_lock)
        {
            var a = PlcAddress.Parse(address);
            int bits = BitConverter.SingleToInt32Bits(value);
            _words[a.Device][Index(a.Number)] = (short)(bits & 0xFFFF);
            _words[a.Device][Index(a.Number + 1)] = (short)(bits >> 16);
        }
    }

    private void EnsureReady()
    {
        if (SimulateFault)
        {
            _connected = false;
            throw new IOException("Mô phỏng: mất kết nối PLC");
        }
        if (!_connected) throw new InvalidOperationException("Chưa kết nối PLC");
    }

    private static int Index(int number)
    {
        if (number < 0 || number >= Size) throw new ArgumentOutOfRangeException(nameof(number), $"Địa chỉ {number} ngoài phạm vi mô phỏng");
        return number;
    }

    public ValueTask DisposeAsync()
    {
        _timer?.Dispose();
        _timer = null;
        _connected = false;
        return ValueTask.CompletedTask;
    }
}

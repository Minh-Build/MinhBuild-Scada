using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using Scada.Core.Devices;
using Scada.Core.Plc;
using Scada.Devices.Mitsubishi;

namespace Scada.UI.ViewModels;

/// <summary>Kết quả nút Kiểm tra kết nối.</summary>
public enum ConnectionTestState { None, Running, Ok, Fail }

/// <summary>
/// Một trạm trong trang Cài đặt → Truyền thông (danh sách bên trái + form bên phải).
/// Sửa thẳng vào bản sao cấu hình; mỗi lần sửa gọi <c>changed</c> để kiểm tra lỗi và liệt kê thay đổi.
/// </summary>
public sealed class StationEditViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly Func<string, bool?> _alive;
    private readonly string[] _octets = ["", "", "", ""];
    private string _portText;
    private bool? _isAlive;
    private ConnectionTestState _testState;
    private string _testTitle = "Chưa kiểm tra";
    private string _testDetail = "Nhập IP, Port rồi bấm Kiểm tra kết nối. Chỉ đọc, không ghi xuống PLC.";

    public StationEditViewModel(DeviceConfig config, Action changed, Func<string, bool?> alive)
    {
        Config = config;
        _changed = changed;
        _alive = alive;
        var parts = (config.IpAddress ?? "").Split('.');
        for (int i = 0; i < 4; i++) _octets[i] = i < parts.Length ? parts[i] : "";
        _portText = config.Port.ToString();
        RefreshStatus();
    }

    public DeviceConfig Config { get; }
    public string Id => Config.Id;

    public string Name
    {
        get => Config.Name;
        set { if (Set(Config.Name, value?.Trim() ?? "", v => Config.Name = v)) OnPropertyChanged(nameof(DisplayName)); }
    }

    public string Process
    {
        get => Config.Process;
        set { if (Set(Config.Process, value?.Trim() ?? "", v => Config.Process = v)) OnPropertyChanged(nameof(DisplayName)); }
    }

    public bool Enabled
    {
        get => Config.Enabled;
        set
        {
            if (Config.Enabled == value) return;
            Config.Enabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(UseText));
            RefreshStatus();
            _changed();
        }
    }

    public string DisplayName => Config.DisplayName;
    public string UseText => Config.Enabled ? "Đang dùng" : "Không dùng";

    /// <summary>Trạm mô phỏng nội bộ (cấu hình cũ): không có IP.</summary>
    public bool IsSimulator => Config.IsSimulator;
    public string Endpoint => Config.IsSimulator ? "Mô phỏng nội bộ" : $"{Config.IpAddress}:{Config.Port}";

    // ---------- IP 4 ô ----------
    public string Ip1 { get => _octets[0]; set => SetOctet(0, value); }
    public string Ip2 { get => _octets[1]; set => SetOctet(1, value); }
    public string Ip3 { get => _octets[2]; set => SetOctet(2, value); }
    public string Ip4 { get => _octets[3]; set => SetOctet(3, value); }
    public bool Ip1Bad => OctetBad(0);
    public bool Ip2Bad => OctetBad(1);
    public bool Ip3Bad => OctetBad(2);
    public bool Ip4Bad => OctetBad(3);

    public string IpMessage =>
        Config.IsSimulator || DeviceValidator.IsValidIPv4(Config.IpAddress) ? ""
        : Enumerable.Range(0, 4).Any(OctetBad) ? "Mỗi ô là một số từ 0 đến 255." : "IP không hợp lệ.";

    public string PortText
    {
        get => _portText;
        set
        {
            value = (value ?? "").Trim();
            if (_portText == value) return;
            _portText = value;
            Config.Port = int.TryParse(value, out var p) ? p : -1;   // -1: validator báo lỗi
            OnPropertyChanged();
            AfterConnectionEdit();
        }
    }

    public int TimeoutMs
    {
        get => Config.TimeoutMs;
        set { if (Config.TimeoutMs != value) { Config.TimeoutMs = value; OnPropertyChanged(); _changed(); } }
    }

    public int ReconnectDelayMs
    {
        get => Config.ReconnectDelayMs;
        set { if (Config.ReconnectDelayMs != value) { Config.ReconnectDelayMs = value; OnPropertyChanged(); _changed(); } }
    }

    // ---------- Trạng thái kết nối đang chạy ----------
    public bool IsAlive => _isAlive == true;
    public string StatusText => !Config.Enabled || _isAlive is null ? "" : _isAlive.Value ? "Đang kết nối" : "Mất kết nối";

    public void RefreshStatus()
    {
        var v = Config.Enabled ? _alive(Config.Id) : null;
        if (v == _isAlive) return;
        _isAlive = v;
        OnPropertyChanged(nameof(IsAlive));
        OnPropertyChanged(nameof(StatusText));
    }

    // ---------- Kiểm tra kết nối ----------
    public ConnectionTestState TestState { get => _testState; private set => SetProperty(ref _testState, value); }
    public string TestTitle { get => _testTitle; private set => SetProperty(ref _testTitle, value); }
    public string TestDetail { get => _testDetail; private set => SetProperty(ref _testDetail, value); }

    /// <summary>Mở kết nối tới IP:Port đang nhập, đọc tên CPU và 1 word dải Đọc Word. Không ghi gì xuống PLC.</summary>
    public async Task TestAsync()
    {
        if (Config.IsSimulator)
        {
            SetTest(ConnectionTestState.Ok, "Kết nối thành công", "Mô phỏng nội bộ, không cần PLC.");
            return;
        }
        if (!DeviceValidator.IsValidIPv4(Config.IpAddress) || Config.Port is < 1 or > 65535)
        {
            SetTest(ConnectionTestState.Fail, "Kết nối không thành công", "IP hoặc Port không hợp lệ. Sửa rồi bấm lại.");
            return;
        }
        string ip = Config.IpAddress.Trim();
        int port = Config.Port;
        int timeout = Math.Clamp(Config.TimeoutMs, 500, 10000);
        SetTest(ConnectionTestState.Running, "Đang kiểm tra…", $"{ip}:{port}");
        var sw = Stopwatch.StartNew();
        try
        {
            await using var plc = new MitsubishiMcPlc(ip, port, timeout);
            using var cts = new CancellationTokenSource(timeout * 3);
            await plc.ConnectAsync(cts.Token);
            string cpu;
            try { cpu = await plc.ReadCpuTypeAsync(cts.Token); }
            catch (McProtocolException) { cpu = "không đọc được tên"; }
            if (PlcAddress.TryParse(Config.ReadWord.Start, out var rw))
                await plc.ReadWordsAsync(rw, 1, cts.Token);
            sw.Stop();
            SetTest(ConnectionTestState.Ok, "Kết nối thành công",
                $"{ip}:{port} · CPU {cpu} · {sw.ElapsedMilliseconds} ms · lúc {DateTime.Now:HH:mm:ss}");
        }
        catch (Exception ex)
        {
            SetTest(ConnectionTestState.Fail, "Kết nối không thành công",
                $"{ip}:{port} — {ex.Message}. Kiểm tra dây mạng, PLC đã bật, IP/Port giống GX Works3.");
        }
    }

    public void ClearTest() =>
        SetTest(ConnectionTestState.None, "Chưa kiểm tra", "Nhập IP, Port rồi bấm Kiểm tra kết nối. Chỉ đọc, không ghi xuống PLC.");

    private void SetTest(ConnectionTestState state, string title, string detail)
    {
        TestState = state;
        TestTitle = title;
        TestDetail = detail;
    }

    // ---------- Nội bộ ----------
    private bool Set(string current, string value, Action<string> apply, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (current == value) return false;
        apply(value);
        OnPropertyChanged(name);
        _changed();
        return true;
    }

    private void SetOctet(int i, string? value)
    {
        value = new string((value ?? "").Where(char.IsAsciiDigit).Take(3).ToArray());
        if (_octets[i] == value) return;
        _octets[i] = value;
        Config.IpAddress = string.Join('.', _octets);
        OnPropertyChanged($"Ip{i + 1}");
        OnPropertyChanged($"Ip{i + 1}Bad");
        AfterConnectionEdit();
    }

    private bool OctetBad(int i)
    {
        var o = _octets[i];
        return o.Length == 0 || (o.Length > 1 && o[0] == '0') || !int.TryParse(o, out var n) || n > 255;
    }

    private void AfterConnectionEdit()
    {
        OnPropertyChanged(nameof(Endpoint));
        OnPropertyChanged(nameof(IpMessage));
        ClearTest();
        _changed();
    }

    /// <summary>Gọi khi giao diện cần cập nhật tất cả (sau khi đổi trạm).</summary>
    public void RaiseAll() => OnPropertyChanged(string.Empty);
}

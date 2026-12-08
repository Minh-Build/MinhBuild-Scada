using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Scada.Core.Alarms;
using Serilog;

namespace Scada.UI.Services;

/// <summary>
/// Giám sát máy tính SCADA mỗi 5 giây và bật / tắt alarm hệ thống PC-01..PC-07
/// (ổ đĩa, lưu dữ liệu, giờ hệ thống, CPU / RAM, card mạng nối PLC). PC-04, PC-08 do AppHost báo.
/// </summary>
public sealed class PcMonitor : IDisposable
{
    private const long GB = 1024L * 1024 * 1024;
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan OverloadDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ClockJump = TimeSpan.FromMinutes(2);

    private readonly AppHost _host;
    private Timer? _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private DateTime _clockBase = DateTime.UtcNow;
    private DateTime? _overloadSince;
    private bool _overloadOn;
    private (ulong Idle, ulong Total)? _lastCpu;
    private int _busy;

    public PcMonitor(AppHost host) => _host = host;

    public void Start() => _timer = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(3), Period);

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void Tick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            CheckDisk();
            CheckStorage();
            CheckClock();
            CheckOverload();
            CheckNetwork();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Lỗi giám sát máy tính");
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    private AlarmService Alarms => _host.AlarmService;

    // PC-01 / PC-02: ổ chứa thư mục dữ liệu
    private void CheckDisk()
    {
        var root = Path.GetPathRoot(Path.GetFullPath(_host.DataDir));
        if (string.IsNullOrEmpty(root)) return;
        var drive = new DriveInfo(root);
        if (!drive.IsReady) return;
        long free = drive.AvailableFreeSpace;
        double pct = drive.TotalSize > 0 ? 100.0 * free / drive.TotalSize : 100;
        bool full = free < 1 * GB;
        bool low = !full && (pct < 10 || free < 5 * GB);
        string info = $"ổ {root.TrimEnd('\\')} còn {free / (double)GB:0.0} GB ({pct:0}%)";
        Alarms.SetPc(SystemAlarms.DiskFull, full, "Ổ đĩa dữ liệu đầy: " + info);
        Alarms.SetPc(SystemAlarms.DiskLow, low, "Ổ đĩa dữ liệu sắp đầy: " + info);
    }

    // PC-03: lần ghi cơ sở dữ liệu gần nhất lỗi
    private void CheckStorage()
    {
        var error = _host.HistoryStore.WriteError;
        Alarms.SetPc(SystemAlarms.StorageError, error is not null, "Lỗi lưu dữ liệu: " + error);
    }

    // PC-05: giờ hệ thống nhảy so với đồng hồ nội bộ
    private void CheckClock()
    {
        var expected = _clockBase + _clock.Elapsed;
        var diff = DateTime.UtcNow - expected;
        if (diff.Duration() < ClockJump) return;
        Alarms.SetPc(SystemAlarms.ClockChanged, true,
            $"Giờ máy tính bị chỉnh {(diff > TimeSpan.Zero ? "+" : "-")}{diff.Duration():hh\\:mm\\:ss}", pulse: true);
        _clockBase = DateTime.UtcNow;
        _clock.Restart();
    }

    // PC-06: CPU hoặc RAM trên 90% liên tục 1 phút; tắt khi cả hai dưới 85%
    private void CheckOverload()
    {
        double cpu = CpuPercent(), ram = RamPercent();
        if (cpu < 0 || ram < 0) return;
        bool high = cpu > 90 || ram > 90;
        var now = DateTime.Now;
        if (high)
        {
            _overloadSince ??= now;
            if (!_overloadOn && now - _overloadSince >= OverloadDelay)
            {
                _overloadOn = true;
                Alarms.SetPc(SystemAlarms.Overload, true, $"Máy tính quá tải: CPU {cpu:0}% · RAM {ram:0}%");
            }
        }
        else
        {
            _overloadSince = null;
            if (_overloadOn && cpu < 85 && ram < 85)
            {
                _overloadOn = false;
                Alarms.SetPc(SystemAlarms.Overload, false);
            }
        }
    }

    // PC-07: trạm PLC (không mô phỏng, không 127.x) không có card mạng đang chạy cùng dải IP
    private void CheckNetwork()
    {
        var targets = _host.DeviceConfigs
            .Where(d => d.Enabled && !d.IsSimulator && IPAddress.TryParse(d.IpAddress, out var ip) && !IPAddress.IsLoopback(ip))
            .Select(d => (d.Name, Ip: IPAddress.Parse(d.IpAddress))).ToList();
        if (targets.Count == 0)
        {
            Alarms.SetPc(SystemAlarms.NetworkDown, false);
            return;
        }
        var nets = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork)
            .ToList();
        var missing = targets.Where(t => !nets.Any(u => SameSubnet(u.Address, u.IPv4Mask, t.Ip))).ToList();
        Alarms.SetPc(SystemAlarms.NetworkDown, missing.Count > 0,
            "Mất kết nối mạng máy tính: không có card mạng cùng dải với " + string.Join(", ", missing.Select(m => $"{m.Name} ({m.Ip})")));
    }

    private static bool SameSubnet(IPAddress a, IPAddress mask, IPAddress b)
    {
        var x = a.GetAddressBytes();
        var m = mask.GetAddressBytes();
        var y = b.GetAddressBytes();
        if (x.Length != 4 || m.Length != 4 || y.Length != 4) return false;
        for (int i = 0; i < 4; i++)
            if ((x[i] & m[i]) != (y[i] & m[i])) return false;
        return true;
    }

    // ----- CPU / RAM (Windows API) -----

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime { public uint Low, High; public readonly ulong Value => ((ulong)High << 32) | Low; }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

    private double CpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return -1;
        ulong total = kernel.Value + user.Value; // kernel đã gồm idle
        var last = _lastCpu;
        _lastCpu = (idle.Value, total);
        if (last is not { } l || total <= l.Total) return -1;
        double busy = 1.0 - (double)(idle.Value - l.Idle) / (total - l.Total);
        return Math.Clamp(busy * 100, 0, 100);
    }

    private static double RamPercent()
    {
        var s = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref s) ? s.MemoryLoad : -1;
    }
}

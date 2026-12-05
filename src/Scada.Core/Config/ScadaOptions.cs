namespace Scada.Core.Config;

/// <summary>Cấu hình chung, lưu trong config/appsettings.json.</summary>
public sealed class ScadaOptions
{
    public string MachineName { get; set; } = "MÁY 01";

    /// <summary>Chu kỳ đọc PLC (ms).</summary>
    public int PollIntervalMs { get; set; } = 200;

    /// <summary>Chu kỳ lưu giá trị tag (có LogHistory = true) vào cơ sở dữ liệu (giây).</summary>
    public int TagLogIntervalSec { get; set; } = 10;

    public string DataFolder { get; set; } = "data";
    public string LogFolder { get; set; } = "logs";
    public int LogRetentionDays { get; set; } = 30;
    public int DataRetentionDays { get; set; } = 365;

    public PlcOptions Plc { get; set; } = new();
    public DashboardOptions Dashboard { get; set; } = new();
}

public sealed class PlcOptions
{
    /// <summary>True: chạy với PLC mô phỏng, không cần PLC thật.</summary>
    public bool UseSimulator { get; set; } = true;

    /// <summary>Loại PLC. Hiện hỗ trợ: MitsubishiMC (MC Protocol / SLMP 3E binary, TCP).</summary>
    public string Type { get; set; } = "MitsubishiMC";

    public string IpAddress { get; set; } = "192.168.1.10";
    public int Port { get; set; } = 5000;
    public int TimeoutMs { get; set; } = 2000;
    public int ReconnectDelayMs { get; set; } = 3000;

    /// <summary>True cho FX5/iQ-F (X/Y đánh số bát phân). False cho Q/R series (hex).</summary>
    public bool XYOctal { get; set; }

    /// <summary>Địa chỉ PC ghi nhịp tim (tăng mỗi chu kỳ). Để trống để tắt.</summary>
    public string HeartbeatAddress { get; set; } = "D1000";
    public int HeartbeatIntervalMs { get; set; } = 1000;
}

public sealed class DashboardOptions
{
    /// <summary>Tên tag báo máy đang chạy.</summary>
    public string RunningTag { get; set; } = "Running";
    public string CountOkTag { get; set; } = "CountOK";
    public string CountNgTag { get; set; } = "CountNG";
}

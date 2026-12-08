using Scada.Core.Devices;
using Scada.Core.Plc;
using Scada.Core.Tags;

namespace Scada.Devices.Simulation;

/// <summary>
/// Giả lập một trạm theo bản đồ chuẩn (StationTemplate) để chạy thử khi chưa có PLC.
/// Tìm tag theo TÊN và tính địa chỉ từ dải, nên vẫn chạy đúng khi người dùng đổi địa chỉ đầu dải.
/// Làm giống chương trình PLC mẫu: heartbeat W0 tăng mỗi giây, bộ đếm vào/ra, CT, tỉ lệ vận hành, model.
/// </summary>
internal sealed class DemoMachine
{
    private readonly SimulatorPlc _plc;
    private readonly DeviceConfig _cfg;
    private readonly Random _random = new();
    private readonly object _lock = new();
    private double _cycleElapsed;
    private double _beatElapsed;
    private double _totalSec;
    private double _runSec;
    private int _cycles;
    private readonly Dictionary<string, bool> _prevButtons = [];
    private double _pressureDipLeft;
    private double _servoFaultLeft;
    private double _materialLowLeft;

    public DemoMachine(SimulatorPlc plc, DeviceConfig cfg)
    {
        _plc = plc;
        _cfg = cfg;
        SetBit("Running", true);
        SetBit("AutoMode", true);
        SetBit("AutoSelect", true);
        SetWord("CycleTime", 123);
        SetWord("CycleTimeStd", 120);
        SetString("Model", "14-ABCDEFGHIKMNOP");
        SetWord("Frequency", 20);
        SetWord("Power", 85);
        SetWord("AirPressure", 62);
        SetBit("DoorClosed", true);
        SetPosition(0);
    }

    /// <summary>Đường cắt mẫu (mm): hình chữ nhật bo góc rồi lỗ tròn. f = 0..1 trong 1 chu kỳ.</summary>
    private void SetPosition(double f)
    {
        double x, y;
        if (f < 0.7)
        {
            // Chữ nhật 100..360 × 80..300, chu vi 960
            double d = f / 0.7 * 960;
            if (d < 260) { x = 100 + d; y = 80; }
            else if (d < 480) { x = 360; y = 80 + (d - 260); }
            else if (d < 740) { x = 360 - (d - 480); y = 300; }
            else { x = 100; y = 300 - (d - 740); }
        }
        else
        {
            double a = (f - 0.7) / 0.3 * 2 * Math.PI;
            x = 450 + 45 * Math.Cos(a);
            y = 150 + 45 * Math.Sin(a);
        }
        SetInt32("PosX", (int)Math.Round(x * 100));
        SetInt32("PosY", (int)Math.Round(y * 100));
    }

    public void Tick(double dt)
    {
        lock (_lock)
        {
            try { Step(dt); }
            catch { /* mô phỏng: bỏ qua lỗi */ }
        }
    }

    private void Step(double dt)
    {
        // Heartbeat PLC: tăng mỗi giây (giống SM412 → INCP W0)
        _beatElapsed += dt;
        if (_beatElapsed >= 1.0)
        {
            _beatElapsed -= 1.0;
            SetWord("PlcHeartbeat", (short)(GetWord("PlcHeartbeat") == 0 ? 1 : 0));   // đảo 0 ↔ 1
        }

        // Nút nhấn: bắt sườn lên (như LDP), không ghi vào khu PC — SCADA tự tắt bit
        bool heavy = GetAlarm(0) || GetAlarm(2) || GetAlarm(3);
        SetBit("AutoMode", GetBit("AutoSelect"));
        if (Rising("BtnStart") && GetBit("AutoMode") && !heavy) SetBit("Running", true);
        if (Rising("BtnStop")) SetBit("Running", false);
        if (Rising("BtnReset"))
        {
            for (int no = 0; no < 16; no++) SetAlarm(no, false);
            _servoFaultLeft = 0;
        }
        if (Rising("BtnResetCount"))
        {
            SetInt32("CountIn", 0); SetInt32("CountOut", 0);
            _cycles = 0; _totalSec = 0; _runSec = 0;
        }
        if (heavy || !GetBit("AutoMode")) SetBit("Running", false);
        bool running = GetBit("Running");
        SetBit("LaserOn", running);
        SetBit("ClampClosed", running);

        // Tỉ lệ vận hành = thời gian chạy / tổng thời gian
        _totalSec += dt;
        if (running) _runSec += dt;
        SetWord("Availability", (short)Math.Round(_totalSec > 0 ? _runSec / _totalSec * 1000 : 0));

        if (running)
        {
            _cycleElapsed += dt;
            double cycle = Math.Max(0.5, GetWord("CycleTime") * 0.1);
            if (_cycleElapsed >= cycle)
            {
                _cycleElapsed = 0;
                _cycles++;
                SetInt32("CountIn", GetInt32("CountIn") + 1);
                if (_cycles % 10 != 0) SetInt32("CountOut", GetInt32("CountOut") + 1); // 1/10 hao hụt
                SetWord("CycleTime", (short)_random.Next(118, 131));
                SetWord("CutCount", unchecked((short)(GetWord("CutCount") + 1)));
            }
            SetPosition(Math.Min(1, _cycleElapsed / cycle));
        }

        // Light alarm ngẫu nhiên: áp suất thấp, sắp hết vật liệu
        if (_pressureDipLeft <= 0 && _random.NextDouble() < 0.001) _pressureDipLeft = 8;
        _pressureDipLeft -= dt;
        SetAlarm(1, _pressureDipLeft > 0);
        if (_materialLowLeft <= 0 && running && _random.NextDouble() < 0.001) _materialLowLeft = 12;
        _materialLowLeft -= dt;
        SetAlarm(4, _materialLowLeft > 0);

        // Heavy alarm ngẫu nhiên: lỗi servo (giữ đến khi Reset)
        if (_servoFaultLeft <= 0 && running && _random.NextDouble() < 0.0003) _servoFaultLeft = 1;
        if (_servoFaultLeft > 0) SetAlarm(3, true);
    }

    // ---- Truy cập theo tên tag ----

    private string? Address(string name, int extra = 0)
    {
        var tag = _cfg.Tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        if (tag is null || !PlcAddress.TryParse(_cfg.GetRange(tag.Range).Start, out var start)) return null;
        return start.Offset(tag.Offset + extra).ToString();
    }

    private bool GetBit(string name) => Address(name) is { } a && _plc.GetBit(a);
    private void SetBit(string name, bool v) { if (Address(name) is { } a) _plc.SetBit(a, v); }
    private short GetWord(string name) => Address(name) is { } a ? _plc.GetWord(a) : (short)0;
    private void SetWord(string name, short v) { if (Address(name) is { } a) _plc.SetWord(a, v); }

    private int GetInt32(string name) =>
        Address(name) is { } lo && Address(name, 1) is { } hi ? (ushort)_plc.GetWord(lo) | (_plc.GetWord(hi) << 16) : 0;

    private void SetInt32(string name, int v)
    {
        if (Address(name) is not { } lo || Address(name, 1) is not { } hi) return;
        _plc.SetWord(lo, unchecked((short)(v & 0xFFFF)));
        _plc.SetWord(hi, unchecked((short)(v >> 16)));
    }

    private void SetString(string name, string text)
    {
        var tag = _cfg.Tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        if (tag is null) return;
        var words = TagCodec.EncodeString(text, tag.Length);
        for (int i = 0; i < words.Length; i++)
            if (Address(name, i) is { } a) _plc.SetWord(a, words[i]);
    }

    private bool GetAlarm(int no)
    {
        if (!PlcAddress.TryParse(_cfg.Alarm.Start, out var start) || no >= _cfg.Alarm.Length) return false;
        if (start.IsBitDevice) return _plc.GetBit(start.Offset(no).ToString());
        return (_plc.GetWord(start.Offset(no / 16).ToString()) & (1 << (no % 16))) != 0;
    }

    private void SetAlarm(int no, bool on)
    {
        if (!PlcAddress.TryParse(_cfg.Alarm.Start, out var start) || no >= _cfg.Alarm.Length) return;
        if (start.IsBitDevice) _plc.SetBit(start.Offset(no).ToString(), on);
        else _plc.SetWordBit(start.Offset(no / 16).ToString(), no % 16, on);
    }

    /// <summary>Sườn lên của bit nút nhấn (giống lệnh LDP).</summary>
    private bool Rising(string tag)
    {
        bool now = GetBit(tag);
        bool before = _prevButtons.GetValueOrDefault(tag);
        _prevButtons[tag] = now;
        return now && !before;
    }
}

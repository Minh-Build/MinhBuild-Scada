using Scada.Core.Devices;
using Scada.Core.Plc;
using Scada.Core.Tags;

namespace Scada.Devices.Simulation;

/// <summary>
/// Giả lập một máy sản xuất để chạy thử. Tìm tag theo TÊN (Running, CountOK...) và tính địa chỉ từ dải,
/// nên vẫn chạy đúng khi người dùng đổi địa chỉ đầu dải.
/// </summary>
internal sealed class DemoMachine
{
    private readonly SimulatorPlc _plc;
    private readonly DeviceConfig _cfg;
    private readonly Random _random = new();
    private readonly object _lock = new();
    private double _cycleElapsed;
    private double _temperature = 30;
    private double _pressureDipLeft;
    private double _servoFaultLeft;

    public DemoMachine(SimulatorPlc plc, DeviceConfig cfg)
    {
        _plc = plc;
        _cfg = cfg;
        SetBit("Running", true);
        SetBit("AutoMode", true);
        SetBit("AutoSelect", true);
        SetWord("CycleTime", 250);
        SetWord("Pressure", 55);
        SetWord("SpeedSet", 120);
        SetFloat("Temperature", 30f);
        SetFloat("TempSet", 55f);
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
        // Nút nhấn: PLC xử lý rồi tự reset
        if (GetBit("BtnStart")) { SetBit("Running", true); SetBit("BtnStart", false); }
        if (GetBit("BtnStop")) { SetBit("Running", false); SetBit("BtnStop", false); }
        if (GetBit("BtnResetCount"))
        {
            SetWord("CountTotal", 0); SetWord("CountOK", 0); SetWord("CountNG", 0);
            SetBit("BtnResetCount", false);
        }
        SetBit("AutoMode", GetBit("AutoSelect"));

        // Dừng khẩn (alarm 0) / lỗi servo (alarm 3) làm máy dừng
        if (GetAlarm(0) || GetAlarm(3)) SetBit("Running", false);
        bool running = GetBit("Running");

        if (running)
        {
            _cycleElapsed += dt;
            double cycle = Math.Max(0.5, GetWord("CycleTime") * 0.01);
            if (_cycleElapsed >= cycle)
            {
                _cycleElapsed = 0;
                SetWord("CountTotal", unchecked((short)(GetWord("CountTotal") + 1)));
                if (_random.NextDouble() < 0.97) SetWord("CountOK", unchecked((short)(GetWord("CountOK") + 1)));
                else SetWord("CountNG", unchecked((short)(GetWord("CountNG") + 1)));
                SetWord("CycleTime", (short)_random.Next(230, 271));
            }
        }

        double target = running ? Math.Clamp(GetFloat("TempSet"), 20, 90) : 30;
        _temperature += (target - _temperature) * 0.01 + (_random.NextDouble() - 0.5) * 0.2;
        SetFloat("Temperature", (float)_temperature);
        SetAlarm(4, _temperature > target + 8);

        if (_pressureDipLeft <= 0 && _random.NextDouble() < 0.002) _pressureDipLeft = 6;
        double pressure = _pressureDipLeft > 0 ? 40 : 55;
        _pressureDipLeft -= dt;
        SetWord("Pressure", (short)(pressure + _random.Next(-2, 3)));
        SetAlarm(1, GetWord("Pressure") < 45);

        if (_servoFaultLeft <= 0 && running && _random.NextDouble() < 0.0007) _servoFaultLeft = 8;
        _servoFaultLeft -= dt;
        SetAlarm(3, _servoFaultLeft > 0);
        SetBit("DoorClosed", !GetAlarm(2));
    }

    // ---- Truy cập theo tên tag ----

    private string? Address(string name)
    {
        var tag = _cfg.Tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        if (tag is null || !PlcAddress.TryParse(_cfg.GetRange(tag.Range).Start, out var start)) return null;
        return start.Offset(tag.Offset).ToString();
    }

    private bool GetBit(string name) => Address(name) is { } a && _plc.GetBit(a);
    private void SetBit(string name, bool v) { if (Address(name) is { } a) _plc.SetBit(a, v); }
    private short GetWord(string name) => Address(name) is { } a ? _plc.GetWord(a) : (short)0;
    private void SetWord(string name, short v) { if (Address(name) is { } a) _plc.SetWord(a, v); }
    private float GetFloat(string name) => Address(name) is { } a ? _plc.GetFloat(a) : 0f;
    private void SetFloat(string name, float v) { if (Address(name) is { } a) _plc.SetFloat(a, v); }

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
}

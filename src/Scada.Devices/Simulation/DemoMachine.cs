namespace Scada.Devices.Simulation;

/// <summary>
/// Giả lập một máy sản xuất để chạy thử giao diện. Địa chỉ khớp với DemoTags / config/tags.json.
/// </summary>
internal sealed class DemoMachine
{
    private readonly SimulatorPlc _plc;
    private readonly Random _random = new();
    private readonly object _lock = new();
    private double _cycleElapsed;
    private double _temperature = 30;
    private double _pressureDipLeft;
    private double _servoFaultLeft;

    public DemoMachine(SimulatorPlc plc)
    {
        _plc = plc;
        _plc.SetBit("M0", true);     // đang chạy
        _plc.SetBit("M1", true);     // chế độ Auto
        _plc.SetWord("D10", 250);    // cycle time 2.50 s
        _plc.SetWord("D30", 55);     // áp suất 0.55 MPa
        _plc.SetWord("D100", 120);   // tốc độ đặt
        _plc.SetFloat("D20", 30f);   // nhiệt độ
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
        // Nút bấm (PC set, PLC tự reset)
        if (_plc.GetBit("M100")) { _plc.SetBit("M0", true); _plc.SetBit("M100", false); }
        if (_plc.GetBit("M101")) { _plc.SetBit("M0", false); _plc.SetBit("M101", false); }
        if (_plc.GetBit("M102"))
        {
            _plc.SetWord("D0", 0); _plc.SetWord("D1", 0); _plc.SetWord("D2", 0);
            _plc.SetBit("M102", false);
        }

        // Dừng khẩn / lỗi servo làm máy dừng
        if (_plc.GetBit("M500") || _plc.GetBit("M503")) _plc.SetBit("M0", false);
        bool running = _plc.GetBit("M0");

        // Chu kỳ sản xuất
        if (running)
        {
            _cycleElapsed += dt;
            double cycle = Math.Max(0.5, _plc.GetWord("D10") * 0.01);
            if (_cycleElapsed >= cycle)
            {
                _cycleElapsed = 0;
                _plc.SetWord("D0", unchecked((short)(_plc.GetWord("D0") + 1)));
                if (_random.NextDouble() < 0.97) _plc.SetWord("D1", unchecked((short)(_plc.GetWord("D1") + 1)));
                else _plc.SetWord("D2", unchecked((short)(_plc.GetWord("D2") + 1)));
                _plc.SetWord("D10", (short)_random.Next(230, 271));
            }
        }

        // Nhiệt độ: chạy thì nóng dần đến ~55°C, dừng thì nguội về ~30°C
        double target = running ? 55 : 30;
        _temperature += (target - _temperature) * 0.01 + (_random.NextDouble() - 0.5) * 0.2;
        _plc.SetFloat("D20", (float)_temperature);

        // Áp suất khí: thỉnh thoảng tụt áp
        if (_pressureDipLeft <= 0 && _random.NextDouble() < 0.002) _pressureDipLeft = 6;
        double pressure = _pressureDipLeft > 0 ? 40 : 55;
        _pressureDipLeft -= dt;
        _plc.SetWord("D30", (short)(pressure + _random.Next(-2, 3)));
        _plc.SetBit("M501", _plc.GetWord("D30") < 45);

        // Lỗi servo ngẫu nhiên (~5 phút/lần), tự hết sau 8 s
        if (_servoFaultLeft <= 0 && running && _random.NextDouble() < 0.0007) _servoFaultLeft = 8;
        _servoFaultLeft -= dt;
        _plc.SetBit("M503", _servoFaultLeft > 0);
    }
}

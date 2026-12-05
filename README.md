# MinhBuild SCADA

Phần mềm giám sát máy (SCADA) cho PLC Mitsubishi. Viết bằng C# / .NET 10 / WPF.

## Chạy nhanh
1. Double-click `tools\build.bat` (lần đầu tải thư viện, mất 1–3 phút).
2. Double-click `tools\run.bat`.

Mặc định phần mềm chạy với **PLC mô phỏng**, nên chạy được mà không cần PLC thật.

## Kết nối PLC thật
1. Trong GX Works, mở một port Ethernet: giao thức TCP, "Communication Data Code" = **Binary**, cho phép ghi khi RUN.
2. Trong phần mềm, vào **Cài đặt**:
   - bỏ chọn "Dùng PLC mô phỏng",
   - nhập IP và Port,
   - với FX5/iQ-F thì bật "X/Y đánh số bát phân".
3. Bấm **Lưu cài đặt**, rồi khởi động lại phần mềm.

## Khai báo tag
- Cách dễ nhất: vào **Dữ liệu / Excel → Xuất danh sách tag**, sửa trong Excel, rồi **Nhập danh sách tag từ Excel**.
- Hoặc sửa trực tiếp file `config\tags.json` cạnh file exe.

| Cột | Ý nghĩa |
|---|---|
| Name | Tên tag (không dấu, không trùng) |
| Address | D100, M10, X1F, Y20, W0, B0, R0, L0 |
| DataType | Bool / Int16 / Int32 / Float |
| Scale | Hệ số nhân (0.01 = hiển thị 2 số lẻ) |
| Writable | Cho phép ghi từ PC |
| Dashboard | Hiện trên trang Tổng quan |
| Log | Lưu lịch sử theo chu kỳ |
| IsAlarm | Bit alarm (1 = lỗi) |
| AlarmSeverity | Info / Warning / Error |

## Màn hình
- **Tổng quan:** trạng thái máy, sản lượng, tỉ lệ OK, thông số, nút điều khiển.
- **Giám sát tag:** toàn bộ tag theo thời gian thực, tìm kiếm, ghi giá trị.
- **Alarm:** alarm hiện tại, xác nhận alarm, tra lịch sử.
- **Dữ liệu / Excel:** xuất lịch sử alarm và dữ liệu ra Excel, nhập/xuất danh sách tag.
- **Cài đặt:** IP, port, chu kỳ quét…
- **Log:** sự kiện của phần mềm.

## Đưa sang máy sản xuất
1. Chạy `tools\publish.bat`.
2. Copy cả thư mục `deploy\MinhScada` sang máy sản xuất.
3. Chạy `MinhScada.exe`. Máy sản xuất không cần cài .NET.

## Dữ liệu
Các thư mục sau nằm cạnh file exe:
- `data\history.db`: lịch sử alarm và giá trị tag (SQLite).
- `logs\`: log theo ngày.
- `config\`: cài đặt và danh sách tag.

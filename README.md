# MinhBuild SCADA

Phần mềm giám sát máy (SCADA) cho PLC Mitsubishi. Viết bằng C# / .NET 10 / WPF.

## Chạy nhanh
1. Double-click `tools\build.bat` (lần đầu tải thư viện, mất 1–3 phút).
2. Double-click `tools\run.bat`.

Mặc định phần mềm chạy với **PLC mô phỏng**, nên chạy được mà không cần PLC thật.

## Đăng nhập
- Chưa đăng nhập: cấp **Vận hành** (xem, bấm nút điều khiển, xác nhận alarm, xuất Excel).
- Tài khoản mặc định: **admin / admin**. Lần đầu đăng nhập bắt buộc đổi mật khẩu.
- Đổi cài đặt, địa chỉ, alarm, thoát phần mềm: cần **Kỹ thuật**. Quản lý tài khoản: **Quản trị**.

## Kết nối PLC
Vào **Cài đặt → Truyền thông** (cần quyền Kỹ thuật):
- Mỗi dòng là 1 PLC. Loại `Simulator` = mô phỏng; `MitsubishiMC` = PLC thật hoặc GX Simulator3.
- Trong GX Works: mở port SLMP (TCP, Binary), Enable/Disable Online Change = **Enable All (SLMP)**.
- GX Simulator3: IP `127.0.0.1`, port `5511` (project phải là dòng R).

## Dải dữ liệu
**Cài đặt → Vùng dữ liệu**. Mỗi PLC có 5 dải, chỉ dùng B (bit) và W (word), đánh số hex:

| Dải | Hướng | Mặc định |
|---|---|---|
| Đọc Bit | PLC → PC | B0, 256 bit |
| Ghi Bit | PC → PLC | B100, 256 bit |
| Đọc Word | PLC → PC | W0, 256 word |
| Ghi Word | PC → PLC | W100, 128 word (W100 = heartbeat) |
| Alarm | PLC → PC | W200, 256 alarm (16 alarm/word) |

Đổi **địa chỉ đầu** dải thì mọi tag trong dải tự đổi theo. Bảng "Xem trước" cho thấy địa chỉ cũ → mới. Bấm **Lưu và áp dụng** là chạy ngay.

## Tag và Alarm
- Tag: **Dữ liệu / Excel → Xuất tag + alarm**, sửa trong Excel, rồi **Nhập**.
- Alarm: **Cài đặt → Danh sách Alarm** (thêm, sửa, xóa; không được để trống nội dung).

## Đưa sang máy sản xuất
1. Chạy `tools\publish.bat`.
2. Copy cả thư mục `deploy\MinhScada` sang máy sản xuất.
3. Chạy `MinhScada.exe`. Máy sản xuất không cần cài .NET.

## Dữ liệu
Các thư mục sau nằm cạnh file exe:
- `data\history.db`: lịch sử alarm và giá trị tag (SQLite).
- `logs\`: log theo ngày.
- `config\`: cài đặt (appsettings.json), PLC/tag/alarm (plcs.json), tài khoản (users.json), sao lưu (backup\).

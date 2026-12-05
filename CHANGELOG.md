# Nhật ký thay đổi

## 0.1.0 - 2026-12-05
Khung dự án SCADA đầu tiên.
- Cấu trúc solution: Core / Devices / Data / UI / Tests.
- PLC Mitsubishi MC Protocol 3E binary (TCP): đọc/ghi word và bit, gom tag thành khối đọc, tự kết nối lại, heartbeat.
- PLC mô phỏng có máy demo (đếm sản phẩm, nhiệt độ, áp suất, alarm ngẫu nhiên).
- Alarm: phát hiện bật/tắt, xác nhận, alarm mất kết nối PLC, lưu lịch sử.
- Lưu lịch sử SQLite; xuất Excel (alarm, dữ liệu tag); nhập/xuất danh sách tag bằng Excel, có kiểm tra lỗi.
- Giao diện WPF nền tối: Tổng quan, Giám sát tag, Alarm, Dữ liệu/Excel, Cài đặt, Log.
- Interface vision (IVisionDevice) + vision mô phỏng, chờ chốt hãng camera.
- Kiểm thử tự động: địa chỉ PLC, khung MC, mã hóa tag, TagService, alarm, Excel, SQLite.

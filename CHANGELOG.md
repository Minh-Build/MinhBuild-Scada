# Nhật ký thay đổi

## 0.1.1 - 2026-12-05
- Đã thử kết nối với GX Simulator3 (GX Works3, project R04CPU, 127.0.0.1:5511): đọc, ghi, mất kết nối, tự kết nối lại đều đạt.
- Alarm "Mất kết nối PLC" hiện ngay khi mất kết nối (trước đây chậm khoảng 5 giây).
- Thông báo lỗi truyền thông bằng tiếng Việt, dễ hiểu.
- Hiển thị số lẻ theo Scale (0.01 → 2 số lẻ), thêm cột Decimals cho tag.
- Log trên màn hình không còn dấu ngoặc kép thừa; ô chọn ngày nền tối.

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

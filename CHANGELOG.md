# Nhật ký thay đổi

## 0.4.0 - 2026-12-07
**Trang Chi tiết trạm mới + khu INTERFACE + đa ngôn ngữ.**
- Bỏ trang "Giám sát PLC"; bảng địa chỉ chuyển vào khu INTERFACE của trang Chi tiết trạm.
- INTERFACE 4 tab: PC_BIT / PC_WORD (dải PC ghi) và PLC_BIT / PLC_WORD (dải PLC gửi lên). Mỗi địa chỉ một dòng,
  tăng dần, hiện đủ cả dải (ô chưa dùng ghi "—"), có thanh cuộn. Giá trị word hiển thị DEC / HEX / STRING. Cột cố định.
- Ghi trực tiếp từ INTERFACE (bấm đúp dòng ở tab PC_BIT / PC_WORD): cần quyền Kỹ thuật, có xác nhận, ghi nhật ký.
- Chọn trạm bằng combo box "Trạm 01 – Cắt Laser" kèm trạng thái kết nối; thông tin IP, model, kết nối (chấm nháy heartbeat).
- Khung mô phỏng đường cắt: vẽ vết đầu cắt từ tọa độ X/Y PLC gửi lên (W20–W23, Int32 × 0.01 mm), vùng làm việc 600 × 400 mm.
- Thông số laser mẫu: B4 nguồn laser, B5 xylanh kẹp, B6 cửa; W24 tần số, W25 công suất, W26 số lần cắt, W27 áp suất khí;
  PC ghi W101 công suất đặt, W102 tần số đặt, W103 số chương trình.
- Chọn ngôn ngữ trên thanh tiêu đề: Tiếng Việt (mặc định), English, 한국어 — đổi ngay, lưu vào appsettings.json.
  Đã dịch: thanh tiêu đề, menu, Tổng quan, Chi tiết trạm, INTERFACE. Các trang khác dịch ở bản sau.

## 0.3.0 - 2026-12-07
**Trang Tổng quan dạng thẻ trạm + bản đồ trạm chuẩn + chương trình PLC mẫu R02CPU.**
- Trang Tổng quan mới: lưới thẻ trạm tự co giãn theo màn hình, trạm bất thường tự lên đầu, bấm thẻ mở Chi tiết trạm.
- Thẻ trạm theo bản chốt: tiêu đề "Trạm – Công đoạn", model, trạng thái AUTO / MANUAL / HEAVY ALARM / KHÔNG RÕ,
  biểu tượng Light alarm, chấm heartbeat nháy theo nhịp PLC, 4 số liệu (vào, ra, cycle time, tỉ lệ vận hành), hao hụt,
  dòng alarm (mã, nội dung, thời gian, đã/chưa xác nhận). Mất kết nối: viền nét đứt, số liệu mờ, "số liệu lúc ...".
- Heartbeat PLC → PC: word W0 do PLC tăng mỗi giây; đứng quá 3 s = mất kết nối (bắt được cả PLC STOP).
- Alarm mất kết nối giữ thêm 10 s sau khi kết nối lại (mạng chập chờn không sinh hàng loạt alarm).
- Kiểu tag mới String (chuỗi ASCII như lệnh $MOV) cho mã model; Excel có cột Chars.
- Bản đồ trạm chuẩn (StationTemplate) + tài liệu docs/PLC_Interface.md + project GX Works3 mẫu R02CPU.
- PLC có thêm trường Công đoạn; Cài đặt có ô Heartbeat PLC.
- Menu: Tổng quan (thẻ trạm) → Chi tiết trạm → Giám sát PLC → ...

## 0.2.0 - 2026-12-05
**Cấu trúc mới: dải dữ liệu + nhiều PLC + phân quyền.**
- Dải dữ liệu chuẩn cho mỗi PLC: Đọc Bit (B), Ghi Bit (B), Đọc Word (W), Ghi Word (W), Alarm (B hoặc W, 16 alarm/word).
  Tag khai báo theo vị trí (offset) trong dải: đổi địa chỉ đầu dải → mọi tag tự đổi theo. Áp dụng ngay khi bấm Lưu.
- Mỗi dải có chu kỳ đọc riêng (nhóm nhanh/vừa/chậm); mỗi dải là 1 lần đọc liên tục, tự chia khi > 960 word.
- Nhiều PLC chạy song song, mỗi PLC một luồng riêng. Cài đặt truyền thông gọn trong 1 bảng.
- Quản lý alarm: thêm/sửa/xóa, không cho phép để trống nội dung.
- Phân quyền 4 cấp (Xem / Vận hành / Kỹ thuật / Quản trị), mặc định Vận hành khi chưa đăng nhập,
  mật khẩu PBKDF2, tự đăng xuất, quyền ghi theo từng tag. Thoát phần mềm cần quyền Kỹ thuật.
- Nhật ký thao tác (ai, lúc nào, làm gì): ghi PLC, đổi cài đặt (cũ → mới), xác nhận alarm, đăng nhập... Xuất Excel.
- Trang Giám sát PLC chia tab: Đọc Bit / Đọc Word / Ghi Bit / Ghi Word / Alarm, hiện thời gian đọc từng dải.
- Nhập/xuất tag + alarm của PLC bằng Excel (sheet Tags, Alarms).
- Cấu hình PLC chuyển sang config/plcs.json (tự sao lưu vào config/backup mỗi lần lưu).
- Giới hạn đọc bit theo binary: 7168 điểm.
- PLC trả mã lỗi (ví dụ 0055H: chưa bật Enable All (SLMP)) KHÔNG còn bị coi là mất kết nối:
  vẫn đọc dữ liệu, chỉ báo cảnh báo "Lỗi truyền thông" kèm giải thích tiếng Việt và cách sửa.
- Đã thử với GX Simulator3 (R04CPU, 127.0.0.1:5511) song song PLC mô phỏng: đọc B/W, ghi B,
  alarm W200.5, đổi địa chỉ dải khi đang chạy.
- Log/trạng thái build chuyển vào tools\out.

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

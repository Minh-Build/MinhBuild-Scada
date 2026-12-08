# Nhật ký thay đổi

## 0.9.7 - 2026-12-08
- Chỉ chuột vào số liệu hiện địa chỉ INTERFACE (giống nút vận hành, chỉ địa chỉ): Chi tiết trạm (4 ô sản lượng, Model, tọa độ X/Y)
  và thẻ trạm ở Tổng quan (4 số liệu, Model, nhãn trạng thái, hao hụt). Nhiều word: đầu–cuối (W2–W3); ghép nhiều tag: cách dấu phẩy.

## 0.9.6 - 2026-12-08
**Cột "Người dùng" (theo bản duyệt).**
- Nhật ký thao tác lưu cả tên đăng nhập và tên hiển thị lúc thao tác (cột mới audit.name). Màn hình hiện "Nguyễn Văn Minh (minh.nv)";
  chỉ có tên đăng nhập thì hiện tên đăng nhập. Chưa đăng nhập: "(chưa đăng nhập)". SCADA tự làm (Khởi động): "Hệ thống".
  Đăng nhập sai: "tên đã gõ (sai mật khẩu)" / "(tài khoản khóa)".
- Xuất Excel nhật ký: tách cột "Tên đăng nhập" và "Người thao tác".
- Người xác nhận alarm ghi cùng cách "Tên hiển thị (tên đăng nhập)".
- Dữ liệu lưu trước bản này giữ nguyên, hiển thị như cũ.

## 0.9.5 - 2026-12-08
**Quy ước màu sắc toàn chương trình (theo bản duyệt).**
- Nút vận hành Chi tiết trạm: START xanh lá · STOP đỏ · Reset lỗi viền vàng · nút bật/tắt ON xanh lá "●" / OFF xám "○" · nút phụ xám.
  Trạm mất kết nối, PLC dừng hoặc thiếu quyền: nút mờ, không bấm được. Tag có thêm ButtonRole (mặc định suy theo tên).
- Thanh alarm dưới: nền và đèn theo mức cao nhất (đỏ Heavy, vàng Light, xanh lá không có alarm); đèn nhấp nháy khi còn alarm chưa xác nhận.
- Nút Xóa (trạm, tài khoản): viền đỏ.

## 0.9.4 - 2026-12-08
- Bỏ trang Log khỏi menu. File log vẫn ghi trong thư mục logs; Cài đặt › Chung có nút "Mở thư mục log" (Cấp 2 trở lên).
- Quy ước khu dữ liệu: khu PC (Ghi Bit / Ghi Word) chỉ SCADA ghi, PLC không SET / RST / MOV vào khu PC.
  Nút nhấn nhả: SCADA ghi 1, giữ 0,5 s rồi tự ghi 0 (PLC dùng sườn lên LDP). Bỏ cơ chế "chờ PLC reset 2 s" của 0.9.3.
  docs/PLC_Interface.md: thêm mục quy ước, chương trình mẫu đổi LD → LDP và bỏ rung RST B100…B104. PLC mô phỏng nội bộ làm theo.
- Sửa lỗi: bấm một nút ở Chi tiết trạm làm cả cụm nút mờ đi trong lúc gửi lệnh.

## 0.9.3 - 2026-12-08
- Heartbeat PC → PLC chỉ đảo 0 ↔ 1 mỗi giây (trước tăng dần +1, tràn sau 32767). PLC chỉ cần thấy thay đổi.
  docs/PLC_Interface.md: đề xuất PLC → PC cũng đảo 0 ↔ 1 (LD SM412 / OUT W0.0); INCP cũ vẫn chạy được.
- Nút nhấn vận hành (Chi tiết trạm):
  - Trạm mất kết nối hoặc PLC dừng: không gửi lệnh, báo lý do.
  - Nút nhấn nhả: PLC không tự reset bit trong 2 s → SCADA ghi 0 (hủy lệnh), báo "PLC không phản hồi lệnh", ghi nhật ký.
    Tránh lệnh treo rồi máy tự chạy khi PLC RUN lại.

## 0.9.2 - 2026-12-08
- Bỏ xuất / nhập danh sách tag bằng Excel (thêm tag mà không có chương trình dùng thì không có tác dụng).
  Cài đặt › Truyền thông › Danh sách tag chỉ còn số tag và "Xem trước địa chỉ tag…".

## 0.9.1 - 2026-12-08
- Cài đặt › Chung: bỏ 3 ô không có tác dụng — "Tag 'máy đang chạy' (Tổng quan)", "Tag đếm OK", "Tag đếm NG"
  (thẻ trạm dùng tag riêng của từng trạm).
- Cài đặt › Chung: sửa ô nào thì thanh dưới hiện ngay "N thay đổi chưa lưu: …" (trước luôn ghi "Không có thay đổi").

## 0.9.0 - 2026-12-08
**Bỏ trang Dữ liệu / Excel (theo bản duyệt).**
- Xuất lịch sử alarm: dùng Alarm › Lịch sử › Xuất Excel.
- Xuất / nhập danh sách tag: Cài đặt › Truyền thông › form trạm › mục "Danh sách tag" (số tag, Xem trước địa chỉ tag, Xuất tag Excel,
  Nhập tag Excel… cần Cấp 2). Nhập xong vào thay đổi chưa lưu ("Danh sách tag: 28 → 30 tag"), bấm Lưu và áp dụng mới chạy.
  File Excel tag giữ định dạng cũ.
- Mở thư mục dữ liệu: Cài đặt › Chung.
- Ngừng lưu lịch sử giá trị tag (không cần báo cáo tag / truy vết): history.db chỉ còn alarm + nhật ký thao tác.
  Bỏ ô "Chu kỳ lưu dữ liệu" ở Cài đặt › Chung.
- Bản sao lưu cấu hình (config\backup): chỉ giữ 50 bản mới nhất.

## 0.8.1 - 2026-12-08
- Trang Log: bỏ dòng "[Nhật ký] …" (đã có ở Tài khoản & Nhật ký; file log vẫn giữ) và dòng "… xác nhận N alarm";
  cột thời gian có ngày (dd/MM HH:mm:ss.fff).
- Sửa lỗi lặp chữ trong thông báo lỗi truyền thông, ví dụ "Không kết nối được PLC … (Không kết nối được PLC …)".
- Nhật ký thao tác: thêm "Đăng nhập sai" (tên đăng nhập + lý do), "Xuất danh sách Alarm";
  "Khởi động" ghi "3 trạm (1 đang dùng)" thay vì "3 PLC".

## 0.8.0 - 2026-12-08
**Alarm hệ thống — mã cố định (theo bản duyệt).**
- Theo từng trạm: SYS-01 Mất kết nối PLC · SYS-02 PLC dừng hoặc treo (vẫn kết nối nhưng heartbeat PLC đứng, tách khỏi SYS-01) ·
  SYS-03 Lỗi truyền thông · SYS-04 Phản hồi PLC chậm (đọc > 3 lần chu kỳ, tối thiểu 300 ms, liên tục 30 s) ·
  SYS-05 Ghi xuống PLC thất bại (giữ 30 s) · SYS-06 Sai cấu hình trạm.
- Máy tính SCADA (Trạm = "Máy tính SCADA"), kiểm tra mỗi 5 s: PC-01 Ổ đĩa sắp đầy (< 10% hoặc < 5 GB) · PC-02 Ổ đĩa đầy (< 1 GB) ·
  PC-03 Lỗi lưu dữ liệu · PC-04 SCADA tắt bất thường lần trước (cờ config\running.flag) · PC-05 Giờ máy tính bị chỉnh (lệch > 2 phút) ·
  PC-06 Máy tính quá tải (CPU / RAM > 90% liên tục 1 phút) · PC-07 Mất kết nối mạng máy tính (không có card mạng đang chạy cùng dải IP trạm) ·
  PC-08 Lỗi sao lưu cấu hình (không chặn việc lưu).
- Danh sách Alarm: nhóm hệ thống ở đầu bảng, nhãn "Hệ thống", Địa chỉ = IP:Port; ô Trạm có thêm "Máy tính SCADA".
  Không xóa, không đổi mã / nội dung / mức độ; hướng dẫn mặc định có sẵn, sửa trực tiếp hoặc qua Excel (lưu config\system_guides.json).
- Excel: dòng hệ thống ở đầu file, Bit = SYS; nhập chỉ lấy Nguyên nhân + Cách xử lý; thiếu dòng không tính là Xóa;
  mã SYS- / PC- người dùng không được đặt.
- Đang xảy ra / Lịch sử: Mã alarm hiện SYS-xx / PC-xx (cả lịch sử cũ "Mất kết nối PLC" → SYS-01).

## 0.7.1 - 2026-12-08
- Sửa lỗi: alarm đang xảy ra lúc tắt SCADA không có thời gian Kết thúc trong lịch sử. Nay khi tắt ghi Kết thúc = lúc tắt;
  khi khởi động đóng nốt alarm còn mở (mất điện).
- Alarm → Lịch sử (theo bản vẽ duyệt): lọc Trạm, Mức độ (Tất cả / Heavy / Light), nút Xuất Excel — xuất đúng các dòng đang hiện.
  Cột: Bắt đầu · Kết thúc (ngày + giờ) · Thời gian (giờ:phút:giây) · Mức độ · Trạm · Mã alarm · Nội dung · Xác nhận.
- Alarm → Đang xảy ra: thêm cột Mã alarm (alarm hệ thống hiện —).
- File Excel lịch sử alarm (cả ở trang Dữ liệu): cột Bắt đầu, Kết thúc, Thời gian (s), Mức độ (Heavy/Light), Trạm, Mã alarm,
  Nội dung, Xác nhận lúc, Người xác nhận.
- Cấp người dùng hiển thị bằng số: Cấp 1 (quyền cao nhất, trước là Quản trị) · Cấp 2 (Kỹ thuật) · Cấp 3 (Vận hành) · Cấp 4 (Xem).
  Cài đặt → Chung: đặt tên riêng cho từng cấp (ví dụ "Cấp 2 · Trưởng ca"); để trống = chỉ hiện số.

## 0.7.0 - 2026-12-08
**Trang Alarm mới (theo bản vẽ đã duyệt): 3 tab Đang xảy ra · Lịch sử · Danh sách Alarm.**
- Danh sách Alarm chuyển từ Cài đặt sang trang Alarm (bỏ tab "Danh sách Alarm" ở Cài đặt).
  Bảng chỉ xem: Mã alarm · Địa chỉ · Nội dung (● đang xảy ra) · Mức độ (Heavy / Light) · Hướng dẫn (số bước).
  Lọc theo trạm, tìm mã/nội dung, lọc Heavy/Light.
- Bấm một alarm: khung phải hiện Nguyên nhân có thể + Các bước xử lý (đánh số) và "Sửa lần cuối".
- Kỹ thuật trở lên: nút Sửa / Thêm hướng dẫn, sửa trực tiếp (mỗi dòng một ý), Lưu / Hủy thay đổi. Đổi alarm, đổi trạm
  hoặc rời trang khi chưa lưu = tự hủy. Lưu hướng dẫn không khởi động lại truyền thông; có sao lưu + nhật ký.
- Xuất / Nhập Excel danh sách Alarm của từng trạm: cột Mã, Bit, Nội dung, Mức độ, Nguyên nhân, Cách xử lý —
  không có địa chỉ PLC (địa chỉ = dải Alarm ở Truyền thông + Bit). Ô B1 ghi mã trạm; file trạm khác bị từ chối.
- Nhập Excel (Kỹ thuật trở lên): hộp xem trước Thêm / Sửa / Xóa / Lỗi; alarm nhận theo Mã (alarm cũ chưa có mã nhận theo Bit);
  lỗi: thiếu mã, mã trùng, bit ngoài dải / trùng, thiếu nội dung, mức độ sai — còn lỗi thì không cho áp dụng.
  Lần thay đổi sau cùng được giữ (nhập Excel tính từ lúc nhấn nhập). Áp dụng: sao lưu plcs.json + nhật ký.
- Mức độ hiển thị Heavy / Light ở mọi nơi (Error = Heavy, Warning = Light).
- Trang Dữ liệu: Excel tag không còn sheet Alarms (danh sách Alarm ở trang Alarm).

## 0.6.1 - 2026-12-08
- Cài đặt → Truyền thông: gõ địa chỉ đầu / số điểm là địa chỉ cuối đổi ngay (không cần rời ô); địa chỉ đầu tự viết hoa.
  Chu kỳ và vị trí heartbeat cũng cập nhật ngay. Chỉ áp dụng khi bấm Lưu và áp dụng.
- Rời trang Cài đặt (mọi tab) mà chưa lưu: tự hủy thay đổi như nút Hủy thay đổi, không hiện thông báo.
- Ô IP sai định dạng có viền đỏ.

## 0.6.0 - 2026-12-07
**Trang Cài đặt → Truyền thông mới (theo bản vẽ đã duyệt).**
- Trái: danh sách trạm — chấm kết nối, "Trạm 01 – Cắt Laser", IP:Port, Đang dùng / Không dùng; nút Thêm trạm, Sao chép, Xóa.
  Thêm trạm = trạm chuẩn, dải địa chỉ lấy theo trạm đang chọn, IP tự tăng 1. Sao chép = bản sao đủ dải, tag, alarm.
- Phải: form trạm đang chọn — Tên trạm, Công đoạn, công tắc Sử dụng trạm; Kết nối chỉ gồm IP (4 ô số, báo đỏ ô sai) + Port;
  Nâng cao: Timeout, Kết nối lại.
- Dải địa chỉ nằm trong form trạm (bỏ tab "Vùng dữ liệu"): Đọc/Ghi Bit, Đọc/Ghi Word, Alarm — địa chỉ đầu, số điểm,
  địa chỉ cuối tự tính, chu kỳ đọc, cột INTERFACE; heartbeat PC→PLC và PLC→PC; nút "Xem trước địa chỉ tag…".
- Nút Kiểm tra kết nối (chỉ đọc, quyền Vận hành cũng dùng được): báo "Kết nối thành công" kèm loại CPU
  (lệnh SLMP 0101 Read Type Name, ví dụ R02CPU) và thời gian, hoặc "Kết nối không thành công" kèm gợi ý.
- Chưa đủ quyền: banner + nút "Đăng nhập Kỹ thuật" ngay trên trang. Thanh dưới: số lỗi + thay đổi chưa lưu; còn lỗi thì khóa Lưu.
- Ghi chú kỹ thuật: Motion CPU không hỗ trợ SLMP — SCADA nối qua Ethernet R02CPU.

## 0.5.2 - 2026-12-07
**Rà soát cài đặt truyền thông và hiển thị IP.**
- Kiểm tra IP chặt: phải đủ 4 số 0–255 (192.168.3.11). Trước đây "127.1", IPv6… vẫn lọt qua. Bỏ khoảng trắng thừa khi lưu.
- Báo lỗi khi hai PLC đang bật trùng IP + Port.
- Khung lỗi trang Cài đặt cập nhật đúng khi sửa ô bằng Tab / Enter / chuyển dòng (trước đây có lúc hiện lỗi cũ).
- Chi tiết trạm: "Địa chỉ IP" hiện dạng 127.0.0.1:5511, luôn theo cấu hình đang chạy (đổi Cài đặt là thấy ngay);
  trạm mô phỏng hiện "Mô phỏng / Simulator / 시뮬레이터".
- Combo chọn trạm: chỉ trạm đang bật (giống Tổng quan); trạng thái chỉ "Đang kết nối" (xanh) / "Mất kết nối" (xám),
  bỏ chữ "Đã tắt" và màu đỏ.
- Mở SCADA lần 2: đưa cửa sổ đang chạy lên trước thay vì chỉ báo "đang chạy rồi".
- 15 test mới (định dạng IP, trùng IP:Port) — tổng 84 test.

## 0.5.1 - 2026-12-07
**G-code đúng định dạng G-code control (theo Programming Manual G-Code Control).**
- File bắt đầu và kết thúc bằng dòng "%" (thiếu "%" cuối Motion CPU báo lỗi 1FC3H/0309H).
- Dòng chú thích sau "%" là chú thích chương trình (Md.3070): ASCII chữ hoa, tối đa 15 ký tự, lấy từ tên file DXF.
- Chú thích trong chương trình viết hoa; bỏ "-0.0".
- Lưu ý PLC: M101/M102 là M-code thường — PLC phải đọc M-code data (D54554), bật/tắt laser rồi trả FIN1 (D54227.0).

## 0.5.0 - 2026-12-07
**Bản vẽ DXF trên trang Chi tiết trạm + xuất G-code + mô phỏng Motion CPU (không cần PLC thật).**
- Mở DXF (ASCII): LINE, ARC, CIRCLE, LWPOLYLINE (có bulge), POLYLINE; đổi inch/cm/m sang mm theo $INSUNITS.
  TEXT/DIMENSION/HATCH bỏ qua; SPLINE, khối INSERT chưa hỗ trợ (có cảnh báo).
- Vẽ đúng hình bản vẽ như CAD: nét liền, cung tròn thật (không chia đoạn), gốc máy ở góc dưới-trái, Y hướng lên.
  Thay cho vết nét đứt cũ. Chấm xanh = điểm xuyên (bắt đầu mỗi đường cắt).
- Ghép đoạn rời thành đường cắt liền (dung sai 0.01 mm), xét lồng nhau: cắt lỗ trước, viền ngoài sau, đường gần nhất trước.
  Chi tiết được đặt cách gốc máy 10 mm.
- Gán tốc độ: tốc độ cơ bản (3000 mm/min) → layer tên "F2500..." ghi đè → lỗ nhỏ (< 10 mm) giảm 50 %
  → mỗi cung giới hạn theo gia tốc hướng tâm v = √(a·r) (a = 2000 mm/s²).
- Xuất G-code (*.gcd, ASCII, CRLF) cho G-code control của Motion CPU: G90 G17 G61.1, G00/G01/G02/G03 + I J,
  F theo từng đoạn, M101/M102 bật/tắt laser, tọa độ 0.0001 mm, vòng tròn đủ chia 2 nửa.
- Mô phỏng Motion CPU: chạy chính file G-code đã xuất theo tốc độ F, vẽ phần đã cắt màu cam, đầu cắt, dòng N, F, laser,
  thanh tiến độ, tốc độ mô phỏng ×1/×2/×5/×10, Tạm dừng/Dừng.
- Thông tin: số đường cắt, số đoạn, chiều dài cắt, khổ chi tiết, thời gian ước tính; cảnh báo đường hở, chi tiết quá khổ.
- File mẫu samples/Mau_Tam_Lien_Ket.dxf (tấm 300 × 200, góc R10, 4 lỗ Ø8, lỗ Ø60, rãnh, lỗ chữ D) + G-code mẫu.
- Kiểm thử: 7 test mới (bulge, ghép đường, thứ tự cắt, tốc độ, G-code khứ hồi, mô phỏng).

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

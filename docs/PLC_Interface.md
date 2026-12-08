# Chương trình PLC chuẩn giao tiếp SCADA — MELSEC iQ-R (R02CPU)

Áp dụng cho **mọi trạm** (Trạm 01 – Cắt Laser, Trạm 02 – Hàn, Trạm 03 – Kiểm tra…).
Mỗi trạm dùng **cùng một chương trình PC_Interface và cùng bản đồ B/W**, chỉ khác địa chỉ IP.
SCADA khai báo bản đồ này trong `Scada.Core/Devices/StationTemplate.cs`.

## 1. Thông số CPU / Ethernet

| Mục | Giá trị |
|---|---|
| CPU | R02CPU (cổng Ethernet trên CPU) |
| Giao thức | MC Protocol (SLMP) 3E, **Binary**, TCP |
| Port | 5000 (mỗi trạm IP riêng: 192.168.3.11 / .12 / .13 …) |
| Own Node Settings → Enable/Disable Online Change | **Enable All (SLMP)** (nếu không, PLC từ chối ghi với mã 0055H) |
| Mô phỏng GX Simulator3 | IP 127.0.0.1, port 5511 (System 1, CPU 1) |

## 2. Bản đồ giao tiếp

### Đọc Bit (PLC → PC) — dải B0, 64 bit, chu kỳ 200 ms
| Địa chỉ | Tag | Ý nghĩa |
|---|---|---|
| B0 | Running | Máy đang chạy |
| B1 | AutoMode | ON = AUTO, OFF = MANUAL |
| B2 | WaitIn | Chờ phôi (dự phòng tính nút cổ chai) |
| B3 | WaitOut | Chờ xả (dự phòng) |
| B4 | LaserOn | Nguồn laser ON (trạm Laser) |
| B5 | ClampClosed | Xylanh kẹp đóng |
| B6 | DoorClosed | Cửa an toàn đóng |

### Quy ước khu dữ liệu (bắt buộc)
- **Khu PC** (Ghi Bit B100…, Ghi Word W100…): **chỉ SCADA ghi**. Chương trình PLC chỉ đọc, **không SET / RST / MOV vào khu PC**.
- **Khu PLC** (Đọc Bit B0…, Đọc Word W0…, Alarm W200…): chỉ PLC ghi. SCADA chỉ đọc.
- Nút nhấn nhả: SCADA ghi 1, giữ 0,5 s rồi tự ghi 0 → PLC dùng **sườn lên (LDP)**.
- Nút bật/tắt (B103 Chọn Auto): SCADA giữ trạng thái → PLC đọc mức (LD).
- Heartbeat: mỗi bên đảo 0 ↔ 1 trong khu của mình (PC: W100, PLC: W0); bên kia chỉ xét có thay đổi.

### Ghi Bit (PC → PLC) — dải B100, 64 bit
| Địa chỉ | Tag | Kiểu nút | Ý nghĩa |
|---|---|---|---|
| B100 | BtnStart | Nhấn nhả (SCADA xung 0,5 s, PLC dùng LDP) | START |
| B101 | BtnStop | Nhấn nhả | STOP |
| B102 | BtnReset | Nhấn nhả | Reset lỗi (xóa alarm W200) |
| B103 | AutoSelect | Bật/tắt (PC giữ) | Chọn Auto |
| B104 | BtnResetCount | Nhấn nhả, cấp Kỹ thuật | Xóa bộ đếm, tỉ lệ vận hành |

### Đọc Word (PLC → PC) — dải W0, 64 word, chu kỳ 200 ms
| Địa chỉ | Tag | Kiểu | Đơn vị |
|---|---|---|---|
| W0 | PlcHeartbeat | Int16, PLC đảo 0 ↔ 1 mỗi 0,5 s (SM412) | — |
| W2–W3 | CountIn | Int32 | pcs |
| W4–W5 | CountOut | Int32 | pcs |
| W6 | CycleTime | Int16 × 0.1 | s |
| W7 | CycleTimeStd | Int16 × 0.1 | s |
| W8 | Availability | Int16 × 0.1 | % |
| W10–W19 | Model | Chuỗi 20 ký tự ($MOV) | — |
| W20–W21 | PosX | Int32 × 0.01 (trạm Laser) | mm |
| W22–W23 | PosY | Int32 × 0.01 (trạm Laser) | mm |
| W24 | Frequency | Int16 | kHz |
| W25 | Power | Int16 | % |
| W26 | CutCount | Int16 | lần |
| W27 | AirPressure | Int16 × 0.01 | MPa |

### Ghi Word (PC → PLC) — dải W100, 32 word
| Địa chỉ | Tag | Ý nghĩa |
|---|---|---|
| W100 | (heartbeat PC) | SCADA đảo 0 ↔ 1 mỗi giây |
| W101 | PowerSet | Công suất đặt (%), cấp Kỹ thuật |
| W102 | FreqSet | Tần số đặt (kHz), cấp Kỹ thuật |
| W103 | ProgramNo | Số chương trình cắt, cấp Kỹ thuật |

### Alarm — dải W200, 16 alarm/word
| Bit | Nội dung | Mức |
|---|---|---|
| W200.0 | Dừng khẩn cấp | Heavy (Error) |
| W200.1 | Áp suất khí thấp | Light (Warning) |
| W200.2 | Cửa an toàn mở | Heavy |
| W200.3 | Lỗi servo | Heavy |
| W200.4 | Sắp hết vật liệu | Light |
| W200.F | PLC không nhận được heartbeat từ SCADA | Light |

Heavy = máy dừng (SCADA: viền đỏ nháy đến khi xác nhận). Light = máy vẫn chạy (SCADA: dải vàng).

> Các địa chỉ laser (B4–B6, W20–W27, W101–W103) là mẫu cho trạm Laser; chương trình `PLC_Tram_Chuan_R02.gx3` chưa ghi các ô này (SCADA hiện 0).

## 3. Chương trình PC_Interface (ladder, dạng danh sách lệnh)

Bộ nhớ nội bộ dùng: M0 (có Heavy alarm), T0 (chu kỳ máy mô phỏng), T1 (giám sát heartbeat PC),
C0 (đếm 10 chu kỳ), D0/D1 (giây tổng/giây chạy), D10–D15 (tính tỉ lệ), D20 (mặt nạ Heavy), D30 (heartbeat PC lần trước).
Mỗi rung một lệnh xuất để dễ đọc và dễ sửa. Project mẫu: `PLC_Tram_Chuan_R02.gx3` (138 step).

```
; 1. Heartbeat PLC → PC: W0 đảo 0 ↔ 1 theo xung 1 s (SM412), không tăng dần
LD    SM412
OUT   W0.0

; 2. Khởi tạo khi RUN: model, CT chuẩn
LD    SM402
$MOV  "14-ABCDEFGHIKMNOP" W10
LD    SM402
MOV   K123 W7

; 3. Chế độ Auto theo nút chọn của SCADA
LD    B103
OUT   B1

; 4. Có Heavy alarm (W200.0 / .2 / .3 → mặt nạ H000D)
LD    SM400
AND<> D20 K0
OUT   M0
LD    SM400
WAND  W200 H000D D20

; 5. START (chỉ khi Auto và không Heavy alarm) — bắt sườn lên, không reset B100
LDP   B100
AND   B1
ANI   M0
SET   B0

; 6. STOP / Heavy alarm / rời Auto → dừng
LDP   B101
RST   B0
LD    M0
RST   B0
LDI   B1
RST   B0

; 7. Reset lỗi
LDP   B102
MOV   K0 W200

; 8. Chu kỳ máy (mô phỏng 12.3 s; máy thật thay bằng tín hiệu xong chu kỳ)
LD    B0
ANI   T0
OUT   T0 K123

; 9. Đếm vào / ra (1/10 sản phẩm hao hụt để thử), cycle time
LD    T0
DINCP W2
LD    T0
OUT   C0 K10
LD    T0
MOV   K123 W6
LD    T0
ANI   C0
DINCP W4
LD    C0
RST   C0

; 10. Tỉ lệ vận hành = giây chạy / giây tổng × 1000
LD    SM412
INCP  D0
LD    SM412
AND   B0
INCP  D1
LD>   D0 K0
*     D1 K1000 D10
LD    SM400
MOV   D0 D12
LD    SM400
MOV   K0 D13
LD>   D0 K0
D/    D10 D12 D14
LD    SM400
MOV   D14 W8

; 11. Xóa bộ đếm
LDP   B104
DMOV  K0 W2
LDP   B104
DMOV  K0 W4
LDP   B104
DMOV  K0 D0          ; xóa D0, D1

; 12. Giám sát heartbeat PC (W100) → alarm W200.F sau 5 s đứng yên
LD=   W100 D30
OUT   T1 K50
LD<>  W100 D30
MOV   W100 D30
LD    T1
OUT   W200.F
```

Ghi chú:
- Mục 8–9 là **logic máy giả lập** để chạy thử. Máy thật: thay T0 bằng tín hiệu "xong chu kỳ" và đếm theo cảm biến vào/ra.
- Alarm W200.x: máy thật cho logic lỗi OUT/SET vào bit tương ứng. Khi thử, dùng GX Works3 → Device/Buffer Memory Batch Monitor để bật W200.0 (Heavy) hoặc W200.4 (Light).
- Tỉ lệ vận hành tính tối đa khoảng 9 giờ (D0 16-bit). Xóa bộ đếm đầu ca bằng B104.

## 4. Thêm trạm mới / đưa xuống PLC thật
1. Sao chép `PLC_Tram_Chuan_R02.gx3`, đổi IP trong Module Parameter → Own Node Settings (mẫu: 192.168.3.11 / 255.255.255.0).
2. PLC thật: Module Parameter → External Device Configuration → thêm "SLMP Connection Module", giao thức TCP, port 5000
   (GX Simulator3 không cần bước này).
3. SCADA → Cài đặt → Truyền thông → Thêm PLC (sao chép trạm đang chọn) → đổi Tên, Công đoạn, IP → Lưu.
4. Thẻ trạm tự xuất hiện ở trang Tổng quan.

# Tiêu chuẩn dự án MinhBuild SCADA

Tài liệu này là bộ tiêu chuẩn chung. Mọi thay đổi code phải tuân theo.

## Người dùng & cách làm việc
- Chủ dự án **không viết code**. Claude viết code, tự kiểm tra, rồi báo kết quả bằng tiếng Việt, dễ hiểu.
- Shell của Claude là máy ảo Linux, **không chạy được lệnh Windows**. Build/chạy trên Windows bằng cách:
  1. Claude viết file `.bat` trong `tools/`.
  2. Mở File Explorer (computer use), double-click file `.bat`.
  3. Đọc file `*_log.txt` mà file `.bat` ghi ra. File `*.done` báo đã chạy xong.
- Máy ảo và môi trường cloud **không tải được NuGet**. Chỉ Windows có mạng.

## Hướng dẫn / thông báo trên giao diện (yêu cầu của anh Minh, 2026-12-08)
- Ghi chú hướng dẫn, giải thích, thông báo phụ KHÔNG đặt trên giao diện; gom vào Hướng dẫn sử dụng (làm sau).
  Giao diện chỉ giữ nhãn, giá trị, lỗi cần sửa và kết quả thao tác.
- Trang Cài đặt: rời trang (mọi tab) mà chưa Lưu và áp dụng = tự hủy thay đổi, không thông báo.

## Môi trường
- Windows 11, .NET 10 SDK (LTS, hỗ trợ đến 11/2028), Git, VS Code.
- `dotnet`: `C:\Program Files\dotnet\dotnet.exe`. `git`: `C:\Program Files\Git\cmd\git.exe`.
- Cache NuGet: `D:\.nuget\packages` (ổ C: gần đầy).
- PLC chính: Mitsubishi (GX Works2/3). Camera: chưa chốt (máy có Cognex In-Sight).

## Công nghệ
| Phần | Chọn |
|---|---|
| Ngôn ngữ / nền tảng | C# / .NET 10, WPF, MVVM (CommunityToolkit.Mvvm, không dùng source generator) |
| PLC | Interface `IPlc`. Mitsubishi: MC Protocol 3E binary (TCP), tự viết, không dùng thư viện thương mại |
| Vision | Interface `IVisionDevice`. Chưa gắn hãng |
| Excel | ClosedXML. **Không** dùng Excel Interop, **không** dùng EPPlus |
| CAD (sắp tới) | ACadSharp (DXF/DWG) |
| Lịch sử | SQLite (Microsoft.Data.Sqlite) |
| Log | Serilog, file theo ngày trong `logs/` |
| Cấu hình | JSON trong `config/` |
| Kiểm thử | xUnit + PLC mô phỏng |

## Cấu trúc
```
MinhScada.slnx
config/            appsettings.json (copy cạnh exe khi build); plcs.json, users.json tạo khi chạy lần đầu
src/Scada.Core     Tag, alarm, cấu hình, interface (IPlc, IVisionDevice, IHistoryStore). Không phụ thuộc giao diện
src/Scada.Devices  Cài đặt thiết bị: Mitsubishi MC, PLC mô phỏng, vision mô phỏng
src/Scada.Data     JSON, SQLite, Excel (sau này CAD)
src/Scada.UI       WPF: Views (xaml), ViewModels, Services (AppHost), Resources/Theme.xaml
tests/Scada.Tests  Kiểm thử tự động
tools/             build.bat, run.bat, publish.bat, git_commit.bat
```

## Quy tắc code
1. Giao diện **không** gọi thẳng thiết bị: View → ViewModel → Core (TagService/AlarmService) → IPlc.
2. Mỗi thiết bị mới phải có **bản mô phỏng** để test không cần phần cứng.
3. **Không ghi cứng** thông số (IP, địa chỉ, ngưỡng) trong code: đưa vào `config/`.
4. Thao tác ghi PLC từ giao diện phải **hỏi xác nhận** (trừ nút nhấn điều khiển).
5. Mọi lỗi được ghi log. Không để phần mềm tự thoát vì lỗi.
6. `TreatWarningsAsErrors = true`: build phải **0 lỗi, 0 cảnh báo**.
7. Chữ trên giao diện: tiếng Việt có dấu. Tên biến, class: tiếng Anh. Chú thích code: tiếng Việt.
8. Màu chỉ lấy từ `Resources/Theme.xaml`: xanh = chạy/OK, vàng = cảnh báo, đỏ = lỗi/NG, xám = dừng.
9. Bất đồng bộ trong thư viện: dùng `ConfigureAwait(false)`.
10. Phiên bản NuGet đang để `*` (lấy bản mới nhất). Khi ổn định sẽ khóa phiên bản cụ thể.

## Quy trình mỗi lần sửa
1. Sửa code.
2. Chạy `tools\build.bat`. Đọc `tools\build_log.txt`: phải có `BUILD_EXIT=0` và `TEST_EXIT=0`.
3. Nếu có giao diện thay đổi: chạy `tools\run.bat`, chụp màn hình kiểm tra.
4. Ghi `CHANGELOG.md`, tăng `Version` trong `Directory.Build.props` khi phát hành.
5. Ghi `tools\commit_msg.txt` rồi chạy `tools\git_commit.bat`.

## Dải dữ liệu PC ↔ PLC (từ v0.2)
- Giao tiếp chỉ dùng **B (bit)** và **W (word)**, đánh số hex.
- Mỗi PLC có 5 dải: Đọc Bit, Ghi Bit (B) · Đọc Word, Ghi Word (W) · Alarm (B hoặc W, 16 alarm/word).
- Tag khai báo bằng **dải + vị trí (offset)**, không ghi địa chỉ cứng. Alarm khai báo bằng **số thứ tự + nội dung** (không được trống).
- Mỗi dải là 1 lần đọc liên tục (tự chia khi > 960 word), có chu kỳ đọc riêng.
- Heartbeat = 1 word trong dải Ghi Word (mặc định vị trí +0).
- Cấu hình: `config/plcs.json`. Đổi trong phần mềm (Cài đặt) → kiểm tra lỗi → sao lưu → áp dụng ngay.

## Phân quyền (từ v0.2)
- Xem < Vận hành (mặc định khi chưa đăng nhập) < Kỹ thuật < Quản trị. Bảng quyền: `Scada.Core/Security/UserLevel.cs`.
- Đổi địa chỉ, truyền thông, alarm, nhập tag, thoát phần mềm: Kỹ thuật. Quản lý tài khoản: Quản trị.
- Mọi thao tác thay đổi đều ghi nhật ký (bảng audit trong history.db).
- Tài khoản mặc định admin/admin, bắt buộc đổi mật khẩu lần đầu.

## Bản đồ trạm chuẩn (từ v0.3) — xem `docs/PLC_Interface.md`
- Mọi trạm dùng chung một bản đồ (`Scada.Core/Devices/StationTemplate.cs`) và chung chương trình PLC mẫu; chỉ khác IP/port.
- Đọc Bit B0: Running, B1 AutoMode · Ghi Bit B100: Start, B101 Stop, B102 Reset lỗi, B103 Chọn Auto, B104 Xóa bộ đếm.
- Đọc Word W0: heartbeat PLC, W2–W3 số vào, W4–W5 số ra (Int32), W6 CT, W7 CT chuẩn (×0.1 s), W8 tỉ lệ vận hành (×0.1 %), W10–W19 model (chuỗi 20 ký tự).
- Alarm W200: Error = Heavy (máy dừng, viền đỏ nháy đến khi xác nhận) · Warning = Light (máy vẫn chạy, dải vàng). Bit 15 = PLC mất heartbeat SCADA.
- CPU chuẩn: R02CPU. Cổng Ethernet CPU, MC Protocol 3E binary, bật Enable All (SLMP).

## Thẻ trạm (trang Tổng quan, từ v0.3)
- Mỗi kênh một nghĩa: viền + chữ góc phải = trạng thái máy (AUTO xanh lá · MANUAL xanh dương · HEAVY đỏ · KHÔNG RÕ xám nét đứt);
  chấm góc phải = kết nối (xanh nháy theo heartbeat PLC, xám đứng yên); độ sáng số liệu = độ mới; dải đáy = alarm/thông báo.
- Lưới tự co giãn: thẻ 380–520 px, số cột = độ rộng ÷ ~396. Bất thường lên đầu (Heavy → mất kết nối → Light). Bấm thẻ → Chi tiết trạm.

## Trang Chi tiết trạm & INTERFACE (từ v0.4)
- INTERFACE: PC_BIT = dải Ghi Bit, PC_WORD = dải Ghi Word, PLC_BIT = dải Đọc Bit, PLC_WORD = dải Đọc Word.
  Mỗi địa chỉ một dòng (không gộp tag 2 word), cột cố định, DEC / HEX / STRING. Ghi trực tiếp: chỉ dải PC, quyền Kỹ thuật.
- Khu giữa là khung mẫu: mô phỏng đường cắt (PosX/PosY), thông số (tag ShowOnDashboard), sản lượng, nút (Ghi Bit ShowOnDashboard).

## Bản vẽ DXF & Motion (từ v0.5)
- Lõi ở `Scada.Core/Cad`: `DxfReader` → `CutPlan.Build` (ghép, lồng nhau, thứ tự) → `CutTechnology.SpeedFor` → `CutPlan.ToGCode` → `MotionSimulator`.
- Tọa độ máy Y hướng lên; khi vẽ WPF lật Y (y_màn_hình = AreaHeight − y). Cung CCW của CAD vẫn dùng `SweepDirection.Counterclockwise` sau khi lật (đã kiểm chứng).
- G-code theo G-code control Motion CPU: file O***.gcd, đơn vị nhỏ nhất 0.0001 mm. Nạp vào Motion thật (FTP + Program load request) làm ở bản sau, cần xác nhận license G-code và phiên bản Motion OS.

## Cài đặt → Truyền thông (từ v0.6, bản vẽ đã duyệt)
- Danh sách trạm trái + form phải (StationEditViewModel). Kết nối chỉ IP 4 ô + Port; không có lựa chọn kiểu kết nối.
  GX Simulator3: tự nhập 127.0.0.1:5511. Dải địa chỉ nằm trong form trạm (không còn tab Vùng dữ liệu).
- Kiểm tra kết nối: MitsubishiMcPlc.ReadCpuTypeAsync (SLMP 0101) + đọc 1 word dải Đọc Word. Chỉ đọc.
- Motion CPU (R32MTCPU) không hỗ trợ SLMP: SCADA luôn nối Ethernet R02CPU.

## Trang Alarm (từ v0.7, bản vẽ đã duyệt)
- 3 tab: Đang xảy ra · Lịch sử · Danh sách Alarm. Danh sách Alarm không còn ở Cài đặt.
- AlarmDefinition: Code (người dùng đặt, không trùng trong trạm), No (bit), Text, Severity (Error=Heavy, Warning=Light), Causes, Steps, GuideEdited*.
- Mã/Bit/Nội dung/Mức độ chỉ đổi qua Excel (AlarmListExcel + AlarmImportPlanner). Excel KHÔNG có địa chỉ PLC.
- Hướng dẫn xử lý (chữ) sửa trực tiếp được — quyền Permissions.EditAlarms; lưu bằng AppHost.SaveDevicesAsync (không restart truyền thông).
- Lần thay đổi sau cùng được giữ; nhập Excel tính từ lúc nhấn nhập. Không có xử lý xung đột riêng.

## Alarm hệ thống (từ v0.8)
- Danh mục cố định Scada.Core/Alarms/SystemAlarms.cs: SYS-01..06 (mỗi trạm), PC-01..08 (máy tính, scope "PC"). Không có UPS, Vision.
- Khóa: SYS-01 = "{id}/CONN", SYS-03 = "{id}/COMWARN" (giữ cho lịch sử cũ), còn lại "{id}/SYS-0n", "PC/PC-0n".
- SYS do AlarmService.Evaluate; PC do UI/Services/PcMonitor (5 s) + AppHost (PC-04 cờ running.flag, PC-08 sao lưu).
- Hướng dẫn alarm hệ thống: Scada.Data/SystemGuideStore (config/system_guides.json), không nằm trong plcs.json.

## Quy ước màu sắc (từ v0.9.5, bản duyệt)
- Đỏ = dừng / lỗi nặng (STOP, Heavy, viền nút Xóa) · Vàng = cảnh báo (Light, viền Reset lỗi, thay đổi chưa lưu) ·
  Xanh lá = chạy / bình thường / ON (START, bật/tắt ON, kết nối tốt) · Xanh dương = thao tác chính / đang chọn ·
  Xám = không hoạt động / OFF / nút phụ · Mờ 40% = không được bấm (thiếu quyền, trạm mất kết nối, PLC dừng). Không mờ khi đang xử lý.
- Màu luôn kèm chữ / ký hiệu (●/○). Đỏ/vàng/xanh lá không dùng trang trí. Màu khai báo một chỗ: Resources/Theme.xaml.
- Nút Chi tiết trạm: TagDefinition.ButtonRole (Auto suy theo tên BtnStart/BtnStop/BtnReset). Thanh alarm: màu theo mức cao nhất, đèn nhấp nháy khi còn alarm chưa xác nhận.

## Cấp người dùng (từ v0.7.1)
- Hiển thị Cấp 1..4, số nhỏ = quyền cao: Admin=1, Engineer=2, Operator=3, Viewer=4 (enum giữ nguyên).
- Không viết "Kỹ thuật / Quản trị / Vận hành" trên giao diện: dùng Permissions.LevelName(level) (có tên tự đặt ở Cài đặt → Chung).

## Cột "Người dùng" (từ v0.9.6, bản duyệt)
- Nhật ký: AuditEntry.User = tên đăng nhập, Name = tên hiển thị lúc thao tác; màn hình dùng AuditEntry.Who ("Tên (login)").
  Ghi bằng AuditService.LogAsync (người đang dùng), LogSystemAsync ("Hệ thống"), LogFailedLoginAsync. Excel tách 2 cột.
- Người xác nhận alarm: UserService.CurrentLabel (cùng cách ghi).

## Đa ngôn ngữ (từ v0.4)
- Chuỗi trong `Scada.UI/Resources/Lang/{vi,en,ko}.xaml`. XAML: `{DynamicResource Khóa}`, code: `Loc.T("Khóa")`.
- Thêm chuỗi mới: thêm đủ 3 file. Chuỗi không bắt đầu bằng dấu `{`.

## Tiêu chuẩn bắt tay PC ↔ PLC
- Heartbeat PC → PLC: PC đảo word heartbeat 0 ↔ 1 (dải Ghi Word +0) mỗi giây. PLC thấy đứng yên > 5 s thì bật alarm bit 15.
- Heartbeat PLC → PC: PLC đảo W0 0 ↔ 1 (LD SM412 / OUT W0.0). SCADA chỉ xét "có thay đổi", INCP cũ vẫn chạy được. SCADA thấy đứng yên > 3 s = MẤT KẾT NỐI (kể cả PLC STOP mà mạng vẫn thông),
  sinh alarm "Mất kết nối PLC" (Heavy); alarm chỉ tắt khi đã kết nối lại liên tục 10 s.
- Khu PC (Ghi Bit/Word) chỉ SCADA ghi; PLC không SET/RST/MOV vào khu PC. Khu PLC chỉ PLC ghi.
- Nút nhấn nhả: SCADA ghi 1, giữ 0,5 s, ghi 0; PLC bắt sườn lên (LDP). Nút bật/tắt: SCADA giữ mức.
  Trạm mất kết nối / PLC dừng → SCADA không gửi lệnh.
- Alarm: bit = 1 là đang lỗi, nằm trong dải Alarm.
- Trigger vision (sắp tới): PLC bật Trigger → PC bật Busy → chụp/xử lý → ghi OK/NG + dữ liệu → bật Done → PLC tắt Trigger → PC tắt Done.

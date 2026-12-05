# Tiêu chuẩn dự án MinhBuild SCADA

Tài liệu này là bộ tiêu chuẩn chung. Mọi thay đổi code phải tuân theo.

## Người dùng & cách làm việc
- Chủ dự án **không viết code**. Claude viết code, tự kiểm tra, rồi báo kết quả bằng tiếng Việt, dễ hiểu.
- Shell của Claude là máy ảo Linux, **không chạy được lệnh Windows**. Build/chạy trên Windows bằng cách:
  1. Claude viết file `.bat` trong `tools/`.
  2. Mở File Explorer (computer use), double-click file `.bat`.
  3. Đọc file `*_log.txt` mà file `.bat` ghi ra. File `*.done` báo đã chạy xong.
- Máy ảo và môi trường cloud **không tải được NuGet**. Chỉ Windows có mạng.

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
config/            appsettings.json, tags.json (copy cạnh exe khi build)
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

## Tiêu chuẩn bắt tay PC ↔ PLC
- Heartbeat: PC tăng `D1000` mỗi giây (cấu hình được). PLC thấy đứng yên > 3 s thì báo lỗi PC.
- Nút nhấn: PC ghi 1 vào bit, PLC xử lý xong tự reset về 0.
- Alarm: bit = 1 là đang lỗi. Khai báo trong `tags.json` với `IsAlarm = true`.
- Trigger vision (sắp tới): PLC bật Trigger → PC bật Busy → chụp/xử lý → ghi OK/NG + dữ liệu → bật Done → PLC tắt Trigger → PC tắt Done.

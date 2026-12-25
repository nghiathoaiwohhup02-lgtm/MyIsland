# MyIsland

App Dynamic Island cá nhân cho Windows, viết bằng C# WPF (.NET 10).
Lấy ý tưởng từ [PixelPerch](https://github.com/Rover1218/PixelPerch); toàn bộ mã được viết mới,
không dùng mã, hình ảnh hay icon của dự án đó.

## Tính năng

Thanh kính mờ hình viên thuốc ở giữa mép trên màn hình chính. Trỏ chuột vào thì mở, rời ra thì đóng.
Khi thu gọn, đảo hiện giờ, bài đang phát hoặc đồng hồ đếm ngược, và báo khi đổi âm lượng, hết giờ hay tới giờ nhắc việc.

| Tab | Chức năng |
| --- | --- |
| Nhạc | Tên bài, ảnh bìa, thanh tua, âm lượng, chuyển giữa các app đang phát, lời chạy theo nhạc (tắt sẵn) |
| Tìm kiếm | Alt+Space: tìm ứng dụng, trang cài đặt, file; dán đường dẫn để mở |
| Mở nhanh | Kéo file, thư mục, app hoặc liên kết web vào đảo; bấm để mở |
| Ghi chú | Tự lưu khi gõ |
| Việc | Thêm việc bằng câu tự nhiên, ví dụ `gọi mẹ 6h tối mai`; việc trễ hạn có màu đỏ |
| Lịch | Lịch tháng và lời nhắc theo ngày |
| Clipboard | 100 đoạn chữ vừa chép, có ghim và tìm; chỉ giữ trong bộ nhớ |
| Điều khiển | Âm lượng, độ sáng, chụp màn hình và lối tắt tới cài đặt Windows |
| Tiện ích | Thời tiết, hẹn giờ, dung lượng ổ đĩa |

Đảo tự ẩn khi có app toàn màn hình. Biểu tượng ở khay hệ thống có mục ẩn/hiện đảo và thoát.

**Ảnh chụp màn hình:** để vẽ nền kính mờ, đảo phải chụp vùng màn hình phía sau nó (ảnh chỉ nằm trong bộ nhớ).
Vì vậy mặc định đảo không xuất hiện trong ảnh chụp hay khi chia sẻ màn hình. Muốn thấy đảo trong ảnh chụp thì bật
*Hiện đảo trong ảnh chụp màn hình* ở khay hệ thống; khi đó nền chỉ cập nhật mỗi giây.

**Dữ liệu gửi ra mạng:** tên thành phố tới Open-Meteo khi xem thời tiết; tên bài và ca sĩ tới lrclib.net khi bật *Lời*.

Dữ liệu và `log.txt` nằm ở `%APPDATA%\MyIsland`.

## Dock

Dock kính mờ thay taskbar Windows, bật/tắt ở menu khay hệ thống hoặc menu chuột phải của dock.

- App ghim (lần đầu lấy theo taskbar) và app đang chạy. Bấm để mở, chuyển tới hoặc thu nhỏ; Shift+bấm hay bấm nút giữa để mở thêm cửa sổ.
- Kéo để sắp xếp, kéo file thả lên app để mở bằng app đó, chuột phải để ghim hoặc đóng.
- Nút Start, tìm kiếm, âm lượng, pin, đồng hồ, thông báo. Nút `^` hiện tạm taskbar Windows để dùng khay hệ thống.

Dock chỉ ẩn cửa sổ taskbar, không đổi thiết lập nào của Windows. Taskbar hiện lại khi tắt dock, thoát, gỡ app,
hoặc khi app bị tắt đột ngột (nhờ một tiến trình canh). Hiện chỉ hỗ trợ màn hình chính, chưa có ảnh xem trước cửa sổ.

## Cài, cập nhật, gỡ

Cần Windows 10 bản 2004 trở lên để có kính mờ; bản cũ hơn (từ 1809) dùng nền màu đặc.

- **Cài:** tải `MyIsland.exe` ở trang **Releases**, chạy rồi chọn *Có*. Chỉ cần làm một lần.
  App nằm ở `%LOCALAPPDATA%\Programs\MyIsland`, không cần quyền quản trị.
- **Cập nhật:** bản đã cài kiểm tra GitHub Releases mỗi 30 phút. Có bản mới thì app tải sẵn, đối chiếu mã SHA-256 rồi báo;
  bấm vào thông báo hoặc nút *Cập nhật* trên đảo là xong. Việc này chỉ chạy được khi repo công khai.
  Mở một bản mới bằng tay cũng tự thay bản đang chạy.
- **Gỡ:** Cài đặt Windows → Ứng dụng → MyIsland, hoặc *Gỡ cài đặt...* ở khay hệ thống. App hỏi bạn muốn giữ hay xóa ghi chú.

**Phát hành bản mới:** tăng `<Version>` trong `src/MyIsland/MyIsland.csproj` rồi đưa vào nhánh `main`.
GitHub tự phát hành khi bản đó qua hết mọi kiểm tra; số phiên bản không đổi thì không phát hành.

## Phát triển

```powershell
dotnet run --project src/MyIsland
dotnet test tests/MyIsland.Tests
```

Mỗi lần push, GitHub Actions dùng thử app trên Windows (`.github/ui-check.ps1`) và thử trọn vòng
cài, cập nhật, gỡ (`.github/install-check.ps1`).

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

## Chạy

Tải bản build sẵn: tab **Actions** → lần build mới nhất → **Artifacts** → `MyIsland-win-x64`,
giải nén rồi chạy `MyIsland.exe` (đã kèm .NET). Cần Windows 10 bản 2004 trở lên để có kính mờ;
bản cũ hơn (từ 1809) dùng nền màu đặc.

App không tự tải bản mới. Khi có bản mới, tải về và mở lên: bản đang chạy tự lưu rồi thoát, dữ liệu giữ nguyên.
Số phiên bản hiện trên đảo lúc khởi động và ở đầu menu khay hệ thống.

Tự build, cần .NET 10 SDK:

```powershell
dotnet run --project src/MyIsland
```

Kiểm tra tự động: `dotnet test tests/MyIsland.Tests`. Mỗi lần push, GitHub Actions còn chạy
`.github/ui-check.ps1` để dùng thử app bằng chuột và bàn phím trên Windows.

## Chưa làm

- Dock thay taskbar.

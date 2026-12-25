# MyIsland

App Dynamic Island cá nhân cho Windows, viết bằng C# WPF (.NET 10).
Lấy ý tưởng từ [PixelPerch](https://github.com/Rover1218/PixelPerch); toàn bộ mã được viết mới,
không dùng mã, hình ảnh hay icon của dự án đó.

> Trạng thái: đã biên dịch được (0 lỗi, 0 cảnh báo), **chưa chạy thử trên Windows**.

## Tính năng

- Thanh nhỏ ở giữa mép trên màn hình chính, trỏ chuột vào thì mở, rời ra thì đóng.
- **Nhạc**: tên bài, ca sĩ, ảnh bìa, nút trước/phát/tiếp cho app nhạc đang chạy.
- **Mở nhanh**: kéo file, thư mục, app hoặc liên kết web vào đảo; bấm để mở.
- **Ghi chú**: tự lưu khi gõ, Esc để đóng.
- Tự ẩn khi có app toàn màn hình trên cùng màn hình.
- Biểu tượng ở khay hệ thống: ẩn/hiện đảo, thoát.

Icon là icon mặc định của Windows. Dữ liệu và `log.txt` nằm ở `%APPDATA%\MyIsland`.

## Chạy

Tải bản build sẵn: tab **Actions** → lần build mới nhất → **Artifacts** → `MyIsland-win-x64`,
giải nén rồi chạy `MyIsland.exe` (đã kèm .NET).

Tự build:

Cần Windows 10 bản 1809 trở lên và .NET 10 SDK.

```powershell
dotnet run --project src/MyIsland
```

## Chưa làm

- Nền kính mờ (làm sau khi các tính năng trên chạy ổn).
- Dock thay taskbar.

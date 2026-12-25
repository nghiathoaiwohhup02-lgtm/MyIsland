# MyIsland

Dock kiểu Mac cho Windows, viết bằng C# WPF (.NET 10), kèm các bảng tiện ích mở ngay phía trên dock.

Ý tưởng lấy từ [PixelPerch](https://github.com/Rover1218/PixelPerch) (giấy phép MIT). Mã của MyIsland được viết mới, nhưng có
đọc mã PixelPerch để học cách xử lý phần màn hình taskbar giữ chỗ và cách dock tự ẩn. Icon không dùng hình của Apple hay
PixelPerch: chúng được vẽ từ phông icon của Windows và icon của chính từng app, đặt vào khuôn bo cong chung.

## Dock

- Kính kiểu Liquid Glass: trong, bẻ cong hình phía sau ở mép và có viền bắt sáng. Hiệu ứng được tự vẽ mô phỏng.
- Icon phóng to dần theo chuột, nảy lên khi đang mở app, có chấm dưới app đang chạy.
- Mỗi màn hình có một dock, cỡ tính theo màn hình đó (đã kể Scale) và chỉnh riêng được bằng thanh trượt ở menu chuột phải; chuyển động chạy theo tần số quét (120, 144 Hz...).
- App ghim lần đầu lấy theo taskbar. Kéo để sắp xếp, kéo hẳn ra ngoài để bỏ ghim, thả file lên app để mở bằng app đó.
- Chuột phải vào app: chọn cửa sổ, mở cửa sổ mới, giữ trong dock, **Đổi icon...** bằng ảnh của bạn (png, ico, jpg), thoát.
- Chuột phải vào nút Start để dùng ảnh tài khoản Windows hoặc ảnh bất kỳ làm icon. Ảnh chỉ lưu trên máy.
- **Biểu tượng ẩn:** mở bảng icon ẩn của Windows (mũi tên `^` trên taskbar) ngay trên dock, chuột phải vào app để thoát như bình thường.
- Bên phải còn có Điều khiển (rê chuột vào thấy ngày giờ) và Thùng rác. Các bảng khác mở bằng tab trong bảng Điều khiển.
- Dock luôn ẩn; chạm chuột vào mép dưới màn hình nào thì dock ở màn hình đó trượt lên. Đổi được ở menu chuột phải.
- Chuột phải vào chỗ trống của dock: biểu tượng ẩn, khởi động cùng Windows, kiểm tra bản mới, tắt dock, gỡ cài đặt.

Dock ẩn taskbar Windows và cho cửa sổ phóng to dùng cả phần màn hình của nó, nhưng không đổi thiết lập nào được Windows lưu lại.
Taskbar trở về như cũ khi tắt dock, thoát, gỡ app, hoặc khi app bị tắt đột ngột (nhờ một tiến trình canh).

## Các bảng

Bấm Điều khiển trên dock để mở, bấm lại, bấm ra ngoài hoặc nhấn Esc để đóng.

| Tab | Chức năng |
| --- | --- |
| Việc | Thêm việc bằng câu tự nhiên, ví dụ `gọi mẹ 6h tối mai`; việc trễ hạn có màu đỏ |
| Lịch | Lịch tháng và lời nhắc theo ngày |
| Điều khiển | Giờ, pin, âm thanh, độ sáng (tự ẩn khi màn hình không cho chỉnh), mạng, Bluetooth, chụp màn hình, biểu tượng ẩn |
| Tiện ích | Thời tiết, hẹn giờ, dung lượng ổ đĩa |

**Ảnh chụp màn hình:** để vẽ nền kính mờ, app phải chụp vùng màn hình phía sau nó (ảnh chỉ nằm trong bộ nhớ). Vì vậy mặc định
dock và các bảng không xuất hiện trong ảnh chụp hay khi chia sẻ màn hình. Muốn thấy chúng thì chọn *Hiện dock trong ảnh chụp
màn hình* ở menu chuột phải; khi đó nền chỉ cập nhật mỗi giây.

**Dữ liệu gửi ra mạng:** tên thành phố tới Open-Meteo khi xem thời tiết;
lượt kiểm tra bản mới tới GitHub.

Dữ liệu và `log.txt` nằm ở `%APPDATA%\MyIsland`.

## Cài, cập nhật, gỡ

Cần Windows 10 bản 2004 trở lên để có kính mờ; bản cũ hơn (từ 1809) dùng nền màu đặc.

- **Cài:** tải `MyIsland.exe` ở trang **Releases**, chạy rồi chọn *Có*. Chỉ cần làm một lần.
  App nằm ở `%LOCALAPPDATA%\Programs\MyIsland`, không cần quyền quản trị.
- **Cập nhật:** bản đã cài kiểm tra GitHub Releases mỗi 10 phút. Có bản mới thì app tải sẵn, đối chiếu mã SHA-256 rồi báo;
  bấm vào thông báo hoặc icon *Cập nhật* trên dock là xong. Việc này chỉ chạy được khi repo công khai.
  Mở một bản mới bằng tay cũng tự thay bản đang chạy.
- **Gỡ:** Cài đặt Windows → Ứng dụng → MyIsland, hoặc *Gỡ cài đặt...* ở menu chuột phải của dock. App hỏi bạn muốn giữ hay xóa dữ liệu đã lưu.

**Phát hành bản mới:** tăng `<Version>` trong `src/MyIsland/MyIsland.csproj` rồi đưa vào nhánh `main`.
GitHub tự phát hành khi bản đó qua hết mọi kiểm tra; số phiên bản không đổi thì không phát hành.

## Phát triển

```powershell
dotnet run --project src/MyIsland
dotnet test tests/MyIsland.Tests
```

Mỗi lần push, GitHub Actions dùng thử app trên Windows (`.github/ui-check.ps1`) và thử trọn vòng
cài, cập nhật, gỡ (`.github/install-check.ps1`).

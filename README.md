# ULink

Xem pin tay cầm DualSense (PS5) và các thiết bị USB, Bluetooth khác ngay trên taskbar Windows 11.

![Taskbar](docs/taskbar.png)

<img src="docs/home-light.png" width="300" alt="Bảng ULink, giao diện sáng"> <img src="docs/home-dark.png" width="300" alt="Bảng ULink, giao diện tối">

*Ảnh dùng dữ liệu mẫu.*

## Tính năng

- % pin, trạng thái sạc, thời gian còn lại và nhiệt độ của DualSense / DualSense Edge, qua cáp hoặc Bluetooth
- Mục riêng cho tai nghe, đồng hồ, chuột và thiết bị USB khác; bấm nút ghim để chọn một thiết bị hiện trên taskbar
- Số % tay cầm chạy liên tục, tụt hoặc tăng dần thay vì nhảy từng 10%
- Thời lượng theo giờ và phút, tính riêng cho lúc chơi, lúc để yên, lúc sạc và lúc vừa sạc vừa chơi
- Báo khi pin yếu, chạy cùng Windows, tự theo giao diện sáng / tối của Windows
- Tiếng Anh và tiếng Việt, đổi trong Settings
- Một file `.exe` nhỏ, không cần cài thêm gì, không kết nối mạng

## Cài đặt

Tải `ULink.exe` ở mục [Releases](../../releases) rồi chạy. File chưa có chữ ký số nên SmartScreen có thể hiện cảnh báo; nếu muốn chắc chắn, hãy tự build từ mã nguồn.

- **Bấm** vào số pin để mở bảng chi tiết, **kéo ngang** để đổi chỗ, **chuột phải** để mở menu nhanh.
- **Nút ghim** cạnh mỗi thiết bị chọn thiết bị hiện trên taskbar. Mỗi lần chỉ ghim được một; ban đầu là tay cầm.
- Xem thử không cần thiết bị: `ULink.exe --demo`

## Tự build

Chạy `build.bat`. Script dùng trình biên dịch C# có sẵn trong Windows.

## Giới hạn nên biết

- **Số % tay cầm là ước lượng.** Tay cầm chỉ gửi nấc 10%. Đúng lúc nó đổi nấc thì mức pin được biết khá chính xác; ở giữa hai nấc, ULink tính tiếp theo tốc độ đo được. Bảng chi tiết luôn ghi sai số, từ khoảng ±5% lúc mới bật xuống ±1% ngay sau khi đổi nấc.
- **Thời lượng ban đầu là tạm tính.** Sau khi theo dõi trọn một nấc, app dùng tốc độ thật của tay cầm bạn và chính xác dần sau vài lần dùng.
- **Nhiệt độ cần hiệu chuẩn.** Sony không công bố đơn vị của cảm biến, nên app chưa hiện °C cho tới khi bạn nhập một nhiệt độ thật. Bấm vào ô Temperature để nhập. Đây là nhiệt độ bên trong tay cầm, không phải của riêng viên pin.
- **Thiết bị khác chỉ có % nếu Windows đọc được.** Nhiều đồng hồ và tai nghe cắm USB chỉ sạc mà không gửi mức pin; chúng hiện là "Không báo pin".
- **Bluetooth:** để đọc pin, app chuyển tay cầm sang chế độ báo cáo đầy đủ. Vài game cũ dùng DirectInput có thể nhận sai nút cho tới khi kết nối lại; tắt được trong Settings.
- Nếu DS4Windows hoặc HidHide đang ẩn tay cầm, ULink có thể không đọc được.
- Windows 11 không có API đặt nội dung lên taskbar. ULink dùng một cửa sổ trong suốt bám theo taskbar chính; nếu nó che biểu tượng khác, hãy kéo ngang sang chỗ trống.

Cài đặt nằm ở `%APPDATA%\ULink`.

## Cách tính pin

`src/PadBattery.cs` giữ bốn tốc độ (chơi / để yên, dùng pin / đang sạc) và độ dài riêng của từng nấc, vì pin không tụt đều. Mỗi lần thấy trọn một nấc, app so thời gian thật với dự đoán rồi chỉnh lại. Khi vừa cắm hoặc rút sạc, 3 phút đầu không được dùng để học vì số đo của tay cầm có thể nhảy.

## Nguồn tham khảo

- [hid-playstation.c](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-playstation.c) (Linux): bố cục gói tin và cách tính mức pin
- [Game Controller Collective Wiki](https://controllers.fandom.com/wiki/Sony_DualSense/Data_Structures): vị trí byte nhiệt độ

---

**English:** ULink shows DualSense battery, estimated time left and temperature on the Windows 11 taskbar, plus other USB/Bluetooth devices that report a battery level to Windows. English and Vietnamese interface. Single exe, no dependencies; run `build.bat` to build.

ULink không liên kết với Sony. Hình tay cầm và logo trong `assets/` được vẽ riêng cho dự án. Giấy phép [MIT](LICENSE).

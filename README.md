# ULink

Xem pin tay cầm DualSense (PS5) và các thiết bị USB, Bluetooth khác ngay trên taskbar Windows 11.

![Taskbar](docs/taskbar.png)

<img src="docs/panel.png" width="360" alt="Bảng chi tiết">

*Ảnh dùng dữ liệu mẫu.*

## Tính năng

- % pin, trạng thái sạc, thời gian còn lại và nhiệt độ của DualSense / DualSense Edge, qua cáp hoặc Bluetooth
- Mục riêng cho tai nghe, đồng hồ, chuột và thiết bị USB khác; chọn thiết bị nào được hiện trên taskbar
- Thời lượng được học từ chính lần dùng thật của từng thiết bị
- Báo khi pin yếu, chạy cùng Windows, theo giao diện sáng / tối
- Một file `.exe` nhỏ, không cần cài thêm gì, không kết nối mạng

## Cài đặt

Tải `ULink.exe` ở mục [Releases](../../releases) rồi chạy. File chưa có chữ ký số nên SmartScreen có thể hiện cảnh báo; nếu muốn chắc chắn, hãy tự build từ mã nguồn.

- **Bấm** vào số pin để mở bảng chi tiết, **kéo ngang** để đổi chỗ, **chuột phải** để mở tuỳ chọn.
- Xem thử không cần thiết bị: `ULink.exe --demo`

## Tự build

Chạy `build.bat`. Script dùng trình biên dịch C# có sẵn trong Windows.

## Giới hạn nên biết

- **Pin theo nấc 10%.** Tay cầm chỉ gửi mức 0–10, nên `75%` nghĩa là "trong khoảng 70–79%".
- **Thời lượng ban đầu là tạm tính** (8 giờ mỗi lần sạc). Sau khi thấy trọn một nấc pin, app chuyển sang số đo thật.
- **Nhiệt độ cần hiệu chuẩn.** Sony không công bố đơn vị của cảm biến, nên app hiện giá trị thô cho tới khi bạn nhập một nhiệt độ thật. Đây là nhiệt độ bên trong tay cầm, không phải của riêng viên pin.
- **Thiết bị khác chỉ có % nếu Windows đọc được.** Nhiều đồng hồ và tai nghe cắm USB chỉ sạc mà không gửi mức pin; chúng hiện là "Không báo pin".
- **Bluetooth:** để đọc pin, app chuyển tay cầm sang chế độ báo cáo đầy đủ. Vài game cũ dùng DirectInput có thể nhận sai nút cho tới khi kết nối lại; tắt được trong Tuỳ chọn.
- Nếu DS4Windows hoặc HidHide đang ẩn tay cầm, ULink có thể không đọc được.
- Windows 11 không có API đặt nội dung lên taskbar. ULink dùng một cửa sổ trong suốt bám theo taskbar chính.

Cài đặt nằm ở `%APPDATA%\ULink`.

## Nguồn tham khảo

- [hid-playstation.c](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-playstation.c) (Linux): bố cục gói tin và cách tính mức pin
- [Game Controller Collective Wiki](https://controllers.fandom.com/wiki/Sony_DualSense/Data_Structures): vị trí byte nhiệt độ

---

**English:** ULink shows DualSense battery, estimated time left and temperature on the Windows 11 taskbar, plus other USB/Bluetooth devices that report a battery level to Windows. Single exe, no dependencies; run `build.bat` to build.

ULink không liên kết với Sony. Giấy phép [MIT](LICENSE).

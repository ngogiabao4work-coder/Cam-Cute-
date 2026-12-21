# Cam-Cute-

Bé Cam là thú cưng trên desktop Windows. Rê chuột lên Cam khoảng hai giây để bé cổ vũ. Muốn xem một tiểu phẩm ngay, nhấn chuột phải → **Làm trò → Tấu hài đi Cam!**

![Cam tập làm mặt lạnh](docs/preview-comedy.png) ![Cam xin làm trợ lý](docs/preview-cat.png)

## Chạy trên Windows x64

1. Tải mã nguồn và giải nén vào một thư mục có quyền ghi. Dùng Windows 10/11 với .NET Framework 4.8 và Windows PowerShell.
2. Chạy `build-and-check.cmd` để biên dịch và kiểm tra ngoại tuyến. Kết quả nằm ở `build-log.txt` và `src\test-result.txt`.
3. Mở `src\Cam-Usage-v2.exe`. Kéo để di chuyển bé. Chuột phải để chọn kích cỡ, trò chơi hoặc thoát.

## Canh màn hình

Chuột phải Cam → **Canh màn hình → Chọn vùng…** để canh hình đổi, vùng yên sau khi có hoạt động, chữ xuất hiện hoặc biến mất, màu đích hay số qua ngưỡng. Mỗi phiên chỉ báo một lần. Giữ vùng nhìn thấy khi làm việc bên cạnh. Mặc định tắt, OCR Việt và Anh chạy cục bộ. [Cách canh Codex và tải xuống](CANH-MAN-HINH.md)

## Chơi cùng Cam

- **Bé Cam chơi → Tự đi chơi** cho phép bé đi dạo và tự diễn khi người dùng đang ở máy. Sau màn đầu, Cam đợi khoảng 3–6 phút và chọn lúc rảnh để diễn tiếp. Bé xáo lại sau mỗi vòng 20 tiểu phẩm.
- **Bé Cam chơi → Nói chuyện** điều khiển bong bóng lời thoại. Khi tắt, Cam diễn tiểu phẩm bằng nét mặt và cử chỉ.
- **Hẹn giờ tập trung** có các phiên 15, 25 hoặc 50 phút và 5 phút nghỉ. Cam đứng yên trong lúc tập trung.
- **Tìm con trỏ** cho phép lắc chuột ngang để hiện vòng sáng.
- **Cam nhớ gì?** có tìm kiếm tiếng Việt, thống kê thời gian dùng ứng dụng, mốc tài liệu và ghi chú. Ghi tự động mặc định tắt. Khi bật, có thể chọn riêng ứng dụng được lưu tiêu đề. Trình duyệt chỉ lưu tên. Dùng **Cài đặt** để đổi thời hạn lưu hoặc xóa lịch sử.

## Dữ liệu và cập nhật

Cam lưu tùy chọn và bộ nhớ cục bộ tại `%LOCALAPPDATA%\CamUsage`. Bấm trái để xem hạn mức Codex 5 giờ và tuần nếu đã cài và đăng nhập Codex CLI. Bấm bảng để xem giờ đặt lại. Cam dùng Codex CLI cục bộ để làm mới hạn mức.

Cam theo dõi mã nguồn trong `src` khi chạy. Thay đổi tệp nguồn sẽ kích hoạt biên dịch và khởi động lại qua `cap-nhat-cam.cmd`. Đóng Cam trước khi chỉnh sửa nếu muốn chủ động chọn lúc chạy bản mới.

Lời thoại nằm trong [CamLines.cs](src/CamLines.cs), các tiểu phẩm và nét mặt mới trong [CamComedy.cs](src/CamComedy.cs). Có thể chạy `src\Cam-Usage-v2.exe --check-live` để kiểm tra thêm với Codex trên máy.

Ý tưởng hẹn giờ từ [Dorodoro](https://github.com/PyromancerBoom/dorodoro) và [iPet](https://github.com/Cloudstill/iPet), tìm con trỏ từ [PowerToys](https://github.com/microsoft/PowerToys).

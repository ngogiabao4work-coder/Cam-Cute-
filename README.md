# Bé Cam · Thú cưng trên desktop Windows

Bé Cam là thú cưng trên desktop Windows. Rê chuột lên Cam khoảng hai giây để bé cổ vũ. Muốn xem một tiểu phẩm ngay, nhấn chuột phải → **Làm trò → Tấu hài đi Cam!**

![Cam tập làm mặt lạnh](docs/preview-comedy.png) ![Cam xin làm trợ lý](docs/preview-cat.png)

## Chọn việc cho Cam

Sau khi [mở Cam trên Windows](#chạy-trên-windows-x64), nhấn chuột phải vào Cam để thử các thao tác sau.

| Khi bạn muốn… | Chọn trong menu | Kết quả |
| --- | --- | --- |
| Nghỉ mắt một chút | **Làm trò → Tấu hài đi Cam!** | Cam diễn một tiểu phẩm ngay trên desktop. |
| Tập trung làm việc | **Hẹn giờ tập trung** | Chọn phiên 15, 25 hoặc 50 phút. |
| Biết khi tải tệp xong | **Canh màn hình → Chọn vùng…** | Chọn vùng trạng thái và đặt điều kiện khi chữ hoàn tất xuất hiện. Cam báo một lần khi điều kiện khớp. |
| Biết khi Codex cần bạn | **Canh Codex chạy nền → Bật và kết nối Codex…** | Cam nhận sự kiện từ Codex sau khi kết nối. |

**Thử canh một lượt tải** bằng cách chọn phần có dòng trạng thái, nhập đúng chữ sẽ hiện khi tải xong và giữ vùng đó nhìn thấy được. Nếu bạn thu nhỏ cửa sổ, Cam sẽ mất dấu dòng chữ cần theo dõi.

## Chạy trên Windows x64

1. Tải mã nguồn và giải nén vào một thư mục có quyền ghi. Dùng Windows 10/11 với .NET Framework 4.8 và Windows PowerShell.
2. Chạy `build-and-check.cmd` để biên dịch và kiểm tra ngoại tuyến. Kết quả nằm ở `build-log.txt` và `src\test-result.txt`.
3. Mở `src\Cam-Usage-v2.exe`. Kéo để di chuyển bé. Chuột phải để chọn kích cỡ, trò chơi hoặc thoát.

## Canh Codex chạy nền

Chuột phải Cam → **Canh Codex chạy nền → Bật và kết nối Codex…**. Trong Codex, vào **Settings → Hooks** để xem và duyệt bốn mục kết thúc bằng `CamCodexHook.exe --cam-codex-hook`. Gửi yêu cầu mới sau khi duyệt. Nếu cửa sổ đang mở chưa nạp thay đổi, mở cuộc trò chuyện mới hoặc khởi động lại Codex khi tiện. [Hướng dẫn Hooks của Codex](https://developers.openai.com/codex/hooks/)

- Em có thể thu nhỏ Codex hoặc che cửa sổ. Cam nhận tín hiệu từ những phiên Codex cục bộ dùng chung cấu hình, kể cả CLI. Menu hiển thị số lượt đang theo dõi và tín hiệu mới nhất từ khi mở Cam. Cam đổi nét mặt khi nhận yêu cầu, nhắc khi Codex xin phép, nhảy mừng khi có phản hồi và báo riêng khi em ngắt lượt. Kết thúc lượt trả lời chưa đảm bảo công việc thành công. Phiên bản đã thử thiếu sự kiện báo lỗi riêng.
- **Tạm dừng** ngắt nhận tín hiệu tới khi bấm **Tiếp tục** hoặc mở lại Cam. **Tắt và gỡ hook của Cam** xóa các mục do bản Cam ở đường dẫn này đăng ký. Gỡ trước khi dời thư mục hoặc quay lui. **Đọc lại cấu hình** cập nhật trạng thái đăng ký sau khi em chỉnh hooks.json. Khi tập trung hoặc tắt thoại, xem kết quả trong menu. Canh màn hình chạy độc lập.
- Khi bật kết nối, Cam thêm UserPromptSubmit, PermissionRequest, Stop và Interrupt vào hooks.json trong CODEX_HOME (mặc định là %USERPROFILE%\.codex). Bản sao ban đầu nằm ở hooks.json.before-cam nếu đã có tệp. Codex gửi JSON cho helper qua stdin, có thể gồm lời nhắn và đầu vào công cụ. Helper chỉ lấy loại sự kiện, mã phiên, mã lượt và dấu hiệu tác nhân phụ. Cam nhận mã sự kiện và mã đối chiếu băm qua thông điệp Windows, lưu tối đa 256 lượt trong RAM. Đường báo này không chụp ảnh, lưu hội thoại, gọi mạng hay tự phê duyệt thao tác.
- `build-and-check.cmd` kiểm thử bằng hồ sơ tạm và helper thực với sự kiện giả. Xem `src/codex-checks.txt`. Có thể đăng ký hoặc gỡ khi Cam đang đóng bằng `src\Cam-Usage-v2.exe --install-codex-watch` hoặc `--remove-codex-watch`. Việc duyệt thuộc về người dùng trong Codex.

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

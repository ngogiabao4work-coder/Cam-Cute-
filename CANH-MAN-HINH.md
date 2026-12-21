# Bé Cam · Canh màn hình

Mở bé Cam như thường lệ. Chuột phải vào Cam, chọn **Canh màn hình** ở đầu menu.

## Chờ Codex yên 30 giây

1. Để Codex cạnh cửa sổ làm việc. Dời Cam ra ngoài vùng định khoanh.
2. Chuột phải Cam → **Canh màn hình → Chọn vùng…**. Kéo quanh vài dòng cuối có nội dung thay đổi. Tránh đồng hồ, dấu ba chấm động, con trỏ nhấp nháy và video. Thả chuột rồi đưa con trỏ ra khỏi vùng. Kéo ngược cũng được. Nhấn Esc để hủy.
3. Giữ **Yên sau khi có thay đổi**, **30** giây, kiểm tra mỗi **2 giây**. Bấm **Xem và đọc thử** nếu muốn xem vùng. Bấm lại để so tỷ lệ điểm ảnh đổi. Chọn **Bắt đầu**.
4. Chuyển sang cửa sổ bên cạnh và giữ vùng đã chọn hiện rõ. Mở lại menu để xem điều kiện, giờ mẫu tốt gần nhất, trạng thái chờ chuyển động hoặc số giây đã yên. Vùng tĩnh từ đầu sẽ chờ tới khi có hoạt động đủ rõ.
5. Cam báo một lần khi đã quan sát đủ thời gian yên. Em vẫn cần xem Codex để biết công việc đã xong hay đang chờ. Nếu đang tập trung hoặc tắt thoại, đọc kết quả ở menu.

**Tạm dừng** ngắt phép đo. **Tiếp tục** kiểm tra lại nguồn và lập mốc mới. Dời phần che đi trước khi tiếp tục. Nếu cửa sổ đã di chuyển, đổi màn hình, bị đóng hoặc thay bố cục, dùng **Chọn lại…**. Hủy sửa trả lại trạng thái trước đó. **Dừng** hủy cả OCR đang chạy. Sau khi có kết quả, **Canh lại** mở cấu hình để em xác nhận rồi đặt mốc mới, **Đóng** xóa phiên.

## Bốn cách canh khác

| Mục | Cách dùng |
|---|---|
| Số qua ngưỡng | Khoanh riêng số tải xuống và dấu %, chừa lề. Chọn **Tăng đến**, nhập **100**, đơn vị **%**. Bấm đọc thử để xem Cam hiểu đúng số, rồi **Bắt đầu** khi còn dưới 100%. Cần hai mẫu dưới ngưỡng và hai mẫu đạt ngưỡng. Có thể chọn **Giảm đến** hoặc đơn vị khác. Chọn quy ước thập phân cho số như 1.000. |
| Chữ xuất hiện hoặc biến mất | Giữ dấu tiếng Việt. Dùng khớp trọn dòng cho nhãn ngắn. Nếu chọn biến mất, khoanh thêm nhãn cố định và nhập nhãn làm mốc. Khi nhãn và cụm từ cùng dòng, bỏ khớp trọn dòng. Nếu chữ mất để lại vùng trống hoàn toàn, dùng hình đổi. |
| Chuyển sang màu đích | Nhập mã như #22C55E hoặc chọn màu trên ảnh đọc thử. Khoanh chủ yếu phần nền. Cam cần thấy vùng ở ngoài màu đích trước. Màu chỉ phản ánh hình đang hiển thị. |
| Hình ảnh thay đổi | Chọn 2%, 5% hoặc 10% diện tích thay đổi. Chờ hình ổn định để lập mốc. Cần hai mẫu liên tiếp vượt hoặc bằng ngưỡng. |

Nếu thiếu thành phần OCR, bảng chỉ ra tệp cần khôi phục. Khôi phục **src/lib** từ mã nguồn và chạy lại **build-and-check.cmd**. Ba chế độ hình, yên và màu dùng được độc lập. Với chữ và số, thử khoanh sát nội dung nhưng chừa lề quanh chữ, bỏ viền trang trí và các số khác.

## Quyền riêng tư và giới hạn

- Mỗi lần mở bắt đầu ở trạng thái tắt. Mỗi lúc canh một vùng nằm trong phần nội dung của một cửa sổ trên một màn hình. Tối thiểu 16 × 12 pixel. Tối đa 2 triệu pixel, rộng 2.400 và cao 1.600. Tần suất 1, 2 hoặc 3 giây. Chọn thời gian yên từ hai chu kỳ tới 3.600 giây.
- Cam xử lý vùng trong RAM. OCR tiếng Việt và Anh dùng CamReader cục bộ qua ống dữ liệu. Ảnh xem trước chỉ có khi yêu cầu. Lệnh **Riêng tư · khóa canh màn hình** hủy phiên, đóng bảng chọn và khóa tính năng trong lần mở này. Danh sách ứng dụng loại trừ vẫn áp dụng. Việc canh độc lập với tùy chọn ghi lịch sử.
- **Phím tắt → Tắt** là mặc định. Trong menu này, em có thể chọn Ctrl+Shift+S, W, J, K, U hoặc Y. Nếu bị trùng, chọn tổ hợp khác. Chọn Tắt để gỡ. Trường cài đặt mới duy nhất là `watchHotkey`. Cam nhớ phím tắt khi mở lại. Phiên, vùng, ảnh, ngưỡng và chữ đã đọc chỉ dùng trong bộ nhớ của phiên.
- Cửa sổ hoặc bong bóng che một góc, con trỏ đi vào, ảnh đen hoàn toàn, đổi DPI hoặc mất nguồn có thể làm Cam tạm dừng. Một số cửa sổ trong suốt hay được bảo vệ bị từ chối. Chuyển tab, cuộn hoặc thay nội dung bên trong cùng cửa sổ có thể đổi ý nghĩa vùng. Chọn lại khi làm vậy. Ưu tiên nhãn mốc cho chữ.
- Tín hiệu ngắn, chữ nhỏ, ký tự bị cắt hoặc OCR đọc sai liên tiếp có thể gây bỏ sót hay báo nhầm. Cần đợi các mẫu xác nhận. Nếu bong bóng đang bận, Cam chờ tối đa 15 giây, kết quả vẫn ở menu. Trạng thái menu được cập nhật mỗi lần mở.

## Kiểm thử trên Windows x64

Từ thư mục dự án, chạy `build-and-check.cmd` để biên dịch Cam, CamReader và chạy kiểm tra ngoại tuyến. Xem kết quả trong `src/test-result.txt` và `src/watch-checks.txt`. Tiếp theo chạy `powershell -NoProfile -File tests/watch-faults.ps1` để thử trường hợp thiếu và treo bộ đọc.

Để kiểm tra giao diện, chạy `powershell -NoProfile -File tests/watch-ui.ps1` trên desktop trống ở 100% DPI. Giữ con trỏ ra khỏi cửa sổ thử gần mép trên màn hình. Bài thử dùng hồ sơ tạm, giả lập hạn mức Codex, kích hoạt các lệnh menu WPF, truyền tọa độ lúc thả chuột và đọc vùng của cửa sổ dữ liệu mẫu. Xem kết quả trong `watch-evidence`.

## Thành phần OCR ngoại tuyến

CamReader dùng Tesseract .NET 5.2.0 và thư viện Tesseract đi kèm, dữ liệu tiếng Việt và tiếng Anh từ tessdata_fast 4.1.0 theo [Apache 2.0](src/lib/Apache-2.0.txt), cùng [Leptonica 1.82.0](src/lib/Leptonica-LICENSE.txt). Mã nguồn tương ứng tại [Tesseract .NET](https://github.com/charlesw/tesseract), [Tesseract OCR](https://github.com/tesseract-ocr/tesseract), [tessdata_fast](https://github.com/tesseract-ocr/tessdata_fast) và [Leptonica](https://github.com/DanBloomberg/leptonica).

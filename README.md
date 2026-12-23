# Theo dõi công việc

Ứng dụng Windows quản lý nhiệm vụ và theo dõi giải quyết đơn thư. Tổng quan hiển thị thống kê riêng cho hai danh sách. Mục **Nhắc việc** gom các mục quá hạn hoặc đến hạn trong 7 ngày.

**[Tải Lịch tuần (.zip)](https://github.com/NguyenQuangTrung19/theo-doi-cong-viec/raw/refs/heads/main/LichTuan/LichTuan.zip)** · [Hướng dẫn sử dụng](LichTuan/README.md)

Giải nén rồi mở `LichTuan.html` bằng Edge hoặc Chrome. Tiện ích chạy ngoại tuyến, đọc giấy mời và công văn Word hoặc PDF, nhận dạng chữ tiếng Việt trên bản scan và xuất lịch công tác ra Word.

## Hướng dẫn sử dụng

Bấm **Chế độ tối** ở cuối thanh bên để đổi giao diện. Bấm **Chế độ sáng** để đổi lại. Ứng dụng ghi nhớ lựa chọn trên máy đang sử dụng.

| Bước | Thao tác | Chi tiết |
| --- | --- | --- |
| 1. Tải ứng dụng | Mở [bản phát hành mới nhất](https://github.com/NguyenQuangTrung19/theo-doi-cong-viec/releases/latest). Trong **Assets**, tải `TheoDoiCongViec.exe`. | Bản chạy dành cho Windows 64 bit (x64) và đã kèm .NET. |
| 2. Mở ứng dụng | Chạy `TheoDoiCongViec.exe`. | Trên máy chưa có dữ liệu ứng dụng, **Nhiệm vụ** và **Đơn thư** khởi đầu rỗng. |
| 3. Nhập nhiệm vụ | Vào **Dữ liệu → Nhập từ Excel**, chọn bảng theo dõi công việc dạng `.xlsx`, xem trước rồi bấm nút nhập. | Nếu đã có bộ file nội bộ, dùng `BANG THEO DOI CONG VIEC.xlsx`. Bộ lọc **Nhiệm vụ từ** dùng các giá trị đã gán trong biểu mẫu nhiệm vụ. |
| 4. Nhập đơn thư | Vào **Đơn thư → Nhập Excel**, chọn bảng theo dõi giải quyết đơn thư dạng `.xlsx`. | Nếu đã có bộ file nội bộ, dùng `Theo doi don, thu.xlsx`. Hồ sơ có nhiều bước xử lý được gộp theo các dòng liên tiếp trong bảng gốc. |
| 5. Theo dõi tiến độ | Mở **Tổng quan**, **Nhiệm vụ** hoặc **Đơn thư** để xem và lọc. Nhấp đúp một dòng để chỉnh sửa. | **Lọc thời gian** hỗ trợ ngày, tháng, năm và khoảng ngày. Nhập lại các dòng giống hệt sẽ bỏ qua bản trùng. |
| 6. Xuất báo cáo | Lọc trong **Nhiệm vụ** hoặc **Đơn thư**, bấm **Xuất báo cáo**, rồi chọn **PDF** hoặc **Word**. | Báo cáo lấy các dòng và thứ tự của danh sách tại lúc bấm xuất. Muốn chọn kỳ riêng, dùng **Tổng quan → Xuất báo cáo → Theo thời gian riêng**. |
| 7. Nhắc việc | Mở **Nhắc việc → Thử thông báo** để kiểm tra. | Bấm **X** hoặc thu nhỏ sẽ đưa ứng dụng xuống khay hệ thống. Chọn **Thoát** ở khay để dừng nhắc việc. |
| 8. Sao lưu và chuyển máy | Vào **Dữ liệu → Tạo bản sao lưu**. Trên máy nhận, chọn **Khôi phục từ bản sao**. | Lưu cả nhiệm vụ và đơn thư trong tệp `.db`. Khi khôi phục, nội dung trong bản sao sẽ thay thế dữ liệu hiện tại trên máy nhận. |

Trong danh sách **Nhiệm vụ** hoặc **Đơn thư**, bấm vùng ô tích ở đầu mỗi dòng cần xóa. Các dấu tích được giữ khi cuộn hoặc bấm vào nội dung của dòng. Ô trên tiêu đề tích tất cả dòng khớp bộ lọc hiện tại. Bấm lại khi đã tích hết để bỏ tích. Khi còn ô đã tích, nút xóa dùng đúng các dòng đã tích. Khi chưa tích ô nào, bạn vẫn có thể chọn dòng bằng **Ctrl** hoặc **Shift**. Bấm **Xóa nhiệm vụ** hoặc **Xóa hồ sơ**, xem số mục sẽ xóa rồi xác nhận. Để xóa một mục, cũng có thể dùng nút xóa trong cửa sổ chi tiết. Khi xóa nhiệm vụ, ứng dụng xóa cả lịch sử thay đổi. Khi xóa hồ sơ, ứng dụng xóa cả các bước xử lý. Dữ liệu trong tệp Excel gốc vẫn có thể nhập lại.

Bấm **Hoàn tác xóa nhiệm vụ** hoặc **Hoàn tác xóa hồ sơ** ở cuối cửa sổ để khôi phục cả đợt xóa gần nhất của mỗi loại. Lịch sử nhiệm vụ và các bước xử lý của hồ sơ được khôi phục cùng bản ghi. Mỗi lần xóa mới thay thế đợt có thể hoàn tác trước đó của cùng loại. Bạn vẫn có thể hoàn tác sau khi mở lại ứng dụng.

Để chỉ xóa một bước xử lý, mở hồ sơ, chọn bước cần xóa, bấm **Xóa bước** rồi **Lưu hồ sơ**. Để xóa một mục trong danh sách gợi ý, bấm **Sửa** cạnh ô tương ứng, chọn mục, bấm **Xóa lựa chọn** rồi **Lưu danh sách**.

Trong biểu mẫu nhiệm vụ, bấm **Sửa** cạnh **Nhóm công việc**, **Phạm vi**, **Nhiệm vụ từ**, **Phụ trách** hoặc **Trạng thái xử lý**. Nhập tên để **Thêm**, hoặc chọn một mục và sửa tên rồi bấm **Đổi tên**. Bấm **Lưu danh sách**, chọn mục cần dùng và lưu nhiệm vụ.

Khi làm xong nhiệm vụ quá hạn, nhập **Ngày hoàn thành** từ ngày ban hành trở đi, chọn **Xác nhận hoàn thành trễ** rồi **Lưu nhiệm vụ**. Để dùng ngày hôm nay, để trống ô **Ngày hoàn thành** trước khi xác nhận. Danh sách hiển thị số ngày trễ theo chênh lệch giữa ngày hoàn thành đã lưu và hạn hoàn thành.

## Định dạng Excel

- **Nhiệm vụ** dùng sheet `DANH_SACH_CONG_VIEC` cho đơn vị hoặc `DSCV VPĐU` cho văn phòng. Tiêu đề **Nội dung công việc** nằm ở ô D3, dữ liệu từ dòng 4. Cột B là số văn bản, C ngày ban hành, D nội dung, E nhóm công việc, F phụ trách, G hạn hoàn thành, H ngày hoàn thành, I trạng thái, K kết quả và L ghi chú. Dùng dấu `+` để ngăn cách nhiều người phụ trách.
- **Đơn thư** dùng dòng 4 và 5 cho tiêu đề, dữ liệu từ dòng 6 trở đi. Đặt **STT** ở A4, **Ngày nhận** ở B4, **Nội dung vụ việc** ở D4, **Hướng xử lý** ở F4, **Thời hạn giải quyết** ở I4 và **Tiến độ** ở K4. Các cột C và E ghi họ tên, địa chỉ và phân loại. Các cột F, G, H lần lượt ghi thụ lý, trả lại và chuyển đơn. Cột J ghi chú.
- Nhập ngày bằng ô ngày của Excel hoặc theo dạng `dd/mm/yyyy`. Bảng Excel gốc và bản sao lưu được lưu riêng trên máy hoặc trong nơi lưu trữ nội bộ của bạn.

Ứng dụng lưu dữ liệu tại `%LOCALAPPDATA%\DangUy\TheoDoiCongViec\cong-viec.db`. Kho GitHub và bản tải xuống chỉ chứa phần mềm và tài liệu hướng dẫn.

## Phân quyền dữ liệu dùng chung

Từ bản 1.11.0, người dùng đăng nhập vào dữ liệu dùng chung bằng tên đăng nhập và mật khẩu. Admin quản lý toàn bộ dữ liệu, tạo tài khoản và có thể cấp quyền Admin cho từng Chuyên viên. Chuyên viên có thể xem dữ liệu và chỉ được sửa **Ngày hoàn thành**, **Ghi chú thời hạn**, **Kết quả thực hiện** và ô **Yêu cầu và ghi chú** trong nhiệm vụ. Hồ sơ **Đơn thư** ở chế độ chỉ xem cho Chuyên viên.

1. Admin mở **Dữ liệu → Quản lý người dùng**, nhập họ tên, tên đăng nhập và mật khẩu rồi bấm **Thêm người dùng**. Tài khoản mới có quyền Chuyên viên. Bấm **Sao chép địa chỉ** để gửi địa chỉ kết nối, rồi chuyển thông tin tài khoản riêng cho từng người.
2. Người dùng bấm **Đăng nhập** ở thanh bên, chọn kiểu kết nối, nhập địa chỉ, tên đăng nhập và mật khẩu. Ứng dụng lưu phiên trên máy đến khi bấm **Dữ liệu → Đăng xuất**.
3. Để nâng quyền, Admin chọn người dùng rồi bấm **Cấp quyền Admin**. Người được cấp quyền dùng tiếp tài khoản hiện tại và có thể bấm **Làm mới dữ liệu** để nhận quyền mới ngay.

Khi dùng dữ liệu lưu riêng trên máy, người mở ứng dụng có đầy đủ quyền. Khi chia sẻ qua mạng riêng, máy chủ luôn có quyền Admin.

## Dùng chung dữ liệu giữa hai máy Windows

Cài cùng phiên bản ứng dụng trên hai máy và kết nối cả hai vào cùng mạng riêng. Nếu hai máy ở khác địa điểm, dùng VPN có thể kết nối trực tiếp giữa hai máy, chẳng hạn VPN của cơ quan hoặc [cùng mạng Tailscale](https://tailscale.com/docs/how-to/connect-to-devices).

1. Trên máy đang có dữ liệu, vào **Dữ liệu → Dùng chung dữ liệu → Cấu hình kết nối**. Chọn **Chia sẻ dữ liệu từ máy này**, chọn địa chỉ VPN rồi bấm **Áp dụng**.
2. Mở **Quản lý người dùng** để thêm từng tài khoản và sao chép địa chỉ kết nối. Địa chỉ chứa thông tin máy chủ và dấu vân tay chứng chỉ HTTPS dùng khi kết nối.
3. Trên máy thứ hai, bấm **Đăng nhập**, chọn **Kết nối đến máy chủ** rồi nhập địa chỉ và tài khoản được cấp. Hai máy tự tải thay đổi sau vài giây. Bấm **Làm mới dữ liệu** ở đầu cửa sổ khi cần cập nhật ngay.

Giữ máy chủ bật và ứng dụng đang chạy, có thể thu nhỏ xuống khay. Sao lưu và khôi phục dữ liệu chung thực hiện trên máy chủ. Nếu một mục đã được máy khác sửa trong lúc bạn đang mở, ứng dụng giữ thay đổi đã lưu và báo xung đột trong cửa sổ chỉnh sửa.

Nếu máy thứ hai chưa kết nối được, kiểm tra hai máy có liên lạc qua VPN và ứng dụng trên máy chủ có hiện đúng địa chỉ VPN. Nếu tường lửa chặn kết nối, quản trị viên có thể cho phép TCP tới cổng hiển thị trong ứng dụng từ các thiết bị được cấp quyền trên VPN. Khi nâng lên bản 1.11.0, hãy tạo tài khoản cho những người trước đây dùng mã kết nối riêng.

## Dùng chung qua Cloudflare

Chọn **Dữ liệu → Cấu hình kết nối → Kết nối qua Cloudflare** để nhiều máy cùng làm việc qua Internet. Dữ liệu được mã hóa trước khi gửi tới Cloudflare D1. [Triển khai, cập nhật phân quyền và chuyển dữ liệu cũ](Cloudflare/README.md)

## Tạo bản chạy từ mã nguồn

Cài .NET SDK 10 trên Windows, rồi chạy từ thư mục gốc của kho:

```powershell
dotnet publish App/DangUy.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o release
```

Mở `release\TheoDoiCongViec.exe` sau khi lệnh hoàn tất.

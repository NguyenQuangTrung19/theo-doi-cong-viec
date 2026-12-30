# Theo dõi công việc

Ứng dụng Windows quản lý nhiệm vụ, đơn thư và nội dung trình. Tổng quan hiển thị thống kê riêng cho cả ba danh sách. Mục **Nhắc việc** gom các mục quá hạn hoặc đến hạn trong 7 ngày.

## Hướng dẫn sử dụng

Bấm **Chế độ tối** ở cuối thanh bên để đổi giao diện. Bấm **Chế độ sáng** để đổi lại. Ứng dụng ghi nhớ lựa chọn trên máy đang sử dụng.

| Bước | Thao tác | Chi tiết |
| --- | --- | --- |
| 1. Tải ứng dụng | Mở [bản phát hành mới nhất](https://github.com/NguyenQuangTrung19/theo-doi-cong-viec/releases/latest). Trong **Assets**, tải `TheoDoiCongViec.exe`. | Bản chạy dành cho Windows 64 bit (x64) và đã kèm .NET. |
| 2. Mở ứng dụng | Chạy `TheoDoiCongViec.exe`. | Trên máy chưa có dữ liệu ứng dụng, cả ba danh sách khởi đầu rỗng. |
| 3. Nhập nhiệm vụ | Vào **Dữ liệu → Nhập từ Excel**, chọn bảng theo dõi công việc dạng `.xlsx`, xem trước rồi bấm nút nhập. | Nếu đã có bộ file nội bộ, dùng `BANG THEO DOI CONG VIEC.xlsx`. Bộ lọc **Nhiệm vụ từ** dùng các giá trị đã gán trong biểu mẫu nhiệm vụ. |
| 4. Nhập đơn thư | Vào **Đơn thư → Nhập Excel**, chọn bảng theo dõi giải quyết đơn thư dạng `.xlsx`. | Nếu đã có bộ file nội bộ, dùng `Theo doi don, thu.xlsx`. Hồ sơ có nhiều bước xử lý được gộp theo các dòng liên tiếp trong bảng gốc. |
| 5. Theo dõi tiến độ | Mở **Tổng quan**, **Nhiệm vụ**, **Đơn thư** hoặc **Nội dung trình** để xem và lọc. Nhấp đúp một dòng để chỉnh sửa. | **Lọc thời gian** hỗ trợ ngày, tháng, năm và khoảng ngày. Nhập lại các dòng giống hệt sẽ bỏ qua bản trùng. |
| 6. Xuất báo cáo | Lọc trong **Nhiệm vụ**, **Đơn thư** hoặc **Nội dung trình**, bấm **Xuất báo cáo**, rồi chọn **PDF** hoặc **Word**. | Báo cáo lấy các dòng và thứ tự của danh sách tại lúc bấm xuất. Muốn chọn kỳ riêng, dùng **Tổng quan → Xuất báo cáo → Theo thời gian riêng**. |
| 7. Nhắc việc | Mở **Nhắc việc → Thử thông báo** để kiểm tra. | Bấm **X** hoặc thu nhỏ sẽ đưa ứng dụng xuống khay hệ thống. Chọn **Thoát** ở khay để dừng nhắc việc. |
| 8. Sao lưu và chuyển máy | Vào **Dữ liệu → Tải bản sao lưu**. Trên máy nhận, chọn **Dữ liệu → Nhập bản sao lưu**. | Lưu cả ba danh sách trong tệp `.db`. Khi khôi phục, nội dung trong bản sao sẽ thay thế dữ liệu hiện tại trên máy nhận. |

### Sao lưu và khôi phục từ phiên bản 1.14.0

- Mở **Dữ liệu → Sao lưu và khôi phục**. Xem tên nguồn dữ liệu ở góc phải. Ứng dụng sao lưu trọn bộ dữ liệu đang mở, kể cả những dòng nằm ngoài bộ lọc. Nếu đang kết nối máy chủ hoặc Cloudflare, bản sao chứa dữ liệu dùng chung. Để lưu thêm dữ liệu riêng trên máy, đăng xuất và tạo một bản sao khác.
- Chọn **Tải bản sao lưu** để lưu một tệp `.db` có nhiệm vụ, đơn thư và các bước xử lý, nội dung trình và kết quả họp, lịch sử nhiệm vụ, các đợt xóa còn hoàn tác được, danh mục tùy chỉnh, giao diện và tùy chọn nhắc việc. Ứng dụng kiểm tra bản sao trước khi ghi đè tệp đích. Hãy giữ tệp ở nơi riêng tư vì dữ liệu trong bản sao không được mã hóa.
- Chọn **Nhập bản sao lưu**, mở tệp `.db`, xem số lượng của từng danh sách và xác nhận. Dữ liệu được thay thế toàn bộ. Khi nhập bản cũ, danh sách chưa có trong phiên bản đó sẽ trống. Bản dự phòng trước khi thay được lưu trong `%LOCALAPPDATA%\DangUy\TheoDoiCongViec\Ban-du-phong`. Để quay lại, bấm **Mở thư mục dự phòng**, rồi nhập lại tệp tương ứng.
- Chỉ Admin được tải và nhập bản sao. Trên dữ liệu chung, mọi người sẽ thấy kết quả sau khi làm mới. Nếu dữ liệu thay đổi trong khi xác nhận, ứng dụng sẽ dừng nhập để Admin kiểm tra lại. Tài khoản, mật khẩu, quyền truy cập, chứng chỉ, phiên đăng nhập và cấu hình kết nối thuộc máy chủ hoặc thiết bị, được giữ nguyên. Các tệp Excel, Word, PDF gốc nằm ngoài cơ sở dữ liệu.
- Khi dùng máy chủ Windows, nâng cấp cả máy chủ và máy trạm lên phiên bản 1.14.0 trở lên để thực hiện sao lưu từ máy trạm.

### Cập nhật ứng dụng

Từ phiên bản 1.14.0, phần mềm tự kiểm tra bản phát hành chính thức trên GitHub khi mở và mỗi 6 giờ khi đang chạy. Có thể dùng **Dữ liệu → Kiểm tra cập nhật** bất cứ lúc nào. Khi có phiên bản mới, bấm **Cập nhật** ở thanh bên hoặc trang Dữ liệu. Người dùng có thể hủy khi đang tải. Ứng dụng kiểm tra dung lượng, mã SHA-256, tên và phiên bản rồi tự khởi động lại. Bản chạy trước được giữ cạnh tệp chương trình với đuôi `.previous`.

Các bản trước 1.14.0 cần nâng cấp thủ công một lần. Chọn **Thoát** ở khay hệ thống rồi mở bản mới trong thư mục có quyền ghi. Không cần nhập lại dữ liệu để cập nhật ứng dụng. Nếu ứng dụng đang làm máy chủ, các máy khác sẽ mất kết nối trong lúc khởi động lại.

### Nhập nhiệm vụ từ PDF hoặc Word

Từ bản 1.13.0, mở **Nhiệm vụ → Nhập PDF / Word**, chọn một tệp PDF hoặc DOCX tối đa 30 MB. Trong cửa sổ thêm hoặc sửa nhiệm vụ cũng có nút này. Với tệp Word cũ dạng `.doc`, hãy lưu lại thành `.docx` trước khi chọn.

Ứng dụng lấy **Nội dung công việc** từ trích yếu hoặc tiêu đề, **Số văn bản** và **Ngày ban hành** từ phần đầu văn bản. PDF được đọc ở trang đầu, kể cả bản quét bằng nhận dạng chữ tiếng Việt trên máy. Với Word, ứng dụng đọc các đoạn chữ và bảng, kể cả phần đầu trang. Tệp gốc không được đính kèm vào nhiệm vụ hay gửi lên dịch vụ nhận dạng.

Kiểm tra lại ba ô, nhất là chữ số trên bản quét, bổ sung thông tin còn thiếu rồi bấm **Lưu nhiệm vụ**. Khi không đọc được ngày ban hành, nhiệm vụ mới bỏ ngày mặc định. Khi chỉnh sửa, ứng dụng hỏi trước khi thay dữ liệu đã nhập và giữ nguyên ô không nhận dạng được. Hạn hoàn thành, người phụ trách và các ô khác do bạn nhập. Tài khoản Chuyên viên không có nút nhập văn bản.

### Nội dung trình

Từ bản 1.12.0, chọn **Nội dung trình → Thêm nội dung trình**. Ứng dụng gợi ý STT tiếp theo và cho phép sửa số này. Nhập nội dung trình, số văn bản, ngày ban hành, cơ quan trình và trạng thái. Chỉ ô **Nội dung trình** bắt buộc. Có thể gõ cơ quan và trạng thái mới hoặc chọn lại giá trị đã lưu.

Từ bản 1.14.3, khi thêm hoặc sửa nội dung trình, bấm **Sửa danh sách** cạnh **Cơ quan trình** hoặc **Trạng thái**. Nhập tên rồi bấm **Thêm**, hoặc chọn một mục để **Đổi tên** hay **Xóa lựa chọn**. Bấm **Lưu danh sách** để dùng lại các gợi ý ngay cả khi chưa lưu hồ sơ. Đổi tên hoặc xóa gợi ý không tự thay đổi các hồ sơ đã lưu. Để cập nhật hồ sơ đang mở, kiểm tra lại hai ô rồi bấm **Lưu nội dung trình**. Nếu dùng máy chủ Windows, hãy cập nhật cả máy chủ và máy trạm lên bản 1.14.3 trở lên để lưu danh sách dùng chung.

Ghi kết quả riêng cho **Họp Thường trực**, **Họp Ban Thường vụ** và **Họp Ban Chấp hành**. Có thể để trống ô chưa có kết quả. Tổng quan tính mỗi nội dung đã có ít nhất một kết quả họp một lần. Nhấp đúp vào dòng để xem hoặc sửa. Dùng ô tìm kiếm không dấu, bộ lọc cơ quan, trạng thái và ngày ban hành để tìm lại hồ sơ. **Xuất Excel** và **Xuất báo cáo** lấy các dòng đang hiển thị.

Khi dùng chung qua mạng riêng, cập nhật máy chủ và các máy trạm lên bản 1.12.0 trở lên để cùng xem mục mới. Bản sao lưu cũ vẫn mở được với danh sách nội dung trình trống.

### Chọn và xóa nhiều dòng

Trong danh sách **Nhiệm vụ**, **Đơn thư** hoặc **Nội dung trình**, bấm vùng ô tích ở đầu mỗi dòng cần xóa. Các dấu tích được giữ khi cuộn hoặc bấm vào nội dung của dòng. Ô trên tiêu đề tích tất cả dòng khớp bộ lọc hiện tại. Bấm lại khi đã tích hết để bỏ tích. Khi còn ô đã tích, nút xóa dùng đúng các dòng đã tích. Khi chưa tích ô nào, bạn vẫn có thể chọn dòng bằng **Ctrl** hoặc **Shift**. Bấm **Xóa nhiệm vụ**, **Xóa hồ sơ** hoặc **Xóa**, xem số mục sẽ xóa rồi xác nhận. Để xóa một mục, cũng có thể dùng nút xóa trong cửa sổ chi tiết. Khi xóa nhiệm vụ, ứng dụng xóa cả lịch sử thay đổi. Khi xóa hồ sơ, ứng dụng xóa cả các bước xử lý. Dữ liệu trong tệp Excel gốc vẫn có thể nhập lại.

Bấm **Hoàn tác xóa nhiệm vụ**, **Hoàn tác xóa hồ sơ** hoặc **Hoàn tác xóa nội dung trình** ở cuối cửa sổ để khôi phục cả đợt xóa gần nhất của mỗi loại. Lịch sử nhiệm vụ và các bước xử lý của hồ sơ được khôi phục cùng bản ghi. Mỗi lần xóa mới thay thế đợt có thể hoàn tác trước đó của cùng loại. Bạn vẫn có thể hoàn tác sau khi mở lại ứng dụng.

Để chỉ xóa một bước xử lý, mở hồ sơ, chọn bước cần xóa, bấm **Xóa bước** rồi **Lưu hồ sơ**. Để xóa một mục trong danh sách gợi ý, bấm **Sửa** cạnh ô tương ứng, chọn mục, bấm **Xóa lựa chọn** rồi **Lưu danh sách**.

Trong biểu mẫu nhiệm vụ, bấm **Sửa** cạnh **Nhóm công việc**, **Phạm vi**, **Nhiệm vụ từ**, **Phụ trách** hoặc **Trạng thái xử lý**. Nhập tên để **Thêm**, hoặc chọn một mục và sửa tên rồi bấm **Đổi tên**. Bấm **Lưu danh sách**, chọn mục cần dùng và lưu nhiệm vụ.

Khi làm xong nhiệm vụ quá hạn, nhập **Ngày hoàn thành** từ ngày ban hành trở đi, chọn **Xác nhận hoàn thành trễ** rồi **Lưu nhiệm vụ**. Để dùng ngày hôm nay, để trống ô **Ngày hoàn thành** trước khi xác nhận. Danh sách hiển thị số ngày trễ theo chênh lệch giữa ngày hoàn thành đã lưu và hạn hoàn thành.

## Định dạng Excel

- **Nhiệm vụ** dùng sheet `DANH_SACH_CONG_VIEC` cho đơn vị hoặc `DSCV VPĐU` cho văn phòng. Tiêu đề **Nội dung công việc** nằm ở ô D3, dữ liệu từ dòng 4. Cột B là số văn bản, C ngày ban hành, D nội dung, E nhóm công việc, F phụ trách, G hạn hoàn thành, H ngày hoàn thành, I trạng thái, K kết quả và L ghi chú. Dùng dấu `+` để ngăn cách nhiều người phụ trách.
- **Đơn thư** dùng dòng 4 và 5 cho tiêu đề, dữ liệu từ dòng 6 trở đi. Đặt **STT** ở A4, **Ngày nhận** ở B4, **Nội dung vụ việc** ở D4, **Hướng xử lý** ở F4, **Thời hạn giải quyết** ở I4 và **Tiến độ** ở K4. Các cột C và E ghi họ tên, địa chỉ và phân loại. Các cột F, G, H lần lượt ghi thụ lý, trả lại và chuyển đơn. Cột J ghi chú.
- **Nội dung trình** dùng hai hàng tiêu đề. Đặt STT, số văn bản, ngày tháng năm ban hành văn bản, nội dung trình và cơ quan trình ở cột A–E. Gộp F–H cho tiêu đề **Kết quả**, hàng dưới lần lượt ghi **Họp Thường trực**, **Họp Ban Thường vụ**, **Họp Ban Chấp hành**. Cột I ghi trạng thái. Bấm **Xuất Excel** khi danh sách trống để lấy mẫu. Nhập dữ liệu từ hàng 3 và bấm **Nhập Excel** trong mục này. Dòng trống nội dung ở cột D sẽ được bỏ qua.
- Nhập ngày bằng ô ngày của Excel hoặc theo dạng `dd/mm/yyyy`. Bảng Excel gốc và bản sao lưu được lưu riêng trên máy hoặc trong nơi lưu trữ nội bộ của bạn.

Ứng dụng lưu dữ liệu tại `%LOCALAPPDATA%\DangUy\TheoDoiCongViec\cong-viec.db`. Kho GitHub và bản tải xuống chỉ chứa phần mềm và tài liệu hướng dẫn.

## Phân quyền dữ liệu dùng chung

Từ bản 1.11.0, người dùng đăng nhập vào dữ liệu dùng chung bằng tên đăng nhập và mật khẩu. Admin quản lý toàn bộ dữ liệu, tạo tài khoản và có thể cấp quyền Admin cho từng Chuyên viên. Chuyên viên có thể xem dữ liệu và chỉ được sửa **Ngày hoàn thành**, **Ghi chú thời hạn**, **Kết quả thực hiện** và ô **Yêu cầu và ghi chú** trong nhiệm vụ. Chuyên viên chỉ có quyền xem **Đơn thư** và **Nội dung trình**.

1. Admin mở **Dữ liệu → Quản lý người dùng**, nhập họ tên, tên đăng nhập và mật khẩu rồi bấm **Thêm người dùng**. Tài khoản mới có quyền Chuyên viên. Bấm **Sao chép địa chỉ** để gửi địa chỉ kết nối, rồi chuyển thông tin tài khoản riêng cho từng người.
2. Người dùng bấm **Đăng nhập** ở thanh bên, chọn kiểu kết nối, nhập địa chỉ, tên đăng nhập và mật khẩu. Ứng dụng lưu phiên trên máy đến khi bấm **Dữ liệu → Đăng xuất**.
3. Để nâng quyền, Admin chọn người dùng rồi bấm **Cấp quyền Admin**. Người được cấp quyền dùng tiếp tài khoản hiện tại và có thể bấm **Làm mới dữ liệu** để nhận quyền mới ngay.

Khi dùng dữ liệu lưu riêng trên máy, người mở ứng dụng có đầy đủ quyền. Khi chia sẻ qua mạng riêng, máy chủ luôn có quyền Admin.

## Dùng chung dữ liệu giữa hai máy Windows

Cài cùng phiên bản ứng dụng trên hai máy và kết nối cả hai vào cùng mạng riêng. Nếu hai máy ở khác địa điểm, dùng VPN có thể kết nối trực tiếp giữa hai máy, chẳng hạn VPN của cơ quan hoặc [cùng mạng Tailscale](https://tailscale.com/docs/how-to/connect-to-devices).

1. Trên máy đang có dữ liệu, vào **Dữ liệu → Dùng chung dữ liệu → Cấu hình kết nối**. Chọn **Chia sẻ dữ liệu từ máy này**, chọn địa chỉ VPN rồi bấm **Áp dụng**.
2. Mở **Quản lý người dùng** để thêm từng tài khoản và sao chép địa chỉ kết nối. Địa chỉ chứa thông tin máy chủ và dấu vân tay chứng chỉ HTTPS dùng khi kết nối.
3. Trên máy thứ hai, bấm **Đăng nhập**, chọn **Kết nối đến máy chủ** rồi nhập địa chỉ và tài khoản được cấp. Hai máy tự tải thay đổi sau vài giây. Bấm **Làm mới dữ liệu** ở đầu cửa sổ khi cần cập nhật ngay.

Giữ máy chủ bật và ứng dụng đang chạy, có thể thu nhỏ xuống khay. Admin có thể sao lưu và khôi phục trên máy chủ hoặc từ máy trạm đã cập nhật. Nếu một mục đã được máy khác sửa trong lúc bạn đang mở, ứng dụng giữ thay đổi đã lưu và báo xung đột trong cửa sổ chỉnh sửa.

Nếu máy thứ hai chưa kết nối được, kiểm tra hai máy có liên lạc qua VPN và ứng dụng trên máy chủ có hiện đúng địa chỉ VPN. Nếu tường lửa chặn kết nối, quản trị viên có thể cho phép TCP tới cổng hiển thị trong ứng dụng từ các thiết bị được cấp quyền trên VPN. Khi nâng lên bản 1.11.0, hãy tạo tài khoản cho những người trước đây dùng mã kết nối riêng.

## Dùng chung qua Cloudflare

Chọn **Dữ liệu → Cấu hình kết nối → Kết nối qua Cloudflare** để nhiều máy cùng làm việc qua Internet. Dữ liệu được mã hóa trước khi gửi tới Cloudflare D1. [Triển khai, cập nhật phân quyền và chuyển dữ liệu cũ](Cloudflare/README.md)

## Thành phần đọc văn bản

Ứng dụng dùng Open XML SDK cho Word, PDFium cho PDF và Tesseract với mô hình tiếng Việt `vie.traineddata.gz` từ `@tesseract.js-data/vie` (4.0.0_best_int) cho bản quét. Mô hình được đóng gói trong tệp chạy để dùng ngoại tuyến.

## Phát hành phiên bản cho người dùng

1. Đổi `<Version>` trong `App/DangUy.csproj` thành số mới theo dạng `X.Y.Z`. Đưa mã nguồn lên kho GitHub của dự án.
2. Trong **Actions → Phát hành ứng dụng Windows**, chọn **Run workflow** trên nhánh cần phát hành. Cũng có thể đẩy thẻ Git `vX.Y.Z` khớp phiên bản. Chỉ dùng một trong hai cách cho mỗi phiên bản.
3. Quy trình đóng gói bản Windows x64, tạo `update.json` rồi phát hành cùng `TheoDoiCongViec.exe` trên GitHub Releases. Người dùng sẽ được thông báo sau khi bản phát hành chính thức được đánh dấu mới nhất.

Nếu phát hành thủ công, dùng PowerShell 7 và .NET SDK 10 chạy `./Build-Release.ps1`. Tải cả hai tệp trong `release/packages/X.Y.Z/` lên cùng bản phát hành có thẻ `vX.Y.Z`. Không đổi tên, chỉnh sửa hoặc thay tệp EXE sau khi tạo `update.json`. Không đưa bản sao dữ liệu hoặc tệp cấu hình cá nhân lên kho mã nguồn.

## Tạo bản chạy từ mã nguồn

Cài .NET SDK 10 trên Windows, rồi chạy từ thư mục gốc của kho:

```powershell
dotnet publish App/DangUy.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o release
```

Mở `release\TheoDoiCongViec.exe` sau khi lệnh hoàn tất.

# Theo dõi công việc

Ứng dụng Windows quản lý nhiệm vụ và theo dõi giải quyết đơn thư. Tổng quan hiển thị thống kê riêng cho hai danh sách. Mục **Nhắc việc** gom các mục quá hạn hoặc đến hạn trong 7 ngày.

## Hướng dẫn sử dụng

| Bước | Thao tác | Chi tiết |
| --- | --- | --- |
| 1. Tải ứng dụng | Mở [bản phát hành mới nhất](https://github.com/NguyenQuangTrung19/theo-doi-cong-viec/releases/latest). Trong **Assets**, tải `TheoDoiCongViec.exe`. | Dùng tài khoản GitHub đã được cấp quyền vào kho. Bản chạy dành cho Windows 64 bit (x64) và đã kèm .NET. |
| 2. Mở ứng dụng | Chạy `TheoDoiCongViec.exe`. | Trên máy chưa có dữ liệu ứng dụng, **Nhiệm vụ** và **Đơn thư** khởi đầu rỗng. |
| 3. Nhập nhiệm vụ | Vào **Dữ liệu → Nhập từ Excel**, chọn bảng theo dõi công việc dạng `.xlsx`, xem trước rồi bấm nút nhập. | Nếu đã có bộ file nội bộ, dùng `BANG THEO DOI CONG VIEC.xlsx`. Bộ lọc **Nhiệm vụ từ** dùng giá trị **Thành ủy** hoặc **Xã** được gán trong biểu mẫu nhiệm vụ. |
| 4. Nhập đơn thư | Vào **Đơn thư → Nhập Excel**, chọn bảng theo dõi giải quyết đơn thư dạng `.xlsx`. | Nếu đã có bộ file nội bộ, dùng `Theo doi don, thu.xlsx`. Hồ sơ có nhiều bước xử lý được gộp theo các dòng liên tiếp trong bảng gốc. |
| 5. Theo dõi tiến độ | Mở **Tổng quan**, **Nhiệm vụ** hoặc **Đơn thư** để xem và lọc. Nhấp đúp một dòng để chỉnh sửa. | **Lọc thời gian** hỗ trợ ngày, tháng, năm và khoảng ngày. Nhập lại các dòng giống hệt sẽ bỏ qua bản trùng. |
| 6. Nhắc việc | Mở **Nhắc việc → Thử thông báo** để kiểm tra. | Bấm **X** hoặc thu nhỏ sẽ đưa ứng dụng xuống khay hệ thống. Chọn **Thoát** ở khay để dừng nhắc việc. |
| 7. Sao lưu và chuyển máy | Vào **Dữ liệu → Tạo bản sao lưu**. Trên máy nhận, chọn **Khôi phục từ bản sao**. | Lưu cả nhiệm vụ và đơn thư trong tệp `.db`. Khi khôi phục, nội dung trong bản sao sẽ thay thế dữ liệu hiện tại trên máy nhận. |

Trong danh sách **Nhiệm vụ** hoặc **Đơn thư**, bấm vùng ô tích ở đầu mỗi dòng cần xóa. Các dấu tích được giữ khi cuộn hoặc bấm vào nội dung của dòng. Ô trên tiêu đề tích tất cả dòng khớp bộ lọc hiện tại. Bấm lại khi đã tích hết để bỏ tích. Khi còn ô đã tích, nút xóa dùng đúng các dòng đã tích. Khi chưa tích ô nào, bạn vẫn có thể chọn dòng bằng **Ctrl** hoặc **Shift**. Bấm **Xóa nhiệm vụ** hoặc **Xóa hồ sơ**, xem số mục sẽ xóa rồi xác nhận. Để xóa một mục, cũng có thể dùng nút xóa trong cửa sổ chi tiết. Khi xóa nhiệm vụ, ứng dụng xóa cả lịch sử thay đổi. Khi xóa hồ sơ, ứng dụng xóa cả các bước xử lý. Dữ liệu trong tệp Excel gốc vẫn có thể nhập lại.

Bấm **Hoàn tác xóa nhiệm vụ** hoặc **Hoàn tác xóa hồ sơ** ở cuối cửa sổ để khôi phục cả đợt xóa gần nhất của mỗi loại. Lịch sử nhiệm vụ và các bước xử lý của hồ sơ được khôi phục cùng bản ghi. Mỗi lần xóa mới thay thế đợt có thể hoàn tác trước đó của cùng loại. Bạn vẫn có thể hoàn tác sau khi mở lại ứng dụng.

Để chỉ xóa một bước xử lý, mở hồ sơ, chọn bước cần xóa, bấm **Xóa bước** rồi **Lưu hồ sơ**. Để xóa một mục trong danh sách gợi ý, bấm **Sửa** cạnh ô tương ứng, chọn mục, bấm **Xóa lựa chọn** rồi **Lưu danh sách**.

## Định dạng Excel

- **Nhiệm vụ** dùng sheet `DANH_SACH_CONG_VIEC` cho đơn vị hoặc `DSCV VPĐU` cho văn phòng. Tiêu đề **Nội dung công việc** nằm ở ô D3, dữ liệu từ dòng 4. Cột B là số văn bản, C ngày ban hành, D nội dung, E nhóm công việc, F phụ trách, G hạn hoàn thành, H ngày hoàn thành, I trạng thái, K kết quả và L ghi chú. Dùng dấu `+` để ngăn cách nhiều người phụ trách.
- **Đơn thư** dùng dòng 4 và 5 cho tiêu đề, dữ liệu từ dòng 6 trở đi. Đặt **STT** ở A4, **Ngày nhận** ở B4, **Nội dung vụ việc** ở D4, **Hướng xử lý** ở F4, **Thời hạn giải quyết** ở I4 và **Tiến độ** ở K4. Các cột C và E ghi họ tên, địa chỉ và phân loại. Các cột F, G, H lần lượt ghi thụ lý, trả lại và chuyển đơn. Cột J ghi chú.
- Nhập ngày bằng ô ngày của Excel hoặc theo dạng `dd/mm/yyyy`. Bảng Excel gốc và bản sao lưu được lưu riêng trên máy hoặc trong nơi lưu trữ nội bộ của bạn.

Ứng dụng lưu dữ liệu tại `%LOCALAPPDATA%\DangUy\TheoDoiCongViec\cong-viec.db`. Kho GitHub và bản tải xuống chỉ chứa phần mềm và tài liệu hướng dẫn.

## Tạo bản chạy từ mã nguồn

Cài .NET SDK 10 trên Windows, rồi chạy từ thư mục gốc của kho:

```powershell
dotnet publish App/DangUy.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o release
```

Mở `release\TheoDoiCongViec.exe` sau khi lệnh hoàn tất.

# Dữ liệu dùng chung qua Cloudflare

Từ bản Windows 1.11.0, mỗi người dùng đăng nhập qua Internet bằng tên đăng nhập và mật khẩu. Cloudflare Workers xác thực vai trò Admin hoặc Chuyên viên khi nhận yêu cầu. Mỗi máy có thể mở và cập nhật theo quyền được cấp ngay cả khi các máy còn lại đã tắt.

## Triển khai trên gói Workers Free

Trên máy cấu hình dịch vụ, cài Node.js 22 trở lên và đăng nhập tài khoản Cloudflare dùng gói Workers Free. Chạy trong thư mục Cloudflare:

~~~powershell
npm.cmd ci
npx.cmd wrangler login
npm.cmd run deploy
~~~

Lệnh triển khai tạo Worker, một cơ sở dữ liệu D1 và mã kết nối Admin. Nếu Wrangler yêu cầu tên miền phụ, tạo địa chỉ workers.dev của tài khoản trong mục **Workers & Pages** rồi chạy lại. Sau khi xác minh được kết nối, lệnh lưu mã Admin trong **deployment/ma-ket-noi.txt**. Cùng thư mục có tệp cấu hình dùng cho lần triển khai tiếp theo. Giữ thư mục này ở nơi riêng tư và sao lưu mã Admin, vì mã chứa khóa giải mã dữ liệu.

Khi cập nhật một Worker từ bản cũ, chạy lại `npm.cmd run deploy` với thư mục `deployment` đã dùng cho Worker đó. Nếu Worker chưa từng cập nhật phân quyền, lệnh thay mã dùng chung cũ bằng mã thiết lập Admin và giữ dữ liệu hiện có. Với Worker đã chạy bản phân quyền, mã thiết lập Admin hiện tại tiếp tục sử dụng được. Hãy tạo tài khoản cho những người trước đây dùng mã kết nối riêng.

## Kết nối các máy Windows

1. Cài và mở bản 1.12.0 trở lên trên máy đang có dữ liệu gốc.
2. Vào **Dữ liệu → Cấu hình kết nối → Kết nối qua Cloudflare**, chọn **Thiết lập bằng mã Admin Cloudflare**, dán mã Admin và bấm **Áp dụng**.
3. Khi kho dùng chung còn trống, bấm **Chuyển dữ liệu từ máy này** để sao chép nhiệm vụ, đơn thư, nội dung trình, lịch sử và các lựa chọn đang lưu. Máy chủ chỉ nhận lần sao chép đầu tiên.
4. Admin vào **Dữ liệu → Quản lý người dùng → Thêm người dùng** và gửi địa chỉ Cloudflare trong mục này cùng thông tin tài khoản. Trên các máy còn lại, bấm **Đăng nhập**, chọn **Kết nối qua Cloudflare**, nhập địa chỉ và tài khoản. Bấm **Làm mới dữ liệu** để tải ngay các thay đổi đã lưu và nhận quyền mới.

Từ bản 1.14.0, Admin bấm **Dữ liệu → Tải bản sao lưu** trên máy đã kết nối để lưu bộ dữ liệu hiện tại thành tệp SQLite. Dùng **Nhập bản sao lưu** để thay dữ liệu dùng chung sau khi kiểm tra số bản ghi. Ứng dụng lưu bản dự phòng trên máy trước khi thay, giữ nguyên tài khoản và quyền truy cập. Nếu phiên bản trên máy chủ vừa thay đổi, thao tác nhập sẽ dừng.

## Dữ liệu và hạn mức

Ứng dụng Windows mã hóa dữ liệu và các cập nhật tiến độ bằng AES-GCM trước khi gửi. Worker chỉ cho Admin thay bộ dữ liệu và quản lý quyền. Cập nhật của Chuyên viên được lưu riêng và chỉ được áp dụng vào các trường tiến độ được cấp quyền. Ứng dụng mở khóa dữ liệu trên máy Windows sau khi đăng nhập. Hãy lưu riêng mã thiết lập Admin và một bản sao dữ liệu.

Chế độ này hỗ trợ bộ dữ liệu SQLite tối đa gần 24 MB trước khi mã hóa. Khi danh sách chưa thay đổi, ứng dụng chỉ kiểm tra phiên bản trên D1 mỗi 8 giây. Gói Free áp dụng hạn mức theo tài khoản và sẽ từ chối yêu cầu khi vượt giới hạn. [Hạn mức Workers](https://developers.cloudflare.com/workers/platform/limits/) · [Hạn mức D1](https://developers.cloudflare.com/d1/platform/pricing/)

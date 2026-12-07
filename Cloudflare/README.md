# Dữ liệu dùng chung qua Cloudflare

Bản Windows 1.9.0 kết nối qua Internet tới Cloudflare Workers + D1. Hai máy dùng cùng một mã kết nối. Mỗi máy có thể mở, sửa và lưu ngay cả khi máy kia đã tắt.

## Triển khai trên gói Workers Free

Trên máy cấu hình dịch vụ, cài Node.js 22 trở lên và đăng nhập tài khoản Cloudflare dùng gói Workers Free. Chạy trong thư mục Cloudflare:

~~~powershell
npm.cmd ci
npx.cmd wrangler login
npm.cmd run deploy
~~~

Lệnh triển khai tạo Worker, một cơ sở dữ liệu D1 và mã kết nối. Nếu Wrangler yêu cầu tên miền phụ, tạo địa chỉ workers.dev của tài khoản trong mục **Workers & Pages** rồi chạy lại. Sau khi xác minh được kết nối, lệnh lưu mã trong **deployment/ma-ket-noi.txt**. Cùng thư mục có tệp cấu hình dùng cho lần triển khai tiếp theo. Giữ thư mục này ở nơi riêng tư và sao lưu mã kết nối, vì mã chứa khóa giải mã dữ liệu.

## Kết nối hai máy Windows

1. Cài và mở bản 1.9.0 trên máy đang có dữ liệu gốc.
2. Vào **Dữ liệu → Cấu hình kết nối → Kết nối qua Cloudflare**, dán mã và bấm **Áp dụng**.
3. Khi kho dùng chung còn trống, bấm **Chuyển dữ liệu từ máy này** để sao chép nhiệm vụ, đơn thư, lịch sử và các lựa chọn đang lưu. Máy chủ chỉ nhận lần sao chép đầu tiên.
4. Trên máy thứ hai, chọn **Kết nối qua Cloudflare** và dán cùng mã. Dùng **Tải lại dữ liệu** để xem ngay thay đổi từ máy kia.

Để lấy bản sao dữ liệu dùng chung, bấm **Dữ liệu → Tạo bản sao lưu** trên một máy đã kết nối. Ứng dụng tải phiên bản hiện tại rồi lưu tệp SQLite trên máy bạn.

## Dữ liệu và hạn mức

Ứng dụng Windows mã hóa dữ liệu bằng AES-GCM trước khi gửi. Worker giữ khóa cấp quyền kết nối, còn khóa giải mã nằm trong mã kết nối. Hãy lưu riêng mã kết nối và một bản sao dữ liệu.

Chế độ này hỗ trợ bộ dữ liệu SQLite tối đa gần 24 MB trước khi mã hóa. Khi danh sách chưa thay đổi, ứng dụng chỉ kiểm tra phiên bản trên D1 mỗi 8 giây. Gói Free áp dụng hạn mức theo tài khoản và sẽ từ chối yêu cầu khi vượt giới hạn. [Hạn mức Workers](https://developers.cloudflare.com/workers/platform/limits/) · [Hạn mức D1](https://developers.cloudflare.com/d1/platform/pricing/)

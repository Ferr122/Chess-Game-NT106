## Tải về cho Windows x64

- **Người chơi** tải `NT106Chess-client-win-x64.zip`, giải nén toàn bộ rồi mở `ChessClient.exe`. Giữ `server.json` cùng thư mục để kết nối Azure qua TLS. Gói đã kèm .NET Runtime.
- **Máy chủ** dùng `NT106Chess-server-win-x64.zip`. Xem [hướng dẫn triển khai và cấu hình SMTP](https://github.com/Ferr122/Chess-Game-NT106/blob/main/docs/server.md). Stockfish được cài riêng.
- **Tài liệu** trong `NT106Chess-docs.zip` gồm báo cáo, PowerPoint có ghi chú, kịch bản 15 phút và bản PDF. Mỗi gói có tệp `.sha256` đi kèm.

## Thay đổi trong v1.0.0

- Đặt trước nhiều nước, xem trước vị trí quân và nhấn **Esc** để hủy. Sửa lỗi tốt đi lùi làm hiện hộp phong cấp.
- Chấm ở ô trống và vòng tròn quanh quân có thể bắt. Phòng riêng hỗ trợ mời bạn trực tiếp và giữ nguyên Elo.
- Xác nhận email khi tạo tài khoản. Mã đăng ký và mã đặt lại mật khẩu dùng riêng, có hạn 5 phút.

**Trạng thái Azure khi kiểm tra** — Máy chủ phản hồi `Hello` và `Ping` qua TLS 1.3, với `Mail=Disabled`. Dùng tài khoản có sẵn để đăng nhập. Đăng ký mới và đặt lại mật khẩu qua email cần máy chủ v1.0.0 đã bật SMTP. Để thử ngay trên máy cá nhân, làm theo [hướng dẫn chạy với thư mô phỏng](https://github.com/Ferr122/Chess-Game-NT106#chạy-từ-mã-nguồn-trên-windows).

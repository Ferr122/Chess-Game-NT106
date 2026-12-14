## Cờ vua trực tuyến cho Windows x64

[Tải bản chơi](https://github.com/Ferr122/Chess-Game-NT106/releases/download/v1.0.1/NT106Chess-client-win-x64.zip) · [Bộ cài máy chủ](https://github.com/Ferr122/Chess-Game-NT106/releases/download/v1.0.1/NT106Chess-server-win-x64.zip) · [Báo cáo, slide và kịch bản](https://github.com/Ferr122/Chess-Game-NT106/releases/download/v1.0.1/NT106Chess-docs.zip)

Giải nén toàn bộ gói client rồi mở `ChessClient.exe`. Giữ `server.json` cùng thư mục để kết nối Azure qua TLS. Gói đã kèm .NET Runtime. Nếu đang dùng client v1.0.0, bạn có thể tiếp tục chơi bằng bản đó.

## Thay đổi trong v1.0.1

- Sửa lỗi cấu hình dịch vụ `NT106Chess` trên Windows PowerShell 5.1. Bộ cài giữ dấu ngoặc kép trong đường dẫn và hiển thị lỗi gốc của `sc.exe`.
- Máy chủ Azure của nhóm đã bật SMTP. Chọn **Gửi mã** để đăng ký hoặc đặt lại mật khẩu. Mỗi mã gồm 6 chữ số và có hiệu lực 5 phút.
- Cập nhật báo cáo, slide có ghi chú và kịch bản demo 15 phút. Mỗi gói ZIP đi kèm mã kiểm tra SHA-256.

Nếu lần cài trước dừng ở bước cấu hình tài khoản dịch vụ, [chạy lại bộ cài mới với cấu hình hiện có](https://github.com/Ferr122/Chess-Game-NT106/blob/v1.0.1/docs/server.md#cập-nhật-dịch-vụ-và-phát-hành-client).

# Chạy và tích hợp server/TCP

## Trạng thái bản hiện tại

- Một server .NET 10, TCP mặc định `127.0.0.1:9000`, tối đa 100 kết nối theo `ServerOptions`.
- Client WinForms dùng chung giao thức trong `Shared`, có form cấp mã/đặt lại mật khẩu.
- Đăng ký với tên 3–20 ký tự chữ ASCII/số/gạch dưới, email duy nhất và mật khẩu 8–128 ký tự có chữ và số.
- Mật khẩu dùng PBKDF2-HMAC-SHA256, 600.000 vòng, salt 16 byte và hash 32 byte.
- Một tài khoản có một phiên đăng nhập. Đăng nhập thành công gắn danh tính vào kết nối.
- Ghép cặp theo thứ tự chờ; cả hai có 30 giây để xác nhận sẵn sàng.
- Kiểm tra thành viên phòng, lượt đi và phiên bản; phát cùng trạng thái cho hai người.
- `GetState`, chat tối đa 500 ký tự, đầu hàng và thông báo khi người chơi rời phòng.
- Heartbeat mỗi 5 giây; hết 20 giây không nhận dữ liệu hợp lệ thì đóng phiên. Mất kết nối hủy trận; chưa có reconnect giữ ván.
- Mỗi client có một vòng nhận và một vòng gửi, hàng đợi tối đa 32 thông điệp/128 KiB, phần thân mỗi thông điệp tối đa 16 KiB. Hàng đợi đầy đóng client nhận chậm, không bỏ âm thầm nước đi.
- Header/body gửi dở có hạn chờ 10 giây sau byte đầu tiên; mỗi thao tác ghi có hạn chờ 5 giây.

Tài khoản dùng `FileAccountStore`, lưu bằng file thay thế nguyên tử, dành cho **một tiến trình server**. Module luật cờ là `ScriptedChessRules`, chỉ chấp nhận:

```text
e2e4 e7e5 g1f3 b8c6 f1c4 g8f6 d2d3 f8c5 c2c3 d7d6
```

Đây là bản kiểm thử mạng. SQL Server, luật cờ đầy đủ và lưu lịch sử trận chưa được tích hợp.

## Chạy nhanh

Từ thư mục gốc, cài .NET 10 SDK và Windows Desktop Runtime 10 cho WinForms:

```powershell
dotnet build OnlineChess.slnx -c Release
dotnet run --project ChessSever -c Release -- --demo-mail
```

Mỗi terminal client:

```powershell
dotnet run --project ChessClient -c Release
```

Chọn host `127.0.0.1`, port `9000`, TLS bỏ chọn cho thử cục bộ. Tạo hai tài khoản khác nhau; tìm trận, xác nhận sẵn sàng rồi đi theo gợi ý trên giao diện.

Mặc định dữ liệu ở `%LOCALAPPDATA%\NT106Chess\accounts.json`. `CHESS_DATA_DIR` có thể đổi thư mục này. Khi dùng `--demo-mail`, thư được lưu ở thư mục `mail` trong thư mục dữ liệu; xem nội dung file `.eml` để lấy mã. Chế độ này chỉ cho phép listener loopback.

Không có tài khoản hoặc mật khẩu mặc định. Dữ liệu tài khoản, mã email, chứng chỉ và file build được loại khỏi Git.

## Gửi mã qua email thật

Đặt các biến môi trường trong terminal chạy server:

| Biến | Ý nghĩa |
|---|---|
| `CHESS_SMTP_HOST` | Host SMTP do nhà cung cấp cung cấp |
| `CHESS_SMTP_PORT` | Cổng SMTP, mặc định 587 với StartTls hoặc 465 với SslOnConnect |
| `CHESS_SMTP_FROM` | Địa chỉ gửi được nhà cung cấp cho phép |
| `CHESS_SMTP_USER` | Tên đăng nhập SMTP, bỏ trống nếu relay không yêu cầu xác thực |
| `CHESS_SMTP_PASSWORD` | Credential SMTP do nhà cung cấp cấp |
| `CHESS_SMTP_SECURITY` | `StartTls` hoặc `SslOnConnect`; mặc định `StartTls` |

Khởi động server **không có** `--demo-mail`. SMTP được gửi qua MailKit, kiểm chứng chỉ bình thường và không hạ xuống kết nối không mã hóa. Nhà cung cấp phải hỗ trợ phương thức xác thực được cấu hình. Không ghi credential vào file được commit.

Nếu không cấu hình SMTP và không bật demo, chức năng reset trả `MAIL_UNAVAILABLE`; các chức năng khác vẫn chạy.

Luồng reset:

1. Client gửi email; server trả thông báo chung cùng `resetId` ngẫu nhiên, kể cả khi email chưa đăng ký.
2. Email đã đăng ký nhận mã ngẫu nhiên 6 chữ số qua tác vụ gửi riêng. Phản hồi TCP không chứa mã.
3. Mã có hạn 5 phút, tối đa 5 lần nhập sai. Mỗi email chờ 60 giây mới cấp lại; mã mới vô hiệu hóa mã cũ.
4. Client gửi `resetId`, mã và mật khẩu mới. Server kiểm tra, lưu hash mới, tiêu thụ mã và thu hồi phiên đang đăng nhập.
5. Người dùng đăng nhập lại. Mã chỉ được giữ dạng HMAC trong bộ nhớ; server khởi động lại làm các mã đang chờ mất hiệu lực.

Hàng đợi email có giới hạn; lỗi gửi được ghi theo loại lỗi, không ghi nội dung email/credential. Phản hồi “nếu email đã đăng ký…” là xác nhận tiếp nhận yêu cầu, không phải cam kết thư đã tới hộp thư. Khi gửi lỗi, mã liên quan bị vô hiệu hóa; người dùng chờ cooldown rồi yêu cầu lại.

## TLS cho mạng LAN

| Biến | Mặc định / ý nghĩa |
|---|---|
| `CHESS_BIND` | `127.0.0.1`; đổi IP card LAN hoặc `0.0.0.0` để nghe từ máy khác |
| `CHESS_PORT` | `9000` |
| `CHESS_TLS_PFX` | Đường dẫn chứng chỉ PFX có private key |
| `CHESS_TLS_PASSWORD` | Mật khẩu PFX nếu có |

Listener ngoài loopback yêu cầu cấu hình TLS. Client bật TLS và dùng host khớp tên/SAN của chứng chỉ. Với chứng chỉ demo tự ký, chép SHA-256 được server in ra qua kênh tin cậy vào ô chứng chỉ của client; client kiểm fingerprint, tên host và thời hạn. Với chứng chỉ được hệ điều hành tin cậy, để trống ô fingerprint.

Không tự động thêm chứng chỉ vào trust store hoặc tắt xác thực chứng chỉ. Chạy một server trên một cổng; thử LAN cần cho phép cổng đó qua firewall. Cấu hình credential tài khoản thật trên kết nối TLS.

## Điểm ghép cho đồng đội

| Thành phần | Hợp đồng |
|---|---|
| `IAccountStore` | Tìm theo username/email, tạo tài khoản và thay hash theo `expectedStamp`. Adapter SQL phải bảo đảm username/email duy nhất và phép thay mật khẩu nguyên tử. |
| `IChessRules` | Tạo vị trí đầu, kiểm tra/áp dụng nước đi và trả `MoveOutcome`. Trả đối tượng mới, không sửa vị trí đầu vào. |
| `ChessPosition.Board` | Chuỗi 64 ký tự theo a1…h1, a2…h2,…a8…h8; `.` là trống, quân trắng chữ hoa, đen chữ thường. |
| `MoveOutcome` | `Accepted`, vị trí mới, lỗi; có thể trả `EndReason` và `WinnerColor` để server kết thúc trận. |
| `Shared.Networking.ChessConnection` | Một vòng đọc, ghép phản hồi qua `requestId`, tự trả lời heartbeat; gắn event handler rồi gọi `Start()` một lần. |

Module luật cờ có thể bổ sung dữ liệu nội bộ cần cho nhập thành, bắt tốt qua đường và hòa cờ. DTO gửi client chỉ phản ánh phần trạng thái cần hiển thị. Đổi implementation tại nơi khởi tạo trong `ChessSever/Program.cs`.

`GameCoordinator` giữ trạng thái trận trong RAM, chưa lưu ván qua lần khởi động lại. Client áp dụng trạng thái từ sự kiện `MoveApplied`; không áp dụng lần hai khi nhận phản hồi `Move`. Nếu hết hạn chờ một yêu cầu, kiểm tra trạng thái trước khi thử lại thao tác thay đổi trận.

## Kiểm thử

```powershell
dotnet run --project Chess.Tests -c Release
```

Console runner gồm 14 nhóm: framing/UTF-8/EOF, hàng đợi gửi, burst và thông điệp sai, lưu hash, phiên/phòng/ready/lượt/phiên bản/chat, 10 client/5 phòng, heartbeat/shutdown, TLS, reset qua TCP, hết hạn/lần thử/dùng một lần, lỗi gửi mail, pickup, SMTP STARTTLS và từ chối gửi credential khi thiếu TLS.

Test dùng cổng loopback tự cấp, thư mục `.local-data/tests`, fake mail/SMTP cục bộ và chứng chỉ tự ký tạm thời. Test không gửi email tới người thật, không thay đổi trust store. Đây là kiểm thử chức năng và đồng thời ở mức demo; chưa phải benchmark tải lớn hoặc xác nhận giao thư qua một nhà cung cấp thật.

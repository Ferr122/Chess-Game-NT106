# Chạy và tích hợp server/TCP

## Trạng thái bản hiện tại

- Một server .NET 10, TCP mặc định `127.0.0.1:9000`, tối đa 100 kết nối theo `ServerOptions`.
- Client WinForms dùng chung giao thức trong `Shared`, có form cấp mã/đặt lại mật khẩu.
- Đăng ký với tên 3–20 ký tự chữ ASCII/số/gạch dưới, email duy nhất và mật khẩu 8–128 ký tự có chữ và số.
- Mật khẩu dùng PBKDF2-HMAC-SHA256, 600.000 vòng, salt 16 byte và hash 32 byte.
- Một tài khoản có một phiên đăng nhập. Đăng nhập thành công gắn danh tính vào kết nối.
- Xếp hạng ưu tiên người chờ lâu rồi chọn đối thủ gần Elo nhất. Mức chênh tối đa là 50, 100, 200, 400 Elo tương ứng từ giây 0, 10, 20, 30. Sau 45 giây có thể ghép với mọi mức Elo. Giải trí dùng hàng đợi riêng theo thứ tự đến.
- Mã phòng riêng dùng một lần, hết hạn sau 5 phút. Chủ phòng chọn màu hoặc để ngẫu nhiên. Tái đấu đổi màu và giữ loại trận.
- Cả hai có 30 giây xác nhận sẵn sàng. Khi bắt đầu, mỗi bên có 10 phút, không cộng giây. Đồng hồ server chạy cả khi mất kết nối.
- Kiểm tra thành viên phòng, lượt đi và phiên bản; phát cùng trạng thái cho hai người.
- `GetState`, chat tối đa 500 ký tự, đầu hàng và thông báo khi người chơi rời phòng.
- Heartbeat mỗi 5 giây. Sau 20 giây không nhận dữ liệu hợp lệ, server đóng kết nối. Với trận đang chơi, server giữ chỗ thêm 30 giây kể từ lúc phát hiện mất mạng. Khi hết hạn, đối thủ còn kết nối thắng. Nếu cả hai đều mất kết nối, server hủy trận khi chỗ đầu tiên hết hạn. Đăng xuất chủ động khi đang chơi bị xử thua ngay. Khôi phục yêu cầu cùng tiến trình client và server.
- Mỗi client có một vòng nhận và một vòng gửi, hàng đợi tối đa 32 thông điệp/128 KiB, phần thân mỗi thông điệp tối đa 16 KiB. Hàng đợi đầy đóng client nhận chậm, không bỏ âm thầm nước đi.
- Header/body gửi dở có hạn chờ 10 giây sau byte đầu tiên; mỗi thao tác ghi có hạn chờ 5 giây.

Máy chủ dùng `StandardChessRules` với `Hello.rulesMode` là `Standard`. Khi chưa cấu hình SQL, `FileAccountStore` lưu tài khoản cục bộ cho một tiến trình, lịch sử ở trong RAM và Elo mặc định là 1200.

## Mời bạn bè đấu riêng

`InviteFriend` kiểm tra quan hệ bạn bè trong tệp cục bộ hoặc SQL Server. Máy chủ chỉ gửi lời mời khi người nhận đang trực tuyến, chưa có lời mời khác và không bận tìm trận, chờ phòng, chơi hoặc xem ván đấu. Mỗi tài khoản được gửi tối đa 10 yêu cầu mời chơi mỗi phút.

Máy chủ giữ lời mời trong bộ nhớ tối đa 5 phút. Khi người nhận đồng ý, máy chủ ghép hai người vào phòng `private`. Ván đấu và tái đấu không xuất hiện trong danh sách xem trực tiếp. Kết quả vẫn được tính vào thống kê thắng, hòa, thua. SQL Server chỉ điều chỉnh Elo cho `ranked`, nên cả hai người chơi giữ nguyên điểm trong phòng riêng.

### Demo khi thuyết trình

[Slide PowerPoint minh họa kết quả kiểm thử Elo](Moi-ban-dau-rieng.pptx)

1. Đăng nhập hai tài khoản đã kết bạn trên hai cửa sổ, ghi lại Elo của mỗi người tại sảnh.
2. Trên cửa sổ thứ nhất, chọn **Bạn bè → Mời chơi**. Trên cửa sổ thứ hai, chọn **Đồng ý**. Cả hai bấm **Sẵn sàng**.
3. Đi vài nước rồi cho một bên đầu hàng. Về sảnh, mở **Ván đã chơi** để xem kết quả và đối chiếu Elo của cả hai với điểm ban đầu.
4. Nếu dùng SQL Server, có thể so sánh với một ván **Xếp hạng** có người thắng để minh họa sự khác biệt.

## Bật SQL Server

Từ thư mục gốc, chạy script tạo hoặc cập nhật cơ sở dữ liệu trước khi khởi động server trong cùng terminal.

```powershell
sqlcmd -S localhost -E -C -b -f 65001 -i 'DataBase\MainDataBase.sql'
$env:CHESS_SQL_CONNECTION='Server=localhost;Database=OnlineChessDB;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
```

Script gán `ranked` cho ván cũ. SQL chỉ cập nhật Elo cho ván xếp hạng đã kết thúc. Bảng `dbo.PracticeGames` lưu riêng biên bản, màu quân, độ khó, kết quả và phân tích của ván luyện tập theo tài khoản. Ván này không thay đổi thành tích thi đấu.

Đặt `CHESS_STOCKFISH_PATH` trỏ đến tệp thực thi Stockfish trước khi chạy máy chủ để phân tích ván đã lưu. Stockfish cũng cung cấp gợi ý và bốn mức chơi với `Skill Level` lần lượt là 0, 5, 12 và 20. Máy chủ bỏ kết quả cũ nếu người chơi đã đi lại hoặc ván đã kết thúc.

## Chạy nhanh

Từ thư mục gốc, cài .NET 10 SDK và Windows Desktop Runtime 10 cho WinForms:

```powershell
dotnet build OnlineChess.slnx -c Release
dotnet run --project ChessDashboard -c Release -- --demo-mail
```

Mỗi terminal client:

```powershell
dotnet run --project ChessClient -c Release
```

Chọn địa chỉ `127.0.0.1`, cổng `9000` và bỏ chọn TLS khi chạy cục bộ. Để chạy máy chủ dòng lệnh, dùng `dotnet run --project ChessSever -c Release -- --demo-mail` thay cho `ChessDashboard`. Hai ứng dụng dùng chung cấu hình và mỗi cổng chỉ chạy một ứng dụng máy chủ.

## Bảng quản lý và xem trực tiếp

`ChessDashboard` tự chạy máy chủ trong cùng tiến trình. Bảng cập nhật mỗi 2 giây, hiển thị số kết nối, người trực tuyến, ván đang chơi, người xem và người chờ. Nhật ký giữ tối đa 300 sự kiện gần nhất và không hiển thị nội dung trò chuyện. Dùng **Chỉ xem vi phạm và xử lý** để lọc sự kiện.

Chọn người chơi để **Nhắc nhở**, **Khóa nhắn tin 15 phút** hoặc **Mở nhắn tin**. Cột **Vi phạm (1 giờ)** đếm số lần vi phạm trong 60 phút gần nhất. Tài khoản ngoại tuyến còn vi phạm hoặc hạn khóa vẫn xuất hiện trong bảng. SQL lưu thao tác tại `dbo.ModerationActions` và tổng hợp hạn khóa qua `dbo.vw_ChatRestrictions`. Các nút quản lý chỉ có trên máy chủ. Nút X thu nhỏ cửa sổ. Chọn **Dừng máy chủ** rồi xác nhận sẽ hủy các ván đang diễn ra và chờ ghi dữ liệu.

Người chơi đã đăng nhập có thể mở **Xem trực tiếp** để theo dõi ván xếp hạng hoặc giải trí đang chơi. Người xem cần rời bàn trước khi tìm đối thủ. Máy chủ gửi riêng trạng thái công khai, đồng hồ và kết quả, giữ kín tin nhắn trong trận và thông tin khôi phục kết nối.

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
| `CHESS_PORT` | `9000`. Client cũng đọc giá trị này lúc khởi động, có thể đổi ở màn hình đăng nhập. |
| `CHESS_TLS_PFX` | Đường dẫn chứng chỉ PFX có private key |
| `CHESS_TLS_PASSWORD` | Mật khẩu PFX nếu có |

Listener ngoài loopback yêu cầu cấu hình TLS. Client bật TLS và dùng host khớp tên/SAN của chứng chỉ. Với chứng chỉ demo tự ký, chép SHA-256 được server in ra qua kênh tin cậy vào ô chứng chỉ của client; client kiểm fingerprint, tên host và thời hạn. Với chứng chỉ được hệ điều hành tin cậy, để trống ô fingerprint.

Không tự động thêm chứng chỉ vào trust store hoặc tắt xác thực chứng chỉ. Chạy một server trên một cổng; thử LAN cần cho phép cổng đó qua firewall. Cấu hình credential tài khoản thật trên kết nối TLS.

## Điểm ghép cho đồng đội

| Thành phần | Hợp đồng |
|---|---|
| `IAccountStore` | Tìm theo username/email, tạo tài khoản và thay hash theo `expectedStamp`. Adapter SQL phải bảo đảm username/email duy nhất và phép thay mật khẩu nguyên tử. |
| `IChessRules` | Cung cấp `Mode`, `InitialPosition`, `LegalMoves` (cặp ô như `e2e4`), `IsInCheck`, `CanMate` và `TryMove`. |
| `ChessPosition.Board` | Chuỗi 64 ký tự theo a1…h1, a2…h2,…a8…h8; `.` là trống, quân trắng chữ hoa, đen chữ thường. |
| `MoveOutcome` | Trả `Accepted`, vị trí mới, `San` và lỗi nếu có. Khi ván kết thúc, trả `EndReason` và `WinnerColor` (`white`, `black` hoặc `null` nếu hòa). |
| `Shared.Networking.ChessConnection` | Một vòng đọc, ghép phản hồi qua `requestId`, tự trả lời heartbeat; gắn event handler rồi gọi `Start()` một lần. |

`ChessSever/ServerHost.cs` khởi tạo `StandardChessRules`. Lớp này đổi tọa độ giữa `ChessBoard.Grid[0,0]` (a8) và `ChessPosition.Board[0]` (a1). `TryMove` đi trên bản sao của thế cờ để kiểm tra gợi ý và đi lại mà vẫn giữ đúng lịch sử lặp, bộ đếm 50 nước và quyền nhập thành. `CanMate` cho biết bên còn giờ có khả năng chiếu hết hay không. Máy chủ quản lý đồng hồ, thứ tự lượt, lịch sử, đề nghị hòa và kết nối.

`GameCoordinator` giữ ván đang chơi trong RAM. SQL lưu các ván đã kết thúc để có thể xem lại sau khi khởi động máy chủ. Client áp dụng trạng thái từ sự kiện `MoveApplied` một lần. Nếu hết hạn chờ một yêu cầu, kiểm tra trạng thái trước khi thử lại thao tác thay đổi trận.

# Cờ vua trực tuyến – NT106 | Nhóm 10

Đồ án môn **Lập trình Mạng Căn bản (NT106)** xây dựng ứng dụng chơi cờ vua trực tuyến bằng C# và .NET 10. Người chơi sử dụng giao diện Windows Forms để kết nối với máy chủ qua TCP. Máy chủ kiểm tra nước đi, quản lý đồng hồ và đồng bộ bàn cờ giữa hai người chơi.

## Thành viên và phân công

| Thành viên | Module phụ trách | Công việc chính |
|---|---|---|
| Hữu Thắng ([Ferr122](https://github.com/Ferr122)) | Máy chủ và TCP | Quản lý kết nối TCP, xử lý đăng nhập, ghép trận và đồng bộ bàn cờ, đồng hồ giữa hai người chơi. |
| Minh Khôi | Kiểm thử và báo cáo | Kiểm thử đăng nhập, ghép trận và kết nối lại, ghi nhận lỗi và tổng hợp kết quả vào báo cáo đồ án. |
| Tuấn Dũng ([25520374](https://github.com/25520374)) | Luật cờ (Game Logic) | Kiểm tra nước đi, xử lý nhập thành, phong cấp và xác định các thế chiếu, chiếu hết hoặc hòa. |
| Tấn Lộc ([Loc2505](https://github.com/Loc2505)) | Giao diện người chơi (Client) | Xây dựng giao diện WinForms cho sảnh và bàn cờ, xử lý thao tác đi quân, hiển thị đồng hồ và kết quả. |
| Quốc Thịnh ([thinhxgznghh](https://github.com/thinhxgznghh)) | Cơ sở dữ liệu (SQL Server) | Thiết kế các bảng và khóa ngoại, viết truy vấn lưu tài khoản, kết quả ván đấu và lịch sử nước đi. |

## Tính năng chính

- **Tài khoản và bạn bè** – Đăng ký, đăng nhập, đặt lại mật khẩu, đổi ảnh đại diện, kết bạn và xem thống kê cá nhân.
- **Thi đấu trực tuyến** – Ghép trận xếp hạng theo Elo, chơi giải trí, mời bạn bè đấu riêng hoặc tạo phòng bằng mã. Chỉ ván xếp hạng làm thay đổi Elo.
- **Trong ván đấu** – Mỗi bên có 10 phút, không cộng giây. Người chơi có thể trò chuyện, đề nghị hòa, đầu hàng hoặc kết nối lại khi mất mạng.
- **Theo dõi và xem lại** – Xem trực tiếp các ván xếp hạng và giải trí, xem lại lịch sử nước đi và xuất biên bản PGN.
- **Luyện tập** – Chơi với Stockfish ở 4 mức độ khó, xin gợi ý, đi lại và phân tích ván cờ.

## Chạy thử trên Windows

Cài [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) và mở PowerShell tại thư mục gốc của dự án. Bạn có thể chơi thử với hai tài khoản trên cùng một máy mà không cần cài SQL Server hoặc Stockfish.

### 1. Khởi động máy chủ

```powershell
dotnet build OnlineChess.slnx -c Release
dotnet run --project ChessDashboard -c Release --no-build -- --demo-mail
```

`ChessDashboard` tự khởi động máy chủ tại `127.0.0.1:9000`. Để chạy máy chủ bằng dòng lệnh, thay lệnh thứ hai bằng `dotnet run --project ChessSever -c Release --no-build -- --demo-mail`.

### 2. Mở hai ứng dụng người chơi

Mở thêm hai cửa sổ PowerShell tại thư mục gốc và chạy lệnh sau trong mỗi cửa sổ.

```powershell
dotnet run --project ChessClient -c Release --no-build
```

### 3. Bắt đầu ván đấu

1. Trong **Cài đặt kết nối**, nhập địa chỉ `127.0.0.1`, cổng `9000` và bỏ chọn TLS.
2. Đăng ký hai tài khoản khác nhau rồi đăng nhập mỗi tài khoản trên một ứng dụng.
3. Cả hai cùng chọn **Giải trí** và bấm **Tìm đối thủ**.
4. Khi ghép trận thành công, cả hai bấm **Sẵn sàng** để bắt đầu.

### Mời bạn bè chơi và giữ nguyên Elo

1. Tại sảnh, mở **Bạn bè**. Nếu chưa kết bạn, vào **Tìm kiếm** để gửi yêu cầu và nhờ đối phương đồng ý trong **Lời mời**.
2. Bấm **Mời chơi** cạnh tên người bạn đang trực tuyến hoặc trên trang cá nhân của họ. Bạn có thể **Hủy lời mời** trong lúc chờ.
3. Người nhận chọn **Đồng ý** hoặc **Từ chối** trong vòng 5 phút. Khi đã vào phòng, cả hai bấm **Sẵn sàng**.

Ván đấu và các ván **Tái đấu** đều giữ nguyên Elo của cả hai. Hai người vẫn xem được kết quả trong **Ván đã chơi**. Bạn cũng có thể chọn **Tạo phòng** và gửi mã để người khác **Vào phòng** trong vòng 5 phút.

## Cấu hình tùy chọn

- **SQL Server** – Mặc định, máy chủ lưu tài khoản trong tệp cục bộ và giữ lịch sử ván đấu trong bộ nhớ. Để giữ lịch sử sau khi khởi động lại, chạy [MainDataBase.sql](DataBase/MainDataBase.sql) và đặt `CHESS_SQL_CONNECTION` theo [hướng dẫn cấu hình SQL Server](docs/server.md#bật-sql-server) trước khi mở máy chủ.
- **Stockfish** – Đặt `CHESS_STOCKFISH_PATH` trỏ đến tệp thực thi Stockfish trên máy chủ để chơi với máy và phân tích ván cờ.
- **Email** – Với `--demo-mail`, thư đặt lại mật khẩu nằm trong `%LOCALAPPDATA%\NT106Chess\mail`. Để gửi thư thật, xem [cấu hình SMTP](docs/server.md#gửi-mã-qua-email-thật).
- **Chơi qua mạng LAN** – Xem [hướng dẫn cấu hình địa chỉ máy chủ và TLS](docs/server.md#tls-cho-mạng-lan).

### Chơi qua Tailscale

1. Khi máy chủ đang chạy tại `127.0.0.1:9000`, chạy `tailscale serve --bg --tcp=9000 tcp://127.0.0.1:9000` trên máy chủ.
2. Chạy `tailscale ip -4` trên máy chủ để lấy địa chỉ IP. Trên máy khác cùng mạng Tailscale, nhập IP này và cổng `9000` trong **Cài đặt kết nối**. Với cấu hình mặc định, bỏ chọn TLS.
3. Để dừng chuyển tiếp, chạy `tailscale serve --tcp=9000 off` trên máy chủ.

## Cấu trúc dự án

| Thư mục | Chức năng |
|---|---|
| [ChessClient](ChessClient/) | Giao diện đăng nhập, sảnh, bàn cờ và hồ sơ người chơi. |
| [ChessSever](ChessSever/) | Máy chủ TCP, quản lý tài khoản, phòng đấu, đồng hồ và kết nối lại. |
| [ChessGameLogic](ChessGameLogic/) | Luật di chuyển quân, nhập thành, bắt tốt qua đường, phong cấp và xác định kết quả. |
| [ChessDashboard](ChessDashboard/) | Bảng quản lý kết nối, người chơi, ván đấu, nhật ký và vi phạm. |
| [Shared](Shared/) | Kiểu dữ liệu và [giao thức TCP](docs/protocol.md) dùng chung giữa ứng dụng và máy chủ. |
| [DataBase](DataBase/) | Tập lệnh tạo và cập nhật cơ sở dữ liệu SQL Server. |

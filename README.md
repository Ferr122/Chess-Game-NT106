# Cờ vua trực tuyến - NT106 (Nhóm 10)

Đồ án Lập trình Mạng Căn bản sử dụng C# .NET 10, Windows Forms, TCP và SQL Server. Máy chủ quản lý tài khoản, kết nối, phòng đấu, đồng hồ và lịch sử. Các ứng dụng dùng chung giao thức trong `Shared`.

Máy chủ dùng `ChessGameLogic` để kiểm tra nước đi, chiếu, chiếu hết và các trường hợp hòa. Hai người chơi có thể đăng nhập bằng hai tài khoản, chọn cùng loại trận, bấm **Tìm đối thủ** và xác nhận **Sẵn sàng** để bắt đầu.

## Chạy trên Windows

Cài .NET 10 SDK có hỗ trợ Windows Desktop. Để dùng SQL Server, làm theo [hướng dẫn tạo và cập nhật cơ sở dữ liệu](docs/server.md#bật-sql-server) trước khi chạy máy chủ. Nếu bỏ qua bước này, máy chủ dùng tệp tài khoản cục bộ và giữ lịch sử trong bộ nhớ.

Tại thư mục gốc, mở PowerShell và chạy bảng quản lý máy chủ.

```powershell
dotnet build OnlineChess.slnx -c Release
dotnet run --project ChessDashboard -c Release -- --demo-mail
```

`ChessDashboard` tự khởi động máy chủ tại `127.0.0.1:9000`. Để chạy bằng dòng lệnh, thay lệnh thứ hai bằng `dotnet run --project ChessSever -c Release -- --demo-mail`. Mỗi cổng chỉ chạy một máy chủ.

Mở một cửa sổ PowerShell khác cho mỗi người chơi.

```powershell
dotnet run --project ChessClient -c Release
```

Đăng ký tài khoản rồi đăng nhập. Trong **Cài đặt kết nối**, chọn đúng địa chỉ và cổng máy chủ. Với `--demo-mail`, thư đặt lại mật khẩu nằm trong `%LOCALAPPDATA%\NT106Chess\mail`.

## Các phần của đồ án

| Thư mục | Chức năng |
|---|---|
| `ChessClient` | Giao diện đăng nhập, sảnh, bàn cờ, xem trực tiếp, xem lại và xuất PGN |
| `ChessSever` | Máy chủ TCP, tài khoản, quản lý ván, khôi phục kết nối, lưu dữ liệu và tích hợp Stockfish |
| `ChessGameLogic` | Luật di chuyển quân, nhập thành, bắt tốt qua đường, phong cấp và kết quả ván cờ |
| `ChessDashboard` | Theo dõi kết nối, người chơi, ván đấu, nhật ký và xử lý vi phạm tại máy chủ |
| `Shared` | Kiểu dữ liệu, đóng gói thông điệp và kết nối TCP |
| `DataBase` | Script `MainDataBase.sql` cho SQL Server |

## Tích hợp luật cờ

[StandardChessRules](ChessSever/Game/StandardChessRules.cs) chuyển đổi giữa bàn cờ của [ChessBoard](ChessGameLogic/ChessBoard.cs) và [giao thức TCP](docs/protocol.md). Cả máy chủ dòng lệnh và bảng quản lý đều dùng bộ luật này qua [ServerHost.cs](ChessSever/ServerHost.cs).

Mỗi bên có **10 phút, không cộng giây**. Chọn **Xếp hạng** để ghép theo Elo, **Giải trí** để chơi không tính điểm hoặc **Tạo phòng** để chia sẻ mã riêng trong 5 phút. **Chơi với máy** cần Stockfish trên máy chủ và hỗ trợ bốn mức độ khó, gợi ý và đi lại.

Trong sảnh, chọn **Xem trực tiếp** rồi **Xem ván đã chọn**. Danh sách hiển thị tên, Elo, đồng hồ và số người xem của các ván xếp hạng và giải trí đang chơi. Người xem có thể đổi góc nhìn, theo dõi nước đi, nhận kết quả và rời bàn. Phòng riêng, ván luyện tập và trò chuyện trong trận được giữ kín.

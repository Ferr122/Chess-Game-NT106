# Cờ vua trực tuyến – NT106 | Nhóm 10

Chơi cờ 10 phút, mời bạn đấu riêng hoặc luyện tập với Stockfish. Đồ án **Lập trình Mạng Căn bản (NT106)** viết bằng C# và .NET 10, dùng Windows Forms và TCP/TLS.

**[Tải bản chơi Windows x64](https://github.com/Ferr122/Chess-Game-NT106/releases/latest/download/NT106Chess-client-win-x64.zip)** · [Báo cáo, slide và kịch bản demo (ZIP)](https://github.com/Ferr122/Chess-Game-NT106/releases/download/v1.0.1/NT106Chess-docs.zip) · [Bản phát hành](https://github.com/Ferr122/Chess-Game-NT106/releases/latest)

## Chơi trên máy chủ Azure của nhóm

1. **Giải nén** toàn bộ gói client rồi mở `ChessClient.exe`. Giữ `server.json` cạnh ứng dụng để tự kết nối qua TLS. Gói đã kèm .NET Runtime.
2. **Đăng nhập** hoặc chọn **Tạo tài khoản → Gửi mã**. Nhập mã 6 chữ số từ email trước khi hết hạn sau 5 phút. Bạn có thể xin mã mới sau 60 giây.
3. **Chơi với máy**, tìm đối thủ ở sảnh hoặc [mời bạn đấu riêng](#mời-bạn-bè-chơi-và-giữ-nguyên-elo). Chỉ ván xếp hạng làm thay đổi Elo.

Trong lượt đối thủ, bạn có thể đặt trước nhiều nước. Mỗi khi đến lượt, ứng dụng thực hiện một nước theo thứ tự. Nhấn **Esc** để hủy cả chuỗi. Nếu một nước mất hiệu lực, ứng dụng tự hủy các nước còn lại.

### Mời bạn bè chơi và giữ nguyên Elo

1. Mở **Bạn bè → Tìm kiếm** để kết bạn. Người nhận xác nhận trong **Lời mời**.
2. Bấm **Mời chơi** cạnh tên người bạn đang trực tuyến. Lời mời có hiệu lực 5 phút.
3. Khi người nhận chọn **Đồng ý**, cả hai bấm **Sẵn sàng**. Ván riêng và các ván tái đấu đều giữ nguyên Elo, kết quả lưu trong **Ván đã chơi**.

Bạn cũng có thể chọn **Tạo phòng** và gửi mã để người khác **Vào phòng** trong vòng 5 phút.

## Thành viên và phân công

| Thành viên | Module phụ trách | Công việc chính |
|---|---|---|
| Hữu Thắng ([Ferr122](https://github.com/Ferr122)) | Máy chủ và TCP | Quản lý kết nối TCP, xử lý đăng nhập, ghép trận và đồng bộ bàn cờ, đồng hồ giữa hai người chơi. |
| Minh Khôi | Kiểm thử và báo cáo | Kiểm thử đăng nhập, ghép trận và kết nối lại, ghi nhận lỗi và tổng hợp kết quả vào báo cáo đồ án. |
| Tuấn Dũng ([25520374](https://github.com/25520374)) | Luật cờ (Game Logic) | Kiểm tra nước đi, xử lý nhập thành, phong cấp và xác định các thế chiếu, chiếu hết hoặc hòa. |
| Tấn Lộc ([Loc2505](https://github.com/Loc2505)) | Giao diện người chơi (Client) | Xây dựng giao diện WinForms cho sảnh và bàn cờ, xử lý thao tác đi quân, hiển thị đồng hồ và kết quả. |
| Quốc Thịnh ([thinhxgznghh](https://github.com/thinhxgznghh)) | Cơ sở dữ liệu (SQL Server) | Thiết kế các bảng và khóa ngoại, viết truy vấn lưu tài khoản, kết quả ván đấu và lịch sử nước đi. |

## Tính năng chính

- **Thi đấu** – Ghép trận theo Elo hoặc chơi giải trí. Mỗi bên có 10 phút, không cộng giây. Có thể trò chuyện, đề nghị hòa, đầu hàng hoặc kết nối lại khi mất mạng.
- **Theo dõi và xem lại** – Xem trực tiếp các ván xếp hạng và giải trí, xem lại lịch sử nước đi và xuất biên bản PGN.
- **Luyện tập** – Chơi với Stockfish ở 4 mức độ khó, xin gợi ý, đi lại và phân tích ván cờ.

Khi bật OpenAI Moderation, máy chủ gửi nội dung tin nhắn vượt qua bộ lọc cục bộ tới OpenAI để kiểm duyệt.

## Kiến trúc và giao thức TCP

Mỗi client duy trì một kết nối. [PacketCodec](Shared/Protocol/PacketCodec.cs) đọc 4 byte độ dài theo thứ tự big-endian, rồi đọc đủ số byte JSON UTF-8 đã khai báo, tối đa 16 KiB. [ChessConnection](Shared/Networking/ChessConnection.cs) ghép phản hồi theo `requestId` và xử lý các sự kiện do máy chủ chủ động gửi.

Ví dụ, khi Trắng đi `e2 → e4`, client gửi `Move` kèm `expectedVersion`. Máy chủ kiểm tra phiên bản, lượt và luật cờ, sau đó phát `MoveApplied` cho cả hai bên. Khi đường truyền gián đoạn, máy chủ giữ chỗ 30 giây kể từ lúc phát hiện mất kết nối. Client dùng `Resume` để nhận các nước còn thiếu và đồng bộ đồng hồ.

## Chạy từ mã nguồn trên Windows

Cài [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) và mở PowerShell tại thư mục gốc của dự án. Bạn có thể chơi thử với hai tài khoản trên cùng một máy mà không cần cài SQL Server hoặc Stockfish.

### 1. Khởi động máy chủ

```powershell
dotnet build OnlineChess.slnx -c Release
dotnet run --project ChessSever -c Release --no-build -- --demo-mail
```

Máy chủ lắng nghe tại `127.0.0.1:9000`. Giữ cửa sổ PowerShell này mở trong lúc chơi.

### 2. Mở hai ứng dụng người chơi

Mở thêm hai cửa sổ PowerShell tại thư mục gốc và chạy lệnh sau trong mỗi cửa sổ.

```powershell
dotnet run --project ChessClient -c Release --no-build
```

### 3. Bắt đầu ván đấu

1. Trong **Cài đặt kết nối**, nhập địa chỉ `127.0.0.1`, cổng `9000` và bỏ chọn TLS.
2. Đăng ký hai tài khoản khác nhau. Bấm **Gửi mã**, mở thư `.eml` tương ứng trong `%LOCALAPPDATA%\NT106Chess\mail` khi chạy demo và nhập 6 chữ số để hoàn tất đăng ký. Đăng nhập mỗi tài khoản trên một ứng dụng.
3. Cả hai cùng chọn **Giải trí** và bấm **Tìm đối thủ**.
4. Khi ghép trận thành công, cả hai bấm **Sẵn sàng** để bắt đầu.

## Kiểm thử

Chạy `dotnet run --project Chess.Tests -c Release` từ thư mục gốc. Bộ cơ bản gồm 33 bài. Để chạy đủ 35 bài, đặt `CHESS_STOCKFISH_PATH` đến tệp thực thi Stockfish và `CHESS_TEST_SQL` đến SQL Server cho phép tạo cơ sở dữ liệu thử. Bộ kiểm thử tạo và xóa cơ sở dữ liệu riêng theo từng lần chạy.

Ngày 15/12/2026, cả **35/35** bài đều đạt với .NET SDK 10.0.401, SQL Server Express và Stockfish 19. Bộ kiểm thử dùng SMTP cục bộ và phản hồi OpenAI mô phỏng. Trên Azure, nhóm đã đối chiếu chứng chỉ, kết nối qua TLS 1.3, nhận `Hello` với `mailMode=Smtp` và nhận `OK` cho `Ping`.

## Cấu trúc dự án

| Thư mục | Chức năng |
|---|---|
| [ChessClient](ChessClient/) | Giao diện đăng nhập, sảnh, bàn cờ và hồ sơ người chơi. |
| [ChessSever](ChessSever/) | Máy chủ TCP, quản lý tài khoản, phòng đấu, đồng hồ và kết nối lại. |
| [ChessGameLogic](ChessGameLogic/) | Luật di chuyển quân, nhập thành, bắt tốt qua đường, phong cấp và xác định kết quả. |
| [Shared](Shared/) | Kiểu dữ liệu và giao thức TCP dùng chung giữa ứng dụng và máy chủ. |
| [DataBase](DataBase/) | Tập lệnh tạo và cập nhật cơ sở dữ liệu SQL Server. |
| [Chess.Tests](Chess.Tests/) | Kiểm thử luật cờ, TCP, email, lưu trữ và luyện tập. |

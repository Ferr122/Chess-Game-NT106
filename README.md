# Cờ vua trực tuyến – NT106 | Nhóm 10

Đồ án môn **Lập trình Mạng Căn bản (NT106)** sử dụng C# và .NET 10. Hai ứng dụng Windows Forms kết nối tới cùng một máy chủ qua TCP. Máy chủ kiểm tra nước đi, tính giờ và gửi trạng thái bàn cờ cho cả hai người chơi.

**[Tải client Windows x64](https://github.com/Ferr122/Chess-Game-NT106/releases/latest/download/NT106Chess-client-win-x64.zip)** · [Tất cả gói phát hành](https://github.com/Ferr122/Chess-Game-NT106/releases/latest) · [Báo cáo PDF](docs/bao-cao/Bao_Cao_Cuoi_Ky_NT106.pdf) · [PowerPoint](docs/bao-cao/02_Co_vua_truc_tuyen_Nhom_10.pptx) · [Kịch bản 15 phút và demo](docs/bao-cao/01_Kich_ban_Nhom_10_15_phut.pdf)

## Chơi trên máy chủ Azure của nhóm

1. Giải nén toàn bộ `NT106Chess-client-win-x64.zip` trên Windows x64. Giữ `server.json` cạnh `ChessClient.exe` rồi mở ứng dụng. Gói phát hành đã kèm .NET Runtime.
2. Đăng nhập bằng tài khoản có sẵn. Khi server hỗ trợ xác nhận email và đã bật SMTP, người mới có thể bấm **Gửi mã**, nhập 6 chữ số rồi hoàn tất đăng ký. Bản phát hành tự chọn máy chủ và kiểm tra chứng chỉ TLS.
3. Chọn **Chơi với máy** để thử Stockfish hoặc [mời bạn đấu riêng](#mời-bạn-bè-chơi-và-giữ-nguyên-elo). Muốn thử hai người trên cùng máy, mở hai cửa sổ và đăng nhập bằng hai tài khoản khác nhau.

**Lần kiểm tra Azure ngày 15/12/2026** ghi nhận TLS 1.3, `Hello`, `Ping` thành công và `Mail=Disabled`. Đăng ký qua mã và đặt lại mật khẩu cần triển khai server mới cùng cấu hình SMTP. Có thể [thử đủ hai luồng bằng thư demo](#chạy-từ-mã-nguồn-trên-windows). Khi bật OpenAI Moderation, máy chủ gửi nội dung tin nhắn vượt qua bộ lọc cục bộ tới OpenAI.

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

## Kiến trúc và giao thức TCP

![Hai máy kết nối ChessSever qua TCP/TLS. Máy chủ kiểm tra luật, quản lý đồng hồ và tích hợp SQL, Stockfish, email.](assets/architecture.png)

Mỗi client duy trì một kết nối. [PacketCodec](Shared/Protocol/PacketCodec.cs) đọc 4 byte độ dài theo thứ tự big-endian, rồi đọc đủ số byte JSON UTF-8 đã khai báo, tối đa 16 KiB. [ChessConnection](Shared/Networking/ChessConnection.cs) ghép phản hồi theo `requestId` và xử lý các sự kiện do máy chủ chủ động gửi.

Ví dụ, khi Trắng đi `e2 → e4`, client gửi `Move` kèm `expectedVersion`. Máy chủ kiểm tra phiên bản, lượt và luật cờ, sau đó phát `MoveApplied` cho cả hai bên. Khi đường truyền gián đoạn, máy chủ giữ chỗ 30 giây kể từ lúc phát hiện mất kết nối. Client dùng `Resume` để nhận các nước còn thiếu và đồng bộ đồng hồ. Xem [luồng xử lý một nước đi](docs/protocol.md#từ-e2-đến-e4).

## Chạy từ mã nguồn trên Windows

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
2. Đăng ký hai tài khoản khác nhau. Bấm **Gửi mã**, mở thư `.eml` tương ứng trong `%LOCALAPPDATA%\NT106Chess\mail` khi chạy demo và nhập 6 chữ số để hoàn tất đăng ký. Đăng nhập mỗi tài khoản trên một ứng dụng.
3. Cả hai cùng chọn **Giải trí** và bấm **Tìm đối thủ**.
4. Khi ghép trận thành công, cả hai bấm **Sẵn sàng** để bắt đầu.

Chọn một quân để xem chấm ở ô trống và vòng tròn quanh quân có thể bắt. Trong lượt đối thủ, bạn có thể đặt trước nhiều nước liên tiếp trên bàn cờ xem trước. Mỗi lượt của bạn, ứng dụng thực hiện một nước theo thứ tự. Nhấn **Esc** để hủy cả chuỗi. Nếu nước tiếp theo không còn hợp lệ, ứng dụng tự hủy các nước còn lại.

| Chọn tốt đen ở e7 | Đặt trước e7 → e5 → e4 |
|---|---|
| ![Hai ô đích e6 và e5](assets/dots.png) | ![Hai dấu xanh cho hai nước đang chờ](assets/premove.png) |

### Mời bạn bè chơi và giữ nguyên Elo

1. Tại sảnh, mở **Bạn bè**. Nếu chưa kết bạn, vào **Tìm kiếm** để gửi yêu cầu và nhờ đối phương đồng ý trong **Lời mời**.
2. Bấm **Mời chơi** cạnh tên người bạn đang trực tuyến hoặc trên trang cá nhân của họ. Bạn có thể **Hủy lời mời** trong lúc chờ.
3. Người nhận chọn **Đồng ý** hoặc **Từ chối** trong vòng 5 phút. Khi đã vào phòng, cả hai bấm **Sẵn sàng**.

Ván đấu và các ván **Tái đấu** đều giữ nguyên Elo của cả hai. Hai người vẫn xem được kết quả trong **Ván đã chơi**. Bạn cũng có thể chọn **Tạo phòng** và gửi mã để người khác **Vào phòng** trong vòng 5 phút.

## Kiểm thử

Chạy `dotnet run --project Chess.Tests -c Release` từ thư mục gốc. Bộ cơ bản gồm 33 bài. Để chạy đủ 35 bài, đặt `CHESS_STOCKFISH_PATH` đến tệp thực thi Stockfish và `CHESS_TEST_SQL` đến SQL Server cho phép tạo cơ sở dữ liệu thử. Bộ kiểm thử tạo và xóa cơ sở dữ liệu riêng theo từng lần chạy.

Lần chạy với .NET 10.0.401, SQL Server Express 2025 và Stockfish 19 đạt **35/35**. Phần gửi email dùng máy chủ SMTP thử nghiệm. Các bài gọi OpenAI dùng phản hồi mô phỏng. [Bộ tài liệu trình bày](docs/bao-cao/) gồm bản Word, PowerPoint và PDF.

## Cấu hình dịch vụ

- **SQL Server** – Khi chạy cục bộ với cấu hình mặc định, máy chủ lưu tài khoản vào tệp, giữ các ván gần đây trong bộ nhớ và hiển thị Elo 1200. Để lưu lịch sử lâu dài và cập nhật Elo xếp hạng, chạy [MainDataBase.sql](DataBase/MainDataBase.sql) rồi đặt `CHESS_SQL_CONNECTION` theo [hướng dẫn SQL Server](docs/server.md#bật-sql-server).
- **Stockfish** – Đặt `CHESS_STOCKFISH_PATH` trỏ đến tệp thực thi Stockfish trên máy chủ để chơi với máy và phân tích ván cờ.
- **Kiểm duyệt chat** – Bộ lọc từ cấm chạy trên máy chủ. Đặt `CHESS_MODERATION_API_KEY` để kiểm tra thêm tin nhắn qua OpenAI Moderation. Khóa này chỉ dùng cho kiểm duyệt.
- **Email** – Đăng ký và đặt lại mật khẩu cần mã email. Với `--demo-mail`, thư nằm trong `%LOCALAPPDATA%\NT106Chess\mail`. Để gửi thư thật, xem [cấu hình SMTP](docs/server.md#gửi-mã-qua-email-thật).

## Triển khai trên Azure

[Hướng dẫn triển khai](docs/server.md#triển-khai-azure-windows-vm) trình bày cách tạo gói Windows x64, cấu hình SQL Server, tạo chứng chỉ TLS và cài dịch vụ `NT106Chess` trên VM. Khi đổi chứng chỉ hoặc địa chỉ máy chủ, hãy đóng gói lại client với thông tin mới.

Sau khi dịch vụ chạy, xem [cài Stockfish 19 và bật kiểm duyệt chat](docs/server.md#stockfish-19-và-kiểm-duyệt-chat-trên-azure). Máy chủ đọc `hosting.json` khi khởi động. Người chơi chỉ nhận ZIP client.

## Cấu trúc dự án

| Thư mục | Chức năng |
|---|---|
| [ChessClient](ChessClient/) | Giao diện đăng nhập, sảnh, bàn cờ và hồ sơ người chơi. |
| [ChessSever](ChessSever/) | Máy chủ TCP, quản lý tài khoản, phòng đấu, đồng hồ và kết nối lại. |
| [ChessGameLogic](ChessGameLogic/) | Luật di chuyển quân, nhập thành, bắt tốt qua đường, phong cấp và xác định kết quả. |
| [ChessDashboard](ChessDashboard/) | Bảng quản lý kết nối, người chơi, ván đấu, nhật ký và vi phạm. |
| [Shared](Shared/) | Kiểu dữ liệu và [giao thức TCP](docs/protocol.md) dùng chung giữa ứng dụng và máy chủ. |
| [DataBase](DataBase/) | Tập lệnh tạo và cập nhật cơ sở dữ liệu SQL Server. |
| [scripts](scripts/) | Đóng gói, tạo chứng chỉ và cài các thành phần trên Azure. |
| [Chess.Tests](Chess.Tests/) | Kiểm thử luật cờ, TCP, email, lưu trữ và luyện tập. |
| [assets](assets/) | Sơ đồ kiến trúc, ảnh giao diện và cấu hình kết nối công khai để đóng gói client. |
| [docs](docs/) | Giao thức, triển khai, báo cáo cuối kỳ, slide và kịch bản demo. |

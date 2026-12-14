# Chạy và tích hợp server/TCP

## Chọn cách chạy máy chủ

| Môi trường | Cách khởi động | Kết nối của người chơi |
|---|---|---|
| Máy cá nhân | Chạy `ChessDashboard` hoặc `ChessSever` từ mã nguồn | Client không có `server.json` hiển thị **Cài đặt kết nối**. Mặc định dùng `127.0.0.1:9000`. |
| Azure Windows VM | Dịch vụ `NT106Chess` chạy `ChessSever.exe --service --config` với đường dẫn cấu hình | Client phát hành đọc `server.json` cạnh tệp thực thi, bật TLS và ẩn phần nhập địa chỉ. |

`ChessDashboard` quản lý máy chủ do chính nó khởi động. Để xem tình trạng dịch vụ trên Azure, dùng `Get-Service NT106Chess` và nhật ký tại `C:\ProgramData\NT106Chess\Logs\server.log`.

## Thông số mặc định

- Máy chủ .NET 10 có giới hạn 100 kết nối trong [ServerOptions](../ChessSever/ServerOptions.cs). Đây là ngưỡng cấu hình. Kịch bản kiểm thử đồng thời đã chạy với 10 client trong 5 phòng.
- Client WinForms dùng chung giao thức trong `Shared`, có form cấp mã/đặt lại mật khẩu.
- Đăng ký với tên 3–20 ký tự chữ ASCII/số/gạch dưới, email duy nhất, mã xác nhận 6 số và mật khẩu 8–128 ký tự có chữ và số.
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

[Slide minh họa Elo](Moi-ban-dau-rieng.pptx) · [Bài thuyết trình 14 slide](bao-cao/02_Co_vua_truc_tuyen_Nhom_10.pptx) · [Kịch bản 5 người và 5 phút demo](bao-cao/01_Kich_ban_Nhom_10_15_phut.pdf)

1. Đăng nhập hai tài khoản đã kết bạn trên hai cửa sổ, ghi lại Elo của mỗi người tại sảnh.
2. Trên cửa sổ thứ nhất, chọn **Bạn bè → Mời chơi**. Trên cửa sổ thứ hai, chọn **Đồng ý**. Cả hai bấm **Sẵn sàng**.
3. Đi vài nước rồi cho một bên đầu hàng. Về sảnh, mở **Ván đã chơi** để xem kết quả và đối chiếu Elo của cả hai với điểm ban đầu.
4. Nếu dùng SQL Server, có thể so sánh với một ván **Xếp hạng** có người thắng để minh họa sự khác biệt.

## Triển khai Azure Windows VM

### Yêu cầu và gói phát hành

Chuẩn bị VM Windows Server x64 với địa chỉ IPv4 công cộng tĩnh. Các lệnh dưới đây minh họa bằng `20.1.2.3`. Thay bằng địa chỉ của VM ở cả ba bước đóng gói, tạo chứng chỉ và phát hành client.

Từ máy phát triển có .NET 10 SDK, phát hành server và client dạng self-contained cho Windows x64:

```powershell
.\scripts\Publish-Azure.ps1 -ServerHost 20.1.2.3
```

Mặc định các ZIP và tệp SHA-256 nằm trong `artifacts/azure/`. Dùng `-OutputRoot` để chọn thư mục khác. Chuyển `NT106Chess-server-win-x64.zip` lên VM và giải nén vào thư mục tạm, ví dụ `C:\Chess\Setup`. Trình cài đặt chép nội dung sang `C:\Chess\Server`, vì vậy hai thư mục cần khác nhau. Gói client ở bước này chưa có dấu vân tay của chứng chỉ tự ký.

### Cài dịch vụ trên VM

1. Cài SQL Server Express với instance `SQLEXPRESS` và công cụ `sqlcmd`. Chỉ server ứng dụng cần truy cập SQL; **không** mở cổng public 1433.
2. Mở PowerShell bằng quyền Administrator trong thư mục server đã giải nén và tạo chứng chỉ cho **đúng** public IP tĩnh:

   ```powershell
   Set-ExecutionPolicy -Scope Process Bypass
   .\New-Azure-TlsCertificate.ps1 -PublicIp 20.1.2.3
   ```

   Script tạo PFX tự ký với SAN IP chuẩn, password ngẫu nhiên và fingerprint SHA-256. Giữ lại password và fingerprint trong lúc triển khai. Chứng chỉ tự ký hết hạn sau 365 ngày; khi thay chứng chỉ phải cập nhật pin trong client và phát hành client mới.

3. Tạo `hosting.json` từ mẫu, đặt `CHESS_TLS_PASSWORD` thành mật khẩu vừa tạo và giữ `CHESS_TLS_PFX` là `server.pfx`. Điền [cấu hình SMTP](#gửi-mã-qua-email-thật) để mở đăng ký. Giữ tệp PFX và cấu hình ngoài thư mục chứa bộ cài.

   ```powershell
   $configDir = Join-Path $env:USERPROFILE 'NT106Config'
   New-Item -ItemType Directory -Path $configDir -Force
   Move-Item .\server.pfx $configDir
   Copy-Item .\hosting.example.json "$configDir\hosting.json"
   notepad "$configDir\hosting.json"
   ```

4. Cài database schema và Windows Service:

   ```powershell
   .\Install-Azure-Server.ps1 -ConfigPath "$configDir\hosting.json"
   Get-Service NT106Chess
   Get-Content C:\ProgramData\NT106Chess\Logs\server.log -Tail 30
   ```

   Installer cấu hình listener TCP/TLS, cài schema, cấp quyền `db_owner` trên riêng `OnlineChessDB` cho service account `NetworkService`, giới hạn ACL cho secrets, tạo Windows Firewall rule và cài service Automatic/Delayed Start với chính sách restart. Stockfish có thể thêm lúc build nếu có executable được cấp phép; không bắt buộc để chơi hai người.

5. Trong Azure Portal mở **VM → Networking → Network settings**, thêm inbound rule `TCP 9000`, source `Any`, destination port `9000`. Giữ RDP `3389` chỉ cho IP quản trị. Không mở `1433`, không upload PFX/password vào source control.

### Phát hành client ghim fingerprint

Dùng fingerprint chính xác mà script chứng chỉ in ra:

```powershell
.\scripts\Publish-Azure.ps1 -ServerHost 20.1.2.3 `
  -CertificateSha256 0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF
```

Gửi ZIP `NT106Chess-client-win-x64.zip` trong `artifacts/azure/` cho người chơi. Gói client có `server.json` trỏ thẳng đến VM, bật TLS và ghim chứng chỉ; người chơi chỉ giải nén, mở `ChessClient.exe`, tạo tài khoản và đăng nhập. Phát hành client mới nếu IP hoặc fingerprint thay đổi. Các kết nối không mã hóa hoặc fingerprint sai sẽ bị từ chối.

Nếu client không kết nối được, kiểm tra dịch vụ, nhật ký khởi động, quy tắc TCP 9000 và chứng chỉ của VM. Dùng SHA-256 của **chứng chỉ** cho `-CertificateSha256`. Tệp `.zip.sha256` chỉ dùng để đối chiếu gói nén.

### Cập nhật dịch vụ và phát hành client

Giải nén [gói server mới nhất](https://github.com/Ferr122/Chess-Game-NT106/releases/latest/download/NT106Chess-server-win-x64.zip) vào thư mục riêng, ví dụ `C:\Chess\Update`. Chờ các ván đang chơi kết thúc và sao lưu cấu hình. Mở PowerShell với quyền quản trị trong thư mục vừa giải nén. Trình cài dừng dịch vụ trước khi chép tệp, giữ đường dẫn Stockfish đã cài riêng và khởi động lại.

```powershell
.\Install-Azure-Server.ps1 -ConfigPath 'C:\ProgramData\NT106Chess\hosting.json'
Get-Service NT106Chess
Select-String -Path 'C:\ProgramData\NT106Chess\Logs\server.log' -SimpleMatch 'Storage=' |
    Select-Object -Last 1
```

Nếu bộ cài v1.0.0 dừng ở bước cấu hình tài khoản dịch vụ trên PowerShell 5.1, chạy lại các lệnh trên từ gói v1.0.1 trở lên với `hosting.json` hiện có. Khi chỉ đổi cấu hình SMTP, chờ các ván kết thúc rồi chạy `Restart-Service NT106Chess` để nạp lại cấu hình.

Khi đẩy thẻ phiên bản dạng `v*`, [GitHub Actions](../.github/workflows/release.yml) build, chạy bộ kiểm thử cơ bản và tạo GitHub Release. Kiểm tra [cấu hình client công khai](../assets/azure-client.json) trước khi gắn thẻ. Các gói client, server, tài liệu và tệp kiểm tra SHA-256 xuất hiện trong mục Assets. Gắn thẻ mã nguồn không cập nhật dịch vụ trên VM.

### Cấu hình đang chạy

Dịch vụ đọc `C:\ProgramData\NT106Chess\hosting.json` lúc khởi động. [ServerHost](../ChessSever/ServerHost.cs) ưu tiên biến môi trường của tiến trình khi trùng tên với trường trong JSON. `server.json` phía client chỉ chứa `host`, `port` và `certificateSha256` khi ghim chứng chỉ. Khóa API, mật khẩu và tệp PFX nằm phía máy chủ.

Ngày 15/12/2026, máy chủ Azure của nhóm phản hồi `Hello` với `rulesMode=Standard`, `mailMode=Smtp` và trả `OK` cho `Ping` qua TLS 1.3. Client đã đối chiếu dấu vân tay SHA-256 với `server.json`. Để kiểm tra thư đến hộp thư, bấm **Gửi mã** trong màn hình đăng ký và đối chiếu với [nhật ký SMTP](#gửi-mã-qua-email-thật). Để kiểm tra một ván hoàn chỉnh, thực hiện [kịch bản mời bạn đấu riêng](#demo-khi-thuyết-trình).

### Stockfish 19 và kiểm duyệt chat trên Azure

Đóng các client trước khi cập nhật vì mỗi thao tác cần khởi động lại dịch vụ. Trên VM, mở PowerShell bằng quyền Administrator trong thư mục chứa các script của gói server. Chạy từng lệnh cho tính năng cần bật.

```powershell
.\Install-Stockfish.ps1
.\Enable-ChatModeration.ps1
```

`Install-Stockfish.ps1` tải Stockfish 19 bản Windows x64 từ bản phát hành chính thức, kiểm tra SHA-256 và giao thức UCI, rồi đặt `CHESS_STOCKFISH_PATH` trong `C:\ProgramData\NT106Chess\hosting.json`. Nếu đã tải ZIP, dùng `-ArchivePath` để chọn tệp. Kiểm tra bằng cách mở **Chơi với máy**, chọn màu Đen và đợi máy đi nước đầu tiên.

Chạy `Enable-ChatModeration.ps1` trong phiên PowerShell tương tác trên VM qua Remote Desktop. Nhập khóa vào lời nhắc ẩn. Script gửi chuỗi thử `Good game!` tới `/v1/moderations` rồi lưu `CHESS_MODERATION_API_KEY` trong `hosting.json` có giới hạn quyền truy cập. Không nhập khóa vào Azure Run Command, mã nguồn hoặc gói client. Khi đổi khóa, chạy lại script.

Máy chủ lọc từ cấm cục bộ trước. Khi bật kiểm duyệt, máy chủ gửi nội dung tin chưa bị chặn tới `omni-moderation-latest`. Nếu yêu cầu lỗi hoặc quá 1,8 giây, máy chủ ghi `ModerationLocalOnly` và dùng kết quả cục bộ. Khóa `CHESS_MODERATION_API_KEY` chỉ cấp cho kiểm duyệt. Cấu hình cũ `OPENAI_API_KEY` vẫn bật nhận xét ván cờ và được dùng cho kiểm duyệt nếu chưa có khóa riêng.

```powershell
Get-Service NT106Chess
Select-String -Path C:\ProgramData\NT106Chess\Logs\server.log -SimpleMatch 'Storage=' | Select-Object -Last 1
```

Sau khi bật cả hai tính năng, dòng khởi động sẽ có `Stockfish=True Moderation=True`. `Coach=False` là trạng thái bình thường khi chỉ cấu hình khóa kiểm duyệt. Để kiểm tra API trong lúc chơi, gửi một tin lịch sự ở sảnh và kiểm tra xem có sự kiện `ModerationLocalOnly` cùng thời điểm hay không.

### Chạy trong mạng LAN

Để thử từ máy khác trên cùng LAN, xem [TLS cho mạng LAN](#tls-cho-mạng-lan).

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

Đặt các biến môi trường trong terminal chạy server hoặc điền các khóa cùng tên vào `hosting.json` trên VM rồi khởi động lại dịch vụ. Cần cấu hình SMTP trước khi mở đăng ký trên VM.

| Biến | Ý nghĩa |
|---|---|
| `CHESS_SMTP_HOST` | Host SMTP do nhà cung cấp cung cấp |
| `CHESS_SMTP_PORT` | Cổng SMTP, mặc định 587 với StartTls hoặc 465 với SslOnConnect |
| `CHESS_SMTP_FROM` | Địa chỉ gửi được nhà cung cấp cho phép |
| `CHESS_SMTP_USER` | Tên đăng nhập SMTP, bỏ trống nếu relay không yêu cầu xác thực |
| `CHESS_SMTP_PASSWORD` | Credential SMTP do nhà cung cấp cấp |
| `CHESS_SMTP_SECURITY` | `StartTls` hoặc `SslOnConnect`; mặc định `StartTls` |

Khởi động server **không có** `--demo-mail`. SMTP được gửi qua MailKit, kiểm chứng chỉ bình thường và không hạ xuống kết nối không mã hóa. Nhà cung cấp phải hỗ trợ phương thức xác thực được cấu hình. Không ghi credential vào file được commit.

Với Gmail, dùng `smtp.gmail.com`, cổng `587`, `StartTls`, địa chỉ Gmail cho cả `CHESS_SMTP_FROM` và `CHESS_SMTP_USER`, cùng mật khẩu ứng dụng Google cho `CHESS_SMTP_PASSWORD` nếu tài khoản hỗ trợ. `--demo-mail` luôn ưu tiên lưu thư cục bộ.

Nếu không cấu hình SMTP và không bật demo, cả yêu cầu mã đăng ký và đặt lại mật khẩu đều trả `MAIL_UNAVAILABLE`. Tài khoản đã có vẫn đăng nhập được.

Khi đăng ký, bấm **Gửi mã** rồi nhập mã 6 chữ số từ thư **Mã xác nhận đăng ký**. Máy chủ chỉ tạo tài khoản sau khi xác nhận đúng email. Mã có hạn 5 phút, tối đa 5 lần nhập sai và được gửi lại sau 60 giây. Mã mới thay thế mã cũ cho cùng mục đích. Mã đăng ký và mã đặt lại mật khẩu được kiểm tra riêng.

Kiểm tra `Mail=Smtp` khi khởi động và các sự kiện `RegistrationDeliveryAccepted` hoặc `ResetDeliveryAccepted` khi SMTP nhận thư. Nếu thấy `RegistrationDeliveryFailed` hoặc `ResetDeliveryFailed`, kiểm tra cấu hình theo loại lỗi trong log.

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
| `CHESS_PORT` | `9000`. Client không có `server.json` cũng đọc biến này và cho phép đổi ở màn hình đăng nhập. |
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

`ChessSever/ServerHost.cs` khởi tạo `StandardChessRules`. Client và server dùng `BoardEncoding` để đổi tọa độ giữa `ChessBoard.Grid[0,0]` (a8) và `ChessPosition.Board[0]` (a1). `TryMove` đi trên bản sao của thế cờ để kiểm tra gợi ý và đi lại mà vẫn giữ đúng lịch sử lặp, bộ đếm 50 nước và quyền nhập thành. `CanMate` cho biết bên còn giờ có khả năng chiếu hết hay không. Máy chủ quản lý đồng hồ, thứ tự lượt, lịch sử, đề nghị hòa và kết nối.

`GameCoordinator` giữ ván đang chơi trong RAM. SQL lưu các ván đã kết thúc để có thể xem lại sau khi khởi động máy chủ. Client áp dụng trạng thái từ sự kiện `MoveApplied` một lần. Nếu hết hạn chờ một yêu cầu, kiểm tra trạng thái trước khi thử lại thao tác thay đổi trận.

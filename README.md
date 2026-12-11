# ♟️ Online Chess Game - NT106 (Nhóm 10)

<p align="center">
  <img src="https://img.shields.io/badge/.NET-C%23-blueviolet?style=for-the-badge&logo=dotnet" alt=".NET C#" />
  <img src="https://img.shields.io/badge/UI-Windows%20Forms-blue?style=for-the-badge" alt="WinForms" />
  <img src="https://img.shields.io/badge/Networking-TCP%20Socket-brightgreen?style=for-the-badge" alt="TCP Socket" />
  <img src="https://img.shields.io/badge/Database-SQL%20Server-red?style=for-the-badge&logo=microsoftsqlserver" alt="SQL Server" />
  <img src="https://img.shields.io/badge/Course-NT106-orange?style=for-the-badge" alt="NT106" />
</p>

> **Đồ án môn học:** Lập trình Mạng Căn bản (NT106)  
> **Đề tài:** Xây dựng ứng dụng Game Cờ Vua Trực Tuyến theo mô hình Client - Server.

## Bản server/TCP hiện tại

Đã triển khai server TCP .NET 10 và client WinForms kiểm thử: đăng ký/đăng nhập, ghép trận, xác nhận sẵn sàng, đồng bộ bàn cờ, chat, đầu hàng, heartbeat và đặt lại mật khẩu bằng mã email.

**Phạm vi:** tài khoản hiện lưu bằng file cục bộ qua `IAccountStore`; luật cờ là `ScriptedDemo` với chuỗi khai cuộc chuẩn bị sẵn qua `IChessRules`. SQL Server, luật cờ đầy đủ, lịch sử và xếp hạng là các phần tích hợp tiếp theo. Các mục tổng quan phía dưới mô tả mục tiêu của cả nhóm.

Chạy từ thư mục repo, với .NET 10 SDK và Windows Desktop Runtime 10 cho client:

```powershell
dotnet build OnlineChess.slnx -c Release
dotnet run --project ChessSever -c Release -- --demo-mail
```

Mở hai terminal khác và chạy ở mỗi terminal:

```powershell
dotnet run --project ChessClient -c Release
```

Đăng ký hai tài khoản khác nhau, đăng nhập, cùng bấm **Tìm trận** và **Sẵn sàng**. Đi theo nước demo gợi ý trên giao diện. `--demo-mail` tạo email `.eml` cục bộ để thử reset; để gửi thư thật, cấu hình SMTP theo [hướng dẫn server](docs/server.md).

Chạy bộ kiểm thử độc lập (console runner; trả exit code khác 0 khi có lỗi):

```powershell
dotnet run --project Chess.Tests -c Release
```

Chi tiết: [chạy server, SMTP và tích hợp](docs/server.md) · [đặc tả giao thức TCP](docs/protocol.md).

---

## 📖 1. Tổng quan dự án

**Online Chess Game** là hệ thống cờ vua trực tuyến cho phép người chơi tạo tài khoản, đăng nhập, tìm kiếm đối thủ và tham gia thi đấu thời gian thực. Hệ thống được phát triển nhằm mô phỏng đầy đủ luật cờ vua tiêu chuẩn, tích hợp tính năng phòng chờ, ghép trận, chat trực tiếp trong trận đấu và lưu trữ lịch sử nước đi, kết quả vào cơ sở dữ liệu.

---

## ✨ 2. Tính năng chính

- 🔐 **Quản lý tài khoản:** Đăng ký, đăng nhập an toàn, cập nhật hồ sơ cá nhân và quản lý thông tin tài khoản.
- ⚔️ **Ghép trận trực tuyến:** Hệ thống hàng đợi tìm trận (Matchmaking) tự động kết nối 2 người chơi.
- ♟️ **Luật chơi hoàn chỉnh:** Kiểm tra nước đi hợp lệ của từng quân cờ, kiểm tra trạng thái Chiếu (Check), Chiếu hết (Checkmate), Hòa cờ (Stalemate / Draw).
- 💬 **Trò chuyện trực tuyến (In-game Chat):** Trao đổi tin nhắn thời gian thực giữa hai người chơi trong lúc thi đấu.
- 📜 **Lịch sử & Thống kê:** Lưu trữ từng nước đi của trận đấu, kết quả thắng/thua, hỗ trợ xem lại và xếp hạng người chơi.
- 🔄 **Đồng bộ thời gian thực:** Kết nối TCP Socket ổn định, phản hồi tức thì với độ trễ tối thiểu.

---

## 📋 3. Chi tiết các hạng mục công việc

| STT | Hạng mục / Module | Chi tiết công việc thực hiện |
| :---: | :--- | :--- |
| **01** | **Giao diện & Chức năng Client** | Thiết kế giao diện WinForms, xây dựng các form đăng nhập, đăng ký, phòng chờ và hồ sơ người dùng; kết nối giao diện với các chức năng từ Server. |
| **02** | **Server-side & Xử lý Kết nối TCP** | Xây dựng Server-side, xử lý kết nối TCP từ nhiều Client, tiếp nhận và phân phối yêu cầu, xử lý giao tiếp giữa Client và Server; phối hợp xây dựng chức năng đăng nhập và ghép trận. |
| **03** | **Cơ sở dữ liệu & Tích hợp Server** | Thiết kế cơ sở dữ liệu SQL Server, xây dựng các bảng, khóa chính, khóa ngoại và truy vấn dữ liệu; tích hợp Database với Server để lưu trữ tài khoản, trận đấu và lịch sử nước đi. |
| **04** | **Game Logic Cờ vua & Đồng bộ Bàn cờ** | Xây dựng logic cờ vua, xử lý nước đi hợp lệ, kiểm tra chiếu, chiếu hết và hòa cờ; phối hợp với Server để đồng bộ trạng thái trận đấu giữa hai người chơi. |
| **05** | **Tính năng Mở rộng, Kiểm thử & Báo cáo** | Xây dựng chức năng chat, lịch sử trận đấu và bảng xếp hạng; kiểm thử tích hợp toàn hệ thống, ghi nhận lỗi, phối hợp sửa lỗi và hoàn thiện báo cáo đồ án. |

---

## 🏗️ 4. Kiến trúc hệ thống & Cấu trúc thư mục

Hệ thống được tổ chức theo mô hình **Client - Server**:

```text
Chess-Game-NT106/
├── ChessClient/          # Giao diện Windows Forms người dùng, xử lý thao tác bàn cờ
├── ChessSever/           # Ứng dụng Server quản lý kết nối TCP, phòng đấu, logic và DB
├── Shared/               # Thư viện lớp dùng chung (Giao thức mạng, Packet, DTO, Enums)
├── DataBase/             # Chứa script khởi tạo cơ sở dữ liệu
│   └── MainDataBase.sql  # Script tạo cấu trúc bảng, khóa chính/ngoại, index
├── OnlineChess.slnx      # Solution quản lý toàn bộ dự án
└── README.md             # Tài liệu hướng dẫn dự án
```

### 📡 Giao thức truyền thông
- **Mô hình kết nối:** TCP Socket kết nối liên tục (Persistent Connection).
- **Cơ chế xử lý:** Server lắng nghe đa luồng (`Multi-threaded / Asynchronous Socket`) để xử lý đồng thời nhiều Client.
- **Dữ liệu trao đổi:** Đóng gói dạng chuỗi/packet chuẩn hóa trong `Shared`, hỗ trợ phân tích và phản hồi trạng thái nhanh chóng.

---

## 🛠️ 5. Công nghệ sử dụng

- **Ngôn ngữ lập trình:** C# (.NET 10)
- **Giao diện người dùng (UI):** Windows Forms (WinForms)
- **Giao thức mạng:** TCP Socket (System.Net.Sockets)
- **Hệ quản trị CSDL:** Microsoft SQL Server
- **Công cụ phát triển:** Visual Studio 2022 / JetBrains Rider, SQL Server Management Studio (SSMS)

---

## 🚀 6. Môi trường tích hợp SQL Server của nhóm

Phần này là kế hoạch tích hợp. `MainDataBase.sql` hiện là file khung; bản server/TCP chạy bằng file tài khoản cục bộ như hướng dẫn ở trên.

### Bước 1: Chuẩn bị môi trường
- Dùng .NET 10 SDK; nếu chạy bằng Visual Studio, dùng phiên bản hỗ trợ .NET 10 và workload **.NET desktop development**.
- Đã cài đặt [Microsoft SQL Server](https://www.microsoft.com/en-us/sql-server) và [SSMS](https://learn.microsoft.com/en-us/sql/ssms/download-sql-server-management-studio-ssms).

### Bước 2: Khởi tạo Cơ sở dữ liệu
1. Mở SQL Server Management Studio (SSMS) và kết nối tới server SQL của bạn.
2. Hoàn thiện file [MainDataBase.sql](DataBase/MainDataBase.sql) cùng thành viên phụ trách CSDL.
3. Thực thi (Execute) script để tạo cơ sở dữ liệu và các bảng liên quan.
4. Kiểm tra chuỗi kết nối (`Connection String`) trong file cấu hình của `ChessSever` cho khớp với SQL Server cục bộ của bạn.

### Bước 3: Mở và chạy ứng dụng
1. Mở solution `OnlineChess.slnx` bằng Visual Studio.
2. Build toàn bộ Solution (`Ctrl + Shift + B`).
3. **Khởi chạy Server:** Chuột phải vào project `ChessSever` -> Chọn **Debug** -> **Start New Instance** (hoặc chạy file `.exe` đã build).
4. **Khởi chạy Client:** Chuột phải vào project `ChessClient` -> Chọn **Debug** -> **Start New Instance** (có thể mở 2 Client cùng lúc để test ghép trận giữa 2 tài khoản).

---

## 🎯 7. Mục tiêu đồ án

- Áp dụng kiến thức nền tảng về lập trình mạng (TCP/IP Socket, giao thức truyền tin, truyền nhận dữ liệu bất đồng bộ).
- Hiện thực hóa một trò chơi hoàn chỉnh với logic phức tạp, đòi hỏi độ chính xác cao về tính toàn vẹn dữ liệu và đồng bộ trạng thái.
- Rèn luyện kỹ năng làm việc nhóm, thiết kế CSDL, phân chia module và tích hợp hệ thống.

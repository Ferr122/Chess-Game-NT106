# Giao thức TCP v1

## Khung và phong bì

Client giữ một kết nối TCP hai chiều trong suốt phiên, mặc định ở cổng `9000`. Bản Azure lấy địa chỉ và dấu vân tay SHA-256 từ `server.json`. Sau khi kết nối TCP và bắt tay TLS thành công, máy chủ gửi sự kiện `Hello`. Client cục bộ có thể dùng `127.0.0.1` khi chạy thử cùng máy.

```text
[4 byte unsigned big-endian: N][đúng N byte JSON UTF-8, không BOM]
```

`1 <= N <= 16384`. Đọc đủ từng phần, không coi một lần đọc là một thông điệp. EOF trước khung là đóng kết nối bình thường; EOF trong khung là dữ liệu bị cắt. Sai độ dài/JSON đóng kết nối lỗi.

Yêu cầu:

```json
{"v":1,"kind":"request","type":"Move","requestId":"req-7","data":{"matchId":"...","expectedVersion":2,"from":"e2","to":"e4","promotion":null}}
```

Phản hồi:

```json
{"v":1,"kind":"response","type":"Move","requestId":"req-7","ok":true,"code":"OK","message":"Thành công.","data":{"matchId":"...","version":3}}
```

Ví dụ phản hồi được rút gọn; dữ liệu `Move` thực tế là toàn bộ `MatchState`.

`requestId` không rỗng, tối đa 64 ký tự, duy nhất trong các yêu cầu đang chờ. `type` tối đa 40 ký tự, phân biệt hoa/thường. `v` phải bằng 1, `kind` phía client phải là `request`. Dữ liệu định nghĩa bằng record trong `Shared/Contracts.cs`.

Sự kiện có `kind=event`, không có `requestId`. Server có thể gửi sự kiện trước phản hồi của yêu cầu đã gây ra sự kiện; vòng nhận của client phải phân loại theo `kind`.

## Từ e2 đến e4

Trong ván hai người, mỗi lần xác nhận `Ready` đầu tiên tăng `version` một đơn vị. Khi cả hai đã sẵn sàng, máy chủ gửi riêng `ResumeTicket` cho từng người và phát `MatchStarted`. Lúc này `version=2`, `ply=0`.

| Bước | Bên gửi → bên nhận | Nội dung |
|---|---|---|
| 1 | Trắng → máy chủ | `Move` với `requestId=req-7`, `expectedVersion=2`, `from=e2`, `to=e4` |
| 2 | Máy chủ | `PacketRouter` chuyển yêu cầu tới `GameCoordinator.Move`. Trong khóa của phòng, máy chủ kiểm tra người chơi, đồng hồ, phiên bản, lượt và luật cờ. |
| 3 | Máy chủ → cả hai bên | Với nước đi hợp lệ, `MoveApplied` mang `MatchState` mới, `version=3`, `ply=1`, lượt Đen. |
| 4 | Máy chủ → Trắng | Phản hồi `Move` có `requestId=req-7` hoàn tất yêu cầu chờ. Giao diện chỉ thêm nước thứ nhất một lần. |

Nếu Đen gửi nước đi dựa trên phiên bản 2, máy chủ trả `OUT_OF_SYNC`. Khi phiên còn kết nối, dùng `GetState`. Khi mất kết nối, mở lại TCP/TLS và gửi `Resume` với vé riêng, mã ván và `knownPly`. Kiểm tra trạng thái nhận được trước khi quyết định đi tiếp.

## Yêu cầu

| Type | Data | Kết quả |
|---|---|---|
| `Hello` | `{}` | Phiên bản, chế độ luật cờ/email |
| `Ping` | `{}` | Phản hồi rỗng để thử kết nối |
| `Pong` | `{}` | Trả lời sự kiện `Ping`, không có phản hồi riêng |
| `RequestRegistrationCode` | `email` | `verificationId`, `expiresInSeconds`, `resendAfterSeconds`, `localPickup`. Mã 6 chữ số chỉ có trong thư. |
| `Register` | `username`, `email`, `password`, `verificationId`, `code` | Xác nhận mã một lần cho đúng email, tạo tài khoản và trả `UserInfo`. Người dùng đăng nhập sau đó. |
| `Login` | `username`, `password` | `UserInfo`, gắn danh tính vào phiên |
| `Logout` | `{}` | Gỡ khỏi phòng/hàng đợi và đóng kết nối sau phản hồi |
| `RequestPasswordReset` | `email` | `resetId`, `expiresInSeconds`, `resendAfterSeconds`; không trả mã |
| `ResetPassword` | `resetId`, `code`, `newPassword` | Đổi mật khẩu, tiêu thụ mã và thu hồi phiên cũ |
| `Lobby` | `{}` | `LobbyInfo` gồm hồ sơ, số người trực tuyến, bảng xếp hạng, lịch sử và các cờ `rulesAvailable`, `engine`, `moderation`, `coach` |
| `Avatar` | Ký hiệu quân cờ hoặc `{photo}` (JPEG 128 × 128, tối đa 10 KiB trước khi mã hóa Base64) | Cập nhật ảnh đại diện và trả `LobbyInfo` |
| `AvatarPhoto` | Mã ảnh 32 ký tự hex trong trường `avatar` | Trả `{photo}`. Client lưu ảnh theo mã để dùng lại khi chat và vào trận. |
| `People` | `tab` (`friends`, `requests`, `search`), `search`, `offset` | `PeoplePage` gồm tối đa 20 người, số lời mời đến và cờ `more` |
| `Friend` | `username`, `action` (`send`, `accept`, `decline`, `cancel`, `remove`) | Cập nhật quan hệ và gửi `FriendChanged` cho người kia nếu đang kết nối |
| `Profile` | Tên đăng nhập | `PlayerProfile` gồm quan hệ, trạng thái, thống kê đấu với người và lịch sử gần đây. Khi xem người khác chỉ thấy ván công khai. |
| `LobbyChat` | `matchId` rỗng, `text` | Phát `LobbyMessage` cho người trong sảnh |
| `Replay`, `Review` | `matchId`, `offset?` | Biên bản hoặc phân tích của người đã tham gia, mỗi trang tối đa 40 nước |
| `LiveGames` | `{}` | `LiveGame[]` của các ván công khai đang diễn ra |
| `Watch` | `matchId` | `LivePosition` ban đầu, sau đó nhận sự kiện cùng tên |
| `StopWatching` | `{}` | Rời bàn xem, trả `{}` |
| `FindMatch` | `mode?` | `ranked` (mặc định) hoặc `casual`. Trả `queued=true/false` và báo ghép trận qua `MatchFound` |
| `StartPractice` | `color`, `level` | `white`, `black` hoặc `random` cho người chơi, độ khó từ 1 đến 4. `MatchFound` có `mode=practice`, `level` và phía máy đã sẵn sàng. |
| `Hint` | `matchId`, `version` | Trả `uci` gợi ý khi tới lượt người chơi trong ván luyện tập. |
| `Undo` | `matchId`, `version` | Trả trạng thái và phát `MoveUndone` sau khi lùi về trước nước gần nhất của người chơi. Giữ thời gian đã dùng. |
| `CreateRoom` | `color?` | `white`, `black` hoặc `random` (mặc định). Trả `code` gồm 6 ký tự |
| `InviteFriend` | `username`, `color?` | Mời một người đã kết bạn. Màu quân của người mời như `CreateRoom`. Trả `code` và gửi `GameInvite` cho cả hai. |
| `DeclineInvite` | `code` | Người nhận từ chối lời mời đang chờ. Trả `{}`. |
| `JoinRoom` | `code` | Dùng mã một lần, không phân biệt hoa thường. Hai người nhận `MatchFound` với `mode=private` |
| `CancelMatch` | `{}` | Gỡ khỏi hàng đợi hoặc đóng phòng chờ. Nếu đã ghép thì trả `IN_MATCH` |
| `Ready` | `matchId` | `MatchState`; chờ cả hai trước khi bắt đầu |
| `Resume` | `matchId`, `key`, `knownPly` | Khôi phục chỗ trên kết nối mới, trả `state` và `opponentSecondsLeft` |
| `GetState` | `matchId` | `MatchState` hiện tại hoặc trạng thái trận vừa kết thúc của chính phiên |
| `Move` | `matchId`, `expectedVersion`, `from`, `to`, `promotion?` | Kiểm tra và trả `MatchState`; phát `MoveApplied` cho hai người |
| `Chat` | `matchId`, `text` | Phát `ChatReceived` trong phòng; text 1–500 ký tự |
| `Resign` | `matchId` | `MatchState` kết thúc; rời phòng chưa bắt đầu thì hủy trận |
| `OfferDraw`, `AcceptDraw`, `DeclineDraw` | `matchId` | Cập nhật đề nghị hòa hoặc kết thúc ván |
| `Rematch` | `matchId` | `pending` cho biết có cần chờ đối thủ xác nhận không |

Các lệnh trận yêu cầu đăng nhập. Server lấy người gửi từ phiên, không tin trường userId hoặc người thắng do client tự khai.

### Kiểm duyệt chat

`LobbyChat` và `Chat` dùng chung `ChatFilter`. Máy chủ kiểm tra quyền gửi và độ dài 1–500 ký tự, sau đó áp dụng bộ lọc cục bộ. Khi `moderation=true`, tin chưa bị chặn sẽ được kiểm tra thêm qua OpenAI. Khi API lỗi hoặc quá hạn 1,8 giây, bộ lọc cục bộ vẫn hoạt động. Cờ `coach` cho biết tính năng nhận xét ván cờ có được cấu hình hay không. Bản chỉ bật kiểm duyệt có thể trả `moderation=true` và `coach=false`.

Tin bị chặn không phát thành `LobbyMessage` hay `ChatReceived`. Trong cửa sổ một giờ, hai lần đầu trả `CHAT_BLOCKED`, lần thứ ba khóa chat 5 phút, các lần tiếp theo khóa 15 phút. Khi đang bị khóa, máy chủ trả `CHAT_MUTED`.

## Sự kiện

- `Hello`: mã phiên, giới hạn dữ liệu, `rulesMode`, `mailMode`, TLS và chu kỳ heartbeat.
- `Ping`: client trả `Pong` ngay cả khi người chơi đang suy nghĩ hoặc đang ở form reset.
- `MatchFound`, `ReadyChanged`, `MatchStarted`, `MoveApplied`, `MoveUndone`, `DrawChanged`, `MatchEnded` mang `MatchState`.
- `GameInvite` mang `{code, host, guest}` với `host` và `guest` là tên đăng nhập. Người nhận gửi `JoinRoom` với `code` để đồng ý. Chỉ phiên được mời có thể dùng mã này. Khi ghép thành công, hai bên nhận `MatchFound` với `mode=private`, kể cả khi tái đấu.
- `GameInviteClosed` mang `{code, reason}` để hai bên đóng đúng lời mời. Các lý do gồm `declined` (từ chối), `cancelled` (chủ phòng gửi `CancelMatch` hoặc một bên hủy kết bạn), `expired` (quá 5 phút), `disconnected` (mất kết nối) và `busy` (người nhận chuyển sang hoạt động khác).
- `RoomExpired` báo cho chủ phòng khi mã hết hạn sau 5 phút. `Rematch` giữ loại trận, đổi màu và đặt lại đồng hồ.
- Trong ván luyện tập, `Rematch` giữ độ khó. `ResumeMoves` gửi lại toàn bộ biên bản để khôi phục đúng ván ngay cả khi mất kết nối lúc đi lại. `Hint` và `Undo` trả `PRACTICE_ONLY` nếu cả hai bên là người chơi.
- `ResumeTicket` chứa mã khôi phục riêng cho mỗi bên và `graceSeconds`. Client chỉ giữ mã trong bộ nhớ đến khi kết thúc trận.
- `OpponentConnection` báo `matchId` và `secondsLeft`. Giá trị 0 báo đối thủ đã trở lại.
- `ResumeMoves` gửi các nước sau `knownPly`, tối đa 40 nước mỗi gói, trước phản hồi `Resume`. Client áp dụng các nước theo thứ tự rồi đồng bộ bàn cờ và đồng hồ từ `state`.
- `ChatReceived`: `matchId`, `sender` (`UserInfo`), `text`.
- `LivePosition` cập nhật sau mỗi nước đi và khi ván kết thúc.
- `ModeratorNotice` gửi chuỗi thông báo nhắc nhở, khóa hoặc mở quyền nhắn tin tới người được xử lý. Thao tác quản lý chỉ thực hiện tại máy chủ.
- `SessionRevoked`: mật khẩu đã đổi; cần đăng nhập lại.
- `ServerShutdown`: server đang dừng, sau đó kết nối đóng.
- `ProtocolError`: phong bì/phiên bản sai, sau đó kết nối đóng.

## Xem trực tiếp

`LiveGames` chỉ liệt kê các ván `ranked` và `casual` ở trạng thái `active`. Mỗi `LiveGame` gồm `matchId`, `mode`, `white`, `whiteElo`, `black`, `blackElo`, `whiteMs`, `blackMs`, `turnStartedMs`, `sideToMove`, `ply` và `viewers`.

`LivePosition` gồm `game`, `version`, `board`, `lastMove` (UCI), `notation` (tối đa 40 nước SAN gần nhất), `inCheck`, `result` và `reason`. Người xem không nhận tin nhắn trong ván hoặc mã khôi phục kết nối. Máy chủ tự gỡ người xem khi ván kết thúc hoặc khi mất kết nối.

## Trạng thái trận

`awaitingReady -> active -> finished` hoặc `aborted`. `version` tăng khi người chơi xác nhận sẵn sàng lần đầu, đi quân, đi lại, thay đổi đề nghị hòa hoặc kết thúc trận. Gửi lại `Ready` trong cùng trạng thái không tăng phiên bản. `ply` đếm số lượt đã đi trên biên bản hiện tại.

`MatchState` gồm `matchId`, `version`, `status`, `white`/`black` (`userId`, `username`, `ready`, `avatar`), `board`, `sideToMove`, `ply`, `readyDeadline`, `rulesMode`, `winnerId?`, `endReason?`, `inCheck`, `lastMove?`, `drawOfferedBy?`, `legalMoves`, `whiteMs`, `blackMs`, `turnStartedMs`, `mode`, `level` và `castlingRights`.

`whiteMs` và `blackMs` là số mili giây đã dùng trong các lượt đã dừng. Mỗi bên có 600000 ms. Khi `turnStartedMs` khác 0, trừ thêm thời gian tính từ mốc Unix này cho bên đang đi. Server quyết định `Timeout` hoặc `TimeoutDraw` nếu đối phương thiếu vật chất để chiếu hết.

`castlingRights` gồm các ký tự còn hiệu lực trong `KQkq`. Client dùng quyền nhập thành và `board` để xem trước chuỗi premove. Mỗi lượt, client kiểm tra nước đầu tiên theo `legalMoves` mới trước khi gửi một `Move`. Chuỗi premove và ghi chú bàn cờ chỉ lưu cục bộ.

`Lobby.games` trả `mode` và `eloDelta` của người xem nếu có dữ liệu SQL.

`sideToMove` là `white` hoặc `black`. `board` gồm 64 ký tự, thứ tự a1…h8 theo từng hàng tăng dần, `.` là trống. Client bỏ qua bản chụp phiên bản thấp hơn của cùng trận. `OUT_OF_SYNC` yêu cầu lấy lại trạng thái; không tự áp dụng hay tự gửi lại một nước không rõ kết quả.

Trong trận đang chơi, server giữ chỗ 30 giây từ khi phát hiện mất mạng. Client tự thử lại khi nhận `RESUME_PENDING`. Nếu gặp `RESUME_UNAVAILABLE`, người chơi cần đăng nhập lại để xem kết quả. Đồng hồ tiếp tục chạy suốt thời gian gián đoạn.

## Mã lỗi thường gặp

| Code | Ý nghĩa |
|---|---|
| `BAD_PACKET`, `BAD_INPUT`, `UNKNOWN_COMMAND` | Sai phong bì/dữ liệu/lệnh |
| `AUTH_REQUIRED`, `INVALID_CREDENTIALS` | Chưa đăng nhập hoặc thông tin đăng nhập sai |
| `ALREADY_ONLINE`, `ALREADY_LOGGED_IN`, `ACCOUNT_EXISTS` | Phiên/tài khoản trùng |
| `IN_MATCH`, `NOT_IN_MATCH`, `MATCH_NOT_ACTIVE`, `MATCH_NOT_READY` | Trạng thái phòng không cho phép |
| `ALREADY_WAITING`, `NO_ROOM` | Đang chờ ghép trận hoặc mã phòng không còn hợp lệ |
| `NOT_FRIEND`, `FRIEND_OFFLINE`, `FRIEND_BUSY` | Chưa kết bạn, người nhận ngoại tuyến hoặc đang bận |
| `RULES_UNAVAILABLE` | Máy chủ chưa tích hợp luật cờ, `Hello.rulesMode` là `Unavailable` |
| `NOT_LIVE`, `WATCHING` | Ván không mở cho người xem hoặc cần rời bàn đang xem trước |
| `CHAT_BLOCKED`, `CHAT_MUTED`, `NO_CHAT` | Tin bị chặn, tài khoản đang bị khóa chat hoặc đang đấu với máy |
| `NO_ENGINE`, `NO_ANALYSIS`, `NO_REPLAY` | Thiếu Stockfish, thiếu dữ liệu phân tích hoặc không có biên bản có thể truy cập |
| `OUT_OF_SYNC`, `NOT_YOUR_TURN`, `INVALID_MOVE` | Phiên bản/lượt/nước đi bị từ chối |
| `RESET_COOLDOWN`, `INVALID_RESET_CODE` | Chưa đến lúc cấp lại mã hoặc mã không còn hợp lệ |
| `REGISTRATION_COOLDOWN`, `INVALID_REGISTRATION_CODE` | Cần chờ 60 giây để gửi lại hoặc mã đăng ký sai, đã dùng, hết hạn hay không khớp email |
| `MAIL_UNAVAILABLE`, `RATE_LIMITED`, `SERVER_BUSY`, `SERVER_ERROR` | Chức năng chưa cấu hình, giới hạn tải hoặc lỗi nội bộ |

Lỗi nội bộ trả thông báo chung; log không chứa mật khẩu, mã reset, nội dung JSON hoặc credential SMTP.

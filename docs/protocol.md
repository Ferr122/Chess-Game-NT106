# Giao thức TCP v1

## Khung và phong bì

TCP persistent, mặc định cổng 9000. Trước dữ liệu ứng dụng có bắt tay TLS nếu listener được cấu hình TLS.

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

## Yêu cầu

| Type | Data | Kết quả |
|---|---|---|
| `Hello` | `{}` | Phiên bản, chế độ luật cờ/email |
| `Ping` | `{}` | Phản hồi rỗng để thử kết nối |
| `Pong` | `{}` | Trả lời sự kiện `Ping`, không có phản hồi riêng |
| `Register` | `username`, `email`, `password` | `UserInfo`; đăng ký không tự đăng nhập |
| `Login` | `username`, `password` | `UserInfo`, gắn danh tính vào phiên |
| `Logout` | `{}` | Gỡ khỏi phòng/hàng đợi và đóng kết nối sau phản hồi |
| `RequestPasswordReset` | `email` | `resetId`, `expiresInSeconds`, `resendAfterSeconds`; không trả mã |
| `ResetPassword` | `resetId`, `code`, `newPassword` | Đổi mật khẩu, tiêu thụ mã và thu hồi phiên cũ |
| `FindMatch` | `{}` | `queued=true/false`; ghép trận được báo qua `MatchFound` |
| `CancelMatch` | `{}` | Gỡ khỏi hàng đợi; nếu đã có phòng thì trả `IN_MATCH` |
| `Ready` | `matchId` | `MatchState`; chờ cả hai trước khi bắt đầu |
| `GetState` | `matchId` | `MatchState` hiện tại hoặc trạng thái trận vừa kết thúc của chính phiên |
| `Move` | `matchId`, `expectedVersion`, `from`, `to`, `promotion?` | Kiểm tra và trả `MatchState`; phát `MoveApplied` cho hai người |
| `Chat` | `matchId`, `text` | Phát `ChatReceived` trong phòng; text 1–500 ký tự |
| `Resign` | `matchId` | `MatchState` kết thúc; rời phòng chưa bắt đầu thì hủy trận |

Các lệnh trận yêu cầu đăng nhập. Server lấy người gửi từ phiên, không tin trường userId hoặc người thắng do client tự khai.

## Sự kiện

- `Hello`: mã phiên, giới hạn dữ liệu, `rulesMode`, `mailMode`, TLS và chu kỳ heartbeat.
- `Ping`: client trả `Pong` ngay cả khi người chơi đang suy nghĩ hoặc đang ở form reset.
- `MatchFound`, `ReadyChanged`, `MatchStarted`, `MoveApplied`, `MatchEnded`: data là `MatchState`.
- `ChatReceived`: `matchId`, `sender` (`UserInfo`), `text`.
- `SessionRevoked`: mật khẩu đã đổi; cần đăng nhập lại.
- `ServerShutdown`: server đang dừng, sau đó kết nối đóng.
- `ProtocolError`: phong bì/phiên bản sai, sau đó kết nối đóng.

## Trạng thái trận

`awaitingReady -> active -> finished` hoặc `aborted`. `version` tăng khi người chơi xác nhận sẵn sàng lần đầu, nước đi được chấp nhận hoặc trận kết thúc. Gửi lại `Ready` trong cùng trạng thái không tăng phiên bản.

`MatchState`: `matchId`, `version`, `status`, `white`/`black` (`userId`, `username`, `ready`), `board`, `sideToMove`, `ply`, `readyDeadline`, `rulesMode`, `nextDemoMove?`, `winnerId?`, `endReason?`.

`sideToMove` là `white` hoặc `black`. `board` gồm 64 ký tự, thứ tự a1…h8 theo từng hàng tăng dần, `.` là trống. Client bỏ qua bản chụp phiên bản thấp hơn của cùng trận. `OUT_OF_SYNC` yêu cầu lấy lại trạng thái; không tự áp dụng hay tự gửi lại một nước không rõ kết quả.

`nextDemoMove` chỉ dùng cho `ScriptedDemo`; khi tích hợp luật cờ thật có thể trả null. Mất kết nối hiện hủy trận, không tự reconnect hoặc cho người khác nhận chỗ người chơi.

## Mã lỗi thường gặp

| Code | Ý nghĩa |
|---|---|
| `BAD_PACKET`, `BAD_INPUT`, `UNKNOWN_COMMAND` | Sai phong bì/dữ liệu/lệnh |
| `AUTH_REQUIRED`, `INVALID_CREDENTIALS` | Chưa đăng nhập hoặc thông tin đăng nhập sai |
| `ALREADY_ONLINE`, `ALREADY_LOGGED_IN`, `ACCOUNT_EXISTS` | Phiên/tài khoản trùng |
| `IN_MATCH`, `NOT_IN_MATCH`, `MATCH_NOT_ACTIVE`, `MATCH_NOT_READY` | Trạng thái phòng không cho phép |
| `OUT_OF_SYNC`, `NOT_YOUR_TURN`, `INVALID_MOVE` | Phiên bản/lượt/nước đi bị từ chối |
| `RESET_COOLDOWN`, `INVALID_RESET_CODE` | Chưa đến lúc cấp lại mã hoặc mã không còn hợp lệ |
| `MAIL_UNAVAILABLE`, `RATE_LIMITED`, `SERVER_BUSY`, `SERVER_ERROR` | Chức năng chưa cấu hình, giới hạn tải hoặc lỗi nội bộ |

Lỗi nội bộ trả thông báo chung; log không chứa mật khẩu, mã reset, nội dung JSON hoặc credential SMTP.

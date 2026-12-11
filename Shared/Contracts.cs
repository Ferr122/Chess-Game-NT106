namespace Shared;

public sealed record RegisterRequest(string Username, string Email, string Password);
public sealed record LoginRequest(string Username, string Password);
public sealed record ResetCodeRequest(string Email);
public sealed record ResetPasswordRequest(string ResetId, string Code, string NewPassword);
public sealed record ResetCodeReceipt(string ResetId, int ExpiresInSeconds, int ResendAfterSeconds);
public sealed record UserInfo(string Id, string Username);
public sealed record MatchRequest(string MatchId);
public sealed record MoveRequest(string MatchId, int ExpectedVersion, string From, string To,
    string? Promotion = null);
public sealed record ChatRequest(string MatchId, string Text);
public sealed record PlayerInfo(string UserId, string Username, bool Ready);
public sealed record MatchState(string MatchId, int Version, string Status,
    PlayerInfo White, PlayerInfo Black, string Board, string SideToMove, int Ply,
    DateTimeOffset ReadyDeadline, string RulesMode, string? NextDemoMove,
    string? WinnerId = null, string? EndReason = null);
public sealed record ServerHello(string SessionId, int ProtocolVersion, int MaxBodyBytes,
    string RulesMode, string MailMode, bool Tls, int HeartbeatSeconds);

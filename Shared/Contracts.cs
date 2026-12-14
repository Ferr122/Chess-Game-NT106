namespace Shared;

public sealed record RegistrationCodeRequest(string Email);
public sealed record RegistrationCodeReceipt(string VerificationId, int ExpiresInSeconds, int ResendAfterSeconds, bool LocalPickup);
public sealed record RegisterRequest(string Username, string Email, string Password, string? VerificationId = null, string? Code = null);
public sealed record LoginRequest(string Username, string Password);
public sealed record ResetCodeRequest(string Email);
public sealed record ResetPasswordRequest(string ResetId, string Code, string NewPassword);
public sealed record ResetCodeReceipt(string ResetId, int ExpiresInSeconds, int ResendAfterSeconds);
public sealed record UserInfo(string Id, string Username, string Avatar = "♞");
public sealed record PeopleRequest(string Tab, string Search = "", int Offset = 0);
public sealed record FriendAction(string Username, string Action);
public sealed record AvatarUpload(byte[] Photo);
public sealed record Person(string Username, string Avatar, int Elo, string Relation, string Status = "offline");
public sealed record PeoplePage(Person[] Players, int Incoming, bool More)
{
    public const int Size = 20;
}
public sealed record PlayerProfile(Person Player, int Wins, int Draws, int Losses, long Seconds, GameSummary[] Games);
public sealed record ChatMessage(UserInfo Sender, string Text, string? MatchId = null);
public static class Avatars
{
    public const int Size = 128, MaxBytes = 10240;
    public static readonly string[] Pieces = ["♞", "♜", "♛", "♚", "♝", "♟"];
    public static bool IsPhoto(string key) => key.Length == 32 && key.All(char.IsAsciiHexDigit);
}
public sealed record MatchRequest(string MatchId);
public sealed record LiveGame(string MatchId, string Mode, string White, int WhiteElo, string Black, int BlackElo,
    long WhiteMs, long BlackMs, long TurnStartedMs, string SideToMove, int Ply, int Viewers);
public sealed record LivePosition(LiveGame Game, int Version, string Board, string? LastMove, string[] Notation,
    bool InCheck, string? Result, string? Reason);
public sealed record FindMatchRequest(string Mode = "ranked");
public sealed record CreateRoomRequest(string Color = "random");
public sealed record RoomCode(string Code);
public sealed record InviteFriendRequest(string Username, string Color = "random");
public sealed record GameInvite(string Code, string Host, string Guest);
public sealed record GameInviteClosed(string Code, string Reason);
public sealed record PracticeRequest(string Color, int Level);
public sealed record PracticeAction(string MatchId, int Version);
public sealed record MoveHint(string Uci);
public static class MatchMode
{
    public static readonly string[] Levels = ["Mới tập", "Trung bình", "Khó", "Chuyên gia"];
    public static string Computer(int level) => $"Máy ({Levels[level - 1]})";
    public const int ClockMs = 600_000;
    public static string Title(string mode) => mode switch
    {
        "practice" => "Đấu với máy", "private" => "Phòng riêng", "casual" => "Giải trí", _ => "Xếp hạng"
    };
}
public sealed record ResumeTicket(string MatchId, string Key, int GraceSeconds);
public sealed record ResumeRequest(string MatchId, string Key, int KnownPly);
public sealed record OpponentConnection(string MatchId, int SecondsLeft);
public sealed record ResumeResult(MatchState State, int OpponentSecondsLeft);
public sealed record MoveRequest(string MatchId, int ExpectedVersion, string From, string To,
    string? Promotion = null);
public sealed record ChatRequest(string MatchId, string Text);
public sealed record PlayerInfo(string UserId, string Username, bool Ready, string Avatar = "♞");
public sealed record MatchState(string MatchId, int Version, string Status,
    PlayerInfo White, PlayerInfo Black, string Board, string SideToMove, int Ply,
    DateTimeOffset ReadyDeadline, string RulesMode,
    string? WinnerId = null, string? EndReason = null, bool InCheck = false,
    PlayedMove? LastMove = null, string? DrawOfferedBy = null, string LegalMoves = "",
    long WhiteMs = 0, long BlackMs = 0, long TurnStartedMs = 0, string Mode = "ranked", int Level = 0,
    string CastlingRights = "");
public sealed record PlayedMove(int Ply, string Uci, string San, string Board);
public sealed record ReplayRequest(string MatchId, int Offset = 0);
public sealed record ReplayPage(string StartBoard, int Count, PlayedMove[] Moves)
{
    public const string InitialBoard = "RNBQKBNRPPPPPPPP................................pppppppprnbqkbnr";
}
public sealed record GameSummary(string MatchId, string White, string Black, string Result, string Reason, DateTimeOffset Ended,
    string Mode = "ranked", int? EloDelta = null);
public sealed record Standing(string Username, int Elo, int Wins, int Draws, int Losses, string Avatar = "♞");
public sealed record LobbyInfo(int Online, Standing Me, Standing[] Leaders, GameSummary[] Games, bool Moderation, bool Engine, bool Coach,
    bool RulesAvailable = true);
public sealed record Evaluation(int Ply, int Score, string Best, int Loss);
public sealed record ReviewPage(string Status, string Comment, int Count, Evaluation[] Scores)
{
    public static string PlainDashes(string text) => text.Replace('\u2013', '-').Replace('\u2014', '-')
        .Replace('\u2011', '-').Replace('\u2010', '-').Replace('\u2212', '-');
}
public sealed record ServerHello(string SessionId, int ProtocolVersion, int MaxBodyBytes,
    string RulesMode, string MailMode, bool Tls, int HeartbeatSeconds);

namespace Shared;

public sealed record MatchResult(string Title, string Message)
{
    public static MatchResult? FromState(MatchState state, string? userId)
    {
        string reason = state.EndReason switch
        {
            "Checkmate" => "Chiếu hết.",
            "Stalemate" => "Hết nước đi hợp lệ nhưng vua không bị chiếu (hòa bí).",
            "Agreement" => "Hai bên đồng ý hòa.",
            "Repetition" => "Thế cờ lặp lại ba lần.",
            "FiftyMoves" => "50 nước mỗi bên không bắt quân hoặc đi tốt.",
            "InsufficientMaterial" => "Không đủ quân để chiếu hết.",
            "Timeout" => state.SideToMove == "white" ? "Trắng hết giờ." : "Đen hết giờ.",
            "TimeoutDraw" => "Hết giờ nhưng đối thủ không đủ quân để chiếu hết.",
            "Resigned" => "Một người chơi đã đầu hàng hoặc rời phòng.",
            "OpponentLeft" => "Một người chơi đã rời trận.",
            "OpponentDisconnected" => "Một người chơi đã mất kết nối.",
            "HeartbeatTimeout" => "Một người chơi mất liên lạc quá thời hạn.",
            "PasswordChanged" => "Một người chơi đã đổi mật khẩu và bị thu hồi phiên.",
            "ReadyTimeout" => "Hết thời gian xác nhận sẵn sàng.",
            "ServerShutdown" => "Máy chủ đã dừng.",
            "EngineError" => "Máy không thể tiếp tục ván cờ. Hãy thử lại sau.",
            "ServerError" => "Máy chủ gặp lỗi khi xử lý kết nối.",
            _ => "Trận đấu đã kết thúc."
        };
        if (state.Status == "aborted") return new("Trận bị hủy", $"Trận bị hủy. {reason}");
        if (state.Status != "finished") return null;
        if (state.WinnerId is null) return new("Hòa cờ", $"Hòa cờ. {reason}");
        PlayerInfo winner = state.WinnerId == state.White.UserId ? state.White : state.Black;
        bool participant = userId is not null && (userId == state.White.UserId || userId == state.Black.UserId);
        string title = !participant ? "Kết quả trận đấu" : state.WinnerId == userId ? "Chiến thắng" : "Thua cuộc";
        string result = !participant ? "Trận đấu đã kết thúc." : state.WinnerId == userId ? "Bạn thắng!" : "Bạn thua.";
        return new(title, $"{result} {reason} Người thắng: {winner.Username}.");
    }
}

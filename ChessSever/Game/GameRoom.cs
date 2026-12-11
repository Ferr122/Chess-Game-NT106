using ChessSever.Networking;
using Shared;

namespace ChessSever.Game;

internal sealed class GameRoom(ClientSession white, ClientSession black, IChessRules rules,
    DateTimeOffset readyDeadline)
{
    public object Gate { get; } = new();
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public ClientSession White { get; } = white;
    public ClientSession Black { get; } = black;
    public UserInfo WhiteUser { get; } = white.User!;
    public UserInfo BlackUser { get; } = black.User!;
    public bool WhiteReady { get; set; }
    public bool BlackReady { get; set; }
    public int Version { get; set; }
    public string Status { get; set; } = "awaitingReady";
    public ChessPosition Position { get; set; } = rules.InitialPosition();
    public string? WinnerId { get; set; }
    public string? EndReason { get; set; }
    public DateTimeOffset ReadyDeadline { get; } = readyDeadline;

    // Call while holding Gate. New snapshots contain only immutable strings/records.
    public MatchState Snapshot() => new(Id, Version, Status,
        new(WhiteUser.Id, WhiteUser.Username, WhiteReady), new(BlackUser.Id, BlackUser.Username, BlackReady),
        Position.Board, Position.SideToMove, Position.Ply, ReadyDeadline,
        rules.Mode, rules.SuggestedDemoMove(Position), WinnerId, EndReason);
}

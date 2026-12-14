using ChessSever.Networking;
using ChessSever.Services;
using Shared;
using Shared.Protocol;

namespace ChessSever.Game;

public sealed partial class GameCoordinator
{
    public LiveGame[] LiveGames(ClientSession session)
    {
        RequireUser(session);
        var games = new List<LiveGame>();
        foreach (var room in _rooms.Values)
        {
            lock (room.Gate)
                if (room.Public && room.Status == "active") games.Add(room.Listing());
        }
        return games.OrderByDescending(g => g.Viewers).ThenBy(g => g.MatchId).ToArray();
    }

    public void Watch(ClientSession session, Packet packet, MatchRequest request)
    {
        RequireUser(session);
        static ServiceException Unavailable() => new("NOT_LIVE", "Ván cờ này không còn mở cho người xem.");
        if (string.IsNullOrEmpty(request.MatchId) || !_rooms.TryGetValue(request.MatchId, out var room)) throw Unavailable();
        lock (room.Gate)
        {
            if (!room.Public || room.Status != "active" || CheckClockLocked(room)) throw Unavailable();
            lock (_lobby)
            {
                RequireAvailable(session, watching: true);
                CloseIncoming(session, "busy");
                session.Watching = room;
                room.Viewers.Add(session);
            }
            // Enqueue the initial position before a move or the final result can overtake it.
            session.Send(Packet.Reply(packet, room.LiveSnapshot()));
            log.Write("Watch", session.Id, room.Id);
        }
    }

    public void StopWatching(ClientSession session)
    {
        GameRoom? room;
        lock (_lobby) room = session.Watching;
        if (room == null) return;
        lock (room.Gate)
        lock (_lobby)
        {
            if (session.Watching != room) return;
            room.Viewers.Remove(session);
            session.Watching = null;
        }
    }

    private void UpdateViewersLocked(GameRoom room)
    {
        if (room.Viewers.Count == 0) return;
        var update = Packet.Event("LivePosition", room.LiveSnapshot());
        foreach (var viewer in room.Viewers) viewer.Send(update);
        if (room.Status == "active") return;
        lock (_lobby)
        {
            foreach (var viewer in room.Viewers) viewer.Watching = null;
            room.Viewers.Clear();
        }
    }
}

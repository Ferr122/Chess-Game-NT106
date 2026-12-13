namespace ChessSever;

public sealed record Activity(DateTimeOffset Time, string Action, string Session, string Match, string Code);

public sealed class ServerLog(Action<string>? output = null)
{
    private readonly object _gate = new();
    private readonly Queue<Activity> _recent = [];
    public Activity[] Recent() { lock (_gate) return _recent.Reverse().ToArray(); }
    private readonly Action<string> _output = output ?? Console.WriteLine;

    // Callers supply controlled event/error names, never packet bodies or exception messages.
    public void Write(string action, string session = "-", string match = "-", string code = "-")
    {
        var now = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            if (action is not ("Ping" or "Lobby" or "LiveGames" or "Review" or "GetState" or "Move"))
            {
                if (_recent.Count == 300) _recent.Dequeue();
                _recent.Enqueue(new(now, action, session, match, code));
            }
            _output($"{now:O} | {action} | session={session} | match={match} | code={code}");
        }
    }
}

namespace ChessSever;

public sealed class ServerLog(Action<string>? output = null)
{
    private readonly object _gate = new();
    private readonly Action<string> _output = output ?? Console.WriteLine;

    // Callers supply controlled event/error names, never packet bodies or exception messages.
    public void Write(string action, string session = "-", string match = "-", string code = "-")
    {
        lock (_gate)
            _output($"{DateTimeOffset.UtcNow:O} | {action} | session={session} | match={match} | code={code}");
    }
}

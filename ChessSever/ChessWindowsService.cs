using System.Runtime.Versioning;
using System.ServiceProcess;

namespace ChessSever;

[SupportedOSPlatform("windows")]
internal sealed class ChessWindowsService : ServiceBase
{
    private readonly string? _configPath;
    private readonly CancellationTokenSource _stop = new();
    private Task? _running;
    private StreamWriter? _log;

    public ChessWindowsService(string? configPath)
    {
        _configPath = configPath;
        ServiceName = "NT106Chess";
        CanShutdown = true;
    }

    protected override void OnStart(string[] args)
    {
        if (_configPath != null)
        {
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NT106Chess", "Logs");
            Directory.CreateDirectory(directory);
            _log = new StreamWriter(new FileStream(Path.Combine(directory, "server.log"), FileMode.Append,
                FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
            Console.SetOut(TextWriter.Synchronized(_log));
            Console.SetError(TextWriter.Synchronized(_log));
        }
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string[] serverArgs = _configPath is { } config ? ["--hosted", "--config", config] : ["--hosted"];
        _running = ServerHost.RunAsync(serverArgs, _stop.Token, (_, _) => ready.TrySetResult());
        // Report running only after SQL initialization and TCP binding succeed.
        Task.WhenAny(ready.Task, _running).Unwrap().GetAwaiter().GetResult();
        _ = ObserveServerAsync(_running);
    }

    private async Task ObserveServerAsync(Task running)
    {
        try { await running.ConfigureAwait(false); }
        catch (Exception) when (_stop.IsCancellationRequested) { return; }
        catch (Exception) { Environment.Exit(1); }
        if (!_stop.IsCancellationRequested) Environment.Exit(1);
    }

    protected override void OnStop()
    {
        _stop.Cancel();
        _running?.GetAwaiter().GetResult();
    }

    protected override void OnShutdown() => OnStop();

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _stop.Dispose(); _log?.Dispose(); }
        base.Dispose(disposing);
    }
}

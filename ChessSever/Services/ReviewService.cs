using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using ChessSever.Database;
using Shared;

namespace ChessSever.Services;

public sealed class ReviewService(string? engine, ChessAI ai, ChessDatabase? db, ServerLog log)
{
    private readonly ConcurrentDictionary<string, Lazy<Task<ReviewPage>>> _jobs = new();
    private readonly SemaphoreSlim _workers = new(2);
    public bool Available => File.Exists(engine);

    public ReviewPage Page(string id, PlayedMove[] moves, int offset)
    {
        if (!Available || moves.Length == 0) throw new ServiceException("NO_ANALYSIS", "Không có dữ liệu phân tích.");
        if (_jobs.Count >= 100)
            foreach (var entry in _jobs.Where(x => x.Value.IsValueCreated && x.Value.Value.IsCompleted).Take(20))
                _jobs.TryRemove(entry);
        var job = _jobs.GetOrAdd(id, _ => new(() => Task.Run(() => AnalyzeAsync(id, moves)))).Value;
        if (!job.IsCompleted) return new("pending", "", 0, []);
        var result = job.GetAwaiter().GetResult();
        if (result.Status == "error") _jobs.TryRemove(id, out _);
        return result with { Scores = result.Scores.Skip(offset).Take(40).ToArray() };
    }

    private async Task<ReviewPage> AnalyzeAsync(string id, PlayedMove[] moves)
    {
        await _workers.WaitAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var ct = timeout.Token;
            var cached = db == null ? null : await db.AnalysisAsync(id, ct);
            var review = cached == null ? null : JsonSerializer.Deserialize<ReviewPage>(cached);
            if (review != null && (!ai.CoachEnabled || review.Comment.Length > 0)) return review;
            var scores = review?.Scores ?? await EvaluateAsync(engine!, moves, ct);
            string coach = "";
            if (ai.CoachEnabled)
            {
                try { coach = await ai.ExplainAsync(moves, scores, ct); }
                catch (Exception e) { log.Write("CoachUnavailable", code: e.GetType().Name); }
            }
            review = new("ready", coach, scores.Length, scores);
            if (db != null)
            {
                try { await db.SaveAnalysisAsync(id, JsonSerializer.Serialize(review), ct); }
                catch (Exception e) { log.Write("ReviewCacheFailed", code: e.GetType().Name); }
            }
            return review;
        }
        catch (Exception e) { log.Write("ReviewFailed", code: e.GetType().Name); return new("error", "", 0, []); }
        finally { _workers.Release(); }
    }

    internal static async Task<T> WithEngineAsync<T>(string path, Func<StreamWriter, Func<Task<string>>, Task<T>> run, CancellationToken ct)
    {
        using var process = Process.Start(new ProcessStartInfo(path) { CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true }) ?? throw new IOException();
        try
        {
            var input = process.StandardInput;
            async Task<string> Next() => await process.StandardOutput.ReadLineAsync(ct) ?? throw new EndOfStreamException();
            await input.WriteLineAsync("uci");
            while (await Next() != "uciok") { }
            await input.WriteLineAsync("isready");
            while (await Next() != "readyok") { }
            var result = await run(input, Next);
            await input.WriteLineAsync("quit");
            await process.WaitForExitAsync(ct);
            return result;
        }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    }

    public static Task<Evaluation[]> EvaluateAsync(string path, PlayedMove[] moves, CancellationToken ct) =>
        WithEngineAsync(path, async (input, Next) =>
        {
            List<Evaluation> scores = [];
            int previous = 0;
            string best = "", position = "position startpos";
            for (int ply = 0; ply <= moves.Length; ply++)
            {
                await input.WriteLineAsync(position);
                await input.WriteLineAsync("go nodes 24000");
                int cp = 0;
                string line;
                while (!(line = await Next()).StartsWith("bestmove ", StringComparison.Ordinal))
                {
                    string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    int i = Array.IndexOf(words, "score");
                    if (i < 0 || i+2 >= words.Length || !int.TryParse(words[i+2], out int score)) continue;
                    cp = words[i+1] == "mate" ? (score > 0 ? 10000 : -10000) : score;
                }
                int whiteScore = ply % 2 == 0 ? cp : -cp;
                if (ply > 0)
                {
                    int loss = (previous - whiteScore) * (ply % 2 == 1 ? 1 : -1);
                    scores.Add(new(ply, whiteScore, best, moves[ply-1].Uci == best ? 0 : Math.Max(0, loss)));
                }
                best = line.Split(' ')[1];
                previous = whiteScore;
                if (ply < moves.Length) position += (ply == 0 ? " moves " : " ") + moves[ply].Uci;
            }
            return scores.ToArray();
        }, ct);
}

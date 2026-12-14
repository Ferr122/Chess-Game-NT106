using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ChessSever.Database;
using Shared;

namespace ChessSever.Services;

public sealed class ChessAI(string? key = null, string model = "gpt-4.1-mini", HttpClient? client = null,
    string? moderationKey = null)
{
    private static readonly HttpClient Http = new();
    public bool CoachEnabled => !string.IsNullOrWhiteSpace(key);
    private string? ModerationKey => string.IsNullOrWhiteSpace(moderationKey) ? key : moderationKey;
    public bool ModerationEnabled => !string.IsNullOrWhiteSpace(ModerationKey);

    private async Task<JsonElement> Post(string endpoint, object content, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/" + endpoint);
        string? apiKey = endpoint == "moderations" ? ModerationKey : key;
        if (string.IsNullOrWhiteSpace(apiKey)) throw new InvalidOperationException("OpenAI feature disabled.");
        request.Headers.Authorization = new("Bearer", apiKey);
        request.Content = JsonContent.Create(content);
        using var response = await (client ?? Http).SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    public async Task<bool> FlaggedAsync(string text, CancellationToken ct)
    {
        using var shortWait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        shortWait.CancelAfter(1800);
        var data = await Post("moderations", new { model = "omni-moderation-latest", input = text }, shortWait.Token);
        var categories = data.GetProperty("results")[0].GetProperty("categories");
        return categories.EnumerateObject().Any(p => p.Value.ValueKind == JsonValueKind.True &&
            p.Name is "harassment" or "harassment/threatening" or "hate" or "hate/threatening" or "sexual" or "violence/graphic");
    }

    public async Task<string> ExplainAsync(PlayedMove[] moves, Evaluation[] scores, CancellationToken ct)
    {
        var facts = scores.OrderByDescending(x => x.Loss).Take(8).Select(x => new
        { x.Ply, played = moves[x.Ply - 1].San, bestUci = x.Best, lostCentipawns = x.Loss });
        var data = await Post("responses", new
        {
            model, store = false, max_output_tokens = 950,
            instructions = "Huấn luyện viên cờ vua. Giải thích bằng tiếng Việt, tối đa 700 ký tự. Dựa vào biên bản và Stockfish. Nêu bước ngoặt, nước thay thế và bài tập cho cả hai bên. Ply 1 là Trắng. Không tự đặt thêm nước hoặc điểm.",
            input = JsonSerializer.Serialize(new { game = moves.Take(500).Select(m => m.San), facts }),
            text = new { format = new { type = "json_schema", name = "review", strict = true,
                schema = new { type = "object", properties = new { coach = new { type = "string" } },
                    required = new[] { "coach" }, additionalProperties = false } } }
        }, ct);
        if (data.GetProperty("status").GetString() == "completed")
            foreach (var item in data.GetProperty("output").EnumerateArray())
                if (item.TryGetProperty("content", out var parts))
                    foreach (var part in parts.EnumerateArray())
                        if (part.GetProperty("type").GetString() == "output_text")
                        {
                            using var json = JsonDocument.Parse(part.GetProperty("text").GetString()!);
                            if (json.RootElement.GetProperty("coach").GetString() is { Length: > 0 and <= 1000 } text)
                                return ReviewPage.PlainDashes(text);
                        }
        throw new InvalidDataException();
    }
}

public enum ModerationAction { Warn, Mute, Unmute }
public sealed record ChatRestriction(string Username, int Count, DateTimeOffset? Until);

public sealed class ChatFilter(ChessAI ai, ChessDatabase? db, ServerLog log)
{
    private readonly ConcurrentDictionary<string, string> _names = new();
    private readonly SemaphoreSlim[] _locks = Enumerable.Range(0, 32).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
    private SemaphoreSlim Gate(string user) => _locks[(uint)user.GetHashCode() % _locks.Length];
    private readonly ConcurrentDictionary<string, (int Count, DateTimeOffset Since, DateTimeOffset? Until)> _strikes = new();
    private static readonly Regex Banned = new(@"\b(?:fuck(?:ing)?|shit|bitch|asshole|d[\W_]*m[\W_]*m|d[\W_]*c[\W_]*m|du[\W_]+ma|dit[\W_]+me|con[\W_]+cho|vai[\W_]+lon|ngu[\W_]+nhu[\W_]+cho)\b",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal async Task<Dictionary<string, ChatRestriction>> RestrictionsAsync(CancellationToken ct)
    {
        if (db != null) return await db.RestrictionsAsync(ct);
        var now = DateTimeOffset.UtcNow;
        return _strikes.Where(p => p.Value.Since > now.AddHours(-1) || p.Value.Until > now)
            .ToDictionary(p => p.Key, p => new ChatRestriction(_names.GetValueOrDefault(p.Key, p.Key), p.Value.Count, p.Value.Until));
    }

    internal async Task ModerateAsync(UserInfo user, ModerationAction action, CancellationToken ct)
    {
        var gate = Gate(user.Id);
        await gate.WaitAsync(ct);
        try
        {
            var now = DateTimeOffset.UtcNow;
            DateTimeOffset? until = action == ModerationAction.Mute ? now.AddMinutes(15) : null;
            if (db != null) await db.ModerateAsync(user.Id, action, until, ct);
            else if (action != ModerationAction.Warn)
            {
                var old = _strikes.GetValueOrDefault(user.Id);
                _names[user.Id] = user.Username;
                _strikes[user.Id] = (old.Since < now.AddHours(-1) ? 0 : old.Count, old.Since, until);
            }
        }
        finally { gate.Release(); }
    }

    public async Task CheckAsync(string user, string text, CancellationToken ct, string? username = null)
    {
        var gate = Gate(user);
        await gate.WaitAsync(ct);
        try { await CheckLockedAsync(user, text, ct, username); }
        finally { gate.Release(); }
    }

    private async Task CheckLockedAsync(string user, string text, CancellationToken ct, string? username)
    {
        var now = DateTimeOffset.UtcNow;
        var record = _strikes.GetValueOrDefault(user);
        if (now - record.Since > TimeSpan.FromHours(1) && !(record.Until > now)) record = (0, now, null);
        if (db != null) (record.Count, record.Until) = await db.RestrictionsAsync(user, ct);
        if (record.Until > now) throw new ServiceException("CHAT_MUTED", $"Bạn có thể nhắn tin lại sau {Math.Ceiling((record.Until.Value-now).TotalMinutes)} phút.");
        string normalized = Regex.Replace(text.ToLowerInvariant().Normalize(NormalizationForm.FormKD), @"[\p{Mn}\p{Cf}]", "")
            .Replace('đ','d').Replace('0','o').Replace('1','i').Replace('@','a');
        bool blocked = Banned.IsMatch(normalized);
        if (!blocked && ai.ModerationEnabled)
        {
            try { blocked = await ai.FlaggedAsync(text, ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.Write("ModerationLocalOnly", code: ex.GetType().Name); }
        }
        if (!blocked) return;
        record.Count++;
        int minutes = record.Count switch { < 3 => 0, 3 => 5, _ => 15 };
        record.Until = minutes > 0 ? now.AddMinutes(minutes) : null;
        if (db is null)
        {
            _strikes[user] = record;
            if (username != null) _names[user] = username;
        }
        else await db.ViolationAsync(user, record.Until, ct);
        log.Write("Violation", code: username ?? "-");
        throw new ServiceException(minutes > 0 ? "CHAT_MUTED" : "CHAT_BLOCKED", minutes > 0
            ? $"Bạn bị tạm khóa nhắn tin trong {minutes} phút do vi phạm nhiều lần." : $"Tin nhắn bị chặn. Cảnh báo {record.Count}/3.");
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using ChessSever;
using ChessSever.Accounts;
using ChessSever.Database;
using ChessSever.Game;
using ChessSever.Networking;
using ChessSever.Routing;
using ChessSever.Services;
using Microsoft.Data.SqlClient;
using Shared;
using SkiaSharp;

namespace Chess.Tests;

internal static class FeatureTests
{
    public static async Task SocialAsync()
    {
        await using var fixture = new ServerFixture();
        await using var a = await TestPeer.ConnectAsync(await fixture.Port);
        await using var b = await TestPeer.ConnectAsync(await fixture.Port);
        await a.RegisterAndLoginAsync("testwhite", fixture.Mail);
        await b.RegisterAndLoginAsync("testblack", fixture.Mail);
        await CheckSocialAsync(a, b);
        var state = await PairAsync(a, b);
        Check.That(Avatars.IsPhoto(state.White.Avatar), "Photo absent from match");
        Check.That((await a.SendAsync("People", new PeopleRequest("friends"))).Read<PeoplePage>().Players.Single().Status == "playing", "Playing presence");
        Check.Ok(await a.SendAsync("Chat", new ChatRequest(state.MatchId, "xin chào")));
        Check.That((await b.EventAsync("ChatReceived")).Read<ChatMessage>().Sender.Avatar == state.White.Avatar, "Photo absent from match chat");
        Check.Ok(await b.SendAsync("Resign", new MatchRequest(state.MatchId)));
        Check.Ok(await a.SendAsync("Logout", new { }));
        var profile = (await b.SendAsync("Profile", "testwhite")).Read<PlayerProfile>();
        Check.That(profile is { Wins: 1, Player.Status: "offline", Games.Length: 1 }, "Offline profile statistics");
        await using var returning = await TestPeer.ConnectAsync(await fixture.Port);
        var login = await returning.SendAsync("Login", new LoginRequest("testwhite", "Password123"));
        Check.That(login.Read<UserInfo>().Avatar == state.White.Avatar, "Lost photo on login");
        Check.Ok(await returning.SendAsync("Friend", new FriendAction("testblack", "remove")));
        Check.That((await b.SendAsync("People", new PeopleRequest("friends"))).Read<PeoplePage>().Players.Length == 0, "Stale friend");
    }

    private static async Task CheckSocialAsync(TestPeer a, TestPeer b)
    {
        var page = (await a.SendAsync("People", new PeopleRequest("search", "BLA"))).Read<PeoplePage>();
        Check.That(page.Players.Single() is { Username: "testblack", Relation: "none", Status: "online" }, "Search mismatch");
        Check.Error(await a.SendAsync("Friend", new FriendAction("testwhite", "send")), "NO_PLAYER");
        Check.Ok(await a.SendAsync("Friend", new FriendAction("testblack", "send")));
        await b.EventAsync("FriendChanged");
        Check.Error(await a.SendAsync("Friend", new FriendAction("testblack", "accept")), "BAD_RELATION");
        Check.Error(await b.SendAsync("Friend", new FriendAction("testwhite", "send")), "BAD_RELATION");
        var requests = (await b.SendAsync("People", new PeopleRequest("requests"))).Read<PeoplePage>();
        Check.That(requests.Incoming == 1 && requests.Players.Single().Relation == "received", "Incoming invitation");
        Check.Ok(await b.SendAsync("Friend", new FriendAction("testwhite", "accept")));
        Check.That((await b.SendAsync("Profile", "testwhite")).Read<PlayerProfile>().Player.Relation == "friend", "Friend profile");
        Check.That((await a.SendAsync("Profile", "testwhite")).Read<PlayerProfile>().Player.Relation == "self", "Self profile");
        Check.Error(await a.SendAsync("Avatar", new AvatarUpload(new byte[100])), "BAD_IMAGE");
        Check.Ok(await a.SendAsync("Avatar", "♛"));
        using var picture = new SKBitmap(128, 128);
        picture.Erase(SKColors.Green);
        using var data = picture.Encode(SKEncodedImageFormat.Jpeg, 80);
        var saved = await a.SendAsync("Avatar", new AvatarUpload(data.ToArray()));
        Check.Ok(saved);
        string key = saved.Read<LobbyInfo>().Me.Avatar;
        Check.That(Avatars.IsPhoto(key), "Missing avatar key");
        Check.Ok(await a.SendAsync("LobbyChat", new ChatRequest("", "Hello")));
        Check.That((await b.EventAsync("LobbyMessage")).Read<ChatMessage>().Sender.Avatar == key, "Lobby photo");
        var photo = (await b.SendAsync("AvatarPhoto", key)).Read<AvatarUpload>();
        using var decoded = SKBitmap.Decode(photo.Photo);
        Check.That(decoded.Width == 128 && decoded.GetPixel(0, 0).Green > 100, "Avatar download");
    }

    public static async Task MultiplayerAsync()
    {
        await using var fixture = new ServerFixture();
        await using var a = await TestPeer.ConnectAsync(await fixture.Port);
        await using var b = await TestPeer.ConnectAsync(await fixture.Port);
        await using var c = await TestPeer.ConnectAsync(await fixture.Port);
        await a.RegisterAndLoginAsync("alice", fixture.Mail);
        await b.RegisterAndLoginAsync("bobby", fixture.Mail);
        await c.RegisterAndLoginAsync("carol", fixture.Mail);
        Check.Ok(await a.SendAsync("LobbyChat", new ChatRequest("", "Chào bạn!")));
        await b.EventAsync("LobbyMessage");
        for (int i = 0; i < 3; i++) Check.Error(await a.SendAsync("LobbyChat", new ChatRequest("", "đ.c.m")),
            i == 2 ? "CHAT_MUTED" : "CHAT_BLOCKED");
        Check.Error(await a.SendAsync("LobbyChat", new ChatRequest("", "test")), "CHAT_MUTED");
        Check.That(b.Events.Count(p => p.Type == "LobbyMessage") == 1, "Blocked chat broadcast");
        var state = await PairAsync(a, b);
        var practiceOnly = new PracticeAction(state.MatchId, state.Version);
        Check.Error(await a.SendAsync("Hint", practiceOnly), "PRACTICE_ONLY");
        Check.Error(await a.SendAsync("Undo", practiceOnly), "PRACTICE_ONLY");
        var request = new MatchRequest(state.MatchId);
        var replay = new ReplayRequest(state.MatchId);
        Check.Error(await a.SendAsync("Replay", replay), "NO_REPLAY");
        Check.Ok(await a.SendAsync("OfferDraw", request));
        Check.Error(await a.SendAsync("AcceptDraw", request), "INVALID_OFFER");
        Check.Ok(await b.SendAsync("DeclineDraw", request));
        state = (await a.SendAsync("GetState", request)).Read<MatchState>();
        foreach (string move in new[] { "g1f3", "g8f6", "f3g1", "f6g8", "g1f3", "g8f6", "f3g1", "f6g8" })
        {
            var result = await (state.Ply%2 == 0 ? a : b).SendAsync("Move", new MoveRequest(state.MatchId, state.Version, move[..2],move[2..]));
            Check.Ok(result);
            state = result.Read<MatchState>();
        }
        Check.That(state.EndReason == "Repetition", "Third occurrence did not end game");
        var page = (await a.SendAsync("Replay", replay)).Read<ReplayPage>();
        Check.That(page.Moves.Length == 8 && page.Moves[0].San == "Nf3" && page.Moves[^1].Board == page.StartBoard, "Incorrect replay");
        Check.Error(await c.SendAsync("Replay", replay), "NO_REPLAY");
        Check.Ok(await a.SendAsync("Rematch", request));
        await b.EventAsync("RematchOffered");
        Check.Ok(await b.SendAsync("Rematch", request));
        var second = (await a.EventAsync("MatchFound", p => p.Read<MatchState>().MatchId != state.MatchId)).Read<MatchState>();
        Check.That(second.White.UserId == state.Black.UserId, "Rematch colors");
        var match = new MatchRequest(second.MatchId);
        Check.Ok(await a.SendAsync("Ready", match));
        Check.Ok(await b.SendAsync("Ready", match));
        Check.Ok(await b.SendAsync("OfferDraw", match));
        Check.That((await a.SendAsync("AcceptDraw", match)).Read<MatchState>().EndReason == "Agreement", "Draw acceptance");
    }

    private static async Task<MatchState> PairAsync(TestPeer a, TestPeer b)
    {
        Check.Ok(await a.SendAsync("FindMatch", new { }));
        Check.Ok(await b.SendAsync("FindMatch", new { }));
        var match = new MatchRequest((await a.EventAsync("MatchFound")).Read<MatchState>().MatchId);
        Check.Ok(await a.SendAsync("Ready", match));
        return (await b.SendAsync("Ready", match)).Read<MatchState>();
    }

    private sealed class FakeHttp : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var expectedKey = request.RequestUri!.AbsolutePath == "/v1/moderations" ? "moderation-test" : "simulated";
            Check.That(request.Headers.Authorization?.Parameter == expectedKey, "Wrong API key for endpoint");
            var body = request.RequestUri!.AbsolutePath switch
            {
                "/v1/moderations" => JsonContent.Create(new { results = new[] { new { categories = new { harassment = true } } } }),
                "/v1/responses" => JsonContent.Create(new { status = "completed", output = new[] { new { content = new[] {
                    new { type = "output_text", text = "{\"coach\":\"Kiểm soát trung tâm\"}" } } } } }),
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = body });
        }
    }

    public static async Task ProviderAsync()
    {
        using var client = new HttpClient(new FakeHttp());
        var ai = new ChessAI("simulated", client: client, moderationKey: "moderation-test");
        var moderationOnly = new ChessAI(client: client, moderationKey: "moderation-test");
        Check.That(!moderationOnly.CoachEnabled && moderationOnly.ModerationEnabled, "Moderation must work without coaching");
        await Check.ServiceErrorAsync(() => new ChatFilter(moderationOnly, null, new ServerLog())
            .CheckAsync("b", "example", default), "CHAT_BLOCKED");
        var filter = new ChatFilter(ai, null, new ServerLog());
        await Check.ServiceErrorAsync(() => filter.CheckAsync("a", "example", default), "CHAT_BLOCKED");
        string comment = await ai.ExplainAsync([new(1,"e2e4","e4","")], [new(1,15,"e2e4",0)], default);
        Check.That(comment == "Kiểm soát trung tâm", "Invalid review content");
    }

    public static async Task DatabaseAsync()
    {
        var sql = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("CHESS_TEST_SQL")) { InitialCatalog = "master", Pooling = false };
        string name = "NT106Test_" + Guid.NewGuid().ToString("N");
        using var admin = new SqlConnection(sql.ConnectionString);
        await admin.OpenAsync();
        var script = await File.ReadAllTextAsync("DataBase/MainDataBase.sql");
        script = script.Replace("OnlineChessDB", name);
        using var cmd = admin.CreateCommand();
        try
        {
            async Task ApplySchemaAsync()
            {
                foreach (var batch in Regex.Split(script, @"(?m)^GO\s*$"))
                {
                    if (string.IsNullOrWhiteSpace(batch)) continue;
                    cmd.CommandText = batch;
                    await cmd.ExecuteNonQueryAsync();
                }
            }
            await ApplySchemaAsync();
            sql.InitialCatalog = name;
            var db = new ChessDatabase(sql.ConnectionString);
            var log = new ServerLog(_ => { });
            var options = new ServerOptions { Port = 0 };
            var clock = new ManualTime();
            var games = new GameCoordinator(new StandardChessRules(), options.ReadyTimeout, log, db, clock: clock,
                engine: Environment.GetEnvironmentVariable("CHESS_STOCKFISH_PATH"));
            var mail = new CaptureMailSender();
            var reset = new EmailCodeService(db, mail, log);
            var router = new PacketRouter(db, new AccountService(db, reset), reset, games, log, engine: Environment.GetEnvironmentVariable("CHESS_STOCKFISH_PATH"));
            var server = new TcpGameServer(options, router, reset, games, log);
            using var stop = new CancellationTokenSource();
            var run = server.RunAsync(stop.Token);
            try
            {
                await using var a = await TestPeer.ConnectAsync(await server.Started);
                await using var b = await TestPeer.ConnectAsync(await server.Started);
                var white = await a.RegisterAndLoginAsync("testwhite", mail);
                await b.RegisterAndLoginAsync("testblack", mail);
                await CheckSocialAsync(a, b);
                var state = await PairAsync(a,b);
                var monitor = new ServerMonitor(server, games, router, log);
                Check.That(await monitor.ModerateAsync(white.Id, ModerationAction.Mute, default), "SQL mute failed");
                Check.Error(await a.SendAsync("Chat", new ChatRequest(state.MatchId,"Xin chào")), "CHAT_MUTED");
                Check.That(await monitor.ModerateAsync(white.Id, ModerationAction.Unmute, default), "SQL unmute failed");
                cmd.CommandText = "SELECT COUNT(*) FROM dbo.ModerationActions";
                Check.That(await cmd.ExecuteScalarAsync() is 2, "Moderation history missing");
                Check.Ok(await a.SendAsync("Chat", new ChatRequest(state.MatchId,"Chào bạn")));
                Check.Ok(await a.SendAsync("Move", new MoveRequest(state.MatchId, state.Version,"e2","e4")));
                Check.Ok(await b.SendAsync("Resign", new MatchRequest(state.MatchId)));
                var lobby = (await a.SendAsync("Lobby", new { })).Read<LobbyInfo>();
                Check.That(lobby.Games.Length == 1 && lobby.Me.Wins == 1 && lobby.Me.Elo == 1216, "SQL ratings or history missing");
                var req = new ReplayRequest(state.MatchId);
                ReviewPage result;
                do
                {
                    await Task.Delay(200);
                    var response = await a.SendAsync("Review",req);
                    Check.Ok(response);
                    result = response.Read<ReviewPage>();
                } while (result.Status == "pending");
                Check.That(result.Scores.Length == 1 && result.Scores[0].Best.Length == 4, "Engine evaluation missing");
                cmd.CommandText = "SELECT COUNT(*) FROM dbo.MatchAnalysis a JOIN dbo.MatchMoves m ON a.MatchId=m.MatchId JOIN dbo.MatchChats c ON c.MatchId=m.MatchId WHERE m.Notation='e4'";
                Check.That(await cmd.ExecuteScalarAsync() is 1, "Analysis, moves or chat missing");
                await ApplySchemaAsync();
                foreach (string mode in new[] { "casual", "private" })
                {
                    if (mode == "casual")
                    {
                        Check.Ok(await a.SendAsync("FindMatch", new FindMatchRequest(mode)));
                        Check.Ok(await b.SendAsync("FindMatch", new FindMatchRequest(mode)));
                    }
                    else
                    {
                        var code = (await a.SendAsync("CreateRoom", new CreateRoomRequest("black"))).Read<RoomCode>();
                        Check.Ok(await b.SendAsync("JoinRoom", code));
                    }
                    var found = (await a.EventAsync("MatchFound", p => p.Read<MatchState>().Mode == mode)).Read<MatchState>();
                    var match = new MatchRequest(found.MatchId);
                    Check.Ok(await a.SendAsync("Ready", match));
                    Check.Ok(await b.SendAsync("Ready", match));
                    if (mode == "casual")
                        Check.That((await a.SendAsync("LiveGames", new { })).Read<LiveGame[]>().Single() is { WhiteElo: 1216, BlackElo: 1184 },
                            "Displayed ratings differ from SQL");
                    Check.Ok(await a.SendAsync("Resign", match));
                }
                foreach (var (peer, delta) in new[] { (a, 16), (b, -16) })
                {
                    var info = (await peer.SendAsync("Lobby", new { })).Read<LobbyInfo>();
                    Check.That(info.Me.Elo == 1200 + delta && info.Games.Length == 3 &&
                        info.Games.Single(g => g.Mode == "ranked").EloDelta == delta &&
                        info.Games.Single(g => g.Mode == "private").EloDelta == 0 &&
                        info.Games.Single(g => g.Mode == "casual").EloDelta == 0, "Mode-specific history or Elo incorrect");
                }
                var friend = (await b.SendAsync("Profile", "testwhite")).Read<PlayerProfile>();
                Check.That(friend is { Wins: 1, Losses: 2, Player.Elo: 1216, Games.Length: 2 } && friend.Games.All(g => g.Mode != "private"), "Friend profile or privacy");
                await PracticeTests.ArchiveAsync(a, b, db, games, clock, cmd);
                cmd.CommandText = "UPDATE dbo.Accounts SET Elo=1316 WHERE Username='testblack'";
                await cmd.ExecuteNonQueryAsync();
                Check.Ok(await a.SendAsync("FindMatch", new FindMatchRequest()));
                Check.Ok(await b.SendAsync("FindMatch", new FindMatchRequest()));
                clock.Advance(TimeSpan.FromSeconds(9));
                games.CheckTimeouts();
                Check.That(games.RoomCount == 0, "Paired outside initial Elo range");
                clock.Advance(TimeSpan.FromSeconds(1));
                await a.EventAsync("MatchFound", p => p.Read<MatchState>() is { Mode: "ranked" } s && s.MatchId != state.MatchId);
            }
            finally { stop.Cancel(); await run; }
        }
        finally
        {
            admin.ChangeDatabase("master");
            cmd.CommandText = $"DROP DATABASE IF EXISTS [{name}]";
            await cmd.ExecuteNonQueryAsync();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

public sealed class TickTickTokenStoreTests : IDisposable
{
    // 형식만 흉내 낸 가짜 값이다.
    private const string Token = "fake-token-for-test-1234";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameClockTests_" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "ticktick.dat");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void 암호화해_저장하고_다시_읽는다()
    {
        Assert.True(new TickTickTokenStore(FilePath).Save($"  {Token}\r\n"));

        Assert.Equal(Token, new TickTickTokenStore(FilePath).Load());
        var raw = File.ReadAllBytes(FilePath);
        Assert.DoesNotContain(Token, Encoding.UTF8.GetString(raw));
        Assert.DoesNotContain(Token, Encoding.Unicode.GetString(raw));
    }

    [Fact]
    public void 끝_네_자리만_보여준다()
    {
        var store = new TickTickTokenStore(FilePath);
        Assert.Null(store.MaskedToken);

        store.Save(Token);

        Assert.Equal("····1234", store.MaskedToken);
    }

    [Fact]
    public void 삭제하면_남지_않는다()
    {
        var store = new TickTickTokenStore(FilePath);
        store.Save(Token);

        Assert.True(store.Delete());

        Assert.Null(store.Load());
        Assert.False(File.Exists(FilePath));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two words")]
    [InlineData("줄\n바꿈")]
    [InlineData("한글토큰")]
    public void 토큰이_아닌_값은_저장하지_않는다(string input)
    {
        Assert.False(new TickTickTokenStore(FilePath).Save(input));
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void 손상된_파일은_없는_것으로_본다()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "손상");

        Assert.Null(new TickTickTokenStore(FilePath).Load());
    }
}

public class TickTickClientTests
{
    private const string Token = "fake-token-for-test-1234";

    private sealed class FakeHandler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(string Method, string Url, string? Authorization, string Body)> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancel);
            Requests.Add((request.Method.Method, request.RequestUri!.AbsoluteUri,
                request.Headers.Authorization?.ToString(), body));
            return respond();
        }
    }

    private static (TickTickClient Client, FakeHandler Handler) Create(
        HttpStatusCode status = HttpStatusCode.OK, string body = "[]", string? token = Token)
    {
        var handler = new FakeHandler(() => new HttpResponseMessage(status) { Content = new StringContent(body) });
        return (new TickTickClient(new HttpClient(handler), () => token), handler);
    }

    private static DateTime Local(int hour) => new(2026, 12, 8, hour, 0, 0, DateTimeKind.Local);

    private static string Utc(DateTime local) => local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'+0000'");

    [Fact]
    public async Task 안_끝난_할일을_전체_프로젝트에서_읽는다()
    {
        var (client, handler) = Create(body: """
            [{ "id": "t1", "projectId": "inbox9", "title": "할일", "isAllDay": false, "status": 0,
               "startDate": "2026-12-08T01:00:00+0000", "dueDate": "2026-12-08T02:00:00+0000", "timeZone": "Asia/Seoul" }]
            """);

        var tasks = await client.GetUndoneTasksAsync(
            new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.Zero));

        var task = Assert.Single(tasks);
        Assert.Equal("inbox9", task.ProjectId);
        Assert.Equal("2026-12-08T02:00:00+0000", task.DueDate);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(("POST", "https://api.ticktick.com/open/v1/task/undone"), (request.Method, request.Url));
        Assert.Equal($"Bearer {Token}", request.Authorization);
        Assert.Equal("""{"startDate":"2026-12-01T00:00:00+0000","endDate":"2026-12-13T00:00:00+0000"}""", request.Body);
    }

    [Fact]
    public async Task 프로젝트를_지정한_undone_요청_모양()
    {
        var (client, handler) = Create(body: "[]");

        await client.GetUndoneTasksAsync(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, new[] { "p1", "inbox" });

        Assert.Equal(
            """{"projectIds":["p1","inbox"],"startDate":"1970-01-01T00:00:00+0000","endDate":"1970-01-01T00:00:00+0000"}""",
            Assert.Single(handler.Requests).Body);
    }

    [Fact]
    public async Task 프로젝트_목록_조회의_요청_모양()
    {
        var (client, handler) = Create(body: """[{ "id": "p1", "name": "일", "closed": true }]""");

        var project = Assert.Single(await client.GetProjectsAsync());

        Assert.Equal(("p1", true), (project.Id, project.Closed));
        var request = Assert.Single(handler.Requests);
        // 페이지 인자를 주면 200개로 잘리므로 주지 않는다.
        Assert.Equal(("GET", "https://api.ticktick.com/open/v1/project"), (request.Method, request.Url));
    }

    [Theory]
    [InlineData("""{ "project": null, "tasks": [{ "id": "t1", "projectId": "inbox9" }] }""", 1)]
    [InlineData("""{ "columns": [] }""", 0)]
    public async Task 프로젝트_할일_조회의_요청_모양(string body, int count)
    {
        var (client, handler) = Create(body: body);

        var tasks = await client.GetProjectTasksAsync("inbox");

        Assert.Equal(count, tasks.Count);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(("GET", "https://api.ticktick.com/open/v1/project/inbox/data"), (request.Method, request.Url));
    }

    [Fact]
    public async Task 완료와_집중_기록의_요청_모양()
    {
        var (client, handler) = Create(body: "");

        await client.CompleteTaskAsync("p1", "t1");
        await client.CreateFocusAsync("t1", Local(9), Local(10));

        Assert.Equal("https://api.ticktick.com/open/v1/project/p1/task/t1/complete", handler.Requests[0].Url);
        Assert.Equal("https://api.ticktick.com/open/v1/focus", handler.Requests[1].Url);
        Assert.Equal(
            $$"""{"type":1,"taskId":"t1","startTime":"{{Utc(Local(9))}}","endTime":"{{Utc(Local(10))}}"}""",
            handler.Requests[1].Body.Replace("\\u002B", "+"));
    }

    [Fact]
    public async Task 연결_확인은_읽기만_한다()
    {
        var (client, handler) = Create();

        await client.CheckAsync();

        Assert.Equal(("GET", "https://api.ticktick.com/open/v1/project"),
            (handler.Requests[0].Method, handler.Requests[0].Url));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "토큰이 만료되었거나 잘못되었습니다")]
    [InlineData(HttpStatusCode.InternalServerError, "500")]
    public async Task 오류_메시지에는_토큰이_없다(HttpStatusCode status, string expected)
    {
        // 서버가 토큰을 되돌려 보내도 메시지에 옮기지 않는다.
        var (client, _) = Create(status, body: $"bad token {Token}");

        var error = await Assert.ThrowsAsync<TickTickException>(client.CheckAsync);

        Assert.Contains(expected, error.Message);
        Assert.DoesNotContain(Token, error.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 네트워크_실패와_시간_초과는_안내_문구로_바꾼다(bool isTimeout)
    {
        var handler = new FakeHandler(() => throw (isTimeout
            ? new TaskCanceledException(Token)
            : new HttpRequestException(Token)));
        var client = new TickTickClient(new HttpClient(handler), () => Token);

        var error = await Assert.ThrowsAsync<TickTickException>(client.CheckAsync);

        Assert.Contains("연결", error.Message);
        Assert.DoesNotContain(Token, error.ToString());
    }

    [Fact]
    public async Task 해석할_수_없는_응답은_안내한다()
    {
        var (client, _) = Create(body: "<html>");

        await Assert.ThrowsAsync<TickTickException>(
            () => client.GetUndoneTasksAsync(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public async Task 토큰이_없으면_요청하지_않는다()
    {
        var (client, handler) = Create(token: null);

        var error = await Assert.ThrowsAsync<TickTickException>(client.CheckAsync);

        Assert.Contains("토큰", error.Message);
        Assert.Empty(handler.Requests);
    }
}

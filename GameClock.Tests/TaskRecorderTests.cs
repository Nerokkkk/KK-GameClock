using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using GameClock.Core;
using GameClock.Services;

using Xunit;

using static GameClock.Tests.HubHarness;
using static GameClock.Tests.TaskCountdownTests;

namespace GameClock.Tests;

/// <summary>실제 계정에 닿지 않는 가짜 TickTick. 호출 순서를 기록하고 지정한 횟수만큼 실패한다.</summary>
internal sealed class FakeTickTick : ITickTickClient
{
    public List<string> Calls { get; } = new();
    public int CompleteFailures { get; set; }
    public int FocusFailures { get; set; }

    private static TickTickException Unreachable() => new("연결 실패", isUnsent: true);

    public IReadOnlyList<TickTickTaskDto> Undone { get; init; } = Array.Empty<TickTickTaskDto>();
    public int UndoneCalls { get; private set; }

    public IReadOnlyList<string>? UndoneProjectIds { get; private set; }
    public bool IsUndoneFailing { get; init; }

    public Task<IReadOnlyList<TickTickTaskDto>> GetUndoneTasksAsync(
        DateTimeOffset from, DateTimeOffset to, IReadOnlyList<string>? projectIds = null)
    {
        UndoneCalls++;
        UndoneProjectIds = projectIds;
        return IsUndoneFailing
            ? Task.FromException<IReadOnlyList<TickTickTaskDto>>(Unreachable())
            : Task.FromResult(Undone);
    }

    public IReadOnlyList<TickTickProjectDto> Projects { get; init; } = Array.Empty<TickTickProjectDto>();
    public Dictionary<string, TickTickTaskDto[]> ProjectTasks { get; } = new();
    public HashSet<string> FailingProjects { get; } = new();
    public bool IsProjectListFailing { get; init; }
    public List<string> ProjectReads { get; } = new();
    public int MaxReadsInFlight { get; private set; }

    /// <summary>지정하면 이것이 끝날 때까지 프로젝트 조회가 답하지 않는다.</summary>
    public Task? ReadGate { get; init; }

    private int _readsInFlight;

    public Task<IReadOnlyList<TickTickProjectDto>> GetProjectsAsync()
        => IsProjectListFailing
            ? Task.FromException<IReadOnlyList<TickTickProjectDto>>(Unreachable())
            : Task.FromResult(Projects);

    public async Task<IReadOnlyList<TickTickTaskDto>> GetProjectTasksAsync(string projectId)
    {
        ProjectReads.Add(projectId);
        MaxReadsInFlight = Math.Max(MaxReadsInFlight, ++_readsInFlight);
        if (ReadGate is not null) await ReadGate;
        _readsInFlight--;
        if (FailingProjects.Contains(projectId)) throw Unreachable();
        return ProjectTasks.TryGetValue(projectId, out var tasks) ? tasks : Array.Empty<TickTickTaskDto>();
    }

    public Task CheckAsync() => Task.CompletedTask;

    public Task CompleteTaskAsync(string projectId, string taskId)
    {
        Calls.Add($"complete {projectId}/{taskId}");
        return CompleteFailures-- > 0 ? Task.FromException(Unreachable()) : Task.CompletedTask;
    }

    public Task CreateFocusAsync(string taskId, DateTime start, DateTime end)
    {
        Calls.Add($"focus {taskId} {start:HH:mm:ss}-{end:HH:mm:ss}");
        return FocusFailures-- > 0 ? Task.FromException(Unreachable()) : Task.CompletedTask;
    }
}

/// <summary>정해 둔 답을 차례로 누르는 가짜 알림창. 보여준 문구를 기록한다.</summary>
internal sealed class FakeStopDialogs : ITaskStopDialogs
{
    public TaskStopChoice Action { get; init; } = TaskStopChoice.Complete;
    public FocusConfirm Confirm { get; init; } = FocusConfirm.Record;

    /// <summary>수정 입력창에서 확인한 분. null이면 취소.</summary>
    public int? Minutes { get; init; }

    public List<string> Shown { get; } = new();

    /// <summary>첫·두 번째 알림창을 열어 둔 동안 흐르는 일.</summary>
    public Action? WhileFirstOpen { get; init; }
    public Action? WhileSecondOpen { get; init; }

    public void AskAction(Func<string> message, Action<TaskStopChoice> answer)
    {
        Shown.Add(message());
        if (WhileFirstOpen is not null)
        {
            WhileFirstOpen();
            Shown.Add(message());
        }

        answer(Action);
    }

    public void AskFocus(string message, Action<FocusConfirm> answer)
    {
        Shown.Add(message);
        WhileSecondOpen?.Invoke();
        answer(Confirm);
    }

    public void AskMinutes(string message, int minutes, Action<int?> answer)
    {
        Shown.Add($"입력 {minutes}");
        answer(Minutes);
    }
}

public class TaskStopTests
{
    private readonly FakeTickTick _client = new();

    private static HubHarness Running(DateTime start, DateTime end, DateTime? stopAt = null)
    {
        var h = new HubHarness(start);
        h.Hub.StartTask(TaskUntil(end));
        if (stopAt is { } at) h.RunUntil(at);
        return h;
    }

    private async Task<RecordReport?> Stop(HubHarness h, FakeStopDialogs dialogs)
    {
        Task<RecordReport?>? running = null;
        var number = h.Hub.Session!.Number;
        TaskStopFlow.Ask(dialogs, h.Hub.Session!, () => h.Now,
            decision => running = new TaskRecorder(_client).StopAsync(h.Hub, number, decision));
        return running is null ? null : await running;
    }

    [Fact]
    public async Task 두_알림창에_총_집중시간을_보여준다()
    {
        var h = Running(At(14, 0), At(15, 0), At(15, 2, 5));
        var dialogs = new FakeStopDialogs { Confirm = FocusConfirm.Cancel };

        await Stop(h, dialogs);

        Assert.Equal(2, dialogs.Shown.Count);
        Assert.All(dialogs.Shown, message => Assert.Contains("총 집중시간 1:02:05", message));
    }

    [Fact]
    public async Task 완료_처리_기록은_완료와_기록을_부른다()
    {
        var h = Running(At(14, 0), At(15, 0), At(14, 30));

        var report = await Stop(h, new FakeStopDialogs());

        Assert.Equal(new[] { "focus t1 14:00:00-14:30:00", "complete p1/t1" }, _client.Calls);
        Assert.False(report!.HasFailure);
        Assert.Null(h.Hub.Session);
    }

    [Fact]
    public async Task 기록만은_기록만_부른다()
    {
        var h = Running(At(14, 0), At(15, 0), At(14, 30));

        await Stop(h, new FakeStopDialogs { Action = TaskStopChoice.RecordOnly });

        Assert.Equal(new[] { "focus t1 14:00:00-14:30:00" }, _client.Calls);
    }

    [Theory]
    [InlineData(TaskStopChoice.Cancel, FocusConfirm.Record, null)]    // 첫 알림창 취소
    [InlineData(TaskStopChoice.Complete, FocusConfirm.Cancel, null)]  // 두 번째 취소
    [InlineData(TaskStopChoice.RecordOnly, FocusConfirm.Cancel, null)]
    [InlineData(TaskStopChoice.Complete, FocusConfirm.Edit, null)]    // 수정 입력 취소
    public async Task 어디서_취소해도_쓰지_않고_계속_센다(TaskStopChoice action, FocusConfirm confirm, int? minutes)
    {
        var h = Running(At(14, 0), At(15, 0), At(14, 30));

        await Stop(h, new FakeStopDialogs { Action = action, Confirm = confirm, Minutes = minutes });

        Assert.Empty(_client.Calls);
        Assert.NotNull(h.Hub.Session);
        Assert.Equal(At(15, 0), h.Hub.Countdown.State.Target);
    }

    [Fact]
    public async Task 수정하면_끝은_정지_시각이고_시작은_수정한_분만큼_앞이다()
    {
        var h = Running(At(14, 0), At(15, 0), At(14, 30, 40));
        var dialogs = new FakeStopDialogs { Confirm = FocusConfirm.Edit, Minutes = 45 };

        await Stop(h, dialogs);

        Assert.Equal("입력 30", dialogs.Shown[^1]);
        Assert.Equal(new[] { "focus t1 13:45:40-14:30:40", "complete p1/t1" }, _client.Calls);
        Assert.Null(h.Hub.Session);
    }

    [Fact]
    public async Task 수정은_기록만에도_적용된다()
    {
        var h = Running(At(14, 0), At(15, 0), At(14, 30));

        await Stop(h, new FakeStopDialogs
        {
            Action = TaskStopChoice.RecordOnly, Confirm = FocusConfirm.Edit, Minutes = 10,
        });

        Assert.Equal(new[] { "focus t1 14:20:00-14:30:00" }, _client.Calls);
    }

    [Fact]
    public async Task 첫_알림창의_시간은_갱신되고_고른_순간이_정지_시각이다()
    {
        var h = Running(At(14, 0), At(15, 0), At(14, 30));
        var dialogs = new FakeStopDialogs
        {
            Action = TaskStopChoice.RecordOnly,
            WhileFirstOpen = () => h.RunUntil(At(14, 31)),
            WhileSecondOpen = () => h.RunUntil(At(14, 40)),
        };

        await Stop(h, dialogs);

        Assert.Contains("0:30:00", dialogs.Shown[0]);
        Assert.Contains("0:31:00", dialogs.Shown[1]);
        Assert.Contains("0:31:00", dialogs.Shown[2]);
        Assert.Equal(new[] { "focus t1 14:00:00-14:31:00" }, _client.Calls);
    }

    [Fact]
    public async Task 초과_시간도_기록에_포함한다()
    {
        var h = Running(At(14, 59), At(15, 0), At(15, 5));

        await Stop(h, new FakeStopDialogs { Action = TaskStopChoice.RecordOnly });

        Assert.Equal(new[] { "focus t1 14:59:00-15:05:00" }, _client.Calls);
    }

    [Fact]
    public async Task 일분_미만이면_기록은_건너뛰고_완료만_한다()
    {
        var h = Running(At(14, 0), At(15, 0), At(14, 0, 30));
        var dialogs = new FakeStopDialogs();

        var report = await Stop(h, dialogs);

        Assert.Equal(new[] { "complete p1/t1" }, _client.Calls);
        Assert.Contains("1분 미만", report!.Message);
        Assert.False(report.HasFailure);
    }

    [Fact]
    public async Task 열두_시간을_넘으면_잘라_기록하고_알린다()
    {
        var h = Running(At(1, 0), At(2, 0));
        h.JumpTo(At(1, 30));
        h.JumpTo(At(14, 0));
        var dialogs = new FakeStopDialogs { Action = TaskStopChoice.RecordOnly };

        var report = await Stop(h, dialogs);

        Assert.Equal(new[] { "focus t1 01:00:00-13:00:00" }, _client.Calls);
        Assert.Contains("12시간", report!.Message);
    }

    [Fact]
    public async Task 한_번_실패하면_다시_시도해_성공한다()
    {
        var h = Running(At(14, 0), At(15, 0), At(14, 30));
        _client.FocusFailures = 1;
        _client.CompleteFailures = 1;

        var report = await Stop(h, new FakeStopDialogs());

        Assert.Equal(4, _client.Calls.Count);
        Assert.False(report!.HasFailure);
    }

    [Fact]
    public async Task 두_번_실패하면_알리고_로그를_남기며_정지는_된다()
    {
        var h = Running(At(14, 0), At(15, 0), At(14, 30));
        _client.FocusFailures = 2;

        var report = await Stop(h, new FakeStopDialogs());

        Assert.Equal(3, _client.Calls.Count); // 기록 2번 + 완료 1번
        Assert.True(report!.HasFailure);
        Assert.Contains("기록 실패", report.Message);
        Assert.Null(h.Hub.Session);
        Assert.Null(h.Hub.Countdown.Identity);
        Assert.Contains("연결 실패", File.ReadAllText(TestSetup.LogPath));
    }

    [Fact]
    public async Task 완료_처리가_실패하면_알린다()
    {
        var h = Running(At(14, 0), At(15, 0), At(14, 30));
        _client.CompleteFailures = 2;

        var report = await Stop(h, new FakeStopDialogs());

        Assert.True(report!.HasFailure);
        Assert.Contains("완료 처리 실패", report.Message);
    }
}

/// <summary>집중 기록 POST는 멱등하지 않다. 실제 클라이언트로 서버에 보낸 횟수를 센다.</summary>
public class TickTickRetryTests
{
    private sealed class CountingHandler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Sent { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Sent++;
            return Task.FromResult(respond());
        }
    }

    // 완료 처리까지 하면 요청이 두 종류이므로 기대 횟수는 종류마다 같다.
    private static async Task<int> Send(Func<HttpResponseMessage> respond, bool isComplete)
    {
        var handler = new CountingHandler(respond);
        var client = new TickTickClient(new HttpClient(handler), () => "fake-token-for-test-1234");
        var start = At(14, 0);
        var session = new TaskSession(1, TaskUntil(At(15, 0)), start, At(15, 0));
        var decision = new TaskStopDecision(isComplete, At(14, 30), isComplete ? null : 30);

        var report = await new TaskRecorder(client).RecordAsync(session, decision);

        Assert.True(report.HasFailure);
        return handler.Sent;
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task 시간_초과는_다시_보내지_않는다(bool isComplete, int sent)
        => Assert.Equal(sent, await Send(() => throw new TaskCanceledException(), isComplete));

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)] // 서버에 닿았으므로 이미 저장했을 수 있다
    public async Task 서버가_답한_오류는_다시_보내지_않는다(HttpStatusCode status)
        => Assert.Equal(2, await Send(() => new HttpResponseMessage(status), isComplete: true));

    [Fact]
    public async Task 보낸_뒤에_끊기면_다시_보내지_않는다()
        => Assert.Equal(1, await Send(
            () => throw new HttpRequestException(HttpRequestError.ResponseEnded), isComplete: false));

    [Theory]
    [InlineData(HttpRequestError.ConnectionError)]
    [InlineData(HttpRequestError.NameResolutionError)]
    [InlineData(HttpRequestError.SecureConnectionError)]
    public async Task 서버에_닿지_못하면_한_번_더_보낸다(HttpRequestError error)
        => Assert.Equal(2, await Send(() => throw new HttpRequestException(error), isComplete: false));
}

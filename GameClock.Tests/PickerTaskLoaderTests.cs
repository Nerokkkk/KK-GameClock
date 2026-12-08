using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GameClock.Core;
using GameClock.Services;

using Xunit;

using static GameClock.Tests.OverdueTaskFilterTests;

namespace GameClock.Tests;

/// <summary>선택창의 조회: 받은 편지함과 프로젝트마다 한 번 읽어 두 목록을 만든다.</summary>
public class PickerTaskLoaderTests
{
    private static readonly TimeZoneInfo Seoul = TimeZoneInfo.CreateCustomTimeZone("KST", TimeSpan.FromHours(9), "KST", "KST");
    private static readonly DateTime Now = new(2026, 12, 8, 14, 0, 0);

    private static Task<PickerTasks> Load(FakeTickTick client, CancellationToken cancel = default)
        => PickerTaskLoader.LoadAsync(client, Now, Seoul, cancel);

    private static TickTickTaskDto Old(string id, int day = 1) => Dto(id, null, Utc(day, 11));

    private static TickTickTaskDto Today(string id, int hour = 15) => Dto(id, Utc(8, hour), Utc(8, hour + 1));

    private static TickTickProjectDto Project(string id, bool? closed = null) => new() { Id = id, Closed = closed };

    private static FakeTickTick ManyProjects(Task gate) => new()
    {
        Projects = Enumerable.Range(0, 9).Select(i => Project($"p{i}")).ToArray(),
        ReadGate = gate,
    };

    [Fact]
    public async Task 받은_편지함_할일은_오늘_목록과_기한_지난_목록_양쪽에_나온다()
    {
        var client = new FakeTickTick { Projects = new[] { Project("a") } };
        client.ProjectTasks["inbox"] = new[] { Today("편지함_오늘"), Old("편지함_지남") };
        client.ProjectTasks["a"] = new[] { Today("가_오늘", 16), Old("가_지남", 2) };

        var tasks = await Load(client);

        Assert.Equal(new[] { "편지함_오늘", "가_오늘" }, tasks.Today.Select(t => t.Id));
        Assert.Equal(new[] { "편지함_지남", "가_지남" }, tasks.Overdue.Select(t => t.Id));
        Assert.Null(tasks.Warning);
        Assert.Empty(client.Calls); // 읽기만 한다
    }

    [Fact]
    public async Task undone은_받은_편지함을_지정해_한_번만_부르고_겹치는_할일은_합친다()
    {
        var client = new FakeTickTick
        {
            Projects = new[] { Project("a") },
            Undone = new[] { Today("오늘"), Old("최근", 7) },
        };
        client.ProjectTasks["a"] = new[] { Today("오늘"), Old("최근", 7) };

        var tasks = await Load(client);

        Assert.Equal(new[] { "오늘" }, tasks.Today.Select(t => t.Id));
        Assert.Equal(new[] { "최근" }, tasks.Overdue.Select(t => t.Id));
        Assert.Equal(1, client.UndoneCalls);
        Assert.Equal(new[] { "a", "inbox" }, client.UndoneProjectIds);
    }

    [Fact]
    public async Task 보관한_프로젝트는_읽지_않는다()
    {
        var client = new FakeTickTick { Projects = new[] { Project("a", closed: false), Project("보관", closed: true) } };

        await Load(client);

        Assert.Equal(new[] { "a", "inbox" }, client.ProjectReads.OrderBy(id => id, StringComparer.Ordinal));
    }

    // task/filter의 200건 같은 제한 없이 받은 만큼 보여준다.
    [Fact]
    public async Task 할일_수를_제한하지_않는다()
    {
        var client = new FakeTickTick();
        client.ProjectTasks["inbox"] = Enumerable.Range(0, 450).Select(i => Old($"t{i}")).ToArray();

        Assert.Equal(450, (await Load(client)).Overdue.Count);
    }

    [Fact]
    public async Task 일부가_실패해도_나머지는_남기고_알린다()
    {
        var client = new FakeTickTick { Projects = new[] { Project("a"), Project("b") }, Undone = new[] { Today("오늘") } };
        client.ProjectTasks["a"] = new[] { Old("가", 2) };
        client.FailingProjects.Add("inbox");
        client.FailingProjects.Add("b");

        var tasks = await Load(client);

        Assert.Equal(new[] { "오늘" }, tasks.Today.Select(t => t.Id));
        Assert.Equal(new[] { "가" }, tasks.Overdue.Select(t => t.Id));
        Assert.Equal("일부를 불러오지 못했습니다(받은 편지함, 프로젝트 1개). 연결 실패", tasks.Warning);
    }

    [Fact]
    public async Task 프로젝트_목록이_실패해도_받은_편지함과_전체_조회는_읽는다()
    {
        var client = new FakeTickTick { IsProjectListFailing = true, Undone = new[] { Today("오늘") } };
        client.ProjectTasks["inbox"] = new[] { Old("편지함") };

        var tasks = await Load(client);

        Assert.Single(tasks.Today);
        Assert.Single(tasks.Overdue);
        Assert.Null(client.UndoneProjectIds); // 목록을 모르면 생략해 전체를 찾는다
        Assert.Equal("일부를 불러오지 못했습니다(프로젝트 목록). 연결 실패", tasks.Warning);
    }

    [Fact]
    public async Task 아무것도_읽지_못하면_이유를_던진다()
    {
        var client = new FakeTickTick { IsProjectListFailing = true, IsUndoneFailing = true };
        client.FailingProjects.Add("inbox");

        var error = await Assert.ThrowsAsync<TickTickException>(() => Load(client));

        Assert.Equal("연결 실패", error.Message);
    }

    [Fact]
    public async Task 동시에_네_건까지만_조회한다()
    {
        var gate = new TaskCompletionSource();
        var client = ManyProjects(gate.Task);

        var loading = Load(client);
        Assert.Equal(4, client.ProjectReads.Count);
        Assert.Equal(0, client.UndoneCalls);
        gate.SetResult();
        await loading;

        Assert.Equal(10, client.ProjectReads.Count);
        Assert.Equal(4, client.MaxReadsInFlight);
        Assert.Equal(1, client.UndoneCalls);
    }

    [Fact]
    public async Task 중단하면_남은_조회를_하지_않는다()
    {
        var gate = new TaskCompletionSource();
        var client = ManyProjects(gate.Task);
        using var cancel = new CancellationTokenSource();

        var loading = Load(client, cancel.Token);
        cancel.Cancel();
        gate.SetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loading);
        Assert.Equal(4, client.ProjectReads.Count);
        Assert.Equal(0, client.UndoneCalls);
    }
}

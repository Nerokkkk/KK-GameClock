using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

using static GameClock.Tests.HubHarness;

namespace GameClock.Tests;

/// <summary>기한 지난 할일 고르기와 문구.</summary>
public class OverdueTaskFilterTests
{
    private static readonly TimeZoneInfo Seoul = TimeZoneInfo.CreateCustomTimeZone("KST", TimeSpan.FromHours(9), "KST", "KST");
    private static readonly DateTime Now = new(2026, 12, 8, 14, 0, 0);

    // API 시각은 UTC다. 서울 시각으로 적고 -9시간으로 바꿔 넣는다.
    internal static string Utc(int day, int hour, int minute = 0)
        => new DateTime(2026, 12, day, hour, minute, 0).AddHours(-9).ToString("yyyy-MM-dd'T'HH:mm:ss'+0000'");

    internal static TickTickTaskDto Dto(
        string id, string? start, string? due, bool isAllDay = false, int status = 0, string? timeZone = null)
        => new()
        {
            Id = id, ProjectId = "p1", Title = id, StartDate = start, DueDate = due,
            IsAllDay = isAllDay, Status = status, TimeZone = timeZone,
        };

    private static TickTickTaskDto AllDay(string id, int day) => Dto(id, Utc(day, 0), Utc(day, 0), isAllDay: true);

    private static string[] Ids(params TickTickTaskDto[] tasks)
        => OverdueTasks.Select(tasks, Now, Seoul).Select(t => t.Id).ToArray();

    [Fact]
    public void 타임존을_이_PC_시각으로_바꾼다()
    {
        var task = Assert.Single(OverdueTasks.Select(
            new[] { Dto("a", "2026-12-05T07:00:00+0000", "2026-12-05T08:00:00.000+0000") }, Now, Seoul));

        Assert.Equal(new DateTime(2026, 12, 5, 17, 0, 0), task.End);
        Assert.True(task.IsOverdue);
        Assert.False(task.IsAllDay);
        Assert.Equal("p1", task.ProjectId);
    }

    [Fact]
    public void 완료와_포기와_마감_없는_할일은_뺀다()
        => Assert.Empty(Ids(
            Dto("완료", Utc(5, 10), Utc(5, 11), status: 2),
            Dto("포기", Utc(5, 10), Utc(5, 11), status: -1),
            Dto("마감없음", Utc(5, 10), null),
            Dto("해석불가", null, "내일")));

    [Fact]
    public void 시작_시각이_없어도_마감이_지났으면_넣는다()
        => Assert.Equal(new[] { "마감만" }, Ids(Dto("마감만", null, Utc(8, 11))));

    // 오늘 목록에 있는 할일은 끝 시각이 지났어도 거기에만 둔다.
    [Theory]
    [InlineData(8, 10, 8, 11, false)] // 오늘 이미 끝남
    [InlineData(7, 23, 8, 1, false)]  // 어제부터 걸쳐 오늘 끝남
    [InlineData(8, 15, 8, 16, false)] // 아직 남음
    [InlineData(7, 23, 8, 0, true)]   // 어제 끝남(자정 정각)
    [InlineData(7, 10, 7, 11, true)]
    [InlineData(9, 10, 9, 11, false)]
    public void 오늘_목록과_겹치지_않게_고른다(int startDay, int startHour, int dueDay, int dueHour, bool isOverdue)
    {
        var dto = Dto("a", Utc(startDay, startHour), Utc(dueDay, dueHour));

        Assert.Equal(isOverdue ? 1 : 0, Ids(dto).Length);
        if (isOverdue) Assert.Empty(TodayTasks.Select(new[] { dto }, Now, Seoul));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(7, true)]
    [InlineData(8, false)] // 오늘 마감인 하루 종일 할일은 아직 지나지 않았다
    [InlineData(9, false)]
    public void 하루_종일_할일은_마감일_기준이다(int day, bool isOverdue)
        => Assert.Equal(isOverdue ? 1 : 0, Ids(AllDay("a", day)).Length);

    [Fact]
    public void 하루_종일_할일의_날짜는_할일의_타임존으로_읽는다()
    {
        // 로스앤젤레스의 12월 5일 0시는 서울에서 12월 5일 17시다. UTC+14의 5일 0시는 서울의 4일 19시다.
        var west = Dto("서쪽", null, "2026-12-05T08:00:00+0000", isAllDay: true, timeZone: "America/Los_Angeles");
        var east = Dto("동쪽", null, "2026-12-04T10:00:00+0000", isAllDay: true, timeZone: "Pacific/Kiritimati");

        Assert.All(OverdueTasks.Select(new[] { west, east }, Now, Seoul),
            task => Assert.Equal(new DateTime(2026, 12, 5), task.Start));
    }

    [Fact]
    public void 알_수_없는_타임존은_이_PC_시각으로_읽는다()
    {
        var task = Assert.Single(OverdueTasks.Select(
            new[] { Dto("a", null, Utc(5, 0), isAllDay: true, timeZone: "없는/곳") }, Now, Seoul));

        Assert.Equal(new DateTime(2026, 12, 5), task.Start);
    }

    [Fact]
    public void 마감이_오래된_순이고_같은_할일은_한_번만()
        => Assert.Equal(new[] { "그제", "어제_종일", "오늘_자정" }, Ids(
            Dto("오늘_자정", Utc(7, 23, 30), Utc(8, 0)),
            AllDay("어제_종일", 6),
            Dto("그제", Utc(5, 10), Utc(5, 11)),
            Dto("그제", Utc(5, 10), Utc(5, 11))));

    [Fact]
    public void 목록에는_마감_일시와_제목을_보여준다()
    {
        var timed = Assert.Single(OverdueTasks.Select(new[] { Dto("기능 점검", Utc(5, 16), Utc(5, 17)) }, Now, Seoul));
        var allDay = Assert.Single(OverdueTasks.Select(new[] { AllDay("서류", 5) }, Now, Seoul));

        Assert.Equal("12/05 17:00 기능 점검", TaskText.OverdueRow(timed));
        Assert.Equal("12/05 17:00", TaskText.Deadline(timed));
        Assert.Equal("12/05 서류", TaskText.OverdueRow(allDay));
        Assert.Equal("12/05", TaskText.Deadline(allDay));
        Assert.Equal("기한 지남 3일", TaskText.Elapsed(allDay, Now));
    }

    [Theory]
    [InlineData(30, "기한 지남 30분")]
    [InlineData(60, "기한 지남 1시간")]
    [InlineData(1439, "기한 지남 23시간")]
    [InlineData(1440, "기한 지남 1일")]
    [InlineData(4400, "기한 지남 3일")]
    public void 지난_시간은_일_또는_시간으로_보여준다(int minutes, string expected)
    {
        var due = Now.AddMinutes(-minutes);
        var task = new TimedTask("a", "p", "t", due, due, IsOverdue: true);

        Assert.Equal(expected, TaskText.Elapsed(task, Now));
    }

    [Fact]
    public async Task 두_조회를_합쳐_기한_지난_할일을_불러온다()
    {
        var client = new FakeTickTick
        {
            Undone = new[] { Dto("최근", Utc(7, 10), Utc(7, 11)) },
            Started = new[] { Dto("오래됨", Utc(1, 10), Utc(1, 11)), Dto("최근", Utc(7, 10), Utc(7, 11)) },
        };

        var tasks = await OverdueTasks.LoadAsync(client, Now, Seoul);

        Assert.Equal(new[] { "오래됨", "최근" }, tasks.Select(t => t.Id));
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(9)), client.StartedUntil);
        Assert.Empty(client.Calls); // 읽기만 한다
    }
}

/// <summary>기한 지난 할일은 거부하지 않고 +00:00부터 센다.</summary>
public class OverdueCountdownTests
{
    private static TimedTask Overdue(DateTime due) => new("t1", "p1", "t1", due, due, IsOverdue: true);

    private static HubHarness Start(DateTime now, CountdownSettings? saved = null)
    {
        var h = new HubHarness(now, countdown: saved);
        Assert.True(h.Hub.StartTask(Overdue(now.AddDays(-3))));
        return h;
    }

    [Fact]
    public void 마감부터가_아니라_지금부터_초과_시간을_센다()
    {
        var h = Start(At(14, 0));

        Assert.Equal("+00:00", h.Hub.Display().Look!.Text);
        h.RunUntil(At(14, 1, 5));
        Assert.Equal("+01:05", h.Hub.Display().Look!.Text);
        Assert.Equal(At(14, 0), h.Hub.Session!.StartedAt);
    }

    [Fact]
    public void 확인과_시작에서_거부하지_않는다()
    {
        var h = new HubHarness(At(14, 0));

        Assert.Equal(TaskStartCheck.Ready, h.Hub.CheckTaskStart(Overdue(At(9, 0))));
        Assert.Equal(TaskStartCheck.NeedsConfirm,
            new HubHarness(At(14, 0), countdown: CountdownAt(At(16, 0))).Hub.CheckTaskStart(Overdue(At(9, 0))));
    }

    [Fact]
    public void 시작하면서_정지_알림이나_알림_효과음을_내지_않는다()
    {
        var h = new HubHarness(At(14, 0));
        var asked = 0;
        h.Hub.TaskFinished += _ => asked++;

        h.Hub.StartTask(Overdue(At(9, 0)));
        h.RunUntil(At(14, 5));

        Assert.Equal(0, asked);
        Assert.Equal(0, h.Finished);
        Assert.Empty(h.Alerts);
        Assert.Empty(h.Beeps);
    }

    [Fact]
    public void 시작하자마자_정지_대상이다()
    {
        var h = Start(At(14, 0));

        Assert.Equal(CancelPromptKind.Countdown, h.Hub.CancelPrompt);
        Assert.True(h.Hub.WantsHotkeys);
    }

    [Fact]
    public void 저장된_타이머는_꺼지고_정지하면_표시가_끝난다()
    {
        var h = Start(At(14, 0), CountdownAt(At(16, 0)));
        Assert.False(h.Countdown.IsEnabled);

        h.Hub.StopTask(h.Hub.Session!.Number);

        Assert.Null(h.Hub.Session);
        Assert.Null(h.Hub.Countdown.Identity);
        Assert.Null(h.Hub.Display().Look);
    }

    [Fact]
    public void 종료_예약이_우선하는_구간에는_시작하지_않는다()
    {
        var h = new HubHarness(At(23, 26), ShutdownAt("23:30") with { EmphasisMinutes = 5 });

        Assert.Equal(TaskStartCheck.ShutdownDominant, h.Hub.CheckTaskStart(Overdue(At(9, 0))));
        Assert.False(h.Hub.StartTask(Overdue(At(9, 0))));
        Assert.Null(h.Hub.Session);
    }

    [Fact]
    public async Task 기록_시간은_시작부터_정지까지다()
    {
        var h = Start(At(14, 0));
        h.RunUntil(At(14, 25));
        var client = new FakeTickTick();

        await new TaskRecorder(client).StopAsync(h.Hub, h.Hub.Session!.Number, new TaskStopDecision(true, h.Now, null));

        Assert.Equal(new[] { "focus t1 14:00:00-14:25:00", "complete p1/t1" }, client.Calls);
    }
}

public sealed class OverdueToggleConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameClockTests_" + Guid.NewGuid().ToString("N"));
    private string ConfigPath => Path.Combine(_dir, "config.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private bool Load()
    {
        using var service = new ConfigService(ConfigPath);
        service.Load();
        return service.Current.ShowOverdueTasks;
    }

    [Fact]
    public void 토글_상태를_저장하고_다시_읽는다()
    {
        using (var service = new ConfigService(ConfigPath))
        {
            service.Load();
            Assert.False(service.Current.ShowOverdueTasks);
            service.Update(c => c with { ShowOverdueTasks = true });
        }

        Assert.True(Load());
    }

    [Fact]
    public void 구버전_설정에는_토글이_꺼져_있다()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(ConfigPath, "{ \"autostart\": false, \"games\": [] }");

        Assert.False(Load());
    }
}

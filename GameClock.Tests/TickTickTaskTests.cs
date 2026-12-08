using System;
using System.Linq;

using GameClock.Core;

using Xunit;

namespace GameClock.Tests;

public class TodayTaskFilterTests
{
    private static readonly TimeZoneInfo Seoul = TimeZoneInfo.CreateCustomTimeZone("KST", TimeSpan.FromHours(9), "KST", "KST");
    private static readonly DateTime Now = new(2026, 12, 8, 14, 0, 0);

    // API 시각은 UTC다. 서울 시각으로 적고 -9시간으로 바꿔 넣는다.
    private static string Utc(int day, int hour, int minute = 0)
        => new DateTime(2026, 12, day, hour, minute, 0).AddHours(-9).ToString("yyyy-MM-dd'T'HH:mm:ss'+0000'");

    private static TickTickTaskDto Dto(string id, string? start, string? due, bool isAllDay = false, int status = 0)
        => new()
        {
            Id = id, ProjectId = "p1", Title = id, StartDate = start, DueDate = due, IsAllDay = isAllDay, Status = status,
        };

    private static string[] Ids(params TickTickTaskDto[] tasks)
        => TodayTasks.Select(tasks, Now, Seoul).Select(t => t.Id).ToArray();

    [Fact]
    public void 타임존을_이_PC_시각으로_바꾼다()
    {
        var task = Assert.Single(TodayTasks.Select(
            new[] { Dto("a", "2026-12-08T05:00:00+0000", "2026-12-08T06:30:00.000+0000") }, Now, Seoul));

        Assert.Equal(new DateTime(2026, 12, 8, 14, 0, 0), task.Start);
        Assert.Equal(new DateTime(2026, 12, 8, 15, 30, 0), task.End);
        Assert.Equal("p1", task.ProjectId);
    }

    [Fact]
    public void 시작_시각_순으로_보여준다()
        => Assert.Equal(new[] { "아침", "점심", "저녁" }, Ids(
            Dto("저녁", Utc(8, 19), Utc(8, 20)), Dto("아침", Utc(8, 7), Utc(8, 8)), Dto("점심", Utc(8, 12), Utc(8, 13))));

    [Fact]
    public void 하루_종일_완료_시간_없는_할일은_뺀다()
        => Assert.Empty(Ids(
            Dto("종일", Utc(8, 0), Utc(8, 0), isAllDay: true),
            Dto("완료", Utc(8, 10), Utc(8, 11), status: 2),
            Dto("시작없음", null, Utc(8, 11)),
            Dto("끝없음", Utc(8, 10), null),
            Dto("시간없음", null, null),
            Dto("해석불가", "내일", Utc(8, 11)),
            Dto("거꾸로", Utc(8, 12), Utc(8, 11))));

    // UTC로는 전날이어도 서울 기준 오늘이면 오늘 할일이다.
    [Theory]
    [InlineData(8, 0, 8, 1, true)]    // 오늘 새벽
    [InlineData(8, 23, 8, 23, true)]  // 시각 하나만 지정한 할일
    [InlineData(7, 23, 8, 1, true)]   // 어제부터 걸쳐 있음
    [InlineData(7, 23, 8, 0, false)]  // 어제 끝남(자정 정각)
    [InlineData(7, 10, 7, 11, false)]
    [InlineData(9, 0, 9, 1, false)]
    [InlineData(7, 10, 9, 11, true)]
    public void 오늘과_겹치는_할일만(int startDay, int startHour, int dueDay, int dueHour, bool isToday)
        => Assert.Equal(isToday ? 1 : 0, Ids(Dto("a", Utc(startDay, startHour), Utc(dueDay, dueHour))).Length);

    [Fact]
    public void 조회_범위는_문서_한도_14일_안에서_오늘을_포함한다()
    {
        var (from, to) = TodayTasks.QueryRange(Now, Seoul);

        Assert.True(from <= new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.FromHours(9)));
        Assert.True(to >= new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.FromHours(9)));
        Assert.True(to - from <= TimeSpan.FromDays(14));
    }

    [Fact]
    public void 선택한_할일의_시작_끝_지속_남은_시간을_보여준다()
    {
        var task = new TimedTask("a", "p", "보고서", new DateTime(2026, 12, 8, 13, 0, 0), new DateTime(2026, 12, 8, 15, 30, 0));

        Assert.Equal("13:00 ~ 15:30  보고서", TaskText.Row(task, Now));
        Assert.Equal("13:00 ~ 15:30", TaskText.Period(task, Now));
        Assert.Equal("2시간 30분", TaskText.Duration(task.End - task.Start));
        Assert.Equal("1:30:00", TaskText.Remaining(task, Now));
        Assert.Equal("지남", TaskText.Remaining(task, task.End));
    }

    [Fact]
    public void 오늘이_아닌_날은_날짜를_붙인다()
    {
        var task = new TimedTask("a", "p", "야간", new DateTime(2026, 12, 7, 23, 0, 0), new DateTime(2026, 12, 8, 15, 0, 0));

        Assert.Equal("12/07 23:00 ~ 15:00", TaskText.Period(task, Now));
    }
}

public class FocusRuleTests
{
    private static readonly DateTime Start = new(2026, 12, 8, 9, 0, 0);

    [Theory]
    [InlineData(0)]
    [InlineData(59)]
    public void 일분_미만은_기록하지_않는다(int seconds)
        => Assert.Null(FocusRules.Plan(Start, Start.AddSeconds(seconds)));

    [Theory]
    [InlineData(60)]
    [InlineData(5400)]
    [InlineData(43200)]
    public void 시작부터_정지까지_기록한다(int seconds)
        => Assert.Equal(new FocusSpan(Start, Start.AddSeconds(seconds), false), FocusRules.Plan(Start, Start.AddSeconds(seconds)));

    [Fact]
    public void 열두_시간을_넘으면_잘라_기록한다()
        => Assert.Equal(new FocusSpan(Start, Start.AddHours(12), true), FocusRules.Plan(Start, Start.AddHours(12).AddSeconds(1)));

    [Theory]
    [InlineData(30, 1)]
    [InlineData(90, 1)]
    [InlineData(1840, 30)]
    [InlineData(50000, 720)]
    public void 수정_입력의_기본값(int seconds, int minutes)
        => Assert.Equal(minutes, FocusRules.DefaultMinutes(Start, Start.AddSeconds(seconds)));

    [Theory]
    [InlineData("1", 1)]
    [InlineData(" 720 ", 720)]
    [InlineData("0", null)]
    [InlineData("721", null)]
    [InlineData("-5", null)]
    [InlineData("1.5", null)]
    [InlineData("", null)]
    [InlineData("열", null)]
    public void 수정_입력은_1에서_720의_정수만(string text, int? expected)
        => Assert.Equal(expected, FocusRules.ParseMinutes(text));

    [Theory]
    [InlineData(0, "0:00:00")]
    [InlineData(3725, "1:02:05")]
    [InlineData(90000, "25:00:00")]
    public void 총_집중시간_형식(int seconds, string expected)
        => Assert.Equal(expected, TaskText.Total(TimeSpan.FromSeconds(seconds)));
}

using System;
using System.Collections.Generic;

using GameClock.Core;
using GameClock.Models;

using Xunit;

namespace GameClock.Tests;

public class ShutdownScheduleTargetTests
{
    // 2026-12-07은 월요일
    private static readonly DateTime Monday2200 = new(2026, 12, 7, 22, 0, 0);

    private static ShutdownSettings Daily(string time = "23:30", params string[] days) => new()
    {
        IsEnabled = true,
        Mode = ShutdownMode.Daily,
        Time = time,
        Days = days.Length == 0 ? ShutdownSettings.AllDays : days,
    };

    [Fact]
    public void 매일_예약은_아직_지나지_않았으면_오늘이다()
        => Assert.Equal(new DateTime(2026, 12, 7, 23, 30, 0), ShutdownSchedule.NextTarget(Monday2200, Daily()));

    [Fact]
    public void 매일_예약이_이미_지났으면_다음_날이다()
        => Assert.Equal(new DateTime(2026, 12, 8, 21, 0, 0), ShutdownSchedule.NextTarget(Monday2200, Daily("21:00")));

    [Fact]
    public void 선택한_요일까지_건너뛴다()
        => Assert.Equal(new DateTime(2026, 12, 11, 23, 30, 0),
            ShutdownSchedule.NextTarget(Monday2200, Daily("23:30", "Fri")));

    [Fact]
    public void 오늘_요일만_선택했고_지났으면_다음_주다()
        => Assert.Equal(new DateTime(2026, 12, 14, 21, 0, 0),
            ShutdownSchedule.NextTarget(Monday2200, Daily("21:00", "Mon")));

    [Fact]
    public void 자정을_넘는_예약은_다음_날_새벽이다()
    {
        var target = ShutdownSchedule.NextTarget(new DateTime(2026, 12, 7, 23, 55, 0), Daily("00:05"));

        Assert.Equal(new DateTime(2026, 12, 8, 0, 5, 0), target);
        Assert.Equal(600, ShutdownSchedule.RemainingSeconds(new DateTime(2026, 12, 7, 23, 55, 0), target!.Value));
    }

    [Fact]
    public void 요일이_0개면_예약이_없다()
        => Assert.Null(ShutdownSchedule.NextTarget(Monday2200, Daily() with { Days = Array.Empty<string>() }));

    [Fact]
    public void 사용_안_함이면_예약이_없다()
        => Assert.Null(ShutdownSchedule.NextTarget(Monday2200, Daily() with { IsEnabled = false }));

    [Theory]
    [InlineData(ShutdownMode.Once)]
    [InlineData(ShutdownMode.Timer)]
    public void once와_timer는_확정한_목표_시각을_쓴다(ShutdownMode mode)
    {
        var at = Monday2200.AddMinutes(6);
        var settings = new ShutdownSettings { IsEnabled = true, Mode = mode, TargetAt = at };

        Assert.Equal(at, ShutdownSchedule.NextTarget(Monday2200, settings));
        Assert.Null(ShutdownSchedule.NextTarget(at.AddSeconds(1), settings));
    }

    [Fact]
    public void once에_확정_시각이_없으면_다음_해당_시각이다()
    {
        var settings = new ShutdownSettings { IsEnabled = true, Mode = ShutdownMode.Once, Time = "21:00" };
        Assert.Equal(new DateTime(2026, 12, 8, 21, 0, 0), ShutdownSchedule.NextTarget(Monday2200, settings));
    }

    [Fact]
    public void timer에_확정_시각이_없으면_예약이_없다()
        => Assert.Null(ShutdownSchedule.NextTarget(Monday2200, new ShutdownSettings { IsEnabled = true, Mode = ShutdownMode.Timer }));

    [Fact]
    public void 늦게_켜면_지난_예약은_건너뛰고_다음_예약을_잡는다()
        => Assert.Equal(new DateTime(2026, 12, 9, 23, 30, 0),
            ShutdownSchedule.NextTarget(new DateTime(2026, 12, 8, 23, 30, 10), Daily()));

    [Theory]
    [InlineData(0, false)]
    [InlineData(30, false)]
    [InlineData(31, true)]
    public void 유예_30초를_넘겨_지나면_놓친_예약이다(int lateSeconds, bool expected)
        => Assert.Equal(expected, ShutdownSchedule.IsMissed(Monday2200.AddSeconds(lateSeconds), Monday2200));
}

public class ShutdownSchedulePhaseTests
{
    private static readonly DateTime Target = new(2026, 12, 7, 23, 30, 0);

    [Theory]
    [InlineData(120_000, 120)]
    [InlineData(119_001, 120)]
    [InlineData(119_000, 119)]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    [InlineData(-500, 0)]
    public void 표시값은_남은_시간을_올림한_초다(int remainingMs, int expected)
        => Assert.Equal(expected, ShutdownSchedule.RemainingSeconds(Target.AddMilliseconds(-remainingMs), Target));

    [Theory]
    [InlineData(601, ShutdownPhase.Armed)]
    [InlineData(600, ShutdownPhase.Warning)]
    [InlineData(301, ShutdownPhase.Warning)]
    [InlineData(300, ShutdownPhase.Emphasis)]
    [InlineData(121, ShutdownPhase.Emphasis)]
    [InlineData(120, ShutdownPhase.Countdown)]
    [InlineData(1, ShutdownPhase.Countdown)]
    [InlineData(0, ShutdownPhase.ShuttingDown)]
    public void 단계_경계(int remaining, ShutdownPhase expected)
        => Assert.Equal(expected, ShutdownSchedule.PhaseOf(remaining, warnMinutes: 10));

    [Theory]
    [InlineData(600, AlertKind.Warn)]
    [InlineData(120, AlertKind.TwoMin)]
    [InlineData(60, AlertKind.Sec60)]
    [InlineData(30, AlertKind.Sec30)]
    [InlineData(10, AlertKind.Sec10)]
    public void 경계를_처음_넘을_때_해당_알림이_난다(int remaining, AlertKind expected)
    {
        var fired = new HashSet<AlertKind>();
        for (var earlier = 700; earlier > remaining; earlier--) Fire(earlier, fired);

        Assert.Equal(expected, Fire(remaining, fired));
        Assert.Null(Fire(remaining, fired));
    }

    [Fact]
    public void 여러_경계를_한_번에_넘으면_가장_임박한_1개만_난다()
    {
        var fired = new HashSet<AlertKind>();

        Assert.Equal(AlertKind.Sec30, Fire(25, fired));
        Assert.Null(Fire(24, fired));
        Assert.Equal(AlertKind.Sec10, Fire(10, fired));
    }

    [Fact]
    public void 남은_시간이_없으면_알림은_없다()
        => Assert.Null(Fire(0, new HashSet<AlertKind>()));

    [Theory]
    [InlineData(600, "10분 후 종료")]
    [InlineData(120, "2분 후 종료")]
    [InlineData(100, "2분 후 종료")]
    [InlineData(60, "60초 남았습니다")]
    [InlineData(10, "10초 남았습니다")]
    public void 알림_문구(int remaining, string expected)
        => Assert.Equal(expected, ShutdownSchedule.AlertMessage(remaining));

    private static AlertKind? Fire(int remaining, HashSet<AlertKind> fired)
        => ShutdownSchedule.TakeDueAlert(remaining, warnMinutes: 10, fired);
}

public class ColorCycleTests
{
    [Fact]
    public void 빨_주_노_초_파_검_흰_순서로_순환한다()
    {
        var expected = new[] { "#FF0000", "#FF8000", "#FFFF00", "#00C000", "#0000FF", "#000000", "#FFFFFF" };

        for (var second = 0; second < 15; second++)
            Assert.Equal(expected[second % 7], ColorCycle.BackgroundAt(second));
    }

    [Theory]
    [InlineData("#FF0000", "#000000")]
    [InlineData("#FF8000", "#000000")]
    [InlineData("#FFFF00", "#000000")]
    [InlineData("#00C000", "#000000")]
    [InlineData("#0000FF", "#FFFFFF")]
    [InlineData("#000000", "#FFFFFF")]
    [InlineData("#FFFFFF", "#000000")]
    public void 배경_밝기에_따라_글자색은_흑백_중_잘_보이는_쪽이다(string background, string expected)
        => Assert.Equal(expected, ColorCycle.TextColorFor(background));
}

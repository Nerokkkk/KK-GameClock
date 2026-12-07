using System;

using GameClock.Core;
using GameClock.Models;

using Xunit;

namespace GameClock.Tests;

/// <summary>원칙: 시뮬레이션은 실제 실행기를 부르지 않고, 실제 예약은 경고를 건너뛴 채 실행되지 않는다.</summary>
public class ShutdownSafetyTests
{
    private static DateTime At(int hour, int minute, int second = 0, int day = 7) => new(2026, 12, day, hour, minute, second);

    private static ShutdownSettings Daily => new() { IsEnabled = true, Time = "23:30" };

    [Theory]
    [InlineData(ShutdownMode.Daily)]
    [InlineData(ShutdownMode.Once)]
    public void 시뮬레이션_중_절전에서_늦게_복귀해도_실제_종료하지_않는다(ShutdownMode mode)
    {
        var settings = Daily with { Mode = mode, TargetAt = mode == ShutdownMode.Once ? At(23, 30) : null };
        var h = new SchedulerHarness(At(20, 0), settings);
        Assert.True(h.Scheduler.StartSimulation(TimeSpan.FromSeconds(125)));
        h.Scheduler.Tick();

        h.JumpTo(At(1, 0, day: 8));
        h.RunUntil(At(1, 0, 5, day: 8));

        Assert.Empty(h.Executions);
        Assert.False(h.State.IsSimulation);
    }

    [Fact]
    public void 시뮬레이션을_실제_경고_구간까지_미룰_수_없다()
    {
        var h = new SchedulerHarness(At(23, 18, 5), Daily with { WarnMinutes = 5 });
        Assert.True(h.Scheduler.StartSimulation(TimeSpan.FromSeconds(125)));
        h.Scheduler.Tick();

        Assert.False(h.Scheduler.Snooze());
        h.RunUntil(At(23, 25, 1));

        Assert.False(h.State.IsSimulation);
        Assert.Equal(At(23, 30), h.State.Target);
        Assert.Equal(ShutdownPhase.Emphasis, h.State.Phase);
    }

    [Fact]
    public void 실제_예약과_충분히_떨어져_있으면_시뮬레이션을_미룰_수_있다()
    {
        var h = new SchedulerHarness(At(20, 0), Daily);
        h.Scheduler.StartSimulation(TimeSpan.FromSeconds(125));
        h.Scheduler.Tick();

        Assert.True(h.Scheduler.Snooze());
        Assert.Equal(At(20, 12, 5), h.State.Target);
    }

    [Theory]
    [InlineData(23, 0)]  // 알림을 하나도 못 본 채 복귀
    [InlineData(23, 20)] // 10분 전 알림만 보고 절전
    public void 마지막_경고를_보지_못하고_복귀하면_유예_안이어도_실행하지_않는다(int hour, int minute)
    {
        var h = new SchedulerHarness(At(hour, minute), Daily);

        h.JumpTo(At(23, 30, 20));

        Assert.Empty(h.Executions);
        Assert.Equal(At(23, 30, 0, day: 8), h.State.Target);
    }

    [Fact]
    public void 직전까지_경고를_보여줬다면_tick이_유예_안으로_늦어도_실행한다()
    {
        var h = new SchedulerHarness(At(23, 29, 50), Daily);
        h.JumpTo(At(23, 30, 10));
        Assert.Single(h.Executions);
    }

    [Fact]
    public void 목표_직후_tick_전에_취소하면_실행하지_않고_취소된다()
    {
        var h = new SchedulerHarness(At(23, 29), Daily);
        h.RunUntil(At(23, 29, 59));
        h.Now = At(23, 30).AddMilliseconds(100);

        Assert.True(h.Scheduler.Cancel());

        Assert.Empty(h.Executions);
        Assert.Equal(At(23, 30, 0, day: 8), h.State.Target);
    }

    [Fact]
    public void 목표_직후_tick_전에_미루면_실행하지_않고_미뤄진다()
    {
        var h = new SchedulerHarness(At(23, 29), Daily);
        h.RunUntil(At(23, 29, 59));
        h.Now = At(23, 30).AddMilliseconds(100);

        Assert.True(h.Scheduler.Snooze());

        Assert.Empty(h.Executions);
        Assert.Equal(At(23, 40), h.State.Target);
    }

    [Fact]
    public void 알림_경계_직후의_취소는_알림을_울리지_않는다()
    {
        var h = new SchedulerHarness(At(23, 29, 40), Daily);
        h.Alerts.Clear();
        h.Now = At(23, 29, 50);

        h.Scheduler.Cancel();

        Assert.Empty(h.Alerts);
    }

    [Fact]
    public void 미루기는_알림을_바로_울리지_않고_다음_tick에_울린다()
    {
        // 호출자가 미루기 직후 기존 알림창을 닫아도 새 알림은 살아남아야 한다.
        var h = new SchedulerHarness(At(23, 28), Daily with { WarnMinutes = 15 });
        h.Alerts.Clear();

        h.Scheduler.Snooze();
        Assert.Empty(h.Alerts);

        h.Scheduler.Tick();
        Assert.Equal(AlertKind.Warn, Assert.Single(h.Alerts).Kind);
    }

    [Fact]
    public void 사전_알림_5분은_강조_시작과_동시에_울린다()
    {
        var h = new SchedulerHarness(At(23, 24, 59), Daily with { WarnMinutes = 5 });

        h.RunUntil(At(23, 25));

        Assert.Equal(AlertKind.Warn, Assert.Single(h.Alerts).Kind);
        Assert.Equal(ShutdownPhase.Emphasis, h.State.Phase);
    }

    [Fact]
    public void timer는_실행_후_꺼진다()
    {
        var h = new SchedulerHarness(At(23, 29, 59), Daily with { Mode = ShutdownMode.Timer, TargetAt = At(23, 30) });

        h.RunUntil(At(23, 31));

        Assert.Single(h.Executions);
        Assert.False(h.Settings.IsEnabled);
    }

    [Fact]
    public void timer는_취소_후_꺼진다()
    {
        var h = new SchedulerHarness(At(23, 28), Daily with { Mode = ShutdownMode.Timer, TargetAt = At(23, 30) });

        h.Scheduler.Cancel();
        h.RunUntil(At(23, 31));

        Assert.Empty(h.Executions);
        Assert.False(h.Settings.IsEnabled);
    }

    [Fact]
    public void 시각이_지난_뒤_켠_timer는_실행하지_않고_꺼진다()
    {
        var h = new SchedulerHarness(At(23, 30, 5), Daily with { Mode = ShutdownMode.Timer, TargetAt = At(23, 30) });

        Assert.Empty(h.Executions);
        Assert.False(h.Settings.IsEnabled);
    }

    [Fact]
    public void 자정_넘김과_요일_선택이_겹치면_다음_주_해당_요일이다()
    {
        // 2026-12-07은 월요일
        var settings = Daily with { Time = "00:05", Days = new[] { "Mon" } };
        Assert.Equal(At(0, 5, 0, day: 14), ShutdownSchedule.NextTarget(At(23, 55), settings));
    }

    [Fact]
    public void 시계가_뒤로_가도_알림은_한_번만_울린다()
    {
        var h = new SchedulerHarness(At(23, 19, 59), Daily);
        h.RunUntil(At(23, 20, 1));

        h.JumpTo(At(23, 19));
        h.RunUntil(At(23, 21));

        Assert.Single(h.Alerts);
    }
}

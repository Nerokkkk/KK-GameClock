using System;
using System.Collections.Generic;
using System.Linq;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

/// <summary>가짜 시계·설정·실행기로 스케줄러를 구동하는 도우미.</summary>
internal sealed class SchedulerHarness
{
    private sealed class FakeExecutor : IShutdownExecutor
    {
        public List<bool> Calls { get; } = new();
        public bool Result { get; set; } = true;

        public bool Execute(bool isForce)
        {
            Calls.Add(isForce);
            return Result;
        }
    }

    private readonly FakeExecutor _executor = new();

    public SchedulerHarness(DateTime start, ShutdownSettings settings)
    {
        Now = start;
        Settings = settings;
        Scheduler = new ShutdownScheduler(
            () => Now,
            () => Settings,
            s => { SelectedDryRun.Add(s.IsDryRun); return _executor; },
            () => Settings = Settings with { IsEnabled = false });
        Scheduler.AlertRaised += alert => Alerts.Add((Now, alert.Kind));
        Scheduler.ExecutionFailed += () => Failures++;
        Scheduler.Tick();
    }

    public DateTime Now { get; set; }
    public ShutdownSettings Settings { get; set; }
    public ShutdownScheduler Scheduler { get; }
    public List<(DateTime At, AlertKind Kind)> Alerts { get; } = new();
    public List<bool> SelectedDryRun { get; } = new();
    public List<bool> Executions => _executor.Calls;
    public bool ExecutorResult { set => _executor.Result = value; }
    public int Failures { get; private set; }
    public ShutdownState State => Scheduler.State;

    public void RunUntil(DateTime end)
    {
        while (Now < end)
        {
            Now = Now.AddMilliseconds(200);
            Scheduler.Tick();
        }
    }

    public void JumpTo(DateTime time)
    {
        Now = time;
        Scheduler.Tick();
    }
}

public class ShutdownSchedulerTests
{
    private static DateTime At(int hour, int minute, int second = 0, int day = 7) => new(2026, 12, day, hour, minute, second);

    private static ShutdownSettings Daily => new() { IsEnabled = true, Time = "23:30" };

    private static ShutdownSettings Once => new() { IsEnabled = true, Mode = ShutdownMode.Once, TargetAt = At(23, 30) };

    [Fact]
    public void 전체_흐름에서_알림_5개가_순서대로_1회씩_울리고_실행은_1회다()
    {
        var h = new SchedulerHarness(At(23, 19, 59), Daily);

        h.RunUntil(At(23, 30));
        h.RunUntil(At(23, 31));

        Assert.Equal(new[]
        {
            (At(23, 20), AlertKind.Warn),
            (At(23, 28), AlertKind.TwoMin),
            (At(23, 29), AlertKind.Sec60),
            (At(23, 29, 30), AlertKind.Sec30),
            (At(23, 29, 50), AlertKind.Sec10),
        }, h.Alerts);
        Assert.Equal(new[] { false }, h.Executions);
        Assert.Equal(At(23, 30, 0, day: 8), h.State.Target);
    }

    [Fact]
    public void 실행_시각_전에는_실행하지_않는다()
    {
        var h = new SchedulerHarness(At(23, 29), Daily);

        h.RunUntil(At(23, 29, 59));

        Assert.Empty(h.Executions);
        Assert.Equal(ShutdownPhase.Countdown, h.State.Phase);
        Assert.Equal(1, h.State.RemainingSeconds);
    }

    [Fact]
    public void 강제_옵션은_실행기에_전달된다()
    {
        var h = new SchedulerHarness(At(23, 29, 59), Daily with { IsForce = true });
        h.RunUntil(At(23, 30));
        Assert.Equal(new[] { true }, h.Executions);
    }

    [Fact]
    public void 취소하면_강조가_풀리고_다음_예약으로_넘어간다()
    {
        var h = new SchedulerHarness(At(23, 26), Daily);
        Assert.Equal(ShutdownPhase.Emphasis, h.State.Phase);

        Assert.True(h.Scheduler.Cancel());
        h.RunUntil(At(23, 31));

        Assert.Equal(ShutdownPhase.Armed, h.State.Phase);
        Assert.Equal(At(23, 30, 0, day: 8), h.State.Target);
        Assert.Empty(h.Executions);
    }

    [Fact]
    public void 미루면_목표가_늦춰지고_알림이_다시_무장된다()
    {
        var h = new SchedulerHarness(At(23, 29, 55), Daily);
        h.Alerts.Clear();

        Assert.True(h.Scheduler.Snooze());
        Assert.Equal(At(23, 40), h.State.Target);
        Assert.Equal(ShutdownPhase.Armed, h.State.Phase);

        h.RunUntil(At(23, 40));
        Assert.Equal(
            new[] { AlertKind.Warn, AlertKind.TwoMin, AlertKind.Sec60, AlertKind.Sec30, AlertKind.Sec10 },
            h.Alerts.Select(a => a.Kind));
        Assert.Single(h.Executions);
        Assert.Equal(At(23, 30, 0, day: 8), h.State.Target); // 미룬 뒤에도 원래 시각 반복
    }

    [Fact]
    public void 취소_불가_설정이면_취소와_미루기가_거부된다()
    {
        var h = new SchedulerHarness(At(23, 29), Daily with { IsCancelAllowed = false });

        Assert.False(h.Scheduler.Cancel());
        Assert.False(h.Scheduler.Snooze());
        Assert.Equal(At(23, 30), h.State.Target);
    }

    [Fact]
    public void once는_실행_후_꺼진다()
    {
        var h = new SchedulerHarness(At(23, 29, 59), Once);

        h.RunUntil(At(23, 31));

        Assert.False(h.Settings.IsEnabled);
        Assert.Single(h.Executions);
        Assert.Equal(ShutdownPhase.Idle, h.State.Phase);
    }

    [Fact]
    public void once는_취소_후_꺼진다()
    {
        var h = new SchedulerHarness(At(23, 28), Once);

        h.Scheduler.Cancel();
        h.RunUntil(At(23, 31));

        Assert.False(h.Settings.IsEnabled);
        Assert.Empty(h.Executions);
        Assert.Equal(ShutdownPhase.Idle, h.State.Phase);
    }

    [Fact]
    public void 늦게_켜면_실행하지_않고_다음_예약을_기다린다()
    {
        var h = new SchedulerHarness(At(23, 30, 5), Daily);

        Assert.Equal(At(23, 30, 0, day: 8), h.State.Target);
        Assert.Empty(h.Executions);
        Assert.Empty(h.Alerts);
    }

    [Fact]
    public void 시각이_지난_once는_실행하지_않고_끈다()
    {
        var h = new SchedulerHarness(At(23, 45), Once);

        Assert.False(h.Settings.IsEnabled);
        Assert.Empty(h.Executions);
    }

    [Fact]
    public void 강조_구간_중간에_켜면_해당_단계부터_알림_1개로_이어진다()
    {
        var h = new SchedulerHarness(At(23, 28, 30), Daily);

        Assert.Equal(ShutdownPhase.Countdown, h.State.Phase);
        Assert.Equal(AlertKind.TwoMin, Assert.Single(h.Alerts).Kind);
    }

    [Fact]
    public void 절전_복귀로_유예를_넘기면_실행하지_않는다()
    {
        var h = new SchedulerHarness(At(23, 0), Daily);

        h.JumpTo(At(23, 30, 31));

        Assert.Empty(h.Executions);
        Assert.Empty(h.Alerts);
        Assert.Equal(At(23, 30, 0, day: 8), h.State.Target);
    }

    [Fact]
    public void 유예_안에_복귀하면_실행한다()
    {
        var h = new SchedulerHarness(At(23, 0), Daily);
        h.JumpTo(At(23, 30, 20));
        Assert.Single(h.Executions);
    }

    [Fact]
    public void 실행에_실패하면_알리고_재시도하지_않는다()
    {
        var h = new SchedulerHarness(At(23, 29, 59), Daily) { ExecutorResult = false };

        h.RunUntil(At(23, 31));

        Assert.Single(h.Executions);
        Assert.Equal(1, h.Failures);
    }

    [Fact]
    public void 예약_설정을_바꾸면_목표를_다시_계산한다()
    {
        var h = new SchedulerHarness(At(22, 0), Daily);

        h.Settings = Daily with { Time = "22:10" };
        h.Scheduler.Tick();

        Assert.Equal(At(22, 10), h.State.Target);
    }

    [Fact]
    public void 예약과_무관한_설정_변경은_미루기를_유지한다()
    {
        var h = new SchedulerHarness(At(23, 26), Daily);
        h.Scheduler.Snooze();

        h.Settings = h.Settings with { Volume = 10, Days = h.Settings.Days.ToList() };
        h.Scheduler.Tick();

        Assert.Equal(At(23, 40), h.State.Target);
    }

    [Fact]
    public void 시뮬레이션은_예약을_건드리지_않고_드라이런으로만_실행한다()
    {
        var h = new SchedulerHarness(At(20, 0), Once);

        Assert.True(h.Scheduler.StartSimulation(TimeSpan.FromSeconds(125)));
        h.Scheduler.Tick();
        Assert.True(h.State.IsSimulation);

        h.RunUntil(At(20, 3));

        Assert.Equal(new[] { true }, h.SelectedDryRun);
        Assert.True(h.Settings.IsEnabled);
        Assert.False(h.State.IsSimulation);
        Assert.Equal(At(23, 30), h.State.Target);
    }

    [Fact]
    public void 실제_종료가_가까우면_시뮬레이션을_거부한다()
    {
        var h = new SchedulerHarness(At(23, 20), Daily);
        Assert.False(h.Scheduler.StartSimulation(TimeSpan.FromSeconds(125)));
    }
}

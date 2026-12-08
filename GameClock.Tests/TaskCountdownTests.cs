using System;
using System.Collections.Generic;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

using static GameClock.Tests.HubHarness;

namespace GameClock.Tests;

/// <summary>TickTick 할일 카운트다운: 카운트다운 탭 설정을 쓰되 저장값은 건드리지 않는다.</summary>
public class TaskCountdownTests
{
    internal static TimedTask TaskUntil(DateTime end, string id = "t1") => new(id, "p1", id, end.AddHours(-1), end);

    private static HubHarness Start(DateTime now, DateTime end, CountdownSettings? saved = null)
    {
        var h = new HubHarness(now, countdown: saved);
        Assert.True(h.Hub.StartTask(TaskUntil(end)));
        return h;
    }

    [Fact]
    public void 목표는_할일의_끝_시각이고_저장값은_그대로다()
    {
        var saved = new CountdownSettings { Time = "07:30", WarnMinutes = 15 };

        var h = Start(At(14, 0), At(15, 0), saved);

        Assert.Equal(At(15, 0), h.Hub.Countdown.State.Target);
        Assert.Equal(At(14, 0), h.Hub.Session!.StartedAt);
        Assert.Equal(saved, h.Countdown);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    public void 끝_시각이_지난_할일은_시작하지_않는다(int seconds)
    {
        var h = new HubHarness(At(14, 0));
        var task = TaskUntil(At(14, 0).AddSeconds(seconds));

        Assert.Equal(TaskStartCheck.Expired, h.Hub.CheckTaskStart(task));
        Assert.False(h.Hub.StartTask(task));
        Assert.Null(h.Hub.Session);
    }

    [Fact]
    public void 카운트다운이_있으면_바꿀지_묻는다()
    {
        Assert.Equal(TaskStartCheck.Ready, new HubHarness(At(14, 0)).Hub.CheckTaskStart(TaskUntil(At(15, 0))));
        Assert.Equal(TaskStartCheck.NeedsConfirm,
            new HubHarness(At(14, 0), countdown: CountdownAt(At(16, 0))).Hub.CheckTaskStart(TaskUntil(At(15, 0))));
        Assert.Equal(TaskStartCheck.NeedsConfirm,
            Start(At(14, 0), At(15, 0)).Hub.CheckTaskStart(TaskUntil(At(16, 0), "t2")));
    }

    [Fact]
    public void 바꾸면_저장된_타이머는_꺼진다()
    {
        var h = Start(At(14, 0), At(15, 0), CountdownAt(At(16, 0)));

        Assert.False(h.Countdown.IsEnabled);
        Assert.Equal(At(15, 0), h.Hub.Countdown.State.Target);
    }

    [Fact]
    public void 바꿔도_매일_반복은_켜진_채_정지_뒤에_이어진다()
    {
        var h = Start(At(14, 0), At(15, 0), new CountdownSettings { IsEnabled = true, Time = "20:00" });

        h.Hub.StopTask(h.Hub.Session!.Number);

        Assert.True(h.Countdown.IsEnabled);
        Assert.Equal(At(20, 0), h.Hub.Countdown.State.Target);
    }

    [Fact]
    public void 할일을_다른_할일로_덮어_시작할_수는_없다()
    {
        var h = Start(At(14, 0), At(15, 0));

        Assert.False(h.Hub.StartTask(TaskUntil(At(16, 0), "t2")));
        Assert.Equal("t1", h.Hub.Session!.Task.Id);
    }

    [Fact]
    public void 영초가_지나면_묻지_않고_초과_시간을_센다()
    {
        var h = Start(At(14, 59, 50), At(15, 0), new CountdownSettings { IsEnabled = true, Time = "20:00" });
        var number = h.Hub.Session!.Number;

        h.RunUntil(At(15, 3));

        Assert.Equal(1, h.Finished);
        Assert.Equal("+03:00", h.Hub.Display().Look!.Text);
        Assert.Equal(number, h.Hub.Session!.Number);
        Assert.True(h.Countdown.IsEnabled); // 저장된 매일 반복은 꺼지지 않는다
        Assert.Equal(0, h.ShutdownExecutions);
    }

    [Fact]
    public void 영초에_정지_알림을_한_번만_요청한다()
    {
        var h = new HubHarness(At(14, 59, 50));
        var asked = new List<DateTime>();
        h.Hub.TaskFinished += _ => asked.Add(h.Now);
        h.Hub.StartTask(TaskUntil(At(15, 0)));

        h.RunUntil(At(14, 59, 59));
        Assert.Empty(asked);
        h.RunUntil(At(15, 10)); // [취소]하고 초과를 이어가도 다시 묻지 않는다

        Assert.Equal(new[] { At(15, 0) }, asked);
        Assert.True(h.Hub.Countdown.IsOvertime);
    }

    [Fact]
    public void 절전으로_0초를_건너뛰어도_한_번_요청한다()
    {
        var h = Start(At(14, 0), At(15, 0));
        var asked = 0;
        h.Hub.TaskFinished += _ => asked++;

        h.JumpTo(At(15, 10));
        h.RunUntil(At(15, 11));

        Assert.Equal(1, asked);
    }

    [Fact]
    public void 일반_카운트다운은_정지_알림을_요청하지_않는다()
    {
        var h = new HubHarness(At(14, 59, 59), countdown: CountdownAt(At(15, 0)));
        var asked = 0;
        h.Hub.TaskFinished += _ => asked++;

        h.RunUntil(At(15, 1));

        Assert.Equal(0, asked);
    }

    [Fact]
    public void 절전으로_끝_시각을_건너뛰어도_초과_시간을_보여준다()
    {
        var h = Start(At(14, 0), At(15, 0));

        h.JumpTo(At(15, 10));

        Assert.True(h.Hub.Countdown.IsOvertime);
        Assert.Equal(600, h.Hub.Countdown.OvertimeSeconds);
    }

    [Fact]
    public void 시작하자마자_정지_대상이고_단축키를_점유한다()
    {
        var h = Start(At(10, 0), At(15, 0));

        Assert.Equal(CancelPromptKind.Countdown, h.Hub.CancelPrompt);
        Assert.True(h.Hub.WantsHotkeys);
    }

    [Fact]
    public void 미룬_시각은_설정을_저장해도_유지된다()
    {
        var h = Start(At(14, 57), At(15, 0));

        Assert.Equal(SnoozeResult.Done, h.Hub.TrySnooze().Result);
        h.Countdown = h.Countdown with { WarnMinutes = 15 };
        h.Hub.ResetCountdown();
        h.Hub.Tick();

        Assert.Equal(At(15, 10), h.Hub.Countdown.State.Target);
        Assert.NotNull(h.Hub.Session);
    }

    [Fact]
    public void 초과_중에_카운트다운_설정을_저장해도_초과_표시가_남는다()
    {
        var h = Start(At(14, 59, 59), At(15, 0));
        h.RunUntil(At(15, 0, 5));

        h.Countdown = CountdownAt(At(18, 0));
        h.Hub.ResetCountdown();
        h.Hub.Tick();

        Assert.True(h.Hub.Countdown.IsOvertime);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(70)]
    public void 정지하면_세션과_표시가_끝난다(int minutesLater)
    {
        var h = Start(At(14, 0), At(15, 0));
        h.RunUntil(At(14, 0).AddMinutes(minutesLater));

        var stopped = h.Hub.StopTask(h.Hub.Session!.Number);

        Assert.Equal("t1", stopped!.Task.Id);
        Assert.Null(h.Hub.Session);
        Assert.Null(h.Hub.Countdown.Identity);
    }

    [Fact]
    public void 이미_끝난_세션_번호는_아무것도_멈추지_않는다()
    {
        var h = Start(At(14, 0), At(15, 0));
        var old = h.Hub.Session!.Number;
        h.Hub.StopTask(old);
        h.Hub.StartTask(TaskUntil(At(16, 0), "t2"));

        Assert.Null(h.Hub.StopTask(old));
        Assert.Equal("t2", h.Hub.Session!.Task.Id);
    }

    [Fact]
    public void 같은_할일을_정지_후_다시_시작할_수_있다()
    {
        var h = Start(At(14, 0), At(15, 0));
        h.Hub.StopTask(h.Hub.Session!.Number);

        Assert.True(h.Hub.StartTask(TaskUntil(At(15, 0))));
        Assert.Equal(At(15, 0), h.Hub.Countdown.State.Target);
    }

    [Fact]
    public void 종료_예약이_밀어내면_세션을_알려_준다()
    {
        var h = new HubHarness(At(23, 18), ShutdownAt("23:30") with { EmphasisMinutes = 10 });
        TaskSession? preempted = null;
        h.Hub.TaskPreempted += session => preempted = session;
        h.Hub.StartTask(TaskUntil(At(23, 25)));

        h.RunUntil(At(23, 21));

        Assert.Equal("t1", preempted!.Task.Id);
        Assert.Null(h.Hub.Session);
        Assert.False(h.Hub.Countdown.IsShowing);
    }
}

/// <summary>종료 예약이 우선하는 구간에는 할일 카운트다운을 시작하지 않는다.</summary>
public class TaskStartDuringShutdownTests
{
    private static HubHarness At2326(CountdownSettings? saved = null)
        => new(At(23, 26), ShutdownAt("23:30") with { EmphasisMinutes = 5 }, saved);

    [Fact]
    public void 시작을_거부하고_정지_알림을_내지_않는다()
    {
        var saved = new CountdownSettings { IsEnabled = true, Mode = ShutdownMode.Timer, TargetAt = At(23, 59) };
        var h = At2326(saved);
        var preempted = 0;
        h.Hub.TaskPreempted += _ => preempted++;
        var before = h.Countdown;

        var task = TaskCountdownTests.TaskUntil(At(23, 29));
        Assert.Equal(TaskStartCheck.ShutdownDominant, h.Hub.CheckTaskStart(task));
        Assert.False(h.Hub.StartTask(task));
        h.RunUntil(At(23, 27));

        Assert.Null(h.Hub.Session);
        Assert.Equal(0, preempted);
        Assert.Equal(before, h.Countdown); // 거부하면 저장된 카운트다운도 건드리지 않는다
    }

    // 타이머가 돌기 직전에 우선 구간에 들어선 경우.
    [Fact]
    public void 방금_우선_구간에_들어섰어도_거부한다()
    {
        var h = new HubHarness(At(23, 24, 59), ShutdownAt("23:30") with { EmphasisMinutes = 5 });
        var preempted = 0;
        h.Hub.TaskPreempted += _ => preempted++;

        h.Now = At(23, 25);

        Assert.False(h.Hub.StartTask(TaskCountdownTests.TaskUntil(At(23, 29))));
        Assert.Equal(0, preempted);
    }
}

using System;

using GameClock.Core;
using GameClock.Models;

namespace GameClock.Services;

/// <summary>TickTick 할일 하나의 카운트다운.</summary>
/// <param name="Number">알림창에 답할 때 같은 카운트다운인지 확인하는 번호.</param>
/// <param name="Due">목표 시각. 처음에는 할일의 끝 시각이고 미루면 늦춰진다.</param>
/// <param name="IsArmed">0초를 지나면 false.</param>
/// <param name="IsAsked">0초의 자동 정지 알림을 이미 요청했는지.</param>
public sealed record TaskSession(
    int Number, TimedTask Task, DateTime StartedAt, DateTime Due, bool IsArmed = true, bool IsAsked = false);

public enum TaskStartCheck { Ready, NeedsConfirm, Expired, ShutdownDominant }

// 할일 카운트다운은 카운트다운 탭 설정 위에 목표 시각만 덮어쓴다. 저장값은 바꾸지 않는다.
public sealed partial class ScheduleHub
{
    private int _sessionCount;

    public TaskSession? Session { get; private set; }

    /// <summary>할일 카운트다운이 0초가 됐다. 할일 하나에 한 번.</summary>
    public event Action<TaskSession>? TaskFinished;

    /// <summary>종료 예약이 할일 카운트다운을 밀어냈다.</summary>
    public event Action<TaskSession>? TaskPreempted;

    public TaskStartCheck CheckTaskStart(TimedTask task)
    {
        if (IsShutdownDominant) return TaskStartCheck.ShutdownDominant;
        if (IsExpired(task)) return TaskStartCheck.Expired;

        return Session is not null || Countdown.Identity is not null ? TaskStartCheck.NeedsConfirm : TaskStartCheck.Ready;
    }

    /// <summary>
    /// 저장된 카운트다운은 바꾼다(한 번만·타이머는 꺼지고 매일 반복은 남는다).
    /// 기한 지난 할일은 목표 시각 없이 지금부터 초과 시간을 센다.
    /// </summary>
    /// <returns>끝 시각이 지났거나, 다른 할일이 진행 중이거나, 종료 예약이 우선하는 구간이면 false.</returns>
    public bool StartTask(TimedTask task)
    {
        if (Session is not null || IsExpired(task)) return false;

        // 시작하자마자 밀려나 0초짜리 정지 알림이 뜨지 않게, 지금 시각으로 갱신한 뒤 거부한다.
        Tick();
        if (IsShutdownDominant) return false;

        Countdown.Stop();
        Countdown.Tick();
        var now = _clock();
        Session = new TaskSession(++_sessionCount, task, now, task.End);
        Countdown.Reset();
        if (task.IsOverdue)
        {
            // 0초의 자동 정지 알림은 이미 지난 것으로 둔다.
            Session = Session with { Due = now, IsArmed = false, IsAsked = true };
            Countdown.Overrun(now);
        }

        Tick();
        return true;
    }

    // 기한 지난 할일 목록에서 고른 것은 끝 시각이 지나 있어도 시작한다.
    private bool IsExpired(TimedTask task) => !task.IsOverdue && task.End <= _clock();

    /// <returns>그 번호의 할일 카운트다운이 이미 끝났으면 null.</returns>
    public TaskSession? StopTask(int number)
    {
        if (Session is not { } session || session.Number != number) return null;

        Countdown.Stop();
        Session = null;
        Tick();
        return session;
    }

    public SnoozeResult SnoozeCountdown()
    {
        var result = Countdown.TrySnooze();
        if (result == SnoozeResult.Done && Session is not null && Countdown.State.Target is { } target)
            Session = Session with { Due = target };
        return result;
    }

    /// <summary>카운트다운 설정을 새로 저장했을 때. 할일 카운트다운의 초과 표시는 지우지 않는다.</summary>
    public void ResetCountdown()
    {
        if (Session is null) Countdown.Reset();
    }

    private ShutdownSettings EffectiveCountdown()
    {
        var saved = _savedCountdown();
        return Session is null
            ? saved
            : saved with { IsEnabled = Session.IsArmed, Mode = ShutdownMode.Timer, TargetAt = Session.Due };
    }

    private void DisableEffectiveCountdown()
    {
        if (Session is null) _disableCountdown();
        else Session = Session with { IsArmed = false };
    }

    private void FollowTask()
    {
        if (Session is not { } session) return;

        // 절전 등으로 0초를 지나쳐도 할일 카운트다운은 초과 시간을 이어 센다.
        if (!Countdown.IsOvertime && Countdown.State.Target is null && _clock() >= session.Due)
            Countdown.Overrun(session.Due);

        if (!Countdown.IsOvertime || Session.IsAsked) return;

        Session = Session with { IsAsked = true };
        TaskFinished?.Invoke(Session);
    }
}

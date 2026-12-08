using System;

using GameClock.Core;
using GameClock.Models;

namespace GameClock.Services;

/// <summary>시계 자리에 보일 덮어쓰기와 그 단계.</summary>
public sealed record HubDisplay(ClockOverride? Look, DisplayStage Stage);

public sealed record HubSnooze(SnoozeTarget Target, SnoozeResult Result);

/// <summary>팝업을 띄울 때의 회차. 답할 때 같은 회차인지 확인한다.</summary>
public sealed record HubTargets(DateTime? Shutdown, DateTime? Countdown);

/// <summary>
/// 종료 예약과 카운트다운이 화면·단축키를 함께 쓰는 규칙. UI를 모른다.
/// 원칙: 종료 예약의 강조 또는 초 카운트다운이 시작되면 종료가 우선하며, 화면에 나온 카운트다운은 끝낸다.
/// </summary>
public sealed partial class ScheduleHub
{
    private readonly Func<DateTime> _clock;
    private readonly Func<ShutdownSettings> _shutdownSettings;
    private readonly Func<ShutdownSettings> _savedCountdown;
    private readonly Action _disableCountdown;

    public ScheduleHub(
        Func<DateTime> clock,
        Func<ShutdownSettings> shutdownSettings,
        Func<ShutdownSettings> countdownSettings,
        Func<ShutdownSettings, IShutdownExecutor> selectExecutor,
        Action disableShutdown,
        Action disableCountdown)
    {
        _clock = clock;
        _shutdownSettings = shutdownSettings;
        _savedCountdown = countdownSettings;
        _disableCountdown = disableCountdown;
        Shutdown = new ShutdownScheduler(clock, shutdownSettings, selectExecutor, disableShutdown);
        Countdown = new CountdownRunner(clock, EffectiveCountdown, DisableEffectiveCountdown);

        // 곧 끝낼 카운트다운은 알림과 소리도 내지 않는다.
        Countdown.AlertRaised += alert => { if (!ShouldPreempt) CountdownAlert?.Invoke(alert); };
        Countdown.FinalSecond += second => { if (!ShouldPreempt) CountdownFinalSecond?.Invoke(second); };
        Countdown.Finished += () => { if (!ShouldPreempt) CountdownFinished?.Invoke(); };
    }

    public ShutdownScheduler Shutdown { get; }
    public CountdownRunner Countdown { get; }

    public event Action<ShutdownAlert>? CountdownAlert;
    public event Action<int>? CountdownFinalSecond;
    public event Action? CountdownFinished;

    /// <summary>종료 예약 때문에 카운트다운을 끝냈다.</summary>
    public event Action? CountdownPreempted;

    /// <summary>
    /// 종료 표시가 우선하는 구간인지. 강조 시점(□분 전, 색 순환을 꺼도 같음)과
    /// 2분 초 카운트다운 시작 중 이른 쪽부터다. 시뮬레이션은 연습이라 카운트다운보다 우선하지 않는다.
    /// </summary>
    public bool IsShutdownDominant
        => Shutdown.State is { Target: not null, RemainingSeconds: > 0, IsSimulation: false } state
        && state.RemainingSeconds <= Math.Max(_shutdownSettings().EmphasisMinutes * 60, ShutdownSchedule.CountdownSeconds);

    /// <summary>시뮬레이션은 설정과 무관하게 취소할 수 있다.</summary>
    public bool IsShutdownCancellable => Shutdown.State.IsSimulation || _shutdownSettings().IsCancelAllowed;

    public bool IsShutdownInProgress
        => IsShutdownCancellable && ShutdownDisplay.IsInProgress(Shutdown.State, _shutdownSettings());

    public CancelPromptKind CancelPrompt => Core.CancelPrompt.Decide(IsShutdownInProgress, Countdown.IsInProgress || Session is not null);

    public HubTargets Targets => new(Shutdown.State.Target, Countdown.Identity);

    /// <summary>미루기·취소 단축키를 점유할지: 취소할 수 있는 것이 있을 때만.</summary>
    public bool WantsHotkeys
        => (Shutdown.State.Target is not null && IsShutdownCancellable) || Countdown.Identity is not null || Session is not null;

    public bool IsUnchanged(CancelPromptKind kind, HubTargets asked)
    {
        var isShutdownSame = Shutdown.State.Target == asked.Shutdown;
        var isCountdownSame = Countdown.Identity == asked.Countdown;
        return kind switch
        {
            CancelPromptKind.Shutdown => isShutdownSame,
            CancelPromptKind.Countdown => isCountdownSame,
            CancelPromptKind.Both => isShutdownSame && isCountdownSame,
            _ => true,
        };
    }

    /// <summary>팝업의 답을 실행한다. 그 회차가 이미 끝났으면 아무것도 하지 않는다.</summary>
    public bool Apply(CancelAction action, HubTargets asked) => action switch
    {
        CancelAction.Shutdown => Shutdown.State.Target == asked.Shutdown && Shutdown.Cancel(),
        CancelAction.Countdown => Countdown.Identity == asked.Countdown && Countdown.Stop(),
        _ => false,
    };

    private bool ShouldPreempt => IsShutdownDominant && Countdown.IsShowing;

    public void Tick()
    {
        Shutdown.Tick();
        PreemptIfNeeded();
        Countdown.Tick();
        PreemptIfNeeded();
        FollowTask();
    }

    /// <summary>강조 시점 전에는 종료 예약의 남은 시간 표시가 있어도 카운트다운을 보여준다.</summary>
    public HubDisplay Display()
    {
        if (!IsShutdownDominant && Countdown.Display() is { } countdown)
            return new HubDisplay(countdown, Countdown.Stage | DisplayStage.Timer);

        var settings = _shutdownSettings();
        return ShutdownDisplay.Override(Shutdown.State, settings) is { } shutdown
            ? new HubDisplay(shutdown, ShutdownDisplay.StageOf(Shutdown.State, settings) | DisplayStage.Shutdown)
            : new HubDisplay(null, DisplayStage.None);
    }

    public HubSnooze TrySnooze()
    {
        var shutdown = IsShutdownCancellable ? Remaining(Shutdown.State.Target) : null;
        var countdown = Countdown.IsOvertime ? null : Remaining(Countdown.State.Target);

        return SnoozeSelection.Choose(shutdown, countdown) switch
        {
            SnoozeTarget.Shutdown => new HubSnooze(SnoozeTarget.Shutdown, Shutdown.TrySnooze()),
            SnoozeTarget.Countdown => new HubSnooze(SnoozeTarget.Countdown, SnoozeCountdown()),
            SnoozeTarget.TooEarly => new HubSnooze(SnoozeTarget.TooEarly, SnoozeResult.TooEarly),
            _ => new HubSnooze(SnoozeTarget.None, Shutdown.State.Target is not null && !IsShutdownCancellable
                ? SnoozeResult.NotAllowed
                : SnoozeResult.NoReservation),
        };
    }

    private int? Remaining(DateTime? target)
        => target is { } at ? ShutdownSchedule.RemainingSeconds(_clock(), at) : null;

    private void PreemptIfNeeded()
    {
        if (!ShouldPreempt || !Countdown.Stop()) return;

        var ended = Session;
        Session = null;
        CountdownPreempted?.Invoke();
        if (ended is not null) TaskPreempted?.Invoke(ended);
    }
}

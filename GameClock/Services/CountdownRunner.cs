using System;

using GameClock.Core;
using GameClock.Models;

namespace GameClock.Services;

/// <summary>
/// 카운트다운 하나. 예약 계산은 ShutdownScheduler를 그대로 쓰되, 0초에는 PC를 끄는 대신
/// 초과 시간을 세기 시작한다. 실제 종료 실행기는 이 클래스에 전달되지 않는다.
/// </summary>
public sealed class CountdownRunner
{
    private sealed class Finisher(Action onFinish) : IShutdownExecutor
    {
        public bool Execute(bool isForce)
        {
            onFinish();
            return true;
        }
    }

    private readonly Func<DateTime> _clock;
    private readonly Func<ShutdownSettings> _settings;
    private readonly ShutdownScheduler _scheduler;
    private DateTime? _finishing;

    public CountdownRunner(Func<DateTime> clock, Func<ShutdownSettings> settings, Action disable)
    {
        _clock = clock;
        _settings = settings;
        var finisher = new Finisher(Finish);
        _scheduler = new ShutdownScheduler(clock, settings, _ => finisher, disable);
        _scheduler.AlertRaised += alert => AlertRaised?.Invoke(alert);
        _scheduler.FinalSecond += second => FinalSecond?.Invoke(second);
    }

    public event Action<ShutdownAlert>? AlertRaised;
    public event Action<int>? FinalSecond;

    /// <summary>0초가 된 순간 1회.</summary>
    public event Action? Finished;

    public ShutdownState State => _scheduler.State;

    /// <summary>초과 표시 중이면 끝난 시각, 아니면 null.</summary>
    public DateTime? FinishedAt { get; private set; }

    public bool IsOvertime => FinishedAt is not null;

    public int OvertimeSeconds
        => FinishedAt is { } finished ? (int)Math.Max(0, (_clock() - finished).TotalSeconds) : 0;

    /// <summary>지금 다루는 회차. 0초를 지나 초과 표시로 바뀌어도 같은 값이다.</summary>
    public DateTime? Identity => FinishedAt ?? State.Target;

    public ClockOverride? Display() => IsOvertime
        ? ShutdownDisplay.OvertimeOverride(OvertimeSeconds, _settings())
        : ShutdownDisplay.Override(State, _settings());

    public DisplayStage Stage => IsOvertime ? DisplayStage.Overtime : ShutdownDisplay.StageOf(State, _settings());

    public bool IsShowing => Display() is not null;

    public bool IsInProgress => IsOvertime || ShutdownDisplay.IsInProgress(State, _settings());

    /// <summary>트레이와 설정창에 보일 상태. 카운트다운이 없으면 null.</summary>
    public string? StatusText(DateTime now) => IsOvertime
        ? $"카운트다운 종료 ({ShutdownDisplay.FormatOvertime(OvertimeSeconds)})"
        : ShutdownDisplay.StatusText(State, now, "카운트다운");

    public void Tick()
    {
        _finishing = State.Target;
        _scheduler.Tick();

        // 다음 회차가 화면에 나올 때가 되면 지난 회차의 초과 표시는 치운다.
        if (IsOvertime && ShutdownDisplay.Override(State, _settings()) is not null) FinishedAt = null;
    }

    /// <summary>초과 표시 중이면 표시만 끝내고(다음 회차는 유지), 아니면 이번 회차를 취소한다.</summary>
    public bool Stop()
    {
        if (!IsOvertime) return _scheduler.Cancel();

        FinishedAt = null;
        return true;
    }

    /// <summary>사용자가 새로 저장했을 때: 지난 초과 표시를 지운다.</summary>
    public void Reset() => FinishedAt = null;

    public SnoozeResult TrySnooze() => _scheduler.TrySnooze();

    /// <summary>0초를 보지 못하고 지나친 회차를 초과 표시로 잇는다. 효과음은 내지 않는다.</summary>
    public void Overrun(DateTime finishedAt) => FinishedAt = finishedAt;

    private void Finish()
    {
        FinishedAt = _finishing ?? _clock();
        Finished?.Invoke();
    }
}

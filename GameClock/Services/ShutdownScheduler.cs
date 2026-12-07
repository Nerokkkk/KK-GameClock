using System;
using System.Collections.Generic;

using GameClock.Core;
using GameClock.Models;

namespace GameClock.Services;

public sealed record ShutdownState(ShutdownPhase Phase, DateTime? Target, int RemainingSeconds, bool IsSimulation)
{
    public static ShutdownState Idle { get; } = new(ShutdownPhase.Idle, null, 0, false);
}

public sealed record ShutdownAlert(AlertKind Kind, int RemainingSeconds);

/// <summary>
/// 예약 종료 상태 머신. 타이머와 UI를 모르며 Tick()을 부를 때마다 벽시계 기준으로 단계를 갱신한다.
/// 알림은 경계마다 1회, 실행은 예약 1건당 1회만 일어난다.
/// </summary>
public sealed class ShutdownScheduler
{
    private readonly Func<DateTime> _clock;
    private readonly Func<ShutdownSettings> _settings;
    private readonly Func<ShutdownSettings, IShutdownExecutor> _selectExecutor;
    private readonly Action _disableReservation;
    private readonly HashSet<AlertKind> _fired = new();

    private string? _armedKey;
    private DateTime? _target;
    private DateTime? _simulationTarget;

    /// <param name="disableReservation">once/timer가 끝났을 때 설정의 IsEnabled를 끈다.</param>
    public ShutdownScheduler(
        Func<DateTime> clock,
        Func<ShutdownSettings> settings,
        Func<ShutdownSettings, IShutdownExecutor> selectExecutor,
        Action disableReservation)
    {
        _clock = clock;
        _settings = settings;
        _selectExecutor = selectExecutor;
        _disableReservation = disableReservation;
    }

    public ShutdownState State { get; private set; } = ShutdownState.Idle;

    public event Action<ShutdownAlert>? AlertRaised;

    /// <summary>실행기를 부르기 직전. 설정 저장 등에 쓴다.</summary>
    public event Action? Executing;

    public event Action? ExecutionFailed;

    public void Tick()
    {
        var now = _clock();
        var settings = _settings();
        Arm(now, settings);

        var target = _simulationTarget ?? _target;
        if (target is not null && ShutdownSchedule.IsMissed(now, target.Value))
        {
            ErrorLog.Write($"예약 시각({target:yyyy-MM-dd HH:mm:ss})이 지나 종료를 건너뜁니다.");
            Finish(now, settings);
            target = _target;
        }

        State = StateOf(now, settings);
        if (target is null) return;

        if (State.RemainingSeconds <= 0)
        {
            Execute(now, settings);
            State = StateOf(now, _settings());
            return;
        }

        if (ShutdownSchedule.TakeDueAlert(State.RemainingSeconds, settings.WarnMinutes, _fired) is { } kind)
            AlertRaised?.Invoke(new ShutdownAlert(kind, State.RemainingSeconds));
    }

    /// <summary>이번 회차를 취소한다. daily는 다음 예약일로, once/timer는 꺼진다.</summary>
    public bool Cancel()
    {
        Tick();
        var settings = _settings();
        if (State.Target is null || (!State.IsSimulation && !settings.IsCancelAllowed)) return false;

        Finish(_clock(), settings);
        Tick();
        return true;
    }

    /// <summary>목표 시각을 SnoozeMinutes만큼 늦추고 알림을 다시 무장한다.</summary>
    public bool Snooze()
    {
        Tick();
        var settings = _settings();
        if (State.Target is null || (!State.IsSimulation && !settings.IsCancelAllowed)) return false;

        var delay = TimeSpan.FromMinutes(settings.SnoozeMinutes);
        if (_simulationTarget is not null) _simulationTarget += delay;
        else _target += delay;
        _fired.Clear();
        Tick();
        return true;
    }

    /// <summary>예약을 건드리지 않는 연습 실행. 실제 종료가 가까우면 거부한다.</summary>
    public bool StartSimulation(TimeSpan duration)
    {
        Tick();
        var now = _clock();
        var guard = duration + TimeSpan.FromMinutes(_settings().WarnMinutes);
        if (_target is not null && _target.Value - now <= guard) return false;

        _simulationTarget = now + duration;
        _fired.Clear();
        return true;
    }

    private ShutdownState StateOf(DateTime now, ShutdownSettings settings)
    {
        if ((_simulationTarget ?? _target) is not { } target) return ShutdownState.Idle;

        var remaining = ShutdownSchedule.RemainingSeconds(now, target);
        return new ShutdownState(
            ShutdownSchedule.PhaseOf(remaining, settings.WarnMinutes), target, remaining, _simulationTarget is not null);
    }

    private void Arm(DateTime now, ShutdownSettings s)
    {
        // 예약에 영향을 주는 값이 바뀐 경우에만 다시 계산해, 다른 설정 변경이 미루기/취소를 지우지 않게 한다.
        var key = $"{s.IsEnabled}|{s.Mode}|{s.Time}|{string.Join(',', s.Days)}|{s.TargetAt:O}|{s.WarnMinutes}";
        if (key == _armedKey) return;

        _armedKey = key;
        _simulationTarget = null;
        _fired.Clear();
        _target = ShutdownSchedule.NextTarget(now, s);

        // 확정 시각이 이미 지난 once/timer는 되살아나지 않게 끈다.
        if (_target is null && s.IsEnabled && s.Mode != ShutdownMode.Daily) _disableReservation();
    }

    private void Finish(DateTime now, ShutdownSettings settings)
    {
        _fired.Clear();
        if (_simulationTarget is not null)
        {
            _simulationTarget = null;
            return;
        }

        if (settings.Mode == ShutdownMode.Daily && _target is { } done)
        {
            _target = ShutdownSchedule.NextTarget(done > now ? done : now, settings);
            return;
        }

        _target = null;
        _disableReservation();
    }

    private void Execute(DateTime now, ShutdownSettings settings)
    {
        var effective = _simulationTarget is null ? settings : settings with { IsDryRun = true };

        // 먼저 다음 회차로 넘겨 두면 재진입하거나 재부팅해도 같은 예약이 다시 실행되지 않는다.
        Finish(now, settings);
        Executing?.Invoke();
        if (!_selectExecutor(effective).Execute(effective.IsForce)) ExecutionFailed?.Invoke();
    }
}

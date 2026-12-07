using System;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Models;
using GameClock.Views;

namespace GameClock.Services;

/// <summary>스케줄러를 타이머로 구동하고 알림창·효과음·시계·트레이·단축키에 연결한다.</summary>
public sealed class ShutdownCoordinator : IDisposable
{
    private static readonly TimeSpan SimulationDuration = TimeSpan.FromSeconds(125);

    private readonly ConfigService _config;
    private readonly ClockController _controller;
    private readonly TrayIconService _tray;
    private readonly bool _isSandbox;
    private readonly ShutdownScheduler _scheduler;
    private readonly AlertSoundPlayer _sound = AlertSoundPlayer.CreateReal();
    private readonly HotkeyService _snoozeKey = new(0x6B6C, 'S');
    private readonly HotkeyService _cancelKey = new(0x6B6D, 'C');
    private readonly DispatcherTimer _timer;
    private AlertWindow? _alert;
    private bool _areHotkeysWanted;

    public ShutdownCoordinator(ConfigService config, ClockController controller, TrayIconService tray, AppPaths paths)
    {
        _config = config;
        _controller = controller;
        _tray = tray;
        _isSandbox = paths.IsSandbox;

        var system = SystemShutdownExecutor.CreateReal();
        var dryRun = new DryRunExecutor(OnDryRun);
        _scheduler = new ShutdownScheduler(
            () => DateTime.Now,
            () => _config.Current.Shutdown,
            settings => ShutdownExecutors.Select(settings, paths.IsSandbox, system, dryRun),
            DisableReservation);

        _scheduler.AlertRaised += OnAlert;
        _scheduler.Executing += _config.SaveNow;
        _scheduler.ExecutionFailed += () => _tray.ShowBalloon("Windows 종료에 실패했습니다. error.log를 확인해 주세요.");
        _tray.CancelShutdownRequested += Cancel;
        _tray.SnoozeShutdownRequested += Snooze;
        _snoozeKey.Pressed += Snooze;
        _cancelKey.Pressed += Cancel;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += (_, _) => Update();
    }

    public ShutdownState State => _scheduler.State;

    public void Start()
    {
        Update();
        _timer.Start();
    }

    public void Cancel()
    {
        var isDone = _scheduler.Cancel();
        if (isDone) CloseAlert();
        Publish();
        if (isDone) _tray.ShowBalloon("이번 종료를 취소했습니다.");
        else if (State.Target is not null) _tray.ShowBalloon("취소가 허용되지 않은 예약입니다.");
    }

    public void Snooze()
    {
        var wasSimulation = State.IsSimulation;
        var isDone = _scheduler.Snooze();
        if (isDone) CloseAlert();
        Publish();
        if (isDone) _tray.ShowBalloon($"종료를 미뤘습니다. {State.Target:HH:mm}에 종료합니다.");
        else if (wasSimulation) _tray.ShowBalloon("실제 종료 예약이 가까워 시뮬레이션은 더 미룰 수 없습니다.");
        else if (State.Target is not null) _tray.ShowBalloon("미루기가 허용되지 않은 예약입니다.");
    }

    /// <summary>2분 5초짜리 드라이런 연습. 실제 종료 예약이 가까우면 false.</summary>
    public bool StartSimulation()
    {
        var isStarted = _scheduler.StartSimulation(SimulationDuration);
        if (isStarted) Update();
        return isStarted;
    }

    public void PreviewSound(SoundSpec sound, int volume) => _sound.Play(sound, volume);

    public void Dispose()
    {
        _timer.Stop();
        CloseAlert();
        _snoozeKey.Dispose();
        _cancelKey.Dispose();
    }

    private void Update()
    {
        _scheduler.Tick();
        Publish();
    }

    private void Publish()
    {
        var settings = _config.Current.Shutdown;
        var state = _scheduler.State;
        var canCancel = state.Target is not null && (state.IsSimulation || settings.IsCancelAllowed);

        _controller.SetShutdownOverride(ShutdownDisplay.Override(state, settings));
        _tray.SetShutdownStatus(ShutdownDisplay.StatusText(state, DateTime.Now), canCancel, settings.SnoozeMinutes);
        SetHotkeys(canCancel);
    }

    // 예약이 있을 때만 단축키를 점유한다.
    private void SetHotkeys(bool isWanted)
    {
        if (isWanted == _areHotkeysWanted) return;
        _areHotkeysWanted = isWanted;

        var isSnoozeApplied = _snoozeKey.SetEnabled(isWanted);
        var isCancelApplied = _cancelKey.SetEnabled(isWanted);
        if (!isSnoozeApplied || !isCancelApplied)
            _tray.ShowBalloon("Ctrl+Alt+S/C 단축키를 등록하지 못했습니다. 트레이 메뉴로 미루기/취소할 수 있습니다.");
    }

    private void OnAlert(ShutdownAlert alert)
    {
        var settings = _config.Current.Shutdown;
        var hint = ShutdownDisplay.AlertHint(settings, _scheduler.State.IsSimulation, _isSandbox);

        CloseAlert();
        _alert = new AlertWindow(
            ShutdownSchedule.AlertMessage(alert.RemainingSeconds), hint,
            ShutdownDisplay.AlertDurationSeconds(alert.Kind, settings.AlertSeconds));
        _alert.ShowOn(_controller.ActiveMonitor);
        _sound.Play(ShutdownDisplay.SoundFor(settings.Sounds, alert.Kind), settings.Volume);
    }

    private void CloseAlert()
    {
        _alert?.Close();
        _alert = null;
    }

    private void DisableReservation()
    {
        _config.Update(c => c with { Shutdown = c.Shutdown with { IsEnabled = false } });
        _config.SaveNow();
    }

    private void OnDryRun(string message)
    {
        ErrorLog.Write(message);
        _tray.ShowBalloon(message);
    }
}

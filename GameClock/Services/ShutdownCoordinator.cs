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
    private readonly HotkeyManager _hotkeys;
    private readonly DispatcherTimer _timer;
    private AlertWindow? _alert;
    private ChoiceWindow? _prompt;
    private DateTime? _promptTarget;
    private bool _areHotkeysWanted;

    public ShutdownCoordinator(
        ConfigService config, ClockController controller, TrayIconService tray, AppPaths paths, HotkeyManager hotkeys)
    {
        _hotkeys = hotkeys;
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
        _scheduler.FinalSecond += _ => PlayFinalSecond();
        _scheduler.Executing += _config.SaveNow;
        _scheduler.ExecutionFailed += () => _tray.ShowBalloon("Windows 종료에 실패했습니다. error.log를 확인해 주세요.");
        _tray.CancelShutdownRequested += Cancel;
        _tray.SnoozeShutdownRequested += Snooze;
        _hotkeys.Pressed += OnHotkey;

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
        var result = _scheduler.TrySnooze();
        if (result == SnoozeResult.Done) CloseAlert();
        Publish();

        switch (result)
        {
            case SnoozeResult.Done:
                _tray.ShowBalloon($"종료를 미뤘습니다. {State.Target:HH:mm}에 종료합니다.");
                break;
            case SnoozeResult.TooEarly:
                Notice("종료 시간이 5분 남았을 때부터 사용 가능합니다.");
                break;
            case SnoozeResult.NearReservation:
                _tray.ShowBalloon("실제 종료 예약이 가까워 시뮬레이션은 더 미룰 수 없습니다.");
                break;
            case SnoozeResult.NotAllowed:
                _tray.ShowBalloon("미루기가 허용되지 않은 예약입니다.");
                break;
        }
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
        _hotkeys.Pressed -= OnHotkey;
        CloseAlert();
        _prompt?.Close();
    }

    private void OnHotkey(HotkeyAction action)
    {
        if (action == HotkeyAction.Snooze) Snooze();
        else if (action == HotkeyAction.Cancel) AskCancel();
    }

    // 팝업이 떠 있어도 타이머는 계속 돌며, 0초가 되면 답과 무관하게 실행된다.
    private void AskCancel()
    {
        if (_prompt is not null)
        {
            _prompt.Activate();
            return;
        }

        if (!ShutdownDisplay.IsInProgress(State, _config.Current.Shutdown))
        {
            Notice("지금 취소할 진행 중인 종료 예약이 없습니다.");
            return;
        }

        var target = State.Target;
        _promptTarget = target;
        _prompt = new ChoiceWindow("종료 예약을 취소하시겠습니까?", new[] { "예", "아니오" }, defaultIndex: 0, escapeIndex: 1);
        _prompt.Closed += (_, _) => _prompt = null;
        _prompt.Chosen += index =>
        {
            // 답하기 전에 그 회차가 이미 끝났다면 다음 예약을 취소하지 않는다.
            if (index == 0 && State.Target == target) Cancel();
        };
        _prompt.ShowOn(_controller.ActiveMonitor);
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
        _tray.SetShutdownStatus(ShutdownDisplay.StatusText(state, DateTime.Now), canCancel, settings.SnoozeMinutes, _config.Current.Hotkeys);
        SetHotkeys(canCancel);
        if (_prompt is not null && state.Target != _promptTarget) _prompt.Close();
    }

    // 예약이 있을 때만 단축키를 점유한다.
    private void SetHotkeys(bool isWanted)
    {
        if (isWanted == _areHotkeysWanted) return;
        _areHotkeysWanted = isWanted;

        var isSnoozeApplied = _hotkeys.SetWanted(HotkeyAction.Snooze, isWanted);
        var isCancelApplied = _hotkeys.SetWanted(HotkeyAction.Cancel, isWanted);
        if (!isSnoozeApplied || !isCancelApplied)
            _tray.ShowBalloon("미루기/취소 단축키를 등록하지 못했습니다. 트레이 메뉴를 쓰거나 설정의 단축키 탭에서 바꿔 주세요.");
    }

    private void OnAlert(ShutdownAlert alert)
    {
        var settings = _config.Current.Shutdown;
        var hint = ShutdownDisplay.AlertHint(
            settings, _scheduler.State.IsSimulation, _isSandbox, _config.Current.Hotkeys);

        ShowAlert(ShutdownSchedule.AlertMessage(alert.RemainingSeconds), hint,
            ShutdownDisplay.AlertDurationSeconds(alert.Kind, settings.AlertSeconds));

        // 10초 알림의 소리는 매초 효과음(PlayFinalSecond)이 대신한다.
        if (alert.Kind != AlertKind.Sec10)
            _sound.Play(ShutdownDisplay.SoundFor(settings.Sounds, alert.Kind), settings.Volume);
    }

    private void PlayFinalSecond()
    {
        var settings = _config.Current.Shutdown;
        _sound.Play(settings.Sounds.Sec10, settings.Volume);
    }

    private void Notice(string message) => ShowAlert(message, "", _config.Current.Shutdown.AlertSeconds);

    private void ShowAlert(string message, string hint, int seconds)
    {
        CloseAlert();
        _alert = new AlertWindow(message, hint, seconds);
        _alert.ShowOn(_controller.ActiveMonitor);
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

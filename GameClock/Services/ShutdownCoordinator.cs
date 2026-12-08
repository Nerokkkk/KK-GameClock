using System;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Models;
using GameClock.Views;

namespace GameClock.Services;

/// <summary>종료 예약과 카운트다운을 타이머로 구동하고 알림창·효과음·시계·트레이·단축키에 연결한다.</summary>
public sealed partial class ShutdownCoordinator : IDisposable
{
    private static readonly TimeSpan SimulationDuration = TimeSpan.FromSeconds(125);
    private const string TooEarlyMessage = "종료 시간이 5분 남았을 때부터 사용 가능합니다.";

    private readonly ConfigService _config;
    private readonly ClockController _controller;
    private readonly TrayIconService _tray;
    private readonly bool _isSandbox;
    private readonly ScheduleHub _hub;
    private readonly AlertSoundPlayer _sound = AlertSoundPlayer.CreateReal();
    private readonly HotkeyManager _hotkeys;
    private readonly ITickTickClient _tickTick;
    private readonly TaskRecorder _recorder;
    private readonly DispatcherTimer _timer;
    private bool _areHotkeysWanted;

    public ShutdownCoordinator(
        ConfigService config, ClockController controller, TrayIconService tray, AppPaths paths, HotkeyManager hotkeys,
        ITickTickClient tickTick)
    {
        _hotkeys = hotkeys;
        _tickTick = tickTick;
        _recorder = new TaskRecorder(tickTick);
        _config = config;
        _controller = controller;
        _tray = tray;
        _isSandbox = paths.IsSandbox;

        var system = SystemShutdownExecutor.CreateReal();
        var dryRun = new DryRunExecutor(OnDryRun);
        _hub = new ScheduleHub(
            () => DateTime.Now,
            () => _config.Current.Shutdown,
            () => _config.Current.Countdown,
            settings => ShutdownExecutors.Select(settings, paths.IsSandbox, system, dryRun),
            DisableReservation,
            DisableCountdown);

        Subscribe();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += (_, _) => Update();
    }

    public ShutdownState State => _hub.Shutdown.State;

    /// <summary>설정창에 보일 카운트다운 상태. 없으면 null.</summary>
    public string? CountdownStatus => _hub.Countdown.StatusText(DateTime.Now);

    public void Start()
    {
        Update();
        _timer.Start();
    }

    public void Cancel()
    {
        var isDone = _hub.Shutdown.Cancel();
        if (isDone) CloseAlert();
        Publish();
        if (isDone) _tray.ShowBalloon("이번 종료를 취소했습니다.");
        else if (State.Target is not null) _tray.ShowBalloon("취소가 허용되지 않은 예약입니다.");
    }

    public void StopCountdown()
    {
        // 할일 카운트다운은 기록할지 먼저 묻는다.
        if (_hub.Session is not null)
        {
            AskTaskStop();
            return;
        }

        var isDone = _hub.Countdown.Stop();
        if (isDone) CloseCountdownAlert();
        Publish();
        if (isDone) _tray.ShowBalloon("카운트다운을 정지했습니다.");
    }

    /// <summary>카운트다운 설정을 새로 저장했을 때: 지난 초과 표시를 지우고 바로 반영한다.</summary>
    public void ResetCountdown()
    {
        _hub.ResetCountdown();
        CloseCountdownAlert();
        Update();
    }

    public void Snooze() => ReportShutdownSnooze(_hub.Shutdown.TrySnooze());

    public void SnoozeCountdown()
    {
        if (!_hub.Countdown.IsOvertime) ReportCountdownSnooze(_hub.SnoozeCountdown());
    }

    /// <summary>2분 5초짜리 드라이런 연습. 실제 종료 예약이 가까우면 false.</summary>
    public bool StartSimulation()
    {
        var isStarted = _hub.Shutdown.StartSimulation(SimulationDuration);
        if (isStarted) Update();
        return isStarted;
    }

    public void PreviewSound(SoundSpec sound, int volume) => _sound.Play(sound, volume);

    public void Dispose()
    {
        _timer.Stop();
        _hotkeys.Pressed -= OnHotkey;
        CloseAlert();
        CloseCountdownAlert();
        CloseFinishAlert();
        _prompt?.Close();
        CloseTaskWindows();
    }

    private void Subscribe()
    {
        _hub.Shutdown.AlertRaised += OnAlert;
        _hub.Shutdown.FinalSecond += _ => PlayFinalSecond(_config.Current.Shutdown);
        _hub.Shutdown.Executing += _config.SaveNow;
        _hub.Shutdown.ExecutionFailed += () => _tray.ShowBalloon("Windows 종료에 실패했습니다. error.log를 확인해 주세요.");
        _hub.CountdownAlert += OnCountdownAlert;
        _hub.CountdownFinalSecond += _ => PlayFinalSecond(_config.Current.Countdown);
        _hub.CountdownFinished += OnCountdownFinished;
        _hub.CountdownPreempted += OnCountdownPreempted;
        _hub.TaskFinished += OnTaskFinished;
        _hub.TaskPreempted += OnTaskPreempted;
        _tray.CancelShutdownRequested += Cancel;
        _tray.SnoozeShutdownRequested += Snooze;
        _tray.StopCountdownRequested += StopCountdown;
        _tray.SnoozeCountdownRequested += SnoozeCountdown;
        _hotkeys.Pressed += OnHotkey;
    }

    private void OnHotkey(HotkeyAction action)
    {
        if (action == HotkeyAction.Snooze) SnoozeShared();
        else if (action == HotkeyAction.Cancel) AskCancel();
        else if (action == HotkeyAction.TaskCountdown) OpenTaskPicker();
    }

    // 공용 미루기 단축키: 남은 시간이 5분 미만인 쪽에 적용한다(둘 다면 종료 예약).
    private void SnoozeShared()
    {
        var snooze = _hub.TrySnooze();
        if (snooze.Target == SnoozeTarget.Countdown) ReportCountdownSnooze(snooze.Result);
        else ReportShutdownSnooze(snooze.Result);
    }

    private void ReportShutdownSnooze(SnoozeResult result)
    {
        if (result == SnoozeResult.Done) CloseAlert();
        Publish();

        switch (result)
        {
            case SnoozeResult.Done:
                _tray.ShowBalloon($"종료를 미뤘습니다. {State.Target:HH:mm}에 종료합니다.");
                break;
            case SnoozeResult.TooEarly:
                Notice(TooEarlyMessage);
                break;
            case SnoozeResult.NearReservation:
                _tray.ShowBalloon("실제 종료 예약이 가까워 시뮬레이션은 더 미룰 수 없습니다.");
                break;
            case SnoozeResult.NotAllowed:
                _tray.ShowBalloon("미루기가 허용되지 않은 예약입니다.");
                break;
        }
    }

    private void ReportCountdownSnooze(SnoozeResult result)
    {
        if (result == SnoozeResult.Done) CloseCountdownAlert();
        Publish();

        if (result == SnoozeResult.Done)
            _tray.ShowBalloon($"카운트다운을 미뤘습니다. {_hub.Countdown.State.Target:HH:mm}에 끝납니다.");
        else if (result == SnoozeResult.TooEarly)
            Notice(TooEarlyMessage);
    }

    private void Update()
    {
        _hub.Tick();
        Publish();
    }

    private void Publish()
    {
        var config = _config.Current;
        var state = _hub.Shutdown.State;
        var now = DateTime.Now;

        _controller.SetScheduleDisplay(_hub.Display());
        _tray.SetShutdownStatus(
            ShutdownDisplay.StatusText(state, now), state.Target is not null && _hub.IsShutdownCancellable,
            config.Shutdown.SnoozeMinutes, config.Hotkeys);
        _tray.SetCountdownStatus(
            _hub.Countdown.StatusText(now), !_hub.Countdown.IsOvertime, config.Countdown.SnoozeMinutes, config.Hotkeys);
        SetHotkeys(_hub.WantsHotkeys);
        SyncFinishAlert();
        CloseStalePrompt();
        CloseStaleStopDialog();
    }

    // 취소할 것이 있을 때만 단축키를 점유한다.
    private void SetHotkeys(bool isWanted)
    {
        if (isWanted == _areHotkeysWanted) return;
        _areHotkeysWanted = isWanted;

        var isSnoozeApplied = _hotkeys.SetWanted(HotkeyAction.Snooze, isWanted);
        var isCancelApplied = _hotkeys.SetWanted(HotkeyAction.Cancel, isWanted);
        if (!isSnoozeApplied || !isCancelApplied)
            _tray.ShowBalloon("미루기/취소 단축키를 등록하지 못했습니다. 트레이 메뉴를 쓰거나 설정의 단축키 탭에서 바꿔 주세요.");
    }

    private void DisableReservation()
    {
        _config.Update(c => c with { Shutdown = c.Shutdown with { IsEnabled = false } });
        _config.SaveNow();
    }

    private void DisableCountdown()
    {
        _config.Update(c => c with { Countdown = c.Countdown with { IsEnabled = false } });
        _config.SaveNow();
    }

    private void OnDryRun(string message)
    {
        ErrorLog.Write(message);
        _tray.ShowBalloon(message);
    }
}

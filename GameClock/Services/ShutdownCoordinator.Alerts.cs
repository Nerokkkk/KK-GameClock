using GameClock.Core;
using GameClock.Models;
using GameClock.Views;

namespace GameClock.Services;

// 알림창과 효과음. 카운트다운 알림은 종료 알림을 밀어내지 않도록 아래쪽 자리를 따로 쓴다.
public sealed partial class ShutdownCoordinator
{
    private const int CountdownAlertTopPercent = 28;
    private const string FinishMessage = "시간이 됐습니다";
    private const string PreemptMessage = "종료 예약이 실행되어 기존 카운트다운을 종료합니다.";

    private AlertWindow? _alert;
    private AlertWindow? _countdownAlert;
    private AlertWindow? _finishAlert;

    private void OnAlert(ShutdownAlert alert)
    {
        var settings = _config.Current.Shutdown;
        var hint = ShutdownDisplay.AlertHint(
            settings, _hub.Shutdown.State.IsSimulation, _isSandbox, _config.Current.Hotkeys);

        ShowAlert(ShutdownSchedule.AlertMessage(alert.RemainingSeconds), hint,
            ShutdownDisplay.AlertDurationSeconds(alert.Kind, settings.AlertSeconds));
        PlayAlert(settings, alert.Kind);
    }

    private void OnCountdownAlert(ShutdownAlert alert)
    {
        var settings = _config.Current.Countdown;
        ShowCountdownAlert(
            ShutdownDisplay.CountdownMessage(alert.RemainingSeconds),
            ShutdownDisplay.CountdownHint(settings, _config.Current.Hotkeys),
            ShutdownDisplay.AlertDurationSeconds(alert.Kind, settings.AlertSeconds));
        PlayAlert(settings, alert.Kind);
    }

    // 종료 효과음은 0초에 한 번만. 깜빡이는 알림창은 SyncFinishAlert가 정지할 때까지 유지한다.
    private void OnCountdownFinished()
    {
        var settings = _config.Current.Countdown;
        CloseCountdownAlert();
        _sound.Play(settings.FinishSound, settings.Volume);
    }

    private void OnCountdownPreempted()
    {
        CloseFinishAlert();
        ShowCountdownAlert(PreemptMessage, "", _config.Current.Shutdown.AlertSeconds);
    }

    private void SyncFinishAlert()
    {
        if (!_hub.Countdown.IsOvertime)
        {
            CloseFinishAlert();
            return;
        }

        if (_finishAlert is not null) return;

        _finishAlert = new AlertWindow(FinishMessage, $"{_config.Current.Hotkeys.Cancel} 정지", seconds: null, isBlinking: true);
        _finishAlert.ShowOn(_controller.ActiveMonitor, CountdownAlertTopPercent);
    }

    // 10초 알림의 소리는 매초 효과음(PlayFinalSecond)이 대신한다.
    private void PlayAlert(ShutdownSettings settings, AlertKind kind)
    {
        if (kind != AlertKind.Sec10) _sound.Play(ShutdownDisplay.SoundFor(settings.Sounds, kind), settings.Volume);
    }

    private void PlayFinalSecond(ShutdownSettings settings) => _sound.Play(settings.Sounds.Sec10, settings.Volume);

    private void Notice(string message) => ShowAlert(message, "", _config.Current.Shutdown.AlertSeconds);

    private void ShowAlert(string message, string hint, int seconds)
    {
        CloseAlert();
        _alert = new AlertWindow(message, hint, seconds);
        _alert.ShowOn(_controller.ActiveMonitor);
    }

    private void ShowCountdownAlert(string message, string hint, int seconds)
    {
        CloseCountdownAlert();
        _countdownAlert = new AlertWindow(message, hint, seconds);
        _countdownAlert.ShowOn(_controller.ActiveMonitor, CountdownAlertTopPercent);
    }

    private void CloseAlert()
    {
        _alert?.Close();
        _alert = null;
    }

    private void CloseCountdownAlert()
    {
        _countdownAlert?.Close();
        _countdownAlert = null;
    }

    private void CloseFinishAlert()
    {
        _finishAlert?.Close();
        _finishAlert = null;
    }
}

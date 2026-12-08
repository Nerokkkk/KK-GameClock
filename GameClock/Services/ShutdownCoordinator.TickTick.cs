using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using GameClock.Core;
using GameClock.Views;

namespace GameClock.Services;

// TickTick 할일 카운트다운: 선택창, 교체 확인, 정지 알림, 기록.
public sealed partial class ShutdownCoordinator
{
    private const string ShutdownBusyMessage = "종료 예약이 진행 중이라 시작할 수 없습니다";

    private TickTickPickerWindow? _picker;
    private ChoiceWindow? _replacePrompt;
    private TaskStopDialogs? _stopDialogs;
    private int _stopNumber;

    // 종료 예약에 밀려난 할일의 알림창. 카운트다운은 이미 끝났으므로 따로 둔다.
    private TaskStopDialogs? _preemptDialogs;

    public bool HasTaskCountdown => _hub.Session is not null;

    private void OpenTaskPicker()
    {
        if (_hub.IsShutdownDominant)
        {
            Notice(ShutdownBusyMessage);
            return;
        }

        if (_picker is not null)
        {
            _picker.Activate();
            return;
        }

        _picker = new TickTickPickerWindow(
            LoadTodayTasksAsync,
            () => OverdueTasks.LoadAsync(_tickTick, DateTime.Now, TimeZoneInfo.Local),
            _config.Current.ShowOverdueTasks);
        _picker.OverdueToggled += isOn => _config.Update(c => c with { ShowOverdueTasks = isOn });
        _picker.Closed += (_, _) => _picker = null;
        _picker.StartRequested += RequestTaskStart;
        _picker.ShowOn(_controller.ActiveMonitor);
    }

    private async Task<IReadOnlyList<TimedTask>> LoadTodayTasksAsync()
    {
        var (from, to) = TodayTasks.QueryRange(DateTime.Now, TimeZoneInfo.Local);
        var tasks = await _tickTick.GetUndoneTasksAsync(from, to);
        return TodayTasks.Select(tasks, DateTime.Now, TimeZoneInfo.Local);
    }

    private void RequestTaskStart(TimedTask task)
    {
        // 선택창이나 확인창이 열린 사이에 우선 구간이 됐을 수 있으므로 시작하기 전에 다시 본다.
        if (_hub.CheckTaskStart(task) != TaskStartCheck.NeedsConfirm)
        {
            StartTaskCountdown(task);
            return;
        }

        _replacePrompt?.Close();
        var prompt = new ChoiceWindow("진행 중인 카운트다운을 바꾸시겠습니까?", new[] { "예", "아니오" }, 0, 1);
        prompt.Closed += (_, _) => { if (_replacePrompt == prompt) _replacePrompt = null; };
        prompt.Chosen += index =>
        {
            if (index != 0) return;

            // 진행 중인 것이 할일이면 그 시간을 먼저 정리한다. 거기서 취소하면 바꾸지 않는다.
            if (_hub.Session is not null) AskTaskStop(() => StartTaskCountdown(task));
            else StartTaskCountdown(task);
        };
        _replacePrompt = prompt;
        prompt.ShowOn(_controller.ActiveMonitor);
    }

    private void StartTaskCountdown(TimedTask task)
    {
        CloseCountdownAlert(); // 시작하면서 뜨는 사전 알림을 닫지 않도록 먼저 닫는다.
        if (!_hub.StartTask(task))
        {
            Notice(_hub.CheckTaskStart(task) == TaskStartCheck.ShutdownDominant
                ? ShutdownBusyMessage
                : "이미 끝 시각이 지났습니다.");
            return;
        }

        Publish();
        _tray.ShowBalloon(task.IsOverdue
            ? $"'{task.Title}' 카운트다운을 시작했습니다. 지금부터 초과 시간을 셉니다."
            : $"'{task.Title}' 카운트다운을 시작했습니다. {task.End:HH:mm}에 끝납니다.");
    }

    /// <param name="then">할일 카운트다운을 정지한 뒤에 할 일.</param>
    private void AskTaskStop(Action? then = null)
    {
        if (_hub.Session is not { } session) return;

        if (_stopDialogs is { IsOpen: true })
        {
            if (then is null)
            {
                _stopDialogs.Activate();
                return;
            }

            _stopDialogs.Close();
        }

        _stopDialogs = new TaskStopDialogs(() => _controller.ActiveMonitor, "취소");
        _stopNumber = session.Number;
        TaskStopFlow.Ask(_stopDialogs, session, () => DateTime.Now,
            decision => ConfirmStop(session.Number, decision, then));
    }

    private async void ConfirmStop(int number, TaskStopDecision decision, Action? then)
    {
        CloseCountdownAlert();
        var recording = _recorder.StopAsync(_hub, number, decision); // 카운트다운은 여기서 바로 멈춘다.
        Publish();
        then?.Invoke();
        if (await recording is { } report) Report(report);
    }

    private void OnTaskFinished(TaskSession session) => AskTaskStop();

    private void OnTaskPreempted(TaskSession session)
    {
        var stoppedAt = DateTime.Now;
        _stopDialogs?.Close();
        _preemptDialogs?.Close();
        _preemptDialogs = new TaskStopDialogs(() => _controller.ActiveMonitor, "기록 안 함");
        TaskStopFlow.Ask(_preemptDialogs, session, () => stoppedAt,
            async decision => Report(await _recorder.RecordAsync(session, decision)));
    }

    private void Report(RecordReport report)
    {
        if (report.HasFailure) Notice(report.Message);
        else _tray.ShowBalloon(report.Message);
    }

    private void CloseStaleStopDialog()
    {
        if (_stopDialogs is { IsOpen: true } && _hub.Session?.Number != _stopNumber) _stopDialogs.Close();
    }

    private void CloseTaskWindows()
    {
        _picker?.Close();
        _replacePrompt?.Close();
        _stopDialogs?.Close();
        _preemptDialogs?.Close();
    }
}

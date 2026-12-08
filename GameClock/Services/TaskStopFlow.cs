using System;

using GameClock.Core;

namespace GameClock.Services;

/// <summary>첫 번째 정지 알림창의 답.</summary>
public enum TaskStopChoice { Complete, RecordOnly, Cancel }

/// <summary>두 번째 알림창의 답.</summary>
public enum FocusConfirm { Edit, Record, Cancel }

/// <summary>확정한 정지. EditedMinutes가 null이면 측정한 시간으로 기록한다.</summary>
public sealed record TaskStopDecision(bool IsComplete, DateTime StoppedAt, int? EditedMinutes);

/// <summary>알림창 셋. 답은 나중에 올 수 있다. 테스트에서는 가짜를 쓴다.</summary>
public interface ITaskStopDialogs
{
    /// <param name="message">열려 있는 동안 다시 불러 총 집중시간을 갱신한다.</param>
    void AskAction(Func<string> message, Action<TaskStopChoice> answer);

    void AskFocus(string message, Action<FocusConfirm> answer);

    /// <param name="answer">입력창에서 취소하면 null.</param>
    void AskMinutes(string message, int minutes, Action<int?> answer);
}

/// <summary>정지 알림 2단계. 마지막에 기록을 확정했을 때만 confirmed를 부른다.</summary>
public static class TaskStopFlow
{
    public static void Ask(
        ITaskStopDialogs dialogs, TaskSession session, Func<DateTime> clock, Action<TaskStopDecision> confirmed)
        => dialogs.AskAction(() => Message(session, clock()), choice =>
        {
            if (choice == TaskStopChoice.Cancel) return;

            // 여기서 고른 순간이 정지 시각이다. 이후 알림창에서 머문 시간은 세지 않는다.
            var stoppedAt = clock();
            var message = Message(session, stoppedAt);
            var isComplete = choice == TaskStopChoice.Complete;
            dialogs.AskFocus(message, confirm =>
            {
                if (confirm == FocusConfirm.Record)
                    confirmed(new TaskStopDecision(isComplete, stoppedAt, null));
                else if (confirm == FocusConfirm.Edit)
                    dialogs.AskMinutes(message, FocusRules.DefaultMinutes(session.StartedAt, stoppedAt), minutes =>
                    {
                        if (minutes is { } edited) confirmed(new TaskStopDecision(isComplete, stoppedAt, edited));
                    });
            });
        });

    private static string Message(TaskSession session, DateTime now)
        => $"{session.Task.Title}\n총 집중시간 {TaskText.Total(now - session.StartedAt)}";
}

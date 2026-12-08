using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using GameClock.Core;

namespace GameClock.Services;

/// <summary>TickTick에 쓴 결과를 사용자에게 알릴 문구.</summary>
public sealed record RecordReport(string Message, bool HasFailure);

/// <summary>확정한 정지를 TickTick에 쓴다. 서버에 닿지 않은 요청만 한 번 더 보낸다.</summary>
public sealed class TaskRecorder(ITickTickClient client)
{
    /// <summary>카운트다운을 먼저 멈춘 뒤 쓰므로, 쓰기가 실패해도 정지는 된다.</summary>
    /// <returns>그 할일 카운트다운이 이미 끝났으면 null.</returns>
    public async Task<RecordReport?> StopAsync(ScheduleHub hub, int number, TaskStopDecision decision)
        => hub.StopTask(number) is { } session ? await RecordAsync(session, decision) : null;

    public async Task<RecordReport> RecordAsync(TaskSession session, TaskStopDecision decision)
    {
        var messages = new List<string>();
        var hasFailure = false;
        var span = decision.EditedMinutes is { } minutes
            ? FocusRules.Edited(decision.StoppedAt, minutes)
            : FocusRules.Plan(session.StartedAt, decision.StoppedAt);

        if (span is null)
        {
            messages.Add("1분 미만이라 집중 기록은 남기지 않았습니다.");
        }
        else if (await TryTwiceAsync(() => client.CreateFocusAsync(session.Task.Id, span.Start, span.End), "집중 기록")
                 is { } focusError)
        {
            hasFailure = true;
            messages.Add($"기록 실패: {focusError}");
        }
        else
        {
            messages.Add($"집중 기록 {TaskText.Total(span.End - span.Start)}을 남겼습니다.");
            if (span.IsTrimmed) messages.Add("12시간을 넘어 12시간으로 잘라 기록했습니다.");
        }

        if (decision.IsComplete)
        {
            var completeError = await TryTwiceAsync(
                () => client.CompleteTaskAsync(session.Task.ProjectId, session.Task.Id), "완료 처리");
            hasFailure |= completeError is not null;
            messages.Add(completeError is null ? "할일을 완료 처리했습니다." : $"완료 처리 실패: {completeError}");
        }

        return new RecordReport(string.Join(" ", messages), hasFailure);
    }

    private static async Task<string?> TryTwiceAsync(Func<Task> request, string what)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await request();
                return null;
            }
            catch (TickTickException ex)
            {
                ErrorLog.Write($"TickTick {what} 실패({attempt}회째): {ex.Message}");
                // 시간 초과나 서버의 답은 다시 보내지 않는다. 집중 기록은 보낼 때마다 새로 생긴다.
                if (attempt == 2 || !ex.IsUnsent) return ex.Message;
            }
        }
    }
}

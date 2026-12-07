using System;

using GameClock.Models;

namespace GameClock.Core;

public sealed record ShutdownFormResult(ShutdownSettings? Settings, string? Error);

/// <summary>설정 탭 입력을 저장할 설정으로 바꾼다. once/timer의 목표 시각은 저장 시점에 확정한다.</summary>
public static class ShutdownForm
{
    public const int MaxTimerMinutes = 24 * 60;

    public static ShutdownFormResult Build(ShutdownSettings draft, int timerMinutes, DateTime now)
    {
        if (!draft.IsEnabled) return new(draft with { TargetAt = null }, null);

        if (draft.Mode == ShutdownMode.Timer)
        {
            return timerMinutes is >= 1 and <= MaxTimerMinutes
                ? new(draft with { TargetAt = now.AddMinutes(timerMinutes) }, null)
                : new(null, "타이머는 1분에서 24시간 사이로 입력해 주세요.");
        }

        if (!ShutdownSchedule.TryParseTime(draft.Time, out _))
            return new(null, "시각을 HH:mm 형식(예: 23:30)으로 입력해 주세요.");

        if (draft.Mode == ShutdownMode.Daily)
        {
            return draft.Days.Count > 0
                ? new(draft with { TargetAt = null }, null)
                : new(null, "요일을 하나 이상 선택해 주세요.");
        }

        var target = ShutdownSchedule.NextTarget(now, draft with { TargetAt = null });
        return new(draft with { TargetAt = target }, null);
    }
}

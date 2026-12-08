using System;
using System.Globalization;

using GameClock.Models;

namespace GameClock.Core;

public sealed record ShutdownFormResult(ShutdownSettings? Settings, string? Error);

/// <summary>설정 탭 입력을 저장할 설정으로 바꾼다. once/timer의 목표 시각은 저장 시점에 확정한다.</summary>
public static class ShutdownForm
{
    public const int MaxTimerMinutes = 24 * 60;

    /// <summary>시간·분 칸을 합친 분. 어느 칸이든 0 이상의 정수가 아니면 null (일부만 읽어 일찍 끄지 않도록).</summary>
    public static int? ParseTimerMinutes(string hoursText, string minutesText)
    {
        if (!TryParseCount(hoursText, out var hours) || !TryParseCount(minutesText, out var minutes)) return null;

        return (int)Math.Min((long)hours * 60 + minutes, int.MaxValue);
    }

    private static bool TryParseCount(string text, out int value)
        => int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);

    public static ShutdownFormResult Build(ShutdownSettings draft, int timerMinutes, DateTime now)
    {
        if (!draft.IsEnabled) return new(draft with { TargetAt = null }, null);

        if (draft.Mode == ShutdownMode.Timer)
        {
            return timerMinutes is >= 1 and <= MaxTimerMinutes
                ? new(draft with { TargetAt = now.AddMinutes(timerMinutes) }, null)
                : new(null, "타이머는 1분에서 24시간 사이로 입력해 주세요.");
        }

        if (!ShutdownSchedule.TryNormalizeTime(draft.Time, out var time))
            return new(null, "없는 시각입니다. 23:30 또는 2330처럼 입력해 주세요.");
        draft = draft with { Time = time };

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

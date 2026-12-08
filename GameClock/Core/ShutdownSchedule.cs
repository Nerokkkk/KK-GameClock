using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using GameClock.Models;

namespace GameClock.Core;

/// <summary>예약 종료의 시각·단계·알림 계산 (순수 함수, 벽시계 기준).</summary>
public static class ShutdownSchedule
{
    /// <summary>목표 시각을 이만큼 넘겨서야 알아챈 예약은 실행하지 않는다.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);

    public const int EmphasisSeconds = 300;
    public const int CountdownSeconds = 120;
    public const int SnoozeWindowSeconds = 300;

    /// <summary>마지막 이 초부터는 매초 효과음을 낸다.</summary>
    public const int FinalSeconds = 10;

    /// <summary>now보다 뒤에 있는 다음 목표 시각. 예약이 없으면 null.</summary>
    public static DateTime? NextTarget(DateTime now, ShutdownSettings settings)
    {
        if (!settings.IsEnabled) return null;

        if (settings.Mode == ShutdownMode.Daily) return NextOccurrence(now, settings.Time, settings.Days);

        if (settings.TargetAt is { } at) return at > now ? at : null;

        // once는 확정 시각이 없으면(수동 편집) 다음 해당 시각, timer는 기준이 없으므로 예약 없음.
        return settings.Mode == ShutdownMode.Once ? NextOccurrence(now, settings.Time, ShutdownSettings.AllDays) : null;
    }

    public static bool TryParseTime(string? text, out TimeSpan time)
    {
        var isParsed = TimeOnly.TryParseExact(text?.Trim(), new[] { "H:mm", "HH:mm" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed);
        time = isParsed ? parsed.ToTimeSpan() : default;
        return isParsed;
    }

    /// <summary>시각 입력을 HH:mm으로 바꾼다. "1043"·"943"처럼 숫자만 넣어도 콜론을 넣어 준다.</summary>
    public static bool TryNormalizeTime(string? text, out string normalized)
    {
        var input = text?.Trim() ?? "";
        if (input.Length is 3 or 4 && input.All(char.IsAsciiDigit)) input = input.Insert(input.Length - 2, ":");

        var isValid = TryParseTime(input, out var time);
        normalized = isValid ? time.ToString(@"hh\:mm") : "";
        return isValid;
    }

    /// <summary>미루기는 종료까지 5분 미만 남았을 때부터 허용한다.</summary>
    public static bool CanSnooze(int remaining) => remaining < SnoozeWindowSeconds;

    public static bool IsMissed(DateTime now, DateTime target) => now - target > Grace;

    /// <summary>남은 초(올림). 화면 표시와 단계 판정이 같은 값을 쓴다.</summary>
    public static int RemainingSeconds(DateTime now, DateTime target)
    {
        var ticks = (target - now).Ticks;
        if (ticks <= 0) return 0;

        var seconds = (ticks + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond;
        return (int)Math.Min(seconds, int.MaxValue);
    }

    public static ShutdownPhase PhaseOf(int remaining, int warnMinutes)
    {
        if (remaining <= 0) return ShutdownPhase.ShuttingDown;
        if (remaining <= CountdownSeconds) return ShutdownPhase.Countdown;
        if (remaining <= EmphasisSeconds) return ShutdownPhase.Emphasis;
        return remaining <= warnMinutes * 60 ? ShutdownPhase.Warning : ShutdownPhase.Armed;
    }

    /// <summary>
    /// 새로 넘은 경계를 모두 fired에 기록하고 그중 가장 임박한 1개만 돌려준다.
    /// 절전 복귀 등으로 여러 경계를 한 번에 넘어도 알림이 쏟아지지 않는다.
    /// </summary>
    public static AlertKind? TakeDueAlert(int remaining, int warnMinutes, ISet<AlertKind> fired)
    {
        if (remaining <= 0) return null;

        var crossed = Enum.GetValues<AlertKind>()
            .Where(kind => remaining <= ThresholdSeconds(kind, warnMinutes) && !fired.Contains(kind))
            .ToList();
        foreach (var kind in crossed) fired.Add(kind);

        return crossed.Count == 0 ? null : crossed[^1];
    }

    public static string AlertMessage(int remaining)
        => remaining > 60 ? $"{(remaining + 59) / 60}분 후 종료" : $"{remaining}초 남았습니다";

    private static int ThresholdSeconds(AlertKind kind, int warnMinutes) => kind switch
    {
        AlertKind.Warn => warnMinutes * 60,
        AlertKind.TwoMin => CountdownSeconds,
        AlertKind.Sec60 => 60,
        AlertKind.Sec30 => 30,
        _ => 10,
    };

    private static DateTime? NextOccurrence(DateTime now, string timeText, IReadOnlyList<string> days)
    {
        if (!TryParseTime(timeText, out var time)) return null;

        // 오늘 포함 8일을 보면 "오늘 요일만 선택했는데 이미 지남"도 다음 주로 잡힌다.
        for (var offset = 0; offset <= 7; offset++)
        {
            var candidate = now.Date.AddDays(offset) + time;
            if (candidate > now && days.Contains(DayName(candidate.DayOfWeek), StringComparer.OrdinalIgnoreCase))
                return candidate;
        }

        return null;
    }

    private static string DayName(DayOfWeek day) => day.ToString()[..3];
}

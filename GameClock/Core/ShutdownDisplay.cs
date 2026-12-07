using System;

using GameClock.Models;
using GameClock.Services;

namespace GameClock.Core;

/// <summary>종료 임박 구간에 시계를 덮어쓰는 값. 강조 구간이므로 항상 굵게 표시한다.</summary>
/// <param name="Text">null이면 현재 시각을 그대로 표시.</param>
public sealed record ClockOverride(string? BackgroundColor, string? TextColor, string? Text, double Scale);

/// <summary>스케줄러 상태를 화면 표시 값으로 바꾼다 (순수 함수).</summary>
public static class ShutdownDisplay
{
    public static ClockOverride? Override(ShutdownState state, ShutdownSettings settings)
    {
        if (state.Phase is not (ShutdownPhase.Emphasis or ShutdownPhase.Countdown)) return null;

        var background = settings.UseColorCycle
            ? ColorCycle.BackgroundAt(ShutdownSchedule.EmphasisSeconds - state.RemainingSeconds)
            : null;
        var textColor = background is null ? null : ColorCycle.TextColorFor(background);

        if (state.Phase == ShutdownPhase.Emphasis) return new ClockOverride(background, textColor, null, 1.0);

        var text = settings.ShowSecondsSuffix ? $"{state.RemainingSeconds}초" : $"{state.RemainingSeconds}";
        return new ClockOverride(background, textColor, text, settings.CountdownScale);
    }

    public static int AlertDurationSeconds(AlertKind kind, int alertSeconds)
        => kind == AlertKind.Sec10 ? Math.Min(alertSeconds, 3) : alertSeconds;

    public static SoundSpec SoundFor(ShutdownSounds sounds, AlertKind kind) => kind switch
    {
        AlertKind.Warn => sounds.Warn,
        AlertKind.TwoMin => sounds.TwoMin,
        AlertKind.Sec60 => sounds.Sec60,
        AlertKind.Sec30 => sounds.Sec30,
        _ => sounds.Sec10,
    };

    /// <summary>트레이와 설정창에 보일 예약 상태. 예약이 없으면 null.</summary>
    public static string? StatusText(ShutdownState state, DateTime now)
    {
        if (state.Target is not { } target) return null;

        var label = state.IsSimulation ? "시뮬레이션" : "종료 예약";
        var time = target - now < TimeSpan.FromDays(1) ? target.ToString("HH:mm") : target.ToString("MM'/'dd HH:mm");
        var remaining = TimeSpan.FromSeconds(state.RemainingSeconds);
        return $"{label}: {time} (남은 {(int)remaining.TotalHours}:{remaining:mm\\:ss})";
    }
}

using System;

using GameClock.Models;
using GameClock.Services;

namespace GameClock.Core;

/// <summary>종료 임박 구간에 시계를 덮어쓰는 값.</summary>
/// <param name="Text">null이면 현재 시각을 그대로 표시.</param>
/// <param name="Position">null이면 시계 위치를 그대로 사용.</param>
public sealed record ClockOverride(
    string? BackgroundColor, string? TextColor, string? Text, double Scale,
    bool IsBold = true, OverlayPosition? Position = null);

/// <summary>스케줄러 상태를 화면 표시 값으로 바꾼다 (순수 함수).</summary>
public static class ShutdownDisplay
{
    public static ClockOverride? Override(ShutdownState state, ShutdownSettings settings)
    {
        var remaining = state.RemainingSeconds;
        if (state.Target is null || remaining <= 0) return null;

        var isEmphasis = remaining <= settings.EmphasisMinutes * 60;
        var text = OverrideText(remaining, settings);
        if (!isEmphasis && text is null) return null;

        var background = isEmphasis && settings.UseColorCycle
            ? ColorCycle.BackgroundAt(settings.EmphasisMinutes * 60 - remaining)
            : null;
        var textColor = background is null ? null : ColorCycle.TextColorFor(background);
        var scale = text is not null && remaining <= ShutdownSchedule.CountdownSeconds ? settings.CountdownScale : 1.0;
        return new ClockOverride(background, textColor, text, scale, isEmphasis, settings.Position);
    }

    private static string? OverrideText(int remaining, ShutdownSettings settings)
    {
        if (settings.ShowRemaining)
            return remaining <= settings.RemainingMinutes * 60 ? FormatRemaining(remaining) : null;

        if (remaining > ShutdownSchedule.CountdownSeconds) return null;
        return settings.ShowSecondsSuffix ? $"{remaining}초" : $"{remaining}";
    }

    /// <summary>지금 표시가 어느 단계인지. 표시가 없으면 None.</summary>
    public static DisplayStage StageOf(ShutdownState state, ShutdownSettings settings)
    {
        if (Override(state, settings) is null) return DisplayStage.None;

        var remaining = state.RemainingSeconds;
        var stage = DisplayStage.None;
        if (settings.ShowRemaining && remaining <= settings.RemainingMinutes * 60) stage |= DisplayStage.Remaining;
        if (remaining <= settings.EmphasisMinutes * 60) stage |= DisplayStage.Emphasis;
        if (remaining <= ShutdownSchedule.CountdownSeconds) stage |= DisplayStage.Countdown;
        return stage;
    }

    /// <summary>카운트다운이 끝난 뒤의 +MM:SS 표시.</summary>
    public static ClockOverride OvertimeOverride(int seconds, ShutdownSettings settings)
    {
        var background = settings.UseColorCycle ? ColorCycle.BackgroundAt(seconds) : null;
        var textColor = background is null ? null : ColorCycle.TextColorFor(background);
        return new ClockOverride(
            background, textColor, FormatOvertime(seconds), settings.CountdownScale, true, settings.Position);
    }

    public static string FormatOvertime(int seconds) => "+" + FormatRemaining(seconds);

    public static string CountdownMessage(int remaining) => remaining > 60
        ? $"카운트다운 {(remaining + 59) / 60}분 남았습니다"
        : $"카운트다운 {remaining}초 남았습니다";

    public static string CountdownHint(ShutdownSettings settings, HotkeySettings hotkeys)
        => $"{hotkeys.Snooze} {settings.SnoozeMinutes}분 미루기 · {hotkeys.Cancel} 정지";

    /// <summary>MM:SS, 1시간 이상이면 H:MM:SS.</summary>
    public static string FormatRemaining(int seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return seconds >= 3600 ? $"{(int)time.TotalHours}:{time:mm\\:ss}" : $"{time:mm\\:ss}";
    }

    /// <summary>알림이나 화면 표시 단계에 들어갔는지. 취소/정지 단축키가 묻는 대상이다.</summary>
    public static bool IsInProgress(ShutdownState state, ShutdownSettings settings)
        => state.Target is not null && state.RemainingSeconds > 0
            && (state.RemainingSeconds <= settings.WarnMinutes * 60 || Override(state, settings) is not null);

    /// <summary>알림창 아래 안내 문구. PC가 실제로 꺼지지 않는 실행은 드라이런으로 표시한다.</summary>
    public static string AlertHint(
        ShutdownSettings settings, bool isSimulation, bool isSandbox, HotkeySettings? hotkeys = null)
    {
        var bound = hotkeys ?? new HotkeySettings();
        var keys = isSimulation || settings.IsCancelAllowed
            ? $"{bound.Snooze} {settings.SnoozeMinutes}분 미루기 · {bound.Cancel} 취소"
            : "";
        return isSimulation || isSandbox || settings.IsDryRun ? $"(드라이런) {keys}".TrimEnd() : keys;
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
    public static string? StatusText(ShutdownState state, DateTime now, string name = "종료 예약")
    {
        if (state.Target is not { } target) return null;

        var label = state.IsSimulation ? "시뮬레이션" : name;
        var time = target - now < TimeSpan.FromDays(1) ? target.ToString("HH:mm") : target.ToString("MM'/'dd HH:mm");
        var remaining = TimeSpan.FromSeconds(state.RemainingSeconds);
        return $"{label}: {time} (남은 {(int)remaining.TotalHours}:{remaining:mm\\:ss})";
    }
}

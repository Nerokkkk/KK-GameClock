using System;
using System.Collections.Generic;
using System.Linq;

using GameClock.Models;

namespace GameClock.Core;

/// <summary>종료 예약 설정의 범위와 형식을 보정한다 (순수 함수, 파일 존재 확인은 주입).</summary>
public static class ShutdownNormalizer
{
    public const int MinWarnMinutes = 5;
    public const int MaxWarnMinutes = 60;
    public const int MaxEmphasisMinutes = 60;
    public const int MaxRemainingMinutes = 24 * 60;

    public static IReadOnlyList<string> SystemSoundNames { get; } =
        new[] { "Asterisk", "Beep", "Exclamation", "Hand", "Question" };

    public static ShutdownSettings Normalize(ShutdownSettings? settings, Func<string, bool> fileExists)
    {
        var source = settings ?? new ShutdownSettings();
        var hasTime = ShutdownSchedule.TryParseTime(source.Time, out var time);

        return source with
        {
            // 시각을 알 수 없으면 기본 시각으로 몰래 예약하지 않고 끈다. timer는 시각을 쓰지 않는다.
            IsEnabled = source.IsEnabled && (hasTime || source.Mode == ShutdownMode.Timer),
            Time = hasTime ? time.ToString(@"hh\:mm") : ShutdownSettings.DefaultTime,
            Mode = Enum.IsDefined(source.Mode) ? source.Mode : ShutdownMode.Daily,
            Action = Enum.IsDefined(source.Action) ? source.Action : ShutdownAction.Shutdown,
            Days = source.Days is null
                ? ShutdownSettings.AllDays
                : ShutdownSettings.AllDays.Where(d => source.Days.Contains(d, StringComparer.OrdinalIgnoreCase)).ToList(),
            WarnMinutes = Math.Clamp(source.WarnMinutes, MinWarnMinutes, MaxWarnMinutes),
            SnoozeMinutes = Math.Clamp(source.SnoozeMinutes, 1, 120),
            AlertSeconds = Math.Clamp(source.AlertSeconds, 1, 30),
            Volume = Math.Clamp(source.Volume, 0, 100),
            CountdownScale = double.IsFinite(source.CountdownScale) ? Math.Clamp(source.CountdownScale, 0.5, 4) : 1.0,
            Sounds = NormalizeSounds(source.Sounds ?? new ShutdownSounds(), fileExists),
            EmphasisMinutes = Math.Clamp(source.EmphasisMinutes, 1, MaxEmphasisMinutes),
            RemainingMinutes = Math.Clamp(source.RemainingMinutes, 1, MaxRemainingMinutes),
            Position = NormalizePosition(source.Position),
        };
    }

    /// <summary>카운트다운은 PC를 끄지 않으며 항상 정지할 수 있어야 한다.</summary>
    public static CountdownSettings NormalizeCountdown(CountdownSettings? settings, Func<string, bool> fileExists)
    {
        // with 식은 실제 형식(CountdownSettings)을 유지한다.
        var normalized = (CountdownSettings)Normalize(settings ?? new CountdownSettings(), fileExists);
        return normalized with
        {
            IsCancelAllowed = true,
            IsForce = false,
            FinishSound = Sound(normalized.FinishSound, new CountdownSettings().FinishSound, fileExists),
        };
    }

    private static OverlayPosition? NormalizePosition(OverlayPosition? position) => position is null ? null : new()
    {
        Anchor = Enum.IsDefined(position.Anchor) ? position.Anchor : new OverlayPosition().Anchor,
        OffsetX = Math.Clamp(position.OffsetX, -10000, 10000),
        OffsetY = Math.Clamp(position.OffsetY, -10000, 10000),
    };

    private static ShutdownSounds NormalizeSounds(ShutdownSounds sounds, Func<string, bool> fileExists)
    {
        var defaults = new ShutdownSounds();
        return new ShutdownSounds
        {
            Warn = Sound(sounds.Warn, defaults.Warn, fileExists),
            TwoMin = Sound(sounds.TwoMin, defaults.TwoMin, fileExists),
            Sec60 = Sound(sounds.Sec60, defaults.Sec60, fileExists),
            Sec30 = Sound(sounds.Sec30, defaults.Sec30, fileExists),
            Sec10 = Sound(sounds.Sec10, defaults.Sec10, fileExists),
        };
    }

    private static SoundSpec Sound(SoundSpec? spec, SoundSpec fallback, Func<string, bool> fileExists)
    {
        if (spec is null) return fallback;

        var isValid = spec.Kind switch
        {
            SoundKind.File => !string.IsNullOrWhiteSpace(spec.Value) && fileExists(spec.Value),
            SoundKind.System => SystemSoundNames.Contains(spec.Value),
            _ => false,
        };
        return isValid ? spec : fallback;
    }
}

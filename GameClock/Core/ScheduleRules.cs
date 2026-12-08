using System;

namespace GameClock.Core;

/// <summary>
/// 화면 표시 단계. 새 비트가 켜지면 숨겨 둔 표시를 다시 보여준다.
/// Shutdown/Timer는 어느 기능의 표시인지 구분한다.
/// </summary>
[Flags]
public enum DisplayStage
{
    None = 0, Remaining = 1, Emphasis = 2, Countdown = 4, Overtime = 8, Shutdown = 16, Timer = 32,
}

public enum CancelPromptKind { None, Shutdown, Countdown, Both }

/// <summary>취소/정지 단축키가 띄울 팝업.</summary>
public static class CancelPrompt
{
    public static CancelPromptKind Decide(bool isShutdownInProgress, bool isCountdownInProgress)
        => (isShutdownInProgress, isCountdownInProgress) switch
        {
            (true, true) => CancelPromptKind.Both,
            (true, false) => CancelPromptKind.Shutdown,
            (false, true) => CancelPromptKind.Countdown,
            _ => CancelPromptKind.None,
        };
}

public enum SnoozeTarget { None, Shutdown, Countdown, TooEarly }

/// <summary>함께 쓰는 미루기 단축키의 대상. 둘 다 5분 미만이면 종료 예약이 우선한다.</summary>
public static class SnoozeSelection
{
    /// <param name="shutdownRemaining">미룰 수 있는 종료 예약의 남은 초. 없으면 null.</param>
    /// <param name="countdownRemaining">카운트다운의 남은 초. 없거나 초과 중이면 null.</param>
    public static SnoozeTarget Choose(int? shutdownRemaining, int? countdownRemaining)
    {
        if (shutdownRemaining is { } shutdown && ShutdownSchedule.CanSnooze(shutdown)) return SnoozeTarget.Shutdown;
        if (countdownRemaining is { } countdown && ShutdownSchedule.CanSnooze(countdown)) return SnoozeTarget.Countdown;
        return shutdownRemaining is null && countdownRemaining is null ? SnoozeTarget.None : SnoozeTarget.TooEarly;
    }
}

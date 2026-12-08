using System;
using System.Collections.Generic;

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

public enum CancelAction { None, Shutdown, Countdown }

/// <summary>팝업의 문구와 버튼. Actions는 Choices와 같은 순서다.</summary>
public sealed record PromptSpec(
    string Message, IReadOnlyList<string> Choices, IReadOnlyList<CancelAction> Actions, int DefaultIndex, int EscapeIndex);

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

    public static PromptSpec? Spec(CancelPromptKind kind) => kind switch
    {
        CancelPromptKind.Shutdown => YesNo("종료 예약을 취소하시겠습니까?", CancelAction.Shutdown),
        CancelPromptKind.Countdown => YesNo("카운트 다운을 정지 하시겠습니까?", CancelAction.Countdown),
        // 셋 중 하나를 고를 때는 Enter를 무심코 눌러도 아무것도 멈추지 않게 '취소'를 기본으로 둔다.
        CancelPromptKind.Both => new PromptSpec(
            "어떤 기능의 작업을 취소/정지 하시겠습니까?",
            new[] { "종료 예약", "카운트다운", "취소" },
            new[] { CancelAction.Shutdown, CancelAction.Countdown, CancelAction.None },
            DefaultIndex: 2, EscapeIndex: 2),
        _ => null,
    };

    private static PromptSpec YesNo(string message, CancelAction yes)
        => new(message, new[] { "예", "아니오" }, new[] { yes, CancelAction.None }, DefaultIndex: 0, EscapeIndex: 1);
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

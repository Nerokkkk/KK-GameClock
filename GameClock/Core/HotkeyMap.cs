using System;
using System.Collections.Generic;

using GameClock.Models;

namespace GameClock.Core;

/// <summary>단축키로 하는 일. 종료 예약과 카운트다운이 함께 쓴다.</summary>
public enum HotkeyAction { ToggleClock, Snooze, Cancel, TaskCountdown }

/// <summary>설정 문자열과 항목 사이의 변환 (순수 함수).</summary>
public static class HotkeyMap
{
    public static string Get(HotkeySettings settings, HotkeyAction action) => action switch
    {
        HotkeyAction.ToggleClock => settings.ToggleClock,
        HotkeyAction.Snooze => settings.Snooze,
        HotkeyAction.Cancel => settings.Cancel,
        _ => settings.TaskCountdown,
    };

    public static HotkeySettings With(HotkeySettings settings, HotkeyAction action, string value) => action switch
    {
        HotkeyAction.ToggleClock => settings with { ToggleClock = value },
        HotkeyAction.Snooze => settings with { Snooze = value },
        HotkeyAction.Cancel => settings with { Cancel = value },
        _ => settings with { TaskCountdown = value },
    };

    public static HotkeyGesture GestureOf(HotkeySettings settings, HotkeyAction action)
        => Parse(Get(settings, action)) ?? Default(action);

    public static HotkeyGesture Default(HotkeyAction action) => Parse(Get(new HotkeySettings(), action))!.Value;

    /// <summary>잘못되었거나 앞 항목과 겹치는 값은 아직 쓰지 않는 기본값으로 바꾼다.</summary>
    public static HotkeySettings Normalize(HotkeySettings? settings)
    {
        var result = settings ?? new HotkeySettings();
        var used = new HashSet<HotkeyGesture>();
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            var gesture = Parse(Get(result, action)) ?? Default(action);
            if (used.Contains(gesture)) gesture = UnusedDefault(action, used);
            used.Add(gesture);
            result = With(result, action, gesture.ToString());
        }

        return result;
    }

    private static HotkeyGesture UnusedDefault(HotkeyAction preferred, ISet<HotkeyGesture> used)
    {
        var own = Default(preferred);
        if (!used.Contains(own)) return own;

        // 항목 수와 기본값 수가 같으므로 남는 기본값이 반드시 있다.
        foreach (var action in Enum.GetValues<HotkeyAction>())
            if (!used.Contains(Default(action))) return Default(action);

        return own;
    }

    private static HotkeyGesture? Parse(string? text) => HotkeyGesture.TryParse(text, out var gesture) ? gesture : null;
}

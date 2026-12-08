using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace GameClock.Core;

/// <summary>전역 단축키 조합 하나. Ctrl·Alt·Win 중 하나 이상이 반드시 있어야 한다.</summary>
public readonly record struct HotkeyGesture(ModifierKeys Modifiers, Key Key)
{
    // 표시 순서도 이 순서를 따른다.
    private static readonly (ModifierKeys Modifier, string Name)[] ModifierNames =
    {
        (ModifierKeys.Control, "Ctrl"), (ModifierKeys.Alt, "Alt"), (ModifierKeys.Shift, "Shift"), (ModifierKeys.Windows, "Win"),
    };

    private static readonly HashSet<Key> UnusableKeys = new()
    {
        Key.None, Key.Escape, Key.LeftCtrl, Key.RightCtrl, Key.LeftAlt, Key.RightAlt, Key.LeftShift, Key.RightShift,
        Key.LWin, Key.RWin, Key.System, Key.ImeProcessed, Key.DeadCharProcessed,
    };

    // Shift만 붙인 조합은 모든 프로그램의 대문자·기호 입력을 가로채므로 인정하지 않는다.
    private const ModifierKeys RequiredModifiers = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows;

    public bool IsValid => (Modifiers & RequiredModifiers) != 0 && IsUsableKey(Key);

    public static bool IsUsableKey(Key key) => !UnusableKeys.Contains(key);

    public override string ToString()
    {
        var modifiers = Modifiers;
        var names = ModifierNames.Where(m => modifiers.HasFlag(m.Modifier)).Select(m => m.Name);
        var key = Key is >= Key.D0 and <= Key.D9 ? $"{Key - Key.D0}" : Key.ToString();
        return string.Join('+', names.Append(key));
    }

    /// <summary>Ctrl·Alt·Win 중 하나 이상 + 일반 키 1개인 문자열만 받아들인다.</summary>
    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        var modifiers = ModifierKeys.None;
        Key? key = null;

        foreach (var part in (text ?? "").Split('+', StringSplitOptions.TrimEntries))
        {
            var modifier = ModifierNames.FirstOrDefault(m => m.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            if (modifier.Name is not null)
            {
                modifiers |= modifier.Modifier;
                continue;
            }

            if (key is not null || !TryParseKey(part, out var parsed)) return false;
            key = parsed;
        }

        var result = new HotkeyGesture(modifiers, key ?? Key.None);
        if (!result.IsValid) return false;

        gesture = result;
        return true;
    }

    private static bool TryParseKey(string text, out Key key)
    {
        key = Key.None;
        if (text.Length == 1 && char.IsAsciiDigit(text[0]))
        {
            key = Key.D0 + (text[0] - '0');
            return true;
        }

        // Enum.TryParse는 "44" 같은 숫자도 받으므로 이름만 허용한다.
        return text.Length > 0 && char.IsLetter(text[0]) && Enum.TryParse(text, ignoreCase: true, out key);
    }
}

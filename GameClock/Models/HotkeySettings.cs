namespace GameClock.Models;

/// <summary>config.json의 "hotkeys" 항목. "Ctrl+Alt+T" 형식의 문자열로 저장한다.</summary>
public sealed record HotkeySettings
{
    public string ToggleClock { get; init; } = "Ctrl+Alt+T";
    public string Snooze { get; init; } = "Ctrl+Alt+S";
    public string Cancel { get; init; } = "Ctrl+Alt+C";
}

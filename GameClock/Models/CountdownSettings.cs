namespace GameClock.Models;

/// <summary>
/// config.json의 "countdown" 항목. 예약 방식·표시·알림은 종료 예약과 같은 모양을 쓴다.
/// PC를 끄지 않으므로 강제 종료·드라이런 값은 쓰지 않는다.
/// </summary>
public sealed record CountdownSettings : ShutdownSettings
{
    /// <summary>0초에 한 번 내는 효과음.</summary>
    public SoundSpec FinishSound { get; init; } = new() { Value = "Asterisk" };
}

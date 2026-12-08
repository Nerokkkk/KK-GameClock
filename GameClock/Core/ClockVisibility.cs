namespace GameClock.Core;

/// <summary>
/// 숨기기 단축키의 상태 (불변). 평소 시계의 숨김과 종료 표시 중의 숨김을 따로 둬서,
/// 숨겨 둔 상태여도 종료 표시가 시작되면 다시 보이고, 그 표시도 단축키로 숨길 수 있다.
/// </summary>
public sealed record ClockVisibility(bool IsUserHidden = false, bool IsWarningActive = false, bool IsWarningHidden = false)
{
    public bool IsHidden => IsWarningActive ? IsWarningHidden : IsUserHidden;

    public ClockVisibility Toggle() => IsWarningActive
        ? this with { IsWarningHidden = !IsWarningHidden }
        : this with { IsUserHidden = !IsUserHidden };

    public ClockVisibility WithWarning(bool isActive) => isActive == IsWarningActive
        ? this
        : this with { IsWarningActive = isActive, IsWarningHidden = false };
}

namespace GameClock.Core;

/// <summary>
/// 숨기기 단축키의 상태 (불변). 평소 시계의 숨김과 종료·카운트다운 표시 중의 숨김을 따로 둔다.
/// 표시 단계가 새로 시작될 때(남은 시간 표시, 강조, 카운트다운, 초과)마다 숨겨 둔 표시가 다시 보인다.
/// </summary>
public sealed record ClockVisibility(
    bool IsUserHidden = false, DisplayStage Stage = DisplayStage.None, bool IsWarningHidden = false)
{
    public bool IsWarningActive => Stage != DisplayStage.None;

    public bool IsHidden => IsWarningActive ? IsWarningHidden : IsUserHidden;

    public ClockVisibility Toggle() => IsWarningActive
        ? this with { IsWarningHidden = !IsWarningHidden }
        : this with { IsUserHidden = !IsUserHidden };

    public ClockVisibility WithStage(DisplayStage stage)
    {
        if (stage == Stage) return this;

        var hasNewStage = stage == DisplayStage.None || (stage & ~Stage) != 0;
        return this with { Stage = stage, IsWarningHidden = !hasNewStage && IsWarningHidden };
    }

    /// <summary>단계 구분 없이 표시의 시작과 끝만 알릴 때.</summary>
    public ClockVisibility WithWarning(bool isActive)
        => WithStage(!isActive ? DisplayStage.None : IsWarningActive ? Stage : DisplayStage.Emphasis);
}

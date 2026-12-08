using System.Linq;

using GameClock.Models;

namespace GameClock.Core;

/// <summary>지금 어떤 시계 설정을 보여줄지 정한다 (순수 함수).</summary>
public static class ClockSelection
{
    /// <summary>exe에 해당하는 프로필. 빈 이름은 기본 프로필, 등록하지 않은 exe는 null.</summary>
    public static GameProfile? Find(AppConfig config, string exeName)
    {
        var normalized = ProfileNormalizer.NormalizeExe(exeName);
        return normalized.Length == 0
            ? config.DefaultProfile
            : config.Games.FirstOrDefault(g => g.ExeName == normalized);
    }

    /// <param name="foregroundExe">맨 앞 창의 exe. 알 수 없으면 null.</param>
    /// <param name="isScheduleShown">종료·카운트다운 표시 단계인지.</param>
    /// <returns>보여줄 프로필. null이면 시계를 숨긴다.</returns>
    public static GameProfile? Choose(AppConfig config, string? foregroundExe, bool isHidden, bool isScheduleShown)
    {
        if (isHidden) return null;

        var game = foregroundExe is null ? null : Find(config, foregroundExe);
        return game ?? (isScheduleShown || config.ShowClockAlways ? config.DefaultProfile : null);
    }
}

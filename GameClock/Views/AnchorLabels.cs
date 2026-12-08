using System.Collections.Generic;

using GameClock.Models;

namespace GameClock.Views;

/// <summary>기준 위치의 한글 이름. 순서는 Anchor 열거와 같다.</summary>
internal static class AnchorLabels
{
    public static IReadOnlyList<string> All { get; } = new[]
    {
        "왼쪽 위", "가운데 위", "오른쪽 위",
        "왼쪽 가운데", "정중앙", "오른쪽 가운데",
        "왼쪽 아래", "가운데 아래", "오른쪽 아래",
    };

    public static string Of(Anchor anchor) => All[(int)anchor];
}

using System;
using System.Globalization;

namespace GameClock.Core;

/// <summary>종료 임박 구간의 7색 배경 순환과 대비되는 글자색 선택 (순수 함수).</summary>
public static class ColorCycle
{
    private static readonly string[] Backgrounds =
        { "#FF0000", "#FF8000", "#FFFF00", "#00C000", "#0000FF", "#000000", "#FFFFFF" };

    /// <param name="elapsedSeconds">강조 구간에 들어온 뒤 지난 정수 초.</param>
    public static string BackgroundAt(int elapsedSeconds) => Backgrounds[Math.Max(0, elapsedSeconds) % Backgrounds.Length];

    /// <summary>#RRGGBB 배경 위에서 대비가 더 큰 글자색(검정 또는 흰색). WCAG 상대 휘도 기준.</summary>
    public static string TextColorFor(string background)
    {
        var luminance = 0.2126 * Channel(background, 1) + 0.7152 * Channel(background, 3) + 0.0722 * Channel(background, 5);
        var contrastWithBlack = (luminance + 0.05) / 0.05;
        var contrastWithWhite = 1.05 / (luminance + 0.05);
        return contrastWithBlack >= contrastWithWhite ? "#000000" : "#FFFFFF";
    }

    private static double Channel(string hex, int start)
    {
        var value = int.Parse(hex.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}

using System;
using System.Globalization;
using System.Text.RegularExpressions;

using GameClock.Models;

namespace GameClock.Core;

/// <summary>시계 문자열 생성. 요일 등은 항상 한국어(ko-KR)로 표시한다.</summary>
public static class TimeFormatter
{
    private static readonly CultureInfo Korean = CultureInfo.GetCultureInfo("ko-KR");
    private static readonly Regex HourPattern = new("H+", RegexOptions.Compiled);

    public static string Format(DateTime now, string? format, bool showSeconds, bool use24Hour)
    {
        var pattern = string.IsNullOrWhiteSpace(format) ? GameProfile.DefaultFormat : format;
        var result = TryFormat(now, ApplyOptions(pattern, showSeconds, use24Hour));
        if (result is not null) return result;

        // 사용자가 잘못된 서식을 입력한 경우 기본 서식(옵션은 그대로 적용)으로 대체한다.
        return TryFormat(now, ApplyOptions(GameProfile.DefaultFormat, showSeconds, use24Hour))
            ?? now.ToString(GameProfile.DefaultFormat, Korean);
    }

    private static string ApplyOptions(string pattern, bool showSeconds, bool use24Hour)
    {
        // 서식에 이미 초(ss)가 있으면 중복해서 붙이지 않는다.
        if (showSeconds && !pattern.Contains("ss", StringComparison.Ordinal))
            pattern = ReplaceFirst(pattern, "mm", "mm:ss");

        if (!use24Hour)
            pattern = HourPattern.Replace(pattern, match => match.Length >= 2 ? "tt hh" : "tt h", 1);

        return pattern;
    }

    private static string? TryFormat(DateTime now, string pattern)
    {
        try
        {
            return now.ToString(pattern, Korean);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string ReplaceFirst(string source, string find, string replacement)
    {
        var index = source.IndexOf(find, StringComparison.Ordinal);
        if (index < 0) return source;
        return string.Concat(source.AsSpan(0, index), replacement, source.AsSpan(index + find.Length));
    }
}

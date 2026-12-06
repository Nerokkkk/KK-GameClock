using System;
using System.IO;
using System.Text.RegularExpressions;

using GameClock.Models;

namespace GameClock.Core;

/// <summary>손상되었거나 범위를 벗어난 설정값을 안전한 값으로 보정한다 (순수 함수).</summary>
public static class ProfileNormalizer
{
    /// <summary>설정창 슬라이더 범위와 동일하게 유지한다.</summary>
    public const double MinFontSize = 8;
    public const double MaxFontSize = 200;

    private static readonly Regex HexColor = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    public static GameProfile Normalize(GameProfile profile)
    {
        var defaults = new GameProfile();
        return profile with
        {
            ExeName = NormalizeExe(profile.ExeName),
            Name = profile.Name ?? "",
            FontFamily = string.IsNullOrWhiteSpace(profile.FontFamily) ? defaults.FontFamily : profile.FontFamily,
            FontSize = Clamp(profile.FontSize, MinFontSize, MaxFontSize, defaults.FontSize),
            TextColor = Color(profile.TextColor, defaults.TextColor),
            BackgroundColor = Color(profile.BackgroundColor, defaults.BackgroundColor),
            BackgroundOpacity = Clamp(profile.BackgroundOpacity, 0, 1, defaults.BackgroundOpacity),
            OutlineColor = Color(profile.OutlineColor, defaults.OutlineColor),
            Opacity = Clamp(profile.Opacity, 0.1, 1, defaults.Opacity),
            OffsetX = Math.Clamp(profile.OffsetX, -10000, 10000),
            OffsetY = Math.Clamp(profile.OffsetY, -10000, 10000),
            Anchor = Enum.IsDefined(profile.Anchor) ? profile.Anchor : defaults.Anchor,
            Format = string.IsNullOrWhiteSpace(profile.Format) ? GameProfile.DefaultFormat : profile.Format,
        };
    }

    /// <summary>경로가 들어와도 파일명만 남기고 소문자로 통일한다.</summary>
    public static string NormalizeExe(string? exeName)
    {
        if (string.IsNullOrWhiteSpace(exeName)) return "";
        return Path.GetFileName(exeName.Trim()).ToLowerInvariant();
    }

    public static bool IsValidColor(string? value) => value is not null && HexColor.IsMatch(value);

    private static string Color(string? value, string fallback) => IsValidColor(value) ? value!.ToUpperInvariant() : fallback;

    private static double Clamp(double value, double min, double max, double fallback)
        => double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}

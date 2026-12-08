using System;
using System.Collections.Generic;

namespace GameClock.Models;

/// <summary>시계가 놓일 화면 위치(3x3). 열거 순서는 AnchorMath가 row*3+col로 사용한다.</summary>
public enum Anchor
{
    TopLeft, TopCenter, TopRight,
    MiddleLeft, MiddleCenter, MiddleRight,
    BottomLeft, BottomCenter, BottomRight,
}

/// <summary>게임(exe) 하나에 대한 시계 표시 설정.</summary>
public sealed record GameProfile
{
    public const string DefaultFormat = "yyyy.MM.dd(ddd) HH:mm";

    public string ExeName { get; init; } = "";
    public string Name { get; init; } = "";

    public string FontFamily { get; init; } = "Malgun Gothic";
    public double FontSize { get; init; } = 20;
    public bool IsBold { get; init; }
    public string TextColor { get; init; } = "#FFFFFF";

    public bool HasBackground { get; init; } = true;
    public string BackgroundColor { get; init; } = "#000000";
    public double BackgroundOpacity { get; init; } = 0.5;

    public bool HasOutline { get; init; }
    public string OutlineColor { get; init; } = "#000000";

    /// <summary>시계 전체 투명도 (0.1 ~ 1.0)</summary>
    public double Opacity { get; init; } = 1.0;

    public Anchor Anchor { get; init; } = Anchor.TopRight;
    public int OffsetX { get; init; } = 20;
    public int OffsetY { get; init; } = 12;

    public bool ShowSeconds { get; init; }
    public bool Use24Hour { get; init; } = true;
    public string Format { get; init; } = DefaultFormat;
}

/// <summary>config.json 전체.</summary>
public sealed record AppConfig
{
    public bool Autostart { get; init; }
    public bool IsHotkeyEnabled { get; init; } = true;
    public IReadOnlyList<GameProfile> Games { get; init; } = Array.Empty<GameProfile>();

    /// <summary>등록하지 않은 프로그램/바탕화면에서 쓰는 시계 설정 (종료 임박 구간, 평상시 표시).</summary>
    public GameProfile DefaultProfile { get; init; } = new() { Name = "기본(게임 외 화면)" };

    /// <summary>게임이 아닐 때도 바탕화면/일반 창 위에 기본 프로필 시계를 띄운다.</summary>
    public bool ShowClockAlways { get; init; }

    public ShutdownSettings Shutdown { get; init; } = new();

    public CountdownSettings Countdown { get; init; } = new();

    public HotkeySettings Hotkeys { get; init; } = new();

    /// <summary>TickTick 선택창의 "기한 지난 할 일" 토글.</summary>
    public bool ShowOverdueTasks { get; init; }

    /// <summary>최초 실행 시 채워 두는 기본 게임 목록(사용자가 자유롭게 삭제/수정 가능).</summary>
    public static AppConfig CreateDefault() => new()
    {
        Games = new[]
        {
            new GameProfile { ExeName = "stellaris.exe", Name = "Stellaris" },
            new GameProfile { ExeName = "cyberpunk2077.exe", Name = "Cyberpunk 2077" },
            new GameProfile { ExeName = "grim dawn.exe", Name = "Grim Dawn" },
            new GameProfile { ExeName = "warhammer3.exe", Name = "Total War: Warhammer III" },
            new GameProfile { ExeName = "warhammer2.exe", Name = "Total War: Warhammer II" },
        },
    };
}

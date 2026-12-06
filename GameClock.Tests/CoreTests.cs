using System;

using GameClock.Core;
using GameClock.Models;

using Xunit;

namespace GameClock.Tests;

public class AnchorMathTests
{
    private static readonly PxRect Monitor = new(0, 0, 1920, 1080);
    private static readonly PxSize Window = new(200, 40);

    [Fact]
    public void 우상단_앵커는_오른쪽_위에서_여백만큼_안쪽에_놓인다()
    {
        var pos = AnchorMath.ToPosition(Monitor, Window, Anchor.TopRight, 20, 12);
        Assert.Equal(new PxPoint(1920 - 200 - 20, 12), pos);
    }

    [Fact]
    public void 좌하단_앵커는_왼쪽_아래에서_여백만큼_안쪽에_놓인다()
    {
        var pos = AnchorMath.ToPosition(Monitor, Window, Anchor.BottomLeft, 5, 7);
        Assert.Equal(new PxPoint(5, 1080 - 40 - 7), pos);
    }

    [Fact]
    public void 중앙_앵커는_가운데에서_오프셋만큼_이동한다()
    {
        var pos = AnchorMath.ToPosition(Monitor, Window, Anchor.MiddleCenter, 10, -10);
        Assert.Equal(new PxPoint(860 + 10, 520 - 10), pos);
    }

    [Fact]
    public void 보조_모니터_좌표도_모니터_원점을_기준으로_계산한다()
    {
        var second = new PxRect(1920, 0, 2560, 1440);
        var pos = AnchorMath.ToPosition(second, Window, Anchor.TopLeft, 20, 12);
        Assert.Equal(new PxPoint(1940, 12), pos);
    }

    [Theory]
    [InlineData(Anchor.TopLeft)]
    [InlineData(Anchor.TopCenter)]
    [InlineData(Anchor.TopRight)]
    [InlineData(Anchor.MiddleLeft)]
    [InlineData(Anchor.MiddleCenter)]
    [InlineData(Anchor.MiddleRight)]
    [InlineData(Anchor.BottomLeft)]
    [InlineData(Anchor.BottomCenter)]
    [InlineData(Anchor.BottomRight)]
    public void 위치를_계산한_뒤_역산하면_같은_앵커와_여백이_나온다(Anchor anchor)
    {
        var pos = AnchorMath.ToPosition(Monitor, Window, anchor, 30, 25);
        var (backAnchor, ox, oy) = AnchorMath.FromPosition(Monitor, Window, pos);

        Assert.Equal(anchor, backAnchor);
        Assert.Equal(30, ox);
        Assert.Equal(25, oy);
    }

    [Fact]
    public void 화면_밖으로_끌어도_예외없이_가장_가까운_앵커를_고른다()
    {
        var (anchor, _, _) = AnchorMath.FromPosition(Monitor, Window, new PxPoint(-500, 5000));
        Assert.Equal(Anchor.BottomLeft, anchor);
    }

    [Fact]
    public void 모니터_크기가_0이어도_예외가_발생하지_않는다()
    {
        var (anchor, _, _) = AnchorMath.FromPosition(new PxRect(0, 0, 0, 0), Window, new PxPoint(0, 0));
        Assert.True(Enum.IsDefined(anchor));
    }
}

public class TimeFormatterTests
{
    private static readonly DateTime Sunday = new(2026, 12, 6, 21, 18, 5);

    [Fact]
    public void 기본_서식은_요청한_형식으로_표시된다()
    {
        Assert.Equal("2026.12.06(일) 21:18", TimeFormatter.Format(Sunday, GameProfile.DefaultFormat, false, true));
    }

    [Fact]
    public void 초_표시를_켜면_분_뒤에_초가_붙는다()
    {
        Assert.Equal("2026.12.06(일) 21:18:05", TimeFormatter.Format(Sunday, GameProfile.DefaultFormat, true, true));
    }

    [Fact]
    public void 십이시간제는_오전오후를_표시한다()
    {
        Assert.Equal("2026.12.06(일) 오후 09:18", TimeFormatter.Format(Sunday, GameProfile.DefaultFormat, false, false));
    }

    [Fact]
    public void 서식이_비어있으면_기본_서식을_쓴다()
    {
        Assert.Equal("2026.12.06(일) 21:18", TimeFormatter.Format(Sunday, "  ", false, true));
    }

    [Fact]
    public void 잘못된_서식은_기본_서식으로_대체한다()
    {
        // 단독 '%'는 FormatException을 일으킨다.
        Assert.Equal("2026.12.06(일) 21:18", TimeFormatter.Format(Sunday, "%", false, true));
    }
}

public class ProfileNormalizerTests
{
    [Fact]
    public void exe_이름은_파일명만_소문자로_남긴다()
    {
        Assert.Equal("stellaris.exe", ProfileNormalizer.NormalizeExe(@" C:\Games\Stellaris.EXE "));
    }

    [Fact]
    public void 범위를_벗어난_값은_보정한다()
    {
        var result = ProfileNormalizer.Normalize(new GameProfile
        {
            ExeName = "a.exe",
            FontSize = 9999,
            Opacity = 0,
            BackgroundOpacity = 5,
            TextColor = "red",
        });

        Assert.Equal(200, result.FontSize);
        Assert.Equal(0.1, result.Opacity);
        Assert.Equal(1, result.BackgroundOpacity);
        Assert.Equal("#FFFFFF", result.TextColor);
    }

    [Fact]
    public void NaN은_기본값으로_대체한다()
    {
        var result = ProfileNormalizer.Normalize(new GameProfile { ExeName = "a.exe", FontSize = double.NaN });
        Assert.Equal(20, result.FontSize);
    }

    [Fact]
    public void 소문자_색상은_대문자로_통일한다()
    {
        var result = ProfileNormalizer.Normalize(new GameProfile { ExeName = "a.exe", TextColor = "#ffaa00" });
        Assert.Equal("#FFAA00", result.TextColor);
    }
}

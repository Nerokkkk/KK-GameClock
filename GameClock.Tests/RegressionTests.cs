using System;
using System.IO;
using System.Linq;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

public class TimeFormatterEdgeTests
{
    private static readonly DateTime Sunday = new(2026, 12, 6, 21, 18, 5);

    [Fact]
    public void 서식에_이미_초가_있으면_초를_중복해서_붙이지_않는다()
    {
        Assert.Equal("21:18:05", TimeFormatter.Format(Sunday, "HH:mm:ss", true, true));
    }

    [Fact]
    public void 한자리_시_서식도_십이시간제가_적용된다()
    {
        Assert.Equal("오후 9:18", TimeFormatter.Format(Sunday, "H:mm", false, false));
    }

    [Fact]
    public void 잘못된_서식이어도_초와_십이시간제_옵션은_유지된다()
    {
        Assert.Equal("2026.12.06(일) 오후 09:18:05", TimeFormatter.Format(Sunday, "%", true, false));
    }

    [Theory]
    [InlineData(0, 5, "오전 12:05")]
    [InlineData(12, 5, "오후 12:05")]
    public void 자정과_정오는_십이시간제에서_12시로_표시된다(int hour, int minute, string expected)
    {
        var time = new DateTime(2026, 12, 6, hour, minute, 0);
        Assert.Equal(expected, TimeFormatter.Format(time, "HH:mm", false, false));
    }
}

public class AnchorMathEdgeTests
{
    [Theory]
    [InlineData(Anchor.TopLeft)]
    [InlineData(Anchor.MiddleCenter)]
    [InlineData(Anchor.BottomRight)]
    [InlineData(Anchor.TopRight)]
    [InlineData(Anchor.BottomLeft)]
    public void 음수_좌표_보조_모니터에서도_왕복_계산이_일치한다(Anchor anchor)
    {
        var monitor = new PxRect(-1920, -1080, 1920, 1080);
        var window = new PxSize(201, 41); // 홀수 크기

        var pos = AnchorMath.ToPosition(monitor, window, anchor, 17, 9);
        var (back, ox, oy) = AnchorMath.FromPosition(monitor, window, pos);

        Assert.Equal(anchor, back);
        Assert.Equal(17, ox);
        Assert.Equal(9, oy);
    }
}

public class ProfileNormalizerEdgeTests
{
    [Fact]
    public void 무한대와_범위밖_값도_안전한_값으로_보정된다()
    {
        var result = ProfileNormalizer.Normalize(new GameProfile
        {
            ExeName = "a.exe",
            FontSize = double.PositiveInfinity,
            Opacity = double.NegativeInfinity,
            OffsetX = 50000,
            OffsetY = -50000,
            Anchor = (Anchor)999,
        });

        Assert.Equal(20, result.FontSize);
        Assert.Equal(1.0, result.Opacity);
        Assert.Equal(10000, result.OffsetX);
        Assert.Equal(-10000, result.OffsetY);
        Assert.Equal(Anchor.TopRight, result.Anchor);
    }

    [Theory]
    [InlineData("#FFF")]
    [InlineData("#FFFFFFFF")]
    [InlineData("FFFFFF")]
    public void 형식이_다른_색상은_거부한다(string color)
    {
        Assert.False(ProfileNormalizer.IsValidColor(color));
    }

    [Fact]
    public void 공백뿐인_글꼴과_서식은_기본값으로_바뀐다()
    {
        var result = ProfileNormalizer.Normalize(new GameProfile { ExeName = "a.exe", FontFamily = "  ", Format = " " });
        Assert.Equal("Malgun Gothic", result.FontFamily);
        Assert.Equal(GameProfile.DefaultFormat, result.Format);
    }

    [Fact]
    public void 글자_크기는_설정창_슬라이더_범위와_일치한다()
    {
        Assert.Equal(8, ProfileNormalizer.Normalize(new GameProfile { ExeName = "a.exe", FontSize = 1 }).FontSize);
    }
}

public sealed class ConfigServiceRegressionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameClockTests_" + Guid.NewGuid().ToString("N"));
    private string ConfigPath => Path.Combine(_dir, "config.json");

    public ConfigServiceRegressionTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void 종료_직전의_변경도_디바운스_전에_Dispose하면_저장된다()
    {
        var service = new ConfigService(ConfigPath, debounceMs: 60_000);
        service.Load();
        service.Update(c => c with { Autostart = true });
        service.Dispose();

        using var reloaded = new ConfigService(ConfigPath);
        reloaded.Load();
        Assert.True(reloaded.Current.Autostart);
    }

    [Fact]
    public void 파일이_잠겨_읽을_수_없으면_원본을_덮어쓰지_않는다()
    {
        File.WriteAllText(ConfigPath, """{ "autostart": true, "games": [ { "exeName": "keep.exe" } ] }""");

        string? warning = null;
        using (var lockStream = new FileStream(ConfigPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var service = new ConfigService(ConfigPath);
            service.WarningRaised += message => warning = message;
            service.Load();
            service.Dispose(); // 잠긴 상태에서 종료해도 기본값으로 덮어쓰면 안 된다.
        }

        Assert.NotNull(warning);
        Assert.Contains("keep.exe", File.ReadAllText(ConfigPath));
    }

    [Fact]
    public void 변경이_없으면_종료할_때_파일을_다시_쓰지_않는다()
    {
        File.WriteAllText(ConfigPath, """{ "games": [ { "exeName": "a.exe" } ] }""");
        var before = File.GetLastWriteTimeUtc(ConfigPath);

        var service = new ConfigService(ConfigPath);
        service.Load();
        System.Threading.Thread.Sleep(30);
        service.Dispose();

        Assert.Equal(before, File.GetLastWriteTimeUtc(ConfigPath));
    }

    [Fact]
    public void Dispose_이후_Update는_예외없이_무시된다()
    {
        var service = new ConfigService(ConfigPath);
        service.Load();
        service.Dispose();

        var exception = Record.Exception(() => service.Update(c => c with { Autostart = true }));
        Assert.Null(exception);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    public void 비어있거나_null인_파일은_기본값으로_시작한다(string content)
    {
        File.WriteAllText(ConfigPath, content);

        using var service = new ConfigService(ConfigPath);
        service.Load();

        Assert.NotEmpty(service.Current.Games);
    }

    [Fact]
    public void games에_null_요소가_있어도_무시하고_읽는다()
    {
        File.WriteAllText(ConfigPath, """{ "games": [ null, { "exeName": "ok.exe" } ] }""");

        using var service = new ConfigService(ConfigPath);
        service.Load();

        Assert.Equal(new[] { "ok.exe" }, service.Current.Games.Select(g => g.ExeName));
    }

    [Fact]
    public void 주석과_후행_쉼표가_있는_JSON도_읽는다()
    {
        File.WriteAllText(ConfigPath, """
            {
              // 사용자가 직접 단 주석
              "games": [ { "exeName": "c.exe", }, ],
            }
            """);

        using var service = new ConfigService(ConfigPath);
        service.Load();

        Assert.Equal("c.exe", Assert.Single(service.Current.Games).ExeName);
    }
}

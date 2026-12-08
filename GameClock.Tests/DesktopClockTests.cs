using System;
using System.IO;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

/// <summary>평상시(게임이 아닐 때) 시계 표시: 설정 저장과 표시 판정.</summary>
public sealed class DesktopClockTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameClockDesktop_" + Guid.NewGuid().ToString("N"));

    private string ConfigPath => Path.Combine(_dir, "config.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static readonly GameProfile Game = new() { ExeName = "game.exe", Name = "게임" };

    private static AppConfig Config(bool isAlways) => new() { Games = new[] { Game }, ShowClockAlways = isAlways };

    private bool Load()
    {
        using var service = new ConfigService(ConfigPath);
        service.Load();
        return service.Current.ShowClockAlways;
    }

    [Fact]
    public void 평상시_표시는_기본_꺼짐이고_저장하면_다시_읽힌다()
    {
        using (var service = new ConfigService(ConfigPath))
        {
            service.Load();
            Assert.False(service.Current.ShowClockAlways);
            service.Update(c => c with { ShowClockAlways = true });
        }

        Assert.True(Load());
    }

    [Fact]
    public void 구버전_설정에는_평상시_표시가_꺼져_있다()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(ConfigPath, "{ \"autostart\": false, \"games\": [] }");

        Assert.False(Load());
    }

    [Theory]
    [InlineData("explorer.exe")]
    [InlineData(null)]
    public void 켜져_있으면_게임이_아닌_화면에서_기본_프로필을_쓴다(string? exe)
    {
        var config = Config(isAlways: true);

        Assert.Same(config.DefaultProfile, ClockSelection.Choose(config, exe, isHidden: false, isScheduleShown: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 게임이_감지되면_그_게임_프로필이_우선한다(bool isAlways)
        => Assert.Same(Game, ClockSelection.Choose(Config(isAlways), "GAME.exe", isHidden: false, isScheduleShown: false));

    [Theory]
    [InlineData("explorer.exe")]
    [InlineData(null)]
    public void 꺼져_있으면_게임이_아닌_화면에서는_숨긴다(string? exe)
        => Assert.Null(ClockSelection.Choose(Config(isAlways: false), exe, isHidden: false, isScheduleShown: false));

    [Fact]
    public void 숨기기_토글은_평상시_표시에도_적용되고_다시_누르면_보인다()
    {
        var config = Config(isAlways: true);
        var hidden = new ClockVisibility().Toggle();

        Assert.Null(ClockSelection.Choose(config, null, hidden.IsHidden, isScheduleShown: false));
        Assert.NotNull(ClockSelection.Choose(config, null, hidden.Toggle().IsHidden, isScheduleShown: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 종료와_카운트다운_표시는_평상시_시계를_숨겨_두어도_보인다(bool isAlways)
    {
        var config = Config(isAlways);
        var visibility = new ClockVisibility().Toggle().WithStage(DisplayStage.Countdown);

        Assert.Same(config.DefaultProfile, ClockSelection.Choose(config, null, visibility.IsHidden, isScheduleShown: true));
        // 표시가 끝나면 사용자가 숨겨 둔 상태로 돌아간다.
        Assert.True(visibility.WithStage(DisplayStage.None).IsHidden);
    }
}

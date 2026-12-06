using System;
using System.IO;
using System.Linq;

using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

public sealed class ConfigServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameClockTests_" + Guid.NewGuid().ToString("N"));
    private string ConfigPath => Path.Combine(_dir, "config.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void 파일이_없으면_기본_설정으로_시작하고_파일을_만든다()
    {
        using var service = new ConfigService(ConfigPath);
        service.Load();

        Assert.True(service.IsFirstRun);
        Assert.NotEmpty(service.Current.Games);
        Assert.True(File.Exists(ConfigPath));
    }

    [Fact]
    public void 변경한_설정은_저장_후_다시_읽으면_유지된다()
    {
        using (var service = new ConfigService(ConfigPath))
        {
            service.Load();
            service.Update(c => c with
            {
                Games = new[] { new GameProfile { ExeName = "test.exe", FontSize = 33, Anchor = Anchor.BottomLeft } },
            });
            service.SaveNow();
        }

        using var reloaded = new ConfigService(ConfigPath);
        reloaded.Load();

        var game = Assert.Single(reloaded.Current.Games);
        Assert.Equal("test.exe", game.ExeName);
        Assert.Equal(33, game.FontSize);
        Assert.Equal(Anchor.BottomLeft, game.Anchor);
    }

    [Fact]
    public void 손상된_파일은_bad로_백업하고_기본값으로_시작한다()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(ConfigPath, "{ 이건 json이 아님");

        string? warning = null;
        using var service = new ConfigService(ConfigPath);
        service.WarningRaised += message => warning = message;
        service.Load();

        Assert.NotNull(warning);
        Assert.True(File.Exists(ConfigPath + ".bad"));
        Assert.NotEmpty(service.Current.Games);
    }

    [Fact]
    public void 중복된_exe와_빈_exe는_제거된다()
    {
        using var service = new ConfigService(ConfigPath);
        service.Load();
        service.Update(c => c with
        {
            Games = new[]
            {
                new GameProfile { ExeName = "A.exe" },
                new GameProfile { ExeName = "a.exe" },
                new GameProfile { ExeName = "" },
            },
        });

        Assert.Equal(new[] { "a.exe" }, service.Current.Games.Select(g => g.ExeName));
    }

    [Fact]
    public void 연속_변경은_디바운스_후_한번에_저장된다()
    {
        using var service = new ConfigService(ConfigPath, debounceMs: 50);
        service.Load();
        service.Update(c => c with { Autostart = true });
        service.Update(c => c with { IsHotkeyEnabled = false });

        System.Threading.Thread.Sleep(400);

        var text = File.ReadAllText(ConfigPath);
        Assert.Contains("\"autostart\": true", text);
        Assert.Contains("\"isHotkeyEnabled\": false", text);
        Assert.False(File.Exists(ConfigPath + ".tmp"));
    }

    [Fact]
    public void 수동으로_편집한_JSON의_범위를_벗어난_값은_보정된다()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(ConfigPath, """
            { "games": [ { "exeName": "X.exe", "fontSize": 99999, "anchor": "BottomRight" } ] }
            """);

        using var service = new ConfigService(ConfigPath);
        service.Load();

        var game = Assert.Single(service.Current.Games);
        Assert.Equal("x.exe", game.ExeName);
        Assert.Equal(200, game.FontSize);
        Assert.Equal(Anchor.BottomRight, game.Anchor);
    }
}

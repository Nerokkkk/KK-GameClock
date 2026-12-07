using System;
using System.IO;
using System.Linq;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

public class ShutdownNormalizerTests
{
    private static ShutdownSettings Normalize(ShutdownSettings settings, bool fileExists = true)
        => ShutdownNormalizer.Normalize(settings, _ => fileExists);

    [Theory]
    [InlineData("23:30", "23:30")]
    [InlineData("7:05", "07:05")]
    [InlineData(" 00:00 ", "00:00")]
    public void 시각은_HH_mm_형식으로_맞춘다(string input, string expected)
        => Assert.Equal(expected, Normalize(new ShutdownSettings { IsEnabled = true, Time = input }).Time);

    [Theory]
    [InlineData("25:00")]
    [InlineData("저녁")]
    [InlineData("")]
    [InlineData(null)]
    public void 잘못된_시각은_기본값으로_바꾸고_예약을_끈다(string? input)
    {
        var result = Normalize(new ShutdownSettings { IsEnabled = true, Time = input! });

        Assert.Equal("23:30", result.Time);
        Assert.False(result.IsEnabled); // 의도하지 않은 시각에 꺼지면 안 된다.
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(4, 5)]
    [InlineData(5, 5)]
    [InlineData(60, 60)]
    [InlineData(999, 60)]
    public void 사전_알림_분은_5에서_60(int input, int expected)
        => Assert.Equal(expected, Normalize(new ShutdownSettings { WarnMinutes = input }).WarnMinutes);

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(101, 100)]
    public void 볼륨은_0에서_100(int input, int expected)
        => Assert.Equal(expected, Normalize(new ShutdownSettings { Volume = input }).Volume);

    [Fact]
    public void 그_밖의_숫자도_범위를_보정한다()
    {
        var result = Normalize(new ShutdownSettings { SnoozeMinutes = 0, AlertSeconds = 999, CountdownScale = double.NaN });

        Assert.Equal(1, result.SnoozeMinutes);
        Assert.Equal(30, result.AlertSeconds);
        Assert.Equal(1.0, result.CountdownScale);
    }

    [Fact]
    public void 요일은_알려진_이름만_순서대로_남긴다()
    {
        var result = Normalize(new ShutdownSettings { Days = new[] { "fri", "Mon", "Mon", "xyz" } });
        Assert.Equal(new[] { "Mon", "Fri" }, result.Days);
    }

    [Fact]
    public void 요일_0개는_그대로_두고_null은_매일로_본다()
    {
        Assert.Empty(Normalize(new ShutdownSettings { Days = Array.Empty<string>() }).Days);
        Assert.Equal(7, Normalize(new ShutdownSettings { Days = null! }).Days.Count);
    }

    [Fact]
    public void 없는_효과음_파일은_시스템_소리로_바꾼다()
    {
        var sounds = new ShutdownSounds { TwoMin = new SoundSpec { Kind = SoundKind.File, Value = @"C:\없는\소리.wav" } };

        var missing = Normalize(new ShutdownSettings { Sounds = sounds }, fileExists: false);
        var present = Normalize(new ShutdownSettings { Sounds = sounds }, fileExists: true);

        Assert.Equal(new SoundSpec(), missing.Sounds.TwoMin);
        Assert.Equal(SoundKind.File, present.Sounds.TwoMin.Kind);
    }

    [Fact]
    public void 알_수_없는_시스템_소리와_null_소리는_기본값()
    {
        var sounds = new ShutdownSounds { Warn = new SoundSpec { Value = "???" }, Sec10 = null! };

        var result = Normalize(new ShutdownSettings { Sounds = sounds });

        Assert.Equal("Exclamation", result.Sounds.Warn.Value);
        Assert.Equal("Asterisk", result.Sounds.Sec10.Value);
        Assert.Equal(new ShutdownSounds(), Normalize(new ShutdownSettings { Sounds = null! }).Sounds);
    }
}

public sealed class ShutdownConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameClockTests_" + Guid.NewGuid().ToString("N"));
    private string ConfigPath => Path.Combine(_dir, "config.json");

    public ShutdownConfigTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private ConfigService Load(string json)
    {
        File.WriteAllText(ConfigPath, json);
        var service = new ConfigService(ConfigPath);
        service.Load();
        return service;
    }

    [Theory]
    [InlineData("""{ "games": [ { "exeName": "a.exe" } ] }""")]
    [InlineData("""{ "games": [], "shutdown": null, "defaultProfile": null }""")]
    public void 구버전_설정은_예약_OFF와_기본_프로필을_갖는다(string json)
    {
        using var service = Load(json);

        Assert.False(service.Current.Shutdown.IsEnabled);
        Assert.Equal(10, service.Current.Shutdown.WarnMinutes);
        Assert.Equal("", service.Current.DefaultProfile.ExeName);
        Assert.Equal(20, service.Current.DefaultProfile.FontSize);
    }

    [Fact]
    public void 계획서_형식의_JSON을_읽고_보정한다()
    {
        using var service = Load("""
            {
              "shutdown": { "isEnabled": true, "mode": "daily", "time": "6:00", "days": ["Sat"], "warnMinutes": 1,
                            "sounds": { "warn": { "kind": "system", "value": "Asterisk" } } },
              "defaultProfile": { "fontSize": 9999 }
            }
            """);

        var shutdown = service.Current.Shutdown;
        Assert.True(shutdown.IsEnabled);
        Assert.Equal("06:00", shutdown.Time);
        Assert.Equal(new[] { "Sat" }, shutdown.Days);
        Assert.Equal(5, shutdown.WarnMinutes);
        Assert.Equal("Asterisk", shutdown.Sounds.Warn.Value);
        Assert.Equal(200, service.Current.DefaultProfile.FontSize);
    }

    [Fact]
    public void 예약_설정은_저장_후_다시_읽으면_유지된다()
    {
        var at = new DateTime(2026, 12, 8, 1, 2, 3);
        using (var service = Load("{}"))
        {
            service.Update(c => c with
            {
                Shutdown = c.Shutdown with { IsEnabled = true, Mode = ShutdownMode.Timer, TargetAt = at, IsDryRun = true },
                DefaultProfile = c.DefaultProfile with { FontSize = 48 },
            });
        }

        using var reloaded = new ConfigService(ConfigPath);
        reloaded.Load();

        Assert.Equal(ShutdownMode.Timer, reloaded.Current.Shutdown.Mode);
        Assert.Equal(at, reloaded.Current.Shutdown.TargetAt);
        Assert.True(reloaded.Current.Shutdown.IsDryRun);
        Assert.Equal(48, reloaded.Current.DefaultProfile.FontSize);
    }
}

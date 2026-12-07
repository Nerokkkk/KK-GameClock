using System;
using System.IO;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

public class ShutdownDisplayTests
{
    private static ShutdownState State(ShutdownPhase phase, int remaining)
        => new(phase, new DateTime(2026, 12, 7, 23, 30, 0), remaining, false);

    [Theory]
    [InlineData(ShutdownPhase.Idle)]
    [InlineData(ShutdownPhase.Armed)]
    [InlineData(ShutdownPhase.Warning)]
    public void 강조_구간_전에는_시계를_바꾸지_않는다(ShutdownPhase phase)
        => Assert.Null(ShutdownDisplay.Override(State(phase, 500), new ShutdownSettings()));

    [Fact]
    public void 강조_구간은_굵게_하고_1초마다_배경과_글자색을_바꾼다()
    {
        var first = ShutdownDisplay.Override(State(ShutdownPhase.Emphasis, 300), new ShutdownSettings())!;
        var fifth = ShutdownDisplay.Override(State(ShutdownPhase.Emphasis, 296), new ShutdownSettings())!;

        Assert.Equal(new ClockOverride("#FF0000", "#000000", null, 1.0), first);
        Assert.Equal(new ClockOverride("#0000FF", "#FFFFFF", null, 1.0), fifth);
    }

    [Fact]
    public void 색_순환을_끄면_굵게만_한다()
    {
        var result = ShutdownDisplay.Override(State(ShutdownPhase.Emphasis, 300), new ShutdownSettings { UseColorCycle = false });
        Assert.Equal(new ClockOverride(null, null, null, 1.0), result);
    }

    [Theory]
    [InlineData(false, "119")]
    [InlineData(true, "119초")]
    public void 카운트다운은_남은_초를_배율과_함께_표시한다(bool hasSuffix, string expected)
    {
        var settings = new ShutdownSettings { ShowSecondsSuffix = hasSuffix, CountdownScale = 2 };

        var result = ShutdownDisplay.Override(State(ShutdownPhase.Countdown, 119), settings)!;

        Assert.Equal(expected, result.Text);
        Assert.Equal(2, result.Scale);
    }

    [Theory]
    [InlineData(AlertKind.Warn, 5, 5)]
    [InlineData(AlertKind.Sec30, 5, 5)]
    [InlineData(AlertKind.Sec10, 5, 3)]
    [InlineData(AlertKind.Sec10, 2, 2)]
    public void 알림창_유지_시간은_10초_알림만_최대_3초(AlertKind kind, int alertSeconds, int expected)
        => Assert.Equal(expected, ShutdownDisplay.AlertDurationSeconds(kind, alertSeconds));

    [Fact]
    public void 단계별_효과음을_고른다()
    {
        var sounds = new ShutdownSounds
        {
            Warn = new SoundSpec { Value = "Beep" },
            TwoMin = new SoundSpec { Value = "Hand" },
            Sec60 = new SoundSpec { Value = "Question" },
        };

        Assert.Equal("Beep", ShutdownDisplay.SoundFor(sounds, AlertKind.Warn).Value);
        Assert.Equal("Hand", ShutdownDisplay.SoundFor(sounds, AlertKind.TwoMin).Value);
        Assert.Equal("Question", ShutdownDisplay.SoundFor(sounds, AlertKind.Sec60).Value);
        Assert.Equal("Exclamation", ShutdownDisplay.SoundFor(sounds, AlertKind.Sec30).Value);
        Assert.Equal("Asterisk", ShutdownDisplay.SoundFor(sounds, AlertKind.Sec10).Value);
    }

    [Fact]
    public void 트레이에는_목표_시각과_남은_시간을_표시한다()
    {
        var now = new DateTime(2026, 12, 7, 22, 6, 50);

        Assert.Equal("종료 예약: 23:30 (남은 1:23:10)",
            ShutdownDisplay.StatusText(State(ShutdownPhase.Armed, 4990), now));
        Assert.Equal("종료 예약: 12/07 23:30 (남은 25:00:00)",
            ShutdownDisplay.StatusText(State(ShutdownPhase.Armed, 90000), now.AddDays(-1)));
        Assert.Equal("시뮬레이션: 23:30 (남은 0:02:00)",
            ShutdownDisplay.StatusText(State(ShutdownPhase.Countdown, 120) with { IsSimulation = true }, now));
        Assert.Null(ShutdownDisplay.StatusText(ShutdownState.Idle, now));
    }
}

public class ShutdownFormTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 22, 0, 0);

    private static ShutdownSettings Draft(ShutdownMode mode, string time = "23:30")
        => new() { IsEnabled = true, Mode = mode, Time = time };

    [Fact]
    public void timer는_저장_시점부터의_목표_시각을_확정한다()
    {
        var result = ShutdownForm.Build(Draft(ShutdownMode.Timer), timerMinutes: 6, Now);

        Assert.Null(result.Error);
        Assert.Equal(Now.AddMinutes(6), result.Settings!.TargetAt);
    }

    [Fact]
    public void once는_다음_해당_시각을_확정한다()
    {
        var result = ShutdownForm.Build(Draft(ShutdownMode.Once, "21:00"), 0, Now);
        Assert.Equal(new DateTime(2026, 12, 8, 21, 0, 0), result.Settings!.TargetAt);
    }

    [Fact]
    public void daily는_확정_시각을_비운다()
    {
        var result = ShutdownForm.Build(Draft(ShutdownMode.Daily) with { TargetAt = Now }, 0, Now);
        Assert.Null(result.Settings!.TargetAt);
    }

    [Theory]
    [InlineData(ShutdownMode.Daily, "25:00", 6)]
    [InlineData(ShutdownMode.Once, "abc", 6)]
    [InlineData(ShutdownMode.Timer, "23:30", 0)]
    [InlineData(ShutdownMode.Timer, "23:30", 100000)]
    public void 잘못된_입력은_저장하지_않고_이유를_알린다(ShutdownMode mode, string time, int timerMinutes)
    {
        var result = ShutdownForm.Build(Draft(mode, time), timerMinutes, Now);

        Assert.Null(result.Settings);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void 요일_0개인_daily_예약은_거부한다()
        => Assert.NotNull(ShutdownForm.Build(Draft(ShutdownMode.Daily) with { Days = Array.Empty<string>() }, 0, Now).Error);

    [Fact]
    public void 예약을_끄는_저장은_입력이_잘못돼도_허용한다()
    {
        var result = ShutdownForm.Build(Draft(ShutdownMode.Timer, "x") with { IsEnabled = false }, 0, Now);
        Assert.False(result.Settings!.IsEnabled);
    }
}

public class AppPathsTests
{
    [Fact]
    public void 기본은_AppData의_GameClock_폴더다()
    {
        var paths = AppPaths.Resolve(null, @"C:\Users\x\AppData\Roaming");

        Assert.False(paths.IsSandbox);
        Assert.Equal(Path.Combine(@"C:\Users\x\AppData\Roaming", "GameClock", "config.json"), paths.ConfigPath);
    }

    [Fact]
    public void 데이터_폴더를_지정하면_격리_실행이다()
    {
        var paths = AppPaths.Resolve(@"D:\temp\gc", @"C:\Users\x\AppData\Roaming");

        Assert.True(paths.IsSandbox);
        Assert.Equal(Path.Combine(@"D:\temp\gc", "config.json"), paths.ConfigPath);
        Assert.Equal(Path.Combine(@"D:\temp\gc", "error.log"), paths.LogPath);
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

public class TimeInputTests
{
    [Theory]
    [InlineData("1043", "10:43")]
    [InlineData("943", "09:43")]
    [InlineData("0005", "00:05")]
    [InlineData("10:43", "10:43")]
    [InlineData(" 7:05 ", "07:05")]
    [InlineData("2359", "23:59")]
    public void 숫자만_입력해도_콜론을_넣는다(string input, string expected)
    {
        Assert.True(ShutdownSchedule.TryNormalizeTime(input, out var time));
        Assert.Equal(expected, time);
    }

    [Theory]
    [InlineData("2561")]
    [InlineData("1")]
    [InlineData("12")]
    [InlineData("12345")]
    [InlineData("abc")]
    [InlineData("2400")]
    [InlineData("1060")]
    [InlineData("")]
    [InlineData(null)]
    public void 없는_시각은_거부한다(string? input)
        => Assert.False(ShutdownSchedule.TryNormalizeTime(input, out _));

    [Theory]
    [InlineData(ShutdownMode.Daily)]
    [InlineData(ShutdownMode.Once)]
    public void 저장할_때도_변환하고_없는_시각은_거부한다(ShutdownMode mode)
    {
        var now = new DateTime(2026, 12, 7, 8, 0, 0);
        var draft = new ShutdownSettings { IsEnabled = true, Mode = mode, Time = "943" };

        Assert.Equal("09:43", ShutdownForm.Build(draft, 0, now).Settings!.Time);
        Assert.Null(ShutdownForm.Build(draft with { Time = "2561" }, 0, now).Settings);
    }
}

public class SnoozeRuleTests
{
    private static readonly DateTime Target = new(2026, 12, 7, 23, 30, 0);

    private static ShutdownSettings Daily => new() { IsEnabled = true, Time = "23:30" };

    [Theory]
    [InlineData(299, true)]
    [InlineData(300, false)]
    [InlineData(301, false)]
    public void 미루기는_5분_미만부터_허용한다(int remaining, bool expected)
    {
        Assert.Equal(expected, ShutdownSchedule.CanSnooze(remaining));

        var h = new SchedulerHarness(Target.AddSeconds(-remaining), Daily);
        Assert.Equal(expected ? SnoozeResult.Done : SnoozeResult.TooEarly, h.Scheduler.TrySnooze());
        Assert.Equal(expected ? Target.AddMinutes(10) : Target, h.State.Target);
    }

    [Fact]
    public void 예약이_없거나_허용되지_않으면_이유를_구분한다()
    {
        var none = new SchedulerHarness(Target.AddHours(-1), new ShutdownSettings());
        var locked = new SchedulerHarness(Target.AddHours(-1), Daily with { IsCancelAllowed = false });

        Assert.Equal(SnoozeResult.NoReservation, none.Scheduler.TrySnooze());
        Assert.Equal(SnoozeResult.NotAllowed, locked.Scheduler.TrySnooze());
    }

    [Fact]
    public void 너무_이른_미루기는_이미_울린_알림을_다시_울리지_않는다()
    {
        var h = new SchedulerHarness(Target.AddMinutes(-8), Daily);
        h.Alerts.Clear();

        Assert.False(h.Scheduler.Snooze());
        h.Scheduler.Tick();

        Assert.Empty(h.Alerts);
    }
}

public class FinalSecondsTests
{
    private static readonly DateTime Target = new(2026, 12, 7, 23, 30, 0);

    private static (SchedulerHarness Harness, List<int> Beeps) Start(int secondsBefore)
    {
        var h = new SchedulerHarness(
            Target.AddSeconds(-secondsBefore), new ShutdownSettings { IsEnabled = true, Time = "23:30" });
        var beeps = new List<int>();
        h.Scheduler.FinalSecond += beeps.Add;
        return (h, beeps);
    }

    [Fact]
    public void 마지막_10초는_매초_한_번씩_10회_울리고_알림은_1회다()
    {
        var (h, beeps) = Start(15);
        h.Alerts.Clear();

        h.RunUntil(Target.AddSeconds(5));

        Assert.Equal(Enumerable.Range(1, 10).Reverse(), beeps);
        Assert.Single(h.Alerts, a => a.Kind == AlertKind.Sec10);
    }

    [Fact]
    public void 절전에서_돌아와도_지난_초를_몰아서_울리지_않는다()
    {
        var (h, beeps) = Start(15);

        h.JumpTo(Target.AddSeconds(-3));

        Assert.Equal(new[] { 3 }, beeps);
    }

    [Fact]
    public void 시계가_뒤로_가도_같은_초를_다시_울리지_않는다()
    {
        var (h, beeps) = Start(11);
        h.RunUntil(Target.AddSeconds(-5));

        h.JumpTo(Target.AddSeconds(-9));
        h.RunUntil(Target);

        Assert.Equal(Enumerable.Range(1, 10).Reverse(), beeps);
    }

    [Fact]
    public void 미루면_다시_10회_울린다()
    {
        var (h, beeps) = Start(11);
        h.RunUntil(Target.AddSeconds(-2));
        h.Scheduler.Snooze();
        beeps.Clear();

        h.RunUntil(Target.AddMinutes(10));

        Assert.Equal(10, beeps.Count);
    }
}

public class RemainingDisplayTests
{
    private static readonly DateTime Target = new(2026, 12, 7, 23, 30, 0);

    private static ShutdownState State(int remaining)
        => new(ShutdownSchedule.PhaseOf(remaining, 10), Target, remaining, false);

    [Theory]
    [InlineData(600, "10:00")]
    [InlineData(599, "09:59")]
    [InlineData(5, "00:05")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3725, "1:02:05")]
    public void 남은_시간은_MM_SS_또는_H_MM_SS다(int seconds, string expected)
        => Assert.Equal(expected, ShutdownDisplay.FormatRemaining(seconds));

    [Fact]
    public void 체크하면_지정한_분부터_시계_자리에_남은_시간을_표시한다()
    {
        var settings = new ShutdownSettings { ShowRemaining = true };

        Assert.Null(ShutdownDisplay.Override(State(601), settings));
        var first = ShutdownDisplay.Override(State(600), settings)!;
        var last = ShutdownDisplay.Override(State(119), settings)!;

        Assert.Equal("10:00", first.Text);
        Assert.False(first.IsBold);
        Assert.Null(first.BackgroundColor);
        Assert.Equal("01:59", last.Text);
        Assert.True(last.IsBold);
    }

    [Fact]
    public void 남은_시간_시작_분은_사전_알림과_별개다()
    {
        var settings = new ShutdownSettings { ShowRemaining = true, RemainingMinutes = 90, WarnMinutes = 10 };

        Assert.Equal("1:30:00", ShutdownDisplay.Override(State(5400), settings)!.Text);
    }

    [Fact]
    public void 체크를_끄면_현재_시각_뒤_2분부터_초를_센다()
    {
        var settings = new ShutdownSettings();

        Assert.Null(ShutdownDisplay.Override(State(121), settings)!.Text);
        Assert.Equal("120", ShutdownDisplay.Override(State(120), settings)!.Text);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(30)]
    public void 색_순환과_굵게는_지정한_분부터_시작한다(int minutes)
    {
        var settings = new ShutdownSettings { EmphasisMinutes = minutes, ShowRemaining = true, RemainingMinutes = 60 };

        var before = ShutdownDisplay.Override(State(minutes * 60 + 1), settings)!;
        var start = ShutdownDisplay.Override(State(minutes * 60), settings)!;

        Assert.False(before.IsBold);
        Assert.Null(before.BackgroundColor);
        Assert.True(start.IsBold);
        Assert.Equal("#FF0000", start.BackgroundColor);
    }

    [Fact]
    public void 색_순환을_끄면_지정한_분부터_굵게만_한다()
    {
        var settings = new ShutdownSettings { UseColorCycle = false, EmphasisMinutes = 20 };

        Assert.Equal(new ClockOverride(null, null, null, 1.0), ShutdownDisplay.Override(State(1200), settings));
        Assert.Null(ShutdownDisplay.Override(State(1201), settings));
    }

    [Fact]
    public void 표시_위치를_지정하면_덮어쓰기에_담는다()
    {
        var position = new OverlayPosition { Anchor = Anchor.MiddleCenter, OffsetX = 3, OffsetY = 4 };
        var settings = new ShutdownSettings { Position = position };

        Assert.Equal(position, ShutdownDisplay.Override(State(100), settings)!.Position);
        Assert.Null(ShutdownDisplay.Override(State(100), new ShutdownSettings())!.Position);
    }

    [Theory]
    [InlineData(601, false)]
    [InlineData(600, true)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void 진행_중은_알림이나_표시_단계에_들어간_상태다(int remaining, bool expected)
        => Assert.Equal(expected, ShutdownDisplay.IsInProgress(State(remaining), new ShutdownSettings()));

    [Fact]
    public void 알림보다_먼저_시작하는_표시도_진행_중이다()
    {
        Assert.True(ShutdownDisplay.IsInProgress(State(1800), new ShutdownSettings { EmphasisMinutes = 30 }));
        Assert.True(ShutdownDisplay.IsInProgress(
            State(1800), new ShutdownSettings { ShowRemaining = true, RemainingMinutes = 30 }));
        Assert.False(ShutdownDisplay.IsInProgress(ShutdownState.Idle, new ShutdownSettings()));
    }

    [Fact]
    public void 알림_안내는_지정한_단축키를_보여준다()
    {
        var hotkeys = new HotkeySettings { Snooze = "Ctrl+Shift+P", Cancel = "Ctrl+Shift+Q" };

        Assert.Equal("Ctrl+Shift+P 10분 미루기 · Ctrl+Shift+Q 취소",
            ShutdownDisplay.AlertHint(new ShutdownSettings(), false, false, hotkeys));
    }
}

public sealed class ShutdownPolishConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameClockTests_" + Guid.NewGuid().ToString("N"));
    private string ConfigPath => Path.Combine(_dir, "config.json");

    public ShutdownPolishConfigTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private ConfigService Load(string json)
    {
        File.WriteAllText(ConfigPath, json);
        var service = new ConfigService(ConfigPath);
        service.Load();
        return service;
    }

    [Fact]
    public void 구버전_설정은_새_칸만_기본값이고_기존_값은_유지한다()
    {
        using var service = Load("""
            { "shutdown": { "isEnabled": true, "time": "22:15", "warnMinutes": 15, "useColorCycle": false } }
            """);

        var shutdown = service.Current.Shutdown;
        Assert.Equal("22:15", shutdown.Time);
        Assert.Equal(15, shutdown.WarnMinutes);
        Assert.False(shutdown.UseColorCycle);
        Assert.Equal(5, shutdown.EmphasisMinutes);
        Assert.False(shutdown.ShowRemaining);
        Assert.Equal(10, shutdown.RemainingMinutes);
        Assert.Null(shutdown.Position);
    }

    [Fact]
    public void 범위를_벗어난_값은_보정한다()
    {
        using var service = Load("""
            { "shutdown": { "emphasisMinutes": 0, "remainingMinutes": 99999,
                            "position": { "anchor": 99, "offsetX": 999999, "offsetY": -999999 } } }
            """);

        var shutdown = service.Current.Shutdown;
        Assert.Equal(1, shutdown.EmphasisMinutes);
        Assert.Equal(1440, shutdown.RemainingMinutes);
        Assert.Equal(new OverlayPosition { Anchor = Anchor.TopRight, OffsetX = 10000, OffsetY = -10000 }, shutdown.Position);
    }

    [Fact]
    public void 표시_위치는_시계_위치와_따로_저장된다()
    {
        var position = new OverlayPosition { Anchor = Anchor.BottomLeft, OffsetX = 7, OffsetY = 8 };
        using (var service = Load("""{ "defaultProfile": { "offsetX": 55 } }"""))
            service.Update(c => c with { Shutdown = c.Shutdown with { Position = position } });

        using var reloaded = new ConfigService(ConfigPath);
        reloaded.Load();

        Assert.Equal(position, reloaded.Current.Shutdown.Position);
        Assert.Equal(55, reloaded.Current.DefaultProfile.OffsetX);
        Assert.Equal(Anchor.TopRight, reloaded.Current.DefaultProfile.Anchor);
    }
}

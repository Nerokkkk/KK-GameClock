using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

/// <summary>가짜 시계·실행기로 종료 예약과 카운트다운을 함께 구동한다.</summary>
internal sealed class HubHarness
{
    private sealed class FakeExecutor : IShutdownExecutor
    {
        public int Calls { get; private set; }

        public bool Execute(bool isForce)
        {
            Calls++;
            return true;
        }
    }

    private readonly FakeExecutor _executor = new();

    public HubHarness(DateTime start, ShutdownSettings? shutdown = null, CountdownSettings? countdown = null)
    {
        Now = start;
        Shutdown = shutdown ?? new ShutdownSettings();
        Countdown = countdown ?? new CountdownSettings();
        Hub = new ScheduleHub(
            () => Now,
            () => Shutdown,
            () => Countdown,
            _ => _executor,
            () => Shutdown = Shutdown with { IsEnabled = false },
            () => Countdown = Countdown with { IsEnabled = false });
        Hub.CountdownAlert += alert => Alerts.Add(alert.Kind);
        Hub.CountdownFinalSecond += Beeps.Add;
        Hub.CountdownFinished += () => Finished++;
        Hub.CountdownPreempted += () => PreemptedAt.Add(Now);
        Hub.Tick();
    }

    public DateTime Now { get; set; }
    public ShutdownSettings Shutdown { get; set; }
    public CountdownSettings Countdown { get; set; }
    public ScheduleHub Hub { get; }
    public List<AlertKind> Alerts { get; } = new();
    public List<int> Beeps { get; } = new();
    public List<DateTime> PreemptedAt { get; } = new();
    public int Finished { get; private set; }
    public int ShutdownExecutions => _executor.Calls;

    public void RunUntil(DateTime end)
    {
        while (Now < end)
        {
            Now = Now.AddMilliseconds(200);
            Hub.Tick();
        }
    }

    public void JumpTo(DateTime time)
    {
        Now = time;
        Hub.Tick();
    }

    public static DateTime At(int hour, int minute, int second = 0, int day = 7) => new(2026, 12, day, hour, minute, second);

    public static ShutdownSettings ShutdownAt(string time) => new() { IsEnabled = true, Time = time };

    public static CountdownSettings CountdownAt(DateTime target)
        => new() { IsEnabled = true, Mode = ShutdownMode.Timer, TargetAt = target };
}

public class CountdownRunTests
{
    private static readonly DateTime Target = HubHarness.At(15, 0);

    private static HubHarness Start(int secondsBefore)
        => new(Target.AddSeconds(-secondsBefore), countdown: HubHarness.CountdownAt(Target));

    [Fact]
    public void 영초가_되어도_PC를_끄지_않고_종료는_한_번만_알린다()
    {
        var h = Start(15);

        h.RunUntil(Target.AddMinutes(2));

        Assert.Equal(0, h.ShutdownExecutions);
        Assert.Equal(1, h.Finished);
        Assert.True(h.Hub.Countdown.IsOvertime);
        Assert.False(h.Countdown.IsEnabled);
    }

    [Fact]
    public void 초과_시간은_정지할_때까지_계속_흐른다()
    {
        var h = Start(5);
        h.RunUntil(Target);
        Assert.Equal("+00:00", h.Hub.Display().Look!.Text);

        h.RunUntil(Target.AddSeconds(1));
        Assert.Equal("+00:01", h.Hub.Display().Look!.Text);

        h.JumpTo(Target.AddSeconds(3725));
        Assert.Equal("+1:02:05", h.Hub.Display().Look!.Text);
        Assert.True(h.Hub.Display().Look!.IsBold);

        Assert.True(h.Hub.Countdown.Stop());
        Assert.False(h.Hub.Countdown.IsOvertime);
        Assert.Null(h.Hub.Display().Look);
    }

    [Fact]
    public void 매일_반복의_초과_정지는_다음_회차를_취소하지_않는다()
    {
        var h = new HubHarness(Target.AddSeconds(-5), countdown: new CountdownSettings { IsEnabled = true, Time = "15:00" });
        h.RunUntil(Target.AddSeconds(10));

        h.Hub.Countdown.Stop();
        h.Hub.Tick();

        Assert.Equal(Target.AddDays(1), h.Hub.Countdown.State.Target);
        Assert.True(h.Countdown.IsEnabled);
    }

    [Fact]
    public void 새로_저장하면_초과_표시를_지운다()
    {
        var h = Start(5);
        h.RunUntil(Target.AddSeconds(10));

        h.Countdown = HubHarness.CountdownAt(Target.AddHours(1));
        h.Hub.Countdown.Reset();
        h.Hub.Tick();

        Assert.False(h.Hub.Countdown.IsOvertime);
        Assert.Equal(Target.AddHours(1), h.Hub.Countdown.State.Target);
    }

    [Fact]
    public void 사전_알림과_마지막_10초가_종료_예약처럼_울린다()
    {
        var h = Start(11 * 60);

        h.RunUntil(Target.AddSeconds(3));

        Assert.Equal(
            new[] { AlertKind.Warn, AlertKind.TwoMin, AlertKind.Sec60, AlertKind.Sec30, AlertKind.Sec10 }, h.Alerts);
        Assert.Equal(Enumerable.Range(1, 10).Reverse(), h.Beeps);
    }

    [Fact]
    public void 진행_중_정지는_그_회차를_끝낸다()
    {
        var h = Start(100);

        Assert.True(h.Hub.Countdown.Stop());
        h.RunUntil(Target.AddSeconds(5));

        Assert.Equal(0, h.Finished);
        Assert.False(h.Countdown.IsEnabled);
    }

    [Theory]
    [InlineData(0, "+00:00")]
    [InlineData(61, "+01:01")]
    [InlineData(3600, "+1:00:00")]
    public void 초과_표시_형식(int seconds, string expected)
        => Assert.Equal(expected, ShutdownDisplay.FormatOvertime(seconds));

    [Fact]
    public void 카운트다운_알림_문구는_종료라고_하지_않는다()
    {
        Assert.Equal("카운트다운 10분 남았습니다", ShutdownDisplay.CountdownMessage(600));
        Assert.Equal("카운트다운 30초 남았습니다", ShutdownDisplay.CountdownMessage(30));
    }
}

public class ShutdownPreemptsCountdownTests
{
    private static readonly DateTime ShutdownTarget = HubHarness.At(23, 30);

    // 카운트다운은 23:25에 끝나며 23:20부터 화면에 표시된다.
    private static HubHarness Start(int emphasisMinutes, int secondsBeforeShutdown, bool useColorCycle = true)
        => new(
            ShutdownTarget.AddSeconds(-secondsBeforeShutdown),
            HubHarness.ShutdownAt("23:30") with { EmphasisMinutes = emphasisMinutes, UseColorCycle = useColorCycle },
            HubHarness.CountdownAt(HubHarness.At(23, 25)) with { EmphasisMinutes = 15 });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 강조_분에_도달한_순간_카운트다운을_끝낸다(bool useColorCycle)
    {
        var h = Start(10, 602, useColorCycle);

        h.RunUntil(ShutdownTarget.AddSeconds(-601));
        Assert.Empty(h.PreemptedAt); // 직전
        Assert.True(h.Hub.Countdown.IsShowing);

        h.RunUntil(ShutdownTarget.AddSeconds(-600));
        Assert.Equal(new[] { ShutdownTarget.AddSeconds(-600) }, h.PreemptedAt); // 정각
        Assert.False(h.Hub.Countdown.IsShowing);
        Assert.False(h.Countdown.IsEnabled);

        h.RunUntil(ShutdownTarget.AddSeconds(-599));
        Assert.Single(h.PreemptedAt); // 직후
        Assert.Equal(ShutdownTarget, h.Hub.Shutdown.State.Target);
        Assert.True(h.Hub.Display().Look!.IsBold);
    }

    // 강조 시작이 2분보다 늦으면 종료의 초 카운트다운이 먼저 시작되므로 그 시점에 전환한다.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 강조가_1분이어도_종료_초_카운트다운이_시작되는_120초에_전환한다(bool useColorCycle)
    {
        var h = new HubHarness(
            ShutdownTarget.AddSeconds(-122),
            HubHarness.ShutdownAt("23:30") with { EmphasisMinutes = 1, UseColorCycle = useColorCycle },
            HubHarness.CountdownAt(HubHarness.At(23, 29)));

        h.RunUntil(ShutdownTarget.AddSeconds(-121));
        Assert.Empty(h.PreemptedAt); // 직전
        Assert.True(h.Hub.Countdown.IsShowing);

        h.RunUntil(ShutdownTarget.AddSeconds(-120));
        Assert.Equal(new[] { ShutdownTarget.AddSeconds(-120) }, h.PreemptedAt); // 정각
        Assert.True(h.Hub.Display().Stage.HasFlag(DisplayStage.Shutdown));
        Assert.StartsWith("120", h.Hub.Display().Look!.Text);

        h.RunUntil(ShutdownTarget.AddSeconds(-119));
        Assert.Single(h.PreemptedAt); // 직후
    }

    // 지금 테스트(시뮬레이션)는 연습이므로 실제 카운트다운을 건드리면 안 된다.
    [Fact]
    public void 시뮬레이션은_카운트다운을_끝내거나_저장값을_바꾸지_않는다()
    {
        var target = HubHarness.At(15, 5);
        var h = new HubHarness(HubHarness.At(15, 0), countdown: HubHarness.CountdownAt(target));
        var saved = h.Countdown;

        Assert.True(h.Hub.Shutdown.StartSimulation(TimeSpan.FromSeconds(125)));
        h.RunUntil(HubHarness.At(15, 2));

        Assert.False(h.Hub.IsShutdownDominant);
        Assert.Empty(h.PreemptedAt);
        Assert.Equal(saved, h.Countdown);
        Assert.Equal(target, h.Hub.Countdown.State.Target);
        Assert.True(h.Hub.Display().Stage.HasFlag(DisplayStage.Timer));
    }

    [Fact]
    public void 시뮬레이션_중에도_카운트다운은_알리고_끝까지_간다()
    {
        var h = new HubHarness(HubHarness.At(15, 0), countdown: HubHarness.CountdownAt(HubHarness.At(15, 1, 30)));
        h.Alerts.Clear();

        h.Hub.Shutdown.StartSimulation(TimeSpan.FromSeconds(125));
        h.RunUntil(HubHarness.At(15, 1, 31));

        Assert.Contains(AlertKind.Sec60, h.Alerts);
        Assert.Equal(1, h.Finished);
        Assert.True(h.Hub.Countdown.IsOvertime);
    }

    [Fact]
    public void 전환_뒤에는_종료_예약이_표시되고_카운트다운은_끝나지_않는다()
    {
        var h = Start(10, 602);

        h.RunUntil(HubHarness.At(23, 26));

        Assert.Equal(0, h.Finished);
        Assert.True(h.Hub.Display().Stage.HasFlag(DisplayStage.Shutdown));
    }

    [Fact]
    public void 사전_알림_시점에는_전환하지_않는다()
    {
        var h = Start(5, 602);

        h.RunUntil(ShutdownTarget.AddSeconds(-540));

        Assert.Empty(h.PreemptedAt);
        Assert.True(h.Hub.Display().Stage.HasFlag(DisplayStage.Timer));
    }

    [Fact]
    public void 강조_전에_종료_남은_시간_표시가_있어도_카운트다운을_보여준다()
    {
        var h = new HubHarness(
            HubHarness.At(23, 10),
            HubHarness.ShutdownAt("23:30") with { ShowRemaining = true, RemainingMinutes = 30 },
            HubHarness.CountdownAt(HubHarness.At(23, 14)));

        Assert.Equal(DisplayStage.Timer, h.Hub.Display().Stage & (DisplayStage.Timer | DisplayStage.Shutdown));
        Assert.Empty(h.PreemptedAt);
    }

    [Fact]
    public void 화면에_없던_카운트다운이_나중에_표시될_때도_끝내고_알림은_내지_않는다()
    {
        var h = new HubHarness(
            HubHarness.At(23, 21),
            HubHarness.ShutdownAt("23:30") with { EmphasisMinutes = 10 },
            HubHarness.CountdownAt(HubHarness.At(23, 40)) with { WarnMinutes = 15, EmphasisMinutes = 15 });
        h.Alerts.Clear();

        h.RunUntil(HubHarness.At(23, 26));

        Assert.Equal(new[] { HubHarness.At(23, 25) }, h.PreemptedAt);
        Assert.Empty(h.Alerts);
    }

    [Fact]
    public void 초과_표시_중이어도_종료가_우선한다()
    {
        var h = new HubHarness(
            HubHarness.At(23, 18),
            HubHarness.ShutdownAt("23:30") with { EmphasisMinutes = 10 },
            HubHarness.CountdownAt(HubHarness.At(23, 18, 5)));

        h.RunUntil(HubHarness.At(23, 20, 1));

        Assert.Single(h.PreemptedAt);
        Assert.False(h.Hub.Countdown.IsOvertime);
    }
}

public class SharedHotkeyRuleTests
{
    [Theory]
    [InlineData(false, false, CancelPromptKind.None)]
    [InlineData(true, false, CancelPromptKind.Shutdown)]
    [InlineData(false, true, CancelPromptKind.Countdown)]
    [InlineData(true, true, CancelPromptKind.Both)]
    public void 팝업_종류(bool isShutdown, bool isCountdown, CancelPromptKind expected)
        => Assert.Equal(expected, CancelPrompt.Decide(isShutdown, isCountdown));

    [Theory]
    [InlineData(299, 1000, SnoozeTarget.Shutdown)]
    [InlineData(1000, 299, SnoozeTarget.Countdown)]
    [InlineData(200, 100, SnoozeTarget.Shutdown)]
    [InlineData(300, 301, SnoozeTarget.TooEarly)]
    [InlineData(null, 300, SnoozeTarget.TooEarly)]
    [InlineData(null, 10, SnoozeTarget.Countdown)]
    [InlineData(null, null, SnoozeTarget.None)]
    public void 미루기_대상(int? shutdown, int? countdown, SnoozeTarget expected)
        => Assert.Equal(expected, SnoozeSelection.Choose(shutdown, countdown));

    [Fact]
    public void 미루기는_5분_미만_남은_쪽에만_적용된다()
    {
        var h = new HubHarness(
            HubHarness.At(14, 57), HubHarness.ShutdownAt("23:30"), HubHarness.CountdownAt(HubHarness.At(15, 0)));

        var result = h.Hub.TrySnooze();

        Assert.Equal(new HubSnooze(SnoozeTarget.Countdown, SnoozeResult.Done), result);
        Assert.Equal(HubHarness.At(15, 10), h.Hub.Countdown.State.Target);
        Assert.Equal(HubHarness.At(23, 30), h.Hub.Shutdown.State.Target);
    }

    [Fact]
    public void 취소가_허용되지_않은_종료_예약은_대상에서_뺀다()
    {
        var h = new HubHarness(
            HubHarness.At(23, 27),
            HubHarness.ShutdownAt("23:30") with { IsCancelAllowed = false, EmphasisMinutes = 1 },
            HubHarness.CountdownAt(HubHarness.At(23, 29)));

        Assert.Equal(CancelPromptKind.Countdown, h.Hub.CancelPrompt);
        Assert.Equal(SnoozeTarget.Countdown, h.Hub.TrySnooze().Target);
    }

    [Fact]
    public void 진행_중_판정은_알림_단계부터이고_초과_표시를_포함한다()
    {
        var h = new HubHarness(HubHarness.At(14, 0), countdown: HubHarness.CountdownAt(HubHarness.At(15, 0)));
        Assert.Equal(CancelPromptKind.None, h.Hub.CancelPrompt);

        h.JumpTo(HubHarness.At(14, 50));
        Assert.Equal(CancelPromptKind.Countdown, h.Hub.CancelPrompt);

        h.JumpTo(HubHarness.At(14, 59, 59));
        h.RunUntil(HubHarness.At(15, 5));
        Assert.Equal(CancelPromptKind.Countdown, h.Hub.CancelPrompt);
    }

    [Fact]
    public void 둘_다_진행_중이면_둘_다_묻는다()
    {
        var h = new HubHarness(
            HubHarness.At(23, 21), HubHarness.ShutdownAt("23:30"), HubHarness.CountdownAt(HubHarness.At(23, 29)));

        Assert.Equal(CancelPromptKind.Both, h.Hub.CancelPrompt);
    }
}

public class StageRevealTests
{
    private static ShutdownState State(int remaining)
        => new(ShutdownPhase.Armed, new DateTime(2026, 12, 7, 23, 30, 0), remaining, false);

    private static DisplayStage Stage(int remaining)
        => ShutdownDisplay.StageOf(State(remaining), new ShutdownSettings { ShowRemaining = true, RemainingMinutes = 30 });

    [Theory]
    [InlineData(1800, 300)] // 남은 시간 표시 중 숨김 → 강조 시작
    [InlineData(300, 120)]  // 강조 중 숨김 → 카운트다운 시작
    public void 표시_단계가_바뀌면_숨긴_시계가_다시_보인다(int hiddenAt, int next)
    {
        var hidden = new ClockVisibility().WithStage(Stage(hiddenAt)).Toggle();

        Assert.True(hidden.WithStage(Stage(next + 1)).IsHidden);
        Assert.False(hidden.WithStage(Stage(next)).IsHidden);
    }

    [Fact]
    public void 남은_시간_표시가_시작되면_숨겨_둔_시계가_보인다()
    {
        Assert.Equal(DisplayStage.None, Stage(1801));
        Assert.False(new ClockVisibility().Toggle().WithStage(Stage(1800)).IsHidden);
    }

    [Fact]
    public void 카운트다운에서_종료_예약으로_바뀌어도_다시_보인다()
    {
        var hidden = new ClockVisibility().WithStage(DisplayStage.Timer | DisplayStage.Emphasis).Toggle();

        Assert.False(hidden.WithStage(DisplayStage.Shutdown | DisplayStage.Emphasis).IsHidden);
    }
}

public class HotkeyReportTests
{
    [Fact]
    public void 지정_결과와_재등록_실패를_함께_보여준다()
    {
        var message = HotkeyReport.Message("지정했습니다.", new[] { "종료 미루기", "종료 취소/정지" });

        Assert.Equal("지정했습니다. 다른 프로그램이 사용 중이라 등록하지 못한 단축키: 종료 미루기, 종료 취소/정지", message);
    }

    [Fact]
    public void 한쪽만_있으면_그것만_보여준다()
    {
        Assert.Equal("지정했습니다.", HotkeyReport.Message("지정했습니다.", Array.Empty<string>()));
        Assert.StartsWith("다른 프로그램이", HotkeyReport.Message("", new[] { "종료 미루기" }));
    }
}

public sealed class CountdownConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameClockTests_" + Guid.NewGuid().ToString("N"));
    private string ConfigPath => Path.Combine(_dir, "config.json");

    public CountdownConfigTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private ConfigService Load(string json)
    {
        File.WriteAllText(ConfigPath, json);
        var service = new ConfigService(ConfigPath);
        service.Load();
        return service;
    }

    [Theory]
    [InlineData("""{ "shutdown": { "time": "22:00" } }""")]
    [InlineData("""{ "countdown": null }""")]
    public void 구버전_설정은_카운트다운_OFF다(string json)
    {
        using var service = Load(json);

        Assert.False(service.Current.Countdown.IsEnabled);
        Assert.Equal(5, service.Current.Countdown.EmphasisMinutes);
        Assert.Equal(new SoundSpec { Value = "Asterisk" }, service.Current.Countdown.FinishSound);
    }

    [Fact]
    public void 카운트다운은_항상_정지할_수_있고_범위를_보정한다()
    {
        using var service = Load("""
            { "countdown": { "isEnabled": true, "time": "9:00", "isCancelAllowed": false, "isForce": true,
                             "warnMinutes": 1, "finishSound": { "kind": "file", "value": "C:\\없음.wav" } } }
            """);

        var countdown = service.Current.Countdown;
        Assert.True(countdown.IsCancelAllowed);
        Assert.False(countdown.IsForce);
        Assert.Equal("09:00", countdown.Time);
        Assert.Equal(5, countdown.WarnMinutes);
        Assert.Equal(new CountdownSettings().FinishSound, countdown.FinishSound);
    }

    [Fact]
    public void 저장_후_다시_읽으면_유지되고_종료_예약과_섞이지_않는다()
    {
        var position = new OverlayPosition { Anchor = Anchor.BottomRight, OffsetX = 1, OffsetY = 2 };
        using (var service = Load("""{ "shutdown": { "time": "22:00" } }"""))
        {
            service.Update(c => c with
            {
                Countdown = c.Countdown with
                {
                    Time = "07:30", Position = position, FinishSound = new SoundSpec { Value = "Beep" },
                },
            });
        }

        using var reloaded = new ConfigService(ConfigPath);
        reloaded.Load();

        Assert.Equal("07:30", reloaded.Current.Countdown.Time);
        Assert.Equal(position, reloaded.Current.Countdown.Position);
        Assert.Equal("Beep", reloaded.Current.Countdown.FinishSound.Value);
        Assert.Equal("22:00", reloaded.Current.Shutdown.Time);
        Assert.Null(reloaded.Current.Shutdown.Position);
    }
}

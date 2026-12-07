using System.Collections.Generic;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

public class ShutdownInputTests
{
    [Fact]
    public void timer_모드는_숨겨진_시각이_잘못돼도_예약을_끄지_않는다()
    {
        var settings = new ShutdownSettings { IsEnabled = true, Mode = ShutdownMode.Timer, Time = "" };

        var result = ShutdownNormalizer.Normalize(settings, _ => true);

        Assert.True(result.IsEnabled);
        Assert.Equal("23:30", result.Time);
    }

    [Theory]
    [InlineData("1", "30", 90)]
    [InlineData(" 0 ", "6", 6)]
    [InlineData("2", "0", 120)]
    public void 타이머_입력은_0_이상의_정수를_분으로_합친다(string hours, string minutes, int expected)
        => Assert.Equal(expected, ShutdownForm.ParseTimerMinutes(hours, minutes));

    [Theory]
    [InlineData("1.5", "30")]
    [InlineData("1시간", "30")]
    [InlineData("1", "-50")]
    [InlineData("-1", "90")]
    [InlineData("", "30")]
    [InlineData("1", "99999999999")]
    public void 타이머_입력이_하나라도_잘못되면_거부한다(string hours, string minutes)
        => Assert.Null(ShutdownForm.ParseTimerMinutes(hours, minutes));
}

public class ShutdownAlertHintTests
{
    private static string Hint(bool isDryRun = false, bool isSimulation = false, bool isSandbox = false, bool canCancel = true)
        => ShutdownDisplay.AlertHint(
            new ShutdownSettings { IsDryRun = isDryRun, IsCancelAllowed = canCancel }, isSimulation, isSandbox);

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void 실제로_끄지_않는_실행은_드라이런으로_표시한다(bool isDryRun, bool isSimulation, bool isSandbox)
        => Assert.StartsWith("(드라이런)", Hint(isDryRun, isSimulation, isSandbox));

    [Fact]
    public void 실제_예약은_단축키만_안내한다()
        => Assert.Equal("Ctrl+Alt+S 10분 미루기 · Ctrl+Alt+C 취소", Hint());

    [Fact]
    public void 취소_불가면_안내가_없다()
        => Assert.Equal("", Hint(canCancel: false));
}

public class WindowsAudioOutputTests
{
    [Fact]
    public void 열_수_없는_경로는_예외_대신_실패를_알린다()
    {
        var failures = new List<string>();

        new WindowsAudioOutput().PlayFile("잘못된\0경로.wav", 0.5, failures.Add);

        Assert.Single(failures);
    }
}

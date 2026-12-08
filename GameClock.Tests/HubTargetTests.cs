using GameClock.Core;

using Xunit;

using static GameClock.Tests.HubHarness;

namespace GameClock.Tests;

/// <summary>취소/정지 팝업에 답했을 때, 물어본 그 회차만 멈추는지 확인한다.</summary>
public class HubTargetTests
{
    // 14:58에 둘 다 알림 단계지만, 종료 예약(15:06)은 강조 시점(3분 전) 전이라 카운트다운이 남아 있다.
    private static HubHarness Both()
        => new(At(14, 58), ShutdownAt("15:06") with { WarnMinutes = 10, EmphasisMinutes = 3 }, CountdownAt(At(15, 0)));

    [Fact]
    public void 고른_쪽만_멈춘다()
    {
        var h = new HubHarness(At(14, 58), countdown: CountdownAt(At(15, 0)));
        var asked = h.Hub.Targets;

        Assert.True(h.Hub.Apply(CancelAction.Countdown, asked));

        Assert.Null(h.Hub.Countdown.Identity);
    }

    [Fact]
    public void 아니오는_아무것도_멈추지_않는다()
    {
        var h = Both();

        Assert.False(h.Hub.Apply(CancelAction.None, h.Hub.Targets));
    }

    [Fact]
    public void 묻는_사이에_카운트다운이_0초를_지나도_같은_회차다()
    {
        var h = new HubHarness(At(14, 59, 50), countdown: CountdownAt(At(15, 0)));
        var asked = h.Hub.Targets;
        h.RunUntil(At(15, 0, 5));

        Assert.True(h.Hub.IsUnchanged(CancelPromptKind.Countdown, asked));
        Assert.True(h.Hub.Apply(CancelAction.Countdown, asked));
        Assert.False(h.Hub.Countdown.IsOvertime);
    }

    [Fact]
    public void 물어본_회차가_끝났으면_다음_예약을_취소하지_않는다()
    {
        var h = new HubHarness(At(14, 59, 50), ShutdownAt("15:00"));
        var asked = h.Hub.Targets;
        h.RunUntil(At(15, 0, 5));

        Assert.False(h.Hub.IsUnchanged(CancelPromptKind.Shutdown, asked));
        Assert.False(h.Hub.Apply(CancelAction.Shutdown, asked));
        Assert.Equal(At(15, 0, 0, day: 8), h.Hub.Shutdown.State.Target);
    }

    [Fact]
    public void 둘_다_물었으면_한쪽만_끝나도_팝업은_낡은_것이다()
    {
        var h = Both();
        var asked = h.Hub.Targets;
        Assert.Equal(CancelPromptKind.Both, h.Hub.CancelPrompt);

        h.Hub.Countdown.Stop();
        h.Hub.Tick();

        Assert.False(h.Hub.IsUnchanged(CancelPromptKind.Both, asked));
        Assert.True(h.Hub.IsUnchanged(CancelPromptKind.Shutdown, asked));
    }

    [Fact]
    public void 단축키는_취소할_것이_있을_때만_점유한다()
    {
        Assert.False(new HubHarness(At(10, 0)).Hub.WantsHotkeys);
        Assert.True(new HubHarness(At(10, 0), countdown: CountdownAt(At(15, 0))).Hub.WantsHotkeys);
        var locked = ShutdownAt("15:00") with { IsCancelAllowed = false };
        Assert.False(new HubHarness(At(10, 0), locked).Hub.WantsHotkeys);

        var over = new HubHarness(At(14, 59, 59), countdown: CountdownAt(At(15, 0)));
        over.RunUntil(At(15, 0, 3));
        Assert.True(over.Hub.WantsHotkeys);
    }

    [Fact]
    public void 초과_중의_상태_문구는_초과_시간을_보여준다()
    {
        var h = new HubHarness(At(14, 59, 59), countdown: CountdownAt(At(15, 0)));
        h.RunUntil(At(15, 0, 12));

        Assert.Equal("카운트다운 종료 (+00:12)", h.Hub.Countdown.StatusText(h.Now));
    }
}

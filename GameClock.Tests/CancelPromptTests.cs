using System.Linq;

using GameClock.Core;

using Xunit;

namespace GameClock.Tests;

public class CancelPromptSpecTests
{
    [Fact]
    public void 종료_예약만_진행_중이면_예_아니오로_묻는다()
    {
        var spec = CancelPrompt.Spec(CancelPromptKind.Shutdown)!;

        Assert.Equal("종료 예약을 취소하시겠습니까?", spec.Message);
        Assert.Equal(new[] { "예", "아니오" }, spec.Choices);
        Assert.Equal(new[] { CancelAction.Shutdown, CancelAction.None }, spec.Actions);
        Assert.Equal((0, 1), (spec.DefaultIndex, spec.EscapeIndex));
    }

    [Fact]
    public void 카운트다운만_진행_중이면_정지를_묻는다()
    {
        var spec = CancelPrompt.Spec(CancelPromptKind.Countdown)!;

        Assert.Equal("카운트 다운을 정지 하시겠습니까?", spec.Message);
        Assert.Equal(new[] { "예", "아니오" }, spec.Choices);
        Assert.Equal(new[] { CancelAction.Countdown, CancelAction.None }, spec.Actions);
    }

    [Fact]
    public void 둘_다_진행_중이면_고르게_하고_Enter와_Esc는_아무것도_멈추지_않는다()
    {
        var spec = CancelPrompt.Spec(CancelPromptKind.Both)!;

        Assert.Equal("어떤 기능의 작업을 취소/정지 하시겠습니까?", spec.Message);
        Assert.Equal(new[] { "종료 예약", "카운트다운", "취소" }, spec.Choices);
        Assert.Equal(new[] { CancelAction.Shutdown, CancelAction.Countdown, CancelAction.None }, spec.Actions);
        Assert.Equal(CancelAction.None, spec.Actions[spec.DefaultIndex]);
        Assert.Equal(CancelAction.None, spec.Actions[spec.EscapeIndex]);
    }

    [Fact]
    public void 진행_중인_것이_없으면_팝업이_없다()
        => Assert.Null(CancelPrompt.Spec(CancelPromptKind.None));
}

using GameClock.Core;
using GameClock.Views;

namespace GameClock.Services;

// 취소/정지 단축키의 확인 팝업.
public sealed partial class ShutdownCoordinator
{
    private ChoiceWindow? _prompt;
    private CancelPromptKind _promptKind;
    private HubTargets? _promptTargets;

    // 팝업이 떠 있어도 타이머는 계속 돌며, 0초가 되면 답과 무관하게 진행한다.
    private void AskCancel()
    {
        if (_prompt is not null)
        {
            _prompt.Activate();
            return;
        }

        var kind = _hub.CancelPrompt;
        if (kind == CancelPromptKind.Countdown && _hub.Session is not null)
        {
            AskTaskStop();
            return;
        }

        if (Core.CancelPrompt.Spec(kind) is not { } spec)
        {
            var isLocked = !_hub.IsShutdownCancellable
                && ShutdownDisplay.IsInProgress(_hub.Shutdown.State, _config.Current.Shutdown);
            Notice(isLocked ? "취소가 허용되지 않은 예약입니다." : "지금 취소/정지할 진행 중인 작업이 없습니다.");
            return;
        }

        var asked = _hub.Targets;
        _promptKind = kind;
        _promptTargets = asked;
        _prompt = new ChoiceWindow(spec.Message, spec.Choices, spec.DefaultIndex, spec.EscapeIndex);
        _prompt.Closed += (_, _) => _prompt = null;
        _prompt.Chosen += index => Answer(spec.Actions[index], asked);
        _prompt.ShowOn(_controller.ActiveMonitor);
    }

    // 답하기 전에 그 회차가 이미 끝났다면 다음 예약은 건드리지 않는다.
    private void Answer(CancelAction action, HubTargets asked)
    {
        if (action == CancelAction.Countdown && _hub.Session is not null)
        {
            if (_hub.Countdown.Identity == asked.Countdown) AskTaskStop();
            return;
        }

        if (!_hub.Apply(action, asked)) return;

        if (action == CancelAction.Shutdown) CloseAlert();
        else CloseCountdownAlert();
        Publish();
        _tray.ShowBalloon(action == CancelAction.Shutdown ? "이번 종료를 취소했습니다." : "카운트다운을 정지했습니다.");
    }

    private void CloseStalePrompt()
    {
        if (_prompt is not null && _promptTargets is { } asked && !_hub.IsUnchanged(_promptKind, asked)) _prompt.Close();
    }
}

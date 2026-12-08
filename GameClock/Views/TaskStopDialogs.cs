using System;
using System.Windows;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Services;

namespace GameClock.Views;

/// <summary>정지 알림창을 한 번에 하나씩 띄운다.</summary>
/// <param name="cancelLabel">아무것도 쓰지 않는 버튼의 이름.</param>
internal sealed class TaskStopDialogs(Func<PxRect> monitor, string cancelLabel) : ITaskStopDialogs
{
    private Window? _window;

    public bool IsOpen => _window is not null;

    public void Activate() => _window?.Activate();

    public void Close() => _window?.Close();

    // Enter·Esc·Space는 실수로 계정에 쓰지 않도록 아무것도 하지 않는 쪽이다.
    public void AskAction(Func<string> message, Action<TaskStopChoice> answer)
    {
        var window = new ChoiceWindow(message(), new[] { "할일 완료 처리", "집중 기록만", cancelLabel }, 2, 2);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => window.Message = message();
        window.Closed += (_, _) => timer.Stop();
        window.Chosen += index => answer((TaskStopChoice)index);
        Track(window);
        window.ShowOn(monitor());
        timer.Start();
    }

    public void AskFocus(string message, Action<FocusConfirm> answer)
    {
        var window = new ChoiceWindow(message, new[] { "수정", "기록", cancelLabel }, 2, 2);
        window.Chosen += index => answer((FocusConfirm)index);
        Track(window);
        window.ShowOn(monitor());
    }

    public void AskMinutes(string message, int minutes, Action<int?> answer)
    {
        var window = new MinutesWindow(message, minutes);
        window.Answered += answer;
        Track(window);
        window.ShowOn(monitor());
    }

    private void Track(Window window)
    {
        _window = window;
        window.Closed += (_, _) => { if (_window == window) _window = null; };
    }
}

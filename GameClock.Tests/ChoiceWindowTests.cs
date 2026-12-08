using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Views;

using Xunit;

namespace GameClock.Tests;

/// <summary>팝업을 화면 밖에 띄우고 실제 WPF 입력 경로로 Enter/Esc를 넣어 본다.</summary>
public class ChoiceWindowTests
{
    private static readonly PxRect OffScreen = new(-32000, -32000, 800, 600);

    private static List<int> Press(Key key, int defaultIndex, int escapeIndex, params string[] choices)
    {
        var chosen = new List<int>();
        RunSta(() =>
        {
            var window = new ChoiceWindow("질문", choices, defaultIndex, escapeIndex);
            window.Chosen += chosen.Add;
            window.ShowOn(OffScreen);
            var source = PresentationSource.FromVisual(window)!;
            InputManager.Current.ProcessInput(
                new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key)
                {
                    RoutedEvent = Keyboard.KeyDownEvent,
                });
            window.Close();
        });
        return chosen;
    }

    internal static void RunSta(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    [Fact]
    public void Enter는_기본_선택이다()
        => Assert.Equal(new[] { 0 }, Press(Key.Enter, 0, 1, "예", "아니오"));

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Escape)]
    public void 세_버튼_팝업은_Enter와_Esc_모두_취소다(Key key)
        => Assert.Equal(new[] { 2 }, Press(key, 2, 2, "종료 예약", "카운트다운", "취소"));

    [Fact]
    public void Esc는_아니오다()
        => Assert.Equal(new[] { 1 }, Press(Key.Escape, 0, 1, "예", "아니오"));
}

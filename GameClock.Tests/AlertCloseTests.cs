using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

using GameClock.Core;
using GameClock.Views;

using Xunit;

using Button = System.Windows.Controls.Button;

namespace GameClock.Tests;

/// <summary>알림창과 선택 팝업의 X 버튼. 창은 화면 밖에 띄운다.</summary>
public class AlertCloseTests
{
    private const long Transparent = 0x00000020L;
    private const long NoActivate = 0x08000000L;

    private static readonly PxRect OffScreen = new(-32000, -32000, 1600, 900);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtrW(IntPtr hWnd, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    private static IntPtr Handle(Window window) => new WindowInteropHelper(window).Handle;

    private static long ExStyle(Window window) => GetWindowLongPtrW(Handle(window), -20).ToInt64();

    private static Rect Bounds(Window window)
    {
        Assert.True(GetWindowRect(Handle(window), out var rect));
        return rect;
    }

    private static Window CloseWindowOf(AlertWindow alert) => Assert.Single(alert.OwnedWindows.Cast<Window>());

    private static void ClickClose(Window window)
        => ((Button)window.FindName("BtnClose")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public void 알림창_X는_그_알림창만_닫는다()
        => ChoiceWindowTests.RunSta(() =>
        {
            var shutdown = new AlertWindow("1분 전", "", 60);
            var countdown = new AlertWindow("카운트다운 1분 전", "", 60);
            var isShutdownClosed = false;
            var isCountdownClosed = false;
            var isXClosed = false;
            shutdown.Closed += (_, _) => isShutdownClosed = true;
            countdown.Closed += (_, _) => isCountdownClosed = true;
            shutdown.ShowOn(OffScreen);
            countdown.ShowOn(OffScreen, 28);
            var x = CloseWindowOf(shutdown);
            x.Closed += (_, _) => isXClosed = true;

            ClickClose(x);

            Assert.True(isShutdownClosed);
            Assert.True(isXClosed);
            Assert.False(isCountdownClosed);
            shutdown.Close(); // 조정자가 이미 닫힌 알림창을 다시 닫아도 문제가 없어야 한다.
            countdown.Close();
        });

    [Fact]
    public void 깜박이는_종료_알림에도_X가_있다()
        => ChoiceWindowTests.RunSta(() =>
        {
            var alert = AlertWindow.ForCountdownFinish("Ctrl+Alt+C 정지");
            alert.ShowOn(OffScreen);

            Assert.IsAssignableFrom<Button>(CloseWindowOf(alert).FindName("BtnClose"));
            alert.Close();
        });

    [Fact]
    public void X는_포커스를_뺏지_않고_눌리며_본문은_클릭이_통과한다()
        => ChoiceWindowTests.RunSta(() =>
        {
            var alert = new AlertWindow("10초 전", "", 60);
            alert.ShowOn(OffScreen);
            var x = CloseWindowOf(alert);

            Assert.NotEqual(0, ExStyle(alert) & Transparent);
            Assert.NotEqual(0, ExStyle(alert) & NoActivate);
            Assert.Equal(0, ExStyle(x) & Transparent);
            Assert.NotEqual(0, ExStyle(x) & NoActivate);
            Assert.False(x.ShowActivated);
            Assert.False(((Button)x.FindName("BtnClose")).Focusable);
            alert.Close();
        });

    [Fact]
    public void X는_알림창_오른쪽_위에_놓인다()
        => ChoiceWindowTests.RunSta(() =>
        {
            var alert = new AlertWindow("2분 전", "Ctrl+Alt+C 취소", 60);
            alert.ShowOn(OffScreen);
            var body = Bounds(alert);
            var x = Bounds(CloseWindowOf(alert));

            Assert.InRange(x.Left, (body.Left + body.Right) / 2, body.Right);
            Assert.InRange(x.Right, x.Left + 1, body.Right);
            Assert.InRange(x.Top, body.Top, (body.Top + body.Bottom) / 2);
            alert.Close();
        });

    [Theory]
    [InlineData(CancelPromptKind.Shutdown)]
    [InlineData(CancelPromptKind.Countdown)]
    [InlineData(CancelPromptKind.Both)]
    public void 취소_확인_팝업의_X는_아무것도_멈추지_않는다(CancelPromptKind kind)
        => ChoiceWindowTests.RunSta(() =>
        {
            var spec = CancelPrompt.Spec(kind)!;
            var window = new ChoiceWindow(spec.Message, spec.Choices, spec.DefaultIndex, spec.EscapeIndex);
            int? chosen = null;
            window.Chosen += index => chosen = index;
            window.ShowOn(OffScreen);

            ClickClose(window);

            Assert.Equal(spec.EscapeIndex, chosen);
            Assert.Equal(CancelAction.None, spec.Actions[chosen!.Value]);
            Assert.False(window.IsVisible);
        });

    [Fact]
    public void 시간_수정창의_X는_취소다()
        => ChoiceWindowTests.RunSta(() =>
        {
            var window = new MinutesWindow("할일", 30);
            var answers = 0;
            int? minutes = -1;
            window.Answered += value =>
            {
                answers++;
                minutes = value;
            };
            window.ShowOn(OffScreen);

            ClickClose(window);

            Assert.Equal(1, answers);
            Assert.Null(minutes);
        });
}

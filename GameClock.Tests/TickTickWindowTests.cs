using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using GameClock.Core;
using GameClock.Services;
using GameClock.Views;

using Xunit;

using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using ListBox = System.Windows.Controls.ListBox;
using TextBox = System.Windows.Controls.TextBox;

namespace GameClock.Tests;

/// <summary>TickTick 화면을 화면 밖에 띄워 확인한다.</summary>
public class TickTickWindowTests
{
    private static readonly PxRect OffScreen = new(-32000, -32000, 800, 600);

    private static T Find<T>(FrameworkElement root, string name) where T : class
        => root.FindName(name) as T ?? throw new InvalidOperationException(name);

    private static void Click(FrameworkElement root, string name)
        => Find<Button>(root, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Press(Window window, Key key)
        => InputManager.Current.ProcessInput(new KeyEventArgs(
            Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, Environment.TickCount, key)
        {
            RoutedEvent = Keyboard.KeyDownEvent,
        });

    [Theory]
    [InlineData(Key.Enter, 30)]
    [InlineData(Key.Escape, null)]
    public void 분_입력창은_Enter가_확인_Esc가_취소다(Key key, int? expected)
    {
        var answers = new List<int?>();
        ChoiceWindowTests.RunSta(() =>
        {
            var window = new MinutesWindow("할일\n총 집중시간 0:30:00", 30);
            window.Answered += answers.Add;
            window.ShowOn(OffScreen);
            Press(window, key);
            window.Close();
        });

        Assert.Equal(new[] { expected }, answers);
    }

    [Fact]
    public void 분_입력이_잘못되면_닫지_않고_안내한다()
    {
        var answers = new List<int?>();
        ChoiceWindowTests.RunSta(() =>
        {
            var window = new MinutesWindow("할일", 30);
            window.Answered += answers.Add;
            window.ShowOn(OffScreen);

            Find<TextBox>(window, "TxtMinutes").Text = "721";
            Click(window, "BtnOk");
            Assert.True(window.IsVisible);
            Assert.NotEqual("", Find<TextBlock>(window, "TxtError").Text);

            Find<TextBox>(window, "TxtMinutes").Text = "720";
            Click(window, "BtnOk");
        });

        Assert.Equal(new int?[] { 720 }, answers);
    }

    private static TickTickPickerWindow Picker(Func<Task<IReadOnlyList<TimedTask>>> load, List<TimedTask> started)
    {
        var window = new TickTickPickerWindow(load);
        window.StartRequested += started.Add;
        window.ShowOn(OffScreen);
        return window;
    }

    [Fact]
    public void 선택창은_지난_할일을_시작하지_않고_안내한다()
    {
        var now = DateTime.Now;
        var past = new TimedTask("a", "p", "지난 일", now.AddHours(-2), now.AddHours(-1));
        var next = new TimedTask("b", "p", "남은 일", now.AddHours(-1), now.AddHours(1));
        var started = new List<TimedTask>();
        ChoiceWindowTests.RunSta(() =>
        {
            var window = Picker(() => Task.FromResult<IReadOnlyList<TimedTask>>(new[] { past, next }), started);
            var list = Find<ListBox>(window, "TaskList");
            Assert.Equal(2, list.Items.Count);
            Assert.Equal(1, list.SelectedIndex); // 아직 남은 첫 할일
            Assert.Equal("남은 일", Find<TextBlock>(window, "TxtTitle").Text);
            Assert.Equal("2시간", Find<TextBlock>(window, "TxtDuration").Text);

            list.SelectedIndex = 0;
            Click(window, "BtnStart");
            Assert.Contains("이미 끝 시각이 지났습니다", Find<TextBlock>(window, "TxtStatus").Text);
            Assert.Empty(started);

            list.SelectedIndex = 1;
            Click(window, "BtnStart");
            Assert.False(window.IsVisible);
        });

        Assert.Equal(new[] { next }, started);
    }

    [Fact]
    public void 선택창은_불러오지_못한_이유를_보여준다()
    {
        ChoiceWindowTests.RunSta(() =>
        {
            var window = Picker(
                () => Task.FromException<IReadOnlyList<TimedTask>>(new TickTickException("TickTick에 연결하지 못했습니다.")),
                new List<TimedTask>());

            Assert.Equal("TickTick에 연결하지 못했습니다.", Find<TextBlock>(window, "TxtStatus").Text);
            Assert.False(Find<Button>(window, "BtnStart").IsEnabled);
            window.Close();
        });
    }

    [Fact]
    public void 탭은_저장한_토큰을_다시_보여주지_않는다()
    {
        const string token = "fake-token-for-test-1234";
        var directory = Path.Combine(Path.GetTempPath(), "GameClockTests_" + Guid.NewGuid().ToString("N"));
        var store = new TickTickTokenStore(Path.Combine(directory, TickTickTokenStore.FileName));
        try
        {
            ChoiceWindowTests.RunSta(() =>
            {
                var tab = new TickTickTab();
                tab.Initialize(store, new FakeTickTick());
                var input = Find<PasswordBox>(tab, "PwdToken");

                input.Password = token;
                Click(tab, "BtnSave");

                Assert.Equal("", input.Password);
                Assert.Contains("····1234", Find<TextBlock>(tab, "TxtSaved").Text);
                Assert.Equal(token, store.Load());

                Click(tab, "BtnCheck");
                Assert.Contains("연결됨", Find<TextBlock>(tab, "TxtState").Text);

                Click(tab, "BtnDelete");
                Assert.Contains("없음", Find<TextBlock>(tab, "TxtSaved").Text);
                Assert.Null(store.Load());
            });
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

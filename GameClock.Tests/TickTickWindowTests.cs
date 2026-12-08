using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Services;
using GameClock.Views;

using Xunit;

using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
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
        var window = new TickTickPickerWindow(
            async _ => new PickerTasks(await load(), Array.Empty<TimedTask>(), null));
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

    private static readonly TimedTask Upcoming =
        new("b", "p", "남은 일", DateTime.Now.AddHours(-1), DateTime.Now.AddHours(1));

    private static readonly TimedTask Late =
        new("c", "p", "기능 점검", DateTime.Now.AddDays(-3), DateTime.Now.AddDays(-3), IsOverdue: true);

    private static Func<CancellationToken, Task<PickerTasks>> Loads(
        TimedTask[] overdue, string? warning = null, Action? onLoad = null)
        => _ =>
        {
            onLoad?.Invoke();
            return Task.FromResult(new PickerTasks(new[] { Upcoming }, overdue, warning));
        };

    private static TickTickPickerWindow OverduePicker(
        Func<CancellationToken, Task<PickerTasks>> load, bool isShown, List<TimedTask>? started = null,
        List<bool>? toggles = null)
    {
        var window = new TickTickPickerWindow(load, isShown);
        window.StartRequested += task => started?.Add(task);
        window.OverdueToggled += isOn => toggles?.Add(isOn);
        window.ShowOn(OffScreen);
        return window;
    }

    private static string[] Labels(Window window)
        => Find<ListBox>(window, "TaskList").Items.Cast<ListBoxItem>().Select(item => (string)item.Content).ToArray();

    private static string Text(Window window, string name) => Find<TextBlock>(window, name).Text;

    [Fact]
    public void 토글을_끄면_오늘_목록만이다()
    {
        ChoiceWindowTests.RunSta(() =>
        {
            var window = OverduePicker(Loads(new[] { Late }), isShown: false);

            Assert.False(Find<CheckBox>(window, "ChkOverdue").IsChecked);
            Assert.Equal(new[] { TaskText.Row(Upcoming, DateTime.Now) }, Labels(window));
            window.Close();
        });
    }

    [Fact]
    public void 토글을_켜면_구분선_아래에_기한_지난_할일을_보여주고_끄면_되돌린다()
    {
        var toggles = new List<bool>();
        var loads = 0;
        ChoiceWindowTests.RunSta(() =>
        {
            var window = OverduePicker(Loads(new[] { Late }, onLoad: () => loads++), isShown: false, toggles: toggles);
            var check = Find<CheckBox>(window, "ChkOverdue");
            var list = Find<ListBox>(window, "TaskList");

            check.IsChecked = true;
            Assert.Equal(
                new[] { TaskText.Row(Upcoming, DateTime.Now), "───────────────", TaskText.OverdueRow(Late) },
                Labels(window));
            Assert.Equal(new[] { true, false, true }, list.Items.Cast<ListBoxItem>().Select(item => item.IsEnabled));
            Assert.Equal(0, list.SelectedIndex); // 고른 할일은 그대로

            check.IsChecked = false;
            Assert.Single(Labels(window));
            window.Close();
        });

        Assert.Equal(new[] { true, false }, toggles);
        Assert.Equal(1, loads); // 토글은 다시 조회하지 않는다
    }

    [Fact]
    public void 기한_지난_할일이_없으면_안내_줄을_보여주고_고를_수_없다()
    {
        ChoiceWindowTests.RunSta(() =>
        {
            var window = OverduePicker(Loads(Array.Empty<TimedTask>()), isShown: true);
            var list = Find<ListBox>(window, "TaskList");

            Assert.Equal(
                new[] { TaskText.Row(Upcoming, DateTime.Now), "───────────────", "기한 지난 할 일이 없습니다" },
                Labels(window));
            Assert.False(((ListBoxItem)list.Items[1]).IsEnabled);
            Assert.False(((ListBoxItem)list.Items[2]).IsEnabled);

            list.SelectedIndex = 2;
            Assert.False(Find<Button>(window, "BtnStart").IsEnabled);
            Assert.Equal("", Text(window, "TxtTitle"));
            window.Close();
        });
    }

    [Fact]
    public void 기한_지난_할일은_마감과_지난_기간을_보여주고_바로_시작한다()
    {
        var started = new List<TimedTask>();
        ChoiceWindowTests.RunSta(() =>
        {
            var window = OverduePicker(Loads(new[] { Late }), isShown: true, started);
            Find<ListBox>(window, "TaskList").SelectedIndex = 2;

            Assert.Equal("기능 점검", Text(window, "TxtTitle"));
            Assert.Equal("마감", Text(window, "LblPeriod"));
            Assert.Equal(TaskText.Deadline(Late), Text(window, "TxtPeriod"));
            Assert.Equal("기한 지남 3일", Text(window, "TxtRemaining"));
            Assert.Equal(Visibility.Collapsed, Find<TextBlock>(window, "TxtDuration").Visibility);

            Click(window, "BtnStart");
            Assert.False(window.IsVisible);
        });

        Assert.Equal(new[] { Late }, started);
    }

    [Fact]
    public void 토글은_밀어서_켜고_끄는_스위치_모양이다()
    {
        ChoiceWindowTests.RunSta(() =>
        {
            var window = OverduePicker(Loads(Array.Empty<TimedTask>()), isShown: false);
            var check = Find<CheckBox>(window, "ChkOverdue");
            var thumb = (FrameworkElement)check.Template.FindName("SwitchThumb", check);

            Assert.Equal("기한 지난 할 일", check.Content);
            Assert.NotNull(check.Template.FindName("SwitchTrack", check));
            Assert.Equal(HorizontalAlignment.Left, thumb.HorizontalAlignment);

            check.IsChecked = true;
            window.UpdateLayout();
            Assert.Equal(HorizontalAlignment.Right, thumb.HorizontalAlignment);
            window.Close();
        });
    }

    // 일부만 읽었으면 "없습니다"라고 단정하지 않는다.
    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 1)]
    public void 일부만_불러오면_받은_할일은_보여주고_이유를_알린다(bool hasOverdue, int rows)
    {
        ChoiceWindowTests.RunSta(() =>
        {
            var overdue = hasOverdue ? new[] { Late } : Array.Empty<TimedTask>();
            var window = OverduePicker(Loads(overdue, "일부를 불러오지 못했습니다."), isShown: true);
            var list = Find<ListBox>(window, "TaskList");

            Assert.Equal(rows, list.Items.Count);
            list.SelectedIndex = rows - 1; // 고른 뒤에도 안내는 남는다
            Assert.Equal("일부를 불러오지 못했습니다.", Text(window, "TxtStatus"));
            window.Close();
        });
    }

    [Fact]
    public void 창을_닫으면_조회에_중단을_알리고_늦은_결과는_버린다()
    {
        ChoiceWindowTests.RunSta(() =>
        {
            CancellationToken token = default;
            var pending = new TaskCompletionSource<PickerTasks>();
            var window = OverduePicker(cancel => { token = cancel; return pending.Task; }, isShown: true);
            Assert.False(token.IsCancellationRequested);

            window.Close();
            Assert.True(token.IsCancellationRequested);

            pending.SetResult(new PickerTasks(new[] { Upcoming }, Array.Empty<TimedTask>(), null));
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Assert.Empty(Find<ListBox>(window, "TaskList").Items);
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

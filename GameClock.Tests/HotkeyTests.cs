using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

/// <summary>RegisterHotKey 흉내: 같은 조합을 두 번 등록하거나 다른 프로그램이 점유한 조합은 실패한다.</summary>
internal sealed class FakeHotkeyRegistrar : IHotkeyRegistrar
{
    private readonly Dictionary<int, HotkeyGesture> _registered = new();

    public HashSet<string> TakenByOthers { get; } = new();

    public IReadOnlyList<string> Registered => _registered.Values.Select(g => g.ToString()).OrderBy(t => t).ToList();

    public event Action<int>? Pressed;

    public bool Register(int id, HotkeyGesture gesture)
    {
        if (TakenByOthers.Contains(gesture.ToString()) || _registered.ContainsKey(id) || _registered.ContainsValue(gesture))
            return false;

        _registered[id] = gesture;
        return true;
    }

    public void Unregister(int id) => _registered.Remove(id);

    public void Press(string gesture)
    {
        foreach (var (id, _) in _registered.Where(p => p.Value.ToString() == gesture).ToList()) Pressed?.Invoke(id);
    }
}

internal static class Gestures
{
    public static HotkeyGesture Of(string text)
        => HotkeyGesture.TryParse(text, out var gesture) ? gesture : throw new ArgumentException(text);
}

public class HotkeyGestureTests
{
    [Theory]
    [InlineData("Ctrl+Alt+T", "Ctrl+Alt+T")]
    [InlineData(" alt + ctrl + t ", "Ctrl+Alt+T")]
    [InlineData("Ctrl+Shift+F5", "Ctrl+Shift+F5")]
    [InlineData("Win+1", "Win+1")]
    [InlineData("Ctrl+NumPad3", "Ctrl+NumPad3")]
    public void 문자열은_정해진_순서로_다시_쓴다(string input, string expected)
        => Assert.Equal(expected, Gestures.Of(input).ToString());

    [Theory]
    [InlineData("T")]
    [InlineData("F5")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+LeftShift")]
    [InlineData("Ctrl+Escape")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+없는키")]
    [InlineData("Ctrl+44")]
    [InlineData("")]
    [InlineData(null)]
    public void 수식키_없는_단일_키와_잘못된_조합은_거부한다(string? input)
        => Assert.False(HotkeyGesture.TryParse(input, out _));
}

public class HotkeyManagerTests
{
    private readonly FakeHotkeyRegistrar _registrar = new();
    private HotkeySettings _settings = new();
    private int _saves;

    private HotkeyManager Create(bool isWanted = true)
    {
        var manager = new HotkeyManager(_registrar, () => _settings, s => { _settings = s; _saves++; });
        if (isWanted)
            foreach (var action in Enum.GetValues<HotkeyAction>()) manager.SetWanted(action, true);
        return manager;
    }

    [Fact]
    public void 기본값은_T_S_C_K다()
    {
        var manager = Create();

        Assert.Equal("Ctrl+Alt+T", manager.GestureOf(HotkeyAction.ToggleClock).ToString());
        Assert.Equal("Ctrl+Alt+S", manager.GestureOf(HotkeyAction.Snooze).ToString());
        Assert.Equal("Ctrl+Alt+C", manager.GestureOf(HotkeyAction.Cancel).ToString());
        Assert.Equal(new[] { "Ctrl+Alt+C", "Ctrl+Alt+K", "Ctrl+Alt+S", "Ctrl+Alt+T" }, _registrar.Registered);
    }

    [Fact]
    public void 지정하면_바로_재등록하고_저장한다()
    {
        var manager = Create();
        var pressed = new List<HotkeyAction>();
        manager.Pressed += pressed.Add;

        Assert.Equal(HotkeyAssignResult.Ok, manager.Assign(HotkeyAction.Snooze, Gestures.Of("Ctrl+Shift+P")));
        _registrar.Press("Ctrl+Alt+S");
        _registrar.Press("Ctrl+Shift+P");

        Assert.Equal("Ctrl+Shift+P", _settings.Snooze);
        Assert.Equal(new[] { HotkeyAction.Snooze }, pressed);
    }

    [Fact]
    public void 초기화는_그_항목만_기본값으로_되돌린다()
    {
        var manager = Create();
        manager.Assign(HotkeyAction.Snooze, Gestures.Of("Ctrl+Shift+P"));
        manager.Assign(HotkeyAction.Cancel, Gestures.Of("Ctrl+Shift+Q"));

        Assert.Equal(HotkeyAssignResult.Ok, manager.Reset(HotkeyAction.Snooze));

        Assert.Equal("Ctrl+Alt+S", _settings.Snooze);
        Assert.Equal("Ctrl+Shift+Q", _settings.Cancel);
    }

    [Fact]
    public void 다른_항목이_쓰는_조합은_거부한다()
    {
        var manager = Create();

        Assert.Equal(HotkeyAssignResult.Duplicate, manager.Assign(HotkeyAction.Cancel, Gestures.Of("Ctrl+Alt+T")));

        Assert.Equal("Ctrl+Alt+C", _settings.Cancel);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public void 기본값을_다른_항목이_쓰고_있으면_초기화도_거부한다()
    {
        var manager = Create();
        manager.Assign(HotkeyAction.Cancel, Gestures.Of("Ctrl+Shift+Q"));
        manager.Assign(HotkeyAction.Snooze, Gestures.Of("Ctrl+Alt+C"));

        Assert.Equal(HotkeyAssignResult.Duplicate, manager.Reset(HotkeyAction.Cancel));
        Assert.Equal("Ctrl+Shift+Q", _settings.Cancel);
    }

    [Fact]
    public void 수식키_없는_키는_거부한다()
    {
        var manager = Create();

        Assert.Equal(HotkeyAssignResult.NoModifier,
            manager.Assign(HotkeyAction.Snooze, new HotkeyGesture(ModifierKeys.None, Key.P)));
        Assert.Equal("Ctrl+Alt+S", _settings.Snooze);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 다른_프로그램이_점유한_조합이면_이전_키를_유지한다(bool isWanted)
    {
        var manager = Create(isWanted);
        _registrar.TakenByOthers.Add("Ctrl+Shift+P");

        Assert.Equal(HotkeyAssignResult.InUse, manager.Assign(HotkeyAction.Snooze, Gestures.Of("Ctrl+Shift+P")));

        Assert.Equal("Ctrl+Alt+S", _settings.Snooze);
        Assert.Equal(isWanted ? 4 : 0, _registrar.Registered.Count);
    }

    [Fact]
    public void 등록하지_않은_상태의_지정은_점유_확인만_하고_해제한다()
    {
        var manager = Create(isWanted: false);

        Assert.Equal(HotkeyAssignResult.Ok, manager.Assign(HotkeyAction.Snooze, Gestures.Of("Ctrl+Shift+P")));

        Assert.Empty(_registrar.Registered);
        Assert.True(manager.SetWanted(HotkeyAction.Snooze, true));
        Assert.Equal(new[] { "Ctrl+Shift+P" }, _registrar.Registered);
    }

    [Fact]
    public void 같은_키를_다시_지정해도_성공한다()
    {
        var manager = Create();

        Assert.Equal(HotkeyAssignResult.Ok, manager.Assign(HotkeyAction.Snooze, Gestures.Of("Ctrl+Alt+S")));
        Assert.Equal(4, _registrar.Registered.Count);
    }

    [Fact]
    public void 여러_번_바꿔도_등록은_항목당_하나다()
    {
        var manager = Create();

        manager.Assign(HotkeyAction.Snooze, Gestures.Of("Ctrl+Shift+P"));
        manager.Assign(HotkeyAction.Snooze, Gestures.Of("Ctrl+Shift+O"));
        manager.Assign(HotkeyAction.Snooze, Gestures.Of("Ctrl+Shift+I"));

        Assert.Equal(new[] { "Ctrl+Alt+C", "Ctrl+Alt+K", "Ctrl+Alt+T", "Ctrl+Shift+I" }, _registrar.Registered);
    }

    [Fact]
    public void 키_입력을_받는_동안은_모두_해제하고_끝나면_되돌린다()
    {
        var manager = Create();

        manager.Suspend();
        Assert.Empty(_registrar.Registered);
        manager.SetWanted(HotkeyAction.Snooze, true);
        Assert.Empty(_registrar.Registered);

        Assert.Empty(manager.Resume());
        Assert.Equal(4, _registrar.Registered.Count);
    }

    [Fact]
    public void 되돌릴_때_점유된_키는_알려_준다()
    {
        var manager = Create();
        manager.Suspend();
        _registrar.TakenByOthers.Add("Ctrl+Alt+C");

        Assert.Equal(new[] { HotkeyAction.Cancel }, manager.Resume());
    }

    [Fact]
    public void 해제하면_등록이_남지_않는다()
    {
        var manager = Create();
        manager.Dispose();
        Assert.Empty(_registrar.Registered);
    }
}

public sealed class HotkeyConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "GameClockTests_" + Guid.NewGuid().ToString("N"));
    private string ConfigPath => Path.Combine(_dir, "config.json");

    public HotkeyConfigTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private ConfigService Load(string json)
    {
        File.WriteAllText(ConfigPath, json);
        var service = new ConfigService(ConfigPath);
        service.Load();
        return service;
    }

    [Theory]
    [InlineData("""{ "games": [], "isHotkeyEnabled": false }""")]
    [InlineData("""{ "hotkeys": null }""")]
    public void 구버전_설정은_기본_단축키를_갖는다(string json)
    {
        using var service = Load(json);
        Assert.Equal(new HotkeySettings(), service.Current.Hotkeys);
    }

    [Fact]
    public void 저장한_단축키는_다시_읽으면_유지된다()
    {
        using (var service = Load("{}"))
            service.Update(c => c with { Hotkeys = c.Hotkeys with { Snooze = "Ctrl+Shift+P" } });

        using var reloaded = new ConfigService(ConfigPath);
        reloaded.Load();

        Assert.Equal("Ctrl+Shift+P", reloaded.Current.Hotkeys.Snooze);
        Assert.Equal("Ctrl+Alt+T", reloaded.Current.Hotkeys.ToggleClock);
    }

    [Fact]
    public void 잘못되거나_겹친_값은_쓰지_않는_기본값으로_바꾼다()
    {
        using var service = Load("""
            { "hotkeys": { "toggleClock": "Ctrl+Alt+S", "snooze": "Ctrl+Alt+S", "cancel": "T" } }
            """);

        var hotkeys = service.Current.Hotkeys;
        Assert.Equal("Ctrl+Alt+S", hotkeys.ToggleClock);
        Assert.Equal("Ctrl+Alt+T", hotkeys.Snooze);
        Assert.Equal("Ctrl+Alt+C", hotkeys.Cancel);
    }
}

public class ClockVisibilityTests
{
    [Fact]
    public void 토글은_숨김과_보임을_오간다()
    {
        var visibility = new ClockVisibility();

        var hidden = visibility.Toggle();
        var shown = hidden.Toggle();

        Assert.False(visibility.IsHidden);
        Assert.True(hidden.IsHidden);
        Assert.False(shown.IsHidden);
    }

    [Fact]
    public void 종료_표시가_시작되면_숨겨_둔_시계도_다시_보인다()
    {
        var visibility = new ClockVisibility().Toggle().WithWarning(true);
        Assert.False(visibility.IsHidden);
    }

    [Fact]
    public void 종료_표시_중에도_숨기고_다시_보일_수_있다()
    {
        var hidden = new ClockVisibility().WithWarning(true).Toggle();

        Assert.True(hidden.IsHidden);
        Assert.True(hidden.WithWarning(true).IsHidden); // 매초 갱신돼도 숨김 유지
        Assert.False(hidden.Toggle().IsHidden);
    }

    [Fact]
    public void 표시가_끝나면_평소_숨김_상태로_돌아가고_다음_표시는_다시_보인다()
    {
        var visibility = new ClockVisibility().Toggle().WithWarning(true).Toggle().WithWarning(false);

        Assert.True(visibility.IsHidden);
        Assert.False(visibility.WithWarning(true).IsHidden);
    }
}

/// <summary>Shift만 붙인 조합을 전역으로 등록하면 모든 프로그램의 대문자 입력을 가로챈다.</summary>
public class ShiftOnlyHotkeyTests
{
    [Theory]
    [InlineData("Shift+A")]
    [InlineData("Shift+1")]
    [InlineData("Shift+F5")]
    public void Shift만_붙인_문자열은_거부한다(string input)
        => Assert.False(HotkeyGesture.TryParse(input, out _));

    [Theory]
    [InlineData("Ctrl+Shift+A")]
    [InlineData("Alt+Shift+A")]
    [InlineData("Win+Shift+A")]
    public void Ctrl_Alt_Win이_함께면_Shift를_허용한다(string input)
        => Assert.True(HotkeyGesture.TryParse(input, out _));

    [Fact]
    public void Shift만_누른_지정은_거부하고_이전_키를_유지한다()
    {
        var registrar = new FakeHotkeyRegistrar();
        var settings = new HotkeySettings();
        var manager = new HotkeyManager(registrar, () => settings, s => settings = s);
        manager.SetWanted(HotkeyAction.Snooze, true);

        var result = manager.Assign(HotkeyAction.Snooze, new HotkeyGesture(ModifierKeys.Shift, Key.A));

        Assert.Equal(HotkeyAssignResult.NoModifier, result);
        Assert.Equal("Ctrl+Alt+S", settings.Snooze);
        Assert.Equal(new[] { "Ctrl+Alt+S" }, registrar.Registered);
    }

    [Fact]
    public void 설정_파일의_Shift만_조합은_기본값으로_바꾼다()
        => Assert.Equal("Ctrl+Alt+S", HotkeyMap.Normalize(new HotkeySettings { Snooze = "Shift+S" }).Snooze);
}

public class TaskCountdownHotkeyTests
{
    [Fact]
    public void 할일_카운트다운_기본값은_Ctrl_Alt_K이고_중복은_거부한다()
    {
        var registrar = new FakeHotkeyRegistrar();
        var settings = new HotkeySettings();
        var manager = new HotkeyManager(registrar, () => settings, s => settings = s);

        Assert.True(manager.SetWanted(HotkeyAction.TaskCountdown, true));

        Assert.Equal(new[] { "Ctrl+Alt+K" }, registrar.Registered);
        Assert.Equal(HotkeyAssignResult.Duplicate, manager.Assign(HotkeyAction.TaskCountdown, Gestures.Of("Ctrl+Alt+T")));
        Assert.Equal(HotkeyAssignResult.Ok, manager.Assign(HotkeyAction.TaskCountdown, Gestures.Of("Ctrl+Shift+K")));
        Assert.Equal("Ctrl+Shift+K", settings.TaskCountdown);
        Assert.Equal(HotkeyAssignResult.Ok, manager.Reset(HotkeyAction.TaskCountdown));
        Assert.Equal("Ctrl+Alt+K", settings.TaskCountdown);
    }

    [Fact]
    public void 구버전_설정에서_K를_다른_항목이_쓰면_남는_기본값을_받는다()
    {
        var normalized = HotkeyMap.Normalize(new HotkeySettings { Snooze = "Ctrl+Alt+K" });

        Assert.Equal("Ctrl+Alt+K", normalized.Snooze);
        Assert.Equal("Ctrl+Alt+S", normalized.TaskCountdown);
    }
}

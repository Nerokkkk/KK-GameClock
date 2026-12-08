using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using GameClock.Core;
using GameClock.Services;

using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Orientation = System.Windows.Controls.Orientation;
using UserControl = System.Windows.Controls.UserControl;

namespace GameClock.Views;

/// <summary>설정창의 "단축키" 탭. 지정·초기화는 바로 재등록하고 저장한다.</summary>
public partial class HotkeyTab : UserControl
{
    private static readonly (HotkeyAction Action, string Label)[] Items =
    {
        (HotkeyAction.ToggleClock, "시계 숨기기/보이기"),
        (HotkeyAction.Snooze, "미루기(공용)"),
        (HotkeyAction.Cancel, "취소/정지(공용)"),
        (HotkeyAction.TaskCountdown, "TickTick 할일 카운트다운"),
    };

    private readonly Dictionary<HotkeyAction, TextBlock> _keys = new();
    private HotkeyManager? _hotkeys;
    private Func<bool, bool>? _setToggleEnabled;
    private HotkeyAction? _capturing;
    private Button? _captureButton;

    public HotkeyTab()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
        Unloaded += (_, _) => _ = EndCapture();
    }

    public void Initialize(ConfigService config, HotkeyManager hotkeys, Func<bool, bool> setToggleEnabled)
    {
        _hotkeys = hotkeys;
        _setToggleEnabled = setToggleEnabled;
        ChkToggleEnabled.IsChecked = config.Current.IsHotkeyEnabled;

        foreach (var (action, label) in Items) AddRow(action, label);
        RefreshKeys();
    }

    /// <summary>키 입력 대기를 끝내고 해제했던 단축키를 다시 등록한다. 돌려주는 값은 재등록에 실패한 항목 이름.</summary>
    public IReadOnlyList<string> EndCapture()
    {
        if (_capturing is null || _hotkeys is null) return Array.Empty<string>();

        _capturing = null;
        if (_captureButton is not null) _captureButton.Content = "지정";
        _captureButton = null;

        var failed = _hotkeys.Resume().Select(NameOf).ToList();
        if (failed.Count > 0) TxtMessage.Text = HotkeyReport.Message("", failed);
        return failed;
    }

    private void AddRow(HotkeyAction action, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var key = new TextBlock { Width = 180, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var assign = new Button { Content = "지정", MinWidth = 160, Padding = new Thickness(10, 3, 10, 3) };
        var reset = new Button { Content = "초기화", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0) };

        assign.Click += (_, _) => StartCapture(action, assign);
        assign.LostKeyboardFocus += (_, _) => { if (_captureButton == assign) EndCapture(); };
        reset.Click += (_, _) =>
        {
            var failed = EndCapture();
            if (_hotkeys is not null) Report(action, _hotkeys.Reset(action), failed);
        };

        row.Children.Add(new TextBlock { Text = label, Width = 170, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(key);
        row.Children.Add(assign);
        row.Children.Add(reset);
        Rows.Children.Add(row);
        _keys[action] = key;
    }

    private void StartCapture(HotkeyAction action, Button button)
    {
        EndCapture();
        if (_hotkeys is null) return;

        button.Focus();
        _hotkeys.Suspend();
        _capturing = action;
        _captureButton = button;
        button.Content = "키를 누르세요 (Esc 취소)";
        TxtMessage.Text = "";
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_capturing is not { } action || _hotkeys is null) return;

        e.Handled = true;
        // Alt 조합과 한글 입력 상태에서는 실제 키가 다른 속성에 담긴다.
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            _ => e.Key,
        };
        var modifiers = Keyboard.Modifiers;

        if (key == Key.Escape && modifiers == ModifierKeys.None)
        {
            EndCapture();
            return;
        }

        if (!HotkeyGesture.IsUsableKey(key)) return; // 수식키만 눌린 상태: 일반 키를 기다린다.

        var result = _hotkeys.Assign(action, new HotkeyGesture(modifiers, key));
        var failed = EndCapture();
        Report(action, result, failed);
    }

    private void Report(HotkeyAction action, HotkeyAssignResult result, IReadOnlyList<string> failed)
    {
        RefreshKeys();
        var message = result switch
        {
            HotkeyAssignResult.Ok => $"{NameOf(action)}: {_hotkeys!.GestureOf(action)}(으)로 지정했습니다.",
            HotkeyAssignResult.NoModifier => "Ctrl·Alt·Win 중 하나를 함께 눌러야 합니다(Shift만으로는 안 됩니다). 이전 키를 유지합니다.",
            HotkeyAssignResult.Duplicate => "다른 항목에서 이미 쓰는 조합입니다. 이전 키를 유지합니다.",
            _ => "다른 프로그램이 사용 중입니다. 이전 키를 유지합니다.",
        };
        TxtMessage.Text = HotkeyReport.Message(message, failed);
    }

    private void RefreshKeys()
    {
        if (_hotkeys is null) return;
        foreach (var (action, text) in _keys) text.Text = _hotkeys.GestureOf(action).ToString();
    }

    private void OnToggleEnabledClick(object sender, RoutedEventArgs e)
    {
        var requested = ChkToggleEnabled.IsChecked == true;
        if (_setToggleEnabled?.Invoke(requested) == true) return;

        ChkToggleEnabled.IsChecked = false;
        TxtMessage.Text = "다른 프로그램이 사용 중이라 단축키를 등록하지 못했습니다.";
    }

    private static string NameOf(HotkeyAction action) => Items.First(i => i.Action == action).Label;
}

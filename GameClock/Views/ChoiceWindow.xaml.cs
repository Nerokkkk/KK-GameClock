using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

using GameClock.Core;
using GameClock.Services;

using Button = System.Windows.Controls.Button;

namespace GameClock.Views;

/// <summary>
/// 몇 가지 중 하나를 고르는 팝업. 키보드로 답할 수 있게 포커스를 가져온다 (Enter: 선택된 버튼, Esc: 취소 쪽).
/// 모달이 아니므로 답하기 전에도 카운트다운은 계속 흐른다.
/// </summary>
public partial class ChoiceWindow : Window
{
    private readonly Button _default;

    public ChoiceWindow(string message, IReadOnlyList<string> choices, int defaultIndex, int escapeIndex)
    {
        InitializeComponent();
        TxtMessage.Text = message;

        var buttons = new List<Button>();
        for (var i = 0; i < choices.Count; i++)
        {
            var index = i;
            var button = new Button
            {
                Content = choices[i],
                FontSize = 16,
                MinWidth = 100,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(6, 0, 6, 0),
                IsDefault = i == defaultIndex,
                IsCancel = i == escapeIndex,
            };
            button.Click += (_, _) => Choose(index);
            buttons.Add(button);
            Buttons.Children.Add(button);
        }

        _default = buttons[defaultIndex];
    }

    /// <summary>고른 항목의 순번. 창이 닫힌 뒤에 알린다.</summary>
    public event Action<int>? Chosen;

    private IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

    public void ShowOn(PxRect monitor)
    {
        // 대상 모니터로 먼저 옮겨 DPI를 확정한 뒤 크기를 재고 가운데에 놓는다.
        Opacity = 0;
        NativeMethods.MoveWindow(Handle, monitor.Left, monitor.Top);
        Show();
        UpdateLayout();

        var dpi = VisualTreeHelper.GetDpi(this);
        var width = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX);
        var height = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        NativeMethods.MoveWindow(
            Handle, monitor.Left + (monitor.Width - width) / 2, monitor.Top + (monitor.Height - height) / 2);
        Opacity = 1;
        Activate();
        Keyboard.Focus(_default);
    }

    private void Choose(int index)
    {
        Close();
        Chosen?.Invoke(index);
    }
}

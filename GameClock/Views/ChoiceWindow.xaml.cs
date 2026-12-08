using System;
using System.Collections.Generic;
using System.Windows;

using GameClock.Core;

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
        // X는 Esc와 같은 '아니오/취소' 쪽이다.
        BtnClose.Click += (_, _) => Choose(escapeIndex);
    }

    /// <summary>고른 항목의 순번. 창이 닫힌 뒤에 알린다.</summary>
    public event Action<int>? Chosen;

    /// <summary>열려 있는 동안 문구를 갱신할 때 쓴다.</summary>
    public string Message
    {
        set => TxtMessage.Text = value;
    }

    public void ShowOn(PxRect monitor) => WindowPlacement.ShowCentered(this, monitor, _default);

    private void Choose(int index)
    {
        Close();
        Chosen?.Invoke(index);
    }
}

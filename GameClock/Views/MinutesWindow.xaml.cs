using System;
using System.Windows;

using GameClock.Core;

namespace GameClock.Views;

/// <summary>기록할 집중시간을 분으로 고치는 창.</summary>
public partial class MinutesWindow : Window
{
    public MinutesWindow(string message, int minutes)
    {
        InitializeComponent();
        TxtMessage.Text = message;
        TxtMinutes.Text = minutes.ToString();
    }

    /// <summary>창이 닫힌 뒤에 알린다. 취소하면 null.</summary>
    public event Action<int?>? Answered;

    public void ShowOn(PxRect monitor)
    {
        WindowPlacement.ShowCentered(this, monitor, TxtMinutes);
        TxtMinutes.SelectAll();
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (FocusRules.ParseMinutes(TxtMinutes.Text) is not { } minutes)
        {
            TxtError.Text = $"1에서 {FocusRules.MaxMinutes} 사이의 정수를 입력해 주세요.";
            return;
        }

        Answer(minutes);
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Answer(null);

    private void Answer(int? minutes)
    {
        Close();
        Answered?.Invoke(minutes);
    }
}

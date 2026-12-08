using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Services;

namespace GameClock.Views;

/// <summary>오늘의 시간 지정 할일을 골라 카운트다운을 시작하는 창.</summary>
public partial class TickTickPickerWindow : Window
{
    private sealed record Row(TimedTask Task, string Label);

    private readonly Func<Task<IReadOnlyList<TimedTask>>> _load;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public TickTickPickerWindow(Func<Task<IReadOnlyList<TimedTask>>> load)
    {
        _load = load;
        InitializeComponent();
        _timer.Tick += (_, _) => ShowRemaining();
        Closed += (_, _) => _timer.Stop();
    }

    public event Action<TimedTask>? StartRequested;

    private TimedTask? Selected => (TaskList.SelectedItem as Row)?.Task;

    public void ShowOn(PxRect monitor)
    {
        WindowPlacement.ShowCentered(this, monitor, TaskList);
        _timer.Start();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        TxtStatus.Text = "불러오는 중...";
        try
        {
            var tasks = await _load();
            var now = DateTime.Now;
            TaskList.ItemsSource = tasks.Select(task => new Row(task, TaskText.Row(task, now))).ToList();
            TaskList.SelectedIndex = tasks.ToList().FindIndex(task => task.End > now);
            TxtStatus.Text = tasks.Count == 0 ? "오늘 시간 지정 할일이 없습니다." : "";
        }
        catch (TickTickException ex)
        {
            TxtStatus.Text = ex.Message;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var task = Selected;
        TxtTitle.Text = task?.Title ?? "";
        TxtPeriod.Text = task is null ? "" : TaskText.Period(task, DateTime.Now);
        TxtDuration.Text = task is null ? "" : TaskText.Duration(task.End - task.Start);
        TxtStatus.Text = "";
        BtnStart.IsEnabled = task is not null;
        ShowRemaining();
    }

    private void ShowRemaining()
        => TxtRemaining.Text = Selected is { } task ? TaskText.Remaining(task, DateTime.Now) : "";

    private void OnStartClick(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } task) return;

        if (task.End <= DateTime.Now)
        {
            TxtStatus.Text = "이미 끝 시각이 지났습니다.";
            return;
        }

        Close();
        StartRequested?.Invoke(task);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}

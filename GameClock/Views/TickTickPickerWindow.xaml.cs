using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Services;

using Brushes = System.Windows.Media.Brushes;
using ListBoxItem = System.Windows.Controls.ListBoxItem;

namespace GameClock.Views;

/// <summary>오늘의 시간 지정 할일(켜면 기한 지난 할일도)을 골라 카운트다운을 시작하는 창.</summary>
public partial class TickTickPickerWindow : Window
{
    private const string Separator = "───────────────";
    private const string NoOverdueText = "기한 지난 할 일이 없습니다";

    private readonly Func<Task<IReadOnlyList<TimedTask>>> _load;
    private readonly Func<Task<IReadOnlyList<TimedTask>>>? _loadOverdue;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    // 아직 불러오지 못했으면 null.
    private IReadOnlyList<TimedTask>? _today;
    private IReadOnlyList<TimedTask>? _overdue;
    private bool _isLoadingOverdue;

    public TickTickPickerWindow(
        Func<Task<IReadOnlyList<TimedTask>>> load,
        Func<Task<IReadOnlyList<TimedTask>>>? loadOverdue = null,
        bool isOverdueShown = false)
    {
        _load = load;
        _loadOverdue = loadOverdue;
        InitializeComponent();
        ChkOverdue.IsChecked = isOverdueShown;
        ChkOverdue.Checked += (_, _) => OnOverdueToggled(true);
        ChkOverdue.Unchecked += (_, _) => OnOverdueToggled(false);
        _timer.Tick += (_, _) => ShowRemaining();
        Closed += (_, _) => _timer.Stop();
    }

    public event Action<TimedTask>? StartRequested;

    /// <summary>사용자가 "기한 지난 할 일" 토글을 바꿨다.</summary>
    public event Action<bool>? OverdueToggled;

    private TimedTask? Selected => (TaskList.SelectedItem as ListBoxItem)?.Tag as TimedTask;

    private bool IsOverdueShown => ChkOverdue.IsChecked == true;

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
            _today = await _load();
        }
        catch (TickTickException ex)
        {
            TxtStatus.Text = ex.Message;
            return;
        }

        var now = DateTime.Now;
        Render();
        TaskList.SelectedIndex = _today.ToList().FindIndex(task => task.End > now);
        ShowListStatus();
        if (IsOverdueShown) await LoadOverdueAsync();
    }

    private async Task LoadOverdueAsync()
    {
        if (_loadOverdue is null || _overdue is not null || _isLoadingOverdue) return;

        _isLoadingOverdue = true;
        TxtStatus.Text = "불러오는 중...";
        try
        {
            _overdue = await _loadOverdue();
            Render();
            ShowListStatus();
        }
        catch (TickTickException ex)
        {
            TxtStatus.Text = ex.Message; // 오늘 목록은 그대로 쓸 수 있다. 토글을 다시 켜면 재시도한다.
        }
        finally
        {
            _isLoadingOverdue = false;
        }
    }

    private void OnOverdueToggled(bool isOn)
    {
        OverdueToggled?.Invoke(isOn);
        if (_today is null) return;

        Render();
        ShowListStatus();
        if (isOn) _ = LoadOverdueAsync();
    }

    /// <summary>목록을 다시 만든다. 고른 할일이 남아 있으면 유지한다.</summary>
    private void Render()
    {
        var selected = Selected;
        var now = DateTime.Now;
        var items = _today!.Select(task => Item(TaskText.Row(task, now), task)).ToList();
        if (IsOverdueShown && _overdue is not null)
        {
            items.Add(Item(Separator, null));
            if (_overdue.Count == 0) items.Add(Item(NoOverdueText, null));
            else items.AddRange(_overdue.Select(task => Item(TaskText.OverdueRow(task), task)));
        }

        TaskList.ItemsSource = items;
        TaskList.SelectedItem = items.FirstOrDefault(item => selected is not null && Equals(item.Tag, selected));
    }

    // 할일이 없는 줄(구분선·안내)은 고를 수 없는 회색 줄이다.
    private static ListBoxItem Item(string label, TimedTask? task)
    {
        var item = new ListBoxItem { Content = label, Tag = task, IsEnabled = task is not null };
        if (task is null) item.Foreground = Brushes.Gray;
        return item;
    }

    private void ShowListStatus()
        => TxtStatus.Text = _today is { Count: 0 } ? "오늘 시간 지정 할일이 없습니다." : "";

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var task = Selected;
        var isOverdue = task is { IsOverdue: true };
        LblPeriod.Text = isOverdue ? "마감" : "시작~끝";
        LblRemaining.Text = isOverdue ? "상태" : "남은 시간";
        LblDuration.Visibility = TxtDuration.Visibility = isOverdue ? Visibility.Collapsed : Visibility.Visible;
        TxtTitle.Text = task?.Title ?? "";
        TxtPeriod.Text = task is null ? "" : isOverdue ? TaskText.Deadline(task) : TaskText.Period(task, DateTime.Now);
        TxtDuration.Text = task is null || isOverdue ? "" : TaskText.Duration(task.End - task.Start);
        TxtStatus.Text = "";
        BtnStart.IsEnabled = task is not null;
        ShowRemaining();
    }

    private void ShowRemaining()
        => TxtRemaining.Text = Selected switch
        {
            null => "",
            { IsOverdue: true } task => TaskText.Elapsed(task, DateTime.Now),
            { } task => TaskText.Remaining(task, DateTime.Now),
        };

    private void OnStartClick(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } task) return;

        if (!task.IsOverdue && task.End <= DateTime.Now)
        {
            TxtStatus.Text = "이미 끝 시각이 지났습니다.";
            return;
        }

        Close();
        StartRequested?.Invoke(task);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}

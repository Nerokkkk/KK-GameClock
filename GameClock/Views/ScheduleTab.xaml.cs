using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

using ShutdownMode = GameClock.Models.ShutdownMode;

namespace GameClock.Views;

/// <summary>
/// 설정창의 "종료 예약" 탭과 "카운트다운" 탭. 두 탭은 같은 화면을 쓰고 PC를 끄는 항목만 다르다.
/// 실수로 예약되지 않도록 저장 버튼을 눌러야 적용된다.
/// </summary>
public partial class ScheduleTab : UserControl
{
    private static readonly string[] DayLabels = { "월", "화", "수", "목", "금", "토", "일" };

    private readonly List<CheckBox> _days = new();
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private ConfigService? _config;
    private ShutdownCoordinator? _coordinator;
    private SoundRow? _warn, _twoMin, _sec60, _sec30, _sec10, _finish;
    private bool _isCountdown;
    private bool _lastEnabled;

    public ScheduleTab()
    {
        InitializeComponent();
        _statusTimer.Tick += (_, _) => RefreshStatus();
        Loaded += (_, _) => _statusTimer.Start();
        Unloaded += (_, _) => _statusTimer.Stop();
    }

    private ShutdownSettings Saved => SettingsOf(_config!.Current);

    private ShutdownSettings SettingsOf(AppConfig config) => _isCountdown ? config.Countdown : config.Shutdown;

    public void Initialize(ConfigService config, ShutdownCoordinator coordinator, bool isCountdown = false)
    {
        _config = config;
        _coordinator = coordinator;
        _isCountdown = isCountdown;

        foreach (var label in DayLabels)
        {
            var box = new CheckBox { Content = label, Margin = new Thickness(0, 0, 12, 0) };
            _days.Add(box);
            DaysPanel.Children.Add(box);
        }

        _warn = CreateSoundRow("N분 전");
        _twoMin = CreateSoundRow("2분 전");
        _sec60 = CreateSoundRow("60초");
        _sec30 = CreateSoundRow("30초");
        _sec10 = CreateSoundRow("10~1초");

        if (isCountdown) UseCountdownLayout();

        Load(Saved);
        RefreshStatus();
        RefreshPosition();
    }

    /// <summary>현재 저장된 표시 위치를 글로 보여준다.</summary>
    public void RefreshPosition()
    {
        if (_config is null) return;

        TxtPosition.Text = Saved.Position is { } p
            ? $"{AnchorLabels.Of(p.Anchor)}, 여백 X {p.OffsetX} · Y {p.OffsetY}"
            : "시계 위치를 따름";
    }

    // PC를 끄지 않으므로 강제 종료·드라이런·취소 허용·시뮬레이션은 없다.
    private void UseCountdownLayout()
    {
        foreach (var item in new UIElement[] { ChkCancelAllowed, ChkForce, ChkDryRun, BtnSimulate })
            item.Visibility = Visibility.Collapsed;

        GrpSchedule.Header = "카운트다운 (바꾼 뒤 '카운트다운 저장'을 눌러야 적용됩니다)";
        ChkEnabled.Content = "카운트다운 사용";
        BtnSave.Content = "카운트다운 저장";
        BtnCancel.Content = "카운트다운 정지";
        _finish = CreateSoundRow("종료 효과음");
    }

    private SoundRow CreateSoundRow(string label)
        => new(SoundsPanel, label, sound => _coordinator?.PreviewSound(sound, (int)SldVolume.Value));

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (_config is null) return;

        var current = Saved;
        var draft = ReadDraft(current);

        // 쓰지 않는 시각 칸(타이머·예약 끔)이 잘못돼 있으면 저장된 시각을 지킨다. 쓰는 경우는 Build가 거부한다.
        var isTimeValid = ShutdownSchedule.TryNormalizeTime(TxtTime.Text, out _);
        var isTimeUsed = draft.IsEnabled && draft.Mode != ShutdownMode.Timer;
        MarkTime(isTimeValid || draft.Mode == ShutdownMode.Timer);
        if (!isTimeValid && !isTimeUsed) draft = draft with { Time = current.Time };
        var minutes = ShutdownForm.ParseTimerMinutes(TxtTimerHours.Text, TxtTimerMinutes.Text);
        if (draft.IsEnabled && draft.Mode == ShutdownMode.Timer && minutes is null)
        {
            TxtMessage.Text = "타이머의 시간과 분은 0 이상의 정수로 입력해 주세요.";
            return;
        }

        var result = ShutdownForm.Build(draft, minutes ?? 0, DateTime.Now);
        if (result.Settings is not { } settings)
        {
            TxtMessage.Text = result.Error;
            return;
        }

        Store(settings);
        _config.SaveNow();
        if (_isCountdown) _coordinator?.ResetCountdown();
        Load(Saved);
        TxtMessage.Text = Warnings(_config.Current);
    }

    private void Store(ShutdownSettings settings) => _config?.Update(c => settings is CountdownSettings countdown
        ? c with { Countdown = countdown }
        : c with { Shutdown = settings });

    private void OnTimeLostFocus(object sender, RoutedEventArgs e)
    {
        var isValid = ShutdownSchedule.TryNormalizeTime(TxtTime.Text, out var time);
        if (isValid) TxtTime.Text = time;
        MarkTime(isValid);
    }

    private void MarkTime(bool isValid)
    {
        if (isValid)
        {
            TxtTime.ClearValue(Control.BorderBrushProperty);
            TxtTime.ClearValue(Control.ForegroundProperty);
            TxtTime.ClearValue(Control.BackgroundProperty);
            return;
        }

        TxtTime.BorderBrush = System.Windows.Media.Brushes.Red;
        TxtTime.Foreground = System.Windows.Media.Brushes.Red;
        TxtTime.Background = System.Windows.Media.Brushes.MistyRose;
    }

    private void OnResetPositionClick(object sender, RoutedEventArgs e)
    {
        if (_config is null) return;

        Store(Saved with { Position = null });
        RefreshPosition();
    }

    private string Warnings(AppConfig config)
    {
        var settings = SettingsOf(config);
        var messages = new List<string> { "저장했습니다." };
        if (!_isCountdown && settings.IsEnabled && !config.Autostart)
            messages.Add("부팅 시 자동 실행이 꺼져 있어, 앱이 켜져 있지 않으면 종료되지 않습니다.");
        if (settings.IsEnabled && settings.Volume == 0)
            messages.Add("효과음이 음소거 상태입니다.");
        if (_isCountdown && _coordinator?.HasTaskCountdown == true)
            messages.Add("TickTick 할일 카운트다운이 진행 중이라 정지한 뒤에 적용됩니다.");
        return string.Join(" ", messages);
    }

    private void RefreshStatus()
    {
        if (_config is null || _coordinator is null) return;

        // once/timer가 실행·취소로 꺼지면 체크박스도 따라간다.
        var isEnabled = Saved.IsEnabled;
        if (isEnabled != _lastEnabled)
        {
            _lastEnabled = isEnabled;
            ChkEnabled.IsChecked = isEnabled;
        }

        TxtStatus.Text = _isCountdown
            ? _coordinator.CountdownStatus ?? "진행 중인 카운트다운이 없습니다."
            : ShutdownDisplay.StatusText(_coordinator.State, DateTime.Now) ?? "예약된 종료가 없습니다.";
    }

    private void OnModeChanged(object sender, SelectionChangedEventArgs e)
    {
        var mode = (ShutdownMode)Math.Max(0, CmbMode.SelectedIndex);
        TimePanel.Visibility = mode == ShutdownMode.Timer ? Visibility.Collapsed : Visibility.Visible;
        DaysPanel.Visibility = mode == ShutdownMode.Daily ? Visibility.Visible : Visibility.Collapsed;
        TimerPanel.Visibility = mode == ShutdownMode.Timer ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtVolume is not null) TxtVolume.Text = $"{e.NewValue:0}";
    }

    private void OnSimulateClick(object sender, RoutedEventArgs e)
    {
        if (_coordinator is null) return;

        TxtMessage.Text = _coordinator.StartSimulation()
            ? "저장된 설정으로 2분 5초 시뮬레이션을 시작했습니다(드라이런). 취소 버튼으로 중단할 수 있습니다."
            : "실제 종료 예약이 가까워 시뮬레이션을 시작할 수 없습니다.";
        RefreshStatus();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        if (_isCountdown) _coordinator?.StopCountdown();
        else _coordinator?.Cancel();
        RefreshStatus();
    }

    private void OnSnoozeClick(object sender, RoutedEventArgs e)
    {
        if (_isCountdown) _coordinator?.SnoozeCountdown();
        else _coordinator?.Snooze();
        RefreshStatus();
    }
}

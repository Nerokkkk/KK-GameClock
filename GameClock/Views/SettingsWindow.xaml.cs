using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

namespace GameClock.Views;

/// <summary>
/// 설정창. 값을 바꾸면 즉시 config에 반영(→ 자동 저장 + 미리보기 갱신)한다.
/// 창이 열려 있는 동안 선택한 게임의 시계가 주 모니터에 미리보기로 표시된다.
/// </summary>
public partial class SettingsWindow : Window
{
    private sealed record GameItem(string Exe, string Label);

    /// <summary>게임 목록에서 "기본(게임 외 화면)" 항목의 키. 실제 게임의 exe 이름은 비어 있지 않다.</summary>
    private const string DefaultKey = "";

    private readonly ConfigService _config;
    private readonly ClockController _controller;
    private readonly Func<bool, bool> _setAutostart;

    private bool _isLoading = true;
    private bool _isCommitting;
    private string? _selectedExe;
    private IReadOnlyList<GameProfile> _lastGames = Array.Empty<GameProfile>();
    private GameProfile? _lastDefault;

    public SettingsWindow(
        ConfigService config,
        ClockController controller,
        ShutdownCoordinator shutdown,
        HotkeyManager hotkeys,
        Func<bool, bool> setAutostart,
        Func<bool, bool> setHotkey)
    {
        _config = config;
        _controller = controller;
        _setAutostart = setAutostart;

        InitializeComponent();
        ShutdownPage.Initialize(config, shutdown);
        CountdownPage.Initialize(config, shutdown, isCountdown: true);
        HotkeyPage.Initialize(config, hotkeys, setHotkey);

        CmbFont.ItemsSource = System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(n => n).ToList();
        CmbAnchor.ItemsSource = AnchorLabels.All;

        _config.Changed += OnConfigChanged;
        Closed += OnClosed;

        ReloadAll(selectExe: _config.Current.Games.FirstOrDefault()?.ExeName);
    }

    // ───────────── 로딩/표시 ─────────────

    private void OnConfigChanged()
    {
        // 이 창에서 낸 변경은 화면에 이미 반영되어 있고, 게임 목록이 그대로면(자동실행/단축키 등 전역 설정) 다시 그릴 필요가 없다.
        if (_isCommitting) return;

        if (_config.Current.Games.SequenceEqual(_lastGames) && Equals(_config.Current.DefaultProfile, _lastDefault))
        {
            SyncGlobalCheckBoxes(); // 트레이 메뉴 등 다른 곳에서 바꾼 전역 설정만 반영한다.
            ShutdownPage.RefreshPosition(); // 미리보기 드래그로 바뀐 위치
            CountdownPage.RefreshPosition();
            return;
        }

        ReloadAll(_selectedExe);
    }

    private void SyncGlobalCheckBoxes()
    {
        // IsChecked를 코드로 바꿔도 Click 이벤트는 다시 발생하지 않는다.
        ChkAutostart.IsChecked = _config.Current.Autostart;
        ChkShowAlways.IsChecked = _config.Current.ShowClockAlways;
    }

    /// <summary>이 창이 직접 일으키는 설정 변경. 변경 알림으로 화면 전체가 다시 로드되지 않게 막는다.</summary>
    private void UpdateConfig(Func<AppConfig, AppConfig> change)
    {
        _isCommitting = true;
        try
        {
            _config.Update(change);
            _lastGames = _config.Current.Games;
            _lastDefault = _config.Current.DefaultProfile;
        }
        finally
        {
            _isCommitting = false;
        }
    }

    private void ReloadAll(string? selectExe)
    {
        _isLoading = true;
        try
        {
            var games = _config.Current.Games;
            _lastGames = games;
            _lastDefault = _config.Current.DefaultProfile;
            var items = BuildItems();

            GameList.ItemsSource = items;
            CmbCopyFrom.ItemsSource = items;
            SyncGlobalCheckBoxes();

            var target = Find(selectExe) ?? games.FirstOrDefault() ?? _config.Current.DefaultProfile;
            _selectedExe = target.ExeName;
            GameList.SelectedValue = _selectedExe;

            var isDefault = _selectedExe == DefaultKey;
            BtnRemove.IsEnabled = !isDefault;
            TxtName.IsEnabled = !isDefault;
            LoadFields(target);
        }
        finally
        {
            _isLoading = false;
        }

        _controller.SetPreview(_selectedExe);
    }

    private List<GameItem> BuildItems()
        => _config.Current.Games
            .Select(g => new GameItem(g.ExeName, string.IsNullOrWhiteSpace(g.Name) ? g.ExeName : $"{g.Name}  ({g.ExeName})"))
            .Prepend(new GameItem(DefaultKey, "기본(게임 외 화면)"))
            .ToList();

    private GameProfile? Find(string? exe) => exe switch
    {
        null => null,
        DefaultKey => _config.Current.DefaultProfile,
        _ => _config.Current.Games.FirstOrDefault(g => g.ExeName == exe),
    };

    private void LoadFields(GameProfile p)
    {
        TxtName.Text = p.Name;
        TxtExe.Text = p.ExeName == DefaultKey ? "(게임이 아닌 화면에서 사용: 종료 임박 시, 평상시 표시)" : p.ExeName;

        var fonts = (List<string>)CmbFont.ItemsSource;
        if (!fonts.Contains(p.FontFamily)) CmbFont.ItemsSource = fonts.Prepend(p.FontFamily).ToList();
        CmbFont.SelectedItem = p.FontFamily;

        SldSize.Value = p.FontSize;
        TxtSize.Text = $"{p.FontSize:0}";
        ChkBold.IsChecked = p.IsBold;
        SetSwatch(SwTextColor, p.TextColor);

        ChkBackground.IsChecked = p.HasBackground;
        SetSwatch(SwBackgroundColor, p.BackgroundColor);
        SldBackgroundOpacity.Value = p.BackgroundOpacity * 100;
        TxtBackgroundOpacity.Text = $"{p.BackgroundOpacity * 100:0}%";

        ChkOutline.IsChecked = p.HasOutline;
        SetSwatch(SwOutlineColor, p.OutlineColor);

        SldOpacity.Value = p.Opacity * 100;
        TxtOpacity.Text = $"{p.Opacity * 100:0}%";

        CmbAnchor.SelectedIndex = (int)p.Anchor;
        TxtOffsetX.Text = p.OffsetX.ToString(CultureInfo.InvariantCulture);
        TxtOffsetY.Text = p.OffsetY.ToString(CultureInfo.InvariantCulture);

        ChkSeconds.IsChecked = p.ShowSeconds;
        ChkUse24Hour.IsChecked = p.Use24Hour;
        TxtFormat.Text = p.Format;
    }

    private static void SetSwatch(Border swatch, string hex)
        => swatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

    // ───────────── 저장(자동) ─────────────

    private void Commit(Func<GameProfile, GameProfile> edit)
    {
        if (_isLoading || _selectedExe is null) return;

        var exe = _selectedExe;
        if (exe == DefaultKey)
        {
            UpdateConfig(c => c with { DefaultProfile = ProfileNormalizer.Normalize(edit(c.DefaultProfile)) });
            return;
        }

        UpdateConfig(c => c with
        {
            Games = c.Games.Select(g => g.ExeName == exe ? ProfileNormalizer.Normalize(edit(g)) : g).ToList(),
        });
    }

    private string? PickColor(string current)
        => ColorPickerDialog.Pick(this, current);

    private GameProfile? Selected => Find(_selectedExe);

    // ───────────── 게임 목록 ─────────────

    private void OnGameSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoading) return;

        if (GameList.SelectedValue is not string exe)
        {
            // Ctrl+클릭으로 선택이 풀리면 편집 중이던 게임을 다시 선택한다.
            _isLoading = true;
            GameList.SelectedValue = _selectedExe;
            _isLoading = false;
            return;
        }

        ReloadAll(exe);
    }

    private void OnAddGameClick(object sender, RoutedEventArgs e)
    {
        var picker = new ProcessPickerWindow { Owner = this };
        if (picker.ShowDialog() != true || picker.Selected is not { } chosen) return;

        var exe = ProfileNormalizer.NormalizeExe(chosen.ExeName);
        if (exe.Length == 0) return;

        if (_config.Current.Games.All(g => g.ExeName != exe))
        {
            var basis = Selected ?? new GameProfile();
            var created = basis with { ExeName = exe, Name = chosen.Name };
            UpdateConfig(c => c with { Games = c.Games.Append(ProfileNormalizer.Normalize(created)).ToList() });
        }

        ReloadAll(exe);
    }

    private void OnRemoveGameClick(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } game || game.ExeName == DefaultKey) return;

        var answer = MessageBox.Show(this, $"'{game.Name}' 설정을 삭제할까요?", "GameClock", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        UpdateConfig(c => c with { Games = c.Games.Where(g => g.ExeName != game.ExeName).ToList() });
        ReloadAll(null);
    }

    private void OnCopyFromClick(object sender, RoutedEventArgs e)
    {
        if (CmbCopyFrom.SelectedValue is not string sourceExe || sourceExe == _selectedExe) return;

        var source = Find(sourceExe);
        if (source is null) return;

        Commit(g => source with { ExeName = g.ExeName, Name = g.Name });
        ReloadAll(_selectedExe);
    }

    // ───────────── 전역 설정 ─────────────

    private void OnAutostartClick(object sender, RoutedEventArgs e)
    {
        var requested = ChkAutostart.IsChecked == true;
        var isApplied = _setAutostart(requested);
        if (isApplied) return;

        ChkAutostart.IsChecked = !requested;
        MessageBox.Show(this, "자동 실행 설정을 변경하지 못했습니다.", "GameClock", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void OnShowAlwaysClick(object sender, RoutedEventArgs e)
        => UpdateConfig(c => c with { ShowClockAlways = ChkShowAlways.IsChecked == true });

    // 종료 예약·카운트다운 탭에서는 게임 시계 대신 그 표시의 견본을 띄워 위치를 끌어 정한다.
    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        // 안쪽 목록·콤보의 SelectionChanged도 여기로 올라오므로 탭 자체의 변경만 처리한다.
        if (!ReferenceEquals(e.OriginalSource, Tabs)) return;

        _controller.SetSchedulePreview(
            ShutdownTabItem?.IsSelected == true ? SchedulePreview.Shutdown
            : CountdownTabItem?.IsSelected == true ? SchedulePreview.Countdown
            : SchedulePreview.None);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnClosed(object? sender, EventArgs e)
    {
        _config.Changed -= OnConfigChanged;
        HotkeyPage.EndCapture();
        _controller.SetSchedulePreview(SchedulePreview.None);
        _controller.SetPreview(null);
    }
}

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

    private static readonly string[] AnchorLabels =
    {
        "왼쪽 위", "가운데 위", "오른쪽 위",
        "왼쪽 가운데", "정중앙", "오른쪽 가운데",
        "왼쪽 아래", "가운데 아래", "오른쪽 아래",
    };

    private readonly ConfigService _config;
    private readonly ClockController _controller;
    private readonly Func<bool, bool> _setAutostart;
    private readonly Func<bool, bool> _setHotkey;

    private bool _isLoading = true;
    private bool _isCommitting;
    private string? _selectedExe;
    private IReadOnlyList<GameProfile> _lastGames = Array.Empty<GameProfile>();

    public SettingsWindow(
        ConfigService config,
        ClockController controller,
        Func<bool, bool> setAutostart,
        Func<bool, bool> setHotkey)
    {
        _config = config;
        _controller = controller;
        _setAutostart = setAutostart;
        _setHotkey = setHotkey;

        InitializeComponent();

        CmbFont.ItemsSource = System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(n => n).ToList();
        CmbAnchor.ItemsSource = AnchorLabels;

        _config.Changed += OnConfigChanged;
        Closed += OnClosed;

        ReloadAll(selectExe: _config.Current.Games.FirstOrDefault()?.ExeName);
    }

    // ───────────── 로딩/표시 ─────────────

    private void OnConfigChanged()
    {
        // 이 창에서 낸 변경은 화면에 이미 반영되어 있고, 게임 목록이 그대로면(자동실행/단축키 등 전역 설정) 다시 그릴 필요가 없다.
        if (_isCommitting) return;

        if (_config.Current.Games.SequenceEqual(_lastGames))
        {
            SyncGlobalCheckBoxes(); // 트레이 메뉴 등 다른 곳에서 바꾼 전역 설정만 반영한다.
            return;
        }

        ReloadAll(_selectedExe);
    }

    private void SyncGlobalCheckBoxes()
    {
        // IsChecked를 코드로 바꿔도 Click 이벤트는 다시 발생하지 않는다.
        ChkAutostart.IsChecked = _config.Current.Autostart;
        ChkHotkey.IsChecked = _config.Current.IsHotkeyEnabled;
    }

    /// <summary>이 창이 직접 일으키는 설정 변경. 변경 알림으로 화면 전체가 다시 로드되지 않게 막는다.</summary>
    private void UpdateConfig(Func<AppConfig, AppConfig> change)
    {
        _isCommitting = true;
        try
        {
            _config.Update(change);
            _lastGames = _config.Current.Games;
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
            var items = games.Select(g => new GameItem(g.ExeName, string.IsNullOrWhiteSpace(g.Name) ? g.ExeName : $"{g.Name}  ({g.ExeName})")).ToList();

            GameList.ItemsSource = items;
            CmbCopyFrom.ItemsSource = items;
            ChkAutostart.IsChecked = _config.Current.Autostart;
            ChkHotkey.IsChecked = _config.Current.IsHotkeyEnabled;

            var target = games.FirstOrDefault(g => g.ExeName == selectExe) ?? games.FirstOrDefault();
            _selectedExe = target?.ExeName;
            GameList.SelectedValue = _selectedExe;

            EditorPanel.IsEnabled = target is not null;
            BtnRemove.IsEnabled = target is not null;
            if (target is not null) LoadFields(target);
        }
        finally
        {
            _isLoading = false;
        }

        _controller.SetPreview(_selectedExe);
    }

    private void LoadFields(GameProfile p)
    {
        TxtName.Text = p.Name;
        TxtExe.Text = p.ExeName;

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
        UpdateConfig(c => c with
        {
            Games = c.Games.Select(g => g.ExeName == exe ? ProfileNormalizer.Normalize(edit(g)) : g).ToList(),
        });
    }

    private string? PickColor(string current)
        => ColorPickerDialog.Pick(this, current);

    private GameProfile? Selected => _config.Current.Games.FirstOrDefault(g => g.ExeName == _selectedExe);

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
        if (Selected is not { } game) return;

        var answer = MessageBox.Show(this, $"'{game.Name}' 설정을 삭제할까요?", "GameClock", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        UpdateConfig(c => c with { Games = c.Games.Where(g => g.ExeName != game.ExeName).ToList() });
        ReloadAll(null);
    }

    private void OnCopyFromClick(object sender, RoutedEventArgs e)
    {
        if (CmbCopyFrom.SelectedValue is not string sourceExe || sourceExe == _selectedExe) return;

        var source = _config.Current.Games.FirstOrDefault(g => g.ExeName == sourceExe);
        if (source is null) return;

        Commit(g => source with { ExeName = g.ExeName, Name = g.Name });
        ReloadAll(_selectedExe);
    }

    // ───────────── 항목별 변경 ─────────────

    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        var name = TxtName.Text;
        Commit(g => g with { Name = name });
        RefreshListLabelOnly();
    }

    private void RefreshListLabelOnly()
    {
        // 이름 입력 중에는 목록 선택/포커스를 건드리지 않고 라벨만 갱신한다.
        if (_isLoading) return;
        var items = _config.Current.Games.Select(g => new GameItem(g.ExeName, string.IsNullOrWhiteSpace(g.Name) ? g.ExeName : $"{g.Name}  ({g.ExeName})")).ToList();

        _isLoading = true;
        try
        {
            GameList.ItemsSource = items;
            GameList.SelectedValue = _selectedExe;
            CmbCopyFrom.ItemsSource = items;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void OnFontChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbFont.SelectedItem is not string font) return;
        Commit(g => g with { FontFamily = font });
    }

    private void OnSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        TxtSize.Text = $"{e.NewValue:0}";
        Commit(g => g with { FontSize = e.NewValue });
    }

    private void OnBoldClick(object sender, RoutedEventArgs e)
        => Commit(g => g with { IsBold = ChkBold.IsChecked == true });

    private void OnTextColorClick(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } p || PickColor(p.TextColor) is not { } color) return;
        SetSwatch(SwTextColor, color);
        Commit(g => g with { TextColor = color });
    }

    private void OnBackgroundClick(object sender, RoutedEventArgs e)
        => Commit(g => g with { HasBackground = ChkBackground.IsChecked == true });

    private void OnBackgroundColorClick(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } p || PickColor(p.BackgroundColor) is not { } color) return;
        SetSwatch(SwBackgroundColor, color);
        Commit(g => g with { BackgroundColor = color });
    }

    private void OnBackgroundOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        TxtBackgroundOpacity.Text = $"{e.NewValue:0}%";
        Commit(g => g with { BackgroundOpacity = e.NewValue / 100 });
    }

    private void OnOutlineClick(object sender, RoutedEventArgs e)
        => Commit(g => g with { HasOutline = ChkOutline.IsChecked == true });

    private void OnOutlineColorClick(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } p || PickColor(p.OutlineColor) is not { } color) return;
        SetSwatch(SwOutlineColor, color);
        Commit(g => g with { OutlineColor = color });
    }

    private void OnOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isLoading) return;
        TxtOpacity.Text = $"{e.NewValue:0}%";
        Commit(g => g with { Opacity = e.NewValue / 100 });
    }

    private void OnAnchorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbAnchor.SelectedIndex < 0) return;
        var anchor = (Anchor)CmbAnchor.SelectedIndex;
        Commit(g => g with { Anchor = anchor });
    }

    private void OnOffsetChanged(object sender, TextChangedEventArgs e)
    {
        // 입력 도중(빈 칸, '-')인 칸은 현재 저장값을 유지하고, 올바른 정수인 칸만 반영한다.
        var hasX = int.TryParse(TxtOffsetX.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x);
        var hasY = int.TryParse(TxtOffsetY.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y);
        if (!hasX && !hasY) return;

        Commit(g => g with { OffsetX = hasX ? x : g.OffsetX, OffsetY = hasY ? y : g.OffsetY });
    }

    /// <summary>입력칸을 벗어날 때 실제 저장된(보정된) 값으로 화면을 되돌려 입력과 저장값의 불일치를 없앤다.</summary>
    private void OnTextInputLostFocus(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } p) return;

        _isLoading = true;
        try
        {
            TxtOffsetX.Text = p.OffsetX.ToString(CultureInfo.InvariantCulture);
            TxtOffsetY.Text = p.OffsetY.ToString(CultureInfo.InvariantCulture);
            TxtFormat.Text = p.Format;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void OnSecondsClick(object sender, RoutedEventArgs e)
        => Commit(g => g with { ShowSeconds = ChkSeconds.IsChecked == true });

    private void OnUse24HourClick(object sender, RoutedEventArgs e)
        => Commit(g => g with { Use24Hour = ChkUse24Hour.IsChecked == true });

    private void OnFormatChanged(object sender, TextChangedEventArgs e)
    {
        var format = TxtFormat.Text;
        Commit(g => g with { Format = format });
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

    private void OnHotkeyClick(object sender, RoutedEventArgs e)
    {
        var requested = ChkHotkey.IsChecked == true;
        var isApplied = _setHotkey(requested);
        if (isApplied) return;

        ChkHotkey.IsChecked = false;
        MessageBox.Show(this, "단축키 Ctrl+Alt+T를 등록하지 못했습니다. 다른 프로그램이 사용 중일 수 있습니다.", "GameClock", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnClosed(object? sender, EventArgs e)
    {
        _config.Changed -= OnConfigChanged;
        _controller.SetPreview(null);
    }
}

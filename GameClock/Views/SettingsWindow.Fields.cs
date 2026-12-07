using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

using GameClock.Models;

namespace GameClock.Views;

/// <summary>설정창의 "게임" 탭 항목별 변경 처리.</summary>
public partial class SettingsWindow
{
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
}

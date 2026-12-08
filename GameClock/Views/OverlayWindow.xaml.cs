using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Models;
using GameClock.Services;

namespace GameClock.Views;

/// <summary>
/// 투명·항상 위·클릭 통과 시계 창. 편집 모드에서는 클릭 통과를 풀고 드래그로 위치를 옮길 수 있다.
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly DispatcherTimer _timer;
    private GameProfile? _profile;
    private ClockOverride? _override;
    private PxRect _monitor;
    private PxRect _positionedMonitor;
    private string _lastText = "";
    private bool _isEditMode;

    public OverlayWindow()
    {
        InitializeComponent();

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => RefreshText();
        SourceInitialized += (_, _) => ApplyExStyles();
        MouseLeftButtonDown += OnMouseLeftButtonDown;
    }

    /// <summary>드래그가 끝났을 때 새 앵커, 여백(px), 그리고 창이 놓인 모니터를 알린다.</summary>
    public event Action<Anchor, int, int, PxRect>? PositionDragged;

    /// <param name="clockOverride">종료 임박 구간의 덮어쓰기(굵게·배경색·남은 시간). 평소에는 null.</param>
    public void Present(GameProfile profile, PxRect monitor, ClockOverride? clockOverride = null)
    {
        var isStyleChanged = !Equals(profile, _profile) || !Equals(clockOverride, _override);
        _override = clockOverride;
        var isMonitorChanged = monitor != _monitor;
        _profile = profile;
        _monitor = monitor;

        if (!IsVisible)
        {
            // 위치가 정해지기 전에 좌상단에 번쩍이지 않도록 투명하게 띄운 뒤 스타일 적용 시 되돌린다.
            Opacity = 0;
            MoveToMonitor();
            Show();
        }
        else if (isMonitorChanged)
        {
            MoveToMonitor();
        }

        if (!_timer.IsEnabled) _timer.Start();

        RefreshText(force: isStyleChanged || isMonitorChanged);
        if (isStyleChanged) ApplyStyle(profile);
        NativeMethods.BringToTopmost(Handle);
    }

    public void HideOverlay()
    {
        _timer.Stop();
        _profile = null;
        _override = null;
        _lastText = "";
        if (IsVisible) Hide();
    }

    public void SetEditMode(bool isEditMode)
    {
        _isEditMode = isEditMode;
        Box.BorderBrush = isEditMode ? Brushes.DeepSkyBlue : Brushes.Transparent;
        Box.Cursor = isEditMode ? Cursors.SizeAll : Cursors.Arrow;
        ApplyExStyles();
        if (_profile is not null) ApplyStyle(_profile);
    }

    private IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

    private void ApplyExStyles()
    {
        var add = NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        var remove = 0L;
        if (_isEditMode) remove |= NativeMethods.WS_EX_TRANSPARENT;
        else add |= NativeMethods.WS_EX_TRANSPARENT;

        NativeMethods.SetExStyle(Handle, add, remove);
    }

    private void ApplyStyle(GameProfile p)
    {
        // 종료 경고는 흐린 투명도 설정이어도 또렷해야 한다.
        Opacity = _override is null ? p.Opacity : 1.0;

        if (_override?.BackgroundColor is { } warningColor)
        {
            Box.Background = new SolidColorBrush(ParseColor(warningColor));
            return;
        }

        var backgroundAlpha = p.HasBackground ? Math.Clamp(p.BackgroundOpacity, 0, 1) : 0;
        // 레이어드 창은 알파 0 영역을 클릭이 통과하므로, 편집 모드에서는 거의 투명한 배경을 깔아 박스 전체를 잡을 수 있게 한다.
        // 창 전체 투명도가 곱해져도 최종 알파가 0으로 반올림되지 않도록 투명도에 맞춰 보정한다.
        var minEditAlpha = Math.Ceiling(1.0 / Math.Max(p.Opacity, 0.1)) / 255.0;
        if (_isEditMode && backgroundAlpha < minEditAlpha) backgroundAlpha = minEditAlpha;

        Box.Background = backgroundAlpha <= 0
            ? Brushes.Transparent
            : new SolidColorBrush(WithAlpha(ParseColor(p.HasBackground ? p.BackgroundColor : "#000000"), backgroundAlpha));
    }

    private void MoveToMonitor()
    {
        NativeMethods.MoveWindow(Handle, _monitor.Left, _monitor.Top);
        _positionedMonitor = _monitor;
    }

    private void RefreshText(bool force = false)
    {
        if (_profile is null) return;

        var text = _override?.Text
            ?? TimeFormatter.Format(DateTime.Now, _profile.Format, _profile.ShowSeconds, _profile.Use24Hour);
        if (!force && text == _lastText) return;
        _lastText = text;

        var fill = new SolidColorBrush(ParseColor(_override?.TextColor ?? _profile.TextColor));
        // 색 순환 중에는 외곽선이 대비를 해치므로 그리지 않는다.
        var hasOutline = _profile.HasOutline && _override?.TextColor is null;
        var outline = hasOutline ? new SolidColorBrush(ParseColor(_profile.OutlineColor)) : null;
        ClockText.Set(text, new FontFamily(_profile.FontFamily), _profile.FontSize * (_override?.Scale ?? 1.0),
            _override?.IsBold == true || _profile.IsBold, fill, outline);

        UpdateLayout();
        Reposition();
    }

    private void Reposition()
    {
        if (_profile is null) return;

        // 모니터가 바뀌었으면 먼저 그 모니터로 옮겨 DPI를 확정한 뒤 크기를 측정한다.
        if (_monitor != _positionedMonitor)
        {
            MoveToMonitor();
            UpdateLayout();
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var size = new PxSize((int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY));
        var pos = AnchorMath.ToPosition(_monitor, size, _profile.Anchor, _profile.OffsetX, _profile.OffsetY);
        NativeMethods.MoveWindow(Handle, pos.X, pos.Y);
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isEditMode || _profile is null || e.ButtonState != MouseButtonState.Pressed) return;

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            return; // 핸들러 실행 전에 버튼이 이미 떼어진 경우 — 드래그 없이 무시한다.
        }

        // 다른 모니터로 끌었으면 그 모니터를 기준으로 앵커와 여백을 역산한다.
        var bounds = NativeMethods.GetWindowBounds(Handle);
        var monitor = NativeMethods.GetMonitorOfWindow(Handle);
        var (anchor, offsetX, offsetY) = AnchorMath.FromPosition(
            monitor, new PxSize(bounds.Width, bounds.Height), new PxPoint(bounds.Left, bounds.Top));

        _monitor = monitor;
        _positionedMonitor = monitor;
        PositionDragged?.Invoke(anchor, offsetX, offsetY, monitor);
    }

    private static Color ParseColor(string hex)
        => ProfileNormalizer.IsValidColor(hex) ? (Color)ColorConverter.ConvertFromString(hex) : Colors.White;

    private static Color WithAlpha(Color color, double opacity)
        => Color.FromArgb((byte)Math.Max(1, Math.Round(Math.Clamp(opacity, 0, 1) * 255)), color.R, color.G, color.B);
}

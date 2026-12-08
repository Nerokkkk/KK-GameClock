using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Services;

namespace GameClock.Views;

/// <summary>
/// 포커스를 뺏지 않고 클릭이 통과하는 알림창. 화면 위쪽 가운데에 뜬다.
/// 오른쪽 위의 X만 클릭을 받아야 하므로 X는 따로 띄우는 작은 창(AlertCloseWindow)이다.
/// 유지 시간이 있으면 스스로 닫히고, 없으면(null) 닫으라고 할 때까지 남는다.
/// </summary>
public partial class AlertWindow : Window
{
    private const int FinishAlertSeconds = 3;
    private static readonly TimeSpan BlinkInterval = TimeSpan.FromMilliseconds(500);

    private readonly DispatcherTimer? _closeTimer;
    private readonly DispatcherTimer? _blinkTimer;

    public AlertWindow(string message, string hint, int? seconds, bool isBlinking = false)
    {
        InitializeComponent();
        TxtMessage.Text = message;
        TxtHint.Text = hint;
        TxtHint.Visibility = hint.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        if (seconds is { } duration)
        {
            _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(duration) };
            _closeTimer.Tick += (_, _) => Close();
        }

        if (isBlinking)
        {
            _blinkTimer = new DispatcherTimer { Interval = BlinkInterval };
            _blinkTimer.Tick += (_, _) => Opacity = Opacity < 1 ? 1 : 0.25;
        }

        SourceInitialized += (_, _) => NativeMethods.SetExStyle(Handle,
            NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW
            | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT, 0);
        Closed += (_, _) =>
        {
            _closeTimer?.Stop();
            _blinkTimer?.Stop();
        };
    }

    /// <summary>카운트다운 0초 알림: 깜박이다가 3초 뒤에 닫힌다. 초과 시간은 시계 자리가 계속 보여준다.</summary>
    public static AlertWindow ForCountdownFinish(string hint)
        => new("시간이 됐습니다", hint, FinishAlertSeconds, isBlinking: true);

    private IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

    /// <param name="topPercent">화면 높이에서 알림창 윗변이 놓일 위치(%).</param>
    public void ShowOn(PxRect monitor, int topPercent = 12)
    {
        // 대상 모니터로 먼저 옮겨 DPI를 확정한 뒤 크기를 재고 가운데에 놓는다.
        Opacity = 0;
        NativeMethods.MoveWindow(Handle, monitor.Left, monitor.Top);
        Show();
        UpdateLayout();

        var dpi = VisualTreeHelper.GetDpi(this);
        var width = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX);
        var left = monitor.Left + (monitor.Width - width) / 2;
        // 기본값 12%는 상단에 둔 시계와 겹치지 않는 자리다.
        var top = monitor.Top + monitor.Height * topPercent / 100;
        NativeMethods.MoveWindow(Handle, left, top);
        Opacity = 1;
        NativeMethods.BringToTopmost(Handle);
        // 주인 창이 닫히면(시간 만료, 교체) X도 함께 닫힌다.
        new AlertCloseWindow { Owner = this }.ShowAt(left + width, top, dpi.DpiScaleX);
        _closeTimer?.Start();
        _blinkTimer?.Start();
    }
}

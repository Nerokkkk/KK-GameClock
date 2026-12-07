using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Services;

namespace GameClock.Views;

/// <summary>포커스를 뺏지 않고 클릭이 통과하는 알림창. 화면 위쪽 가운데에 떴다가 스스로 닫힌다.</summary>
public partial class AlertWindow : Window
{
    private readonly DispatcherTimer _closeTimer;

    public AlertWindow(string message, string hint, int seconds)
    {
        InitializeComponent();
        TxtMessage.Text = message;
        TxtHint.Text = hint;
        TxtHint.Visibility = hint.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        _closeTimer.Tick += (_, _) => Close();
        SourceInitialized += (_, _) => NativeMethods.SetExStyle(Handle,
            NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW
            | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT, 0);
        Closed += (_, _) => _closeTimer.Stop();
    }

    private IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

    public void ShowOn(PxRect monitor)
    {
        // 대상 모니터로 먼저 옮겨 DPI를 확정한 뒤 크기를 재고 가운데에 놓는다.
        Opacity = 0;
        NativeMethods.MoveWindow(Handle, monitor.Left, monitor.Top);
        Show();
        UpdateLayout();

        var dpi = VisualTreeHelper.GetDpi(this);
        var width = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX);
        // 상단에 둔 시계와 겹치지 않게 화면 높이의 12% 지점에 놓는다.
        NativeMethods.MoveWindow(Handle, monitor.Left + (monitor.Width - width) / 2, monitor.Top + monitor.Height * 12 / 100);
        Opacity = 1;
        NativeMethods.BringToTopmost(Handle);
        _closeTimer.Start();
    }
}

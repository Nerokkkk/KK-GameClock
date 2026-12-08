using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

using GameClock.Core;
using GameClock.Services;

namespace GameClock.Views;

/// <summary>팝업을 대상 모니터 가운데에 띄우고 키보드 포커스를 준다.</summary>
internal static class WindowPlacement
{
    public static void ShowCentered(Window window, PxRect monitor, IInputElement focus)
    {
        // 대상 모니터로 먼저 옮겨 DPI를 확정한 뒤 크기를 재고 가운데에 놓는다.
        window.Opacity = 0;
        var handle = new WindowInteropHelper(window).EnsureHandle();
        NativeMethods.MoveWindow(handle, monitor.Left, monitor.Top);
        window.Show();
        window.UpdateLayout();

        var dpi = VisualTreeHelper.GetDpi(window);
        var width = (int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX);
        var height = (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY);
        NativeMethods.MoveWindow(
            handle, monitor.Left + (monitor.Width - width) / 2, monitor.Top + (monitor.Height - height) / 2);
        window.Opacity = 1;
        window.Activate();
        Keyboard.Focus(focus);
    }
}

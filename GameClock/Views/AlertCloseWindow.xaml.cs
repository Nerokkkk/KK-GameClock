using System;
using System.Windows;
using System.Windows.Interop;

using GameClock.Services;

namespace GameClock.Views;

/// <summary>
/// 알림창의 X 버튼만 담는 창. 알림창 본문은 클릭이 통과해야 해서 따로 둔다.
/// 클릭은 받되 포커스는 뺏지 않는다. 누르면 주인(알림창)을 닫는다.
/// </summary>
public partial class AlertCloseWindow : Window
{
    private const int Inset = 6;

    public AlertCloseWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => NativeMethods.SetExStyle(Handle,
            NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE, 0);
    }

    private IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

    /// <param name="right">알림창의 오른쪽 변(px).</param>
    /// <param name="top">알림창의 윗변(px).</param>
    public void ShowAt(int right, int top, double scale)
    {
        var x = right - (int)Math.Ceiling((BtnClose.Width + Inset) * scale);
        var y = top + (int)Math.Ceiling(Inset * scale);
        NativeMethods.MoveWindow(Handle, x, y);
        Show();
        NativeMethods.BringToTopmost(Handle);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Owner?.Close();
}

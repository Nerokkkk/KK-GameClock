using System;
using System.Windows.Input;
using System.Windows.Interop;

using GameClock.Core;

namespace GameClock.Services;

/// <summary>RegisterHotKey 래퍼. 메시지 전용 창으로 WM_HOTKEY를 받는다.</summary>
public sealed class Win32HotkeyRegistrar : IHotkeyRegistrar, IDisposable
{
    private static readonly IntPtr MessageOnlyParent = new(-3);

    private readonly HwndSource _source;

    public Win32HotkeyRegistrar()
    {
        var parameters = new HwndSourceParameters("GameClockHotkey") { ParentWindow = MessageOnlyParent, WindowStyle = 0 };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public event Action<int>? Pressed;

    // ModifierKeys의 값(Alt 1, Control 2, Shift 4, Windows 8)은 Win32의 MOD_* 값과 같다.
    public bool Register(int id, HotkeyGesture gesture)
        => NativeMethods.RegisterHotKey(_source.Handle, id,
            (uint)gesture.Modifiers | NativeMethods.MOD_NOREPEAT, (uint)KeyInterop.VirtualKeyFromKey(gesture.Key));

    public void Unregister(int id) => NativeMethods.UnregisterHotKey(_source.Handle, id);

    public void Dispose() => _source.Dispose();

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != NativeMethods.WM_HOTKEY) return IntPtr.Zero;

        handled = true;
        Pressed?.Invoke(wParam.ToInt32());
        return IntPtr.Zero;
    }
}

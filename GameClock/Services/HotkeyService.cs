using System;
using System.Windows.Interop;

namespace GameClock.Services;

/// <summary>전역 단축키 Ctrl+Alt+T. 메시지 전용 창으로 WM_HOTKEY를 받는다.</summary>
public sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0x6B6B;
    private const uint VkT = 0x54;
    private static readonly IntPtr MessageOnlyParent = new(-3);

    private readonly HwndSource _source;
    private bool _isRegistered;

    public HotkeyService()
    {
        var parameters = new HwndSourceParameters("GameClockHotkey") { ParentWindow = MessageOnlyParent, WindowStyle = 0 };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public event Action? Pressed;

    /// <returns>등록 성공 여부 (다른 프로그램이 이미 쓰는 조합이면 false).</returns>
    public bool SetEnabled(bool isEnabled)
    {
        if (isEnabled == _isRegistered) return true;

        if (!isEnabled)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, HotkeyId);
            _isRegistered = false;
            return true;
        }

        _isRegistered = NativeMethods.RegisterHotKey(
            _source.Handle, HotkeyId, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, VkT);
        return _isRegistered;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != NativeMethods.WM_HOTKEY || wParam.ToInt32() != HotkeyId) return IntPtr.Zero;

        handled = true;
        Pressed?.Invoke();
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        SetEnabled(false);
        _source.Dispose();
    }
}

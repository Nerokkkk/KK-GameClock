using System;
using System.Windows.Interop;

namespace GameClock.Services;

/// <summary>전역 단축키 Ctrl+Alt+키 하나. 메시지 전용 창으로 WM_HOTKEY를 받는다.</summary>
public sealed class HotkeyService : IDisposable
{
    private static readonly IntPtr MessageOnlyParent = new(-3);

    private readonly HwndSource _source;
    private readonly int _id;
    private readonly uint _virtualKey;
    private bool _isRegistered;

    /// <param name="id">단축키마다 다른 식별자.</param>
    /// <param name="key">영문 대문자 키.</param>
    public HotkeyService(int id, char key)
    {
        _id = id;
        _virtualKey = key;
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
            NativeMethods.UnregisterHotKey(_source.Handle, _id);
            _isRegistered = false;
            return true;
        }

        _isRegistered = NativeMethods.RegisterHotKey(
            _source.Handle, _id, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, _virtualKey);
        return _isRegistered;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != NativeMethods.WM_HOTKEY || wParam.ToInt32() != _id) return IntPtr.Zero;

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

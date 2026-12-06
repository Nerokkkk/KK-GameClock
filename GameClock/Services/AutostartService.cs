using System;
using System.Security;

using Microsoft.Win32;

namespace GameClock.Services;

/// <summary>HKCU\...\Run 레지스트리로 부팅 자동실행을 등록/해제한다 (관리자 권한 불필요).</summary>
public static class AutostartService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "GameClock";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(ValueName) is string;
    }

    /// <returns>요청한 상태로 바꾸는 데 성공하면 true.</returns>
    public static bool SetEnabled(bool isEnabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (isEnabled)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exePath)) return false;
                key.SetValue(ValueName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            ErrorLog.Write(ex);
            return false;
        }
    }
}

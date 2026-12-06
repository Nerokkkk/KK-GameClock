using System;
using System.IO;

namespace GameClock.Services;

/// <summary>오류를 %APPDATA%\GameClock\error.log에 남긴다. 로그 기록 실패는 앱 동작을 막지 않는다.</summary>
public static class ErrorLog
{
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameClock", "error.log");

    public static void Write(Exception exception)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {exception}{Environment.NewLine}");
        }
        catch (Exception logError) when (logError is IOException or UnauthorizedAccessException)
        {
            // 로그를 쓸 수 없으면 디버거 출력으로만 남긴다 (더 이상 전파할 곳이 없음).
            System.Diagnostics.Debug.WriteLine($"ErrorLog 실패: {logError.Message}");
        }
    }
}

using System;
using System.IO;

namespace GameClock.Services;

/// <summary>오류를 error.log(기본 %APPDATA%\GameClock)에 남긴다. 로그 기록 실패는 앱 동작을 막지 않는다.</summary>
public static class ErrorLog
{
    /// <summary>로그 파일 경로. 테스트와 격리 실행에서는 임시 경로로 바꾼다.</summary>
    public static string LogPath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameClock", "error.log");

    private static readonly object WriteLock = new();

    public static void Write(Exception exception) => Write(exception.ToString());

    public static void Write(string message)
    {
        try
        {
            lock (WriteLock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
            }
        }
        catch (Exception logError) when (logError is IOException or UnauthorizedAccessException)
        {
            // 로그를 쓸 수 없으면 디버거 출력으로만 남긴다 (더 이상 전파할 곳이 없음).
            System.Diagnostics.Debug.WriteLine($"ErrorLog 실패: {logError.Message}");
        }
    }
}

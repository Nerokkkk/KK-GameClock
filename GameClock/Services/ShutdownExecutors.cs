using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

using GameClock.Models;

namespace GameClock.Services;

/// <summary>shutdown.exe로 Windows를 종료한다. 일반 사용자 권한으로 동작한다.</summary>
public sealed class SystemShutdownExecutor : IShutdownExecutor
{
    private const int TimeoutMs = 5000;

    private readonly Func<string, string, int> _run;

    /// <param name="run">(파일, 인자) → 종료 코드. 테스트는 반드시 가짜를 넣는다.</param>
    public SystemShutdownExecutor(Func<string, string, int> run) => _run = run;

    public static SystemShutdownExecutor CreateReal() => new(RunProcess);

    public bool Execute(bool isForce)
    {
        var path = Path.Combine(Environment.SystemDirectory, "shutdown.exe");
        var arguments = isForce ? "/s /t 0 /f" : "/s /t 0";
        try
        {
            var exitCode = _run(path, arguments);
            if (exitCode == 0) return true;

            ErrorLog.Write($"종료 명령 실패 (shutdown.exe 종료 코드 {exitCode})");
            return false;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ErrorLog.Write(ex);
            return false;
        }
    }

    private static int RunProcess(string path, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = false, CreateNoWindow = true })
            ?? throw new InvalidOperationException("shutdown.exe를 시작하지 못했습니다.");

        // 제때 끝나지 않으면 요청은 전달된 것으로 본다.
        return process.WaitForExit(TimeoutMs) ? process.ExitCode : 0;
    }
}

/// <summary>PC를 끄지 않고 기록만 남긴다.</summary>
public sealed class DryRunExecutor : IShutdownExecutor
{
    private readonly Action<string> _log;

    public DryRunExecutor(Action<string> log) => _log = log;

    public bool Execute(bool isForce)
    {
        _log($"종료 실행됨(드라이런){(isForce ? " [강제]" : "")}");
        return true;
    }
}

public static class ShutdownExecutors
{
    public static IShutdownExecutor Select(ShutdownSettings settings, bool isSandbox, IShutdownExecutor system, IShutdownExecutor dryRun)
        => settings.IsDryRun || isSandbox ? dryRun : system;
}

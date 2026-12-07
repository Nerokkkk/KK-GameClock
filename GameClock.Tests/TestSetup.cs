using System;
using System.IO;
using System.Runtime.CompilerServices;

using GameClock.Services;

namespace GameClock.Tests;

/// <summary>테스트가 사용자의 실제 error.log에 쓰지 않도록 로그 경로를 임시 폴더로 돌린다.</summary>
internal static class TestSetup
{
    internal static readonly string LogPath =
        Path.Combine(Path.GetTempPath(), "GameClockTestLog_" + Guid.NewGuid().ToString("N"), "error.log");

    [ModuleInitializer]
    internal static void Initialize() => ErrorLog.LogPath = LogPath;
}

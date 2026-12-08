using System.IO;

namespace GameClock.Services;

/// <summary>
/// 설정·로그 위치. 환경 변수 GAMECLOCK_DATA_DIR을 지정하면 격리 실행이 된다
/// (실사용 설정과 자동실행 등록을 건드리지 않고, 종료는 항상 드라이런).
/// </summary>
public sealed record AppPaths(string DataDirectory, bool IsSandbox)
{
    public const string DataDirectoryVariable = "GAMECLOCK_DATA_DIR";

    public string ConfigPath => Path.Combine(DataDirectory, "config.json");
    public string LogPath => Path.Combine(DataDirectory, "error.log");
    public string TickTickTokenPath => Path.Combine(DataDirectory, TickTickTokenStore.FileName);

    public static AppPaths Resolve(string? overrideDirectory, string appData)
        => string.IsNullOrWhiteSpace(overrideDirectory)
            ? new AppPaths(Path.Combine(appData, "GameClock"), false)
            : new AppPaths(overrideDirectory, true);
}

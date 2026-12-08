using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

using GameClock.Core;
using GameClock.Models;

namespace GameClock.Services;

/// <summary>
/// config.json 읽기/쓰기. 변경은 디바운스(기본 300ms)로 묶어 저장하고,
/// 임시 파일에 쓴 뒤 교체하므로 저장 도중 종료되어도 기존 파일이 깨지지 않는다.
/// </summary>
public sealed class ConfigService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private readonly int _debounceMs;
    private readonly Timer _saveTimer;
    private readonly object _lock = new();
    private bool _isDirty;
    private bool _isDisposed;
    private bool _isSaveBlocked;

    public ConfigService(string path, int debounceMs = 300)
    {
        _path = path;
        _debounceMs = debounceMs;
        _saveTimer = new Timer(_ => SaveNow(), null, Timeout.Infinite, Timeout.Infinite);
        Current = AppConfig.CreateDefault();
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameClock", "config.json");

    public AppConfig Current { get; private set; }

    /// <summary>true면 이번 실행에서 config.json이 새로 만들어졌다(최초 실행).</summary>
    public bool IsFirstRun { get; private set; }

    /// <summary>사용자에게 알려야 할 문제(손상된 파일 복구, 저장 실패 등). UI 스레드가 아닐 수 있다.</summary>
    public event Action<string>? WarningRaised;

    /// <summary>Update로 설정이 바뀔 때 호출자 스레드에서 발생한다.</summary>
    public event Action? Changed;

    public void Load()
    {
        if (!File.Exists(_path))
        {
            IsFirstRun = true;
            Current = AppConfig.CreateDefault();
            _isDirty = true;
            SaveNow();
            return;
        }

        try
        {
            using var stream = File.OpenRead(_path);
            var loaded = JsonSerializer.Deserialize<AppConfig>(stream, JsonOptions);
            Current = Sanitize(loaded ?? AppConfig.CreateDefault());
        }
        catch (JsonException)
        {
            // 내용이 손상된 경우: 백업 후 기본값으로 시작하고, 다음 변경 시 새 파일로 대체한다.
            var isBackedUp = BackupCorruptFile();
            Current = AppConfig.CreateDefault();

            // 백업에 실패했다면 원본을 지우지 않도록 이번 실행에서는 저장을 막는다.
            _isDirty = isBackedUp;
            _isSaveBlocked = !isBackedUp;
            WarningRaised?.Invoke(isBackedUp
                ? "설정 파일을 읽을 수 없어 기본값으로 시작합니다. 이전 파일은 config.json.bad로 보관했습니다."
                : "설정 파일을 읽을 수 없고 백업도 실패해, 이번 실행에서는 설정이 저장되지 않습니다.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 파일이 잠겨 있거나 권한 문제인 경우: 정상 파일일 수 있으므로 절대 덮어쓰지 않는다.
            ErrorLog.Write(ex);
            Current = AppConfig.CreateDefault();
            _isSaveBlocked = true;
            WarningRaised?.Invoke("설정 파일에 접근할 수 없어 이번 실행에서는 설정이 저장되지 않습니다. 앱을 다시 실행해 주세요.");
        }
    }

    public void Update(Func<AppConfig, AppConfig> change)
    {
        lock (_lock)
        {
            if (_isDisposed) return;

            Current = Sanitize(change(Current));
            _isDirty = true;
            _saveTimer.Change(_debounceMs, Timeout.Infinite);
        }

        Changed?.Invoke();
    }

    /// <summary>대기 중인 디바운스를 건너뛰고 즉시 저장한다. 변경이 없으면 아무것도 하지 않는다.</summary>
    public void SaveNow()
    {
        string? warning = null;

        lock (_lock)
        {
            if (_isDisposed || _isSaveBlocked || !_isDirty) return;
            warning = WriteToDisk();
        }

        // 락 밖에서 알려 구독자가 다시 ConfigService를 호출해도 교착되지 않게 한다.
        if (warning is not null) WarningRaised?.Invoke(warning);
    }

    public void Dispose()
    {
        string? warning = null;

        // 마지막 저장과 종료 표시를 하나의 락 안에서 처리해 Update/타이머 콜백과의 경합을 없앤다.
        lock (_lock)
        {
            if (_isDisposed) return;

            _isDisposed = true;
            _saveTimer.Dispose();
            if (_isDirty && !_isSaveBlocked) warning = WriteToDisk();
        }

        if (warning is not null) WarningRaised?.Invoke(warning);
    }

    /// <returns>실패 시 사용자에게 보일 메시지, 성공하면 null.</returns>
    private string? WriteToDisk()
    {
        var tempPath = _path + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            File.WriteAllText(tempPath, JsonSerializer.Serialize(Current, JsonOptions));
            if (File.Exists(_path)) File.Replace(tempPath, _path, null);
            else File.Move(tempPath, _path);

            _isDirty = false;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(ex);
            DeleteQuietly(tempPath);
            return "설정을 저장하지 못했습니다. 폴더 권한이나 디스크 상태를 확인해 주세요.";
        }
    }

    private bool BackupCorruptFile()
    {
        try
        {
            File.Copy(_path, _path + ".bad", overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(ex);
            return false;
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(ex);
        }
    }

    /// <summary>중복·빈 exe를 제거하고 값 범위를 보정한다.</summary>
    private static AppConfig Sanitize(AppConfig config)
    {
        var seen = new HashSet<string>();
        var games = (config.Games ?? Array.Empty<GameProfile>())
            .Where(g => g is not null)
            .Select(ProfileNormalizer.Normalize)
            .Where(g => g.ExeName.Length > 0 && seen.Add(g.ExeName))
            .ToList();

        return config with
        {
            Games = games,
            DefaultProfile = ProfileNormalizer.Normalize(config.DefaultProfile ?? new AppConfig().DefaultProfile) with { ExeName = "" },
            Shutdown = ShutdownNormalizer.Normalize(config.Shutdown, File.Exists),
            Countdown = ShutdownNormalizer.NormalizeCountdown(config.Countdown, File.Exists),
            Hotkeys = HotkeyMap.Normalize(config.Hotkeys),
        };
    }
}

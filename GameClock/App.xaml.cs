using System;
using System.Net.Http;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

using GameClock.Core;
using GameClock.Services;
using GameClock.Views;

namespace GameClock;

/// <summary>진입점. 중복 실행을 막고 각 서비스를 연결한다.</summary>
public partial class App : Application
{
    private const string SingleInstanceName = @"Local\KKGameClock.SingleInstance";
    private const string ShowSettingsEventName = @"Local\KKGameClock.ShowSettings";

    private readonly AppPaths _paths = AppPaths.Resolve(
        Environment.GetEnvironmentVariable(AppPaths.DataDirectoryVariable),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    private Mutex? _singleInstance;
    private EventWaitHandle? _showSettingsEvent;
    private RegisteredWaitHandle? _showSettingsWait;

    private ConfigService? _config;
    private OverlayWindow? _overlay;
    private ClockController? _controller;
    private ForegroundWatcher? _watcher;
    private TrayIconService? _tray;
    private Win32HotkeyRegistrar? _registrar;
    private HotkeyManager? _hotkeys;
    private SettingsWindow? _settings;
    private ShutdownCoordinator? _shutdown;
    private TickTickTokenStore? _tokenStore;
    private ITickTickClient? _tickTick;

    // 격리 실행은 실사용 중인 인스턴스와 서로 간섭하지 않는다.
    private string InstanceSuffix => _paths.IsSandbox ? ".Sandbox" : "";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
        ErrorLog.LogPath = _paths.LogPath;

        _singleInstance = new Mutex(true, SingleInstanceName + InstanceSuffix, out var isFirstInstance);
        if (!isFirstInstance)
        {
            SignalRunningInstance();
            _singleInstance.Dispose();
            Shutdown();
            return;
        }

        // 윈도우 로그오프/종료 시 디바운스 대기 중인 변경이 유실되지 않게 즉시 저장한다.
        SessionEnding += (_, _) => _config?.SaveNow();

        _showSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName + InstanceSuffix);
        _showSettingsWait = ThreadPool.RegisterWaitForSingleObject(
            _showSettingsEvent, (_, _) => Dispatcher.BeginInvoke(OpenSettings), null, Timeout.Infinite, false);

        StartServices();
    }

    private void StartServices()
    {
        _config = new ConfigService(_paths.ConfigPath);
        _config.WarningRaised += message => Dispatcher.BeginInvoke(() => _tray?.ShowBalloon(message));
        _config.Load();

        _overlay = new OverlayWindow();
        _controller = new ClockController(_config, _overlay);

        _tray = new TrayIconService();
        _tray.OpenSettingsRequested += OpenSettings;
        _tray.ToggleVisibilityRequested += () => _controller.ToggleHidden();
        _tray.AutostartToggleRequested += requested => SetAutostart(requested);
        _tray.ExitRequested += ExitApplication;
        _controller.VisibilityChanged += () => _tray.SetHiddenState(_controller.IsHidden);

        // 설정 파일이 기준이다. 켜져 있으면 exe를 옮긴 경우에도 최신 경로로 다시 등록하고, 꺼져 있으면 레지스트리 항목을 제거한다.
        if (!_paths.IsSandbox && (_config.Current.Autostart || AutostartService.IsEnabled()))
            AutostartService.SetEnabled(_config.Current.Autostart);
        _tray.SetAutostartChecked(_config.Current.Autostart);

        var hotkeys = StartHotkeys(_config, _controller, _tray);

        _watcher = new ForegroundWatcher();
        _watcher.Polled += _controller.OnForeground;
        _watcher.Start();

        _tokenStore = new TickTickTokenStore(_paths.TickTickTokenPath);
        _tickTick = new TickTickClient(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }, _tokenStore.Load);

        _shutdown = new ShutdownCoordinator(_config, _controller, _tray, _paths, hotkeys, _tickTick);
        _shutdown.Start();

        if (_config.IsFirstRun) _tray.ShowBalloon("트레이 아이콘을 더블클릭하면 설정창이 열립니다.");
    }

    private HotkeyManager StartHotkeys(ConfigService config, ClockController controller, TrayIconService tray)
    {
        _registrar = new Win32HotkeyRegistrar();
        _hotkeys = new HotkeyManager(
            _registrar, () => config.Current.Hotkeys, changed => config.Update(c => c with { Hotkeys = changed }));
        _hotkeys.Pressed += action =>
        {
            if (action == HotkeyAction.ToggleClock) controller.ToggleHidden();
        };

        if (!_hotkeys.SetWanted(HotkeyAction.ToggleClock, config.Current.IsHotkeyEnabled))
            tray.ShowBalloon($"단축키 {config.Current.Hotkeys.ToggleClock}를 등록하지 못했습니다. 다른 프로그램이 사용 중일 수 있습니다.");
        if (!_hotkeys.SetWanted(HotkeyAction.TaskCountdown, true))
            tray.ShowBalloon($"단축키 {config.Current.Hotkeys.TaskCountdown}를 등록하지 못했습니다. 설정의 단축키 탭에서 바꿔 주세요.");

        return _hotkeys;
    }

    private bool SetAutostart(bool isEnabled)
    {
        if (_config is null || _paths.IsSandbox || !AutostartService.SetEnabled(isEnabled)) return false;

        _config.Update(c => c with { Autostart = isEnabled });
        _tray?.SetAutostartChecked(isEnabled);
        return true;
    }

    private bool SetHotkey(bool isEnabled)
    {
        if (_config is null || _hotkeys is null) return false;
        if (!_hotkeys.SetWanted(HotkeyAction.ToggleClock, isEnabled))
        {
            _hotkeys.SetWanted(HotkeyAction.ToggleClock, false);
            return false;
        }

        _config.Update(c => c with { IsHotkeyEnabled = isEnabled });
        return true;
    }

    private void OpenSettings()
    {
        if (_config is null || _controller is null || _shutdown is null || _hotkeys is null) return;
        if (_tokenStore is null || _tickTick is null) return;

        if (_settings is not null)
        {
            _settings.Activate();
            return;
        }

        _settings = new SettingsWindow(_config, _controller, _shutdown, _hotkeys, SetAutostart, SetHotkey);
        _settings.TickTickPage.Initialize(_tokenStore, _tickTick);
        _settings.Closed += (_, _) => _settings = null;
        _settings.Show();
        _settings.Activate();
    }

    private void ExitApplication()
    {
        _watcher?.Stop();
        _shutdown?.Dispose();
        _showSettingsWait?.Unregister(null);
        _settings?.Close();
        _hotkeys?.Dispose();
        _registrar?.Dispose();
        _config?.Dispose(); // 저장 실패 경고가 해제된 트레이로 가지 않도록 트레이보다 먼저 정리한다.
        _tray?.Dispose();
        _overlay?.Close();
        _showSettingsEvent?.Dispose();
        _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();
        Shutdown();
    }

    private void SignalRunningInstance()
    {
        try
        {
            using var handle = EventWaitHandle.OpenExisting(ShowSettingsEventName + InstanceSuffix);
            handle.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            // 기존 인스턴스가 막 종료되는 중이면 신호 없이 조용히 끝낸다.
        }
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        ErrorLog.Write(e.Exception);
        _tray?.ShowBalloon("예기치 않은 오류가 발생했습니다. 자세한 내용은 error.log를 확인해 주세요.");
        e.Handled = true;
    }
}

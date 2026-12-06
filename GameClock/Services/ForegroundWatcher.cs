using System;
using System.IO;
using System.Windows.Threading;

namespace GameClock.Services;

public sealed record ForegroundInfo(string ExeName, IntPtr Hwnd);

/// <summary>주기적으로 맨 앞 창의 exe 이름을 확인한다. 이 앱 자신의 창이 맨 앞이면 알리지 않는다.</summary>
public sealed class ForegroundWatcher
{
    private readonly DispatcherTimer _timer;
    private readonly uint _ownProcessId = (uint)Environment.ProcessId;
    private uint _cachedProcessId;
    private string _cachedExe = "";

    public ForegroundWatcher(int intervalMs = 400)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(intervalMs) };
        _timer.Tick += (_, _) => Poll();
    }

    /// <summary>맨 앞 창 정보. 확인 불가(바탕화면, 경로 조회 불가 등)면 null.</summary>
    public event Action<ForegroundInfo?>? Polled;

    public void Start() => _timer.Start();
    public void Stop() => _timer.Stop();

    private void Poll()
    {
        var hwnd = NativeMethods.GetForeground(out var pid);
        if (hwnd == IntPtr.Zero || pid == 0)
        {
            _cachedProcessId = 0; // PID 재사용으로 인한 오감지를 막기 위해 캐시를 비운다.
            Polled?.Invoke(null);
            return;
        }

        if (pid == _ownProcessId) return;

        if (pid != _cachedProcessId)
        {
            var path = NativeMethods.GetProcessPath(pid);
            if (path is null)
            {
                // 일시적인 조회 실패일 수 있으므로 캐시하지 않고 다음 주기에 다시 시도한다.
                Polled?.Invoke(null);
                return;
            }

            _cachedExe = Path.GetFileName(path).ToLowerInvariant();
            _cachedProcessId = pid;
        }

        Polled?.Invoke(new ForegroundInfo(_cachedExe, hwnd));
    }
}

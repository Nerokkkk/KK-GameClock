using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace GameClock.Services;

public sealed record RunningProgram(string ExeName, string Title, string Path);

/// <summary>창이 있는 실행 중 프로그램 목록. 시스템/셸 프로세스와 자기 자신은 제외한다.</summary>
public static class RunningProgramLister
{
    private static readonly HashSet<string> ExcludedExes = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "applicationframehost.exe", "textinputhost.exe", "searchhost.exe",
        "startmenuexperiencehost.exe", "shellexperiencehost.exe", "systemsettings.exe",
        "lockapp.exe", "dwm.exe", "ctfmon.exe", "widgets.exe", "gameclock.exe",
    };

    public static IReadOnlyList<RunningProgram> List()
    {
        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var ownId = Environment.ProcessId;
        var result = new Dictionary<string, RunningProgram>(StringComparer.OrdinalIgnoreCase);

        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id == ownId) continue;

                string title;
                try
                {
                    if (process.MainWindowHandle == IntPtr.Zero) continue;
                    title = process.MainWindowTitle;
                }
                catch (InvalidOperationException)
                {
                    continue; // 조회 도중 종료된 프로세스
                }

                if (string.IsNullOrWhiteSpace(title)) continue;

                var path = NativeMethods.GetProcessPath((uint)process.Id);
                if (path is null) continue;
                if (path.StartsWith(windowsDir, StringComparison.OrdinalIgnoreCase)) continue;

                var exe = Path.GetFileName(path).ToLowerInvariant();
                if (ExcludedExes.Contains(exe)) continue;

                result.TryAdd(exe, new RunningProgram(exe, title, path));
            }
        }

        return result.Values.OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}

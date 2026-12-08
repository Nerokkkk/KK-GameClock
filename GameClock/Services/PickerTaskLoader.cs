using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GameClock.Core;

namespace GameClock.Services;

/// <summary>선택창에 보일 두 목록.</summary>
/// <param name="Warning">일부를 읽지 못했으면 사용자에게 보일 문구.</param>
public sealed record PickerTasks(
    IReadOnlyList<TimedTask> Today, IReadOnlyList<TimedTask> Overdue, string? Warning);

/// <summary>
/// 받은 편지함과 프로젝트마다 미완료 할일을 읽어 오늘 목록과 기한 지난 목록을 만든다. 읽기만 한다.
/// 문서에는 data 조회의 "inbox"가 직접 적혀 있지 않아, "inbox"를 명시한 task/undone도 함께 쓴다.
/// </summary>
public static class PickerTaskLoader
{
    private const string Inbox = "inbox";
    private const int MaxConcurrentReads = 4;

    private sealed record Read(string? ProjectId, IReadOnlyList<TickTickTaskDto>? Tasks, string? Error);

    /// <summary>할일을 하나도 읽지 못하면 TickTickException, 중단하면 OperationCanceledException.</summary>
    public static async Task<PickerTasks> LoadAsync(
        ITickTickClient client, DateTime now, TimeZoneInfo zone, CancellationToken cancel)
    {
        var (projectIds, listError) = await ReadProjectIdsAsync(client);
        cancel.ThrowIfCancellationRequested();

        var results = await ReadTasksAsync(client, projectIds, TodayTasks.QueryRange(now, zone), cancel);
        cancel.ThrowIfCancellationRequested();

        var error = listError ?? results.Select(read => read.Error).FirstOrDefault(text => text is not null);
        if (results.All(read => read.Tasks is null)) throw new TickTickException(error!);

        var tasks = results.SelectMany(read => read.Tasks ?? Array.Empty<TickTickTaskDto>()).ToList();
        return new PickerTasks(
            TodayTasks.Select(tasks, now, zone),
            OverdueTasks.Select(tasks, now, zone),
            error is null ? null : $"일부를 불러오지 못했습니다({Failed(results, listError)}). {error}");
    }

    private static async Task<(IReadOnlyList<string>? Ids, string? Error)> ReadProjectIdsAsync(ITickTickClient client)
    {
        try
        {
            var projects = await client.GetProjectsAsync();
            var ids = projects
                .Where(project => project.Closed != true)
                .Select(project => project.Id)
                .OfType<string>()
                .ToList();
            return (ids, null);
        }
        catch (TickTickException ex)
        {
            ErrorLog.Write($"TickTick 프로젝트 목록 조회 실패: {ex.Message}");
            return (null, ex.Message);
        }
    }

    private static async Task<Read[]> ReadTasksAsync(
        ITickTickClient client, IReadOnlyList<string>? projectIds,
        (DateTimeOffset From, DateTimeOffset To) range, CancellationToken cancel)
    {
        using var slots = new SemaphoreSlim(MaxConcurrentReads);
        var reads = (projectIds ?? Array.Empty<string>()).Prepend(Inbox)
            .Select(id => ReadAsync(id, () => client.GetProjectTasksAsync(id), slots, cancel))
            .ToList();

        // 목록을 모르면 projectIds를 생략해 접근할 수 있는 전체를 찾는다.
        var searched = projectIds?.Append(Inbox).ToList();
        reads.Add(ReadAsync(
            null, () => client.GetUndoneTasksAsync(range.From, range.To, searched), slots, cancel));
        return await Task.WhenAll(reads);
    }

    private static async Task<Read> ReadAsync(
        string? projectId, Func<Task<IReadOnlyList<TickTickTaskDto>>> read, SemaphoreSlim slots,
        CancellationToken cancel)
    {
        await slots.WaitAsync(cancel);
        try
        {
            cancel.ThrowIfCancellationRequested();
            return new Read(projectId, await read(), null);
        }
        catch (TickTickException ex)
        {
            ErrorLog.Write($"TickTick 할일 조회 실패: {ex.Message}");
            return new Read(projectId, null, ex.Message);
        }
        finally
        {
            slots.Release();
        }
    }

    private static string Failed(IReadOnlyList<Read> results, string? listError)
    {
        var failed = results.Where(read => read.Error is not null).ToList();
        var projects = failed.Count(read => read.ProjectId is not null && read.ProjectId != Inbox);
        var names = new[]
        {
            listError is null ? null : "프로젝트 목록",
            failed.Any(read => read.ProjectId == Inbox) ? "받은 편지함" : null,
            projects > 0 ? $"프로젝트 {projects}개" : null,
            failed.Any(read => read.ProjectId is null) ? "기간 조회" : null,
        };
        return string.Join(", ", names.Where(name => name is not null));
    }
}
